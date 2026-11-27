using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

namespace RetroTool
{
    /// <summary>
    /// 无内容启动探针：加载核心但不给 ROM（只跑 BIOS），用于验证单卡
    /// multiboot 的子机“空卡开机”能不能起来。
    /// 用法：BootProbe &lt;core.dll&gt; &lt;seconds&gt; &lt;out.png&gt;
    /// 环境变量：RETROTOOL_LINK_MODE=host|join、RETROTOOL_LINK_PORT、RETROTOOL_LINK_ADDRESS
    /// </summary>
    internal static class BootProbe
    {
        private static void Main(string[] args)
        {
            if (args.Length < 3)
            {
                Console.WriteLine("usage: BootProbe <core.dll> <seconds> <out.png> [rom]");
                Console.WriteLine("       不给 rom = 空机启动（只跑 BIOS，等单卡下载）");
                return;
            }

            double seconds = 6.0;
            double.TryParse(args[1], out seconds);

            string mode = Environment.GetEnvironmentVariable("RETROTOOL_LINK_MODE");
            string port = Environment.GetEnvironmentVariable("RETROTOOL_LINK_PORT");
            string address = Environment.GetEnvironmentVariable("RETROTOOL_LINK_ADDRESS");

            LibretroCore core = new LibretroCore();
            core.UseAudio = false;
            core.CoreMessage += delegate(string text) { Console.WriteLine("[msg] " + text); };
            core.Load(args[0]);
            core.Init();

            if (!string.IsNullOrEmpty(mode)) core.SetCoreOption("retrotool_link_mode", mode);
            if (!string.IsNullOrEmpty(port)) core.SetCoreOption("retrotool_link_port", port);
            if (!string.IsNullOrEmpty(address)) core.SetCoreOption("retrotool_link_address", address);

            if (args.Length >= 4 && args[3] != "-")
            {
                if (!core.LoadGame(args[3]))
                {
                    Console.WriteLine("[fail] load_game(" + args[3] + ")");
                    core.Dispose();
                    return;
                }
                Console.WriteLine("[ok] loaded ROM " + args[3] + " mode=" + mode);
            }
            else
            {
                if (!core.LoadNoGame())
                {
                    Console.WriteLine("[fail] load_game(no content)");
                    core.Dispose();
                    return;
                }
                Console.WriteLine("[ok] BIOS-only boot, core=" + core.CoreName + " mode=" + mode);
            }

            DateTime end = DateTime.UtcNow.AddSeconds(seconds);
            int frames = 0;
            int shot = 0;
            DateTime nextShot = DateTime.UtcNow.AddMilliseconds(400);
            while (DateTime.UtcNow < end)
            {
                core.Run();
                ++frames;
                Thread.Sleep(2);
                if (DateTime.UtcNow >= nextShot && shot < 20)
                {
                    nextShot = DateTime.UtcNow.AddMilliseconds(400);
                    try
                    {
                        Bitmap snap = core.FrameBitmap;
                        if (snap != null)
                        {
                            string p = args[2].Replace(".png", "") + "-" + shot.ToString("00") + ".png";
                            snap.Save(p, ImageFormat.Png);
                            ++shot;
                        }
                    }
                    catch
                    {
                    }
                }
            }

            Console.WriteLine("[ok] ran " + frames + " frames");

            try
            {
                Bitmap frame = core.FrameBitmap;
                if (frame != null)
                {
                    frame.Save(args[2], ImageFormat.Png);
                    Color c = frame.GetPixel(frame.Width / 2, frame.Height / 2);
                    Console.WriteLine("[ok] frame saved " + args[2] + " center=(" + c.R + "," + c.G + "," + c.B + ")");
                }
                else
                {
                    Console.WriteLine("[warn] no frame bitmap");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("[warn] frame capture failed: " + ex.Message);
            }

            DumpDiag(core, args[2]);

            core.Dispose();
        }

        /// <summary>
        /// mbtest.gba 把握手过程写在 EWRAM 0x02001000：前 8 个字是
        /// phase/count/lastWord/lastResp/clientBits/headerIdx/headerResp/swi，
        /// 后面是最近 32 次传输的 (word,resp) 环。
        /// </summary>
        private static void DumpDiag(LibretroCore core, string outPath)
        {
            try
            {
                MemoryRegion ewram = null;
                foreach (MemoryRegion r in core.MemoryRegions)
                {
                    if (r.Name == "EWRAM") { ewram = r; break; }
                }
                if (ewram == null) return;

                Console.WriteLine("[dbg] EWRAM region: base=0x" + ewram.Address.ToString("X8")
                    + " len=" + ewram.Length + " ptr=0x" + ewram.Pointer.ToInt64().ToString("X"));

                MemoryRegion iwram = null;
                foreach (MemoryRegion r in core.MemoryRegions)
                {
                    if (r.Name == "IWRAM") { iwram = r; break; }
                }
                if (iwram != null)
                {
                    byte[] ib = new byte[0x60];
                    Marshal.Copy(iwram.Pointer, ib, 0, ib.Length);
                    try { System.IO.File.WriteAllBytes(outPath.Replace(".png", "") + ".iwram.bin", ib); } catch { }
                    Console.WriteLine("[dbg] IWRAM region: base=0x" + iwram.Address.ToString("X8") + " len=" + iwram.Length);
                    Console.WriteLine("[dbg] IWRAM+00: " + BitConverter.ToString(ib, 0, 0x30).Replace("-", " "));
                    Console.WriteLine("[dbg] IWRAM+30: " + BitConverter.ToString(ib, 0x30, 0x30).Replace("-", " "));
                }
                else
                {
                    Console.WriteLine("[warn] no IWRAM region in memory map");
                }

                byte[] head = new byte[64];
                Marshal.Copy(ewram.Pointer, head, 0, head.Length);
                string line = "[dbg] EWRAM+0:";
                for (int i = 0; i < 8; i++) line += " " + BitConverter.ToUInt32(head, i * 4).ToString("X8");
                Console.WriteLine(line);

                byte[] full = new byte[0x100];
                Marshal.Copy(new IntPtr(ewram.Pointer.ToInt64() + 0xC0), full, 0, full.Length);
                try { System.IO.File.WriteAllBytes(outPath.Replace(".png", "") + ".payload.bin", full); } catch { }

                byte[] code = new byte[32];
                Marshal.Copy(new IntPtr(ewram.Pointer.ToInt64() + 0xC0), code, 0, code.Length);
                string line2 = "[dbg] EWRAM+C0:";
                for (int i = 0; i < 8; i++) line2 += " " + BitConverter.ToUInt32(code, i * 4).ToString("X8");
                Console.WriteLine(line2);

                byte[] buf = new byte[120 * 4];
                Marshal.Copy(new IntPtr(ewram.Pointer.ToInt64() + 0x20000), buf, 0, buf.Length);

                int[] w = new int[buf.Length / 4];
                for (int i = 0; i < w.Length; i++) w[i] = BitConverter.ToInt32(buf, i * 4);

                Console.WriteLine("[dbg] magic=0x" + w[100].ToString("X8") + " bootCount=" + w[101] + " maxPhase=" + w[102] + " phase=" + w[0] + " count=" + w[1]
                    + " lastWord=0x" + w[2].ToString("X4")
                    + " lastResp=0x" + w[3].ToString("X4")
                    + " clientBits=0x" + w[4].ToString("X2")
                    + " hdrIdx=" + w[5] + " hdrResp=0x" + w[6].ToString("X4")
                    + " swi=" + w[7]);

                int n = w[1];
                int start = n > 32 ? n - 32 : 0;
                for (int k = 0; k < 32 && start + k < n; k++)
                {
                    int idx = (start + k) & 31;
                    int word = w[8 + idx * 2];
                    int resp = w[9 + idx * 2];
                    Console.WriteLine("[dbg]   #" + (start + k) + " w=0x" + word.ToString("X4")
                        + " r=0x" + resp.ToString("X4"));
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("[warn] diag dump failed: " + ex.Message);
            }
        }
    }
}
