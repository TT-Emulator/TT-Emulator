using System;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

internal static class TokenDump
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool IsProcessInJob(IntPtr process, IntPtr job, out bool result);
    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(IntPtr token, int cls, IntPtr buf, int len, out int ret);

    private static void Main(string[] args)
    {
        if (args.Length < 1)
        {
            Console.WriteLine("usage: TokenDump <pid>");
            return;
        }

        int pid = int.Parse(args[0]);
        IntPtr h = OpenProcess(0x1000, false, pid);
        if (h == IntPtr.Zero)
        {
            Console.WriteLine("open process failed, error=" + Marshal.GetLastWin32Error());
            return;
        }

        IntPtr tok;
        if (!OpenProcessToken(h, 0x0008, out tok))
        {
            Console.WriteLine("open token failed, error=" + Marshal.GetLastWin32Error());
            CloseHandle(h);
            return;
        }

        Console.WriteLine("pid=" + pid);

        int len;
        IntPtr buf;

        // TokenUser = 1
        len = 0;
        GetTokenInformation(tok, 1, IntPtr.Zero, 0, out len);
        buf = Marshal.AllocHGlobal(len);
        if (GetTokenInformation(tok, 1, buf, len, out len))
        {
            IntPtr sid = Marshal.ReadIntPtr(buf);
            Console.WriteLine("user=" + SidName(sid));
        }
        Marshal.FreeHGlobal(buf);

        // TokenIntegrityLevel = 25
        len = 0;
        GetTokenInformation(tok, 25, IntPtr.Zero, 0, out len);
        buf = Marshal.AllocHGlobal(len);
        if (GetTokenInformation(tok, 25, buf, len, out len))
        {
            IntPtr sid = Marshal.ReadIntPtr(buf);
            Console.WriteLine("integrity=" + SidName(sid) + " (0x" + SidRid(sid).ToString("X") + ")");
        }
        Marshal.FreeHGlobal(buf);

        int ret;
        IntPtr p = Marshal.AllocHGlobal(4);

        int elev = 0;
        if (GetTokenInformation(tok, 20, p, 4, out ret)) elev = Marshal.ReadInt32(p);
        Console.WriteLine("elevated=" + (elev != 0));

        int appc = 0;
        if (GetTokenInformation(tok, 29, p, 4, out ret)) appc = Marshal.ReadInt32(p);
        Console.WriteLine("appcontainer=" + (appc != 0));

        Marshal.FreeHGlobal(p);

        bool inJob;
        if (IsProcessInJob(h, IntPtr.Zero, out inJob))
        {
            Console.WriteLine("inJob=" + inJob);
        }

        // TokenGroups = 2
        len = 0;
        GetTokenInformation(tok, 2, IntPtr.Zero, 0, out len);
        buf = Marshal.AllocHGlobal(len);
        if (GetTokenInformation(tok, 2, buf, len, out len))
        {
            int count = Marshal.ReadInt32(buf);
            Console.WriteLine("groups=" + count);
            IntPtr array = new IntPtr((long)buf + 8);

            for (int i = 0; i < count; i++)
            {
                IntPtr sid = Marshal.ReadIntPtr(array, i * 16);
                string name = SidName(sid);
                if (name.StartsWith("S-1-4-") || name.StartsWith("S-1-15-2-") || name.StartsWith("S-1-16-") ||
                    name.IndexOf("Restricted", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Console.WriteLine("  " + name);
                }
            }
        }
        Marshal.FreeHGlobal(buf);

        CloseHandle(tok);
        CloseHandle(h);
    }

    private static string SidName(IntPtr sid)
    {
        try
        {
            SecurityIdentifier s = new SecurityIdentifier(sid);
            try
            {
                return s.Translate(typeof(NTAccount)).Value;
            }
            catch
            {
                return s.Value;
            }
        }
        catch
        {
            return "?";
        }
    }

    private static int SidRid(IntPtr sid)
    {
        try
        {
            string v = new SecurityIdentifier(sid).Value;
            int idx = v.LastIndexOf('-');
            int rid;
            if (int.TryParse(v.Substring(idx + 1), out rid)) return rid;
        }
        catch
        {
        }
        return -1;
    }
}
