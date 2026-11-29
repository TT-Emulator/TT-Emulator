using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>PS2 记忆卡读写自检：空卡/存档往返、几何参数、ECC 长度、LookLikePs2。</summary>
    internal static class Ps2CardTest
    {
        private static int _fail;

        private static void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
            if (!ok) _fail++;
        }

        private static void Main()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "ps2card-test-" + DateTime.Now.ToString("HHmmss"));
            Directory.CreateDirectory(tmp);
            try
            {
                byte[] blank = Ps2Card.BuildBlank(Ps2Card.Data8Mb, true);
                Check(blank.Length == Ps2Card.Raw8Mb, "blank raw len=" + blank.Length);
                Check(Ps2Card.LooksLikePs2(blank), "LooksLikePs2(raw)");

                Ps2Card.Card c;
                string err;
                Check(Ps2Card.Parse(blank, out c, out err), "parse blank: " + err);
                if (c != null)
                {
                    Check(c.Clusters == 8192 && c.AllocOffset == 41 && c.AllocEnd == 8135 &&
                        c.IfcList[0] == 8, "geometry clusters=" + c.Clusters + " allocOffset=" + c.AllocOffset +
                        " allocEnd=" + c.AllocEnd + " ifc=" + c.IfcList[0]);
                    Check(c.HadSpare && c.Saves.Count == 0, "blank saves=" + c.Saves.Count + " spare=" + c.HadSpare);
                }

                var save = new Ps2Save { Name = "BASLUS-20312" };
                save.Files.Add(new Ps2SaveFile { Name = "icon.sys", Data = Pattern(964) });
                save.Files.Add(new Ps2SaveFile { Name = "BASLUS-20312", Data = Pattern(40960) });
                var save2 = new Ps2Save { Name = "BESLES-50213" };
                save2.Files.Add(new Ps2SaveFile { Name = "icon.sys", Data = Pattern(964) });

                byte[] card = Ps2Card.Build(new List<Ps2Save> { save, save2 }, Ps2Card.Data8Mb, true);
                Check(Ps2Card.Parse(card, out c, out err), "parse with saves: " + err);
                if (c != null)
                {
                    Check(c.Saves.Count == 2, "save count=" + c.Saves.Count);
                    if (c.Saves.Count == 2)
                    {
                        Check(c.Saves[0].Name == "BASLUS-20312" && c.Saves[0].Files.Count == 2,
                            "save0 " + c.Saves[0].Name + " files=" + c.Saves[0].Files.Count);
                        Check(c.Saves[0].Files[1].Data.Length == 40960 &&
                            SameBytes(c.Saves[0].Files[1].Data, Pattern(40960)), "save0 file payload");
                        Check(c.Saves[1].Name == "BESLES-50213" && c.Saves[1].Files.Count == 1,
                            "save1 " + c.Saves[1].Name);
                    }
                }

                /* 往返：把解析出来的存档再 build 一次，内容仍一致 */
                if (c != null)
                {
                    byte[] again = Ps2Card.Build(c.Saves, Ps2Card.Data8Mb, true);
                    Ps2Card.Card c2;
                    string err2;
                    Check(Ps2Card.Parse(again, out c2, out err2) && c2.Saves.Count == 2 &&
                        SameBytes(c2.Saves[0].Files[1].Data, Pattern(40960)), "rebuild round-trip: " + err2);
                    Check(again.Length == Ps2Card.Raw8Mb, "rebuild len=" + again.Length);
                }

                /* 纯数据（无 ECC）也要能读 */
                byte[] plain = Ps2Card.Build(new List<Ps2Save> { save }, Ps2Card.Data8Mb, false);
                Check(plain.Length == Ps2Card.Data8Mb, "plain len=" + plain.Length);
                Check(Ps2Card.Parse(plain, out c, out err) && c.Saves.Count == 1, "parse plain: " + err);

                /* ECC 页尾 4 字节必须是 0，且同一页重算稳定 */
                int page = 1;   // 第 2 页（FAT 区，非全 FF）
                int spareAt = page * Ps2Card.RawPage + Ps2Card.Page;
                bool tailZero = blank[spareAt + 12] == 0 && blank[spareAt + 13] == 0 &&
                    blank[spareAt + 14] == 0 && blank[spareAt + 15] == 0;
                Check(tailZero, "ECC spare tail 4 bytes zero");
                /* 已知值：全 0 的 128 B 块 → 77 7F 7F（ps2_memcard 的单元测试用的同一组种子） */
                var ecc = typeof(Ps2Card).GetMethod("Ecc",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                byte[] code = (byte[])ecc.Invoke(null, new object[] { new byte[128], 0 });
                Check(code[0] == 0x77 && code[1] == 0x7F && code[2] == 0x7F,
                    "ECC zero chunk = " + BitConverter.ToString(code));

                string path = Path.Combine(tmp, "ps2-test.ps2");
                File.WriteAllBytes(path, card);
                Console.WriteLine("card " + path);
            }
            catch (Exception ex)
            {
                Console.WriteLine("ERROR " + ex);
                _fail++;
            }
            Console.WriteLine(_fail == 0 ? "ALL PASS" : ("FAILURES: " + _fail));
            Environment.ExitCode = _fail == 0 ? 0 : 1;
        }

        private static byte[] Pattern(int n)
        {
            byte[] d = new byte[n];
            for (int i = 0; i < n; i++) d[i] = (byte)(i % 251);
            return d;
        }

        private static bool SameBytes(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
