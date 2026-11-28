using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace RetroTool
{
    /// <summary>
    /// 按进程抓主窗口（PrintWindow，不抢焦点、不需要窗口在前台）。
    /// 用法：WindowShot.exe --pid 1234 --out shot.png
    /// 300% DPI 下必须 SetProcessDPIAware，否则 PrintWindow 只截到 1/3。
    /// </summary>
    internal static class WindowShot
    {
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll")] private static extern IntPtr GetWindowDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        private static void Main(string[] args)
        {
            int pid = 0;
            long hwndValue = 0;
            string outPath = "window.png";
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--pid") int.TryParse(args[i + 1], out pid);
                else if (args[i] == "--hwnd") long.TryParse(args[i + 1], out hwndValue);
                else if (args[i] == "--out") outPath = args[i + 1];
            }
            SetProcessDPIAware();

            Process p = Process.GetProcessById(pid);
            IntPtr hwnd = hwndValue != 0 ? new IntPtr(hwndValue) : p.MainWindowHandle;
            if (hwnd == IntPtr.Zero) { Console.WriteLine("no main window"); return; }

            RECT r;
            GetWindowRect(hwnd, out r);
            int w = Math.Max(1, r.Right - r.Left);
            int h = Math.Max(1, r.Bottom - r.Top);
            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    IntPtr dc = g.GetHdc();
                    bool ok = PrintWindow(hwnd, dc, 2 /*PW_RENDERFULLCONTENT*/);
                    g.ReleaseHdc(dc);
                    if (!ok)
                    {
                        IntPtr wdc = GetWindowDC(hwnd);
                        using (Graphics g2 = Graphics.FromImage(bmp))
                        {
                            IntPtr dc2 = g2.GetHdc();
                            BitBlt(dc2, 0, 0, w, h, wdc, 0, 0, 0x00CC0020);
                            g2.ReleaseHdc(dc2);
                        }
                        ReleaseDC(hwnd, wdc);
                    }
                }
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
                bmp.Save(outPath, ImageFormat.Png);
            }
            Console.WriteLine("shot " + Path.GetFullPath(outPath) + " " + w + "x" + h);
        }

        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr d, int x, int y, int w, int h,
            IntPtr s, int sx, int sy, int rop);
    }
}
