using System;

namespace RetroTool
{
    /// <summary>联机角色：关闭 / 主机 / 加入。</summary>
    internal enum LinkMode
    {
        Off = 0,
        Host = 1,
        Join = 2
    }

    /// <summary>
    /// 联机参数与派生规则。
    /// 第二台机（加入方）用 _P2 后缀，避免两台写同一个 .sav / .rhs。
    /// </summary>
    internal static class LinkConfig
    {
        public const int DefaultPort = 12345;
        public const string DefaultAddress = "127.0.0.1";
        public const string SecondPlayerSuffix = "_P2";

        public static string Label(LinkMode mode)
        {
            switch (mode)
            {
                case LinkMode.Host:
                    return "主机";
                case LinkMode.Join:
                    return "加入";
                default:
                    return "关闭";
            }
        }

        public static bool IsSecondPlayer(LinkMode mode)
        {
            return mode == LinkMode.Join;
        }

        /// <summary>存档文件名后缀；主机/关闭为空，加入方为 _P2。</summary>
        public static string SaveSuffix(LinkMode mode)
        {
            return IsSecondPlayer(mode) ? SecondPlayerSuffix : "";
        }

        public static string Describe(LinkMode mode, string address, int port)
        {
            if (mode == LinkMode.Host)
            {
                return "联机：主机，监听 " + port;
            }
            if (mode == LinkMode.Join)
            {
                return "联机：加入 " + address + ":" + port;
            }
            return null;
        }
    }
}
