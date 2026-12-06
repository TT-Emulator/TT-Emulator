using System;
using RetroTool;
internal static class BatteryRun {
    [STAThread] static void Main(string[] a) {
        var b = DualSenseBattery.Instance;
        b.Start();
        int secs = a.Length > 0 ? int.Parse(a[0]) : 5;
        for (int i = 0; i < secs * 2; i++) {
            Console.WriteLine(string.Format("  {0:0.0}s  {1}  蓝牙={2}  raw=0x{3:X2}", i * 0.5, b.StatusText, b.IsBluetooth, b.RawStatus));
            System.Threading.Thread.Sleep(500);
        }
        b.Stop();
    }
}