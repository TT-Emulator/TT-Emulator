using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace RetroTool
{
    /// <summary>
    /// 给需要硬件渲染的 libretro 核心（Citra/Azahar/Panda3DS 等）提供 OpenGL 4.x Core 上下文：
    /// 隐藏窗口 + WGL + 自己的 FBO，核心渲染进这个 FBO，前端用 glReadPixels 取回来走现有 GDI 绘制。
    /// 只在“核心调了 SET_HW_RENDER 且选了 OpenGL”时创建；纯软件核心（mGBA/melonDS）完全不受影响。
    /// </summary>
    internal sealed class GlHost : IDisposable
    {
        private const string WndClass = "RetroToolGlHost";

        private delegate IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        private delegate IntPtr CreateContextAttribsArb(IntPtr dc, IntPtr share, IntPtr attribs);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WNDCLASSEX
        {
            public uint cbSize, style;
            public IntPtr lpfnWndProc;
            public int cbClsExtra, cbWndExtra;
            public IntPtr hInstance, hIcon, hCursor, hbrBackground;
            public string lpszMenuName, lpszClassName;
            public IntPtr hIconSm;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PIXELFORMATDESCRIPTOR
        {
            public ushort nSize, nVersion;
            public uint dwFlags;
            public byte iPixelType, cColorBits, cRedBits, cRedShift, cGreenBits, cGreenShift,
                cBlueBits, cBlueShift, cAlphaBits, cAlphaShift, cAccumBits, cAccumRedBits,
                cAccumGreenBits, cAccumBlueBits, cAccumAlphaBits, cDepthBits, cStencilBits,
                cAuxBuffers, iLayerType, bReserved;
            public uint dwLayerMask, dwVisibleMask, dwDamageMask;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateWindowEx(uint exStyle, string cls, string name, uint style,
            int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] private static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string name);
        [DllImport("gdi32.dll")] private static extern int ChoosePixelFormat(IntPtr dc, ref PIXELFORMATDESCRIPTOR pfd);
        [DllImport("gdi32.dll")] private static extern bool SetPixelFormat(IntPtr dc, int fmt, ref PIXELFORMATDESCRIPTOR pfd);
        [DllImport("opengl32.dll")] private static extern IntPtr wglCreateContext(IntPtr dc);
        [DllImport("opengl32.dll")] private static extern bool wglMakeCurrent(IntPtr dc, IntPtr ctx);
        [DllImport("opengl32.dll")] private static extern bool wglDeleteContext(IntPtr ctx);
        [DllImport("opengl32.dll", CharSet = CharSet.Ansi)] private static extern IntPtr wglGetProcAddress(string name);
        [DllImport("opengl32.dll")] private static extern IntPtr glGetString(uint name);
        [DllImport("opengl32.dll")] private static extern void glReadPixels(int x, int y, int w, int h, uint fmt, uint type, IntPtr data);
        [DllImport("opengl32.dll")] private static extern void glFinish();
        [DllImport("opengl32.dll")] private static extern uint glGetError();

        private static WndProc _wndProcKeepAlive;
        private static bool _classRegistered;

        private IntPtr _hwnd, _dc, _hglrc;
        private IntPtr _fbo, _colorTex, _depthRb;
        private int _fboWidth, _fboHeight;

        // GL 1.5+ 函数（wglGetProcAddress 取）
        private delegate void GenFn(int n, out int id);
        private delegate void BindFboFn(uint target, int fbo);
        private delegate uint CheckFboFn(uint target);
        private delegate void TexImage2DFn(uint target, int level, int internalFormat, int w, int h, int border,
            uint format, uint type, IntPtr pixels);
        private delegate void FboTex2DFn(uint target, uint attachment, uint textarget, int tex, int level);
        private delegate void GenRbFn(int n, out int id);
        private delegate void BindRbFn(uint target, int rb);
        private delegate void RbStorageFn(uint target, uint format, int w, int h);
        private delegate void FboRbFn(uint target, uint attachment, uint rbTarget, int rb);

        private GenFn _glGenFramebuffers, _glGenRenderbuffers, _glGenTextures;
        private BindFboFn _glBindFramebuffer, _glBindTexture;
        private CheckFboFn _glCheckFramebufferStatus;
        private TexImage2DFn _glTexImage2D;
        private FboTex2DFn _glFramebufferTexture2D;
        private BindRbFn _glBindRenderbuffer;
        private RbStorageFn _glRenderbufferStorage;
        private FboRbFn _glFramebufferRenderbuffer;

        public bool Ready { get { return _hglrc != IntPtr.Zero; } }
        public string Error = "";
        public int Width { get { return _fboWidth; } }
        public int Height { get { return _fboHeight; } }

        private void RegisterWindowClass()
        {
            if (_classRegistered) return;
            _wndProcKeepAlive = ManagedWndProc;
            WNDCLASSEX wc = new WNDCLASSEX();
            wc.cbSize = (uint)Marshal.SizeOf(typeof(WNDCLASSEX));
            wc.style = 0x0020;   // CS_OWNDC
            wc.lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcKeepAlive);
            wc.hInstance = GetModuleHandle(null);
            wc.lpszClassName = WndClass;
            if (RegisterClassEx(ref wc) == 0)
            {
                int err = Marshal.GetLastWin32Error();
                if (err != 1410) { /* 1410 = 类已存在 */ }
            }
            _classRegistered = true;
        }

        private static IntPtr ManagedWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            return DefWindowProc(hWnd, msg, wParam, lParam);
        }

        /// <summary>在当前线程创建上下文并 make current。必须先成功才能调核心的 context_reset。</summary>
        public bool Create(int major, int minor)
        {
            try
            {
                RegisterWindowClass();
                _hwnd = CreateWindowEx(0, WndClass, "RetroToolGlHost", 0x80000000 /*WS_POPUP*/,
                    0, 0, 32, 32, IntPtr.Zero, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
                if (_hwnd == IntPtr.Zero) { Error = "CreateWindow 失败"; return false; }

                _dc = GetDC(_hwnd);
                PIXELFORMATDESCRIPTOR pfd = new PIXELFORMATDESCRIPTOR();
                pfd.nSize = (ushort)Marshal.SizeOf(typeof(PIXELFORMATDESCRIPTOR));
                pfd.nVersion = 1;
                pfd.dwFlags = 0x0025;   // DRAW_TO_WINDOW | SUPPORT_OPENGL | DOUBLEBUFFER
                pfd.iPixelType = 0;
                pfd.cColorBits = 32;
                pfd.cDepthBits = 24;
                pfd.cStencilBits = 8;
                int fmt = ChoosePixelFormat(_dc, ref pfd);
                if (fmt == 0 || !SetPixelFormat(_dc, fmt, ref pfd)) { Error = "SetPixelFormat 失败"; return false; }

                IntPtr legacy = wglCreateContext(_dc);
                if (legacy == IntPtr.Zero || !wglMakeCurrent(_dc, legacy))
                {
                    Error = "wglCreateContext 失败";
                    return false;
                }

                IntPtr addr = wglGetProcAddress("wglCreateContextAttribsARB");
                if (addr != IntPtr.Zero)
                {
                    CreateContextAttribsArb create = (CreateContextAttribsArb)Marshal.GetDelegateForFunctionPointer(
                        addr, typeof(CreateContextAttribsArb));
                    int[] attribs = new int[]
                    {
                        0x2091, Math.Max(3, major),   // CONTEXT_MAJOR_VERSION
                        0x2092, Math.Max(0, minor),   // CONTEXT_MINOR_VERSION
                        0x9126, 0x00000001,           // CORE profile
                        0
                    };
                    IntPtr buf = Marshal.AllocHGlobal(attribs.Length * 4);
                    Marshal.Copy(attribs, 0, buf, attribs.Length);
                    IntPtr core = create(_dc, IntPtr.Zero, buf);
                    Marshal.FreeHGlobal(buf);
                    if (core != IntPtr.Zero)
                    {
                        wglMakeCurrent(_dc, core);
                        wglDeleteContext(legacy);
                        _hglrc = core;
                    }
                    else
                    {
                        _hglrc = legacy;   // 退化成兼容上下文
                    }
                }
                else
                {
                    _hglrc = legacy;
                }

                LoadGlFuncs();
                return true;
            }
            catch (Exception ex)
            {
                Error = ex.Message;
                return false;
            }
        }

        private void LoadGlFuncs()
        {
            _glGenFramebuffers = Get<GenFn>("glGenFramebuffers");
            _glBindFramebuffer = Get<BindFboFn>("glBindFramebuffer");
            _glCheckFramebufferStatus = Get<CheckFboFn>("glCheckFramebufferStatus");
            _glFramebufferTexture2D = Get<FboTex2DFn>("glFramebufferTexture2D");
            _glGenRenderbuffers = Get<GenFn>("glGenRenderbuffers");
            _glBindRenderbuffer = Get<BindRbFn>("glBindRenderbuffer");
            _glRenderbufferStorage = Get<RbStorageFn>("glRenderbufferStorage");
            _glFramebufferRenderbuffer = Get<FboRbFn>("glFramebufferRenderbuffer");
            _glGenTextures = Get<GenFn>("glGenTextures");
            _glBindTexture = Get<BindFboFn>("glBindTexture");
            _glTexImage2D = Get<TexImage2DFn>("glTexImage2D");
        }

        private T Get<T>(string name) where T : class
        {
            IntPtr p = wglGetProcAddress(name);
            if (p == IntPtr.Zero)
            {
                IntPtr m = GetModuleHandle("opengl32.dll");
                p = GetProcAddressNative(m, name);
            }
            if (p == IntPtr.Zero) return null;
            return (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
        }

        [DllImport("kernel32.dll", EntryPoint = "GetProcAddress", CharSet = CharSet.Ansi)]
        private static extern IntPtr GetProcAddressNative(IntPtr module, string name);

        public void MakeCurrent()
        {
            if (_hglrc != IntPtr.Zero) wglMakeCurrent(_dc, _hglrc);
        }

        public IntPtr GetProcAddress(string name)
        {
            IntPtr p = wglGetProcAddress(name);
            if (p == IntPtr.Zero) p = GetProcAddressNative(GetModuleHandle("opengl32.dll"), name);
            return p;
        }

        /// <summary>核心要求的前端 FBO；核心渲染到这里，我们再 glReadPixels 取回来。</summary>
        public IntPtr EnsureFramebuffer(int w, int h)
        {
            if (w < 1) w = 1;
            if (h < 1) h = 1;
            if (_fbo != IntPtr.Zero && w <= _fboWidth && h <= _fboHeight) return _fbo;
            if (_glGenFramebuffers == null) return IntPtr.Zero;

            DestroyFramebuffer();
            if (w > _fboWidth) _fboWidth = w;
            if (h > _fboHeight) _fboHeight = h;

            int tex = 0, rb = 0, fbo = 0;
            _glGenTextures(1, out tex);
            _glBindTexture(0x0DE1 /*GL_TEXTURE_2D*/, tex);
            _glTexImage2D(0x0DE1, 0, 0x8058 /*GL_RGBA8*/, _fboWidth, _fboHeight, 0,
                0x1908 /*GL_RGBA*/, 0x1401 /*GL_UNSIGNED_BYTE*/, IntPtr.Zero);
            _colorTex = (IntPtr)tex;

            _glGenRenderbuffers(1, out rb);
            _glBindRenderbuffer(0x8D41 /*GL_RENDERBUFFER*/, rb);
            _glRenderbufferStorage(0x8D41, 0x81A6 /*GL_DEPTH24_STENCIL8*/, _fboWidth, _fboHeight);
            _depthRb = (IntPtr)rb;

            _glGenFramebuffers(1, out fbo);
            _glBindFramebuffer(0x8D40 /*GL_FRAMEBUFFER*/, fbo);
            _glFramebufferTexture2D(0x8D40, 0x8CE0 /*GL_COLOR_ATTACHMENT0*/, 0x0DE1, tex, 0);
            _glFramebufferRenderbuffer(0x8D40, 0x8D00 /*GL_DEPTH_STENCIL_ATTACHMENT*/, 0x8D41, rb);
            uint status = _glCheckFramebufferStatus(0x8D40);
            _fbo = (IntPtr)fbo;
            if (status != 0x8CD5 /*GL_FRAMEBUFFER_COMPLETE*/)
            {
                Error = "FBO 不完整: 0x" + status.ToString("X");
            }
            return _fbo;
        }

        public void BindFramebuffer(IntPtr fbo)
        {
            if (_glBindFramebuffer == null) return;
            if (fbo == IntPtr.Zero) fbo = _fbo;
            _glBindFramebuffer(0x8D40, (int)fbo.ToInt64());
        }

        /// <summary>按原样绑定 GL framebuffer（0 = 窗口默认帧缓冲，用于诊断核心画到了哪里）。</summary>
        public void BindRawFramebuffer(int fbo)
        {
            if (_glBindFramebuffer == null) return;
            _glBindFramebuffer(0x8D40, fbo);
        }

        /// <summary>从 FBO 读像素（RGBA，自下而上，需要调用方翻转 Y）。</summary>
        public void ReadPixels(int w, int h, IntPtr dst)
        {
            ReadPixelsFrom(-1, w, h, dst);
        }

        /// <summary>从指定 framebuffer 读像素；fbo &lt; 0 表示前端自己的 FBO，0 表示窗口默认帧缓冲。</summary>
        public void ReadPixelsFrom(int fbo, int w, int h, IntPtr dst)
        {
            if (_glBindFramebuffer == null) return;
            int target = fbo < 0 ? (int)_fbo.ToInt64() : fbo;
            _glBindFramebuffer(0x8D40, target);
            glFinish();
            glReadPixels(0, 0, w, h, 0x1908 /*GL_RGBA*/, 0x1401 /*GL_UNSIGNED_BYTE*/, dst);
        }

        /// <summary>
        /// 直接读成 BGRA（GL_BGRA）。Bitmap 的 Format32bppRgb 内存就是 B,G,R,X，
        /// 这样每行一次 Marshal.Copy 即可，省掉 1280×720 每帧 92 万像素的逐像素换序
        /// （Cemu 大画面实测：逐像素换序会把 58fps 拖到 16fps）。
        /// </summary>
        public void ReadPixelsFromBgra(int fbo, int w, int h, IntPtr dst)
        {
            if (_glBindFramebuffer == null) return;
            int target = fbo < 0 ? (int)_fbo.ToInt64() : fbo;
            _glBindFramebuffer(0x8D40, target);
            int readType, readFmt;
            glGetIntegerv(0x8B9A, out readType);
            glGetIntegerv(0x8B9B, out readFmt);
            if (Environment.GetEnvironmentVariable("RETROTOOL_GL_READ_LOG") == "1")
            {
                try
                {
                    File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "gl-read.log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " target=" + target + " type=0x" + readType.ToString("X") +
                        " fmt=0x" + readFmt.ToString("X") + " w=" + w + " h=" + h + "\r\n");
                }
                catch { }
            }
            glReadPixels(0, 0, w, h, 0x80E1 /*GL_BGRA*/, 0x1401 /*GL_UNSIGNED_BYTE*/, dst);
        }

        [DllImport("opengl32.dll")]
        private static extern void glGetIntegerv(uint pname, out int data);

        /// <summary>当前绑定的 framebuffer（0 = 窗口默认）。</summary>
        public int CurrentFramebuffer()
        {
            int id = 0;
            glGetIntegerv(0x8CA6 /*GL_FRAMEBUFFER_BINDING*/, out id);
            return id;
        }

        /// <summary>前端自己的离屏 FBO id。</summary>
        public int FramebufferId
        {
            get { return (int)_fbo.ToInt64(); }
        }

        /// <summary>不改变绑定，直接从“当前绑定的 FBO”读 BGRA（核心自己绑了 FBO 时用）。</summary>
        public void ReadPixelsFromCurrentBgra(int w, int h, IntPtr dst)
        {
            glReadPixels(0, 0, w, h, 0x80E1 /*GL_BGRA*/, 0x1401 /*GL_UNSIGNED_BYTE*/, dst);
        }

        public uint LastGlError()
        {
            return glGetError();
        }

        private void DestroyFramebuffer()
        {
            int id = (int)_fbo.ToInt64();
            if (id != 0 && _glGenFramebuffers != null)
            {
                // 没有 Delete 委托就先留着，进程退出回收；只做“重新分配更大 FBO”时用
            }
            _fbo = IntPtr.Zero;
            _colorTex = IntPtr.Zero;
            _depthRb = IntPtr.Zero;
            _fboWidth = _fboWidth > 0 ? _fboWidth : 0;
        }

        public void Dispose()
        {
            try
            {
                wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
                if (_hglrc != IntPtr.Zero) wglDeleteContext(_hglrc);
                if (_dc != IntPtr.Zero && _hwnd != IntPtr.Zero) ReleaseDC(_hwnd, _dc);
                if (_hwnd != IntPtr.Zero) DestroyWindow(_hwnd);
            }
            catch
            {
            }
            _hglrc = IntPtr.Zero;
            _dc = IntPtr.Zero;
            _hwnd = IntPtr.Zero;
        }

        /// <summary>检查 GL 是否可用（诊断用）。</summary>
        public string Version()
        {
            if (_hglrc == IntPtr.Zero) return "";
            IntPtr v = glGetString(0x1F02);
            IntPtr r = glGetString(0x1F01);
            return (v == IntPtr.Zero ? "?" : Marshal.PtrToStringAnsi(v)) + " / " +
                   (r == IntPtr.Zero ? "?" : Marshal.PtrToStringAnsi(r));
        }
    }
}
