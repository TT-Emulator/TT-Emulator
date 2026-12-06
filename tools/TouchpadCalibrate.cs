using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 触摸板可触区校准器（用户提的设计）：白底画布，手指摸到触摸板哪里，画布上就涂黑哪里。
    /// 涂完能看到自己画的边缘是否就是手柄上摸到的那一圈；工具同时把触摸板真实可达范围
    /// 与每边差多少（= 校准量）算出来落盘。
    ///
    /// **测量量程**（用户提的关键点）：不同手柄报的坐标量纲可能不同（有的只到 0.9，有的会
    /// 超出 0..1，甚至 -0.2..1.2）。所以画布铺的不是固定的 [-0.03,1.03]，而是可切换量程：
    ///   1 = [-0.10, 1.10]  贴近看边界（默认给"正常手柄"用）
    ///   2 = [-0.50, 1.50]  容错 ±50%（推荐给未知手柄）
    ///   3 = [-2.00, 3.00]  量纲完全不同时用
    ///   4 = [-5.00, 6.00]  极端情况
    /// 也可以用 RETROTOOL_CALIB_RANGE="-0.5,1.5" 指定任意量程。
    /// 红色虚线框永远是 [0,1] 的"理论满幅"；量程外的点会被画在边框上并**明确告警**，
    /// 但统计值永远是原始坐标（不会因为画不下而丢数据）。
    ///
    /// 用法：TouchpadCalibrate.exe
    ///   F5 = 保存 PNG + 弹出/落盘数据（不清屏，可多画几遍取更远的值）
    ///   R  = 清屏重来（统计值也清零）
    ///   1/2/3/4 = 切换量程
    ///   Esc = 退出（退出时也会保存）
    /// </summary>
    internal sealed class TouchpadCalibrateForm : Form
    {
        [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint ms);
        [DllImport("SDL2.dll")] private static extern int SDL_Init(uint flags);
        [DllImport("SDL2.dll")] private static extern IntPtr SDL_GameControllerOpen(int index);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerGetNumTouchpads(IntPtr c);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerGetTouchpadFinger(IntPtr c, int touchpad, int finger, out byte state, out float x, out float y, out float pressure);
        [DllImport("SDL2.dll")] private static extern void SDL_GameControllerUpdate();
        [DllImport("SDL2.dll")] private static extern int SDL_NumJoysticks();
        [DllImport("SDL2.dll")] private static extern void SDL_Quit();

        private const uint SDL_INIT_GAMECONTROLLER = 0x00002000;

        /* 量程预设：画布把 [_domainLo, _domainHi] 铺满 */
        private static readonly float[][] Presets =
        {
            new[] { -0.10f, 1.10f },
            new[] { -0.50f, 1.50f },
            new[] { -2.00f, 3.00f },
            new[] { -5.00f, 6.00f },
        };
        private float _domainLo = Presets[1][0];
        private float _domainHi = Presets[1][1];
        private int _presetIndex = 1;

        private Bitmap _canvas;
        private Graphics _canvasG;
        private IntPtr _pad;
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer();
        private float _minX = 9e9f, _maxX = -9e9f, _minY = 9e9f, _maxY = -9e9f;
        private float _minXY, _maxXY, _minYX, _maxYX;
        private float _minP = 9e9f, _maxP = -9e9f;
        private float _curX, _curY, _curP;
        private bool _curDown;
        private long _dabs;
        private int _lastPx, _lastPy;
        private bool _havePrev;
        private readonly string _saveDir;
        private bool _popupShown;
        private int _outOfRangeHits;

        public TouchpadCalibrateForm()
        {
            Text = "触摸板校准（1/2/3/4 切换量程，F5 保存，R 清屏，Esc 退出）";
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            DoubleBuffered = true;
            _saveDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "screenshots", "touchpad-calib"));
            Font = new Font("Microsoft YaHei", 8f * Math.Max(1f, DeviceDpi / 96f));

            ApplyEnvRange();
            RecreateCanvas();
            WindowState = FormWindowState.Maximized;
            ClientSizeChanged += delegate { RecreateCanvas(); };

            _timer.Interval = 8;
            _timer.Tick += delegate { Poll(); };
            Load += delegate
            {
                try { timeBeginPeriod(1); } catch { }
                _pad = OpenPad();
                if (_pad == IntPtr.Zero)
                {
                    Text = "没找到带触摸板的手柄（确认手柄已连接；蓝牙请先让 RetroTool 唤醒一次）";
                    return;
                }
                _timer.Start();
            };
            FormClosing += delegate
            {
                _timer.Stop();
                try { timeEndPeriod(1); } catch { }
                SaveAndPrint("退出");
                try { SDL_Quit(); } catch { }
            };
        }

        private void ApplyEnvRange()
        {
            string v = Environment.GetEnvironmentVariable("RETROTOOL_CALIB_RANGE");
            if (string.IsNullOrEmpty(v)) return;
            string[] parts = v.Split(',');
            float lo, hi;
            if (parts.Length == 2 &&
                float.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lo) &&
                float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hi) &&
                hi > lo)
            {
                _domainLo = lo;
                _domainHi = hi;
                _presetIndex = -1;
            }
        }

        private static IntPtr OpenPad()
        {
            try
            {
                string log;
                DualSenseHid.WakeExtendedMode(out log);
            }
            catch { }
            try { SDL_Init(SDL_INIT_GAMECONTROLLER); } catch { return IntPtr.Zero; }
            try { if (SDL_NumJoysticks() <= 0) return IntPtr.Zero; } catch { return IntPtr.Zero; }
            try { return SDL_GameControllerOpen(0); } catch { return IntPtr.Zero; }
        }

        private bool PressureUsable { get { return _maxP > -9e8f && (_maxP - _minP) > 0.05f; } }

        /// <summary>按当前客户区重建画布（最大化/拖大后坐标映射必须跟着画布走）。统计值保留。</summary>
        private void RecreateCanvas()
        {
            int w = Math.Max(64, ClientSize.Width), h = Math.Max(64, ClientSize.Height);
            if (_canvas != null && _canvas.Width == w && _canvas.Height == h) return;
            if (_canvasG != null) _canvasG.Dispose();
            if (_canvas != null) _canvas.Dispose();
            _canvas = new Bitmap(w, h, PixelFormat.Format32bppRgb);
            _canvasG = Graphics.FromImage(_canvas);
            _havePrev = false;
            ClearCanvas();
        }

        private void ClearCanvas()
        {
            _canvasG.Clear(Color.White);
            DrawGuides();
            Invalidate();
        }

        /// <summary>[0,1] 虚线框 + 量程边框 + 网格（0.1 步长，太密就自动减）</summary>
        private void DrawGuides()
        {
            int w = _canvas.Width, h = _canvas.Height;
            float span = _domainHi - _domainLo;
            float step = span <= 2.5f ? 0.1f : (span <= 6f ? 0.25f : 0.5f);
            using (Pen grid = new Pen(Color.FromArgb(55, 170, 170, 170), 1f))
            using (Pen box = new Pen(Color.FromArgb(230, 40, 40, 230), 2f))
            using (Pen border = new Pen(Color.FromArgb(150, 90, 90, 90), 1f))
            {
                box.DashStyle = DashStyle.Dash;
                for (float v = (float)Math.Ceiling(_domainLo / step) * step; v <= _domainHi; v += step)
                {
                    int px = ToPx(v, w);
                    _canvasG.DrawLine(grid, px, 0, px, h);
                    _canvasG.DrawLine(grid, 0, ToPy(v, h), w, ToPy(v, h));
                }
                _canvasG.DrawRectangle(border, 0, 0, w - 1, h - 1);
                /* [0,1] 满幅框 */
                _canvasG.DrawRectangle(box, ToPx(0f, w), ToPy(0f, h),
                    ToPx(1f, w) - ToPx(0f, w), ToPy(1f, h) - ToPy(0f, h));
            }
        }

        private int ToPx(float v, int size)
        {
            return (int)Math.Round((v - _domainLo) / (_domainHi - _domainLo) * (size - 1));
        }

        private int ToPy(float v, int size)
        {
            return (int)Math.Round((v - _domainLo) / (_domainHi - _domainLo) * (size - 1));
        }

        private void Poll()
        {
            if (_pad == IntPtr.Zero) return;
            if (SDL_GameControllerGetNumTouchpads(_pad) <= 0) return;
            SDL_GameControllerUpdate();
            byte state;
            float x, y, p;
            if (SDL_GameControllerGetTouchpadFinger(_pad, 0, 0, out state, out x, out y, out p) != 0) return;
            _curX = x; _curY = y; _curP = p;
            _curDown = state != 0 || p > 0.01f;
            if (!_curDown) { _havePrev = false; return; }

            /* 统计值永远用原始坐标：即使超出当前量程画不下，数据也不丢 */
            if (x < _minX) { _minX = x; _minXY = y; }
            if (x > _maxX) { _maxX = x; _maxXY = y; }
            if (y < _minY) { _minY = y; _minYX = x; }
            if (y > _maxY) { _maxY = y; _maxYX = x; }
            if (p < _minP) _minP = p;
            if (p > _maxP) _maxP = p;
            _dabs++;

            bool outOfRange = x < _domainLo || x > _domainHi || y < _domainLo || y > _domainHi;
            if (outOfRange) _outOfRangeHits++;
            float cx = Math.Max(_domainLo, Math.Min(_domainHi, x));
            float cy = Math.Max(_domainLo, Math.Min(_domainHi, y));
            int px = ToPx(cx, _canvas.Width), py = ToPy(cy, _canvas.Height);

            _canvasG.SmoothingMode = SmoothingMode.None;
            using (Pen pen = new Pen(outOfRange ? Color.FromArgb(220, 230, 60, 60) : Color.Black, 1f))
            {
                int jumpLimit = Math.Max(8, Math.Min(_canvas.Width, _canvas.Height) / 16);
                bool near = _havePrev && Math.Abs(px - _lastPx) <= jumpLimit && Math.Abs(py - _lastPy) <= jumpLimit;
                if (near) _canvasG.DrawLine(pen, _lastPx, _lastPy, px, py);
                _canvasG.FillRectangle(new SolidBrush(pen.Color), px, py, 1, 1);
            }
            _lastPx = px; _lastPy = py; _havePrev = true;
            Invalidate(new Rectangle(Math.Min(px, _lastPx) - 3, Math.Min(py, _lastPy) - 3,
                Math.Abs(px - _lastPx) + 6, Math.Abs(py - _lastPy) + 6));
            if (_dabs % 40 == 0) Invalidate(new Rectangle(0, 0, Width, Math.Max(24, Font.Height + 12)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_canvas != null) e.Graphics.DrawImageUnscaled(_canvas, 0, 0);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (_curDown && _canvas != null)
            {
                float cx = Math.Max(_domainLo, Math.Min(_domainHi, _curX));
                float cy = Math.Max(_domainLo, Math.Min(_domainHi, _curY));
                int px = ToPx(cx, _canvas.Width), py = ToPy(cy, _canvas.Height);
                using (Pen cur = new Pen(Color.FromArgb(220, 230, 60, 60), 2f))
                {
                    e.Graphics.DrawEllipse(cur, px - 8, py - 8, 16, 16);
                }
            }
            string pressure = PressureUsable
                ? string.Format("压力[{0:0.00},{1:0.00}]", _minP, _maxP)
                : string.Format("压力恒定 {0:0.00}（硬件不报接触面积）", _curP);
            string range = _presetIndex >= 0
                ? string.Format("量程{0}=[{1:0.00},{2:0.00}]", _presetIndex + 1, _domainLo, _domainHi)
                : string.Format("量程=[{0:0.00},{1:0.00}]（env）", _domainLo, _domainHi);
            string warn = _outOfRangeHits > 0
                ? string.Format("  ⚠ 超量程 {0} 次（真实值 x={1:0.000} y={2:0.000}，按 2/3/4 放大）", _outOfRangeHits, _curX, _curY)
                : "";
            string info = _dabs == 0
                ? string.Format("{0} | 红色虚线=[0,1]满幅  F5 保存  R 清屏  1/2/3/4 换量程  Esc 退出", range)
                : string.Format("{0} | x={1:0.000} y={2:0.000} {3} | {4} 点 | X[{5:0.000},{6:0.000}] Y[{7:0.000},{8:0.000}]{9}",
                    range, _curX, _curY, pressure, _dabs, _minX, _maxX, _minY, _maxY, warn);
            int barH = Font.Height + 12;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(220, 255, 255, 225)))
            using (SolidBrush fg = new SolidBrush(Color.Black))
            {
                e.Graphics.FillRectangle(bg, 0, 0, Width, barH);
                e.Graphics.DrawString(info, Font, fg, new RectangleF(4, 4, Width - 8, barH - 6));
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.F5) SaveAndPrint("F5");
            else if (e.KeyCode == Keys.R)
            {
                _minX = _minY = _minP = 9e9f; _maxX = _maxY = _maxP = -9e9f;
                _dabs = 0; _outOfRangeHits = 0;
                ClearCanvas();
            }
            else if (e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D4)
            {
                int idx = e.KeyCode - Keys.D1;
                _presetIndex = idx;
                _domainLo = Presets[idx][0];
                _domainHi = Presets[idx][1];
                RecreateCanvas();
                ClearCanvas();
            }
            else if (e.KeyCode == Keys.Escape) Close();
        }

        private static void MarkPoint(Graphics g, Pen pen, int x, int y)
        {
            g.DrawLine(pen, x - 7, y, x + 7, y);
            g.DrawLine(pen, x, y - 7, x, y + 7);
        }

        private void SaveAndPrint(string why)
        {
            try
            {
                if (_canvas == null) return;
                Directory.CreateDirectory(_saveDir);
                string png = Path.Combine(_saveDir, "touchpad-" + DateTime.Now.ToString("HHmmss") + ".png");
                using (Bitmap marked = new Bitmap(_canvas))
                {
                    if (_dabs > 0)
                    {
                        using (Graphics mg = Graphics.FromImage(marked))
                        using (Pen red = new Pen(Color.FromArgb(230, 230, 40, 40), 2f))
                        {
                            int w = marked.Width, h = marked.Height;
                            MarkPoint(mg, red, ToPx(Clamp(_minX), w), ToPy(Clamp(_minXY), h));
                            MarkPoint(mg, red, ToPx(Clamp(_maxX), w), ToPy(Clamp(_maxXY), h));
                            MarkPoint(mg, red, ToPx(Clamp(_minYX), w), ToPy(Clamp(_minY), h));
                            MarkPoint(mg, red, ToPx(Clamp(_maxYX), w), ToPy(Clamp(_maxY), h));
                        }
                    }
                    marked.Save(png, ImageFormat.Png);
                }
                if (_dabs <= 0) return;

                float insetLeft = Math.Max(0f, _minX);
                float insetRight = Math.Max(0f, 1f - _maxX);
                float insetTop = Math.Max(0f, _minY);
                float insetBottom = Math.Max(0f, 1f - _maxY);
                float inset = Math.Max(Math.Max(insetLeft, insetRight), Math.Max(insetTop, insetBottom));
                string report = string.Format(
                    "触摸板校准结果（{0}）{1}" +
                    "量程：[{2:0.00},{3:0.00}]  采样点={4}  超量程次数={5}{1}" +
                    "原始范围：X=[{6:0.000},{7:0.000}]  Y=[{8:0.000},{9:0.000}]{1}" +
                    "四边差值：左={10:0.000} 右={11:0.000} 上={12:0.000} 下={13:0.000}{1}" +
                    "建议：RETROTOOL_PSV_TOUCH_INSET={14:0.000}（若差值 ≤0.01 说明本来就是满幅，填 0）{1}" +
                    "压力范围：[{15:0.00},{16:0.00}]（恒定时说明硬件不报接触面积）{1}" +
                    "截图：{17}{1}",
                    why, Environment.NewLine, _domainLo, _domainHi, _dabs, _outOfRangeHits,
                    _minX, _maxX, _minY, _maxY,
                    insetLeft, insetRight, insetTop, insetBottom, inset,
                    _minP, _maxP, png);
                try { File.WriteAllText(Path.Combine(_saveDir, "touchpad-calib.txt"), report, System.Text.Encoding.UTF8); } catch { }
                if (!_popupShown)
                {
                    _popupShown = true;
                    MessageBox.Show(report, "触摸板校准结果（发我这段即可）", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch
            {
            }
        }

        private float Clamp(float v)
        {
            return Math.Max(_domainLo, Math.Min(_domainHi, v));
        }
    }

    internal static class TouchpadCalibrate
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.Run(new TouchpadCalibrateForm());
        }
    }
}
