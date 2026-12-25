using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class Program
    {
        private static void OnThreadException(object sender, ThreadExceptionEventArgs e)
        {
            LogError(e.Exception);
            MessageBox.Show(e.Exception.Message, "RetroTool 错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            LogError(e.ExceptionObject as Exception);
        }

        private static void LogError(Exception ex)
        {
            try
            {
                string notes = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
                Directory.CreateDirectory(notes);
                File.AppendAllText(
                    Path.Combine(notes, "error.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n" +
                    (ex == null ? "(null)" : ex.ToString()) + "\r\n\r\n",
                    Encoding.UTF8);
            }
            catch
            {
            }
        }

        private static void WriteDiagnostics()
        {
            try
            {
                string notes = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
                Directory.CreateDirectory(notes);

                StringBuilder sb = new StringBuilder();
                sb.AppendLine("time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine("user=" + Environment.UserName);
                sb.AppendLine("exe=" + Application.ExecutablePath);
                sb.AppendLine("64bit=" + Environment.Is64BitProcess);
                sb.AppendLine("dpi_factor=" + Dpi.Factor.ToString("0.00"));
                sb.AppendLine("screen=" + Screen.PrimaryScreen.Bounds.Width + "x" + Screen.PrimaryScreen.Bounds.Height);

                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                sb.AppendLine("desktop=" + desktop);

                string t1 = Path.Combine(desktop, "_retrotool_write_test.txt");
                try
                {
                    File.WriteAllText(t1, "x");
                    sb.AppendLine("desktop_write=OK");
                    File.Delete(t1);
                }
                catch (Exception ex)
                {
                    sb.AppendLine("desktop_write=FAIL " + ex.GetType().Name + ": " + ex.Message);
                }

                string t2 = @"D:\_retrotool_write_test.txt";
                try
                {
                    File.WriteAllText(t2, "x");
                    sb.AppendLine("d_write=OK");
                    File.Delete(t2);
                }
                catch (Exception ex)
                {
                    sb.AppendLine("d_write=FAIL " + ex.GetType().Name + ": " + ex.Message);
                }

                File.WriteAllText(Path.Combine(notes, "diag.txt"), sb.ToString());
            }
            catch
            {
            }
        }

        [STAThread]
        private static void Main(string[] args)
        {
            /* 诊断用：RETROTOOL_DPI_UNAWARE=1 让进程变 DPI-unaware，窗口表面只有逻辑尺寸
               （4K@300% 下 = 1280×720），由 DWM 用 GPU 放大到全屏。用来验证
               "4K 全屏掉帧是不是窗口表面上传(约 30MB/帧)造成的"。 */
            if (Environment.GetEnvironmentVariable("RETROTOOL_DPI_UNAWARE") == "1")
            {
                try { SetProcessDpiAwarenessContext(new IntPtr(-1)); } catch { }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += OnThreadException;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

            /* 自动重开（Vulkan 设备丢失后带 OpenGL 重启）时，上一个进程刚被 TerminateProcess
               结束：Vita3K 存储里的解密文件可能还占着，GPU 驱动也还在收尾。等一会儿再载入，
               否则子进程会卡在 "The content is closed again: it could not be prepared"。 */
            int startDelay;
            if (int.TryParse(Environment.GetEnvironmentVariable("RETROTOOL_START_DELAY_MS"), out startDelay)
                && startDelay > 0)
            {
                System.Threading.Thread.Sleep(Math.Min(startDelay, 20000));
            }

            string romPath = null;
            string corePath = null;
            bool smoke = false;
            string linkMode = null;
            string linkAddress = null;
            int linkPort = 0;
            int ndsLinkRole = 0;
            int ndsLinkPort = 0;
            uint ndsLinkToken = 0;
            string ndsLinkPeer = null;
            int threeDsLinkRole = 0;
            int threeDsLinkPort = 0;
            uint threeDsLinkToken = 0;
            string wfcProfile = null;
            string wfcDns = null;

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--core" && i + 1 < args.Length)
                {
                    corePath = args[i + 1];
                    i++;
                }
                else if (args[i] == "--smoke")
                {
                    smoke = true;
                }
                else if (args[i] == "--link-host" && i + 1 < args.Length)
                {
                    linkMode = "host";
                    int.TryParse(args[i + 1], out linkPort);
                    i++;
                }
                else if (args[i] == "--link-join" && i + 1 < args.Length)
                {
                    linkMode = "join";
                    string target = args[i + 1];
                    int colon = target.LastIndexOf(':');
                    if (colon > 0)
                    {
                        linkAddress = target.Substring(0, colon);
                        int.TryParse(target.Substring(colon + 1), out linkPort);
                    }
                    else
                    {
                        linkAddress = target;
                    }
                    i++;
                }
                else if (args[i] == "--nds-link" && i + 1 < args.Length)
                {
                    int.TryParse(args[i + 1], out ndsLinkRole);
                    i++;
                }
                else if (args[i] == "--nds-link-port" && i + 1 < args.Length)
                {
                    int.TryParse(args[i + 1], out ndsLinkPort);
                    i++;
                }
                else if (args[i] == "--nds-link-peer" && i + 1 < args.Length)
                {
                    ndsLinkPeer = args[i + 1];
                    i++;
                }
                else if (args[i] == "--nds-link-token" && i + 1 < args.Length)
                {
                    uint.TryParse(args[i + 1], System.Globalization.NumberStyles.HexNumber, null, out ndsLinkToken);
                    i++;
                }
                else if (args[i] == "--3ds-link" && i + 1 < args.Length)
                {
                    int.TryParse(args[i + 1], out threeDsLinkRole);
                    i++;
                }
                else if (args[i] == "--3ds-link-port" && i + 1 < args.Length)
                {
                    int.TryParse(args[i + 1], out threeDsLinkPort);
                    i++;
                }
                else if (args[i] == "--3ds-link-token" && i + 1 < args.Length)
                {
                    uint.TryParse(args[i + 1], System.Globalization.NumberStyles.HexNumber, null, out threeDsLinkToken);
                    i++;
                }
                else if (args[i] == "--wfc-profile" && i + 1 < args.Length)
                {
                    wfcProfile = args[i + 1];
                    i++;
                }
                else if (args[i] == "--wfc-dns" && i + 1 < args.Length)
                {
                    wfcDns = args[i + 1];
                    i++;
                }
                else if (romPath == null && !args[i].StartsWith("--"))
                {
                    romPath = args[i];
                }
            }

            TimerResolution.Begin();
            WriteDiagnostics();
            /* 首次运行：在任何核心加载之前把核心元数据缓存好（约 0.9s，仅一次）。
               之后第一次打开系统设置也不用再 LoadLibrary 65 个 DLL（含 108MB 的 RPCS3），
               设置页从 ~1.5s 降到 ~0.5s。必须在 new MainForm 之前，避免和游戏核心的初始化并发。 */
            CoreRegistry.WarmInfoCacheIfCold();
            /* 上次崩溃/断电可能把镜像的 BIOS 留在核心子目录里；只清“进程已不在”的清单。
               多开时另一个实例的清单会被识别为活进程，不会误删。 */
            BiosMirror.CleanStale();
            try
            {
                Application.Run(new MainForm(romPath, corePath, smoke, linkMode, linkAddress, linkPort, false, ndsLinkRole, ndsLinkPort, ndsLinkToken, ndsLinkPeer, threeDsLinkRole, threeDsLinkPort, threeDsLinkToken, wfcProfile, wfcDns));
            }
            catch (Exception ex)
            {
                LogError(ex);
                MessageBox.Show(ex.ToString(), "RetroTool 启动失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                TimerResolution.End();
            }
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    }
}
