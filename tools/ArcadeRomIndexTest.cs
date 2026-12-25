using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// 街机 ROM 内容识别回归（2026-12-13）：
    /// 1) 真索引能加载，关键 romset 的基板标签正确（kov=IGS PGM、kov3=IGS PGM2、sf2ce=CPS-1、mslug=NeoGeo）；
    /// 2) 改名的 zip 靠 (size,CRC32) 签名仍能认出 romset（split/non-merged 两套签名）；
    /// 3) 7z 用 7za.exe 的 CRC 列表也能认；
    /// 4) split 集的父 romset 会一起映射到 config\arcade-temp；
    /// 5) 没索引/没匹配时不崩，返回 null（退回文件名识别）。
    /// </summary>
    internal static class ArcadeRomIndexTest
    {
        private static int _checks;
        private static int _fails;

        private static void Check(bool ok, string name)
        {
            _checks++;
            if (ok) Console.WriteLine("[ok]   " + name);
            else { _fails++; Console.WriteLine("[FAIL] " + name); }
        }

        [STAThread]
        private static void Main(string[] args)
        {
            /* 诊断模式：ArcadeRomIndexTest.exe --sig <zip|7z> → 打印签名与文件数。 */
            if (args.Length >= 2 && string.Equals(args[0], "--sig", StringComparison.OrdinalIgnoreCase))
            {
                int n;
                ulong s = ArcadeRomIndex.SignatureOfZip(args[1], out n);
                if (s == 0) s = ArcadeRomIndex.SignatureOf7z(args[1], out n);
                Console.WriteLine(s.ToString("x16") + "\t" + n);
                return;
            }
            string temp = Path.Combine(Path.GetTempPath(), "rt-arcade-index");
            Directory.CreateDirectory(temp);
            string tempOut = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "arcade-temp");
            if (Directory.Exists(tempOut))
            {
                foreach (string f in Directory.GetFiles(tempOut, "testsf.zip")) File.Delete(f);
                foreach (string f in Directory.GetFiles(tempOut, "childset.zip")) File.Delete(f);
                foreach (string f in Directory.GetFiles(tempOut, "parentset.zip")) File.Delete(f);
            }

            /* ---- 合成索引：一个普通集 + 一个 split 子集（带父 romset） ---- */
            string zip = Path.Combine(temp, "My Game.zip");
            CreateZip(zip, new[] { new[] { "a.bin", "hello" }, new[] { "b.bin", "world!" }, new[] { "c.bin", "parent-rom" } });
            int files;
            ulong fullSig = ArcadeRomIndex.SignatureOfZip(zip, out files);
            Check(fullSig != 0 && files == 3, "合成 zip 算出全量签名（files=" + files + "）");

            string splitZip = Path.Combine(temp, "Split Game.zip");
            CreateZip(splitZip, new[] { new[] { "a.bin", "hello" }, new[] { "b.bin", "world!" } });
            int splitFiles;
            ulong splitSig = ArcadeRomIndex.SignatureOfZip(splitZip, out splitFiles);
            Check(splitSig != 0 && splitFiles == 2 && splitSig != fullSig, "split zip 签名与全量不同（files=" + splitFiles + "）");

            /* split 子集：内容用 c/d，父集合用另一个 */
            string childZip = Path.Combine(temp, "Child Game.zip");
            CreateZip(childZip, new[] { new[] { "x.bin", "child-1" }, new[] { "y.bin", "child-2" } });
            int childFiles;
            ulong childSig = ArcadeRomIndex.SignatureOfZip(childZip, out childFiles);
            Check(childSig != 0 && childFiles == 2, "子集 zip 签名（files=" + childFiles + "）");

            string synthetic = Path.Combine(temp, "synthetic-index.tsv");
            File.WriteAllText(synthetic,
                "testsf\tCPS-2\t" + fullSig.ToString("x16") + "\t3\t" + splitSig.ToString("x16") + "\t2\tTest Street Fighter\t\r\n" +
                "childset\tCPS-1\t" + childSig.ToString("x16") + "\t2\t" + childSig.ToString("x16") + "\t2\tChild Set\tparentset\r\n",
                Encoding.UTF8);
            ArcadeRomIndex.IndexPathOverride = synthetic;
            ArcadeRomIndex.ResetCacheForTest();
            Check(ArcadeRomIndex.EnsureLoaded() && ArcadeRomIndex.Count == 2, "合成索引能加载");

            ArcadeRomEntry e = ArcadeRomIndex.IdentifyZip(splitZip);
            Check(e != null && e.Romset == "testsf", "split 内容（a/b）认出 testsf（实际 " + (e == null ? "null" : e.Romset) + "）");
            Check(e != null && e.Board == "CPS-2", "基板标签 = CPS-2");
            Check(e != null && e.Description == "Test Street Fighter", "游戏全名 = Test Street Fighter");
            Check(e != null && e.CountAll == 3 && e.SignatureOwn == splitSig, "split 集用“本集自带”签名也能认（all=3 own=2）");

            /* 7z：同一批文件 → 同样的 (size,CRC) 列表 → 同一个签名 */
            string sevenZip = Path.Combine(temp, "My Game.7z");
            string seven = Build7z(sevenZip, new[] { new[] { "a.bin", "hello" }, new[] { "b.bin", "world!" }, new[] { "c.bin", "parent-rom" } });
            if (seven != null)
            {
                ArcadeRomEntry e7 = ArcadeRomIndex.IdentifyArchive(seven);
                Check(e7 != null && e7.Romset == "testsf", "7z 改名也能认（" + (e7 == null ? "null" : e7.Romset) + "）");
            }
            else
            {
                Console.WriteLine("[skip] 7za.exe 不可用，跳过 7z 识别");
            }

            string mapped = ArcadeRomIndex.MapToRomsetName(zip, "testsf");
            Check(mapped != null && File.Exists(mapped), "映射出正确名字的副本：" + mapped);
            Check(mapped != null && string.Equals(Path.GetFileName(mapped), "testsf.zip", StringComparison.OrdinalIgnoreCase),
                "副本名 = testsf.zip");
            Check(mapped != null && new FileInfo(mapped).Length == new FileInfo(zip).Length, "副本大小与原 zip 一致");
            try { if (mapped != null) File.Delete(mapped); } catch { }

            /* split 子集：父 zip 要一起映射过去 */
            string parentSrc = Path.Combine(temp, "parentset.zip");
            CreateZip(parentSrc, new[] { new[] { "p.bin", "parent-data" } });
            ArcadeRomEntry childEntry = ArcadeRomIndex.IdentifyArchive(childZip);
            Check(childEntry != null && childEntry.Romset == "childset" && childEntry.Parent == "parentset",
                "子集识别 + 父 romset = parentset");
            string childMapped = ArcadeRomIndex.MapToRomsetName(childZip, childEntry);
            Check(childMapped != null && File.Exists(childMapped), "子集映射出 childset.zip");
            string parentMapped = Path.Combine(tempOut, "parentset.zip");
            Check(File.Exists(parentMapped), "父 romset 一起映射到 config\\arcade-temp");
            try { if (childMapped != null) File.Delete(childMapped); } catch { }
            try { if (File.Exists(parentMapped)) File.Delete(parentMapped); } catch { }

            string other = Path.Combine(temp, "Other.zip");
            CreateZip(other, new[] { new[] { "x.bin", "different" } });
            Check(ArcadeRomIndex.IdentifyArchive(other) == null, "内容不匹配的 zip 不会被乱认");

            /* 索引缺失时静默失败 */
            ArcadeRomIndex.IndexPathOverride = Path.Combine(temp, "missing.tsv");
            ArcadeRomIndex.ResetCacheForTest();
            Check(!ArcadeRomIndex.EnsureLoaded(), "索引缺失时 EnsureLoaded=false（不崩）");
            Check(ArcadeRomIndex.IdentifyArchive(zip) == null, "索引缺失时 IdentifyArchive=null");

            /* ---- 真索引 ---- */
            ArcadeRomIndex.IndexPathOverride = null;
            ArcadeRomIndex.ResetCacheForTest();
            bool loaded = ArcadeRomIndex.EnsureLoaded();
            Check(loaded, "真索引能加载：" + ArcadeRomIndex.IndexPath);
            Check(ArcadeRomIndex.Count >= 8900, "真索引条数 ≥ 8900（实际 " + ArcadeRomIndex.Count + "）");

            ArcadeRomEntry kov = ArcadeRomIndex.FindByName("kov");
            Check(kov != null && kov.Board == "IGS PGM", "kov → IGS PGM（三国战记）");
            Check(kov != null && kov.Parent == "pgm", "kov 的父 romset = pgm（需要 pgm.zip）");
            ArcadeRomEntry kov3 = ArcadeRomIndex.FindByName("kov3");
            Check(kov3 != null && kov3.Board == "IGS PGM2", "kov3 → IGS PGM2（三国战纪3）");
            Check(kov3 != null && string.IsNullOrEmpty(kov3.Parent), "kov3 自带全部 ROM（无父 romset）");
            ArcadeRomEntry sf = ArcadeRomIndex.FindByName("sf2ce");
            Check(sf != null && sf.Board == "CPS-1", "sf2ce → CPS-1");
            ArcadeRomEntry mslug = ArcadeRomIndex.FindByName("mslug");
            Check(mslug != null && mslug.Board == "NeoGeo", "mslug → NeoGeo");
            ArcadeRomEntry olds = ArcadeRomIndex.FindByName("olds");
            Check(olds != null && olds.Board == "IGS PGM" && olds.Description.IndexOf("Oriental Legend", StringComparison.OrdinalIgnoreCase) >= 0,
                "olds → IGS PGM（西游释厄传）");
            Check(ArcadeRomIndex.FindByName("no-such-romset-xyz") == null, "不存在的 romset 返回 null");

            Console.WriteLine("checks=" + _checks + " fails=" + _fails);
            Environment.ExitCode = _fails == 0 ? 0 : 1;
        }

        private static void CreateZip(string path, string[][] files)
        {
            if (File.Exists(path)) File.Delete(path);
            using (FileStream fs = File.Create(path))
            using (ZipArchive za = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                for (int i = 0; i < files.Length; i++)
                {
                    ZipArchiveEntry e = za.CreateEntry(files[i][0]);
                    using (Stream s = e.Open())
                    {
                        byte[] b = Encoding.UTF8.GetBytes(files[i][1]);
                        s.Write(b, 0, b.Length);
                    }
                }
            }
        }

        /// <summary>用随附的 7za.exe 打一个 7z；7za 不可用返回 null。</summary>
        private static string Build7z(string outPath, string[][] files)
        {
            string seven = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "bin", "7za.exe");
            if (!File.Exists(seven)) seven = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "7za.exe");
            if (!File.Exists(seven)) seven = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "7za.exe");
            if (!File.Exists(seven)) return null;
            string srcDir = Path.Combine(Path.GetTempPath(), "rt-arcade-7z-src");
            if (Directory.Exists(srcDir)) Directory.Delete(srcDir, true);
            Directory.CreateDirectory(srcDir);
            List<string> args = new List<string> { "a", "\"" + outPath + "\"" };
            for (int i = 0; i < files.Length; i++)
            {
                string p = Path.Combine(srcDir, files[i][0]);
                File.WriteAllText(p, files[i][1], new UTF8Encoding(false));
                args.Add("\"" + files[i][0] + "\"");
            }
            if (File.Exists(outPath)) File.Delete(outPath);
            ProcessStartInfo psi = new ProcessStartInfo(seven, string.Join(" ", args.ToArray()));
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WorkingDirectory = srcDir;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                p.StandardOutput.ReadToEnd();
                p.StandardError.ReadToEnd();
                if (!p.WaitForExit(20000)) return null;
            }
            return File.Exists(outPath) ? outPath : null;
        }
    }
}
