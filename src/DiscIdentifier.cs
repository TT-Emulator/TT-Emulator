using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// 光盘镜像机种识别。全部按**固定偏移/固定文件**判断，不载入核心、不看文件名。
    ///
    /// 判据优先级：容器 magic → GC/Wii/PS3/X360/Xbox 固定头 → IP.BIN → PVD sysid →
    /// PVD volid → SYSTEM.CNF → 根目录文件 → 扩展名（只用于无歧义容器）→ Unknown。
    /// </summary>
    internal static class DiscIdentifier
    {
        private static readonly long[] XboxPartitions =
        {
            0L, 0xFB20L, 0x20600L, 0x02080000L, 0x0FD90000L, 0x18300000L
        };

        /// <summary>识别失败返回 RetroPlatform.None，evidence 里写清尝试过什么。</summary>
        public static RetroPlatform Identify(string path, out DiscEvidence evidence)
        {
            evidence = new DiscEvidence { Container = "?" };
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return RetroPlatform.None;
            long len;
            try { len = new FileInfo(path).Length; }
            catch { return RetroPlatform.None; }
            evidence.Size = len;
            string ext = Path.GetExtension(path).ToLowerInvariant();

            byte[] head;
            try { head = ReadAt(path, 0, (int)Math.Min(64L, len)); }
            catch (Exception ex) { evidence.Match = "读取失败 " + ex.Message; return RetroPlatform.None; }

            /* ---------------------------------------------------------- 容器 magic */

            if (StartsWith(head, "WUX0"))
            {
                evidence.Container = "WUX";
                evidence.Match = "0x00 WUX0";
                evidence.Confidence = 100;
                return RetroPlatform.WiiU;
            }
            if (len >= 4 && BE32(ReadAt(path, len - 4, 4), 0) == 0x169F52D6u)
            {
                evidence.Container = "WUA";
                evidence.Match = "文件尾 0x169F52D6（ZArchive footer）";
                evidence.Confidence = 100;
                return RetroPlatform.WiiU;
            }
            if (len >= 0x10004 && BE32(ReadAt(path, 0x10000, 4), 0) == 0xCC549EB9u)
            {
                evidence.Container = "WUD";
                evidence.Match = "0x10000 CC 54 9E B9";
                evidence.Confidence = 100;
                return RetroPlatform.WiiU;
            }
            if (StartsWith(head, "MComprHD"))
            {
                evidence.Container = "CHD";
                return IdentifyChd(path, evidence);
            }
            if (StartsWith(head, "CISO"))
            {
                /* 两种 CISO：PSP/PS2 的 CSO（+4 = 0x18）与 Dolphin 的 GC/Wii 容器。 */
                uint hs = LE32(head, 4);
                if (hs != 0x18)
                {
                    evidence.Container = "CISO(Dolphin)";
                    evidence.Match = "CISO 头 + block_size=" + hs;
                    evidence.Confidence = 80;
                    return RetroPlatform.GameCube;
                }
                evidence.Container = "CSO";
            }
            else if (StartsWith(head, "ZISO"))
            {
                evidence.Container = "ZSO";
                evidence.Match = "0x00 ZISO（PS2 压缩镜像）";
                evidence.Confidence = 100;
                return RetroPlatform.PS2;
            }
            else if (head.Length >= 3 && head[0] == 0x1F && head[1] == 0x8B && head[2] == 0x08)
            {
                evidence.Container = "GZ";
                evidence.Match = "0x00 gzip（PS2 .gz ISO）";
                evidence.Confidence = 100;
                return RetroPlatform.PS2;
            }
            if (StartsWith(head, "\0PBP"))
            {
                evidence.Container = "PBP";
                evidence.Match = "0x00 00 50 42 50";
                evidence.Confidence = 100;
                return RetroPlatform.PSP;
            }
            if (StartsWith(head, "\x7FPKG"))
            {
                evidence.Container = "PKG";
                evidence.Match = "0x00 7F 50 4B 47";
                evidence.Confidence = 100;
                return RetroPlatform.PS3;
            }
            if (StartsWith(head, "XEX2"))
            {
                evidence.Container = "XEX";
                evidence.Match = "0x00 XEX2";
                evidence.Confidence = 100;
                return RetroPlatform.Xbox360;
            }
            if (head.Length >= 4 && head[0] == 'P' && head[1] == 'K' && head[2] == 3 && head[3] == 4)
            {
                evidence.Container = "ZIP";
                if (ZipHasVitaLayout(path))
                {
                    evidence.Match = "zip 内含 sce_sys/param.sfo + eboot.bin";
                    evidence.Confidence = 100;
                    return RetroPlatform.PSV;
                }
                evidence.Match = "普通 zip（不是 PSV 的 VPK 布局）";
                return RetroPlatform.None;
            }
            if (StartsWith(head, "RVZ\x01") || StartsWith(head, "WIA\x01") ||
                StartsWith(head, "WBFS"))
            {
                evidence.Container = "Dolphin";
                evidence.Match = "Dolphin 压缩容器（RVZ/WIA/WBFS）";
                evidence.Confidence = 80;
                return RetroPlatform.GameCube;
            }
            if (len >= 4 && BE32(head, 0) == 0xB10BC001u)
            {
                evidence.Container = "GCZ";
                evidence.Match = "0x00 01 C0 0B B1 (GCZ)";
                evidence.Confidence = 80;
                return RetroPlatform.GameCube;
            }

            /* ---------------------------------------------------------- 固定盘头 */

            if (len >= 0x20 && BE32(ReadAt(path, 0x1C, 4), 0) == 0xC2339F3Du)
            {
                evidence.Container = "ISO";
                evidence.Match = "0x1C C2 33 9F 3D（GC 盘头）";
                evidence.Confidence = 100;
                return RetroPlatform.GameCube;
            }
            if (len >= 0x1C && BE32(ReadAt(path, 0x18, 4), 0) == 0x5D1C9EA3u)
            {
                evidence.Container = "ISO";
                evidence.Match = "0x18 5D 1C 9E A3（Wii 盘头）";
                evidence.Confidence = 100;
                return RetroPlatform.Wii;
            }
            if (len >= 0x80C && AsciiAt(path, 0x800, 12) == "PlayStation3")
            {
                string discId = AsciiAt(path, 0x810, 12).Trim();
                evidence.Container = "ISO";
                evidence.Match = "0x800 \"PlayStation3\" + " + discId;
                evidence.Confidence = 100;
                return RetroPlatform.PS3;
            }
            if (len >= 0x8030)
            {
                string xgd = AsciiAt(path, 0x8028, 4);
                if (xgd == "XGD1" || xgd == "XGD2" || xgd == "XGD3")
                {
                    evidence.Container = "ISO";
                    evidence.Match = "0x8028 " + AsciiAt(path, 0x8028, 8);
                    evidence.Confidence = 100;
                    return RetroPlatform.Xbox360;
                }
            }
            if (len == 7835492352L || len == 8738897920L)
            {
                evidence.Container = "ISO";
                evidence.Match = "XGD2/XGD3 固定整盘大小 " + len;
                evidence.Confidence = 90;
                return RetroPlatform.Xbox360;
            }
            for (int i = 0; i < XboxPartitions.Length; i++)
            {
                long p = XboxPartitions[i] + 0x10000L;
                if (len >= p + 20 && AsciiAt(path, p, 20) == "MICROSOFT*XBOX*MEDIA")
                {
                    evidence.Container = "ISO";
                    evidence.Match = string.Format(CultureInfo.InvariantCulture,
                        "0x{0:X} MICROSOFT*XBOX*MEDIA（XDVDFS）", p);
                    evidence.Confidence = 100;
                    return RetroPlatform.Xbox;
                }
            }

            /* ---------------------------------------------------------- 光盘内容 */

            DiscImage img = null;
            string openError;
            if (DiscImage.IsDiscExtension(ext))
            {
                img = DiscImage.Open(path, out openError);
                if (img == null) evidence.Match = "容器打不开：" + openError;
            }
            if (img != null)
            {
                try
                {
                    evidence.Container = img.Container;
                    RetroPlatform p = IdentifyDiscContent(img, evidence);
                    if (p != RetroPlatform.None) return p;
                }
                finally { img.Dispose(); }
            }

            /* ---------------------------------------------------------- 无歧义扩展名兜底 */
            switch (ext)
            {
                case ".pbp":
                    evidence.Match = evidence.Match.Length > 0 ? evidence.Match : "PBP 扩展名";
                    evidence.Confidence = 60;
                    return RetroPlatform.PSP;
                case ".xiso":
                    evidence.Match = "XISO 扩展名（XDVDFS 裁剪镜像），但未找到卷描述符";
                    evidence.Confidence = 60;
                    return RetroPlatform.Xbox;
                case ".wud":
                case ".wux":
                case ".wua":
                    evidence.Match = evidence.Match.Length > 0 ? evidence.Match : "WiiU 扩展名";
                    evidence.Confidence = 50;
                    return RetroPlatform.WiiU;
                case ".gdi":
                    evidence.Match = evidence.Match.Length > 0 ? evidence.Match : "GDI 扩展名";
                    evidence.Confidence = 50;
                    return RetroPlatform.Dreamcast;
                case ".cso":
                    evidence.Match = evidence.Match.Length > 0 ? evidence.Match : "CSO 扩展名";
                    evidence.Confidence = 50;
                    return RetroPlatform.PSP;
                case ".vpk":
                    evidence.Match = "VPK 扩展名";
                    evidence.Confidence = 50;
                    return RetroPlatform.PSV;
                case ".m3u":
                    if (M3uLooksLikeX68000(path))
                    {
                        evidence.Match = "m3u 引用了 .dim/.xdf/.hdm 等 X68000 软盘/硬盘镜像";
                        evidence.Confidence = 80;
                        return RetroPlatform.X68000;
                    }
                    evidence.Match = "m3u 扩展名";
                    evidence.Confidence = 30;
                    return RetroPlatform.None;
            }
            if (evidence.Match.Length == 0) evidence.Match = "盘面没有可识别的机种标识";
            return RetroPlatform.None;
        }

        // -------------------------------------------------------------- 光盘内容

        private static RetroPlatform IdentifyDiscContent(DiscImage img, DiscEvidence ev)
        {
            byte[] sec = new byte[2048];
            string s0 = img.ReadSector(0, sec) ? Ascii(sec, 0, 2048) : "";

            /* 3DO（OperaFS）：扇区 0 用户数据开头是 01 5A 5A 5A 5A 5A 01，
               +0x28 是卷标识 "CD-ROM"。3DO 盘不实现 ISO9660，所以必须在 PVD 检查之前判。 */
            if (img.ReadSector(0, sec) && sec.Length >= 0x30 &&
                sec[0] == 0x01 && sec[1] == 0x5A && sec[2] == 0x5A && sec[3] == 0x5A &&
                sec[4] == 0x5A && sec[5] == 0x5A && sec[6] == 0x01 &&
                Ascii(sec, 0x28, 6) == "CD-ROM")
            {
                ev.Match = "扇区 0 用户数据 = 01 5A×5 01 + +0x28 CD-ROM（3DO OperaFS）";
                ev.Confidence = 100;
                return RetroPlatform.ThreeDo;
            }

            /* m3u/RVZ 等容器套一层时，GC/Wii 盘头在解出来的数据里（不在原文件 0x1C）。 */
            if (img.ReadSector(0, sec) && sec.Length >= 0x20)
            {
                if (sec[0x1C] == 0xC2 && sec[0x1D] == 0x33 && sec[0x1E] == 0x9F && sec[0x1F] == 0x3D)
                {
                    ev.Match = "数据 0x1C C2 33 9F 3D（GC 盘头）";
                    ev.Confidence = 100;
                    return RetroPlatform.GameCube;
                }
                if (sec[0x18] == 0x5D && sec[0x19] == 0x1C && sec[0x1A] == 0x9E && sec[0x1B] == 0xA3)
                {
                    ev.Match = "数据 0x18 5D 1C 9E A3（Wii 盘头）";
                    ev.Confidence = 100;
                    return RetroPlatform.Wii;
                }
            }

            /* Saturn / Dreamcast 的 IP.BIN 在数据轨第 0 扇区用户数据开头。 */
            if (s0.StartsWith("SEGA SEGASATURN", StringComparison.Ordinal))
            {
                ev.Match = "扇区 0 IP.BIN = SEGA SEGASATURN";
                ev.Confidence = 100;
                return RetroPlatform.SS;
            }
            if (s0.IndexOf("SEGA SEGAKATANA", StringComparison.Ordinal) >= 0)
            {
                ev.Match = "扇区 0 IP.BIN = SEGA SEGAKATANA";
                ev.Confidence = 100;
                return RetroPlatform.Dreamcast;
            }
            if (s0.IndexOf("SEGADISCSYSTEM", StringComparison.Ordinal) >= 0)
            {
                ev.Match = "扇区 0 = SEGADISCSYSTEM（Mega CD，本前端未接）";
                return RetroPlatform.None;
            }

            /* PCE CD：数据轨第 1 扇区用户数据 +0x20 = "PC Engine CD-ROM SYSTEM"。 */
            if (img.ReadSector(1, sec))
            {
                string s1 = Ascii(sec, 0, 2048);
                if (s1.IndexOf("PC Engine CD-ROM SYSTEM", StringComparison.Ordinal) >= 0)
                {
                    ev.Match = "扇区 1 +0x20 = PC Engine CD-ROM SYSTEM";
                    ev.Confidence = 100;
                    return RetroPlatform.PceCd;
                }
            }

            /* PVD 在 LBA16：PVD+0 类型 1、+1 "CD001"、+8 sysid、+40 volid。 */
            if (!img.ReadSector(16, sec) || sec[0] != 1 || Ascii(sec, 1, 5) != "CD001")
            {
                /* 没有 PVD 的盘：GD-ROM 的数据轨可能不在 LBA0，扫前 4 MB 找 DC IP.BIN。 */
                if (ScanFor(img, "SEGA SEGAKATANA", 4L * 1024 * 1024))
                {
                    ev.Match = "前 4 MB 内找到 SEGA SEGAKATANA（GD-ROM 轨道偏移）";
                    ev.Confidence = 80;
                    return RetroPlatform.Dreamcast;
                }
                if (ScanFor(img, "PC Engine CD-ROM SYSTEM", 4L * 1024 * 1024))
                {
                    ev.Match = "前 4 MB 内找到 PC Engine CD-ROM SYSTEM";
                    ev.Confidence = 70;
                    return RetroPlatform.PceCd;
                }
                ev.Match = (ev.Match.Length > 0 ? ev.Match + "；" : "") + "LBA16 没有 ISO9660 PVD";
                return RetroPlatform.None;
            }

            string sysId = Ascii(sec, 8, 32).Trim();
            string volId = Ascii(sec, 40, 32).Trim();
            ev.SystemId = sysId;
            ev.VolumeId = volId;

            if (volId == "PS3VOLUME")
            {
                ev.Match = "PVD volid = PS3VOLUME";
                ev.Confidence = 100;
                return RetroPlatform.PS3;
            }
            if (volId.StartsWith("XGD", StringComparison.Ordinal))
            {
                ev.Match = "PVD volid = " + volId;
                ev.Confidence = 100;
                return RetroPlatform.Xbox360;
            }
            if (sysId == "PSP GAME" || volId == "PSP GAME")
            {
                ev.Match = "PVD sysid = PSP GAME";
                ev.Confidence = 100;
                return RetroPlatform.PSP;
            }
            if (sysId == "SEGA SEGASATURN")
            {
                ev.Match = "PVD sysid = SEGA SEGASATURN";
                ev.Confidence = 100;
                return RetroPlatform.SS;
            }
            if (sysId == "SEGA SEGAKATANA")
            {
                ev.Match = "PVD sysid = SEGA SEGAKATANA";
                ev.Confidence = 100;
                return RetroPlatform.Dreamcast;
            }

            IsoRoot root = IsoRoot.Read(img, sec);
            ev.RootEntries = root.NamesCsv();

            if (root.Has("PSP_GAME"))
            {
                ev.Match = "根目录 PSP_GAME";
                ev.Confidence = 100;
                return RetroPlatform.PSP;
            }
            if (root.Has("PS3_DISC.SFB") || root.Has("PS3_GAME"))
            {
                ev.Match = "根目录 " + (root.Has("PS3_DISC.SFB") ? "PS3_DISC.SFB" : "PS3_GAME");
                ev.Confidence = 100;
                return RetroPlatform.PS3;
            }
            if (sysId == "PLAYSTATION")
            {
                string cnf = root.ReadText("SYSTEM.CNF");
                if (cnf.IndexOf("BOOT2", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    ev.Match = "PVD sysid=PLAYSTATION + SYSTEM.CNF BOOT2";
                    ev.Confidence = 100;
                    return RetroPlatform.PS2;
                }
                if (cnf.IndexOf("BOOT", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    ev.Match = "PVD sysid=PLAYSTATION + SYSTEM.CNF BOOT";
                    ev.Confidence = 100;
                    return RetroPlatform.PS;
                }
                ev.Match = "PVD sysid=PLAYSTATION（没有 SYSTEM.CNF，按 PS1）";
                ev.Confidence = 60;
                return RetroPlatform.PS;
            }

            /* X68000：Human68k 的系统文件是盘面结构，不是文件内容字符串。 */
            if (root.Has("HUMAN.SYS") && (root.Has("COMMAND.X") || root.Has("AUTOEXEC.BAT")))
            {
                ev.Match = "根目录 HUMAN.SYS + COMMAND.X/AUTOEXEC.BAT（Human68k）";
                ev.Confidence = 90;
                return RetroPlatform.X68000;
            }
            /* NeoGeo CD：卷标 _VFS + ABS.TXT/CPY.TXT 结构（低置信，无样盘验证）。 */
            if (volId.EndsWith("_VFS", StringComparison.OrdinalIgnoreCase) ||
                (root.Has("ABS.TXT") && root.Has("CPY.TXT")))
            {
                ev.Match = "卷标/根目录符合 NeoGeo CD（" + volId + "）";
                ev.Confidence = 60;
                return RetroPlatform.NeoGeo;
            }

            /* PS1 授权区兜底：LBA4 用户数据 +0x0A = "Licensed  by" + Sony 字样。 */
            if (img.ReadSector(4, sec))
            {
                string s4 = Ascii(sec, 0, 2048);
                if (s4.IndexOf("Licensed  by", StringComparison.Ordinal) >= 0 &&
                    s4.IndexOf("Sony Computer Entertainment", StringComparison.Ordinal) >= 0)
                {
                    ev.Match = "LBA4 授权区 Licensed by Sony";
                    ev.Confidence = 80;
                    return RetroPlatform.PS;
                }
            }

            /* 有 PVD 但 sysid/volid/根目录都不认识：不再按扩展名猜 PSP。 */
            ev.Match = (ev.Match.Length > 0 ? ev.Match + "；" : "") +
                "PVD sysid=[" + sysId + "] volid=[" + volId + "] 未匹配";
            return RetroPlatform.None;
        }

        private static bool ScanFor(DiscImage img, string needle, long limitBytes)
        {
            byte[] sec = new byte[2048];
            long sectors = Math.Min(img.SectorCount, limitBytes / 2048);
            for (long i = 0; i < sectors; i++)
            {
                if (!img.ReadSector(i, sec)) break;
                if (Ascii(sec, 0, 2048).IndexOf(needle, StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        // -------------------------------------------------------------- CHD

        private static RetroPlatform IdentifyChd(string path, DiscEvidence ev)
        {
            DiscImage img = null;
            string error;
            img = DiscImage.Open(path, out error);
            if (img == null)
            {
                RetroPlatform byChdman0 = IdentifyChdFirstHunkByChdman(path, ev);
                if (byChdman0 != RetroPlatform.None) return byChdman0;
                ev.Match = "CHD 打不开：" + error;
                return RetroPlatform.None;
            }
            try
            {
                byte[] sec = new byte[2048];
                if (!img.ReadSector(16, sec))
                {
                    /* LZMA / CD 专用压缩（cdlz/cdzl/cdfl）内置解码器读不了：
                       用 chdman 只抽第一个 hunk（几 KB），识别盘面特征（例如 3DO OperaFS）。 */
                    RetroPlatform byChdman = IdentifyChdFirstHunkByChdman(path, ev);
                    if (byChdman != RetroPlatform.None) return byChdman;
                    ev.Match = "CHD 前 4 个 hunk 无法解码（LZMA/CD 专用压缩），请转 CUE 或安装 chdman";
                    return RetroPlatform.None;
                }
                RetroPlatform p = IdentifyDiscContent(img, ev);
                if (p == RetroPlatform.None && ev.Match.Length == 0)
                    ev.Match = "CHD 解码后未找到盘面标识";
                return p;
            }
            finally { img.Dispose(); }
        }

        /// <summary>
        /// 内置 CHD 解码失败时，用 chdman extractraw 只抽第一个 hunk（19,584 B），
        /// 在原始扇区里找 3DO OperaFS 签名（01 5A 5A 5A 5A 5A 01 + +0x28 "CD-ROM"）。
        /// 只用于识别，不写回、不改用户文件；临时文件用完即删。
        /// </summary>
        private static RetroPlatform IdentifyChdFirstHunkByChdman(string path, DiscEvidence ev)
        {
            string chdman = DiscImageConverter.FindChdman();
            if (string.IsNullOrEmpty(chdman)) return RetroPlatform.None;
            string temp = Path.Combine(Path.GetTempPath(), "rt-chdhunk-" + Guid.NewGuid().ToString("N") + ".bin");
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(chdman,
                    "extractraw -i \"" + path + "\" -o \"" + temp + "\" -f -isb 0 -ib 19584");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(20000))
                    {
                        try { p.Kill(); } catch { }
                        return RetroPlatform.None;
                    }
                    if (p.ExitCode != 0) return RetroPlatform.None;
                }
                if (!File.Exists(temp)) return RetroPlatform.None;
                byte[] head = new byte[4096];
                int n;
                using (FileStream fs = File.OpenRead(temp)) n = fs.Read(head, 0, head.Length);
                for (int off = 0; off + 0x30 <= n; off++)
                {
                    if (head[off] == 0x01 &&
                        head[off + 1] == 0x5A && head[off + 2] == 0x5A && head[off + 3] == 0x5A &&
                        head[off + 4] == 0x5A && head[off + 5] == 0x5A && head[off + 6] == 0x01 &&
                        Ascii(head, off + 0x28, 6) == "CD-ROM")
                    {
                        ev.Match = "CHD（chdman 抽首 hunk）偏移 0x" + off.ToString("X") +
                            " = 01 5A×5 01 + +0x28 CD-ROM（3DO OperaFS）";
                        ev.Confidence = 90;
                        return RetroPlatform.ThreeDo;
                    }
                }
            }
            catch { }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }
            return RetroPlatform.None;
        }

        // -------------------------------------------------------------- 工具

        private static bool M3uLooksLikeX68000(string path)
        {
            try
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(path)) ?? "";
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = raw.Trim().TrimStart('\uFEFF');
                    if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                    string ext = Path.GetExtension(line).ToLowerInvariant();
                    return ext == ".dim" || ext == ".xdf" || ext == ".hdm" || ext == ".hdf" ||
                        ext == ".d88" || ext == ".88d" || ext == ".2hd" || ext == ".dup";
                }
            }
            catch { }
            return false;
        }

        private static bool ZipHasVitaLayout(string path)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path))
                using (ZipArchive za = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    bool sfo = false, eboot = false;
                    foreach (ZipArchiveEntry e in za.Entries)
                    {
                        string n = e.FullName.Replace('\\', '/').ToLowerInvariant();
                        if (n == "sce_sys/param.sfo") sfo = true;
                        else if (n == "eboot.bin") eboot = true;
                    }
                    return sfo && eboot;
                }
            }
            catch { return false; }
        }

        private static byte[] ReadAt(string path, long offset, int len)
        {
            using (FileStream fs = File.OpenRead(path))
            {
                if (offset < 0 || offset + len > fs.Length) throw new EndOfStreamException();
                fs.Seek(offset, SeekOrigin.Begin);
                byte[] b = new byte[len];
                int got = 0;
                while (got < len)
                {
                    int n = fs.Read(b, got, len - got);
                    if (n <= 0) throw new EndOfStreamException();
                    got += n;
                }
                return b;
            }
        }

        private static string AsciiAt(string path, long offset, int len)
        {
            try { return Ascii(ReadAt(path, offset, len), 0, len); }
            catch { return ""; }
        }

        internal static string Ascii(byte[] b, int offset, int len)
        {
            if (b == null) return "";
            int end = Math.Min(b.Length, offset + len);
            StringBuilder sb = new StringBuilder(Math.Max(0, end - offset));
            for (int i = offset; i < end; i++)
            {
                byte c = b[i];
                sb.Append(c >= 32 && c < 127 ? (char)c : '.');
            }
            return sb.ToString();
        }

        private static bool StartsWith(byte[] b, string s)
        {
            if (b == null || b.Length < s.Length) return false;
            for (int i = 0; i < s.Length; i++)
            {
                if (b[i] != (byte)s[i]) return false;
            }
            return true;
        }

        private static uint BE32(byte[] b, int o)
        {
            return (uint)((b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]);
        }

        private static uint LE32(byte[] b, int o)
        {
            return (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));
        }
    }

    /// <summary>ISO9660 根目录（只读顶层，用于判断 PSP_GAME / HUMAN.SYS / SYSTEM.CNF 等）。</summary>
    internal sealed class IsoRoot
    {
        private sealed class Entry
        {
            public string Name;
            public long Extent;
            public long Size;
        }

        private readonly Dictionary<string, Entry> _map =
            new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        private readonly DiscImage _img;

        private IsoRoot(DiscImage img) { _img = img; }

        public static IsoRoot Read(DiscImage img, byte[] pvd)
        {
            IsoRoot r = new IsoRoot(img);
            try
            {
                long extent = LE32(pvd, 156 + 2);
                long size = LE32(pvd, 156 + 10);
                long sectors = (size + 2047) / 2048;
                byte[] sec = new byte[2048];
                for (long i = 0; i < sectors; i++)
                {
                    if (!img.ReadSector(extent + i, sec)) break;
                    r.ParseSector(sec);
                }
            }
            catch { }
            return r;
        }

        private void ParseSector(byte[] sec)
        {
            int off = 0;
            while (off + 34 <= sec.Length)
            {
                int len = sec[off];
                if (len == 0)
                {
                    /* 记录不跨扇区：跳到下一个 2048 边界。 */
                    off = ((off / 2048) + 1) * 2048;
                    continue;
                }
                if (off + len > sec.Length || len < 34) break;
                int nameLen = sec[off + 32];
                if (nameLen <= 0 || off + 33 + nameLen > sec.Length) break;
                string name = Encoding.ASCII.GetString(sec, off + 33, nameLen);
                if (name.Length > 0 && name[0] > (char)1)
                {
                    int semi = name.IndexOf(';');
                    if (semi >= 0) name = name.Substring(0, semi);
                    Entry e = new Entry
                    {
                        Name = name,
                        Extent = LE32(sec, off + 2),
                        Size = LE32(sec, off + 10)
                    };
                    if (!_map.ContainsKey(name)) _map[name] = e;
                }
                off += len;
            }
        }

        public bool Has(string name)
        {
            return _map.ContainsKey(name);
        }

        public string NamesCsv()
        {
            List<string> names = new List<string>();
            foreach (KeyValuePair<string, Entry> kv in _map) names.Add(kv.Key);
            names.Sort(StringComparer.OrdinalIgnoreCase);
            if (names.Count > 16)
            {
                names = names.GetRange(0, 16);
                names.Add("…");
            }
            return string.Join(",", names.ToArray());
        }

        /// <summary>读根目录里的一个小文本文件（SYSTEM.CNF 等）。</summary>
        public string ReadText(string name)
        {
            Entry e;
            if (!_map.TryGetValue(name, out e) || e.Size <= 0 || e.Size > 256 * 1024) return "";
            try
            {
                long sectors = (e.Size + 2047) / 2048;
                byte[] all = new byte[sectors * 2048];
                byte[] sec = new byte[2048];
                for (long i = 0; i < sectors; i++)
                {
                    if (!_img.ReadSector(e.Extent + i, sec)) break;
                    Buffer.BlockCopy(sec, 0, all, (int)(i * 2048), 2048);
                }
                return Encoding.ASCII.GetString(all, 0, (int)e.Size);
            }
            catch { return ""; }
        }

        private static uint LE32(byte[] b, int o)
        {
            return (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));
        }
    }
}
