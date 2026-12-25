using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>工具 → WiiU光盘解密：把加密的 .wux/.wud 转成 Cemu 的 .wua。</summary>
    internal sealed class WiiUDecryptForm : Form
    {
        private readonly TextBox _input;
        private readonly TextBox _output;
        private readonly Label _keys;
        private readonly Label _status;
        private readonly Button _start;
        private bool _running;
        private string _enteredKey;

        internal WiiUDecryptForm()
        {
            Text = "WiiU光盘解密（WUX/WUD → WUA）";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Dpi.S(720), Dpi.S(330));
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = SystemColors.Control;

            Label l1 = new Label();
            l1.Text = "输入光盘（.wux / .wud）";
            l1.SetBounds(Dpi.S(16), Dpi.S(16), Dpi.S(300), Dpi.S(22));
            Controls.Add(l1);

            _input = new TextBox();
            _input.SetBounds(Dpi.S(16), Dpi.S(40), Dpi.S(580), Dpi.S(26));
            Controls.Add(_input);

            Button browseIn = new Button();
            browseIn.Text = "浏览…";
            browseIn.SetBounds(Dpi.S(604), Dpi.S(39), Dpi.S(100), Dpi.S(28));
            browseIn.Click += delegate { BrowseInput(); };
            Controls.Add(browseIn);

            Label l2 = new Label();
            l2.Text = "输出 WUA";
            l2.SetBounds(Dpi.S(16), Dpi.S(82), Dpi.S(300), Dpi.S(22));
            Controls.Add(l2);

            _output = new TextBox();
            _output.SetBounds(Dpi.S(16), Dpi.S(106), Dpi.S(580), Dpi.S(26));
            Controls.Add(_output);

            Button browseOut = new Button();
            browseOut.Text = "另存为…";
            browseOut.SetBounds(Dpi.S(604), Dpi.S(105), Dpi.S(100), Dpi.S(28));
            browseOut.Click += delegate { BrowseOutput(); };
            Controls.Add(browseOut);

            Label l3 = new Label();
            l3.Text = "密钥库（Cemu keys.txt）";
            l3.SetBounds(Dpi.S(16), Dpi.S(148), Dpi.S(300), Dpi.S(22));
            Controls.Add(l3);

            _keys = new Label();
            _keys.SetBounds(Dpi.S(16), Dpi.S(170), Dpi.S(688), Dpi.S(36));
            _keys.AutoEllipsis = true;
            _keys.ForeColor = Color.FromArgb(70, 76, 86);
            Controls.Add(_keys);

            _status = new Label();
            _status.SetBounds(Dpi.S(16), Dpi.S(212), Dpi.S(688), Dpi.S(56));
            _status.Text = "选择一个 .wux/.wud，密钥会先从本机密钥库自动匹配。\r\n" +
                "输出默认放在：程序目录\\game\\WiiU\\WUA（可在 系统设置 → WiiU → 数据目录 修改）。";
            Controls.Add(_status);

            _start = new Button();
            _start.Text = "开始转换";
            _start.SetBounds(Dpi.S(500), Dpi.S(278), Dpi.S(100), Dpi.S(32));
            _start.Click += delegate { StartConvert(); };
            Controls.Add(_start);

            Button close = new Button();
            close.Text = "关闭";
            close.SetBounds(Dpi.S(608), Dpi.S(278), Dpi.S(96), Dpi.S(32));
            close.DialogResult = DialogResult.Cancel;
            Controls.Add(close);
            CancelButton = close;

            AcceptButton = _start;
            RefreshKeys();
        }

        private string KeysPath
        {
            get
            {
                WiiUKeyLibrary.Ensure();
                return WiiUKeyLibrary.Path;
            }
        }

        private void RefreshKeys()
        {
            int n = WiiUKeyLibrary.CountKeys();
            _keys.Text = "密钥库：已识别 " + n + " 条密钥（不显示路径）";
        }

        private static string RegionCode(string title)
        {
            if (string.IsNullOrEmpty(title)) return null;
            if (title.IndexOf("(Japan)", StringComparison.OrdinalIgnoreCase) >= 0) return "JP";
            if (title.IndexOf("(USA)", StringComparison.OrdinalIgnoreCase) >= 0) return "US";
            if (title.IndexOf("(Europe)", StringComparison.OrdinalIgnoreCase) >= 0) return "EU";
            if (title.IndexOf("(Korea)", StringComparison.OrdinalIgnoreCase) >= 0) return "KR";
            if (title.IndexOf("(Taiwan)", StringComparison.OrdinalIgnoreCase) >= 0) return "TW";
            if (title.IndexOf("(China)", StringComparison.OrdinalIgnoreCase) >= 0) return "CN";
            return null;
        }

        private static bool IsHex(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex) return false;
            }
            return true;
        }

        private static string DefaultOutputPath(string input)
        {
            try
            {
                return Path.Combine(PlatformData.OutputDir(PlatformData.WiiUId),
                    Path.GetFileNameWithoutExtension(input) + ".wua");
            }
            catch
            {
                return Path.ChangeExtension(input, ".wua");
            }
        }

        private void BrowseInput()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择 WiiU 光盘镜像";
                dlg.Filter = "WiiU 光盘 (*.wux;*.wud)|*.wux;*.wud|所有文件 (*.*)|*.*";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                _input.Text = dlg.FileName;
                if (string.IsNullOrEmpty(_output.Text))
                {
                    _output.Text = DefaultOutputPath(dlg.FileName);
                }
                RefreshKeys();
            }
        }

        private void BrowseOutput()
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "保存为 WUA";
                dlg.Filter = "Wii U Archive (*.wua)|*.wua";
                dlg.FileName = string.IsNullOrEmpty(_output.Text)
                    ? Path.GetFileNameWithoutExtension(_input.Text) + ".wua"
                    : Path.GetFileName(_output.Text);
                string dir = string.IsNullOrEmpty(_output.Text) ? null : Path.GetDirectoryName(_output.Text);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                {
                    try { dir = PlatformData.OutputDir(PlatformData.WiiUId); } catch { }
                }
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) dlg.InitialDirectory = dir;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                _output.Text = dlg.FileName;
            }
        }

        private void StartConvert()
        {
            if (_running) return;
            string input = (_input.Text ?? "").Trim();
            string output = (_output.Text ?? "").Trim();
            if (!File.Exists(input))
            {
                MessageBox.Show(this, "请选择存在的 .wux 或 .wud 文件。", "WiiU光盘解密",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string ext = Path.GetExtension(input).ToLowerInvariant();
            if (ext != ".wux" && ext != ".wud")
            {
                MessageBox.Show(this, "只支持 .wux / .wud（.wua 已经是解密格式，直接运行即可）。", "WiiU光盘解密",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (output.Length == 0 || !output.ToLowerInvariant().EndsWith(".wua"))
            {
                MessageBox.Show(this, "输出文件要以 .wua 结尾。", "WiiU光盘解密",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (string.Equals(Path.GetFullPath(input), Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, "输出不能和输入是同一个文件。", "WiiU光盘解密",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string keys = KeysPath;
            if (!WiiUKeyLibrary.HasAnyKey())
            {
                string k = AskForKey("密钥库里还没有任何 key。\r\n请填写这张盘的 32 位 disc key（会保存进密钥库）：");
                if (k == null) return;
                WiiUKeyLibrary.Append(k, Path.GetFileNameWithoutExtension(input));
                _enteredKey = k;
                keys = KeysPath;
                RefreshKeys();
            }
            /* 让 Cemu 的 keys.txt 与库保持一致（wuxrs 直接用库文件）。 */
            WiiUKeyLibrary.SyncToCemu();
            string wuxrs = WiiUConverter.FindConverter();
            if (wuxrs == null)
            {
                MessageBox.Show(this,
                    "缺少转换后端 wuxrs.exe。\r\n\r\n请把 wuxrs.exe 放到：\r\n" +
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "bin") + "\r\n" +
                    "（或程序根目录）。",
                    "WiiU光盘解密", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _running = true;
            _start.Enabled = false;
            _status.Text = "正在转换…";
            StartConversion(input, output, 0);
        }

        private void StartConversion(string input, string output, int attempt)
        {
            _running = true;
            _start.Enabled = false;
            _status.Text = attempt == 0 ? "正在转换…" : "正在用新 KEY 重试…";
            string keys = KeysPath;
            string wuxrs = WiiUConverter.FindConverter();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string log;
                bool ok = WiiUConverter.Convert(wuxrs, input, output, keys, out log);
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        OnConversionDone(ok, log, input, output, attempt);
                    });
                }
                catch
                {
                }
            });
        }

        private void OnConversionDone(bool ok, string log, string input, string output, int attempt)
        {
            if (ok)
            {
                _running = false;
                _start.Enabled = true;
                /* 成功转换说明 key 是对的：用 wuxrs 的 .wua 文件名（真实标题+地区）
                   加上 WUA 目录里的 title id / version，回填库注释。 */
                if (!string.IsNullOrEmpty(_enteredKey))
                {
                    string title = Path.GetFileNameWithoutExtension(output);
                    if (!string.IsNullOrWhiteSpace(title))
                    {
                        string comment = title;
                        string id, ver;
                        if (WiiUArchiveInfo.TryReadTitle(output, out id, out ver))
                        {
                            string region = RegionCode(title);
                            comment = title + " [" + id + (region == null ? "" : " " + region) + " v" + ver + "]";
                        }
                        WiiUKeyLibrary.UpdateComment(_enteredKey, comment);
                    }
                    _enteredKey = null;
                    RefreshKeys();
                }
                long size = 0;
                try { size = new FileInfo(output).Length; } catch { }
                _status.Text = "转换完成：" + output + "\r\n" + (size > 0 ? ("大小 " + (size / 1024 / 1024) + " MB") : "");
                return;
            }
            /* 失败且像缺 key：让用户补一个，写进库后自动重试一次（和加载 .wux 的行为一致）。 */
            if (attempt < 1 && LooksLikeKeyError(log))
            {
                string k = AskForKey("这个盘不在密钥库里（或 key 不对）。\r\n" +
                    "请填写 32 位 disc key，保存后自动重试转换：");
                if (k != null)
                {
                    WiiUKeyLibrary.Append(k, Path.GetFileNameWithoutExtension(input));
                _enteredKey = k;
                    RefreshKeys();
                    StartConversion(input, output, attempt + 1);
                    return;
                }
            }
            _running = false;
            _start.Enabled = true;
            _status.Text = "转换失败，详见下方日志。";
            MessageBox.Show(this, "转换失败：\r\n\r\n" + Tail(log, 1500), "WiiU光盘解密",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private string AskForKey(string label)
        {
            return TextPromptForm.Ask(this, "输入 WiiU disc key", label, "", delegate(string s)
            {
                if (string.IsNullOrEmpty(s)) return "密钥不能为空";
                if (s.Length != 32) return "长度必须是 32 个十六进制字符";
                for (int i = 0; i < s.Length; i++)
                {
                    char c = s[i];
                    bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                    if (!hex) return "只能包含 0-9 / a-f";
                }
                return null;
            });
        }

        private static bool LooksLikeKeyError(string log)
        {
            if (string.IsNullOrEmpty(log)) return false;
            string s = log.ToLowerInvariant();
            return s.Contains("key") || s.Contains("missing") || s.Contains("none of the keys");
        }

        private static bool HasAnyKey(string path)
        {
            try
            {
                foreach (string line in File.ReadLines(path))
                {
                    string s = line.Trim();
                    int hash = s.IndexOf('#');
                    if (hash >= 0) s = s.Substring(0, hash).Trim();
                    if (s.Length == 32 && IsHex(s)) return true;
                }
            }
            catch
            {
            }
            return false;
        }

        private static string Tail(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return text.Length <= max ? text : text.Substring(text.Length - max);
        }
    }

    /// <summary>调用 wuxrs.exe 把 WUX/WUD 解成 WUA。</summary>
    internal static class WiiUConverter
    {
        internal static string FindConverter()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates =
            {
                Path.Combine(baseDir, "wuxrs.exe"),
                Path.Combine(baseDir, "tools", "bin", "wuxrs.exe"),
            };
            foreach (string p in candidates)
            {
                if (File.Exists(p)) return p;
            }
            return null;
        }

        internal static bool Convert(string wuxrs, string input, string output, string keysPath, out string log)
        {
            log = "";
            try
            {
                string outDir = Path.GetDirectoryName(Path.GetFullPath(output));
                if (string.IsNullOrEmpty(outDir)) outDir = AppDomain.CurrentDomain.BaseDirectory;
                Directory.CreateDirectory(outDir);
                System.Collections.Generic.HashSet<string> before =
                    new System.Collections.Generic.HashSet<string>(
                        Directory.GetFiles(outDir, "*.wua"), StringComparer.OrdinalIgnoreCase);

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = wuxrs;
                psi.Arguments = BuildArguments(input, outDir, keysPath);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    string stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    log = (stdout + "\r\n" + stderr).Trim();
                    if (p.ExitCode != 0) return false;
                }

                /* wuxrs 只接受“输出目录”，文件名由标题自动生成；挑出这次新生成的 .wua 改名到用户指定路径。 */
                string produced = null;
                foreach (string f in Directory.GetFiles(outDir, "*.wua"))
                {
                    if (before.Contains(f)) continue;
                    if (produced == null || File.GetLastWriteTimeUtc(f) > File.GetLastWriteTimeUtc(produced))
                    {
                        produced = f;
                    }
                }
                if (produced == null) return false;
                if (!string.Equals(produced, Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(output)) File.Delete(output);
                    File.Move(produced, output);
                }
                return File.Exists(output);
            }
            catch (Exception ex)
            {
                log = ex.ToString();
                return false;
            }
        }

        internal static string BuildArguments(string input, string outputDir, string keysPath)
        {
            return "-f wua -o \"" + outputDir + "\" --keys \"" + keysPath + "\" \"" + input + "\"";
        }
    }
}
