using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>.rtsave 统一容器自检：PS1/PS2 往返、CRC、压缩、主机类型。</summary>
    internal static class SaveContainerTest
    {
        private static int _fail;

        private static void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
            if (!ok) _fail++;
        }

        private static void Main()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "rtsave-test-" + DateTime.Now.ToString("HHmmss"));
            Directory.CreateDirectory(tmp);
            try
            {
                /* PS1：造一张卡 + 1 个存档，导出 .rtsave，再导入另一张卡 */
                byte[] card = new byte[Ps1Card.CardSize];
                card[0] = (byte)'M'; card[1] = (byte)'C';
                for (int b = 1; b <= Ps1Card.Blocks; b++) card[Ps1Card.DirOffset + (b - 1) * 128] = 0xA0;
                byte[] mcs = new byte[128 + Ps1Card.BlockSize];
                mcs[0] = (byte)'M'; mcs[1] = (byte)'C';
                uint size = Ps1Card.BlockSize;
                mcs[4] = (byte)(size & 0xFF); mcs[5] = (byte)((size >> 8) & 0xFF);
                mcs[6] = (byte)((size >> 16) & 0xFF); mcs[7] = (byte)((size >> 24) & 0xFF);
                byte[] nm = Encoding.ASCII.GetBytes("RTSAVE TEST");
                Buffer.BlockCopy(nm, 0, mcs, 10, nm.Length);
                mcs[128] = (byte)'S'; mcs[129] = (byte)'C'; mcs[130] = 0x11;
                mcs[132] = 1; mcs[133] = 0;
                for (int i = 0; i < 200; i++) mcs[128 + 0x100 + i] = (byte)(i % 251);
                byte[] card1; string msg1;
                Check(Ps1Card.ImportMcs(card, mcs, out card1, out msg1), "PS1 import mcs: " + msg1);
                Ps1Save s1 = Ps1Card.ListSaves(card1)[0];

                var blob = new SaveBlob
                {
                    Kind = SaveContainer.KindPs1,
                    Name = s1.Name,
                    RawId = s1.Name,
                    SourceCard = "ps1.mcd",
                    Time = new DateTime(2026, 11, 29, 12, 34, 56),
                    Payload = Ps1Card.ExportMcs(card1, s1),
                };
                string cpath = Path.Combine(tmp, "ps1.rtsave");
                SaveContainer.Write(cpath, blob);

                SaveBlob back; string err;
                Check(SaveContainer.TryRead(cpath, out back, out err), "read ps1 rtsave: " + err);
                if (back != null)
                {
                    Check(back.Kind == SaveContainer.KindPs1, "kind=" + SaveContainer.KindName(back.Kind));
                    Check(back.Name == "RTSAVE TEST", "name=" + back.Name);
                    Check(back.Payload.Length == blob.Payload.Length, "payload len=" + back.Payload.Length);
                    Check(back.Time == blob.Time, "time=" + back.Time);
                    Check(back.SourceCard == "ps1.mcd", "source=" + back.SourceCard);
                    byte[] card2 = new byte[Ps1Card.CardSize];
                    card2[0] = (byte)'M'; card2[1] = (byte)'C';
                    for (int b = 1; b <= Ps1Card.Blocks; b++) card2[Ps1Card.DirOffset + (b - 1) * 128] = 0xA0;
                    byte[] card3; string msg3;
                    Check(Ps1Card.ImportMcs(card2, back.Payload, out card3, out msg3) &&
                        Ps1Card.ListSaves(card3).Count == 1, "import back into blank card: " + msg3);
                }

                /* PS2：文件集往返 */
                var save = new Ps2Save { Name = "BASLUS-20312" };
                save.Files.Add(new Ps2SaveFile { Name = "icon.sys", Data = Encoding.ASCII.GetBytes("icon") });
                save.Files.Add(new Ps2SaveFile { Name = "data.bin", Data = new byte[5000] });
                var b2 = new SaveBlob
                {
                    Kind = SaveContainer.KindPs2,
                    Name = save.Name,
                    Payload = SaveContainer.PackFileSet(save.Files),
                    PayloadIsFileSet = true,
                    Time = DateTime.Now,
                };
                string c2 = Path.Combine(tmp, "ps2.rtsave");
                SaveContainer.Write(c2, b2);
                SaveBlob rb2;
                Check(SaveContainer.TryRead(c2, out rb2, out err) && rb2.Kind == SaveContainer.KindPs2, "read ps2 rtsave: " + err);
                if (rb2 != null)
                {
                    List<Ps2SaveFile> files = SaveContainer.UnpackFileSet(rb2.Payload);
                    Check(files.Count == 2 && files[1].Name == "data.bin" && files[1].Data.Length == 5000,
                        "ps2 file set files=" + files.Count);
                }

                /* 压缩：可压缩的 payload 用 codec 1；随机 payload 存原始 */
                byte[] big = new byte[100000];
                for (int i = 0; i < big.Length; i++) big[i] = (byte)(i % 7 == 0 ? 0x41 : 0);
                SaveBlob zb = new SaveBlob { Kind = SaveContainer.KindSaturn, Name = "Z", Payload = big };
                string zp = Path.Combine(tmp, "saturn.rtsave");
                SaveContainer.Write(zp, zb);
                byte[] rawBytes = File.ReadAllBytes(zp);
                int codec = rawBytes[0x0C] | (rawBytes[0x0D] << 8);
                Check(codec == 1 && rawBytes.Length < 512 + big.Length, "deflate codec=" + codec + " size=" + rawBytes.Length);
                SaveBlob zb2;
                Check(SaveContainer.TryRead(zp, out zb2, out err) && zb2.Payload.Length == big.Length, "zlib roundtrip: " + err);

                /* CRC：改一个字节应读失败 */
                rawBytes[600] ^= 0xFF;
                File.WriteAllBytes(zp, rawBytes);
                SaveBlob bad;
                Check(!SaveContainer.TryRead(zp, out bad, out err), "corrupt payload rejected: " + err);

                /* PCE：BRAM 条目 → .rtsave → 另一块空 BRAM */
                byte[] pce = PceCard.BuildBlank(2048);
                byte[] pceEntry = new byte[16 + 32];
                int pceSize = pceEntry.Length;
                pceEntry[0] = (byte)(pceSize & 0xFF); pceEntry[1] = (byte)(pceSize >> 8);
                pceEntry[4] = 0x34; pceEntry[5] = 0x12;
                byte[] pceName = Encoding.ASCII.GetBytes("PCE SAVE");
                Buffer.BlockCopy(pceName, 0, pceEntry, 6, pceName.Length);
                string pceMsg;
                Check(PceCard.AddEntry(pce, pceEntry, out pceMsg), "pce add: " + pceMsg);
                PceSave pceSave = PceCard.ListSaves(pce)[0];
                var pb = new SaveBlob { Kind = SaveContainer.KindPce, Name = pceSave.Name, Payload = pceSave.Entry };
                string pcp = Path.Combine(tmp, "pce.rtsave");
                SaveContainer.Write(pcp, pb);
                SaveBlob rpb;
                Check(SaveContainer.TryRead(pcp, out rpb, out err) && rpb.Kind == SaveContainer.KindPce, "read pce rtsave: " + err);
                if (rpb != null)
                {
                    byte[] blank = PceCard.BuildBlank(2048);
                    Check(PceCard.AddEntry(blank, rpb.Payload, out pceMsg) &&
                        PceCard.ListSaves(blank).Count == 1 && PceCard.ListSaves(blank)[0].Name == pceSave.Name,
                        "pce import into blank bram: " + pceMsg);
                }

                /* 主机类型判定 */
                Check(SaveContainer.KindOf(card1) == SaveContainer.KindPs1, "KindOf ps1 card");
                Check(SaveContainer.KindName(SaveContainer.KindPs2) == "PS2", "KindName PS2");
            }
            catch (Exception ex)
            {
                Console.WriteLine("ERROR " + ex);
                _fail++;
            }
            Console.WriteLine(_fail == 0 ? "ALL PASS" : ("FAILURES: " + _fail));
            Environment.ExitCode = _fail == 0 ? 0 : 1;
        }
    }
}
