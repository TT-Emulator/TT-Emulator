using System;
using System.Drawing;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class UiAuditMenu
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (MainForm f = new MainForm(null, null, true))
            {
                f.Show();
                Application.DoEvents();
                f.PerformLayout();
                MenuStrip menu = null;
                foreach (Control c in f.Controls) { menu = c as MenuStrip; if (menu != null) break; }
                Console.WriteLine("MAIN client=" + f.ClientSize + " menu=" + (menu == null ? "null" : menu.Width + "x" + menu.Height));
                if (menu != null)
                {
                    foreach (ToolStripItem item in menu.Items)
                    {
                        if (!item.Visible) continue;
                        Console.WriteLine("  item '" + item.Text + "' bounds=" + item.Bounds + " need=" + TextRenderer.MeasureText(item.Text, item.Font).Width);
                    }
                }
                f.Close();
            }
        }
    }
}
