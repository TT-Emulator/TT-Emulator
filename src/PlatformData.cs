using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// 一个机种的“解包/安装/用户数据”目录定义。
    ///
    /// 这些数据都**可以删掉后由官方固件/游戏重新生成**，所以允许搬到用户自选目录：
    ///   · PSV：VPK 安装后的 ux0、压缩包解包缓存；
    ///   · PS3：PKG 安装后的 dev_hdd0/dev_hdd1、savestates、shader 缓存；
    ///   · 3DS：Azahar 的 NAND/SD 用户目录、CIA→CCI 转换输出；
    ///   · Wii U：Cemu 的 MLC/存档（saves\NINTENDO_WII_U）、WUX/WUD→WUA 转换输出；
    ///   · PS1：2048 字节数据镜像展开成 2352 镜像的缓存。
    ///
    /// 固件、BIOS、密钥、系统标题永远不搬。实现方式是 Windows 目录联接（junction），
    /// 核心仍看到原来的路径，不需要改核心。
    /// </summary>
    internal sealed class PlatformDataDef
    {
        /// <summary>稳定 id，与设置页选项卡 id 一致。</summary>
        public readonly string Id;

        /// <summary>界面显示名。</summary>
        public readonly string Label;

        /// <summary>settings.txt 里的键名。</summary>
        public readonly string SettingKey;

        /// <summary>默认根目录名：程序目录\game\&lt;RootFolder&gt;。</summary>
        public readonly string RootFolder;

        /// <summary>程序目录下的源路径（相对），每个都要变成 junction。</summary>
        public readonly string[] LinkSources;

        /// <summary>数据根下的目标子目录（相对），与 LinkSources 一一对应。</summary>
        public readonly string[] LinkTargets;

        /// <summary>转换/解包产物子目录（如 3DS 的 CCI、WiiU 的 WUA）；null = 没有。</summary>
        public readonly string ConvertedFolder;

        public PlatformDataDef(string id, string label, string settingKey, string rootFolder,
            string[] linkSources, string[] linkTargets, string convertedFolder)
        {
            Id = id;
            Label = label;
            SettingKey = settingKey;
            RootFolder = rootFolder;
            LinkSources = linkSources;
            LinkTargets = linkTargets;
            ConvertedFolder = convertedFolder;
        }
    }

    /// <summary>
    /// “需要先解包/安装”的机种数据目录表 + junction 管理 + settings.txt 读写。
    ///
    /// 默认位置：**程序目录\game\&lt;机种&gt;**（用户可在各机种设置页改成任意本机磁盘）。
    /// 旧数据用 robocopy /MOVE 迁移，失败不覆盖源；切换目录时会把旧目标的数据
    /// 一起迁到新目标，不会把旧解包数据留在旧目录里失联。
    /// </summary>
    internal static class PlatformData
    {
        public const string PsvId = "psv";
        public const string Ps3Id = "ps3";
        public const string ThreeDsId = "3ds";
        public const string WiiUId = "wiiu";
        public const string Ps1Id = "ps";

        /// <summary>测试用：覆盖“程序目录”。空 = StorageLayout.BaseDir。</summary>
        internal static string BaseDirOverride;

        /// <summary>测试用：覆盖“程序目录\game”这一层。空 = 程序目录\game。</summary>
        internal static string DefaultRootOverride;

        private static readonly Dictionary<string, string> ConfiguredPaths =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static readonly PlatformDataDef[] Defs = new PlatformDataDef[]
        {
            new PlatformDataDef(PsvId, "PSV", "psvdata", "PSV",
                new[] { @"cores\SONY_PLAYSTATION_VITA\bios\vita3k\ux0" },
                new[] { "ux0" }, null),
            new PlatformDataDef(Ps3Id, "PS3", "ps3data", "PS3",
                new[]
                {
                    @"cores\SONY_PLAYSTATION_3\bios\rpcs3\dev_hdd0",
                    @"cores\SONY_PLAYSTATION_3\bios\rpcs3\dev_hdd1",
                    @"cores\SONY_PLAYSTATION_3\bios\rpcs3\savestates",
                    @"cores\SONY_PLAYSTATION_3\bios\rpcs3\cache"
                },
                new[] { "dev_hdd0", "dev_hdd1", "savestates", "cache" }, null),
            new PlatformDataDef(ThreeDsId, "3DS", "3dsdata", "3DS",
                new[] { @"saves\NINTENDO_3DS\user" },
                new[] { "user" }, "CCI"),
            new PlatformDataDef(WiiUId, "WiiU", "wiiudata", "WiiU",
                new[] { @"saves\NINTENDO_WII_U" },
                new[] { "data" }, "WUA"),
            new PlatformDataDef(Ps1Id, "PS1", "ps1data", "PS1",
                new[] { @"saves\Cache\PS1" },
                new[] { "cache" }, null),
        };

        internal static string BaseDir
        {
            get { return string.IsNullOrEmpty(BaseDirOverride) ? StorageLayout.BaseDir : BaseDirOverride; }
        }

        public static PlatformDataDef Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < Defs.Length; i++)
            {
                if (string.Equals(Defs[i].Id, id, StringComparison.OrdinalIgnoreCase)) return Defs[i];
            }
            return null;
        }

        /// <summary>机种 → 数据目录 id；不需要搬数据的机种返回 null。</summary>
        public static string IdFor(RetroPlatform platform)
        {
            switch (platform)
            {
                case RetroPlatform.PSV: return PsvId;
                case RetroPlatform.PS3: return Ps3Id;
                case RetroPlatform.ThreeDS: return ThreeDsId;
                case RetroPlatform.WiiU: return WiiUId;
                case RetroPlatform.PS: return Ps1Id;
                default: return null;
            }
        }

        public static bool HasDataLocation(RetroPlatform platform)
        {
            return IdFor(platform) != null;
        }

        public static bool IsSettingKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            for (int i = 0; i < Defs.Length; i++)
            {
                if (string.Equals(Defs[i].SettingKey, key, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        public static void Reset()
        {
            ConfiguredPaths.Clear();
        }

        public static void LoadSetting(string key, string value)
        {
            for (int i = 0; i < Defs.Length; i++)
            {
                if (string.Equals(Defs[i].SettingKey, key, StringComparison.OrdinalIgnoreCase))
                {
                    Set(Defs[i].Id, value);
                    return;
                }
            }
        }

        public static void Set(string id, string value)
        {
            if (Find(id) == null) return;
            if (string.IsNullOrWhiteSpace(value))
            {
                ConfiguredPaths.Remove(id);
                return;
            }
            ConfiguredPaths[id] = NormalizePath(value.Trim());
        }

        public static void SetAll(Dictionary<string, string> values)
        {
            Reset();
            if (values == null) return;
            foreach (KeyValuePair<string, string> kv in values) Set(kv.Key, kv.Value);
        }

        public static Dictionary<string, string> Snapshot()
        {
            return new Dictionary<string, string>(ConfiguredPaths, StringComparer.OrdinalIgnoreCase);
        }

        public static void AppendSettings(StringBuilder sb)
        {
            if (sb == null) return;
            for (int i = 0; i < Defs.Length; i++)
            {
                sb.Append(Defs[i].SettingKey).Append('=').Append(Configured(Defs[i].Id) ?? "").Append('\n');
            }
        }

        /// <summary>用户配置的路径；空 = 用默认目录。</summary>
        public static string Configured(string id)
        {
            string value;
            return ConfiguredPaths.TryGetValue(id, out value) ? value : "";
        }

        public static bool IsCustom(string id)
        {
            return !string.IsNullOrEmpty(Configured(id));
        }

        public static string Root(string id)
        {
            PlatformDataDef def = Find(id);
            if (def == null) return "";
            string configured = Configured(id);
            if (!string.IsNullOrWhiteSpace(configured)) return NormalizePath(configured);
            return DefaultRoot(def);
        }

        /// <summary>该机种的默认目录（忽略用户配置）。</summary>
        public static string DefaultRootFor(string id)
        {
            PlatformDataDef def = Find(id);
            return def == null ? "" : DefaultRoot(def);
        }

        private static string DefaultRoot(PlatformDataDef def)
        {
            if (!string.IsNullOrEmpty(DefaultRootOverride))
            {
                return NormalizePath(Path.Combine(DefaultRootOverride, def.RootFolder));
            }
            return NormalizePath(Path.Combine(BaseDir, "game", def.RootFolder));
        }

        /// <summary>转换/解包产物目录（3DS 的 CCI、WiiU 的 WUA）；没有该功能的机种返回根目录。</summary>
        public static string OutputDir(string id)
        {
            PlatformDataDef def = Find(id);
            if (def == null) return "";
            string root = Root(id);
            if (string.IsNullOrEmpty(def.ConvertedFolder)) return root;
            string dir = Path.Combine(root, def.ConvertedFolder);
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static string StatusText(string id)
        {
            PlatformDataDef def = Find(id);
            if (def == null) return "";
            string s = (IsCustom(id) ? "自定义" : "默认") + "：" + Root(id);
            if (!string.IsNullOrEmpty(def.ConvertedFolder))
            {
                s += "\r\n转换输出：" + Path.Combine(Root(id), def.ConvertedFolder);
            }
            return s;
        }

        public static string LinkPath(string id, int index)
        {
            PlatformDataDef def = Find(id);
            if (def == null || index < 0 || index >= def.LinkSources.Length) return "";
            return Path.Combine(BaseDir, def.LinkSources[index]);
        }

        public static string LinkTarget(string id, int index)
        {
            PlatformDataDef def = Find(id);
            if (def == null || index < 0 || index >= def.LinkTargets.Length) return "";
            return Path.Combine(Root(id), def.LinkTargets[index]);
        }

        public static bool ApplyFor(RetroPlatform platform, out string message)
        {
            string id = IdFor(platform);
            if (id == null)
            {
                message = "";
                return true;
            }
            return Apply(id, out message);
        }

        /// <summary>
        /// 把表里所有源目录换成指向数据根的 junction。
        /// 已经指向目标时直接跳过；改了位置时把旧目标的数据迁到新目标；
        /// 源目录有旧数据时迁到目标；目标已有数据时拒绝覆盖。
        /// </summary>
        public static bool Apply(string id, out string message)
        {
            message = "";
            PlatformDataDef def = Find(id);
            if (def == null) return true;

            string root;
            try
            {
                root = Root(id);
                Directory.CreateDirectory(root);
            }
            catch (Exception ex)
            {
                message = "无法创建 " + (def.Label ?? id) + " 数据目录：\r\n" + ex.Message;
                return false;
            }

            List<string> errors = new List<string>();
            for (int i = 0; i < def.LinkSources.Length; i++)
            {
                string source = Path.Combine(BaseDir, def.LinkSources[i]);
                string target = Path.Combine(root, def.LinkTargets[i]);
                string error;
                if (!ApplyLink(source, target, out error))
                {
                    errors.Add(error);
                }
            }

            /* PSV 的解包缓存不是 junction，PsvArchive 直接读这里。 */
            if (string.Equals(id, PsvId, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    string cache = Path.Combine(root, "cache");
                    Directory.CreateDirectory(cache);
                    PsvArchive.CacheRoot = cache;
                }
                catch (Exception ex)
                {
                    errors.Add("无法创建 PSV 解包缓存目录：\r\n" + ex.Message);
                }
            }

            if (errors.Count == 0)
            {
                message = def.Label + " 数据目录：" + root;
                return true;
            }
            StringBuilder sb = new StringBuilder();
            sb.Append(def.Label).Append(" 数据目录有 ").Append(errors.Count)
                .Append(" 项未能切换（其它目录照常）：");
            for (int i = 0; i < errors.Count; i++)
            {
                sb.Append("\r\n\r\n").Append(errors[i]);
            }
            message = sb.ToString();
            return false;
        }

        /// <summary>把一个源目录变成指向 target 的 junction；失败时尽量把数据移回原处。</summary>
        private static bool ApplyLink(string source, string target, out string message)
        {
            message = "";
            string oldLinkTarget = null;
            string movedFrom = null;
            string movedTo = null;
            try
            {
                Directory.CreateDirectory(target);
                oldLinkTarget = ResolveLinkTarget(source);

                if (oldLinkTarget != null)
                {
                    if (SamePath(oldLinkTarget, target)) return true;

                    /* 用户改了位置：旧联接背后的数据要跟着走，不能留在旧目录里失联。 */
                    if (HasEntries(oldLinkTarget))
                    {
                        if (HasEntries(target))
                        {
                            message = "源目录（旧位置）和目标目录都有数据，已停止切换，避免覆盖：\r\n"
                                + "旧位置：" + oldLinkTarget + "\r\n新位置：" + target
                                + "\r\n\r\n请先手工合并，再重新选择。";
                            return false;
                        }
                        string moveError;
                        if (!MoveContents(oldLinkTarget, target, out moveError))
                        {
                            message = "旧位置数据迁移到新位置失败：\r\n" + moveError;
                            return false;
                        }
                        movedFrom = oldLinkTarget;
                        movedTo = target;
                    }
                    RemoveLink(source);
                }
                else if (Directory.Exists(source))
                {
                    if (HasEntries(source))
                    {
                        if (HasEntries(target))
                        {
                            message = "源目录和目标目录都有数据，已停止切换，避免覆盖：\r\n"
                                + "源目录：" + source + "\r\n目标目录：" + target
                                + "\r\n\r\n请先把旧数据合并到目标目录，再重新选择。";
                            return false;
                        }
                        string moveError;
                        if (!MoveContents(source, target, out moveError))
                        {
                            message = "旧数据迁移失败：\r\n" + moveError;
                            return false;
                        }
                        movedFrom = source;
                        movedTo = target;
                    }
                    try
                    {
                        if (Directory.GetFileSystemEntries(source).Length == 0) Directory.Delete(source, true);
                    }
                    catch
                    {
                    }
                }

                Directory.CreateDirectory(Path.GetDirectoryName(source));
                string output;
                int rc = Run(CmdPath, "/c mklink /J \"" + source + "\" \"" + target + "\"", out output);
                if (rc != 0 || !Directory.Exists(source))
                {
                    /* 上次的联接可能是坏的（目标被删/移动）；先清掉再试一次。 */
                    if (IsReparsePoint(source) || Directory.Exists(source))
                    {
                        Run(CmdPath, "/c rmdir \"" + source + "\"", out output);
                        rc = Run(CmdPath, "/c mklink /J \"" + source + "\" \"" + target + "\"", out output);
                    }
                }
                if (rc != 0 || !Directory.Exists(source))
                {
                    /* 失败回滚：把刚搬走的数据移回原处，核心仍能按原路径找到。 */
                    if (movedFrom != null)
                    {
                        string ignored;
                        MoveContents(movedTo, movedFrom, out ignored);
                    }
                    if (oldLinkTarget != null && !Directory.Exists(source))
                    {
                        Run(CmdPath, "/c mklink /J \"" + source + "\" \"" + oldLinkTarget + "\"", out output);
                    }
                    message = "无法创建目录联接（mklink=" + rc + "）：\r\n" + source + "\r\n→ " + target
                        + "\r\n" + output
                        + "\r\n\r\n请确认目标目录在本机磁盘上（不支持网络路径/部分云盘），且程序有写权限。"
                        + (movedFrom != null ? "\r\n已尝试把数据移回原位置。" : "");
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                if (movedFrom != null)
                {
                    string ignored;
                    try { MoveContents(movedTo, movedFrom, out ignored); } catch { }
                }
                message = "设置目录联接失败：\r\n" + source + "\r\n→ " + target + "\r\n" + ex.Message;
                return false;
            }
        }

        private static string NormalizePath(string path)
        {
            try
            {
                string full = Path.GetFullPath(path);
                /* 盘符根（C:\）不能 Trim 成 "C:"，否则 Path.Combine 会变成驱动器相对路径。 */
                if (full.Length > 3) full = full.TrimEnd('\\');
                return full;
            }
            catch
            {
                return path;
            }
        }

        private static bool SamePath(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            return string.Equals(NormalizePath(a), NormalizePath(b), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>目录里是否有任何内容（文件或子目录，包括空子目录）；空目录不算“有数据”。</summary>
        private static bool HasEntries(string dir)
        {
            try
            {
                return Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length > 0;
            }
            catch
            {
                return false;
            }
        }

        private static bool MoveContents(string source, string target, out string error)
        {
            error = "";
            try
            {
                Directory.CreateDirectory(target);
                /* 同一卷优先用 Directory.Move（NTFS 改名，瞬间完成，且保留目录里的 junction/ACL/硬链接）。
                   robocopy /MOVE 会逐文件复制再删除，遇到核心自己建的目录联接可能不保真。 */
                if (!HasEntries(target) && SameVolume(source, target))
                {
                    try
                    {
                        Directory.Delete(target, true);
                        Directory.Move(source, target);
                        return true;
                    }
                    catch
                    {
                        /* 目标被占用/权限不足：退回 robocopy。 */
                        Directory.CreateDirectory(target);
                    }
                }
                string output;
                int rc = Run(RobocopyPath,
                    "\"" + source + "\" \"" + target + "\" /E /MOVE /R:1 /W:1 /NFL /NDL /NJH /NJS /NP",
                    out output);
                if (rc >= 8)
                {
                    error = "robocopy=" + rc + "\r\n" + output;
                    return false;
                }
                try
                {
                    if (Directory.Exists(source) && Directory.GetFileSystemEntries(source).Length == 0)
                    {
                        Directory.Delete(source, true);
                    }
                }
                catch
                {
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool SameVolume(string a, string b)
        {
            try
            {
                return string.Equals(Path.GetPathRoot(Path.GetFullPath(a)),
                    Path.GetPathRoot(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        internal static string ResolveLinkTarget(string path)
        {
            try
            {
                if (!Directory.Exists(path) && !File.Exists(path))
                {
                    /* 坏的联接：Directory.Exists 会返回 false，但路径本身可能仍在。 */
                    if (!IsReparsePoint(path)) return null;
                }
                IntPtr handle = CreateFileW(path, 0,
                    FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                    IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
                if (handle == INVALID_HANDLE_VALUE) return null;
                try
                {
                    StringBuilder sb = new StringBuilder(1024);
                    uint n = GetFinalPathNameByHandleW(handle, sb, (uint)sb.Capacity, 0);
                    if (n == 0) return null;
                    if (n >= sb.Capacity)
                    {
                        sb = new StringBuilder((int)n + 2);
                        n = GetFinalPathNameByHandleW(handle, sb, (uint)sb.Capacity, 0);
                        if (n == 0) return null;
                    }
                    string result = sb.ToString();
                    if (result.StartsWith(@"\\?\UNC\", StringComparison.Ordinal))
                    {
                        result = @"\\" + result.Substring(8);
                    }
                    else if (result.StartsWith(@"\\?\", StringComparison.Ordinal))
                    {
                        result = result.Substring(4);
                    }
                    return NormalizePath(result);
                }
                finally
                {
                    CloseHandle(handle);
                }
            }
            catch
            {
                return null;
            }
        }

        private static bool IsReparsePoint(string path)
        {
            try
            {
                return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
            }
            catch
            {
                return false;
            }
        }

        private static void RemoveLink(string path)
        {
            if (!Directory.Exists(path) && !IsReparsePoint(path)) return;
            Run(CmdPath, "/c rmdir \"" + path + "\"", out _);
        }

        private static string CmdPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"); }
        }

        private static string RobocopyPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "robocopy.exe"); }
        }

        private static int Run(string exe, string args, out string output)
        {
            output = "";
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    string stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    output = (stdout + "\r\n" + stderr).Trim();
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                output = ex.Message;
                return -1;
            }
        }

        private const uint FILE_SHARE_READ = 0x00000001;
        private const uint FILE_SHARE_WRITE = 0x00000002;
        private const uint FILE_SHARE_DELETE = 0x00000004;
        private const uint OPEN_EXISTING = 3;
        private const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
        private static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFileW(string lpFileName, uint dwDesiredAccess, uint dwShareMode,
            IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandleW(IntPtr hFile, StringBuilder lpszFilePath,
            uint cchFilePath, uint dwFlags);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);
    }
}
