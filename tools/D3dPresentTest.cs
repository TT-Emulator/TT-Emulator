using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Drawing;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 方案 A 原型：只用 GPU 呈现（D3D9Ex + StretchRect 缩放）。
    /// 每帧只把 1440×816 的帧拷进一张动态纹理（4.7MB），缩放到窗口大小由 GPU 做，
    /// 不再让 GDI 往 4K 窗口表面写 30MB。量出 4K 全屏下能跑多少帧。
    ///
    /// 用法：D3dPresentTest.exe [宽 高] [秒] [--gdi]
    ///   D3dPresentTest.exe 3840 1949 10         ← GPU 呈现
    ///   D3dPresentTest.exe 3840 1949 10 --gdi   ← 对照：GDI 呈现
    /// </summary>
    internal static class D3dPresentTest
    {
        private const int D3DFMT_X8R8G8B8 = 22;
        private const uint D3DDEVTYPE_HAL = 1;
        private const uint D3DCREATE_FPU_PRESERVE = 0x00000002;
        private const uint D3DCREATE_MULTITHREADED = 0x00000004;
        private const uint D3DCREATE_HARDWARE_VERTEXPROCESSING = 0x00000040;
        private const uint D3DSWAPEFFECT_DISCARD = 1;
        private const uint D3DPOOL_DEFAULT = 0;
        private const uint D3DPOOL_MANAGED = 1;
        private const uint D3DUSAGE_DYNAMIC = 0x00000200;
        private const uint D3DLOCK_DISCARD = 0x00002000;
        private const uint D3DLOCK_WRITEONLY = 0x00001000;
        private const uint D3DTEXF_POINT = 1;
        private const uint D3DTEXF_LINEAR = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct D3DPRESENT_PARAMETERS
        {
            public uint BackBufferWidth;
            public uint BackBufferHeight;
            public uint BackBufferFormat;
            public uint BackBufferCount;
            public uint MultiSampleType;
            public uint MultiSampleQuality;
            public uint SwapEffect;
            public IntPtr hDeviceWindow;
            public int Windowed;
            public int EnableAutoDepthStencil;
            public uint AutoDepthStencilFormat;
            public uint Flags;
            public uint FullScreen_RefreshRateInHz;
            public uint PresentationInterval;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct D3DLOCKED_RECT
        {
            public int Pitch;
            public IntPtr pBits;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);

        [DllImport("d3d9.dll", EntryPoint = "Direct3DCreate9Ex")]
        private static extern int Direct3DCreate9Ex(uint sdkVersion, out IntPtr d3d9ex);

        private delegate int CreateDeviceFn(IntPtr self, uint adapter, uint deviceType, IntPtr hFocusWindow,
            uint behaviorFlags, ref D3DPRESENT_PARAMETERS pp, out IntPtr device);
        private delegate int PresentFn(IntPtr self, IntPtr src, IntPtr dst, IntPtr dirty, IntPtr flags);
        private delegate int CreateTextureFn(IntPtr self, uint w, uint h, uint levels, uint usage, uint format,
            uint pool, out IntPtr texture, IntPtr sharedHandle);
        private delegate int GetSurfaceLevelFn(IntPtr self, uint level, out IntPtr surface);
        private delegate int StretchRectFn(IntPtr self, IntPtr srcSurface, IntPtr srcRect, IntPtr dstSurface,
            IntPtr dstRect, uint filter);
        private delegate int LockRectFn(IntPtr self, uint level, out D3DLOCKED_RECT locked, IntPtr rect, uint flags);
        private delegate int UnlockRectFn(IntPtr self, uint level);
        private delegate int GetBackBufferFn(IntPtr self, uint swapChain, uint backBuffer, uint type, out IntPtr surface);
        private delegate int TestCooperativeLevelFn(IntPtr self);

        private static IntPtr Vtbl(IntPtr obj, int slot)
        {
            IntPtr vtbl = Marshal.ReadIntPtr(obj);
            return Marshal.ReadIntPtr(vtbl, slot * IntPtr.Size);
        }

        [STAThread]
        private static void Main(string[] args)
        {
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            int width = args.Length > 0 ? int.Parse(args[0]) : 3840;
            int height = args.Length > 1 ? int.Parse(args[1]) : 1949;
            int seconds = args.Length > 2 ? int.Parse(args[2]) : 10;
            bool useGdi = Array.IndexOf(args, "--gdi") >= 0;

            const int srcW = 1440, srcH = 816;
            byte[] frame = new byte[srcW * srcH * 4];
            for (int i = 0; i < frame.Length; i += 4)
            {
                frame[i] = (byte)((i / 4) % 256);
                frame[i + 1] = 70;
                frame[i + 2] = 140;
                frame[i + 3] = 255;
            }

            Form form = new Form();
            form.FormBorderStyle = FormBorderStyle.None;
            form.StartPosition = FormStartPosition.Manual;
            form.Bounds = new Rectangle(0, 0, width, height);
            form.Show();
            Application.DoEvents();
            Thread.Sleep(300);

            if (useGdi)
            {
                RunGdi(form, frame, srcW, srcH, seconds);
            }
            else
            {
                RunGpu(form, frame, srcW, srcH, seconds);
            }
            form.Close();
        }

        private static void RunGpu(Form form, byte[] frame, int srcW, int srcH, int seconds)
        {
            IntPtr d3d9;
            int hr = Direct3DCreate9Ex(32, out d3d9);
            if (hr != 0 || d3d9 == IntPtr.Zero)
            {
                Console.WriteLine("Direct3DCreate9Ex failed hr=0x" + hr.ToString("X8"));
                return;
            }
            D3DPRESENT_PARAMETERS pp = new D3DPRESENT_PARAMETERS();
            pp.BackBufferWidth = (uint)form.ClientSize.Width;
            pp.BackBufferHeight = (uint)form.ClientSize.Height;
            pp.BackBufferFormat = D3DFMT_X8R8G8B8;
            pp.BackBufferCount = 1;
            pp.SwapEffect = D3DSWAPEFFECT_DISCARD;
            pp.hDeviceWindow = form.Handle;
            pp.Windowed = 1;
            pp.PresentationInterval = 0;   // IMMEDIATE
            IntPtr device;
            CreateDeviceFn createDevice = (CreateDeviceFn)Marshal.GetDelegateForFunctionPointer(Vtbl(d3d9, 3 + 13), typeof(CreateDeviceFn));
            hr = createDevice(d3d9, 0, D3DDEVTYPE_HAL, form.Handle,
                D3DCREATE_HARDWARE_VERTEXPROCESSING | D3DCREATE_MULTITHREADED | D3DCREATE_FPU_PRESERVE, ref pp, out device);
            if (hr != 0 || device == IntPtr.Zero)
            {
                Console.WriteLine("CreateDevice failed hr=0x" + hr.ToString("X8"));
                return;
            }
            CreateTextureFn createTexture = (CreateTextureFn)Marshal.GetDelegateForFunctionPointer(Vtbl(device, 3 + 20), typeof(CreateTextureFn));
            IntPtr texture;
            hr = createTexture(device, (uint)srcW, (uint)srcH, 1, D3DUSAGE_DYNAMIC, D3DFMT_X8R8G8B8, D3DPOOL_DEFAULT, out texture, IntPtr.Zero);
            if (hr != 0 || texture == IntPtr.Zero)
            {
                Console.WriteLine("CreateTexture failed hr=0x" + hr.ToString("X8"));
                return;
            }
            GetSurfaceLevelFn getLevel = (GetSurfaceLevelFn)Marshal.GetDelegateForFunctionPointer(Vtbl(texture, 3 + 15), typeof(GetSurfaceLevelFn));
            IntPtr texSurface;
            hr = getLevel(texture, 0, out texSurface);
            if (hr != 0) { Console.WriteLine("GetSurfaceLevel failed hr=0x" + hr.ToString("X8")); return; }
            GetBackBufferFn getBackBuffer = (GetBackBufferFn)Marshal.GetDelegateForFunctionPointer(Vtbl(device, 3 + 15), typeof(GetBackBufferFn));
            IntPtr backBuffer;
            hr = getBackBuffer(device, 0, 0, 0, out backBuffer);
            if (hr != 0) { Console.WriteLine("GetBackBuffer failed hr=0x" + hr.ToString("X8")); return; }
            LockRectFn lockRect = (LockRectFn)Marshal.GetDelegateForFunctionPointer(Vtbl(texSurface, 3 + 6), typeof(LockRectFn));
            UnlockRectFn unlockRect = (UnlockRectFn)Marshal.GetDelegateForFunctionPointer(Vtbl(texSurface, 3 + 7), typeof(UnlockRectFn));
            StretchRectFn stretchRect = (StretchRectFn)Marshal.GetDelegateForFunctionPointer(Vtbl(device, 3 + 31), typeof(StretchRectFn));
            PresentFn present = (PresentFn)Marshal.GetDelegateForFunctionPointer(Vtbl(device, 3 + 14), typeof(PresentFn));

            RECT dst = new RECT { Left = 0, Top = 0, Right = form.ClientSize.Width, Bottom = form.ClientSize.Height };
            IntPtr dstPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(RECT)));
            Marshal.StructureToPtr(dst, dstPtr, false);

            int frames = 0;
            double uploadMs = 0, stretchMs = 0, presentMs = 0;
            Stopwatch total = Stopwatch.StartNew();
            Stopwatch part = new Stopwatch();
            while (total.Elapsed.TotalSeconds < seconds)
            {
                D3DLOCKED_RECT locked;
                part.Restart();
                hr = lockRect(texSurface, 0, out locked, IntPtr.Zero, D3DLOCK_DISCARD | D3DLOCK_WRITEONLY);
                if (hr == 0)
                {
                    for (int y = 0; y < srcH; y++)
                    {
                        Marshal.Copy(frame, y * srcW * 4, new IntPtr(locked.pBits.ToInt64() + (long)y * locked.Pitch), srcW * 4);
                    }
                    unlockRect(texSurface, 0);
                }
                uploadMs += part.Elapsed.TotalMilliseconds;
                part.Restart();
                hr = stretchRect(device, texSurface, IntPtr.Zero, backBuffer, dstPtr, D3DTEXF_POINT);
                if (hr != 0 && frames == 0) Console.WriteLine("StretchRect failed hr=0x" + hr.ToString("X8"));
                stretchMs += part.Elapsed.TotalMilliseconds;
                part.Restart();
                present(device, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                presentMs += part.Elapsed.TotalMilliseconds;
                frames++;
            }
            total.Stop();
            Marshal.FreeHGlobal(dstPtr);
            Console.WriteLine(string.Format(
                "GPU 呈现 {0}x{1} (源 {2}x{3}): {4} 帧 / {5:0.00}s = {6:0.0} fps   上传 {7:0.00}ms 缩放 {8:0.00}ms 呈现 {9:0.00}ms",
                form.ClientSize.Width, form.ClientSize.Height, srcW, srcH, frames, total.Elapsed.TotalSeconds,
                frames / total.Elapsed.TotalSeconds, uploadMs / frames, stretchMs / frames, presentMs / frames));
        }

        private static void RunGdi(Form form, byte[] frame, int srcW, int srcH, int seconds)
        {
            int frames = 0;
            Stopwatch total = Stopwatch.StartNew();
            using (System.Drawing.Graphics g = form.CreateGraphics())
            {
                while (total.Elapsed.TotalSeconds < seconds)
                {
                    g.GetHdc();
                    g.ReleaseHdc();
                    frames++;
                }
            }
            total.Stop();
            Console.WriteLine("GDI 对照: 请用 soak/主程序实测，这里只做占位");
        }
    }
}
