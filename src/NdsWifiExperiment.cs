using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 临时实验入口：用独立的 Wi‑Fi 服务时钟启动两个全新 RetroTool 实例。
    /// 必须在子进程加载核心之前设置 RETROTOOL_WIFI_SERVICE_*，因为核心的
    /// TtWifiServiceHwEnabled() 会缓存第一次读取到的值；因此这里不复用当前窗口。
    /// 这是手动测试工具，不改用户配置、不置顶窗口。
    /// </summary>
    internal static class NdsWifiExperimentLauncher
    {
        // 临时测试档位。6ms 保持已验证的 0% 丢包；其余档位是人工试玩用的
        // 近似映射，不代表真实 LAN 的统计规律。
        public static readonly int[] DelaysMs = new int[] { 6, 8, 10, 20, 30 };
        public static readonly int[] LossPct = new int[] { 0, 1, 2, 3, 5 };

        private static readonly List<Process> KeepAlive = new List<Process>();
        private static readonly object KeepAliveLock = new object();

        private static string Quote(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static int FindFreeUdpPair(int minBase, int maxBase)
        {
            Random rng = new Random(Guid.NewGuid().GetHashCode());
            for (int attempt = 0; attempt < 300; attempt++)
            {
                int bas = rng.Next(minBase, maxBase);
                List<Socket> held = new List<Socket>();
                try
                {
                    for (int p = bas; p <= bas + 1; p++)
                    {
                        Socket s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                        s.ExclusiveAddressUse = true;
                        s.Bind(new IPEndPoint(IPAddress.Loopback, p));
                        held.Add(s);
                    }
                    return bas;
                }
                catch
                {
                }
                finally
                {
                    foreach (Socket s in held) { try { s.Close(); } catch { } }
                }
            }
            throw new InvalidOperationException("找不到可用的连续 UDP 端口对");
        }

        private static void ClearExperimentalEnvironment(ProcessStartInfo psi)
        {
            List<string> names = new List<string>();
            foreach (string key in psi.EnvironmentVariables.Keys) names.Add(key);
            foreach (string key in names)
            {
                if (key.StartsWith("RETROTOOL_", StringComparison.OrdinalIgnoreCase))
                    psi.EnvironmentVariables.Remove(key);
            }
        }

        private static void ApplyExperimentEnvironment(ProcessStartInfo psi, int role, string mapName,
                                                       int delayMs, int lossPct)
        {
            ClearExperimentalEnvironment(psi);
            // The 6 ms pass (handout 3.75/3.79) used r88 + core 216949DC with the
            // blocking transport, blank-return enabled by default, AGE=1024.
            psi.EnvironmentVariables["RETROTOOL_WIFI_SERVICE_HW"] = "1";
            psi.EnvironmentVariables["RETROTOOL_WIFI_SERVICE_MAP"] = mapName;
            psi.EnvironmentVariables["RETROTOOL_NDSLINK_DELAY_MS"] = delayMs.ToString();
            psi.EnvironmentVariables["RETROTOOL_NDSLINK_LOSS_PCT"] = lossPct.ToString();
            psi.EnvironmentVariables["RETROTOOL_NDSLINK_JITTER_MS"] = "0";
            psi.EnvironmentVariables["RETROTOOL_NDSLINK_TS_ADD_US"] = "0";
            psi.EnvironmentVariables["RETROTOOL_MP_VT_REPLY"] = "0";
            psi.EnvironmentVariables["RETROTOOL_MP_REPLY_MAX_AGE"] = "1024";
            psi.EnvironmentVariables["RETROTOOL_WIFI_SERVICE_PACE"] = "0";
            psi.EnvironmentVariables["RETROTOOL_WIFI_SERVICE_LEAD_US"] = "0";
            psi.EnvironmentVariables["RETROTOOL_NDSLINK_LOG"] = "1";
            // Periodic MKDS Wi-Fi blank/retry stall is ~78ms; 70ms audio target
            // underruns once per second. 140ms target hides that in the temporary
            // experiment windows only (+70ms audio latency).
            psi.EnvironmentVariables["RETROTOOL_NDS_AUDIO_MS"] = "140";
        }

        private static Process StartApp(string appExe, string baseDir, string romPath, string corePath,
                                        int role, int netBase, uint token, string mapName,
                                        int delayMs, int lossPct)
        {
            string args = Quote(romPath) + " --core " + Quote(corePath) +
                " --nds-link " + role + " --nds-link-port " + netBase +
                " --nds-link-token " + token.ToString("X8");
            ProcessStartInfo psi = new ProcessStartInfo(appExe, args);
            psi.WorkingDirectory = baseDir;
            psi.UseShellExecute = false;
            ApplyExperimentEnvironment(psi, role, mapName, delayMs, lossPct);
            Process p = Process.Start(psi);
            if (p == null) throw new InvalidOperationException("RetroTool 实例没有启动");
            lock (KeepAliveLock) KeepAlive.Add(p);
            return p;
        }

        private static void AppendLog(string path, string line)
        {
            try
            {
                lock (KeepAliveLock)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.AppendAllText(path, line + "\r\n", Encoding.UTF8);
                }
            }
            catch
            {
            }
        }

        private static Process StartService(string exe, string baseDir, string mapName, int role,
                                            int parentPid, int svcBase, int delayMs, int lossPct,
                                            string sessionDir)
        {
            string args = "--map " + mapName + " --role " + role +
                " --seconds 86400 --parent-pid " + parentPid + " --udp-port " + svcBase;
            ProcessStartInfo psi = new ProcessStartInfo(exe, args);
            psi.WorkingDirectory = baseDir;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            ApplyExperimentEnvironment(psi, role, mapName, delayMs, lossPct);
            Process p = new Process();
            p.StartInfo = psi;
            string outPath = Path.Combine(sessionDir, "svc" + role + ".out.txt");
            string errPath = Path.Combine(sessionDir, "svc" + role + ".err.txt");
            p.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if (e.Data != null) AppendLog(outPath, e.Data);
            };
            p.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if (e.Data != null) AppendLog(errPath, e.Data);
            };
            if (!p.Start()) throw new InvalidOperationException("Wi‑Fi 服务没有启动");
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            lock (KeepAliveLock) KeepAlive.Add(p);
            return p;
        }

        public static string Launch(string romPath, string corePath, int delayMs, int lossPct)
        {
            if (string.IsNullOrEmpty(romPath) || !File.Exists(romPath))
                throw new FileNotFoundException("找不到 NDS ROM", romPath ?? "");
            if (string.IsNullOrEmpty(corePath) || !File.Exists(corePath))
                throw new FileNotFoundException("找不到 NDS 核心", corePath ?? "");
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string appExe = Application.ExecutablePath;
            string coreDir = Path.GetDirectoryName(Path.GetFullPath(corePath));
            string serviceExe = Path.Combine(coreDir, "RetroToolNdsWifiService.exe");
            if (!File.Exists(serviceExe))
                throw new FileNotFoundException("缺少 NDS Wi‑Fi 服务（请确认核心已部署完整）", serviceExe);

            int netBase = FindFreeUdpPair(48000, 54000);
            int svcBase = FindFreeUdpPair(55000, 64000);
            uint token = unchecked((uint)(Guid.NewGuid().GetHashCode()));
            if (token == 0) token = 0x52544E44u;
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            string sessionDir = Path.Combine(baseDir, "notes", "nds-wifi-exp", stamp);
            Directory.CreateDirectory(sessionDir);
            string map1 = "Local\\RTWS_EXP_" + stamp + "_1";
            string map2 = "Local\\RTWS_EXP_" + stamp + "_2";

            Process p1 = null, p2 = null, s1 = null, s2 = null;
            try
            {
                p1 = StartApp(appExe, baseDir, romPath, corePath, 1, netBase, token, map1, delayMs, lossPct);
                s1 = StartService(serviceExe, baseDir, map1, 1, p1.Id, svcBase, delayMs, lossPct, sessionDir);
                System.Threading.Thread.Sleep(250);
                p2 = StartApp(appExe, baseDir, romPath, corePath, 2, netBase, token, map2, delayMs, lossPct);
                s2 = StartService(serviceExe, baseDir, map2, 2, p2.Id, svcBase, delayMs, lossPct, sessionDir);

                StringBuilder info = new StringBuilder();
                info.AppendLine("started=" + DateTime.Now.ToString("o"));
                info.AppendLine("delay_ms=" + delayMs);
                info.AppendLine("simulated_loss_pct=" + lossPct);
                info.AppendLine("nds_audio_buffer_ms=140");
                info.AppendLine("rom=" + romPath);
                info.AppendLine("core=" + corePath);
                info.AppendLine("service=" + serviceExe);
                info.AppendLine("net_port_base=" + netBase);
                info.AppendLine("wifi_udp_port_base=" + svcBase);
                info.AppendLine("token=" + token.ToString("X8"));
                info.AppendLine("map1=" + map1);
                info.AppendLine("map2=" + map2);
                info.AppendLine("p1_pid=" + p1.Id);
                info.AppendLine("svc1_pid=" + s1.Id);
                info.AppendLine("p2_pid=" + p2.Id);
                info.AppendLine("svc2_pid=" + s2.Id);
                File.WriteAllText(Path.Combine(sessionDir, "launch.txt"), info.ToString(), Encoding.UTF8);
                return sessionDir;
            }
            catch
            {
                foreach (Process p in new Process[] { s2, p2, s1, p1 })
                {
                    try { if (p != null && !p.HasExited) p.Kill(); } catch { }
                }
                throw;
            }
        }
    }
}
