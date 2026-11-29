using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>同目录有多份有效原生存档时，让用户选择本次载入/写回哪一份。</summary>
    internal sealed class SavePickerForm : Form
    {
        private readonly ListBox _list = new ListBox();
        public SaveCandidate Selected { get; private set; }

        public SavePickerForm(string gameName, IList<SaveCandidate> candidates)
        {
            Text = "选择存档 - " + gameName;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(560, 300);
            Font = new Font("Microsoft YaHei UI", 9f);

            var tip = new Label();
            tip.Text = "这个游戏目录下有多份存档，请选择本次要读取、并且游戏内保存时写回的那一份：";
            tip.SetBounds(14, 12, 532, 38);
            Controls.Add(tip);

            _list.SetBounds(14, 54, 532, 190);
            _list.IntegralHeight = false;
            _list.Font = new Font("Consolas", 9f);
            for (int i = 0; i < candidates.Count; i++) _list.Items.Add(candidates[i]);
            if (_list.Items.Count > 0) _list.SelectedIndex = 0;
            Controls.Add(_list);

            var ok = new Button { Text = "使用这份", DialogResult = DialogResult.OK };
            ok.SetBounds(360, 258, 90, 28);
            var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel };
            cancel.SetBounds(456, 258, 90, 28);
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;

            ok.Click += delegate
            {
                if (_list.SelectedItem is SaveCandidate c) Selected = c;
            };
        }
    }
}
