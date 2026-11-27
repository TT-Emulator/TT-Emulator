using System;
using System.Drawing;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>修改玩家名称的小窗口（单开时不会出现）。</summary>
    internal sealed class PlayerNameForm : Form
    {
        private readonly TextBox _name;

        public string PlayerName
        {
            get { return _name.Text; }
        }

        public PlayerNameForm(string title, string current)
        {
            Text = title;
            ClientSize = new Size(360, 150);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Font = new Font("Microsoft YaHei", 9f);

            Label info = new Label();
            info.Text = "玩家名称（留空恢复默认）：";
            info.SetBounds(16, 16, 328, 22);
            Controls.Add(info);

            _name = new TextBox();
            _name.Text = current;
            _name.MaxLength = 10;
            _name.SetBounds(16, 44, 328, 26);
            _name.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    DialogResult = DialogResult.OK;
                    Close();
                }
            };
            Controls.Add(_name);

            Label hint = new Label();
            hint.Text = "名称只在本次运行中有效。";
            hint.ForeColor = Color.FromArgb(120, 120, 120);
            hint.SetBounds(16, 78, 328, 20);
            Controls.Add(hint);

            Button ok = new Button();
            ok.Text = "确定";
            ok.SetBounds(150, 108, 90, 30);
            ok.Click += delegate
            {
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.SetBounds(250, 108, 90, 30);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
            Dpi.ScaleForm(this);
            _name.SelectAll();
        }
    }
}
