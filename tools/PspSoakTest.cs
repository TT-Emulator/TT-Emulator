using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 通用真实游戏浸泡/取证：真实 MainForm 跑 N 秒，按秒打印 fps/重绘/长帧，
    /// 可选按键脚本（秒:键名）和定时截图。给《战神：斯巴达之魂》这类重游戏用。
    /// 用法：
    ///   PspSoakTest.exe &lt;iso&gt; [core] [--secs 60] [--shot-dir 目录] [--shot-every 10]
    ///                  [--keys "12:select,20:start,30:a,40:a"]
    /// 键名：up/down/left/right/a/b/x/y/l/r/start/select（a=○、b=×，与 PPSSPP 映射一致）。
    /// </summary>
    internal static class PspSoakTest
    {
        private static readonly StringBuilder Log = new StringBuilder();
        private static MainForm _form;
        private static LibretroCore _core;
        private static readonly System.Reflection.MethodInfo _miRunOnEmuThread =
            typeof(MainForm).GetMethod("RunOnEmuThread",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        private static int _secs = 60;
        private static int _shotEvery = 10;
        private static string _shotDir;
        private static readonly Dictionary<int, string> KeyAt = new Dictionary<int, string>();
        private static int _qteAt = -1;
        private static int _qteSeconds;
        private static int _maximizeAt = -1;
        private static int _tick;
        private static long _prevFrames, _prevPaints;
        private static DateTime _prevAt;
        private static double _sumFps, _sumPaint;
        private static int _samples;
        private static double _maxGap;
        private static long _longRuns;

        private static readonly Dictionary<string, Keys> KeyMap = new Dictionary<string, Keys>(StringComparer.OrdinalIgnoreCase)
        {
            { "up", Keys.Up }, { "down", Keys.Down }, { "left", Keys.Left }, { "right", Keys.Right },
            { "a", Keys.X }, { "b", Keys.Z }, { "x", Keys.U }, { "y", Keys.I },
            { "l", Keys.A }, { "r", Keys.S }, { "start", Keys.Enter }, { "select", Keys.RShiftKey },
        };

        private static object Call(string name, params object[] args)
        {
            return typeof(MainForm).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(_form, args);
        }

        /* 在客户区 (x,y) 注入一次左键点击：PSV 上前触 = 鼠标左键，走 MainForm 自己的 OnMouse*。 */
        private static void ClickAt(int x, int y)
        {
            try
            {
                var md = typeof(MainForm).GetMethod("OnMouseDown", BindingFlags.NonPublic | BindingFlags.Instance);
                var mu = typeof(MainForm).GetMethod("OnMouseUp", BindingFlags.NonPublic | BindingFlags.Instance);
                var e = new MouseEventArgs(MouseButtons.Left, 1, x, y, 0);
                md.Invoke(_form, new object[] { e });
                System.Threading.Thread.Sleep(80);
                mu.Invoke(_form, new object[] { e });
                Log.AppendLine("t=" + _tick + " click=(" + x + "," + y + ")");
            }
            catch (Exception ex)
            {
                Log.AppendLine("click [EX] " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        /* ---- 窗口 DC 抓像素（延迟探针用）---- */
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public uint bmiColors;
        }

        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT r);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int w, int h);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
        [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr hdc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BITMAPINFO bmi, uint usage);
        private static readonly System.Diagnostics.Stopwatch Clock = new System.Diagnostics.Stopwatch();
        private static volatile bool _maximized;
        private static int _screenShotAt = -1;
        private static int _saveAt = -1;
        /* --state-ui：把 save-at/load-at 变成调用主程序真正的 SaveState/LoadState(slot)，
           用来验证用户按 Ctrl+F1 / Shift+F1 走的完整路径。 */
        private static bool _stateUi = false;
        private static int _stateSlot = 1;
        private static int _loadAt = -1;
        /* --state-pair "slot:saveTick:loadTick"：一次运行里做多组存/读（可重复），
           用来验证"连续读档"是否累积漂移。 */
        private static readonly List<int[]> _statePairs = new List<int[]>();
        private static int _lastFlushed = 0;
        private static string StatePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "psv-state-test.bin");
        private static string _screenShotPath;
        private static volatile bool _screenShotDone;
        private static int _flickerAt = -1;
        private static int _flickerFrames = 150;
        private static string _flickerDir;
        private static volatile bool _flickerDone;
        private static int _latencyAt = -1;
        private static string _latencyKey = "Return";
        private static int _latencyReps = 5;
        private static volatile bool _latencyDone;
        private static int _bannerAt = -1;
        private static volatile bool _bannerDone;
        /* --hold "20:NumPad6:4" = 第 20 秒按下 NumPad6 并保持 4 秒（测右摇杆这类需要持续输入的东西） */
        private static readonly List<string[]> _holds = new List<string[]>();
        /* --click "tick:x:y"：在客户区 (x,y) 注入一次左键点击（PSV 上就是前触摸板一次点按）。
           用来过"TAP TO SELECT MODE"这类必须触摸的菜单——键盘在 Vita 菜单上不生效。 */
        private static readonly List<string> _clicks = new List<string>();
        /* --coreopt key=value：在 MainForm 建好后直接给核心下发选项（诊断用，例如强制打开倒带标定）。 */
        private static readonly List<string[]> _coreOpts = new List<string[]>();

        /// <summary>
        /// 屏幕抓图（CopyFromScreen，抓客户区）。4K 最大化下 DrawToBitmap 会和 Vulkan 渲染线程抢
        /// 位图、偶发 0xC0000409，所以验收取证改抓合成后的屏幕内容；本进程带 PerMonitorV2 manifest，
        /// 拿到的是真实物理像素（3840×1949），不是 DPI 虚拟化的 1280×649。
        /// </summary>
        private static void ShotScreen()
        {
            try
            {
                Form form = _form;
                if (form == null || !form.IsHandleCreated) return;
                Point origin = form.PointToScreen(Point.Empty);
                Size size = form.ClientSize;
                Directory.CreateDirectory(Path.GetDirectoryName(_screenShotPath));
                using (Bitmap bmp = new Bitmap(size.Width, size.Height))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(origin, Point.Empty, size);
                    bmp.Save(_screenShotPath, ImageFormat.Png);
                }
                Log.AppendLine("screenshot=" + _screenShotPath + " client=" + size + " at=" + Clock.Elapsed.TotalSeconds.ToString("0.0") + "s");
            }
            catch (Exception ex)
            {
                Log.AppendLine("[shot] " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        /// <summary>
        /// 闪烁定量探针：在墙钟某秒开始，尽可能快地连续抓客户区中心区域，
        /// 每帧算一次平均亮度，用"亮度掉到中位数 50% 以下的帧数占比"当闪烁指标。
        /// 为什么要抓屏幕：闪烁是"合成器真的把某一帧呈现出来"的产物，
        /// 程序内自绘时序看不出来；CopyFromScreen 读的是 DWM 合成后的桌面，能抓到黑闪。
        /// </summary>
        private static void FlickerProbe(int frames, string dir)
        {
            try
            {
                Form form = _form;
                if (form == null || !form.IsHandleCreated) return;
                Point origin = form.PointToScreen(Point.Empty);
                Size client = form.ClientSize;
                /* 取客户区中间一块（不动边缘的黑边），只统计真实画面 */
                int w = Math.Min(800, Math.Max(64, client.Width - 80));
                int h = Math.Min(450, Math.Max(64, client.Height - 80));
                Rectangle src = new Rectangle(origin.X + (client.Width - w) / 2, origin.Y + (client.Height - h) / 2, w, h);
                List<double> lumas = new List<double>();
                double probeStart = Clock.Elapsed.TotalSeconds;
                List<Bitmap> darkShots = new List<Bitmap>();
                using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb))
                {
                    for (int i = 0; i < frames; i++)
                    {
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            g.CopyFromScreen(src.Location, Point.Empty, src.Size);
                        }
                        double luma = MeanLuma(bmp);
                        lumas.Add(luma);
                        if (luma >= 0)
                        {
                            /* 先都留着，最后只保存最暗的几帧当证据 */
                            darkShots.Add((Bitmap)bmp.Clone());
                            if (darkShots.Count > 240) { darkShots[0].Dispose(); darkShots.RemoveAt(0); }
                        }
                    }
                }
                List<double> sorted = new List<double>(lumas);
                sorted.Sort();
                double median = sorted[sorted.Count / 2];
                double min = sorted[0], max = sorted[ sorted.Count - 1 ];
                double sum = 0; foreach (double v in lumas) sum += v;
                /* 只看"画面已经稳定以后"的帧：采样窗口可能正好跨过游戏的加载/淡入，
                   那一段的黑帧不是闪烁。firstNormal = 第一帧达到中位数 85% 的帧。 */
                int firstNormal = -1;
                for (int i = 0; i < lumas.Count; i++)
                {
                    if (lumas[i] >= median * 0.85) { firstNormal = i; break; }
                }
                int steady = 0, darkSteady = 0;
                StringBuilder seq = new StringBuilder();
                for (int i = Math.Max(0, firstNormal); i < lumas.Count; i++)
                {
                    steady++;
                    if (lumas[i] < median * 0.5) darkSteady++;
                    if (seq.Length < 400) seq.Append(((int)Math.Round(lumas[i])).ToString() + " ");
                }
                StringBuilder tl = new StringBuilder();
                for (int i = Math.Max(0, firstNormal); i < lumas.Count && tl.Length < 80; i++)
                {
                    double r = median > 0.5 ? lumas[i] / median : 1.0;
                    tl.Append(r < 0.5 ? '0' : (r < 0.85 ? '.' : '1'));
                }
                Log.AppendLine(string.Format("flicker n={0} rate={1:0.0}/s median={2:0.0} min={3:0.0} max={4:0.0} mean={5:0.0}",
                    lumas.Count, lumas.Count / Math.Max(0.001, Clock.Elapsed.TotalSeconds - probeStart), median, min, max, sum / Math.Max(1, lumas.Count)));
                Log.AppendLine(string.Format("flicker steadyFrames={0} darkSteady(<50%median)={1} ({2:0.0}%)",
                    steady, darkSteady, 100.0 * darkSteady / Math.Max(1, steady)));
                Log.AppendLine("flicker timeline(1=正常 .=略暗 0=黑)=" + tl);
                Log.AppendLine("flicker luma sequence=" + seq);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                    darkShots.Sort(delegate (Bitmap a, Bitmap b) { return MeanLuma(a).CompareTo(MeanLuma(b)); });
                    for (int i = 0; i < Math.Min(3, darkShots.Count); i++)
                    {
                        string f = Path.Combine(dir, "flicker-dark" + i + ".png");
                        darkShots[i].Save(f, ImageFormat.Png);
                        Log.AppendLine("flicker dark shot=" + f + " luma=" + MeanLuma(darkShots[i]).ToString("0.0"));
                    }
                }
                foreach (Bitmap b in darkShots) b.Dispose();
            }
            catch (Exception ex)
            {
                Log.AppendLine("[flicker] " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        /// <summary>平均亮度（每 4 个像素采样一次，够快也够稳）。</summary>
        private static double MeanLuma(Bitmap bmp)
        {
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                byte[] row = new byte[bd.Stride];
                double sum = 0;
                long n = 0;
                for (int y = 0; y < bmp.Height; y += 2)
                {
                    Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), row, 0, bd.Stride);
                    for (int x = 0; x < bmp.Width * 4; x += 16)
                    {
                        sum += 0.114 * row[x] + 0.587 * row[x + 1] + 0.299 * row[x + 2];
                        n++;
                    }
                }
                return n > 0 ? sum / n : -1;
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
        }

        /// <summary>
        /// 端到端输入延迟探针：在游戏画面上连打同一个按键，量"按下 → 窗口表面出现可见变化"的毫秒数。
        ///
        /// 为什么要抓窗口 DC 而不是 CopyFromScreen：屏幕抓取被垂直同步锁在 60 次/秒（16.7ms 粒度），
        /// 量不出几十毫秒内的差别；窗口 DC 的 BitBlt 可以每秒采 5000+ 次（0.2ms 粒度）。
        /// 注意这是"到窗口表面"的延迟，再加上 DWM 合成到屏幕的 ~1 帧（16.7ms）才是玻璃到玻璃。
        /// </summary>
        private static void LatencyProbe(Keys key, int reps)
        {
            try
            {
                Form form = _form;
                if (form == null || !form.IsHandleCreated) return;
                IntPtr hwnd = form.Handle;
                RECT rc;
                GetClientRect(hwnd, out rc);
                int cw = rc.Right - rc.Left, ch = rc.Bottom - rc.Top;
                int w = Math.Min(320, Math.Max(64, cw - 40));
                int h = Math.Min(200, Math.Max(64, ch - 40));
                int offX = (cw - w) / 2, offY = (ch - h) / 2;
                IntPtr srcDc = GetDC(hwnd);
                if (srcDc == IntPtr.Zero) { Log.AppendLine("[latency] GetDC failed"); return; }
                IntPtr memDc = CreateCompatibleDC(srcDc);
                IntPtr memBmp = CreateCompatibleBitmap(srcDc, w, h);
                IntPtr oldBmp = SelectObject(memDc, memBmp);
                byte[] bits = new byte[w * h * 4];
                BITMAPINFO bmi = new BITMAPINFO();
                List<double> results = new List<double>();
                for (int rep = 0; rep < reps; rep++)
                {
                    /* 基线：先采 60 个样本，算均值与噪声（场景本身在动的话，噪声大，阈值就提高） */
                    List<double> baseSamples = new List<double>();
                    for (int i = 0; i < 60; i++) baseSamples.Add(GrabLuma(hwnd, srcDc, memDc, memBmp, w, h, offX, offY, bits, ref bmi));
                    double mean = 0;
                    foreach (double v in baseSamples) mean += v;
                    mean /= baseSamples.Count;
                    double var = 0;
                    foreach (double v in baseSamples) var += (v - mean) * (v - mean);
                    double std = Math.Sqrt(var / baseSamples.Count);
                    double threshold = Math.Max(3.0, std * 6.0);
                    long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                    Form form1 = _form;
                    form1.BeginInvoke((Action)delegate { Call("HandleGameKeyDown", key); });
                    double hitMs = -1;
                    int consecutive = 0;
                    while (elapsedMs(t0) < 800)
                    {
                        double v = GrabLuma(hwnd, srcDc, memDc, memBmp, w, h, offX, offY, bits, ref bmi);
                        if (v >= 0 && Math.Abs(v - mean) > threshold)
                        {
                            consecutive++;
                            if (consecutive >= 2) { hitMs = elapsedMs(t0); break; }
                        }
                        else consecutive = 0;
                    }
                    long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
                    form1.BeginInvoke((Action)delegate { Call("HandleGameKeyUp", key); });
                    Log.AppendLine(string.Format("latency rep={0} key={1} baseline={2:0.0} noise(std)={3:0.00} threshold={4:0.0} delta={5}",
                        rep, key, mean, std, threshold, hitMs < 0 ? ">800ms" : hitMs.ToString("0.0") + "ms"));
                    if (hitMs >= 0) results.Add(hitMs);
                    System.Threading.Thread.Sleep(1500);
                }
                if (results.Count > 0)
                {
                    results.Sort();
                    Log.AppendLine(string.Format("latency summary n={0} min={1:0.0}ms median={2:0.0}ms max={3:0.0}ms (+~16.7ms 合成到屏幕)",
                        results.Count, results[0], results[results.Count / 2], results[results.Count - 1]));
                }
                SelectObject(memDc, oldBmp);
                DeleteObject(memBmp);
                DeleteDC(memDc);
                ReleaseDC(hwnd, srcDc);
            }
            catch (Exception ex)
            {
                Log.AppendLine("[latency] " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static double elapsedMs(long t0)
        {
            return (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

        private static double GrabLuma(IntPtr hwnd, IntPtr srcDc, IntPtr memDc, IntPtr memBmp, int w, int h, int offX, int offY, byte[] bits, ref BITMAPINFO bmi)
        {
            if (!BitBlt(memDc, 0, 0, w, h, srcDc, offX, offY, 0x00CC0020)) return -1;
            bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bmi.bmiHeader.biWidth = w;
            bmi.bmiHeader.biHeight = -h;
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            bmi.bmiHeader.biCompression = 0;
            if (GetDIBits(memDc, memBmp, 0, (uint)h, bits, ref bmi, 0) == 0) return -1;
            double sum = 0;
            long n = 0;
            for (int y = 0; y < h; y += 2)
            {
                int row = y * w * 4;
                for (int x = 0; x < w * 4; x += 16)
                {
                    sum += 0.114 * bits[row + x] + 0.587 * bits[row + x + 1] + 0.299 * bits[row + x + 2];
                    n++;
                }
            }
            return n > 0 ? sum / n : -1;
        }

        /// 4K 最大化时 UI 线程被绘制占满，WinForms 的 1 秒 Timer 会被饿死（实测"42 秒"跑了 3 分钟），
        /// 所以时间点必须用墙钟线程 + BeginInvoke，不能挂在 Timer.Tick 上。
        /// </summary>
        private static void StartWatchdog()
        {
            Clock.Restart();
            System.Threading.Thread wd = new System.Threading.Thread(delegate ()
            {
                try
                {
                    while (true)
                    {
                        System.Threading.Thread.Sleep(50);
                        double el = Clock.Elapsed.TotalSeconds;
                        if (_maximizeAt > 0 && !_maximized && el >= _maximizeAt)
                        {
                            _maximized = true;
                            try
                            {
                                Form form = _form;
                                form.BeginInvoke((Action)delegate
                                {
                                    form.WindowState = FormWindowState.Maximized;
                                    Log.AppendLine("t=" + el.ToString("0.0") + "s 最大化 -> client=" + form.ClientSize + " state=" + form.WindowState);
                                });
                            }
                            catch { }
                        }
                        if (_screenShotAt > 0 && !_screenShotDone && el >= _screenShotAt)
                        {
                            _screenShotDone = true;
                            try
                            {
                                Form form = _form;
                                form.BeginInvoke((Action)delegate { ShotScreen(); });
                            }
                            catch { }
                        }
                        if (_flickerAt > 0 && !_flickerDone && el >= _flickerAt)
                        {
                            _flickerDone = true;
                            /* 在看门狗线程上采样：UI 线程该在正常画画，不能被我们占住 */
                            FlickerProbe(_flickerFrames, _flickerDir);
                        }
                        /* --hold 到点：投递"按下"，再起一个线程到时投递"松开" */
                        for (int h = 0; h < _holds.Count; h++)
                        {
                            string[] spec = _holds[h];
                            double at;
                            int secs2;
                            if (!double.TryParse(spec[0], out at) || !int.TryParse(spec[2], out secs2)) continue;
                            if (spec[1] == "done" || el < at) continue;
                            Keys key;
                            if (!Enum.TryParse<Keys>(spec[1], true, out key)) { spec[1] = "done"; continue; }
                            spec[1] = "done";
                            string keyName = spec[0] + ":" + Enum.GetName(typeof(Keys), key);
                            try
                            {
                                Form form = _form;
                                form.BeginInvoke((Action)delegate
                                {
                                    Call("HandleGameKeyDown", key);
                                    Log.AppendLine("hold down " + keyName);
                                });
                                System.Threading.Thread holder = new System.Threading.Thread(delegate ()
                                {
                                    System.Threading.Thread.Sleep(Math.Max(1, secs2) * 1000);
                                    try
                                    {
                                        form.BeginInvoke((Action)delegate
                                        {
                                            Call("HandleGameKeyUp", key);
                                            Log.AppendLine("hold up " + keyName);
                                        });
                                    }
                                    catch { }
                                });
                                holder.IsBackground = true;
                                holder.Start();
                            }
                            catch { }
                        }
                        if (_bannerAt > 0 && !_bannerDone && el >= _bannerAt)
                        {
                            _bannerDone = true;
                            try
                            {
                                Form form = _form;
                                form.BeginInvoke((Action)delegate
                                {
                                    /* 模拟核心消息（读档/载入提示条）：验证右上角那行字会不会和画面抢图层 */
                                    typeof(MainForm).GetField("_linkMessage", BindingFlags.NonPublic | BindingFlags.Instance)
                                        .SetValue(form, "测试：右上角提示条");
                                    typeof(MainForm).GetField("_linkMessageUntil", BindingFlags.NonPublic | BindingFlags.Instance)
                                        .SetValue(form, DateTime.Now.AddSeconds(12));
                                    Log.AppendLine("t=" + el.ToString("0.0") + "s 已注入提示条");
                                });
                            }
                            catch { }
                        }
                        if (_latencyAt > 0 && !_latencyDone && el >= _latencyAt)
                        {
                            _latencyDone = true;
                            Keys lk;
                            if (Enum.TryParse<Keys>(_latencyKey, true, out lk))
                            {
                                /* 在独立线程里跑，别占着看门狗 */
                                System.Threading.Thread lt = new System.Threading.Thread(delegate () { LatencyProbe(lk, _latencyReps); });
                                lt.IsBackground = true;
                                lt.Start();
                            }
                            else Log.AppendLine("[latency] 未知按键 " + _latencyKey);
                        }
                        if (el >= _secs)
                        {
                            try
                            {
                                Form form = _form;
                                form.BeginInvoke((Action)delegate
                                {
                                    Log.AppendLine("t=" + el.ToString("0.0") + "s 结束 -> client=" + form.ClientSize + " state=" + form.WindowState);
                                    form.Close();
                                });
                            }
                            catch { }
                            return;
                        }
                    }
                }
                catch { }
            });
            wd.IsBackground = true;
            wd.Name = "soak-watchdog";
            wd.Start();
        }

        private static void Tap(Keys key)
        {
            Call("HandleGameKeyDown", key);
            Application.DoEvents();
            System.Threading.Thread.Sleep(90);
            Call("HandleGameKeyUp", key);
            Application.DoEvents();
        }

        private static long PaintCount()
        {
            return (long)typeof(MainForm).GetField("PaintCount", BindingFlags.NonPublic | BindingFlags.Instance)
                .GetValue(_form);
        }

        /// <summary>
        /// 窗口截图。DrawToBitmap 会向窗口发 WM_PRINT，并在这条 UI 线程上读子控件的
        /// DIB 位图；Vulkan 路径的渲染线程同时在往那块位图里写（60/s），GDI+ 偶发抛
        /// 异常把整个进程带走（实测 2x/4x 跑十几秒就 0xC0000409）。截图是诊断手段，
        /// 失败就记一笔继续跑，不能让一次截图毁掉整轮 soak。
        /// </summary>
        private static void Shot(int second)
        {
            if (string.IsNullOrEmpty(_shotDir)) return;
            try
            {
                Directory.CreateDirectory(_shotDir);
                /* DrawToBitmap 会把非客户区（边框+标题栏）也画进来，实测偏移 (8,31)：
                   用客户区大小的位图去接整窗，会右下裁掉一条、左上多出边框，截图里绿框看着不对称。
                   改成先画整窗，再按客户区原点裁剪。 */
                Point clientOrigin = _form.PointToScreen(Point.Empty);
                int dx = Math.Max(0, clientOrigin.X - _form.Left);
                int dy = Math.Max(0, clientOrigin.Y - _form.Top);
                using (Bitmap full = new Bitmap(_form.Width, _form.Height))
                {
                    _form.DrawToBitmap(full, new Rectangle(0, 0, full.Width, full.Height));
                    int cw = Math.Max(1, Math.Min(_form.ClientSize.Width, full.Width - dx));
                    int ch = Math.Max(1, Math.Min(_form.ClientSize.Height, full.Height - dy));
                    Rectangle crop = (dx > 0 || dy > 0)
                        ? new Rectangle(dx, dy, cw, ch)
                        : new Rectangle(0, 0, cw, ch);
                    using (Bitmap bmp = full.Clone(crop, full.PixelFormat))
                    {
                        bmp.Save(Path.Combine(_shotDir, "t" + second.ToString("000") + ".png"), ImageFormat.Png);
                    }
                }
            }
            catch (Exception ex)
            {
                try
                {
                    File.AppendAllText(Path.Combine(_shotDir, "shot-errors.log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " t=" + second + " " + ex.GetType().Name + ": " + ex.Message + "\r\n");
                }
                catch { }
            }
        }

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.WriteLine("usage: PspSoakTest <iso> [core] [--secs N] [--shot-dir DIR] [--shot-every S] [--keys \"12:select,20:start\"]");
                return;
            }
            string rom = args[0];
            string core = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--secs" && i + 1 < args.Length) int.TryParse(args[i + 1], out _secs);
                else if (args[i] == "--shot-dir" && i + 1 < args.Length) _shotDir = args[i + 1];
                else if (args[i] == "--shot-every" && i + 1 < args.Length) int.TryParse(args[i + 1], out _shotEvery);
                else if (args[i] == "--keys" && i + 1 < args.Length)
                {
                    foreach (string item in args[i + 1].Split(','))
                    {
                        string[] kv = item.Split(':');
                        int at;
                        if (kv.Length == 2 && int.TryParse(kv[0], out at)) KeyAt[at] = kv[1].Trim();
                    }
                }
                else if (args[i] == "--qte" && i + 1 < args.Length)
                {
                    string[] kv = args[i + 1].Split(':');
                    int at;
                    if (kv.Length == 2 && int.TryParse(kv[0], out at) && int.TryParse(kv[1], out _qteSeconds))
                    {
                        _qteAt = at;
                    }
                }
                /* 运行到第 N 秒把窗口最大化：4K 最大化掉帧问题的定量验证要同一个窗口状态，
                   人工点最大化不可复现，这里程序化最大化（21:10 已确认"最大化空转"其实是吞吐不足）。 */
                else if (args[i] == "--maximize-at" && i + 1 < args.Length)
                {
                    int.TryParse(args[i + 1], out _maximizeAt);
                }
                else if (args[i] == "--save-at" && i + 1 < args.Length)
                {
                    int.TryParse(args[i + 1], out _saveAt);
                }
                else if (args[i] == "--load-at" && i + 1 < args.Length)
                {
                    int.TryParse(args[i + 1], out _loadAt);
                }
                else if (args[i] == "--state-ui")
                {
                    _stateUi = true;
                }
                else if (args[i] == "--state-slot" && i + 1 < args.Length)
                {
                    int.TryParse(args[i + 1], out _stateSlot);
                }
                else if (args[i] == "--state-pair" && i + 1 < args.Length)
                {
                    string[] sp = args[i + 1].Split(':');
                    int pslot, psa, pla;
                    if (sp.Length == 3 && int.TryParse(sp[0], out pslot) && int.TryParse(sp[1], out psa) && int.TryParse(sp[2], out pla))
                        _statePairs.Add(new[] { pslot, psa, pla });
                }
                else if (args[i] == "--screen-shot-at" && i + 1 < args.Length)
                {
                    int.TryParse(args[i + 1], out _screenShotAt);
                }
                else if (args[i] == "--screen-shot-path" && i + 1 < args.Length)
                {
                    _screenShotPath = args[i + 1];
                }
                else if (args[i] == "--flicker-at" && i + 1 < args.Length)
                {
                    int.TryParse(args[i + 1], out _flickerAt);
                }
                else if (args[i] == "--flicker-frames" && i + 1 < args.Length)
                {
                    int.TryParse(args[i + 1], out _flickerFrames);
                }
                else if (args[i] == "--flicker-dir" && i + 1 < args.Length)
                {
                    _flickerDir = args[i + 1];
                }
                else if (args[i] == "--latency-at" && i + 1 < args.Length) { int.TryParse(args[i + 1], out _latencyAt); }
                else if (args[i] == "--latency-key" && i + 1 < args.Length) { _latencyKey = args[i + 1]; }
                else if (args[i] == "--latency-reps" && i + 1 < args.Length) { int.TryParse(args[i + 1], out _latencyReps); }
                else if (args[i] == "--banner-at" && i + 1 < args.Length)
                {
                    int.TryParse(args[i + 1], out _bannerAt);
                }
                else if (args[i] == "--hold" && i + 1 < args.Length)
                {
                    string[] parts = args[i + 1].Split(':');
                    if (parts.Length == 3) _holds.Add(parts);
                }
                else if (args[i] == "--coreopt" && i + 1 < args.Length)
                {
                    int eq = args[i + 1].IndexOf('=');
                    if (eq > 0) _coreOpts.Add(new[] { args[i + 1].Substring(0, eq), args[i + 1].Substring(eq + 1) });
                }
                else if (args[i] == "--click" && i + 1 < args.Length)
                {
                    _clicks.Add(args[i + 1]);
                }
            }

            try
            {
                _form = new MainForm(rom, core, false, null, null, 0, true);
                _core = (LibretroCore)typeof(MainForm).GetField("_core", BindingFlags.NonPublic | BindingFlags.Instance)
                    .GetValue(_form);
                _prevAt = DateTime.Now;
                _form.Shown += delegate
                {
                    foreach (string[] kv in _coreOpts)
                    {
                        try { _core.SetCoreOption(kv[0], kv[1]); Log.AppendLine("coreopt " + kv[0] + "=" + kv[1]); } catch { }
                    }
                    /* 墙钟看门狗：4K 最大化时 UI 线程被绘制占满，WinForms 的 1 秒 Timer 会被饿死
                       （实测 t=42 要跑 3 分钟才到），所以"什么时候最大化/什么时候结束"必须用墙钟线程，
                       不能挂在 Timer.Tick 上。 */
                    StartWatchdog();
                    Timer t = new Timer();
                    t.Interval = 1000;
                    t.Tick += delegate
                    {
                        _tick++;
                        try
                        {
                            string keyName;
                            if (KeyAt.TryGetValue(_tick, out keyName))
                            {
                                if (string.Equals(keyName, "f9", StringComparison.OrdinalIgnoreCase))
                                {
                                    Call("NextFdsDisk");
                                    Log.AppendLine("t=" + _tick + " key=f9 (换盘)");
                                }
                                else
                                {
                                Keys key;
                                if (KeyMap.TryGetValue(keyName, out key))
                                {
                                    Tap(key);
                                    Log.AppendLine("t=" + _tick + " key=" + keyName);
                                }
                                }
                            }

                            /* 触摸点击注入（PSV 菜单必须触摸） */
                            foreach (string clickSpec in _clicks)
                            {
                                string[] cp = clickSpec.Split(':');
                                int ct, cx, cy;
                                if (cp.Length == 3 && int.TryParse(cp[0], out ct) && ct == _tick
                                    && int.TryParse(cp[1], out cx) && int.TryParse(cp[2], out cy))
                                    ClickAt(cx, cy);
                            }

                            /* QTE：快速交替 L/R（战神开场的 QTE 需要）。 */
                            if (_qteAt > 0 && _tick == _qteAt)
                            {
                                int n = Math.Max(4, _qteSeconds * 6);
                                Log.AppendLine("t=" + _tick + " QTE L/R x" + n);
                                for (int i = 0; i < n; i++)
                                {
                                    Tap(i % 2 == 0 ? Keys.A : Keys.S);
                                    System.Threading.Thread.Sleep(30);
                                }
                            }

                            /* 运行到指定秒程序化最大化（4K 掉帧定量验证用） */
                            if (_maximizeAt > 0 && _tick == _maximizeAt)
                            {
                                _form.WindowState = FormWindowState.Maximized;
                                Application.DoEvents();
                                Log.AppendLine("t=" + _tick + " 最大化 -> client=" + _form.ClientSize + " state=" + _form.WindowState);
                            }

                            DateTime now = DateTime.Now;
                            double dt = (now - _prevAt).TotalSeconds;
                            double fps = (_core.FrameCount - _prevFrames) / dt;
                            double paint = (PaintCount() - _prevPaints) / dt;
                            _prevFrames = _core.FrameCount;
                            _prevPaints = PaintCount();
                            _prevAt = now;
                            if (_tick > 1)
                            {
                                _sumFps += fps;
                                _sumPaint += paint;
                                _samples++;
                            }
                            if (_core.MaxRunGapMs > _maxGap) _maxGap = _core.MaxRunGapMs;
                            _longRuns += _core.LongRunGaps;
                            Log.AppendLine(string.Format(
                                "t={0,3} fps={1,5:0.0} paint={2,5:0.0} maxGap={3,5:0.0} longRuns={4} audio[{5}]",
                                _tick, fps, paint, _core.MaxRunGapMs, _core.LongRunGaps, _core.AudioStats()));
                            _core.MaxRunGapMs = 0;
                            _core.LongRunGaps = 0;

                            if (_shotEvery > 0 && _tick % _shotEvery == 0) Shot(_tick);
                            /* 立即落盘：状态恢复可能把进程搞崩，日志不能等到最后才写 */
                            try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "psp-soak-trace.txt"), Log.ToString().Substring(_lastFlushed)); _lastFlushed = Log.Length; } catch { }
                            /* 即时存档实验：直接调核心的 serialize/unserialize（绕开前端的槽位/弹窗逻辑） */
                            /* --state-ui：改为调用主程序真正的 SaveState/LoadState(slot)，
                               用于验证"用户按 Ctrl+F1 / Shift+F1"走的完整路径（含画面留底与差异报告）。 */
                            if (_stateUi && _tick == _saveAt)
                            {
                                try
                                {
                                    Call("SaveState", _stateSlot);
                                    Log.AppendLine("SAVE-UI t=" + _tick + " slot=" + _stateSlot);
                                }
                                catch (Exception exSaveUi) { Log.AppendLine("SAVE-UI t=" + _tick + " [EX] " + exSaveUi.GetType().Name + ": " + exSaveUi.Message); }
                            }
                            if (_stateUi && _tick == _loadAt)
                            {
                                try
                                {
                                    Call("LoadState", _stateSlot);
                                    Log.AppendLine("LOAD-UI t=" + _tick + " slot=" + _stateSlot);
                                }
                                catch (Exception exLoadUi) { Log.AppendLine("LOAD-UI t=" + _tick + " [EX] " + exLoadUi.GetType().Name + ": " + exLoadUi.Message); }
                            }
                            /* --state-pair：一次运行里多组 SaveState/LoadState。
                               saveTick < 0 表示"只读不存"（同一个存档反复读）。 */
                            if (_stateUi)
                            {
                                foreach (int[] pair in _statePairs)
                                {
                                    if (pair[1] >= 0 && _tick == pair[1])
                                    {
                                        try { Call("SaveState", pair[0]); Log.AppendLine("SAVE-UI t=" + _tick + " slot=" + pair[0]); }
                                        catch (Exception exPairSave) { Log.AppendLine("SAVE-UI t=" + _tick + " [EX] " + exPairSave.GetType().Name + ": " + exPairSave.Message); }
                                    }
                                    if (pair[2] >= 0 && _tick == pair[2])
                                    {
                                        try { Call("LoadState", pair[0]); Log.AppendLine("LOAD-UI t=" + _tick + " slot=" + pair[0]); }
                                        catch (Exception exPairLoad) { Log.AppendLine("LOAD-UI t=" + _tick + " [EX] " + exPairLoad.GetType().Name + ": " + exPairLoad.Message); }
                                    }
                                }
                            }
                            if (!_stateUi && _tick == _saveAt)
                            {
                                var sws = System.Diagnostics.Stopwatch.StartNew();
                                byte[] st = null;
                                /* 生产路径是 RunOnEmuThread（渲染线程）里序列化；UI 线程直接调会和
                                   retro_run 并发，测出来的结论不可信。这里走同一条路。 */
                                Action saveAct = delegate { st = _core.Serialize(); };
                                try
                                {
                                    if (_miRunOnEmuThread != null) _miRunOnEmuThread.Invoke(_form, new object[] { saveAct });
                                    else saveAct();
                                }
                                catch (Exception exSave) { Log.AppendLine("SAVE t=" + _tick + " [EX] " + exSave.GetType().Name + ": " + exSave.Message); }
                                sws.Stop();
                                if (st == null) Log.AppendLine("SAVE t=" + _tick + " 失败（核心未提供状态）");
                                else
                                {
                                    File.WriteAllBytes(StatePath, st);
                                    Log.AppendLine("SAVE t=" + _tick + " 耗时=" + sws.ElapsedMilliseconds + "ms 大小=" + st.Length);
                                }
                            }
                            if (!_stateUi && _tick == _loadAt)
                            {
                                if (!File.Exists(StatePath)) Log.AppendLine("LOAD t=" + _tick + " 失败（没有存档文件）");
                                else
                                {
                                    byte[] st = File.ReadAllBytes(StatePath);
                                    var swl = System.Diagnostics.Stopwatch.StartNew();
                                    bool ok = false;
                                    Action loadAct = delegate { ok = _core.Unserialize(st); };
                                    try
                                    {
                                        if (_miRunOnEmuThread != null) _miRunOnEmuThread.Invoke(_form, new object[] { loadAct });
                                        else loadAct();
                                    }
                                    catch (Exception exLoad) { Log.AppendLine("LOAD t=" + _tick + " [EX] " + exLoad.GetType().Name + ": " + exLoad.Message); }
                                    swl.Stop();
                                    Log.AppendLine("LOAD t=" + _tick + " " + (ok ? "成功" : "失败") + " 耗时=" + swl.ElapsedMilliseconds + "ms 大小=" + st.Length);
                                }
                            }

                            if (_tick >= _secs)
                            {
                                t.Stop();
                                double avgF = _sumFps / Math.Max(1, _samples);
                                double avgP = _sumPaint / Math.Max(1, _samples);
                                /* 目标帧率取核心最后上报的 timing.fps：DC 的 30fps 游戏会被 Flycast
                                   报成 29.97（前端据此按 30Hz 排帧），不能拿 50 当硬门槛。 */
                                double targetF = _core.AvInfo.timing.fps > 1.0 ? _core.AvInfo.timing.fps : 60.0;
                                bool ok = _samples > 0 && _core.HasGame && avgF >= Math.Min(50.0, targetF * 0.9);
                                Log.AppendLine("avg_fps=" + avgF.ToString("0.0") + " avg_paint=" + avgP.ToString("0.0") +
                                    " target_fps=" + targetF.ToString("0.0") +
                                    " maxGapOverall=" + _maxGap.ToString("0.0") + " longRunsTotal=" + _longRuns);
                                Log.AppendLine("RESULT: " + (ok ? "PASS" : "FAIL"));
                                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "psp-soak-report.txt"),
                                    Log.ToString(), Encoding.UTF8);
                                Console.Write(Log.ToString());
                                _form.Close();
                            }
                        }
                        catch (Exception ex)
                        {
                            Log.AppendLine("[EX] " + ex.GetType().Name + ": " + ex.Message);
                        }
                    };
                    t.Start();
                };
                Application.Run(_form);
                /* 看门狗按墙钟关窗后走这里：把墙钟时长和样本数落盘（Timer 被饿死时样本可能很少，
                   真正可信的每秒数据在 notes\rate.log 里，由渲染线程写）。 */
                try
                {
                    double avgF = _sumFps / Math.Max(1, _samples);
                    Log.AppendLine("wall_seconds=" + Clock.Elapsed.TotalSeconds.ToString("0.0") + " samples=" + _samples);
                    Log.AppendLine("avg_fps=" + avgF.ToString("0.0") + " avg_paint=" + (_sumPaint / Math.Max(1, _samples)).ToString("0.0")
                        + " maxGapOverall=" + _maxGap.ToString("0.0") + " longRunsTotal=" + _longRuns);
                    Log.AppendLine("RESULT: " + (_samples > 0 && avgF >= 50.0 ? "PASS" : "FAIL"));
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "psp-soak-report.txt"),
                        Log.ToString(), Encoding.UTF8);
                    Console.Write(Log.ToString());
                }
                catch { }
                /* Application.Run 返回后进程偶尔还有前台线程不退（实测 GBA 一条 16 秒的任务里出现过，
                   报告已落盘但进程挂着，自动化脚本会一直等）→ 直接退出，不让验收卡住。 */
                Environment.Exit(0);
            }
            catch (Exception ex)
            {
                Console.WriteLine("[error] " + ex);
            }
        }
    }
}
