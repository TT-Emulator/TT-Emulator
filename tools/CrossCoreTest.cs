using System;
using System.Reflection;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 复现“先开程序、再 LoadRom”以及“跨核心切换”的崩溃：
    ///   CrossCoreTest.exe &lt;rom1&gt; [rom2] [rom3] ...
    /// 第一个 rom 用启动路径（LoadInitialGame），后面的用菜单路径（LoadRom）。
    /// 传 "-" 表示不带 ROM 启动（模拟用户从空窗口 File→Open）。
    /// </summary>
    internal static class CrossCoreTest
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            string first = args.Length > 0 && args[0] != "-" ? args[0] : null;
            Console.WriteLine("initial = " + (first == null ? "(no rom)" : first));

            MainForm form = new MainForm(first, null, false, null, null, 0, true);
            Console.WriteLine("form created, text=" + form.Text);
            form.Shown += delegate
            {
                Console.WriteLine("shown: " + form.Text);
                Timer t = new Timer();
                t.Interval = 2500;
                int idx = 1;
                t.Tick += delegate
                {
                    t.Stop();
                    try
                    {
                        if (idx < args.Length)
                        {
                            string next = args[idx++];
                            Console.WriteLine("LoadRom = " + next);
                            MethodInfo load = typeof(MainForm).GetMethod("LoadRom",
                                BindingFlags.NonPublic | BindingFlags.Instance);
                            load.Invoke(form, new object[] { next });
                            t.Start();
                        }
                        else
                        {
                            Console.WriteLine("closing");
                            form.Close();
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("EX: " + ex);
                        form.Close();
                    }
                };
                t.Start();
            };

            Application.Run(form);
            Console.WriteLine("done");
        }
    }
}
