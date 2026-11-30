using System;
using System.Drawing;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>通用文本输入对话框（用于补 WiiU disc key 之类的单行输入）。</summary>
    internal sealed class TextPromptForm : Form
    {
        private readonly TextBox _box;
        private readonly Label _error;
        private readonly Func<string, string> _validate;
        private string _result;

        private TextPromptForm(string title, string label, string initial, Func<string, string> validate)
        {
            _validate = validate;
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Dpi.S(560), Dpi.S(190));
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = SystemColors.Control;

            Label lbl = new Label();
            lbl.Text = label;
            lbl.SetBounds(Dpi.S(16), Dpi.S(14), Dpi.S(520), Dpi.S(64));
            Controls.Add(lbl);

            _box = new TextBox();
            _box.SetBounds(Dpi.S(16), Dpi.S(82), Dpi.S(520), Dpi.S(26));
            _box.Text = initial ?? "";
            _box.Font = new Font("Consolas", 10f);
            Controls.Add(_box);

            _error = new Label();
            _error.SetBounds(Dpi.S(16), Dpi.S(112), Dpi.S(520), Dpi.S(24));
            _error.ForeColor = Color.Firebrick;
            Controls.Add(_error);

            Button ok = new Button();
            ok.Text = "确定";
            ok.SetBounds(Dpi.S(360), Dpi.S(144), Dpi.S(84), Dpi.S(30));
            ok.DialogResult = DialogResult.OK;
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.SetBounds(Dpi.S(452), Dpi.S(144), Dpi.S(84), Dpi.S(30));
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
            ok.Click += delegate { TryAccept(); };
            _box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; TryAccept(); }
            };
        }

        private void TryAccept()
        {
            string text = (_box.Text ?? "").Trim();
            if (_validate != null)
            {
                string err = _validate(text);
                if (!string.IsNullOrEmpty(err))
                {
                    _error.Text = err;
                    _box.Focus();
                    return;
                }
            }
            _result = text;
            DialogResult = DialogResult.OK;
            Close();
        }

        /// <summary>返回用户输入；取消返回 null。validate 返回错误文本表示不通过。</summary>
        internal static string Ask(IWin32Window owner, string title, string label, string initial,
            Func<string, string> validate)
        {
            using (TextPromptForm form = new TextPromptForm(title, label, initial, validate))
            {
                DialogResult r = owner == null ? form.ShowDialog() : form.ShowDialog(owner);
                return r == DialogResult.OK ? form._result : null;
            }
        }
    }
}
