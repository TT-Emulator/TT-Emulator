using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// PCE 即时存档复现探针（无窗口，直接驱动 LibretroCore）：
    ///   PceStateProbe.exe &lt;rom&gt; &lt;core.dll&gt; &lt;state.rhs&gt; [slot] [framesAfterLoad] [pngDir]
    ///
    /// 目的：把“读档后游戏自己在不停按键”拆成两半——
    ///   ① 前端到底有没有往核心送按钮？用 core.GetInputHits(id)（核心回调里看到按下的累计次数）
    ///      在 load 前后取差值；差值为 0 就说明核心每一帧都收到“全松开”。
    ///   ② 核心收到的都是 0 时，画面/内存还变不变？记录每 N 帧的画面 SHA-256 与 PCE 主 RAM 哈希。
    /// </summary>
    internal static class PceStateProbe
    {
        private static readonly StringBuilder Log = new StringBuilder();

        private static void L(string s)
        {
            Log.AppendLine(s);
            Console.WriteLine(s);
        }

        private static string Hash(byte[] b)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] h = sha.ComputeHash(b);
                var sb = new StringBuilder();
                foreach (byte x in h) sb.Append(x.ToString("x2"));
                return sb.ToString(0, 16);
            }
        }

        private static string HashFrame(Bitmap bmp)
        {
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                byte[] row = new byte[bd.Stride];
                var all = new MemoryStream();
                for (int y = 0; y < bmp.Height; y++)
                {
                    System.Runtime.InteropServices.Marshal.Copy(
                        IntPtr.Add(bd.Scan0, y * bd.Stride), row, 0, bd.Stride);
                    all.Write(row, 0, bd.Stride);
                }
                return Hash(all.ToArray());
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
        }

        private static long Hits(LibretroCore c)
        {
            long n = 0;
            for (int i = 0; i < 16; i++) n += c.GetInputHits(i);
            return n;
        }

        private static void SavePng(LibretroCore c, string dir, string name)
        {
            if (string.IsNullOrEmpty(dir) || c.FrameBitmap == null) return;
            try
            {
                Directory.CreateDirectory(dir);
                using (Bitmap copy = new Bitmap(c.FrameBitmap))
                {
                    copy.Save(Path.Combine(dir, name), ImageFormat.Png);
                }
            }
            catch (Exception ex)
            {
                L("png [EX] " + ex.Message);
            }
        }

        private static byte[] SlotData(string rhs, string rom, int slot)
        {
            StateSlotFile f = StateSlotFile.Load(rhs, rom, StateSlotFile.HashFile(rom), 0, "", "");
            if (!f.HasSlot(slot)) throw new Exception("槽位 " + slot + " 不存在");
            return f.GetSlotData(slot);
        }

        private static void Main(string[] args)
        {
            if (args.Length < 3)
            {
                Console.WriteLine("usage: PceStateProbe <rom> <core.dll> <state.rhs> [slot] [framesAfterLoad] [pngDir]");
                return;
            }
            string rom = Path.GetFullPath(args[0]);
            string corePath = Path.GetFullPath(args[1]);
            string rhs = Path.GetFullPath(args[2]);
            int slot = args.Length > 3 ? int.Parse(args[3]) : 1;
            int after = args.Length > 4 ? int.Parse(args[4]) : 1800;
            string pngDir = args.Length > 5 ? args[5] : null;

            LibretroCore core = new LibretroCore();
            core.MuteAudio = true;
            core.Load(corePath);
            core.Init();
            core.Platform = Platforms.Detect(rom);
            L("core=" + core.CoreName + " ver=" + core.CoreVersion);
            L("systemDir=" + core.SystemDirectory);

            if (!core.LoadGame(rom))
            {
                L("LoadGame FAILED");
                return;
            }
            L("loaded frameCount=" + core.FrameCount + " av=" + core.AvInfo);
            L("serializeSize=" + core.SerializeSize);

            /* 先让 CD 引导跑 5 秒（与用户“进游戏后读档”一致），期间零输入 */
            for (int i = 0; i < 300; i++) core.Run();
            L("pre-load frameCount=" + core.FrameCount + " hits=" + Hits(core));
            L("pre-load frame=" + (core.FrameBitmap == null ? "null" : HashFrame(core.FrameBitmap)));
            SavePng(core, pngDir, "pre-load.png");

            byte[] data = SlotData(rhs, rom, slot);
            L("slot=" + slot + " bytes=" + data.Length + " first16=" + BitConverter.ToString(data, 0, Math.Min(16, data.Length)));

            long hits0 = Hits(core);
            bool ok = core.Unserialize(data);
            L("Unserialize=" + ok);
            if (!ok) return;

            L("after-load frameCount=" + core.FrameCount + " hits=" + Hits(core) + " (delta=" + (Hits(core) - hits0) + ")");
            L("after-load frame=" + (core.FrameBitmap == null ? "null" : HashFrame(core.FrameBitmap)));
            SavePng(core, pngDir, "load-000.png");

            /* 读档后零输入跑 after 帧：每 60 帧记画面哈希、RAM 哈希和输入命中差值 */
            string prev = null;
            int changes = 0;
            for (int i = 1; i <= after; i++)
            {
                core.Run();
                if (i % 60 != 0) continue;
                string fh = core.FrameBitmap == null ? "null" : HashFrame(core.FrameBitmap);
                if (prev != null && fh != prev) changes++;
                prev = fh;
                string ram = "-";
                try
                {
                    foreach (MemoryRegion r in core.MemoryRegions)
                    {
                        if (r.Name != null && r.Name.IndexOf("RAM", StringComparison.OrdinalIgnoreCase) >= 0 &&
                            r.Pointer != IntPtr.Zero && r.Length > 0)
                        {
                            byte[] buf = new byte[r.Length];
                            System.Runtime.InteropServices.Marshal.Copy(r.Pointer, buf, 0, r.Length);
                            ram = Hash(buf);
                            break;
                        }
                    }
                }
                catch { }
                L("t=" + (i / 60) + "s frameHash=" + fh + " ram=" + ram +
                  " hitsDelta=" + (Hits(core) - hits0));
                SavePng(core, pngDir, "t" + (i / 60).ToString("000") + ".png");
            }
            L("summary: changes=" + changes + "/" + (after / 60) + " hitsDelta=" + (Hits(core) - hits0));

            try
            {
                string outDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "notes", "pce-autokey");
                Directory.CreateDirectory(outDir);
                File.WriteAllText(Path.Combine(outDir, "probe.log"), Log.ToString(), Encoding.UTF8);
            }
            catch { }
        }
    }
}
