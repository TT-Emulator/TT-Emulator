using System;
using System.IO;
using System.Text;

namespace RetroTool
{
    internal static class SaveTest
    {
        private static void Main()
        {
            string log = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "savetest.log");
            try
            {
                string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_savetest");
                if (Directory.Exists(root)) Directory.Delete(root, true);

                string path = SaveManager.StatePath(root, "GBA", "test-game", 3);
                byte[] data = new byte[4096];
                new Random(1234).NextBytes(data);

                SaveManager.WriteState(path, data, "mGBA", "0.11-212", "GBA", "test-game", @"D:\x\y.gba", 3);
                byte[] back = SaveManager.ReadState(path);

                bool same = back != null && back.Length == data.Length;
                if (same)
                {
                    for (int i = 0; i < data.Length; i++)
                    {
                        if (data[i] != back[i]) { same = false; break; }
                    }
                }

                Console.WriteLine("state path: " + path);
                Console.WriteLine("file size: " + new FileInfo(path).Length);
                Console.WriteLine("roundtrip: " + (same ? "OK" : "FAILED"));

                Directory.Delete(root, true);
            }
            catch (Exception ex)
            {
                File.WriteAllText(log, ex.ToString(), Encoding.UTF8);
                Console.WriteLine("ERROR: " + ex.GetType().FullName);
                Console.WriteLine("log: " + log);
            }
        }
    }
}
