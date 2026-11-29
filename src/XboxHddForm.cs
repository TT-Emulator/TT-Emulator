using System;
using System.Drawing;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 设置 → Xbox → “新建硬盘镜像…”：让用户选规格（官方 Dashboard / 空白 + 容量）。
    /// 只负责收集参数，真正干活（备份、生成、进度、回滚）在 SystemSettingsForm 里做。
    /// </summary>
    internal sealed class XboxHddForm : Form
    {
        private readonly ComboBox _spec = new ComboBox();
        private readonly ComboBox _size = new ComboBox();
        private static readonly string[] SizeLabels = new string[] { "8 GB", "10 GB", "20 GB", "40 GB", "64 GB" };
        private static readonly long[] SizeBytes = new long[]
        {
            8L * 1024 * 1024 * 1024, 10L * 1024 * 1024 * 1024, 20L * 1024 * 1024 * 1024,
            40L * 1024 * 1024 * 1024, 64L * 1024 * 1024 * 1024
        };

        /// <summary>"dashboard" = 核心自带官方 Dashboard；"blank" = 空白 qcow2。</summary>
        public string Mode { get; private set; }
        public long Size { get; private set; }

        public XboxHddForm()
        {
            Text = "新建 Xbox 硬盘镜像";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(700, 400);
            Font = new Font("Microsoft YaHei UI", 9f);

            Label l1 = new Label();
            l1.Text = "规格";
            l1.SetBounds(12, 16, 60, 22);
            Controls.Add(l1);

            _spec.DropDownStyle = ComboBoxStyle.DropDownList;
            _spec.DropDownWidth = 520;
            _spec.Items.Add("官方 Dashboard（8 GB，可直接启动，实际约 1.6 MB）");
            _spec.Items.Add("空白硬盘（未格式化，需要自备 Dashboard）");
            _spec.SelectedIndex = 0;
            _spec.SetBounds(80, 14, 520, 24);
            _spec.SelectedIndexChanged += delegate { UpdateSizeEnabled(); };
            Controls.Add(_spec);

            Label l2 = new Label();
            l2.Text = "容量";
            l2.SetBounds(12, 50, 60, 22);
            Controls.Add(l2);

            _size.DropDownStyle = ComboBoxStyle.DropDownList;
            foreach (string s in SizeLabels) _size.Items.Add(s);
            _size.SelectedIndex = 0;
            _size.SetBounds(80, 48, 160, 24);
            Controls.Add(_size);

            Label capNote = new Label();
            capNote.Name = "capNote";
            capNote.Text = "官方镜像固定 8 GB";
            capNote.SetBounds(252, 50, 360, 22);
            capNote.ForeColor = Color.FromArgb(70, 76, 86);
            Controls.Add(capNote);

            Label note = new Label();
            note.Text =
                "xemu 核心自带一份官方 Dashboard 硬盘镜像：目标文件不存在时核心会自己写出来，\r\n" +
                "不需要下载，也不会把大文件复制进 cores\\（实测 8 GB 虚拟容量、实际约 1.6 MB）。\r\n\r\n" +
                "· 官方 Dashboard：直接可启动（Dead or Alive 3 实测 59.9fps）；内置的是精简 Dashboard，\r\n" +
                "  开机 logo 后会停在深蓝画面，游戏本身不受影响。\r\n" +
                "· 空白硬盘：只写 qcow2 空壳；xemu 会停在深蓝/报错，需要自己装 Dashboard 才能用。\r\n" +
                "· 容量：官方镜像固定 8 GB；10~64 GB 只对空白盘有效（扩容要在 Xbox 端重新分区，暂未实现）。\r\n\r\n" +
                "已经有硬盘镜像时，会先改名成 xbox_hdd.qcow2.bak_时间戳（同盘改名，可回滚）。";
            note.SetBounds(12, 84, 676, 200);
            note.ForeColor = Color.FromArgb(60, 64, 72);
            Controls.Add(note);

            Label pathLabel = new Label();
            pathLabel.Text = "保存到：" + XboxHdd.DefaultPath;
            pathLabel.SetBounds(12, 292, 676, 40);
            pathLabel.ForeColor = Color.FromArgb(40, 44, 52);
            Controls.Add(pathLabel);

            Button ok = new Button();
            ok.Text = "开始生成";
            ok.SetBounds(470, 350, 100, 30);
            ok.Click += delegate
            {
                Mode = _spec.SelectedIndex == 1 ? "blank" : "dashboard";
                Size = SizeBytes[Math.Max(0, Math.Min(SizeBytes.Length - 1, _size.SelectedIndex))];
                DialogResult = DialogResult.OK;
                Close();
            };
            AcceptButton = ok;
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.SetBounds(588, 350, 100, 30);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            CancelButton = cancel;
            Controls.Add(cancel);

            UpdateSizeEnabled();
            Dpi.ScaleForm(this);
        }

        private void UpdateSizeEnabled()
        {
            bool blank = _spec.SelectedIndex == 1;
            _size.Enabled = blank;
            foreach (Control c in Controls)
            {
                if (c.Name == "capNote")
                {
                    c.Text = blank ? "空白盘可用（8~64 GB）" : "官方镜像固定 8 GB";
                    break;
                }
            }
        }
    }

    /// <summary>跑几秒的硬盘生成/压缩任务：小进度窗 + 后台线程，避免设置页假死。</summary>
    internal sealed class XboxHddProgressForm : Form
    {
        private readonly ProgressBar _bar = new ProgressBar();
        private Func<bool> _work;
        private volatile bool _result;

        public XboxHddProgressForm(string title, string text)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(460, 116);
            Font = new Font("Microsoft YaHei UI", 9f);

            Label label = new Label();
            label.Text = text;
            label.SetBounds(16, 16, 428, 40);
            Controls.Add(label);

            _bar.SetBounds(16, 60, 428, 16);
            _bar.Style = ProgressBarStyle.Marquee;
            _bar.MarqueeAnimationSpeed = 30;
            Controls.Add(_bar);

            Dpi.ScaleForm(this);
        }

        public bool RunWork(Func<bool> work)
        {
            _work = work;
            Shown += delegate
            {
                System.Threading.Thread t = new System.Threading.Thread(delegate()
                {
                    bool ok = false;
                    try { ok = _work(); }
                    catch { ok = false; }
                    _result = ok;
                    try { BeginInvoke((MethodInvoker)delegate { Close(); }); }
                    catch { }
                });
                t.IsBackground = true;
                t.Start();
            };
            ShowDialog();
            return _result;
        }
    }
}
