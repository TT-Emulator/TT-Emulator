using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// 抓一个进程的所有顶层可见窗口（主窗口 + PAD 副窗口），PrintWindow(PW_RENDERFULLCONTENT)。
    /// 用法：WinShotAll.exe &lt;pid&gt; &lt;outDir&gt;
    /// </summary>
    internal static class WinShotAll
    {
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
        private delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }

        private static readonly List<IntPtr> Windows = new List<IntPtr>();

        private static void Main(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("usage: WinShotAll <pid> <outDir>"); return; }
            uint pid = uint.Parse(args[0]);
            Directory.CreateDirectory(args[1]);
            Windows.Clear();
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                uint p; GetWindowThreadProcessId(h, out p);
                if (p == pid && IsWindowVisible(h)) Windows.Add(h);
                return true;
            }, IntPtr.Zero);
            int n = 0;
            foreach (IntPtr h in Windows)
            {
                StringBuilder sb = new StringBuilder(512);
                GetWindowText(h, sb, sb.Capacity);
                RECT r; GetWindowRect(h, out r);
                int w = Math.Max(1, r.Right - r.Left), hh = Math.Max(1, r.Bottom - r.Top);
                if (w < 40 || hh < 40) continue;
                string name = "win" + (++n) + "-" + Safe(sb.ToString()) + ".png";
                string path = Path.Combine(args[1], name);
                using (Bitmap bmp = new Bitmap(w, hh))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    IntPtr hdc = g.GetHdc();
                    try { PrintWindow(h, hdc, 2); } finally { g.ReleaseHdc(hdc); }
                    bmp.Save(path, ImageFormat.Png);
                }
                Console.WriteLine(path + " " + w + "x" + hh + " title=" + sb);
            }
            Console.WriteLine("windows=" + n);
        }

        private static string Safe(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Length > 40 ? s.Substring(0, 40) : s;
        }
    }
}
