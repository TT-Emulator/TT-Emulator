using System;
using System.Reflection;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class PsRewindTest
    {
        private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("usage: PsRewindTest <cue> <core>"); return; }
            Application.EnableVisualStyles();
            MainForm form = new MainForm(args[0], args[1], false, null, null, 0, true);
            form.Show();
            DateTime until = DateTime.Now.AddSeconds(3);
            while (DateTime.Now < until)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(20);
            }
            long before = (long)typeof(MainForm).GetField("_frameIndex", Flags).GetValue(form);
            int snapshots = ((System.Collections.ICollection)typeof(MainForm).GetField("_snapshots", Flags).GetValue(form)).Count;
            typeof(MainForm).GetMethod("StartRewind", Flags).Invoke(form, null);
            for (int i = 0; i < 8; i++)
            {
                typeof(MainForm).GetMethod("RewindTick", Flags).Invoke(form, null);
                Application.DoEvents();
            }
            long after = (long)typeof(MainForm).GetField("_frameIndex", Flags).GetValue(form);
            typeof(MainForm).GetMethod("StopRewind", Flags).Invoke(form, null);
            Console.WriteLine("before=" + before + " after=" + after + " snapshots=" + snapshots);
            Console.WriteLine((after < before && snapshots > 0) ? "RESULT: PASS" : "RESULT: FAIL");
            form.Close();
            Environment.ExitCode = (after < before && snapshots > 0) ? 0 : 1;
        }
    }
}
