using System;
using System.Drawing;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>复制存档时用来输入目标槽位（1~30）的小窗口。</summary>
    internal sealed class SlotNumberForm : Form
    {
        public int SlotNumber { get; private set; }

        private readonly NumericUpDown _number;

        public SlotNumberForm(int sourceSlot, int maxSlot)
        {
            Text = "复制存档";
            ClientSize = new Size(340, 150);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Font = new Font("Microsoft YaHei", 9f);

            Label info = new Label();
            info.Text = "把槽位 " + sourceSlot + " 的存档复制到（1 ~ " + maxSlot + "）：";
            info.SetBounds(16, 18, 308, 22);
            Controls.Add(info);

            _number = new NumericUpDown();
            _number.Minimum = 1;
            _number.Maximum = maxSlot;
            _number.Value = sourceSlot < maxSlot ? sourceSlot + 1 : 1;
            _number.SetBounds(16, 48, 120, 26);
            _number.TextAlign = HorizontalAlignment.Center;
            Controls.Add(_number);

            Label hint = new Label();
            hint.Text = "目标槽位已有存档时会提示是否覆盖。";
            hint.ForeColor = Color.FromArgb(120, 120, 120);
            hint.SetBounds(16, 82, 308, 20);
            Controls.Add(hint);

            Button ok = new Button();
            ok.Text = "确定";
            ok.SetBounds(150, 110, 80, 28);
            ok.Click += delegate
            {
                SlotNumber = (int)_number.Value;
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.SetBounds(240, 110, 80, 28);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
            SlotNumber = (int)_number.Value;
            Dpi.ScaleForm(this);
        }
    }
}
