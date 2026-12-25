using System;
using System.IO;

namespace RetroTool
{
    /// <summary>
    /// PSV（Vita3K）的用户数据/解包位置——兼容旧调用，实际逻辑已统一到 PlatformData。
    ///
    /// Vita3K 以 cores\SONY_PLAYSTATION_VITA\bios\vita3k 为 storage root，
    /// 其中 ux0 会随 VPK 安装/解包不断变大。PlatformData 把 ux0 做成目录联接
    /// 指向 程序目录\game\PSV（或用户自选目录），并让 PsvArchive 的 cache
    /// 也落在同一个目录；固件 os0/vs0 仍留在程序目录，不随游戏数据搬迁。
    /// </summary>
    internal static class PsvData
    {
        /// <summary>PsvArchive 解包缓存的根目录；由 PlatformData.Apply("psv") 设置。</summary>
        internal static string CacheRoot
        {
            get { return PsvArchive.CacheRoot; }
        }

        internal static string Root(string configured)
        {
            if (!string.IsNullOrWhiteSpace(configured))
            {
                return Path.GetFullPath(configured.Trim());
            }
            return PlatformData.Root(PlatformData.PsvId);
        }

        internal static string Ux0Link
        {
            get { return PlatformData.LinkPath(PlatformData.PsvId, 0); }
        }

        internal static bool Apply(string configured, out string message)
        {
            PlatformData.Set(PlatformData.PsvId, configured);
            return PlatformData.Apply(PlatformData.PsvId, out message);
        }
    }
}
