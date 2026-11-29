using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class PsControllerTest
    {
        private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            KeyBindingConfig ps = KeyBindingConfig.CreateDefaultFor("ps");
            Check(ps.Get(Actions.L2) == Keys.Q, "L2 default keyboard = Q");
            Check(ps.Get(Actions.R2) == Keys.E, "R2 default keyboard = E");
            Check(ps.Get(Actions.Stick2Up) == Keys.NumPad8, "right stick up default = NumPad8");
            Check(Actions.LibretroIdFor("ps", Actions.L2) == 12, "L2 libretro id = 12");
            Check(Actions.LibretroIdFor("ps", Actions.R2) == 13, "R2 libretro id = 13");
            Check(Actions.LibretroIdFor("ps", Actions.L3) == 14, "L3 libretro id = 14");
            Check(Actions.LibretroIdFor("ps", Actions.R3) == 15, "R3 libretro id = 15");
            Check(Array.IndexOf(Actions.GameActionsFor("ps"), Actions.L2) >= 0, "PS actions include L2");
            Check(Array.IndexOf(Actions.GameActionsFor("ps"), Actions.Stick2Up) >= 0, "PS actions include right stick");

            KeyBindingConfig ps2 = KeyBindingConfig.CreateDefaultFor("ps", 2);
            Check(ps2.Get(Actions.StickUp) != ps.Get(Actions.StickUp), "2P left stick defaults do not collide with 1P");
            Check(ps2.Get(Actions.Stick2Up) != ps.Get(Actions.Stick2Up), "2P right stick defaults do not collide with 1P");
            Check(Array.IndexOf(Actions.GameActionsFor("ps", 2), Actions.Stick2Right) >= 0, "2P actions include right stick");

            GamepadMapping pad = GamepadMapping.CreateDefault();
            Check(pad.Get(Actions.L2) == GamepadInput.LeftTrigger, "L2 default pad = LT");
            Check(pad.Get(Actions.R2) == GamepadInput.RightTrigger, "R2 default pad = RT");
            Check(pad.Get(Actions.L3) == GamepadInput.LeftStick, "L3 default pad = L3");
            Check(pad.Get(Actions.R3) == GamepadInput.RightStick, "R3 default pad = R3");

            LibretroCore core = new LibretroCore();
            core.UseAudio = false;
            core.SystemDirectory = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "system");
            core.SaveDirectory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "retrotool-ps-input");
            core.Platform = RetroPlatform.PS;
            core.Load(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cores", "SONY_PLAYSTATION", "core", "pcsx_rearmed_libretro.dll"));
            core.Init();
            MethodInfo input = typeof(LibretroCore).GetMethod("OnInputState", Flags);
            core.SetButton(0, 12, true);
            Check((short)input.Invoke(core, new object[] { 0u, 1u, 0u, 12u }) == 1, "core sees L2 id12");
            core.SetButton(0, 12, false);
            core.SetAnalog(0, 1000, -2000, 3000, -4000);
            Check((short)input.Invoke(core, new object[] { 0u, 5u, 0u, 0u }) == 1000, "core left analog X port0");
            Check((short)input.Invoke(core, new object[] { 0u, 5u, 1u, 1u }) == -4000, "core right analog Y port0");
            core.SetAnalog(1, 5000, -6000, 7000, -8000);
            Check((short)input.Invoke(core, new object[] { 1u, 5u, 0u, 0u }) == 5000, "core left analog X port1");
            Check((short)input.Invoke(core, new object[] { 1u, 5u, 1u, 1u }) == -8000, "core right analog Y port1");
            core.Dispose();

            LibretroCore rumbleCore = new LibretroCore();
            int rumblePort = -1;
            ushort rumbleStrength = 0;
            rumbleCore.Rumble += delegate(uint p, uint eff, ushort s)
            {
                rumblePort = (int)p;
                rumbleStrength = s;
            };
            MethodInfo rumble = typeof(LibretroCore).GetMethod("OnRumbleSetState", Flags);
            rumble.Invoke(rumbleCore, new object[] { 0u, 0u, (ushort)1234 });
            Check(rumblePort == 0 && rumbleStrength == 1234, "rumble callback port0 strong");
            rumbleCore.RumbleEnabled = false;
            rumblePort = -1;
            rumble.Invoke(rumbleCore, new object[] { 0u, 0u, (ushort)4321 });
            Check(rumblePort == -1, "rumble disabled ignores callback");
            Console.WriteLine("pad_vibration_no_device=" + Gamepad.SetVibration(0, 0, 0));

            using (KeySettingsForm f = new KeySettingsForm(KeyBindingConfig.CreateDefault(),
                new Dictionary<string, KeyBindingConfig>(StringComparer.OrdinalIgnoreCase) { { "ps", ps } },
                new Dictionary<string, GamepadMapping>(StringComparer.OrdinalIgnoreCase) { { "ps", pad } }))
            {
                f.Show();
                Application.DoEvents();
                TabControl tabs = (TabControl)typeof(KeySettingsForm).GetField("_tabs", Flags).GetValue(f);
                int psIndex = -1;
                for (int i = 0; i < tabs.TabPages.Count; i++)
                {
                    if (string.Equals((string)tabs.TabPages[i].Tag, "ps", StringComparison.Ordinal)) psIndex = i;
                }
                tabs.SelectedIndex = psIndex;
                Application.DoEvents();
                ListBox keys = (ListBox)typeof(KeySettingsForm).GetMethod("KeyListOf", Flags).Invoke(f, new object[] { tabs.TabPages[psIndex] });
                ListBox pads = (ListBox)typeof(KeySettingsForm).GetMethod("PadListOf", Flags).Invoke(f, new object[] { tabs.TabPages[psIndex] });
                Console.WriteLine("key_items=" + keys.Items.Count + " pad_items=" + pads.Items.Count);
                bool l2 = false, r2 = false, rs = false;
                foreach (object o in keys.Items)
                {
                    string s = o.ToString();
                    if (s.Contains("L2")) l2 = true;
                    if (s.Contains("R2")) r2 = true;
                    if (s.Contains("右摇杆")) rs = true;
                }
                Check(l2, "key list has L2");
                Check(r2, "key list has R2");
                Check(rs, "key list has right stick");
                using (Bitmap bmp = new Bitmap(f.Width, f.Height))
                {
                    f.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                    System.IO.Directory.CreateDirectory("screenshots");
                    bmp.Save("screenshots\\ps-controller-keys.png", ImageFormat.Png);
                }
                ComboBox playerBox = null;
                foreach (Control c in tabs.TabPages[psIndex].Controls) if (c.Name == "playerBox") playerBox = c as ComboBox;
                if (playerBox != null)
                {
                    playerBox.SelectedIndex = 1;
                    Application.DoEvents();
                    ListBox keys2 = (ListBox)typeof(KeySettingsForm).GetMethod("KeyListOf", Flags).Invoke(f, new object[] { tabs.TabPages[psIndex] });
                    bool rs2 = false;
                    foreach (object o in keys2.Items) if (o.ToString().Contains("右摇杆")) rs2 = true;
                    Check(rs2, "2P key list has right stick");
                    using (Bitmap bmp = new Bitmap(f.Width, f.Height))
                    {
                        f.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                        bmp.Save("screenshots\\ps-controller-keys-2p.png", ImageFormat.Png);
                    }
                }
                f.Close();
            }
            Console.WriteLine("fails=" + _fails);
            Environment.ExitCode = _fails == 0 ? 0 : 1;
        }

        private static int _fails;
        private static void Check(bool ok, string name)
        {
            Console.WriteLine((ok ? "[ok]   " : "[FAIL] ") + name);
            if (!ok) _fails++;
        }
    }
}
