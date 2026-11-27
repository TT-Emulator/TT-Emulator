using System;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>临时性能探针：启动 NDS 游戏 6 秒，统计实际重绘次数/最大帧间隔（验证背景图是否拖慢画面）。</summary>
    internal static class PerfProbe
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            MainForm f = new MainForm(args[0], null, false, null, null, 0, true);
            Timer t = new Timer();
            t.Interval = 6000;
            t.Tick += delegate
            {
                t.Stop();
                Console.WriteLine("paints=" + f.PaintCount +
                    " maxGapMs=" + f.MaxPaintGapMs.ToString("0.0") +
                    " longGaps=" + f.LongPaintGaps);
                f.Close();
            };
            t.Start();
            Application.Run(f);
        }
    }
}
