using System;
using System.IO;

namespace RetroTool
{
    internal static class KeyTest
    {
        private static void Main()
        {
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_keytest");
            string path = Path.Combine(dir, "keys.txt");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);

            KeyBindingConfig a = KeyBindingConfig.CreateDefault();
            a.Set(Actions.A, System.Windows.Forms.Keys.Q);
            a.Set(Actions.FastForward, System.Windows.Forms.Keys.OemPipe);
            a.Set(Actions.FrameStep, System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Space);
            a.Save(path);

            KeyBindingConfig b = KeyBindingConfig.Load(path);

            Console.WriteLine("A remap:  " + (b.Get(Actions.A) == System.Windows.Forms.Keys.Q ? "OK" : "FAIL"));
            Console.WriteLine("FF remap: " + (b.Get(Actions.FastForward) == System.Windows.Forms.Keys.OemPipe ? "OK" : "FAIL"));
            Console.WriteLine("B default:" + (b.Get(Actions.B) == System.Windows.Forms.Keys.Z ? "OK" : "FAIL"));
            Console.WriteLine("FrameStep ctrl+space: " + (b.Get(Actions.FrameStep) ==
                (System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Space) ? "OK" : "FAIL"));
            Console.WriteLine("FrameStep name: " + KeyBindingConfig.KeyName(b.Get(Actions.FrameStep)));
            Console.WriteLine("libretro id for Q: " + b.LibretroIdFor(System.Windows.Forms.Keys.Q));

            Directory.Delete(dir, true);
        }
    }
}
