using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Reflection;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// CIA → CCI 转换验收：
    ///   1) 真 CIA（已解密）转出 .cci，产物是 NCSD 且 NCCH 未加密；
    ///   2) 非 CIA（乱字节）给出可读错误；
    ///   3) 转换对话框能正常创建/销毁。
    /// 用法：CiaConvertTest.exe &lt;input.cia&gt; &lt;out.cci&gt;
    /// </summary>
    internal static class CiaConvertTest
    {
        private static string _report;
        private static int _fail;

        private static void Check(bool ok, string name)
        {
            _report += (ok ? "[ok]   " : "[FAIL] ") + name + "\r\n";
            if (!ok) _fail++;
        }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args.Length >= 2)
            {
                string input = args[0];
                string output = args[1];
                try
                {
                    MakeInvalidFile();
                    CheckInvalid();
                    CheckDialog();

                    CheckMenu();
                    Stopwatch sw = Stopwatch.StartNew();
                    string log = "";
                    string result = CiaConverter.Convert(input, output,
                        delegate(string line) { log += line + "\r\n"; Console.WriteLine(line); },
                        delegate { return false; });
                    sw.Stop();

                    CheckDialogRun(input, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "cia-out", "ui.cci"));
                    Check(File.Exists(result), "产出 CCI：" + result);
                    Check(CiaConverter.IsNcsd(result), "产物是 NCSD（0x100 = NCSD）");
                    Check(CiaConverter.IsDecryptedNcsd(result), "产物里的 NCCH 已解密（0x18F & 0x04）");
                    long size = new FileInfo(result).Length;
                    Check(size > 100L * 1024 * 1024, "产物体积合理（" + (size / 1024 / 1024) + " MB）");
                    _report += "[info] 转换耗时 " + sw.Elapsed.TotalSeconds.ToString("0.0") + " 秒\r\n";
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cia-convert-log.txt"),
                        log, Encoding.UTF8);
                }
                catch (Exception ex)
                {
                    Check(false, "转换抛异常：" + ex.Message);
                }
            }
            else
            {
                Check(false, "需要参数：<input.cia> <out.cci>");
            }

            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cia-convert-report.txt"),
                _report, Encoding.UTF8);
            Console.Write(_report);
            Console.WriteLine(_fail == 0 ? "[done] all ok" : "[done] failures: " + _fail);
            Environment.ExitCode = _fail == 0 ? 0 : 1;
        }

        private static void CheckMenu()
        {
            try
            {
                using (MainForm f = new MainForm(null, null, true, null, null, 0, true))
                {
                    bool found = false;
                    foreach (ToolStripItem top in f.MainMenuStrip.Items)
                    {
                        ToolStripMenuItem mi = top as ToolStripMenuItem;
                        if (mi == null) continue;
                        foreach (ToolStripItem sub in mi.DropDownItems)
                        {
                            ToolStripMenuItem s2 = sub as ToolStripMenuItem;
                            if (s2 != null && s2.Text.Contains("CIA 转 CCI")) found = true;
                        }
                    }
                    Check(found, "工具菜单里有“3DS：CIA 转 CCI…”");
                }
            }
            catch (Exception ex)
            {
                Check(false, "菜单检查失败：" + ex.Message);
            }
        }

        private static void CheckDialogRun(string input, string output)
        {
            try
            {
                using (CiaConvertForm f = new CiaConvertForm())
                {
                    BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                    ((TextBox)typeof(CiaConvertForm).GetField("_txtIn", flags).GetValue(f)).Text = input;
                    ((TextBox)typeof(CiaConvertForm).GetField("_txtOut", flags).GetValue(f)).Text = output;
                    ((CheckBox)typeof(CiaConvertForm).GetField("_chkOpen", flags).GetValue(f)).Checked = false;
                    typeof(CiaConvertForm).GetMethod("StartConvert", flags).Invoke(f, null);

                    DateTime deadline = DateTime.UtcNow.AddSeconds(180);
                    while (DateTime.UtcNow < deadline && string.IsNullOrEmpty(f.OutputPath))
                    {
                        Application.DoEvents();
                        System.Threading.Thread.Sleep(100);
                    }
                    Check(!string.IsNullOrEmpty(f.OutputPath) && File.Exists(f.OutputPath),
                        "对话框点“开始转换”能跑完并产出文件");
                    Check(File.Exists(output) && CiaConverter.IsDecryptedNcsd(output),
                        "对话框产出的 CCI 已解密");
                }
            }
            catch (Exception ex)
            {
                Check(false, "对话框转换失败：" + ex.Message);
            }
        }

        private static void MakeInvalidFile()
        {
            string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "not-a-cia.cia");
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            byte[] b = new byte[65536];
            Random r = new Random(1234);
            r.NextBytes(b);
            File.WriteAllBytes(p, b);
        }

        private static void CheckInvalid()
        {
            bool threw = false;
            string msg = "";
            try
            {
                CiaConverter.Convert(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "not-a-cia.cia"),
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "should-not-exist.cci"),
                    delegate { }, delegate { return false; });
            }
            catch (Exception ex)
            {
                threw = true;
                msg = ex.Message;
            }
            Check(threw && msg.Contains("CIA"), "乱字节文件被拒绝且提示可读（" + msg.Replace("\r", " ").Replace("\n", " ") + "）");
        }

        private static void CheckDialog()
        {
            try
            {
                using (CiaConvertForm f = new CiaConvertForm())
                {
                    f.CreateControl();
                }
                Check(true, "转换对话框可创建");
            }
            catch (Exception ex)
            {
                Check(false, "转换对话框创建失败：" + ex.Message);
            }
        }
    }
}
