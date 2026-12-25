using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// NDS 双窗口模式的下屏窗口：单独一个顶层窗口，只画下屏（256×192 那一半），
    /// 可以拖到第二台显示器 / 触摸屏上；鼠标在这里按下就是 NDS 的触摸。
    /// 上屏仍然由主窗口显示（主窗口同时是菜单/快捷键的宿主）。
    /// </summary>
    internal sealed class NdsBottomForm : Form
    {
        private readonly LibretroCore _core;
        private ScaleMode _scaleMode = ScaleMode.Fit;
        private Rectangle _dest = Rectangle.Empty;
        private bool _chromeless;
        private readonly int _border = 4;   // 与主窗口自绘边框同厚
        private bool _fullscreen;
        private Rectangle _fullscreenRestore;
        private MainForm _host;            // 主窗口：按键/焦点都归它统一处理
        private RetroPlatform _platform;   // NDS / 3DS：决定“下屏”在帧里的矩形
        private bool _moveDrag;
        private Point _moveStart;
        private Point _moveOrigin;
        private bool _portrait;
        private bool _portraitCw = true;
        private int _topInset;

        /// <summary>无边框：没有标题栏/边框，整块窗口都是触摸区（防误触到标题栏）。</summary>
        public bool Chromeless
        {
            get { return _chromeless; }
            set
            {
                if (_chromeless == value) return;
                _chromeless = value;
                Size client = ClientSize;
                FormBorderStyle = value ? FormBorderStyle.None : FormBorderStyle.Sizable;
                if (value) Text = _platform == RetroPlatform.ThreeDS ? "3DS 下屏（触摸）" : (_platform == RetroPlatform.WiiU ? "WiiU PAD（触摸）" : "NDS 下屏（触摸）");
                else Text = _platform == RetroPlatform.ThreeDS ? "3DS 下屏（触摸）— RetroTool" : (_platform == RetroPlatform.WiiU ? "WiiU PAD（触摸）— RetroTool" : "NDS 下屏（触摸）— RetroTool");
                /* 保持客户区大小不变，避免切边框时画面跳动 */
                ClientSize = client;
            }
        }

        /// <summary>全屏（放在另一块屏幕上时用）：无边框 + 铺满该屏幕，退出时恢复原位置。</summary>
        public bool FullscreenMode
        {
            get { return _fullscreen; }
            set
            {
                if (_fullscreen == value) return;
                _fullscreen = value;
                if (value)
                {
                    _fullscreenRestore = Bounds;
                    Chromeless = true;
                    Screen sc = Screen.FromHandle(Handle);
                    Bounds = sc.Bounds;
                    TopMost = true;
                }
                else
                {
                    TopMost = false;
                    if (_fullscreenRestore.Width > 40 && _fullscreenRestore.Height > 40)
                    {
                        Bounds = _fullscreenRestore;
                    }
                    else
                    {
                        Chromeless = false;
                    }
                }
            }
        }

        /// <summary>用户点了窗口的 X 或右键“关闭下屏窗口”。</summary>
        public event Action CloseRequested;

        /// <summary>窗口位置/大小变化（主窗口据此落盘）。</summary>
        public event Action BoundsChanged;

        public ScaleMode ScreenScale
        {
            get { return _scaleMode; }
            set { _scaleMode = value; Invalidate(); }
        }

        public bool Portrait
        {
            get { return _portrait; }
            set
            {
                if (_portrait == value) return;
                _portrait = value;
                Invalidate();
            }
        }

        public bool PortraitClockwise
        {
            get { return _portraitCw; }
            set
            {
                if (_portraitCw == value) return;
                _portraitCw = value;
                Invalidate();
            }
        }

        /// <summary>竖屏双窗口时，顶部留出与主窗口菜单栏等高的空白，使两边的画面顶边对齐。</summary>
        public int TopInset
        {
            get { return _topInset; }
            set
            {
                int v = Math.Max(0, value);
                if (_topInset == v) return;
                _topInset = v;
                Invalidate();
            }
        }

        public NdsBottomForm(LibretroCore core, ScaleMode scale, Rectangle bounds, bool topmost, int border, RetroPlatform platform, bool portrait = false, bool portraitCw = true)
        {
            _core = core;
            _scaleMode = scale;
            _border = Math.Max(0, border);
            _platform = platform;
            _portrait = portrait;
            _portraitCw = portraitCw;

            Text = _platform == RetroPlatform.ThreeDS ? "3DS 下屏（触摸）— RetroTool" : (_platform == RetroPlatform.WiiU ? "WiiU PAD（触摸）— RetroTool" : "NDS 下屏（触摸）— RetroTool");
            BackColor = Color.Black;
            MinimumSize = new Size(Dpi.S(160), Dpi.S(120));
            DoubleBuffered = true;
            KeyPreview = false;
            TopMost = topmost;
            StartPosition = FormStartPosition.Manual;
            if (bounds.Width > 40 && bounds.Height > 40)
            {
                Bounds = bounds;
            }
            else
            {
                Size = _portrait ? new Size(Dpi.S(192), Dpi.S(256)) : new Size(Dpi.S(384), Dpi.S(288));
            }

            ContextMenuStrip menu = new ContextMenuStrip();
            ToolStripMenuItem onTop = new ToolStripMenuItem("置顶");
            onTop.CheckOnClick = true;
            onTop.Checked = topmost;
            onTop.CheckedChanged += delegate { TopMost = onTop.Checked; };
            menu.Items.Add(onTop);
            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem close = new ToolStripMenuItem("关闭下屏窗口");
            close.Click += delegate
            {
                Action h = CloseRequested;
                if (h != null) h();
            };
            ContextMenuStrip = menu;
            KeyPreview = true;     // 让本窗口先拿到按键，再转给主窗口

            Move += delegate { RaiseBounds(); };
            ResizeEnd += delegate { RaiseBounds(); };
        }

        private void RaiseBounds()
        {
            Action h = BoundsChanged;
            if (h != null) h();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.Black);
            DrawBorder(e.Graphics, ClientSize.Width, ClientSize.Height);
            lock (_core.FrameLock)
            {
                Bitmap frame = _core.FrameBitmap;
                if (frame == null || frame.Height < 2) return;
                DrawFrameLocked(e.Graphics, frame, ClientSize.Width, ClientSize.Height, _border);
            }
            if (_platform == RetroPlatform.WiiU && _host != null && _dest.Width > 8)
            {
                _host.DrawWiiUPadTouchOverlay(e.Graphics, _dest);
            }
        }

        /// <summary>和主窗口一样的 4px 深灰边框 + 1px 内高光，避免下屏看起来小一圈。</summary>
        private void DrawBorder(Graphics g, int w, int h)
        {
            int b = _border;
            if (b <= 0) return;
            /* 和上屏一致：上边不画边框（上屏的上边框被菜单栏占掉了），只画左/右/下。 */
            using (SolidBrush outer = new SolidBrush(Color.FromArgb(52, 56, 64)))
            {
                g.FillRectangle(outer, 0, h - b, w, b);
                g.FillRectangle(outer, 0, 0, b, h);
                g.FillRectangle(outer, w - b, 0, b, h);
            }
            int line = Math.Max(1, Dpi.S(1));
            using (SolidBrush inner = new SolidBrush(Color.FromArgb(92, 98, 110)))
            {
                int x = b - line;
                g.FillRectangle(inner, x, h - x - line, w - 2 * x, line);
                g.FillRectangle(inner, x, 0, line, h - x);
                g.FillRectangle(inner, w - x - line, 0, line, h - x);
            }
        }

        /// <summary>画面在客户区里的实际矩形（已扣掉边框内缩）；触摸映射用同一套算法。</summary>
        private Rectangle ComputeDest(int cw, int ch, int b, Rectangle src)
        {
            if (_scaleMode == ScaleMode.Stretch) return new Rectangle(b, 0, cw, ch);
            double s = Math.Min((double)cw / src.Width, (double)ch / src.Height);
            if (_scaleMode == ScaleMode.Integer)
            {
                s = Math.Max(1, (int)s);
            }
            int dw = Math.Max(1, (int)Math.Round(src.Width * s));
            int dh = Math.Max(1, (int)Math.Round(src.Height * s));
            return new Rectangle(b + (cw - dw) / 2, (ch - dh) / 2, dw, dh);
        }

        /// <summary>把下屏画到任意 Graphics（测试/截图用；与 OnPaint 走同一套映射）。</summary>
        public void RenderTo(Graphics g, int width, int height)
        {
            lock (_core.FrameLock)
            {
                Bitmap frame = _core.FrameBitmap;
                if (frame == null || frame.Height < 2) return;
                DrawFrameLocked(g, frame, width, height, 0);   // 测试用：只画画面，不画边框
            }
        }

        /// <summary>必须在 FrameLock 里调用：渲染线程同时在对这张 Bitmap 做 LockBits。</summary>
        private void DrawFrameLocked(Graphics g, Bitmap frame, int cw, int ch, int inset)
        {
            Rectangle src = ScreenGeometry.BottomRect(frame, _platform);
            if (src.Width < 2 || src.Height < 2) return;
            int b = Math.Max(0, inset);
            cw = Math.Max(1, cw - 2 * b);
            ch = Math.Max(1, ch - b - _topInset);
            Rectangle dest;
            if (_portrait)
            {
                Rectangle rotatedSrc = new Rectangle(0, 0, src.Height, src.Width);
                dest = ComputeDest(cw, ch, b, rotatedSrc);
                dest.Y += _topInset;
                _dest = dest;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                ScreenGeometry.DrawRotatedScreen(g, frame, src, dest, _portraitCw);
                return;
            }
            dest = ComputeDest(cw, ch, b, src);
            dest.Y += _topInset;
            _dest = dest;

            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(frame, dest, src, GraphicsUnit.Pixel);
        }

        /// <summary>绑定主窗口：焦点在下屏时，快捷键/游戏按键仍然生效。</summary>
        public void AttachHost(MainForm host)
        {
            _host = host;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_host != null && !_host.IsDisposed && _host.HandleCommandKey(keyData)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_host != null && !_host.IsDisposed) _host.HandleGameKeyDown(e.KeyCode);
            e.Handled = true;
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (_host != null && !_host.IsDisposed) _host.HandleGameKeyUp(e.KeyCode);
            e.Handled = true;
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (_host != null && !_host.IsDisposed) _host.NotifyAuxWindowActive();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (_host != null && !_host.IsDisposed) _host.NotifyAuxWindowInactive();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            /* 无边框后没有标题栏；按住 Ctrl 拖动 = 移动窗口（普通点击仍然是触摸）。 */
            if (_chromeless && (ModifierKeys & Keys.Control) == Keys.Control)
            {
                _moveDrag = true;
                _moveStart = Cursor.Position;
                _moveOrigin = Location;
                return;
            }
            Touch(e.Location, true);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_moveDrag)
            {
                Point p = Cursor.Position;
                Location = new Point(_moveOrigin.X + (p.X - _moveStart.X), _moveOrigin.Y + (p.Y - _moveStart.Y));
                return;
            }
            if (e.Button == MouseButtons.Left) Touch(e.Location, true);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (_moveDrag)
            {
                _moveDrag = false;
                RaiseBounds();
                return;
            }
            Touch(e.Location, false);
        }

        /// <summary>把本窗口的鼠标坐标映射成 NDS 触摸（下屏 256×192，帧里是下半部分）。</summary>
        private void Touch(Point p, bool down)
        {
            if (_core == null || !_core.HasGame) return;
            if (_platform == RetroPlatform.WiiU && _host != null && _host.WiiUTouchpadHeld) return;
            Bitmap frame;
            int frameW, frameH;
            lock (_core.FrameLock)
            {
                frame = _core.FrameBitmap;
                if (frame == null || frame.Height < 2) return;
                frameW = frame.Width;
                frameH = frame.Height;
            }

            Rectangle src = ScreenGeometry.BottomRect(frame, _platform);
            if (src.Width < 2 || src.Height < 2) return;
            int b = _border;
            int cw = Math.Max(1, ClientSize.Width - 2 * b);
            int ch = Math.Max(1, ClientSize.Height - b - _topInset);
            Rectangle dest = ComputeDest(cw, ch, b, src);
            dest.Y += _topInset;

            int x = p.X - dest.X;
            int y = p.Y - dest.Y;
            if (x < 0) x = 0;
            if (x >= dest.Width) x = dest.Width - 1;
            if (y < 0) y = 0;
            if (y >= dest.Height) y = dest.Height - 1;

            double fx = (double)x / dest.Width;
            double fy = (double)y / dest.Height;
            if (_portrait) ScreenGeometry.UnrotateNormalized(ref fx, ref fy, _portraitCw);
            Point fp = ScreenGeometry.BottomPointToFrame(src, fx, fy);
            int nx = (int)Math.Round((double)fp.X / frameW * 65534.0 - 32767.0);
            int ny = (int)Math.Round((double)fp.Y / frameH * 65534.0 - 32767.0);
            _core.SetPointer(nx, ny, down);
        }

        /// <summary>主窗口每帧调用：立即重画，保证两屏同步。</summary>
        public void RenderNow()
        {
            try
            {
                if (IsDisposed || Disposing || !IsHandleCreated || WindowState == FormWindowState.Minimized) return;
                Invalidate();
                Update();
            }
            catch (ObjectDisposedException)
            {
            }
            catch (InvalidOperationException)
            {
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            /* X 关闭 = 退出双窗口模式（不销毁游戏），由主窗口决定是否 Dispose。 */
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Action h = CloseRequested;
                if (h != null) h();
                return;
            }
            base.OnFormClosing(e);
        }
    }
}
