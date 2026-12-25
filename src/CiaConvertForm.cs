using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// “工具 → 3DS：CIA 转 CCI…” 对话框：选输入/输出，后台转换，日志实时显示，
    /// 完成后可以勾“转换完直接启动”。
    /// </summary>
    internal sealed class CiaConvertForm : Form
    {
        private readonly TextBox _txtIn = new TextBox();
        private readonly TextBox _txtOut = new TextBox();
        private readonly TextBox _log = new TextBox();
        private readonly Button _btnStart = new Button();
        private readonly Button _btnClose = new Button();
        private readonly CheckBox _chkOpen = new CheckBox();
        private readonly ProgressBar _bar = new ProgressBar();

        private Thread _worker;
        private volatile bool _cancel;

        /// <summary>转换成功后的 CCI 路径（用户勾了“直接启动”时用）。</summary>
        public string OutputPath { get; private set; }

        private readonly bool _decryptMode;
        private readonly string _initialInput;

        public CiaConvertForm() : this(false)
        {
        }

        public CiaConvertForm(bool decryptMode) : this(decryptMode, null)
        {
        }

        public CiaConvertForm(bool decryptMode, string initialInput)
        {
            _decryptMode = decryptMode;
            _initialInput = initialInput;
            Text = decryptMode ? "3DS：ROM 解密（.3ds / .cia → .cci）" : "3DS：CIA 转 CCI";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Dpi.S(620), Dpi.S(470));

            Label l1 = new Label();
            l1.Text = "CIA 文件：";
            l1.SetBounds(Dpi.S(12), Dpi.S(14), Dpi.S(80), Dpi.S(22));

            _txtIn.SetBounds(Dpi.S(96), Dpi.S(12), Dpi.S(420), Dpi.S(24));
            _txtIn.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            Button b1 = new Button();
            b1.Text = "浏览…";
            b1.SetBounds(Dpi.S(524), Dpi.S(11), Dpi.S(84), Dpi.S(26));
            b1.Click += delegate { BrowseIn(); };

            Label l2 = new Label();
            l2.Text = "输出 CCI：";
            l2.SetBounds(Dpi.S(12), Dpi.S(48), Dpi.S(80), Dpi.S(22));

            _txtOut.SetBounds(Dpi.S(96), Dpi.S(46), Dpi.S(420), Dpi.S(24));
            _txtOut.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            Button b2 = new Button();
            b2.Text = "另存为…";
            b2.SetBounds(Dpi.S(524), Dpi.S(45), Dpi.S(84), Dpi.S(26));
            b2.Click += delegate { BrowseOut(); };

            _chkOpen.Text = "转换完成后直接用 RetroTool 启动这个 CCI";
            _chkOpen.Checked = true;
            _chkOpen.SetBounds(Dpi.S(12), Dpi.S(82), Dpi.S(420), Dpi.S(22));

            _btnStart.Text = "开始转换";
            _btnStart.SetBounds(Dpi.S(96), Dpi.S(110), Dpi.S(120), Dpi.S(30));
            _btnStart.Click += delegate { StartConvert(); };

            _btnClose.Text = "关闭";
            _btnClose.SetBounds(Dpi.S(524), Dpi.S(110), Dpi.S(84), Dpi.S(30));
            _btnClose.Click += delegate { Close(); };

            _bar.SetBounds(Dpi.S(12), Dpi.S(148), Dpi.S(596), Dpi.S(16));
            _bar.Style = ProgressBarStyle.Marquee;
            _bar.MarqueeAnimationSpeed = 30;
            _bar.Visible = false;

            _log.Multiline = true;
            _log.ReadOnly = true;
            _log.ScrollBars = ScrollBars.Vertical;
            _log.SetBounds(Dpi.S(12), Dpi.S(172), Dpi.S(596), Dpi.S(286));
            _log.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            _log.Font = new Font("Consolas", 9f);
            _log.BackColor = Color.FromArgb(24, 24, 28);
            _log.ForeColor = Color.FromArgb(220, 220, 220);

            Controls.Add(l1);
            Controls.Add(_txtIn);
            Controls.Add(b1);
            Controls.Add(l2);
            Controls.Add(_txtOut);
            Controls.Add(b2);
            Controls.Add(_chkOpen);
            Controls.Add(_btnStart);
            Controls.Add(_btnClose);
            Controls.Add(_bar);
            Controls.Add(_log);

            Append(decryptMode
                ? "说明：把加密的 3DS ROM（.3ds/.cia）解密并打包成 CCI（Azahar/Citra 可直接加载）。"
                : "说明：把 CIA 转成解密后的 CCI（Azahar/Citra 可直接加载）。");
            Append("只对你自己的合法备份使用；工具在 tools\\3dsdec\\bin。");
            Append("转换输出默认放在：程序目录\\game\\3DS\\CCI（可在 系统设置 → 3DS → 数据目录 修改）。");
            if (!string.IsNullOrEmpty(_initialInput))
            {
                _txtIn.Text = _initialInput;
                _txtOut.Text = DefaultOutputPath(_initialInput);
            }
        }

        private static string DefaultOutputPath(string input)
        {
            try
            {
                return Path.Combine(PlatformData.OutputDir(PlatformData.ThreeDsId),
                    Path.GetFileNameWithoutExtension(input) + ".cci");
            }
            catch
            {
                return Path.ChangeExtension(input, ".cci");
            }
        }

        private void BrowseIn()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Filter = _decryptMode
                    ? "3DS ROM (*.3ds;*.cia;*.cci)|*.3ds;*.cia;*.cci|所有文件 (*.*)|*.*"
                    : "3DS CIA (*.cia)|*.cia|所有文件 (*.*)|*.*";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                _txtIn.Text = d.FileName;
                if (string.IsNullOrEmpty(_txtOut.Text))
                {
                    _txtOut.Text = DefaultOutputPath(d.FileName);
                }
            }
        }

        private void BrowseOut()
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Filter = "3DS CCI (*.cci)|*.cci|所有文件 (*.*)|*.*";
                d.FileName = string.IsNullOrEmpty(_txtIn.Text)
                    ? "game.cci"
                    : Path.GetFileNameWithoutExtension(_txtIn.Text) + ".cci";
                try
                {
                    string dir = PlatformData.OutputDir(PlatformData.ThreeDsId);
                    if (Directory.Exists(dir)) d.InitialDirectory = dir;
                }
                catch
                {
                }
                if (d.ShowDialog(this) != DialogResult.OK) return;
                _txtOut.Text = d.FileName;
            }
        }

        private void StartConvert()
        {
            if (_worker != null && _worker.IsAlive) return;
            string input = _txtIn.Text.Trim();
            string output = _txtOut.Text.Trim();
            if (input.Length == 0 || !File.Exists(input))
            {
                MessageBox.Show(this, "请选择存在的 CIA 文件。", "CIA 转 CCI", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (output.Length == 0)
            {
                MessageBox.Show(this, "请选择输出 CCI 路径。", "CIA 转 CCI", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _btnStart.Enabled = false;
            _bar.Visible = true;
            Append("");
            Append("=== 开始转换 ===");

            _cancel = false;
            _worker = new Thread(delegate()
            {
                try
                {
                    string result = CiaConverter.Convert(input, output, LogThreadSafe, delegate { return _cancel; });
                    OutputPath = result;
                    LogThreadSafe("=== 转换成功 ===");
                    BeginInvoke(new Action(delegate
                    {
                        _bar.Visible = false;
                        _btnStart.Enabled = true;
                        if (_chkOpen.Checked) DialogResult = DialogResult.OK;
                    }));
                }
                catch (Exception ex)
                {
                    LogThreadSafe("=== 转换失败：" + ex.Message + " ===");
                    BeginInvoke(new Action(delegate
                    {
                        _bar.Visible = false;
                        _btnStart.Enabled = true;
                    }));
                }
            });
            _worker.IsBackground = true;
            _worker.Start();
        }

        private void LogThreadSafe(string line)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke(new Action(delegate { Append(line); }));
            }
            catch
            {
            }
        }

        private void Append(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            _log.AppendText(line.Replace("\n", "\r\n") + "\r\n");
            _log.SelectionStart = _log.TextLength;
            _log.ScrollToCaret();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _cancel = true;
            base.OnFormClosing(e);
        }
    }
}
