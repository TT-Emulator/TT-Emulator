using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>WiiU 设置页的“导入密钥”：手动输入单条，或从文档批量导入（不拷贝文档）。</summary>
    internal sealed class WiiUKeyImportForm : Form
    {
        private readonly TextBox _key;
        private readonly Label _result;

        internal WiiUKeyImportForm()
        {
            Text = "导入 WiiU 密钥";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Dpi.S(640), Dpi.S(300));
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = SystemColors.Control;

            Label l1 = new Label();
            l1.Text = "输入密钥（32 位十六进制 disc key）";
            l1.SetBounds(Dpi.S(16), Dpi.S(14), Dpi.S(600), Dpi.S(22));
            Controls.Add(l1);

            _key = new TextBox();
            _key.SetBounds(Dpi.S(16), Dpi.S(38), Dpi.S(460), Dpi.S(28));
            _key.Font = new Font("Consolas", 10f);
            Controls.Add(_key);

            Button add = new Button();
            add.Text = "加入密钥库";
            add.SetBounds(Dpi.S(486), Dpi.S(37), Dpi.S(138), Dpi.S(30));
            add.Click += delegate { AddKey(); };
            Controls.Add(add);

            _result = new Label();
            _result.SetBounds(Dpi.S(16), Dpi.S(74), Dpi.S(608), Dpi.S(52));
            _result.ForeColor = Color.FromArgb(70, 76, 86);
            Controls.Add(_result);

            Label line = new Label();
            line.BorderStyle = BorderStyle.Fixed3D;
            line.SetBounds(Dpi.S(16), Dpi.S(132), Dpi.S(608), Dpi.S(2));
            Controls.Add(line);

            Label l2 = new Label();
            l2.Text = "从文档导入（支持 Cemu 的 keys.txt：每行 32 位 key，可带 # 名称）";
            l2.SetBounds(Dpi.S(16), Dpi.S(146), Dpi.S(600), Dpi.S(22));
            Controls.Add(l2);

            Button import = new Button();
            import.Text = "从文档导入…";
            import.SetBounds(Dpi.S(16), Dpi.S(172), Dpi.S(160), Dpi.S(32));
            import.Click += delegate { ImportFile(); };
            Controls.Add(import);

            Label hint = new Label();
            hint.Text = "导入只把密钥和名称写进我们的密钥库，不会拷贝原文档；\r\n" +
                "没带名称的密钥会先起临时名“未命名密钥 xxxxxxxx”，等识别到游戏后自动回填。";
            hint.SetBounds(Dpi.S(16), Dpi.S(212), Dpi.S(608), Dpi.S(44));
            hint.ForeColor = Color.FromArgb(70, 76, 86);
            Controls.Add(hint);

            Button close = new Button();
            close.Text = "关闭";
            close.SetBounds(Dpi.S(524), Dpi.S(258), Dpi.S(100), Dpi.S(30));
            close.DialogResult = DialogResult.Cancel;
            Controls.Add(close);
            CancelButton = close;

            AcceptButton = add;
            WiiUKeyLibrary.Ensure();
            _result.Text = "密钥库已就绪，当前 " + WiiUKeyLibrary.CountKeys() + " 条密钥。";
        }

        private void AddKey()
        {
            string text = (_key.Text ?? "").Trim();
            if (text.Length != 32 || !WiiUKeyLibrary.IsHex(text))
            {
                _result.Text = "密钥无效：必须是 32 个十六进制字符。";
                return;
            }
            string key = text.ToLowerInvariant();
            try
            {
                bool added = WiiUKeyLibrary.Append(key, WiiUKeyLibrary.TempName(key));
                _key.Clear();
                _result.Text = added
                    ? "已加入密钥库，临时名称：" + WiiUKeyLibrary.TempName(key)
                    : "这条密钥已经在库里了。";
            }
            catch (Exception ex)
            {
                _result.Text = "写入失败：" + ex.Message;
            }
        }

        private void ImportFile()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择密钥文档";
                dlg.Filter = "密钥文档 (*.txt)|*.txt|所有文件 (*.*)|*.*";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                int added, named, skipped;
                string error;
                bool ok = WiiUKeyLibrary.ImportFile(dlg.FileName, out added, out named, out skipped, out error);
                if (!ok)
                {
                    MessageBox.Show(this, "这个文件不是密钥文档：\r\n" + error, "导入密钥",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                _result.Text = "导入完成：新增 " + added + " 条（其中带名称 " + named + " 条），" +
                    "跳过 " + skipped + " 条；库里现在 " + WiiUKeyLibrary.CountKeys() + " 条。";
            }
        }
    }
}
