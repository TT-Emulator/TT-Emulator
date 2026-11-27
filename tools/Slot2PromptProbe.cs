using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// 验证“载入 NDS 时弹 Slot-2 询问框”这条交互链路：
//   起 RetroTool.exe <nds>，等窗口标题为「Slot-2 GBA 卡」的对话框出现，
//   打印它有哪些按钮（"插卡并启动/选择…/不插卡/取消"），然后 WM_CLOSE 关掉（= 取消载入）。
// 用法：Slot2PromptProbe.exe <RetroTool.exe> <nds rom> [--accept]
internal static class Slot2PromptProbe
{
    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool PostMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    private const uint WM_CLOSE = 0x0010;
    private const uint BM_CLICK = 0x00F5;

    private static string Text(IntPtr hwnd)
    {
        StringBuilder sb = new StringBuilder(512);
        GetWindowTextW(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static IntPtr FindWindow(uint pid, string title)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr hwnd, IntPtr p)
        {
            uint wpid;
            GetWindowThreadProcessId(hwnd, out wpid);
            if (wpid != pid) return true;
            if (!IsWindowVisible(hwnd)) return true;
            if (title != null && Text(hwnd) != title) return true;
            found = hwnd;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    private static void Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("usage: Slot2PromptProbe <RetroTool.exe> <nds rom> [--accept]");
            return;
        }

        bool accept = Array.IndexOf(args, "--accept") >= 0;
        ProcessStartInfo psi = new ProcessStartInfo(args[0], "\"" + args[1] + "\"");
        psi.UseShellExecute = true;
        Process p = Process.Start(psi);

        IntPtr dlg = IntPtr.Zero;
        for (int i = 0; i < 60 && dlg == IntPtr.Zero; i++)
        {
            Thread.Sleep(200);
            dlg = FindWindow((uint)p.Id, "Slot-2 GBA 卡");
        }

        if (dlg == IntPtr.Zero)
        {
            Console.WriteLine("PROMPT=missing");
        }
        else
        {
            Console.WriteLine("PROMPT=ok");
            StringBuilder names = new StringBuilder();
            EnumChildWindows(dlg, delegate(IntPtr hwnd, IntPtr lp)
            {
                string t = Text(hwnd);
                if (t.Length > 0) names.Append("[").Append(t).Append("]");
                return true;
            }, IntPtr.Zero);
            Console.WriteLine("CONTROLS=" + names);

            if (accept)
            {
                // 点「插卡并启动」（上次插过卡时可用）
                IntPtr btn = IntPtr.Zero;
                EnumChildWindows(dlg, delegate(IntPtr hwnd, IntPtr lp)
                {
                    if (Text(hwnd) == "插卡并启动") { btn = hwnd; return false; }
                    return true;
                }, IntPtr.Zero);
                if (btn != IntPtr.Zero)
                {
                    SendMessageW(btn, BM_CLICK, IntPtr.Zero, IntPtr.Zero);
                    Console.WriteLine("CLICKED=插卡并启动");
                }
                else
                {
                    Console.WriteLine("CLICKED=none");
                }
            }
            else
            {
                PostMessageW(dlg, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                Console.WriteLine("CLOSED=cancel");
            }
        }

        Thread.Sleep(1500);
        bool alive = !p.HasExited;
        Console.WriteLine("ALIVE_AFTER=" + alive);
        if (alive)
        {
            try { p.Kill(); } catch { }
        }
    }
}
