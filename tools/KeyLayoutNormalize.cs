using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// 一次性迁移：把 config\keys-*.txt / gamepad-*.txt 对齐到 2026-12-06 的真机手柄布局。
    /// 只动“该机种不存在的动作”（清 None）和“该机种有、但旧文件明确写成 None”的动作（补默认）；
    /// 用户自己改过的其它键保持原样。
    ///
    /// 用法：KeyLayoutNormalize.exe [config 目录] [报告路径]
    /// </summary>
    internal static class KeyLayoutNormalize
    {
        private static int _changed;
        private static readonly StringBuilder Log = new StringBuilder();

        [STAThread]
        private static void Main(string[] args)
        {
            string configDir = args.Length > 0 ? args[0] : Path.Combine(Environment.CurrentDirectory, "config");
            string reportPath = args.Length > 1
                ? args[1]
                : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "key-layout-migrate-report.txt");
            Log.AppendLine("KeyLayoutNormalize  config=" + configDir);
            Log.AppendLine("time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));

            foreach (PlatformDef def in PlatformRegistry.Platforms)
            {
                if (!def.Supported) continue;
                MigrateKeys(configDir, def.Id, 1);
                MigratePads(configDir, def.Id, 1);
                if (Actions.SupportsTwoPlayers(def.Id))
                {
                    MigrateKeys(configDir, def.Id, 2);
                    MigratePads(configDir, def.Id, 2);
                }
            }

            Log.AppendLine("changed files=" + _changed);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath)));
                File.WriteAllText(reportPath, Log.ToString(), Encoding.UTF8);
                Log.AppendLine("report: " + reportPath);
            }
            catch (Exception ex) { Log.AppendLine("报告写入失败：" + ex.Message); }
            Console.Write(Log.ToString());
        }

        private static void MigrateKeys(string dir, string platformId, int player)
        {
            string name = player == 2 ? "keys-" + platformId + "-2p.txt" : "keys-" + platformId + ".txt";
            string path = Path.Combine(dir, name);
            if (!File.Exists(path)) return;
            KeyBindingConfig cfg = KeyBindingConfig.Load(path);
            string before = Snapshot(cfg);
            cfg.NormalizeFor(platformId, player);
            string after = Snapshot(cfg);
            if (before != after)
            {
                cfg.Save(path);
                _changed++;
                Log.AppendLine("[keys] " + name + "  " + Delta(before, after));
            }
        }

        private static void MigratePads(string dir, string platformId, int player)
        {
            string name = player == 2 ? "gamepad-" + platformId + "-2p.txt" : "gamepad-" + platformId + ".txt";
            string path = Path.Combine(dir, name);
            if (!File.Exists(path)) return;
            GamepadMapping map = GamepadMapping.Load(path);
            string before = Snapshot(map);
            map.NormalizeFor(platformId);
            string after = Snapshot(map);
            if (before != after)
            {
                map.Save(path);
                _changed++;
                Log.AppendLine("[pad ] " + name + "  " + Delta(before, after));
            }
        }

        private static string Snapshot(KeyBindingConfig c)
        {
            StringBuilder sb = new StringBuilder();
            foreach (string id in Actions.All) sb.Append(id).Append('=').Append(c.Get(id)).Append(';');
            return sb.ToString();
        }

        private static string Snapshot(GamepadMapping m)
        {
            StringBuilder sb = new StringBuilder();
            foreach (string id in Actions.GameActions) sb.Append(id).Append('=').Append(m.Get(id)).Append(';');
            sb.Append("c=").Append(m.Get(Actions.C)).Append(';');
            sb.Append("l3=").Append(m.Get(Actions.L3)).Append(';');
            sb.Append("r3=").Append(m.Get(Actions.R3)).Append(';');
            return sb.ToString();
        }

        private static string Delta(string before, string after)
        {
            string[] b = before.Split(';');
            string[] a = after.Split(';');
            List<string> changes = new List<string>();
            int n = Math.Min(b.Length, a.Length);
            for (int i = 0; i < n; i++)
            {
                if (b[i] == a[i] || b[i].Length == 0) continue;
                changes.Add(b[i] + " -> " + a[i]);
            }
            if (changes.Count > 12)
            {
                changes.RemoveRange(12, changes.Count - 12);
                changes.Add("…");
            }
            return string.Join(", ", changes.ToArray());
        }
    }
}
