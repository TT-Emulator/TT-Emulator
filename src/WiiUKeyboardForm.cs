using System;
using System.Drawing;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// WiiU 软件键盘输入窗口。Cemu libretro 核心不绘制 imgui 软键盘（核心注释里明确写了），
    /// 只把输入交给前端的键盘回调；这里提供替代窗口：输入名字 → 确定，
    /// 前端把每个字符和回车送进核心的软键盘钩子。
    /// </summary>
    internal sealed class WiiUKeyboardForm : Form
    {
        private readonly MainForm _host;
        private readonly TextBox _text;

        public WiiUKeyboardForm(MainForm host)
        {
            _host = host;
            Text = "WiiU 软键盘 — 输入名字";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(Dpi.S(460), Dpi.S(190));
            Font = new Font("Microsoft YaHei", 10f);
            BackColor = Color.FromArgb(246, 247, 249);

            Label tip = new Label();
            tip.Text = "游戏要求输入名字（WiiU GamePad 软键盘）。\r\n" +
                "Cemu libretro 不画软键盘，这里代替它：输入后点“确定”，\r\n" +
                "或点“用 Mii 名”直接用手柄账号名。";
            tip.SetBounds(Dpi.S(14), Dpi.S(12), Dpi.S(432), Dpi.S(64));
            tip.ForeColor = Color.FromArgb(55, 60, 70);
            Controls.Add(tip);

            _text = new TextBox();
            _text.SetBounds(Dpi.S(14), Dpi.S(84), Dpi.S(432), Dpi.S(28));
            _text.Font = new Font("Microsoft YaHei", 12f);
            _text.MaxLength = 32;
            Controls.Add(_text);

            Button ok = new Button();
            ok.Text = "确定（回车）";
            ok.SetBounds(Dpi.S(14), Dpi.S(128), Dpi.S(140), Dpi.S(34));
            ok.Click += delegate { AcceptText(); };
            Controls.Add(ok);

            Button mii = new Button();
            mii.Text = "用 Mii 名";
            mii.SetBounds(Dpi.S(164), Dpi.S(128), Dpi.S(130), Dpi.S(34));
            mii.Click += delegate
            {
                _host.PressWiiUStart();
                _host.NotifyWiiUKeyboardAccepted();
                Close();
            };
            Controls.Add(mii);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.SetBounds(Dpi.S(304), Dpi.S(128), Dpi.S(142), Dpi.S(34));
            cancel.Click += delegate { Close(); };
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _text.Focus();
        }

        private void AcceptText()
        {
            string text = _text.Text ?? "";
            foreach (char c in text)
            {
                if (c >= 32 && c != 127) _host.SendWiiUKeyboardChar(c);
            }
            // 回车 = 接受（核心的 swkbd_keyInput(13)）
            _host.SendWiiUKeyboardKey(13);
            _host.NotifyWiiUKeyboardAccepted();
            Close();
        }
    }
}
