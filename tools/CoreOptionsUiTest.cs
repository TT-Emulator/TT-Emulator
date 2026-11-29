using System;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class CoreOptionsUiTest
    {
        [STAThread]
        private static void Main(string[] args)
        {
            string tab = args.Length > 0 ? args[0] : "ps";
            string core = args.Length > 1 ? args[1] : "cores\\SONY_PLAYSTATION\\core\\pcsx_rearmed_libretro.dll";
            using (CoreOptionsForm form = new CoreOptionsForm(tab, core, tab))
            {
                form.Show();
                Application.DoEvents();
                int n = 0;
                foreach (Control c in form.Controls) n += Count(c);
                Console.WriteLine("controls=" + n + " defs_loaded=" + (n > 0));
                form.Close();
            }
        }

        private static int Count(Control c)
        {
            int n = 1;
            foreach (Control x in c.Controls) n += Count(x);
            return n;
        }
    }
}
