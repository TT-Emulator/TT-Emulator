using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>文件 → ROM 操作 → 光盘镜像转换：MDX/ISO/CUE/BIN/CHD 转核心可读格式。</summary>
    internal sealed class DiscImageConvertForm : Form
    {
        private readonly TextBox _txtIn = new TextBox();
        private readonly TextBox _txtOut = new TextBox();
        private readonly ComboBox _cmbTarget = new ComboBox();
        private readonly TextBox _log = new TextBox();
        private readonly ProgressBar _bar = new ProgressBar();
        private readonly Button _btnStart = new Button();
        private readonly Button _btnClose = new Button();
        private readonly CheckBox _chkOpen = new CheckBox();
        private readonly Label _lblInfo = new Label();
        private Thread _worker;
        private volatile bool _busy;

        public string OutputPath { get; private set; }

        public DiscImageConvertForm(string initialFile)
        {
            Text = "光盘镜像转换";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Dpi.S(680), Dpi.S(500));

            Label l1 = new Label();
            l1.Text = "源镜像：";
            l1.SetBounds(Dpi.S(12), Dpi.S(14), Dpi.S(80), Dpi.S(22));
            Controls.Add(l1);

            _txtIn.SetBounds(Dpi.S(96), Dpi.S(12), Dpi.S(470), Dpi.S(24));
            _txtIn.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(_txtIn);

            Button b1 = new Button();
            b1.Text = "浏览…";
            b1.SetBounds(Dpi.S(574), Dpi.S(11), Dpi.S(92), Dpi.S(26));
            b1.Click += delegate { BrowseIn(); };
            Controls.Add(b1);

            Label l2 = new Label();
            l2.Text = "目标格式：";
            l2.SetBounds(Dpi.S(12), Dpi.S(48), Dpi.S(80), Dpi.S(22));
            Controls.Add(l2);

            _cmbTarget.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbTarget.SetBounds(Dpi.S(96), Dpi.S(46), Dpi.S(180), Dpi.S(24));
            _cmbTarget.Items.AddRange(DiscImageConverter.TargetFormats);
            _cmbTarget.SelectedIndex = 1; // CUE/BIN
            _cmbTarget.SelectedIndexChanged += delegate { UpdateTargetHint(); };
            Controls.Add(_cmbTarget);

            Label l3 = new Label();
            l3.Text = "输出文件：";
            l3.SetBounds(Dpi.S(12), Dpi.S(82), Dpi.S(80), Dpi.S(22));
            Controls.Add(l3);

            _txtOut.SetBounds(Dpi.S(96), Dpi.S(80), Dpi.S(470), Dpi.S(24));
            _txtOut.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(_txtOut);

            Button b2 = new Button();
            b2.Text = "另存为…";
            b2.SetBounds(Dpi.S(574), Dpi.S(79), Dpi.S(92), Dpi.S(26));
            b2.Click += delegate { BrowseOut(); };
            Controls.Add(b2);

            _lblInfo.SetBounds(Dpi.S(12), Dpi.S(114), Dpi.S(654), Dpi.S(48));
            _lblInfo.ForeColor = Color.FromArgb(70, 76, 86);
            Controls.Add(_lblInfo);

            _btnStart.Text = "开始转换";
            _btnStart.SetBounds(Dpi.S(96), Dpi.S(168), Dpi.S(120), Dpi.S(30));
            _btnStart.Click += delegate { StartConvert(); };
            Controls.Add(_btnStart);

            _btnClose.Text = "关闭";
            _btnClose.SetBounds(Dpi.S(574), Dpi.S(168), Dpi.S(92), Dpi.S(30));
            _btnClose.Click += delegate { Close(); };
            Controls.Add(_btnClose);

            _chkOpen.Text = "转换完成后直接启动";
            _chkOpen.Checked = true;
            _chkOpen.SetBounds(Dpi.S(230), Dpi.S(173), Dpi.S(330), Dpi.S(22));
            Controls.Add(_chkOpen);

            _bar.SetBounds(Dpi.S(12), Dpi.S(210), Dpi.S(654), Dpi.S(18));
            _bar.Minimum = 0;
            _bar.Maximum = 100;
            Controls.Add(_bar);

            _log.SetBounds(Dpi.S(12), Dpi.S(238), Dpi.S(654), Dpi.S(246));
            _log.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _log.Multiline = true;
            _log.ScrollBars = ScrollBars.Vertical;
            _log.ReadOnly = true;
            _log.Font = new Font("Consolas", 9f);
            Controls.Add(_log);

            UpdateTargetHint();
            if (!string.IsNullOrEmpty(initialFile))
            {
                _txtIn.Text = initialFile;
                _txtOut.Text = SuggestOutput(initialFile, _cmbTarget.Text);
                InspectSource();
            }
            Dpi.ScaleForm(this);
        }

        private void BrowseIn()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择光盘镜像";
                dlg.Filter = "常见镜像|*.mdx;*.iso;*.cue;*.bin;*.ccd;*.img;*.chd|" +
                    "MDX|*.mdx|ISO|*.iso|Cue|*.cue|Bin|*.bin|CCD|*.ccd|IMG|*.img|CHD|*.chd|所有文件|*.*";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                _txtIn.Text = dlg.FileName;
                _txtOut.Text = SuggestOutput(dlg.FileName, _cmbTarget.Text);
                InspectSource();
            }
        }

        private void BrowseOut()
        {
            string ext = _cmbTarget.Text == "ISO" ? ".iso" : (_cmbTarget.Text == "CHD" ? ".chd" : ".cue");
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "输出镜像";
                dlg.Filter = _cmbTarget.Text + "|*" + ext + "|所有文件|*.*";
                dlg.FileName = Path.GetFileName(_txtOut.Text);
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _txtOut.Text = dlg.FileName;
                }
            }
        }

        private static string SuggestOutput(string input, string target)
        {
            string ext = target == "ISO" ? ".iso" : (target == "CHD" ? ".chd" : ".cue");
            return Path.Combine(Path.GetDirectoryName(input) ?? "",
                Path.GetFileNameWithoutExtension(input) + "-converted" + ext);
        }

        private void InspectSource()
        {
            _log.Text = "";
            if (!File.Exists(_txtIn.Text))
            {
                _lblInfo.Text = "选择源镜像后这里会显示格式和转换提示。";
                return;
            }
            try
            {
                DiscImageConverter.Layout l = DiscImageConverter.Inspect(_txtIn.Text);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("识别：" + DiscImageConverter.FormatName(_txtIn.Text) + "，轨道 " + l.Tracks.Count +
                    "，总大小 " + l.TotalBytes + " B");
                if (l.Warning != null) sb.AppendLine("注意：" + l.Warning);
                _lblInfo.Text = "识别：" + DiscImageConverter.FormatName(_txtIn.Text) + "，轨道 " + l.Tracks.Count +
                    (l.Warning == null ? "" : "；" + l.Warning);
                _log.Text = sb.ToString();
            }
            catch (Exception ex)
            {
                _lblInfo.Text = "无法识别：" + ex.Message;
            }
        }

        private void UpdateTargetHint()
        {
            if (_cmbTarget.Text == "ISO")
                _lblInfo.Text = "ISO 只保留第一条数据轨；PS1/Saturn 若含 CD 音轨会丢音乐，建议 CUE/BIN 或 CHD。";
            else if (_cmbTarget.Text == "CHD")
                _lblInfo.Text = "CHD 需要 chdman.exe（放程序目录或 tools\\ 下）。";
            else
                _lblInfo.Text = "CUE/BIN 最适合 PS1/Saturn/PCE CD；2048 源会生成 MODE1/2048 的 cue+bin。";
        }

        private void StartConvert()
        {
            if (_busy) return;
            string input = _txtIn.Text.Trim();
            string output = _txtOut.Text.Trim();
            if (!File.Exists(input)) { MessageBox.Show(this, "源镜像不存在。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (string.IsNullOrEmpty(output)) { MessageBox.Show(this, "请填写输出文件。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (string.Equals(Path.GetFullPath(input), Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase))
            { MessageBox.Show(this, "输出不能和源文件相同。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (File.Exists(output) && MessageBox.Show(this, "输出文件已存在，覆盖？", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            _busy = true;
            _btnStart.Enabled = false;
            _bar.Value = 0;
            _log.Text = "开始转换…\r\n";
            string target = _cmbTarget.Text;
            _worker = new Thread(delegate()
            {
                try
                {
                    string result = DiscImageConverter.Convert(input, target, output, delegate(int pct, string msg)
                    {
                        if (IsDisposed) return;
                        try
                        {
                            BeginInvoke((MethodInvoker)delegate
                            {
                                _bar.Value = Math.Max(0, Math.Min(100, pct));
                                if (!string.IsNullOrEmpty(msg)) _log.AppendText(msg + "\r\n");
                            });
                        }
                        catch { }
                    });
                    OutputPath = result;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _bar.Value = 100;
                        _log.AppendText("完成：" + result + "\r\n");
                        _busy = false;
                        _btnStart.Enabled = true;
                        MessageBox.Show(this, "转换完成：\r\n" + result, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        if (_chkOpen.Checked)
                        {
                            DialogResult = DialogResult.OK;
                        }
                    });
                }
                catch (Exception ex)
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _log.AppendText("失败：" + ex.Message + "\r\n");
                        _busy = false;
                        _btnStart.Enabled = true;
                        MessageBox.Show(this, ex.Message, "转换失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    });
                }
            });
            _worker.IsBackground = true;
            _worker.Start();
        }
    }
}
