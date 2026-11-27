using System;
using System.Drawing;
using System.Windows.Forms;

namespace RetroTool
{
    internal sealed class LatencyForm : Form
    {
        private readonly AudioPlayer _audio;
        private readonly Timer _flash;
        private readonly Label _label;
        private bool _spaceHeld;

        public LatencyForm()
        {
            Text = "音频延迟测试";
            ClientSize = new Size(640, 360);
            BackColor = Color.Black;
            KeyPreview = true;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei", 12f);

            _label = new Label();
            _label.Dock = DockStyle.Fill;
            _label.TextAlign = ContentAlignment.MiddleCenter;
            _label.ForeColor = Color.White;
            _label.Text = "按 空格：画面闪白 + 发声\r\n\r\n听“声音”比“闪光”晚多少\r\n\r\nEsc 退出";
            Controls.Add(_label);

            _flash = new Timer();
            _flash.Interval = 80;
            _flash.Tick += delegate
            {
                _flash.Stop();
                BackColor = Color.Black;
                _label.ForeColor = Color.White;
            };

            _audio = new AudioPlayer();
            if (!_audio.Open(65536))
            {
                _label.Text = "音频设备打开失败";
            }
            else
            {
                _label.Text = string.Format(
                    "按 空格：画面闪白 + 发声\r\n\r\n听“声音”比“闪光”晚多少\r\n\r\n缓冲 {0:0} ms\r\n\r\nEsc 退出",
                    _audio.BufferMilliseconds);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            if (e.KeyCode == Keys.Escape)
            {
                Close();
                return;
            }

            if (e.KeyCode == Keys.Space && !_spaceHeld)
            {
                _spaceHeld = true;
                Flash();
                Beep();
                e.Handled = true;
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (e.KeyCode == Keys.Space)
            {
                _spaceHeld = false;
            }
        }

        private void Flash()
        {
            BackColor = Color.White;
            _label.ForeColor = Color.Black;
            _flash.Stop();
            _flash.Start();
        }

        private void Beep()
        {
            int rate = _audio.OutputRate;
            if (rate <= 0) return;

            int frames = rate * 120 / 1000;
            short[] buf = new short[frames * 2];
            int fade = 300;

            for (int i = 0; i < frames; i++)
            {
                double t = (double)i / rate;
                double env = 1.0;
                if (i > frames - fade)
                {
                    env = (double)(frames - i) / fade;
                }
                short s = (short)(Math.Sin(2.0 * Math.PI * 1000.0 * t) * 8000.0 * env);
                buf[i * 2] = s;
                buf[i * 2 + 1] = s;
            }

            _audio.Write(buf, frames);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _flash.Stop();
            _audio.Dispose();
            base.OnFormClosing(e);
        }
    }

    internal static class LatencyTest
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            TimerResolution.Begin();
            try
            {
                Application.Run(new LatencyForm());
            }
            finally
            {
                TimerResolution.End();
            }
        }
    }
}
