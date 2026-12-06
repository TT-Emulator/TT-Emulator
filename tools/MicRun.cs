using System;
using System.IO;
using RetroTool;
internal static class MicRun {
    static void Log(string s) {
        try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "notes", "mic-crash.log"),
            DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + Environment.NewLine); } catch { }
    }
    [STAThread] static void Main(string[] a) {
        AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) {
            Log("UNHANDLED: " + (e.ExceptionObject == null ? "null" : e.ExceptionObject.ToString()));
        };
        int secs = a.Length > 0 ? int.Parse(a[0]) : 8;
        try {
            var m = DualSenseMic.Instance;
            Log("enable...");
            if (!m.Enable()) { Console.WriteLine("开启失败: " + m.Status); Log("fail: " + m.Status); return; }
            Console.WriteLine("状态: " + m.Status);
            for (int i = 0; i < secs * 2; i++) {
                System.Threading.Thread.Sleep(500);
                Console.WriteLine(string.Format("  {0:0.0}s 包={1} 帧={2} 峰值={3} 待取={4} | {5}",
                    i * 0.5, m.AudioPackets, m.FramesDecoded, m.LastPeak, m.AvailableFrames, m.Status));
            }
            m.Disable();
            Console.WriteLine("结束: " + m.Status);
            Log("done ok");
        } catch (Exception ex) {
            Log("MAIN EX: " + ex);
            Console.WriteLine("异常: " + ex.Message);
        }
    }
}