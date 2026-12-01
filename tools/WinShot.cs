using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace RetroTool
{
    /// <summary>
    /// 抓取指定进程主窗口的截图（PrintWindow，能抓到被其它窗口遮住的窗口，不抢焦点、不置顶）。
    /// 用途：AI 验收时自己读调试模式 HUD 上的 fps/max/核心/拷贝/位块/绘制，不需要用户汇报数字。
    ///
    /// 用法：
    ///   WinShot.exe &lt;进程名或 pid&gt; [输出目录] [张数] [间隔毫秒]
    /// 例：
    ///   WinShot.exe RetroTool screenshots\live 5 2000
    /// </summary>
    internal static class WinShot
    {
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        private static string Shot(IntPtr hWnd, string path, uint flags)
        {
            RECT r;
            GetWindowRect(hWnd, out r);
            int w = Math.Max(1, r.Right - r.Left);
            int h = Math.Max(1, r.Bottom - r.Top);
            using (Bitmap bmp = new Bitmap(w, h))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                IntPtr hdc = g.GetHdc();
                try
                {
                    PrintWindow(hWnd, hdc, flags);
                }
                finally
                {
                    g.ReleaseHdc(hdc);
                }
                bmp.Save(path, ImageFormat.Png);
            }
            return w + "x" + h;
        }

        private static Process Find(string target)
        {
            int pid;
            if (int.TryParse(target, out pid))
            {
                try { return Process.GetProcessById(pid); } catch { return null; }
            }
            foreach (Process p in Process.GetProcessesByName(target))
            {
                if (p.MainWindowHandle != IntPtr.Zero) return p;
            }
            return null;
        }

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.WriteLine("usage: WinShot <processName|pid> [outDir] [count] [intervalMs]");
                return;
            }
            string outDir = args.Length > 1 ? args[1] : Path.Combine(Directory.GetCurrentDirectory(), "screenshots", "live");
            int count = args.Length > 2 ? Math.Max(1, int.Parse(args[2])) : 1;
            int interval = args.Length > 3 ? Math.Max(0, int.Parse(args[3])) : 1000;
            Directory.CreateDirectory(outDir);
            int saved = 0;
            for (int i = 0; i < count; i++)
            {
                Process p = Find(args[0]);
                if (p == null || p.MainWindowHandle == IntPtr.Zero)
                {
                    Console.WriteLine("no window for " + args[0]);
                    return;
                }
                string path = Path.Combine(outDir, "win-" + DateTime.Now.ToString("HHmmss-fff") + ".png");
                try
                {
                    /* 2 = PW_RENDERFULLCONTENT，能抓到被遮挡的窗口内容 */
                    string size = Shot(p.MainWindowHandle, path, 2);
                    Console.WriteLine(path + " " + size + " title=" + p.MainWindowTitle);
                    saved++;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("shot failed: " + ex.Message);
                }
                if (i + 1 < count) Thread.Sleep(interval);
            }
            Console.WriteLine("saved=" + saved);
        }
    }
}
