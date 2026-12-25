using System;
using System.Reflection;
using System.Runtime.InteropServices;

namespace RetroTool
{
    /// <summary>
    /// 机种麦克风开关回归：PCE / PCE CD 必须拒绝 GET_MICROPHONE_INTERFACE，
    /// 其它机种（这里用 3DS 作对照）仍返回 true。
    /// 用法：MicGuardProbe.exe
    /// </summary>
    internal static class MicGuardProbe
    {
        private const uint GET_MICROPHONE_INTERFACE = 75;
        private const uint GET_MICROPHONE_INTERFACE_EXPERIMENTAL = 75u | 0x10000u; // 65611，掩码后仍是 75

        private static int Main()
        {
            int fails = 0;
            MethodInfo env = typeof(LibretroCore).GetMethod("OnEnvironment",
                BindingFlags.NonPublic | BindingFlags.Instance);
            if (env == null) { Console.WriteLine("OnEnvironment not found"); return 2; }

            Check(env, RetroPlatform.Pce, false, ref fails);
            Check(env, RetroPlatform.PceCd, false, ref fails);
            CheckExperimental(env, RetroPlatform.Pce, false, ref fails);
            CheckExperimental(env, RetroPlatform.PceCd, false, ref fails);
            Check(env, RetroPlatform.ThreeDS, true, ref fails);
            Check(env, RetroPlatform.NDS, true, ref fails);
            CheckExperimental(env, RetroPlatform.NDS, true, ref fails);

            Console.WriteLine(fails == 0 ? "RESULT: PASS" : ("RESULT: FAIL (" + fails + ")"));
            return fails == 0 ? 0 : 1;
        }

        private static void Check(MethodInfo env, RetroPlatform platform, bool expected, ref int fails)
        {
            CheckCmd(env, platform, GET_MICROPHONE_INTERFACE, expected, ref fails);
        }

        private static void CheckExperimental(MethodInfo env, RetroPlatform platform, bool expected, ref int fails)
        {
            CheckCmd(env, platform, GET_MICROPHONE_INTERFACE_EXPERIMENTAL, expected, ref fails);
        }

        private static void CheckCmd(MethodInfo env, RetroPlatform platform, uint cmd, bool expected, ref int fails)
        {
            LibretroCore core = new LibretroCore();
            core.Platform = platform;
            IntPtr data = Marshal.AllocHGlobal(512);
            bool got;
            try
            {
                got = (bool)env.Invoke(core, new object[] { cmd, data });
            }
            finally
            {
                Marshal.FreeHGlobal(data);
            }
            bool ok = got == expected;
            Console.WriteLine((ok ? "[ok]   " : "[FAIL] ") + platform + " cmd=" + cmd + " micInterface=" + got + " expected=" + expected);
            if (!ok) fails++;
        }
    }
}
