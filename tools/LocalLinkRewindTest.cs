using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 联机自动关倒带的策略回归：GBA LinkForm、NDS 本地无线、3DS UDS 本地房间任一开启时，
    /// ApplyRewindFor 必须把运行时 _rewindEnabled 和当前机种持久值同时关掉，热键闸也返回 blocked。
    /// 只构造不显示窗口的 MainForm（无 ROM），不发音频、不启动游戏核心。
    /// </summary>
    internal static class LocalLinkRewindTest
    {
        private static readonly BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
        private static int fails;
        private static int passes;

        private static void Check(string name, bool ok)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
            if (ok) passes++; else fails++;
        }

        [STAThread]
        private static int Main()
        {
            Application.EnableVisualStyles();
            MainForm f = new MainForm(null, null, true);
            try
            {
                Type t = typeof(MainForm);
                FieldInfo platform = t.GetField("_platform", Flags);
                FieldInfo linkMode = t.GetField("_linkMode", Flags);
                FieldInfo ndsRole = t.GetField("_ndsLinkRole", Flags);
                FieldInfo tdRole = t.GetField("_threeDsLinkRole", Flags);
                FieldInfo enabled = t.GetField("_rewindEnabled", Flags);
                FieldInfo rewindOn = t.GetField("_rewindOn", Flags);
                MethodInfo apply = t.GetMethod("ApplyRewindFor", Flags);
                MethodInfo blocked = t.GetMethod("RewindBlockedByLink", Flags);
                MethodInfo localActive = t.GetMethod("LocalLinkActive", Flags);
                Dictionary<string, bool> dict = (Dictionary<string, bool>)rewindOn.GetValue(f);
                dict["gba"] = true; dict["nds"] = true; dict["3ds"] = true;

                // GBA 联机线
                platform.SetValue(f, RetroPlatform.GBA);
                linkMode.SetValue(f, Enum.Parse(typeof(LinkMode), "Host"));
                apply.Invoke(f, new object[] { RetroPlatform.GBA });
                Check("GBA link host: LocalLinkActive", (bool)localActive.Invoke(f, null));
                Check("GBA link host: RewindBlockedByLink", (bool)blocked.Invoke(f, null));
                Check("GBA link host: runtime rewind off", !(bool)enabled.GetValue(f));
                Check("GBA link host: persisted rewind_on_gba=false", dict["gba"] == false);

                // NDS 本地双开（P1/P2）
                platform.SetValue(f, RetroPlatform.NDS);
                linkMode.SetValue(f, Enum.Parse(typeof(LinkMode), "Off"));
                ndsRole.SetValue(f, 1);
                tdRole.SetValue(f, 0);
                dict["nds"] = true;
                apply.Invoke(f, new object[] { RetroPlatform.NDS });
                Check("NDS local P1: LocalLinkActive", (bool)localActive.Invoke(f, null));
                Check("NDS local P1: RewindBlockedByLink", (bool)blocked.Invoke(f, null));
                Check("NDS local P1: runtime rewind off", !(bool)enabled.GetValue(f));
                Check("NDS local P1: persisted rewind_on_nds=false", dict["nds"] == false);
                ndsRole.SetValue(f, 2);
                dict["nds"] = true;
                apply.Invoke(f, new object[] { RetroPlatform.NDS });
                Check("NDS local P2: RewindBlockedByLink", (bool)blocked.Invoke(f, null));
                Check("NDS local P2: runtime rewind off", !(bool)enabled.GetValue(f));

                // 3DS 本地双开（P1/P2）
                platform.SetValue(f, RetroPlatform.ThreeDS);
                ndsRole.SetValue(f, 0);
                tdRole.SetValue(f, 1);
                dict["3ds"] = true;
                apply.Invoke(f, new object[] { RetroPlatform.ThreeDS });
                Check("3DS local P1: LocalLinkActive", (bool)localActive.Invoke(f, null));
                Check("3DS local P1: RewindBlockedByLink", (bool)blocked.Invoke(f, null));
                Check("3DS local P1: runtime rewind off", !(bool)enabled.GetValue(f));
                Check("3DS local P1: persisted rewind_on_3ds=false", dict["3ds"] == false);
                tdRole.SetValue(f, 2);
                dict["3ds"] = true;
                apply.Invoke(f, new object[] { RetroPlatform.ThreeDS });
                Check("3DS local P2: RewindBlockedByLink", (bool)blocked.Invoke(f, null));
                Check("3DS local P2: runtime rewind off", !(bool)enabled.GetValue(f));

                // 关掉联机、重新打开倒带后必须不再 blocked（防止“永久禁用”回归）
                tdRole.SetValue(f, 0);
                dict["3ds"] = true;
                apply.Invoke(f, new object[] { RetroPlatform.ThreeDS });
                Check("solo after link: LocalLinkActive=false", !(bool)localActive.Invoke(f, null));
                Check("solo after link: rewind can be enabled again", (bool)enabled.GetValue(f) && !(bool)blocked.Invoke(f, null));
            }
            catch (Exception ex)
            {
                Console.WriteLine("EXCEPTION " + ex);
                fails++;
            }
            finally
            {
                try { f.Dispose(); } catch { }
            }
            Console.WriteLine("RESULT passes=" + passes + " fails=" + fails);
            return fails == 0 ? 0 : 1;
        }
    }
}
