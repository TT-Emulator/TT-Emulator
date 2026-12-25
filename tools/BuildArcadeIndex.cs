using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace RetroTool
{
    /// <summary>
    /// 从 FBNeo 的 ClrMamePro XML DAT 生成街机索引（构建期工具，不随程序运行）：
    ///   romset<TAB>board<TAB>sig64<TAB>fileCount<TAB>description
    ///
    /// sig64 = FNV-1a 64 over 该 romset 所有 rom 的 “size:crc” 排序后逐行串接。
    /// 运行时把 zip 里的文件按同样规则算一个 sig，就能在“用户把压缩包改名了”的情况下
    /// 认出它到底是哪个 romset（FBNeo 本身只认压缩包文件名）。
    ///
    /// 用法：
    ///   BuildArcadeIndex.exe "&lt;DAT 路径&gt;" "&lt;输出目录&gt;"
    /// 典型：
    ///   BuildArcadeIndex.exe notes\_dl\fbneo-arcade.dat assets\arcade
    /// </summary>
    internal static class BuildArcadeIndex
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("用法: BuildArcadeIndex.exe <DAT> <outDir>");
                Environment.ExitCode = 2;
                return;
            }
            string datPath = args[0];
            string outDir = args[1];
            string text = File.ReadAllText(datPath, Encoding.UTF8);
            Console.WriteLine("dat=" + datPath + " bytes=" + text.Length);

            MatchCollection games = Regex.Matches(text, @"<game\s+([^>]*)>(.*?)</game>",
                RegexOptions.Singleline);
            Console.WriteLine("game blocks=" + games.Count);

            Dictionary<string, int> boards = new Dictionary<string, int>(StringComparer.Ordinal);
            List<string> lines = new List<string>();
            List<string> crcLines = new List<string>();
            Dictionary<ulong, List<string>> sigs = new Dictionary<ulong, List<string>>();
            int skippedBios = 0, skippedNoRom = 0, totalRoms = 0;

            foreach (Match m in games)
            {
                string attrs = m.Groups[1].Value;
                string body = m.Groups[2].Value;
                string name = Attr(attrs, "name");
                string src = Attr(attrs, "sourcefile");
                string isbios = Attr(attrs, "isbios");
                string romof = Attr(attrs, "romof");
                if (string.IsNullOrEmpty(name)) continue;
                if (string.Equals(isbios, "yes", StringComparison.OrdinalIgnoreCase))
                {
                    skippedBios++;
                    continue;
                }

                MatchCollection roms = Regex.Matches(body, @"<rom\s+([^>]*)/?>");
                List<string> partsAll = new List<string>(roms.Count);
                List<string> partsOwn = new List<string>(roms.Count);
                List<uint> ownCrcs = new List<uint>(roms.Count);
                uint maxCrc = 0;
                long maxSize = -1;
                string keyName = "";
                string keyCrc = "";
                string m1Name = "";
                long m1Size = 0;
                string m1Crc = "";
                int count = 0;
                foreach (Match r in roms)
                {
                    string ra = r.Groups[1].Value;
                    string crc = Attr(ra, "crc");
                    string size = Attr(ra, "size");
                    string merge = Attr(ra, "merge");
                    if (string.IsNullOrEmpty(crc)) continue;
                    uint crcVal;
                    if (!uint.TryParse(crc, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out crcVal)) continue;
                    long sizeVal;
                    long.TryParse(size, NumberStyles.Integer, CultureInfo.InvariantCulture, out sizeVal);
                    string item = sizeVal.ToString(CultureInfo.InvariantCulture) + ":" + crcVal.ToString("x8");
                    partsAll.Add(item);
                    /* M1 可能带 merge（如 ms5plus 的 268-m1.m1 来自父集），单独记下来。 */
                    string rnAll = Attr(ra, "name");
                    if (m1Name.Length == 0 &&
                        rnAll.EndsWith("-m1.m1", StringComparison.OrdinalIgnoreCase))
                    {
                        m1Name = rnAll;
                        m1Size = sizeVal;
                        m1Crc = crcVal.ToString("x8");
                    }
                    /* split 集的 zip 里没有 merge 过来的父 ROM；非 merge 的 zip（non-merged）里有全部。
                       两个签名都存，运行时先比“全量”，再比“本集自带”。 */
                    if (string.IsNullOrEmpty(merge))
                    {
                        partsOwn.Add(item);
                        string rn = Attr(ra, "name");
                        bool isKey = rn.EndsWith(".key", StringComparison.Ordinal);
                        if (isKey)
                        {
                            keyName = rn;
                            keyCrc = crcVal.ToString("x8");
                        }
                        else if (rn.EndsWith("-m1.m1", StringComparison.OrdinalIgnoreCase))
                        {
                            /* M1 单独用 m1Name/m1Size/m1Crc 列；不参与区域匹配，
                               否则“只缺 512KB M1 的父集”会被判成不精确，错选成 bootleg clone。 */
                        }
                        else
                        {
                            ownCrcs.Add(crcVal);
                            if (sizeVal > maxSize) { maxSize = sizeVal; maxCrc = crcVal; }
                        }
                    }
                    count++;
                }
                if (count == 0)
                {
                    skippedNoRom++;
                    continue;
                }
                totalRoms += count;
                partsAll.Sort(StringComparer.Ordinal);
                partsOwn.Sort(StringComparer.Ordinal);
                ulong sigAll = Fnv1a64(string.Join("\n", partsAll.ToArray()));
                ulong sigOwn = partsOwn.Count == 0 ? sigAll : Fnv1a64(string.Join("\n", partsOwn.ToArray()));

                string desc = Regex.Match(body, @"<description>(.*?)</description>", RegexOptions.Singleline)
                    .Groups[1].Value.Trim();
                desc = desc.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
                string board = BoardOf(src);

                int n;
                boards.TryGetValue(board, out n);
                boards[board] = n + 1;

                string line = name + "\t" + board + "\t" + sigAll.ToString("x16") + "\t" +
                    count.ToString(CultureInfo.InvariantCulture) + "\t" +
                    sigOwn.ToString("x16") + "\t" + partsOwn.Count.ToString(CultureInfo.InvariantCulture) + "\t" +
                    desc + "\t" + romof;
                lines.Add(line);
                /* 区域识别索引：name \t board \t maxCrc \t keyName \t keyCrc \t crc,crc,... */
                if (ownCrcs.Count > 0)
                {
                    StringBuilder sb = new StringBuilder();
                    sb.Append(name).Append('\t').Append(board).Append('\t')
                      .Append(maxCrc.ToString("x8")).Append('\t')
                      .Append(keyName).Append('\t').Append(keyCrc).Append('\t')
                      .Append(m1Name).Append('\t').Append(m1Size.ToString(CultureInfo.InvariantCulture)).Append('\t')
                      .Append(m1Crc).Append('\t');
                    for (int i = 0; i < ownCrcs.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        sb.Append(ownCrcs[i].ToString("x8"));
                    }
                    crcLines.Add(sb.ToString());
                }
                AddSig(sigs, sigAll, name);
                AddSig(sigs, sigOwn, name);
            }

            Directory.CreateDirectory(outDir);
            string outPath = Path.Combine(outDir, "arcade-index.tsv");
            File.WriteAllText(outPath, string.Join("\r\n", lines.ToArray()) + "\r\n", new UTF8Encoding(false));
            string crcPath = Path.Combine(outDir, "arcade-crc.tsv");
            File.WriteAllText(crcPath, string.Join("\r\n", crcLines.ToArray()) + "\r\n", new UTF8Encoding(false));

            Console.WriteLine("wrote " + outPath + " lines=" + lines.Count + " bytes=" +
                new FileInfo(outPath).Length + " roms=" + totalRoms);
            Console.WriteLine("wrote " + crcPath + " lines=" + crcLines.Count + " bytes=" +
                new FileInfo(crcPath).Length);
            Console.WriteLine("skipped bios=" + skippedBios + " noRom=" + skippedNoRom);
            Console.WriteLine("boards=" + boards.Count);
            List<KeyValuePair<string, int>> sorted = new List<KeyValuePair<string, int>>(boards);
            sorted.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b)
            {
                return b.Value.CompareTo(a.Value);
            });
            for (int i = 0; i < sorted.Count; i++)
            {
                Console.WriteLine("  " + sorted[i].Key + " = " + sorted[i].Value);
            }
            /* 同 sig 的不同 romset（内容完全一样）——运行时取第一个即可，这里只提示。 */
            int dup = 0;
            foreach (KeyValuePair<ulong, List<string>> kv in sigs) if (kv.Value.Count > 1) dup++;
            Console.WriteLine("duplicate signatures=" + dup);
        }

        private static void AddSig(Dictionary<ulong, List<string>> sigs, ulong sig, string name)
        {
            List<string> bucket;
            if (!sigs.TryGetValue(sig, out bucket))
            {
                bucket = new List<string>();
                sigs[sig] = bucket;
            }
            if (!bucket.Contains(name)) bucket.Add(name);
        }

        private static string Attr(string attrs, string key)
        {
            Match m = Regex.Match(attrs, key + @"\s*=\s*""([^""]*)""", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : "";
        }

        private static ulong Fnv1a64(string s)
        {
            ulong h = 14695981039346656037UL;
            byte[] b = Encoding.UTF8.GetBytes(s);
            for (int i = 0; i < b.Length; i++)
            {
                h ^= b[i];
                h *= 1099511628211UL;
            }
            return h;
        }

        /// <summary>驱动源文件 → 人类可读的基板/硬件家族（显示用，不参与运行逻辑）。</summary>
        private static string BoardOf(string src)
        {
            if (string.IsNullOrEmpty(src)) return "Unknown";
            string[] seg = src.Split('/');
            string folder = seg[0].ToLowerInvariant();
            string file = Path.GetFileNameWithoutExtension(seg[seg.Length - 1]).ToLowerInvariant();
            switch (folder)
            {
                case "neogeo": return "NeoGeo";
                case "pgm": return "IGS PGM";
                case "pgm2": return "IGS PGM2";
                case "cps3": return "CPS-3";
                case "capcom":
                    if (file.Contains("cps2")) return "CPS-2";
                    if (file.Contains("cps1")) return "CPS-1";
                    if (file.Contains("cps3")) return "CPS-3";
                    if (file.Contains("mitchell")) return "Mitchell";
                    return "Capcom";
                case "cave": return "Cave";
                case "toaplan": return "Toaplan";
                case "sega":
                    if (file.Contains("sys16")) return "Sega System 16";
                    if (file.Contains("sys18")) return "Sega System 18";
                    if (file.Contains("sys24")) return "Sega System 24";
                    if (file.Contains("segas32")) return "Sega System 32";
                    if (file.Contains("model2")) return "Sega Model 2";
                    if (file.Contains("xbrd")) return "Sega X Board";
                    if (file.Contains("segac2")) return "Sega System C-2";
                    if (file.Contains("sys1")) return "Sega System 1";
                    return "Sega";
                case "taito":
                    if (file.Contains("taitof2")) return "Taito F2";
                    if (file.Contains("taitof3")) return "Taito F3";
                    if (file.Contains("taitob")) return "Taito B-System";
                    if (file.Contains("taitoz")) return "Taito Z-System";
                    if (file.Contains("taitosj")) return "Taito SJ";
                    if (file.Contains("taitol")) return "Taito L";
                    if (file.Contains("tnzs")) return "Taito TNZS";
                    return "Taito";
                case "konami": return "Konami";
                case "dataeast": return "Data East";
                case "irem":
                    if (file.Contains("m72")) return "Irem M72";
                    if (file.Contains("m92")) return "Irem M92";
                    if (file.Contains("m107")) return "Irem M107";
                    return "Irem";
                case "psikyo": return "Psikyo";
                case "galaxian": return "Namco Galaxian";
                case "pre90s":
                case "pst90s":
                    return LegacyDriverBoard(file);
                case "atari": return "Atari";
                case "midway": return "Midway";
                case "nes": return "NES (arcade)";
                case "megadrive": return "Mega Drive (arcade)";
                default: return folder;
            }
        }

        /// <summary>pre90s/pst90s 是 FBNeo 的“前/后 90 年代”驱动分组，对用户没意义；按具体驱动给名字。</summary>
        private static string LegacyDriverBoard(string file)
        {
            switch (file)
            {
                case "d_galaxian": return "Namco Galaxian";
                case "d_pacman": return "Namco Pac-Man";
                case "d_namcos1": return "Namco System 1";
                case "d_namcos2": return "Namco System 2";
                case "d_invaders": return "Space Invaders";
                case "d_williams": return "Williams";
                case "d_leland": return "Leland";
                case "d_cinemat": return "Cinematronics";
                case "d_vicdual": return "Sega VIC Dual";
                case "d_megasys1": return "Jaleco Mega System 1";
                case "d_ms32": return "Jaleco MS32";
                case "d_seta": return "Seta";
                case "d_seta2": return "Seta 2";
                case "d_ssv": return "SSV";
                case "d_nmk16": return "NMK16";
                case "d_metro": return "Metro";
                case "d_itech32": return "I.Tech 32";
                case "d_itech8": return "I.Tech 8";
                case "d_kaneko16": return "Kaneko 16";
                case "d_hyperpac": return "Hyper Pac";
                case "d_expro02": return "Expro 02";
                case "d_tumbleb": return "Tumble Pop";
                case "d_vamphalf": return "Vampire Half";
                case "d_eolith": return "Eolith";
                case "d_dooyong": return "Dooyong";
                case "d_psikyosh": return "Psikyo SH";
                case "d_snk": return "SNK (pre-NeoGeo)";
                case "d_cclimber": return "Crazy Climber";
                case "d_qbert": return "Q*bert";
                case "d_exidy440": return "Exidy 440";
                case "d_jack": return "Jack";
                case "d_parent": return "FBNeo parent";
            }
            string s = file.StartsWith("d_", StringComparison.Ordinal) ? file.Substring(2) : file;
            s = s.Replace('_', ' ');
            if (s.Length > 0) s = char.ToUpperInvariant(s[0]) + s.Substring(1);
            return s;
        }
    }
}
