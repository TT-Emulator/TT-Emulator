using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace RetroTool
{
    /// <summary>手柄全功能测试窗口：按键/摇杆/扳机/触摸板/6 轴/扬声器/麦克风。</summary>
    internal sealed class ControllerProbe : Form
    {
        private const uint SDL_INIT_GAMECONTROLLER = 0x00002000;
        private const int SDL_SENSOR_ACCEL = 1;
        private const int SDL_SENSOR_GYRO = 2;

        [DllImport("SDL2.dll")] private static extern int SDL_Init(uint flags);
        [DllImport("SDL2.dll")] private static extern int SDL_NumJoysticks();
        [DllImport("SDL2.dll")] private static extern int SDL_IsGameController(int index);
        [DllImport("SDL2.dll")] private static extern IntPtr SDL_GameControllerOpen(int index);
        [DllImport("SDL2.dll")] private static extern IntPtr SDL_GameControllerName(IntPtr c);
        [DllImport("SDL2.dll")] private static extern ushort SDL_GameControllerGetVendor(IntPtr c);
        [DllImport("SDL2.dll")] private static extern ushort SDL_GameControllerGetProduct(IntPtr c);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerHasSensor(IntPtr c, int type);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerSetSensorEnabled(IntPtr c, int type, int enabled);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerGetSensorData(IntPtr c, int type, float[] data, int count);
        [DllImport("SDL2.dll")] private static extern float SDL_GameControllerGetSensorDataRate(IntPtr c, int type);
        [DllImport("SDL2.dll")] private static extern byte SDL_GameControllerGetButton(IntPtr c, int button);
        [DllImport("SDL2.dll")] private static extern short SDL_GameControllerGetAxis(IntPtr c, int axis);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerGetNumTouchpads(IntPtr c);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerGetTouchpadFinger(IntPtr c, int touchpad, int finger,
            out byte state, out float x, out float y, out float pressure);
        [DllImport("SDL2.dll")] private static extern ButtonBind SDL_GameControllerGetBindForButton(IntPtr c, int button);
        [DllImport("SDL2.dll")] private static extern void SDL_GameControllerUpdate();
        [DllImport("SDL2.dll")] private static extern void SDL_Quit();

        [StructLayout(LayoutKind.Sequential)]
        private struct ButtonBind { public int bindType; public int b0, b1, b2; }

        private static readonly string[] ButtonNames =
        {
            "A", "B", "X", "Y", "Back", "Guide", "Start", "L3", "R3", "LB", "RB",
            "Up", "Down", "Left", "Right", "Misc1", "Paddle1", "Paddle2", "Paddle3", "Paddle4", "Touchpad"
        };
        private static readonly string[] AxisNames = { "LX", "LY", "RX", "RY", "LT", "RT" };

        private readonly IntPtr _c;
        private readonly System.Collections.Generic.List<int> _btnIndex = new System.Collections.Generic.List<int>();
        private readonly System.Collections.Generic.List<Label> _btnLabels = new System.Collections.Generic.List<Label>();
        private readonly bool[] _last = new bool[21];
        private readonly Label[] _axis = new Label[6];
        private readonly Label _info = new Label();
        private readonly Label _touch = new Label();
        private readonly Label _motion = new Label();
        private readonly Label _battery = new Label();
        private readonly TextBox _log = new TextBox();
        private readonly Timer _timer = new Timer();
        private readonly float[] _accel = new float[3];
        private readonly float[] _gyro = new float[3];

        private readonly ComboBox _spkCombo = new ComboBox();
        private readonly ComboBox _micCombo = new ComboBox();
        private readonly ComboBox _chCombo = new ComboBox();
        private readonly Button _spkBtn = new Button();
        private readonly Button _micBtn = new Button();
        private readonly ProgressBar _micBar = new ProgressBar();
        private readonly Label _micLbl = new Label();
        private readonly Label _audioInfo = new Label();
        private WaveInEvent _waveIn;
        private volatile int _micPeak;

        internal ControllerProbe(IntPtr controller)
        {
            _c = controller;
            Text = "手柄测试 - " + NameOf(controller);
            ClientSize = new Size(Dpi.S(780), Dpi.S(720));
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = SystemColors.Control;

            _info.SetBounds(Dpi.S(12), Dpi.S(10), Dpi.S(750), Dpi.S(44));
            Controls.Add(_info);

            Label bl = new Label { Text = "按键（按下变绿；本手柄没有的键不显示）" };
            bl.SetBounds(Dpi.S(12), Dpi.S(58), Dpi.S(400), Dpi.S(20));
            Controls.Add(bl);
            for (int i = 0; i < ButtonNames.Length; i++)
            {
                ButtonBind bind = SDL_GameControllerGetBindForButton(controller, i);
                if (bind.bindType == 0) continue;
                Label l = new Label();
                l.Text = ButtonNames[i];
                l.TextAlign = ContentAlignment.MiddleCenter;
                l.BorderStyle = BorderStyle.FixedSingle;
                int k = _btnLabels.Count;
                l.SetBounds(Dpi.S(12 + (k % 7) * 104), Dpi.S(80 + (k / 7) * 32), Dpi.S(100), Dpi.S(28));
                Controls.Add(l);
                _btnLabels.Add(l);
                _btnIndex.Add(i);
            }

            Label al = new Label { Text = "摇杆/扳机" };
            al.SetBounds(Dpi.S(12), Dpi.S(184), Dpi.S(200), Dpi.S(20));
            Controls.Add(al);
            for (int i = 0; i < _axis.Length; i++)
            {
                Label l = new Label();
                l.BorderStyle = BorderStyle.FixedSingle;
                l.SetBounds(Dpi.S(12), Dpi.S(206 + i * 26), Dpi.S(300), Dpi.S(22));
                Controls.Add(l);
                _axis[i] = l;
            }

            _touch.SetBounds(Dpi.S(340), Dpi.S(184), Dpi.S(420), Dpi.S(90));
            _touch.BorderStyle = BorderStyle.FixedSingle;
            Controls.Add(_touch);

            _motion.SetBounds(Dpi.S(340), Dpi.S(284), Dpi.S(420), Dpi.S(90));
            _motion.BorderStyle = BorderStyle.FixedSingle;
            Controls.Add(_motion);

            _battery.SetBounds(Dpi.S(12), Dpi.S(370), Dpi.S(750), Dpi.S(22));
            Controls.Add(_battery);

            _log.Multiline = true;
            _log.ScrollBars = ScrollBars.Vertical;
            _log.ReadOnly = true;
            _log.SetBounds(Dpi.S(12), Dpi.S(396), Dpi.S(750), Dpi.S(118));
            Controls.Add(_log);

            Label audioTitle = new Label { Text = "扬声器 / 麦克风测试（自动选 DualSense）" };
            audioTitle.SetBounds(Dpi.S(12), Dpi.S(522), Dpi.S(450), Dpi.S(20));
            Controls.Add(audioTitle);

            _spkCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _spkCombo.SetBounds(Dpi.S(12), Dpi.S(544), Dpi.S(330), Dpi.S(26));
            Controls.Add(_spkCombo);

            _spkBtn.Text = "播放 6 秒 1kHz";
            _spkBtn.SetBounds(Dpi.S(352), Dpi.S(543), Dpi.S(160), Dpi.S(28));
            _spkBtn.Click += delegate { PlayTestTone(); };
            Controls.Add(_spkBtn);

            _chCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _chCombo.Items.Add("0/1 扬声器");
            _chCombo.Items.Add("2/3 震动");
            _chCombo.Items.Add("全部声道");
            _chCombo.SelectedIndex = 0;
            _chCombo.SetBounds(Dpi.S(520), Dpi.S(544), Dpi.S(140), Dpi.S(26));
            Controls.Add(_chCombo);
            _micCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            Button hidBtn = new Button();
            hidBtn.Text = "切到手柄扬声器 (HID)";
            hidBtn.SetBounds(Dpi.S(12), Dpi.S(580), Dpi.S(220), Dpi.S(28));
            hidBtn.Click += delegate
            {
                string log;
                bool ok = DualSenseHid.SetInternalSpeaker(out log);
                _log.AppendText((ok ? "HID: " : "HID失败: ") + log + "\r\n");
            };
            Controls.Add(hidBtn);
            _micCombo.SetBounds(Dpi.S(12), Dpi.S(620), Dpi.S(330), Dpi.S(26));
            Controls.Add(_micCombo);

            _micBtn.Text = "开始麦克风";
            _micBtn.SetBounds(Dpi.S(352), Dpi.S(619), Dpi.S(120), Dpi.S(28));
            _micBtn.Click += delegate { ToggleMic(); };
            Controls.Add(_micBtn);

            _micBar.SetBounds(Dpi.S(482), Dpi.S(619), Dpi.S(170), Dpi.S(28));
            _micBar.Minimum = 0;
            _micBar.Maximum = 100;
            Controls.Add(_micBar);

            _micLbl.SetBounds(Dpi.S(660), Dpi.S(620), Dpi.S(100), Dpi.S(24));
            _micLbl.Text = "无输入";
            Controls.Add(_micLbl);

            _audioInfo.SetBounds(Dpi.S(12), Dpi.S(660), Dpi.S(750), Dpi.S(22));
            _audioInfo.ForeColor = Color.FromArgb(70, 76, 86);
            Controls.Add(_audioInfo);

            _timer.Interval = 16;
            _timer.Tick += delegate { Poll(); };
            Shown += delegate { _timer.Start(); };
            FormClosed += delegate
            {
                _timer.Stop();
                StopMic();
            };

            RefreshInfo();
            FillAudioDevices();
        }

        private static string NameOf(IntPtr c)
        {
            IntPtr p = SDL_GameControllerName(c);
            return p == IntPtr.Zero ? "?" : Marshal.PtrToStringAnsi(p);
        }

        private void RefreshInfo()
        {
            bool accel = SDL_GameControllerHasSensor(_c, SDL_SENSOR_ACCEL) == 1;
            bool gyro = SDL_GameControllerHasSensor(_c, SDL_SENSOR_GYRO) == 1;
            if (accel) SDL_GameControllerSetSensorEnabled(_c, SDL_SENSOR_ACCEL, 1);
            if (gyro) SDL_GameControllerSetSensorEnabled(_c, SDL_SENSOR_GYRO, 1);
            int pads = SDL_GameControllerGetNumTouchpads(_c);
            _info.Text = string.Format("{0}\r\nVID:PID={1:X4}:{2:X4}  6轴 accel={3} gyro={4}  触摸板={5}",
                NameOf(_c), SDL_GameControllerGetVendor(_c), SDL_GameControllerGetProduct(_c),
                accel ? "有(" + SDL_GameControllerGetSensorDataRate(_c, SDL_SENSOR_ACCEL).ToString("0") + "Hz)" : "无",
                gyro ? "有(" + SDL_GameControllerGetSensorDataRate(_c, SDL_SENSOR_GYRO).ToString("0") + "Hz)" : "无",
                pads);
            _log.AppendText("打开: " + NameOf(_c) + "，触摸板数量=" + pads + "\r\n");
        }

        private void FillAudioDevices()
        {
            _spkCombo.Items.Clear();
            int spkSel = -1;
            try
            {
                using (MMDeviceEnumerator en = new MMDeviceEnumerator())
                {
                    foreach (MMDevice d in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                    {
                        _spkCombo.Items.Add(d.FriendlyName);
                        if (d.FriendlyName.IndexOf("DualSense", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            d.FriendlyName.IndexOf("Wireless Controller", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            spkSel = _spkCombo.Items.Count - 1;
                        }
                    }
                }
            }
            catch { }
            if (spkSel < 0 && _spkCombo.Items.Count > 0) spkSel = 0;
            if (spkSel >= 0) _spkCombo.SelectedIndex = spkSel;

            _micCombo.Items.Clear();
            int micSel = -1;
            for (int i = 0; i < WaveIn.DeviceCount; i++)
            {
                WaveInCapabilities cap = WaveIn.GetCapabilities(i);
                string name = string.IsNullOrEmpty(cap.ProductName) ? ("输入 " + i) : cap.ProductName;
                _micCombo.Items.Add(i + ": " + name);
                if (name.IndexOf("DualSense", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Wireless Controller", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    micSel = _micCombo.Items.Count - 1;
                }
            }
            if (micSel < 0 && _micCombo.Items.Count > 0) micSel = 0;
            if (micSel >= 0) _micCombo.SelectedIndex = micSel;

            _audioInfo.Text = "输出设备 " + _spkCombo.Items.Count + " 个，输入设备 " + WaveIn.DeviceCount +
                " 个；点按钮试声音/说话看电平。";
        }

        private static int DeviceOf(object item)
        {
            string s = item == null ? "" : item.ToString();
            int colon = s.IndexOf(':');
            int id;
            if (colon > 0 && int.TryParse(s.Substring(0, colon), out id)) return id;
            return 0;
        }

        private void EnsureSpeakerVolume(string friendlyName)
        {
            try
            {
                using (MMDeviceEnumerator en = new MMDeviceEnumerator())
                {
                    foreach (MMDevice d in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                    {
                        if (!string.Equals(d.FriendlyName, friendlyName, StringComparison.OrdinalIgnoreCase)) continue;
                        d.AudioEndpointVolume.Mute = false;
                        d.AudioEndpointVolume.MasterVolumeLevelScalar = 1.0f;
                        _log.AppendText("输出音量已设为 100%: " + d.FriendlyName + "\r\n");
                    }
                }
            }
            catch (Exception ex)
            {
                _log.AppendText("设置输出音量失败: " + ex.Message + "\r\n");
            }
        }

        private void PlayTestTone()
        {
            if (_spkCombo.SelectedIndex < 0) return;
            string target = _spkCombo.SelectedItem.ToString();
            try
            {
                EnsureSpeakerVolume(target);
                const int rate = 48000;
                using (MMDeviceEnumerator en = new MMDeviceEnumerator())
                {
                    MMDevice dev = null;
                    foreach (MMDevice d in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                    {
                        if (string.Equals(d.FriendlyName, target, StringComparison.OrdinalIgnoreCase)) { dev = d; break; }
                    }
                    if (dev == null)
                    {
                        _log.AppendText("找不到输出设备: " + target + "\r\n");
                        return;
                    }
                    WaveFormat mf = dev.AudioClient.MixFormat;
                    int ch = mf.Channels > 0 ? mf.Channels : 2;
                    int frames = mf.SampleRate * 6;
                    float[] f = new float[frames * ch];
                    for (int i = 0; i < frames; i++)
                    {
                        float v = (float)(Math.Sin(2 * Math.PI * 1000.0 * i / mf.SampleRate) * 0.3);
                        for (int c = 0; c < ch; c++)
                        {
                            int mode = _chCombo.SelectedIndex;
                            if (mode == 0 && c > 1) continue;
                            if (mode == 1 && c < 2) continue;
                            f[i * ch + c] = v;
                        }
                    }
                    byte[] bytes = new byte[f.Length * 4];
                    Buffer.BlockCopy(f, 0, bytes, 0, bytes.Length);
                    _log.AppendText("端点格式: " + mf.SampleRate + "Hz/" + ch + "ch/" + mf.BitsPerSample + "bit\r\n");
                    RawSourceWaveStream raw = new RawSourceWaveStream(new MemoryStream(bytes), WaveFormat.CreateIeeeFloatWaveFormat(mf.SampleRate, ch));
                    using (WasapiOut wo = new WasapiOut(dev, AudioClientShareMode.Shared, false, 100))
                    {
                        wo.Init(raw);
                        wo.Play();
                        System.Threading.Thread.Sleep(6300);
                        wo.Stop();
                    }
                }
                _log.AppendText(DateTime.Now.ToString("HH:mm:ss.fff") + "  播放测试音 → " + target + "\r\n");
            }
            catch (Exception ex)
            {
                _log.AppendText("播放失败: " + ex.Message + "\r\n");
            }
        }

        private void ToggleMic()
        {
            if (_waveIn != null)
            {
                StopMic();
                return;
            }
            if (_micCombo.SelectedIndex < 0) return;
            try
            {
                WaveInEvent mic = new WaveInEvent();
                mic.DeviceNumber = DeviceOf(_micCombo.SelectedItem);
                mic.WaveFormat = new WaveFormat(48000, 16, 1);
                mic.BufferMilliseconds = 50;
                mic.DataAvailable += delegate(object s, WaveInEventArgs e)
                {
                    int peak = 0;
                    for (int i = 0; i + 1 < e.BytesRecorded; i += 2)
                    {
                        short v = (short)(e.Buffer[i] | (e.Buffer[i + 1] << 8));
                        int a = Math.Abs((int)v);
                        if (a > peak) peak = a;
                    }
                    _micPeak = peak;
                };
                _waveIn = mic;
                mic.StartRecording();
                _micBtn.Text = "停止麦克风";
                _log.AppendText(DateTime.Now.ToString("HH:mm:ss.fff") + "  麦克风开始 → " + _micCombo.SelectedItem + "\r\n");
            }
            catch (Exception ex)
            {
                _log.AppendText("麦克风失败: " + ex.Message + "\r\n");
                StopMic();
            }
        }

        private void StopMic()
        {
            if (_waveIn != null)
            {
                try { _waveIn.StopRecording(); _waveIn.Dispose(); } catch { }
                _waveIn = null;
            }
            _micBtn.Text = "开始麦克风";
            _micPeak = 0;
        }

        private void Poll()
        {
            SDL_GameControllerUpdate();
            for (int k = 0; k < _btnIndex.Count; k++)
            {
                int i = _btnIndex[k];
                bool down = SDL_GameControllerGetButton(_c, i) != 0;
                if (down != _last[i])
                {
                    _btnLabels[k].BackColor = down ? Color.LightGreen : SystemColors.Control;
                    _log.AppendText(DateTime.Now.ToString("HH:mm:ss.fff") + "  " + ButtonNames[i] + (down ? " ↓" : " ↑") + "\r\n");
                    _last[i] = down;
                }
            }
            for (int i = 0; i < _axis.Length; i++)
            {
                short v = SDL_GameControllerGetAxis(_c, i);
                _axis[i].Text = AxisNames[i] + " = " + v;
            }

            string touch = "触摸板：-";
            int pads = SDL_GameControllerGetNumTouchpads(_c);
            for (int t = 0; t < pads; t++)
            {
                byte state; float x, y, p;
                if (SDL_GameControllerGetTouchpadFinger(_c, t, 0, out state, out x, out y, out p) == 0 &&
                    (state != 0 || x != 0 || y != 0))
                {
                    touch = string.Format("触摸板{0}: 状态={1}  x={2:0.000} y={3:0.000} 压力={4:0.00}", t, state, x, y, p);
                }
            }
            _touch.Text = touch;

            bool hasAcc = SDL_GameControllerHasSensor(_c, SDL_SENSOR_ACCEL) == 1;
            bool hasGyro = SDL_GameControllerHasSensor(_c, SDL_SENSOR_GYRO) == 1;
            if (hasAcc) SDL_GameControllerGetSensorData(_c, SDL_SENSOR_ACCEL, _accel, 3);
            if (hasGyro) SDL_GameControllerGetSensorData(_c, SDL_SENSOR_GYRO, _gyro, 3);
            _motion.Text = string.Format("6轴：\r\nacc=({0:0.00},{1:0.00},{2:0.00}) m/s²\r\ngyro=({3:0.00},{4:0.00},{5:0.00}) rad/s",
                _accel[0], _accel[1], _accel[2], _gyro[0], _gyro[1], _gyro[2]);

            int peak = _micPeak;
            _micBar.Value = (int)Math.Min(100L, peak * 100L / 32768L);
            _micLbl.Text = peak <= 0 ? "无输入" :
                ((int)(20.0 * Math.Log10(peak / 32768.0 + 1e-9))).ToString() + " dB";
        }

        [STAThread]
        private static void Main()
        {
            if (SDL_Init(SDL_INIT_GAMECONTROLLER) != 0)
            {
                MessageBox.Show("SDL_Init 失败");
                return;
            }
            int count = SDL_NumJoysticks();
            IntPtr controller = IntPtr.Zero;
            for (int i = 0; i < count; i++)
            {
                if (SDL_IsGameController(i) == 1)
                {
                    controller = SDL_GameControllerOpen(i);
                    if (controller != IntPtr.Zero) break;
                }
            }
            if (controller == IntPtr.Zero)
            {
                MessageBox.Show("没有检测到手柄（joysticks=" + count + "）");
                SDL_Quit();
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new ControllerProbe(controller));
            SDL_Quit();
        }
    }
}
