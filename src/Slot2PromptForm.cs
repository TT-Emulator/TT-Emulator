using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 载入 NDS 游戏时问一句“要不要给这张卡插 GBA 卡”（Slot-2 联动）。
    /// 用普通模态窗体，不置顶、不抢别的程序的焦点；只影响“这次载入”的插卡选择，
    /// 勾了“以后不再询问”才写进 settings（ndsgbaask=Off），随时能在设置里改回来。
    /// </summary>
    internal sealed class Slot2PromptForm : Form
    {
        public string ResultPath = "";
        public bool DontAskAgain;

        private readonly string _lastPath;
        private TextBox _pathBox;

        public Slot2PromptForm(string gameName, string lastGbaPath)
        {
            _lastPath = (lastGbaPath != null && File.Exists(lastGbaPath)) ? lastGbaPath : "";

            Text = "Slot-2 GBA 卡";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Dpi.S(520), Dpi.S(214));
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = SystemColors.Window;

            Label title = new Label();
            title.Text = "载入 NDS 游戏时，要不要插一张 GBA 卡（Slot-2）？";
            title.SetBounds(Dpi.S(12), Dpi.S(12), Dpi.S(492), Dpi.S(22));
            title.Font = new Font(Font, FontStyle.Bold);
            Controls.Add(title);

            Label game = new Label();
            game.Text = "游戏：" + (gameName == null ? "" : gameName);
            game.SetBounds(Dpi.S(12), Dpi.S(38), Dpi.S(492), Dpi.S(20));
            game.ForeColor = Color.DimGray;
            Controls.Add(game);

            Label lbl = new Label();
            lbl.Text = "GBA ROM：";
            lbl.SetBounds(Dpi.S(12), Dpi.S(68), Dpi.S(80), Dpi.S(22));
            Controls.Add(lbl);

            _pathBox = new TextBox();
            _pathBox.ReadOnly = true;
            _pathBox.BackColor = SystemColors.Window;
            _pathBox.Text = _lastPath.Length == 0 ? "（未插卡）" : Path.GetFileName(_lastPath);
            _pathBox.SetBounds(Dpi.S(94), Dpi.S(66), Dpi.S(300), Dpi.S(24));
            Controls.Add(_pathBox);

            Button pick = new Button();
            pick.Text = "选择…";
            pick.SetBounds(Dpi.S(404), Dpi.S(65), Dpi.S(100), Dpi.S(26));
            pick.Click += delegate { Pick(); };
            Controls.Add(pick);

            Button noCard = new Button();
            noCard.Text = "不插卡";
            noCard.SetBounds(Dpi.S(94), Dpi.S(98), Dpi.S(100), Dpi.S(26));
            noCard.Click += delegate
            {
                ResultPath = "";
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(noCard);

            CheckBox again = new CheckBox();
            again.Text = "以后不再询问（可在 设置 → NDS 页改回来）";
            again.SetBounds(Dpi.S(12), Dpi.S(136), Dpi.S(360), Dpi.S(22));
            again.CheckedChanged += delegate { DontAskAgain = again.Checked; };
            Controls.Add(again);

            Button ok = new Button();
            ok.Text = "插卡并启动";
            ok.SetBounds(Dpi.S(300), Dpi.S(170), Dpi.S(106), Dpi.S(30));
            ok.Enabled = _lastPath.Length > 0;
            ok.Click += delegate
            {
                ResultPath = _lastPath;
                DialogResult = DialogResult.OK;
                Close();
            };
            AcceptButton = ok;
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.SetBounds(Dpi.S(414), Dpi.S(170), Dpi.S(90), Dpi.S(30));
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);
            CancelButton = cancel;

            /* 上次没插过卡时，“插卡并启动”不可用：先选一张，选完直接启动。 */
            if (_lastPath.Length == 0)
            {
                ok.Enabled = false;
            }
        }

        private void Pick()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择 Slot-2 的 GBA ROM";
                dlg.Filter = "GBA ROM|*.gba;*.agb|所有文件|*.*";
                if (_lastPath.Length > 0)
                {
                    dlg.InitialDirectory = Path.GetDirectoryName(_lastPath);
                }

                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    ResultPath = dlg.FileName;
                    DialogResult = DialogResult.OK;
                    Close();
                }
            }
        }
    }
}
