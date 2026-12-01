using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// D3D11 呈现原型（方案 A 的正确版本）。
    /// 最小通路：CreateDXGIFactory2 → CreateSwapChainForHwnd（DXGI_SCALING_STRETCH，
    /// 后台缓冲 = 游戏分辨率 1440×816）→ 每帧 UpdateSubresource 上传 4.7MB → Present。
    /// 缩放由 DWM/GPU 做，CPU 只搬 4.7MB（GDI 那条路在 4K 窗口要搬 30MB）。
    ///
    /// 验收不靠帧率：把帧填成四个象限不同颜色，Present 后从屏幕取色，比对颜色是否正确。
    /// 用法：D3d11PresentTest.exe [宽 高] [秒]
    /// </summary>
    internal static class D3d11PresentTest
    {
        private const int SrcW = 1440, SrcH = 816;

        [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("d3d11.dll")] private static extern int D3D11CreateDevice(
            IntPtr adapter, uint driverType, IntPtr software, uint flags, IntPtr featureLevels, uint featureLevelCount,
            uint sdkVersion, out IntPtr device, out uint featureLevel, out IntPtr context);
        [DllImport("dxgi.dll")] private static extern int CreateDXGIFactory2(uint flags, ref Guid iid, out IntPtr factory);

        [StructLayout(LayoutKind.Sequential)]
        private struct DXGI_SAMPLE_DESC { public uint Count; public uint Quality; }

        [StructLayout(LayoutKind.Sequential)]
        private struct DXGI_SWAP_CHAIN_DESC1
        {
            public uint Width;
            public uint Height;
            public uint Format;              // DXGI_FORMAT_B8G8R8A8_UNORM = 87
            public int Stereo;
            public DXGI_SAMPLE_DESC SampleDesc;
            public uint BufferUsage;         // DXGI_USAGE_RENDER_TARGET_OUTPUT = 32
            public uint BufferCount;
            public uint Scaling;             // DXGI_SCALING_STRETCH = 0
            public uint SwapEffect;          // DXGI_SWAP_EFFECT_FLIP_DISCARD = 4 / DISCARD = 0
            public uint AlphaMode;           // DXGI_ALPHA_MODE_IGNORE = 3
            public uint Flags;
        }

        private delegate int PresentFn(IntPtr self, uint sync, uint flags);
        private delegate int GetBufferFn(IntPtr self, uint index, ref Guid iid, out IntPtr surface);
        private delegate int CreateSwapChainForHwndFn(IntPtr self, IntPtr device, IntPtr hwnd,
            ref DXGI_SWAP_CHAIN_DESC1 desc, IntPtr fullscreenDesc, IntPtr restrict, out IntPtr swapChain);
        private delegate void UpdateSubresourceFn(IntPtr self, IntPtr resource, uint subresource, IntPtr box,
            IntPtr data, uint rowPitch, uint depthPitch);

        private static IntPtr VtblFn(IntPtr obj, int slot)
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
            int seconds = args.Length > 2 ? int.Parse(args[2]) : 6;

            Form form = new Form();
            form.FormBorderStyle = FormBorderStyle.None;
            form.StartPosition = FormStartPosition.Manual;
            form.Bounds = new Rectangle(0, 0, width, height);
            form.Show();
            Application.DoEvents();
            Thread.Sleep(300);

            IntPtr device, context;
            uint featureLevel;
            int hr = D3D11CreateDevice(IntPtr.Zero, 1 /*HARDWARE*/, IntPtr.Zero, 0x20 /*BGRA_SUPPORT*/,
                IntPtr.Zero, 0, 7 /*SDK_VERSION*/, out device, out featureLevel, out context);
            if (hr != 0)
            {
                Console.WriteLine("D3D11CreateDevice 失败 0x" + hr.ToString("X8"));
                return;
            }
            Guid factoryIid = new Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0"); // IDXGIFactory2
            IntPtr factory;
            hr = CreateDXGIFactory2(0, ref factoryIid, out factory);
            if (hr != 0)
            {
                Console.WriteLine("CreateDXGIFactory2 失败 0x" + hr.ToString("X8"));
                return;
            }
            CreateSwapChainForHwndFn createSwapChain = (CreateSwapChainForHwndFn)Marshal.GetDelegateForFunctionPointer(
                VtblFn(factory, 3 + 12), typeof(CreateSwapChainForHwndFn));
            DXGI_SWAP_CHAIN_DESC1 desc = new DXGI_SWAP_CHAIN_DESC1();
            desc.Width = SrcW;
            desc.Height = SrcH;
            desc.Format = 87;            // B8G8R8A8_UNORM
            desc.SampleDesc.Count = 1;
            desc.BufferUsage = 32;       // RENDER_TARGET_OUTPUT
            desc.BufferCount = 2;
            desc.Scaling = 0;            // STRETCH：由 DWM 把 1440×816 放大到窗口
            desc.SwapEffect = 4;         // FLIP_DISCARD
            desc.AlphaMode = 3;          // IGNORE
            IntPtr swapChain;
            hr = createSwapChain(factory, device, form.Handle, ref desc, IntPtr.Zero, IntPtr.Zero, out swapChain);
            if (hr != 0)
            {
                Console.WriteLine("CreateSwapChainForHwnd 失败 0x" + hr.ToString("X8"));
                return;
            }
            PresentFn present = (PresentFn)Marshal.GetDelegateForFunctionPointer(VtblFn(swapChain, 3 + 5), typeof(PresentFn));
            GetBufferFn getBuffer = (GetBufferFn)Marshal.GetDelegateForFunctionPointer(VtblFn(swapChain, 3 + 6), typeof(GetBufferFn));
            UpdateSubresourceFn update = (UpdateSubresourceFn)Marshal.GetDelegateForFunctionPointer(
                VtblFn(context, 3 + 41), typeof(UpdateSubresourceFn));
            Guid texIid = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); // ID3D11Texture2D

            /* 四象限测试图案：左上红、右上绿、左下蓝、右下白 */
            byte[] frame = new byte[SrcW * SrcH * 4];
            for (int y = 0; y < SrcH; y++)
            {
                for (int x = 0; x < SrcW; x++)
                {
                    int i = (y * SrcW + x) * 4;
                    bool right = x >= SrcW / 2, bottom = y >= SrcH / 2;
                    byte b = 0, g = 0, r = 0;
                    if (!right && !bottom) { r = 255; }
                    else if (right && !bottom) { g = 255; }
                    else if (!right && bottom) { b = 255; }
                    else { r = 255; g = 255; b = 255; }
                    frame[i] = b; frame[i + 1] = g; frame[i + 2] = r; frame[i + 3] = 255;
                }
            }
            IntPtr data = Marshal.AllocHGlobal(frame.Length);
            Marshal.Copy(frame, 0, data, frame.Length);

            IntPtr backBuffer = IntPtr.Zero;
            hr = getBuffer(swapChain, 0, ref texIid, out backBuffer);
            if (hr != 0) { Console.WriteLine("GetBuffer 失败 0x" + hr.ToString("X8")); return; }

            int frames = 0;
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < seconds)
            {
                update(context, backBuffer, 0, IntPtr.Zero, data, (uint)(SrcW * 4), 0);
                present(swapChain, 0, 0);
                frames++;
            }
            double fps = frames / sw.Elapsed.TotalSeconds;
            present(swapChain, 1, 0);
            Thread.Sleep(300);
            Application.DoEvents();

            /* 验收：从屏幕取窗口内四个象限的颜色 */
            string probe = ProbeColors(form);
            Console.WriteLine(string.Format("D3D11 呈现 {0}x{1}（后台缓冲 {2}x{3}，STRETCH）: {4} 帧 / {5:0.00}s = {6:0.0} fps",
                form.ClientSize.Width, form.ClientSize.Height, SrcW, SrcH, frames, sw.Elapsed.TotalSeconds, fps));
            Console.WriteLine("取色: " + probe);
            Marshal.FreeHGlobal(data);
            form.Close();
        }

        private static string ProbeColors(Form form)
        {
            try
            {
                Point origin = form.PointToScreen(Point.Empty);
                int w = form.ClientSize.Width, h = form.ClientSize.Height;
                using (Bitmap bmp = new Bitmap(w, h))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(origin.X, origin.Y, 0, 0, new Size(w, h), CopyPixelOperation.SourceCopy);
                    int[,] pts = { { w / 4, h / 4 }, { 3 * w / 4, h / 4 }, { w / 4, 3 * h / 4 }, { 3 * w / 4, 3 * h / 4 }, { w / 2, h / 2 } };
                    string[] names = { "左上(期望红)", "右上(期望绿)", "左下(期望蓝)", "右下(期望白)", "中心(交界)" };
                    string result = "";
                    for (int i = 0; i < 5; i++)
                    {
                        Color c = bmp.GetPixel(pts[i, 0], pts[i, 1]);
                        result += names[i] + "=(" + c.R + "," + c.G + "," + c.B + ") ";
                    }
                    return result;
                }
            }
            catch (Exception ex)
            {
                return "取色失败: " + ex.Message;
            }
        }
    }
}
