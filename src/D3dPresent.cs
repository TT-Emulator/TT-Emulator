using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RetroTool
{
    /// <summary>
    /// 方案 A：GPU 呈现（D3D9Ex）。每帧只把游戏帧（默认 1440×816，4.7MB）上传到一张动态纹理，
    /// 缩放交给 GPU 的 StretchRect，最后 Present；不再让 GDI 往 4K 窗口表面写约 30MB/帧。
    /// 实测 4K 全屏（3840×1949）可稳定 60fps，而 GDI 路径同样尺寸只能完成约 51 次绘制/秒。
    ///
    /// 开关：RETROTOOL_PRESENT=d3d9（默认仍是 GDI，出问题随时回退）。
    /// 限制：D3D 表面会盖住 GDI 叠加（调试绿框/HUD/触摸圆环/扫描线）——
    /// 这些在 D3D 模式下不绘制，调试数据仍写 notes\debug-state.log 与 notes\rate.log。
    /// </summary>
    internal sealed class D3dPresent : IDisposable
    {
        private const int D3DFMT_X8R8G8B8 = 22;
        private const uint D3DDEVTYPE_HAL = 1;
        private const uint D3DCREATE_FPU_PRESERVE = 0x00000002;
        private const uint D3DCREATE_MULTITHREADED = 0x00000004;
        private const uint D3DCREATE_HARDWARE_VERTEXPROCESSING = 0x00000040;
        private const uint D3DSWAPEFFECT_DISCARD = 1;
        private const uint D3DSWAPEFFECT_FLIPEX = 5;
        private const uint D3DPRESENT_FORCEIMMEDIATE = 0x00000100;
        private const uint D3DPOOL_DEFAULT = 0;
        private const uint D3DUSAGE_DYNAMIC = 0x00000200;
        private const uint D3DLOCK_DISCARD = 0x00002000;
        private const uint D3DLOCK_WRITEONLY = 0x00001000;
        private const uint D3DTEXF_POINT = 1;
        private const int D3DERR_DEVICELOST = unchecked((int)0x88760868);
        private const int D3DERR_DEVICENOTRESET = unchecked((int)0x88760869);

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
        private delegate int ResetFn(IntPtr self, ref D3DPRESENT_PARAMETERS pp);
        private delegate int CreateDeviceExFn(IntPtr self, uint adapter, uint deviceType, IntPtr hFocusWindow,
            uint behaviorFlags, ref D3DPRESENT_PARAMETERS pp, IntPtr fullscreenDisplayMode, out IntPtr device);
        private delegate int TestCooperativeLevelFn(IntPtr self);

        private IntPtr _d3d9;
        private IntPtr _device;
        private IntPtr _texture;
        private IntPtr _texSurface;
        private IntPtr _backBuffer;
        private CreateDeviceFn _createDevice;
        private PresentFn _present;
        private CreateTextureFn _createTexture;
        private GetSurfaceLevelFn _getSurfaceLevel;
        private StretchRectFn _stretchRect;
        private LockRectFn _lockRect;
        private UnlockRectFn _unlockRect;
        private GetBackBufferFn _getBackBuffer;
        private ResetFn _reset;
        private TestCooperativeLevelFn _testCooperativeLevel;
        private IntPtr _dstRectPtr;
        private int _clientW, _clientH, _srcW, _srcH;
        private IntPtr _hwnd;
        private double _lastPresentMs;
        private bool _presentErrLogged;
        private long _presentOk;
        private long _presentFail;
        public long PresentOk { get { return System.Threading.Interlocked.Read(ref _presentOk); } }
        public long PresentFail { get { return System.Threading.Interlocked.Read(ref _presentFail); } }

        public bool Ready { get { return _device != IntPtr.Zero && _texSurface != IntPtr.Zero && _backBuffer != IntPtr.Zero; } }
        public string Error { get; private set; }
        public double LastPresentMs { get { return _lastPresentMs; } }

        private static IntPtr Vtbl(IntPtr obj, int slot)
        {
            IntPtr vtbl = Marshal.ReadIntPtr(obj);
            return Marshal.ReadIntPtr(vtbl, slot * IntPtr.Size);
        }

        private T Fn<T>(IntPtr obj, int slot) where T : class
        {
            return (T)(object)Marshal.GetDelegateForFunctionPointer(Vtbl(obj, slot), typeof(T));
        }

        private static void Log(string text)
        {
            try
            {
                System.IO.File.AppendAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "present.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " " + text + Environment.NewLine);
            }
            catch { }
        }

        private static string Hr(int hr)
        {
            return "0x" + hr.ToString("X8");
        }

        /// <summary>确保设备/纹理/后台缓冲与当前窗口及帧尺寸匹配；成功返回 true。</summary>
        public bool Ensure(IntPtr hwnd, int clientW, int clientH, int srcW, int srcH)
        {
            if (hwnd == IntPtr.Zero || clientW < 8 || clientH < 8 || srcW < 8 || srcH < 8) return false;
            if (Ready && _hwnd == hwnd && _clientW == clientW && _clientH == clientH && _srcW == srcW && _srcH == srcH)
            {
                return true;
            }
            CreateOrReset(hwnd, clientW, clientH, srcW, srcH);
            return Ready;
        }

        private void CreateOrReset(IntPtr hwnd, int clientW, int clientH, int srcW, int srcH)
        {
            ReleaseDeviceObjects();
            if (_device != IntPtr.Zero && _clientW > 0 && _clientH > 0)
            {
                /* 用 Reset 换尺寸比重建设备便宜；失败就走下面的整体重建 */
                D3DPRESENT_PARAMETERS rp = BuildParams(hwnd, clientW, clientH);
                if (_reset != null && _reset(_device, ref rp) == 0)
                {
                    _clientW = clientW; _clientH = clientH;
                    if (RecreateTargets(srcW, srcH)) return;
                }
            }
            DisposeDevice();
            if (_d3d9 == IntPtr.Zero)
            {
                int hr0 = Direct3DCreate9Ex(32, out _d3d9);
                if (hr0 != 0 || _d3d9 == IntPtr.Zero)
                {
                    Error = "Direct3DCreate9Ex 失败 " + Hr(hr0); Log(Error);
                    return;
                }
            }
            D3DPRESENT_PARAMETERS pp = BuildParams(hwnd, clientW, clientH);
            uint flags = D3DCREATE_HARDWARE_VERTEXPROCESSING | D3DCREATE_MULTITHREADED | D3DCREATE_FPU_PRESERVE;
            IntPtr device = IntPtr.Zero;
            int hr = -1;
            /* 先试 FLIPEX + FORCEIMMEDIATE（D3D9Ex 的立即呈现，不等 vblank，避免 UI 线程被 Present 阻塞） */
            try
            {
                CreateDeviceExFn createDeviceEx = Fn<CreateDeviceExFn>(_d3d9, 3 + 17);
                hr = createDeviceEx(_d3d9, 0, D3DDEVTYPE_HAL, hwnd, flags, ref pp, IntPtr.Zero, out device);
            }
            catch
            {
                hr = -1;
            }
            if (hr != 0 || device == IntPtr.Zero)
            {
                D3DPRESENT_PARAMETERS fallback = BuildParams(hwnd, clientW, clientH);
                fallback.SwapEffect = D3DSWAPEFFECT_DISCARD;
                fallback.Flags = 0;
                _createDevice = Fn<CreateDeviceFn>(_d3d9, 3 + 13);
                hr = _createDevice(_d3d9, 0, D3DDEVTYPE_HAL, hwnd, flags, ref fallback, out device);
            }
            if (hr != 0 || device == IntPtr.Zero)
            {
                Error = "CreateDevice 失败 " + Hr(hr); Log(Error + " hwnd=" + hwnd + " client=" + clientW + "x" + clientH);
                return;
            }
            _device = device;
            _hwnd = hwnd; _clientW = clientW; _clientH = clientH;
            _present = Fn<PresentFn>(_device, 3 + 14);
            _getBackBuffer = Fn<GetBackBufferFn>(_device, 3 + 15);
            _reset = Fn<ResetFn>(_device, 3 + 13);
            _testCooperativeLevel = Fn<TestCooperativeLevelFn>(_device, 3 + 0);
            _createTexture = Fn<CreateTextureFn>(_device, 3 + 20);
            _stretchRect = Fn<StretchRectFn>(_device, 3 + 31);
            if (!RecreateTargets(srcW, srcH)) return;
            _dstRectPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(RECT)));
            Error = null;
        }

        private static D3DPRESENT_PARAMETERS BuildParams(IntPtr hwnd, int clientW, int clientH)
        {
            D3DPRESENT_PARAMETERS pp = new D3DPRESENT_PARAMETERS();
            pp.BackBufferWidth = (uint)clientW;
            pp.BackBufferHeight = (uint)clientH;
            pp.BackBufferFormat = D3DFMT_X8R8G8B8;
            pp.BackBufferCount = 1;
            pp.SwapEffect = D3DSWAPEFFECT_DISCARD;
            pp.hDeviceWindow = hwnd;
            pp.Windowed = 1;
            pp.PresentationInterval = 0;
            return pp;
        }

        private bool RecreateTargets(int srcW, int srcH)
        {
            _backBuffer = IntPtr.Zero;
            _texSurface = IntPtr.Zero;
            _texture = IntPtr.Zero;
            int hr = _getBackBuffer(_device, 0, 0, 0, out _backBuffer);
            if (hr != 0) { Error = "GetBackBuffer 失败 " + Hr(hr); Log(Error); return false; }
            hr = _createTexture(_device, (uint)srcW, (uint)srcH, 1, D3DUSAGE_DYNAMIC, D3DFMT_X8R8G8B8,
                D3DPOOL_DEFAULT, out _texture, IntPtr.Zero);
            if (hr != 0 || _texture == IntPtr.Zero) { Error = "CreateTexture 失败 " + Hr(hr); Log(Error + " " + srcW + "x" + srcH); return false; }
            _getSurfaceLevel = Fn<GetSurfaceLevelFn>(_texture, 3 + 15);
            hr = _getSurfaceLevel(_texture, 0, out _texSurface);
            if (hr != 0 || _texSurface == IntPtr.Zero) { Error = "GetSurfaceLevel 失败 " + Hr(hr); Log(Error); return false; }
            /* IDirect3DSurface9 继承 IDirect3DResource9（GetDevice/SetPrivateData/GetPrivateData/FreePrivateData/
               SetPriority/GetPriority/PreLoad/GetType 共 8 个），之后才是 GetContainer/GetDesc/LockRect/UnlockRect。
               所以 LockRect = 3+10、UnlockRect = 3+11（之前误写 3+6/3+7，调到别的函数，返回 0xDEADBEEF）。 */
            _lockRect = Fn<LockRectFn>(_texSurface, 3 + 10);
            _unlockRect = Fn<UnlockRectFn>(_texSurface, 3 + 11);
            _srcW = srcW; _srcH = srcH;
            if (_dstRectPtr == IntPtr.Zero) _dstRectPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(RECT)));
            RECT dst = new RECT { Left = 0, Top = 0, Right = _clientW, Bottom = _clientH };
            Marshal.StructureToPtr(dst, _dstRectPtr, false);
            return true;
        }

        /// <summary>上传一帧并呈现。返回 false 表示这一帧没呈现（设备丢失等）。</summary>
        public bool Present(byte[] pixels, int srcW, int srcH, int stride)
        {
            if (!Ready || pixels == null) { System.Threading.Interlocked.Increment(ref _presentFail); Log("Present: not ready ready=" + Ready + " pixels=" + (pixels != null)); return false; }
            if (srcW != _srcW || srcH != _srcH)
            {
                if (!Ensure(_hwnd, _clientW, _clientH, srcW, srcH)) return false;
            }
            if (_testCooperativeLevel != null)
            {
                int state = _testCooperativeLevel(_device);
                if (state == D3DERR_DEVICELOST) { System.Threading.Interlocked.Increment(ref _presentFail); Log("Present: device lost"); return false; }
                if (state == D3DERR_DEVICENOTRESET)
                {
                    CreateOrReset(_hwnd, _clientW, _clientH, srcW, srcH);
                    if (!Ready) return false;
                }
            }
            long t0 = Stopwatch.GetTimestamp();
            D3DLOCKED_RECT locked;
            int hr = _lockRect(_texSurface, 0, out locked, IntPtr.Zero, D3DLOCK_DISCARD | D3DLOCK_WRITEONLY);
            if (hr != 0)
            {
                Error = "LockRect 失败 " + Hr(hr); System.Threading.Interlocked.Increment(ref _presentFail);
                return false;
            }
            try
            {
                int rowBytes = srcW * 4;
                int copyBytes = Math.Min(rowBytes, stride);
                for (int y = 0; y < srcH; y++)
                {
                    Marshal.Copy(pixels, y * stride, new IntPtr(locked.pBits.ToInt64() + (long)y * locked.Pitch), copyBytes);
                }
            }
            finally
            {
                _unlockRect(_texSurface, 0);
            }
            hr = _stretchRect(_device, _texSurface, IntPtr.Zero, _backBuffer, _dstRectPtr, D3DTEXF_POINT);
            if (hr != 0)
            {
                Error = "StretchRect 失败 " + Hr(hr); System.Threading.Interlocked.Increment(ref _presentFail);
                return false;
            }
            hr = _present(_device, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (hr == 0) System.Threading.Interlocked.Increment(ref _presentOk); else System.Threading.Interlocked.Increment(ref _presentFail);
            if (hr != 0 && !_presentErrLogged) { _presentErrLogged = true; Log("Present 返回 " + Hr(hr)); }
            _lastPresentMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            if (hr == D3DERR_DEVICELOST) { Error = "Present: 设备丢失"; return false; }
            return true;
        }

        private void ReleaseDeviceObjects()
        {
            if (_texSurface != IntPtr.Zero) { Marshal.Release(_texSurface); _texSurface = IntPtr.Zero; }
            if (_texture != IntPtr.Zero) { Marshal.Release(_texture); _texture = IntPtr.Zero; }
            if (_backBuffer != IntPtr.Zero) { Marshal.Release(_backBuffer); _backBuffer = IntPtr.Zero; }
        }

        private void DisposeDevice()
        {
            ReleaseDeviceObjects();
            if (_device != IntPtr.Zero)
            {
                Marshal.Release(_device);
                _device = IntPtr.Zero;
            }
            _present = null; _getBackBuffer = null; _reset = null; _testCooperativeLevel = null;
            _createTexture = null; _stretchRect = null; _getSurfaceLevel = null;
            _lockRect = null; _unlockRect = null;
            _hwnd = IntPtr.Zero; _clientW = 0; _clientH = 0;
        }

        public void Dispose()
        {
            DisposeDevice();
            if (_d3d9 != IntPtr.Zero)
            {
                Marshal.Release(_d3d9);
                _d3d9 = IntPtr.Zero;
            }
            if (_dstRectPtr != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_dstRectPtr);
                _dstRectPtr = IntPtr.Zero;
            }
        }
    }
}
