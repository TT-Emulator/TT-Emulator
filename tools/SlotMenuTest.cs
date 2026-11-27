using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class SlotMenuTest
    {
        private static StateSlotFile _store;

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                Form host = new Form();
                host.Text = "SlotMenuTest";
                host.ClientSize = new Size(760, 560);
                host.StartPosition = FormStartPosition.CenterScreen;

                MenuStrip menu = new MenuStrip();
                ToolStripMenuItem game = new ToolStripMenuItem("游戏(&G)");
                ToolStripMenuItem save = new ToolStripMenuItem("即时存档");
                menu.Items.Add(game);
                game.DropDownItems.Add(save);

                SlotListControl list = new SlotListControl();
                ToolStripDropDown drop = SlotMenu.Create(list, false, null, null);
                save.DropDown = drop;

                host.MainMenuStrip = menu;
                host.Controls.Add(menu);
                host.Show();
                Application.DoEvents();

                _store = StateSlotFile.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fake.gba"), "hash", 1024, "mGBA", "GBA");
                _store.SetSlot(1, new byte[256]);
                _store.SetSlot(3, new byte[512]);

                Shot(host, save, drop, list, "slotmenu-5.png", 5);

                while (_store.Capacity < 12) _store.AddSlot();
                _store.SetSlot(11, new byte[128]);
                Application.DoEvents();
                Shot(host, save, drop, list, "slotmenu-12.png", 12);

                while (_store.Capacity < 30) _store.AddSlot();
                Application.DoEvents();
                Shot(host, save, drop, list, "slotmenu-30.png", 30);

                // 5 -> 6：高度应 +30；6 -> 11：高度不变，宽度 +17（滚动条）
                _store = StateSlotFile.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fake2.gba"), "hash", 1024, "mGBA", "GBA");
                Shot(host, save, drop, list, "slotmenu-add5.png", 5);
                Size s5 = drop.Size;

                _store.AddSlot();
                list.Configure(_store, false, 6);
                Application.DoEvents();
                Size s6 = drop.Size;
                Console.WriteLine("[add] size 5=" + s5 + "  6=" + s6);

                for (int i = 6; i < 11; i++) _store.AddSlot();
                list.Configure(_store, false, 11);
                Application.DoEvents();
                Size s11 = drop.Size;
                Console.WriteLine("[add] size 11=" + s11);

                _store.SetSlot(11, new byte[64]);
                Application.DoEvents();
                Shot(host, save, drop, list, "slotmenu-add11.png", 11);

                host.Close();
                Console.WriteLine("[ok] done");
            }
            catch (Exception ex)
            {
                Console.WriteLine("[error] " + ex);
                try
                {
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "slotmenu-error.txt"), ex.ToString());
                }
                catch
                {
                }
            }
        }

        private static void Shot(Form host, ToolStripMenuItem save, ToolStripDropDown drop,
                                 SlotListControl list, string file, int capacity)
        {
            list.Configure(_store, false, Math.Min(2, capacity));
            save.ShowDropDown();
            Application.DoEvents();
            System.Threading.Thread.Sleep(150);
            Application.DoEvents();

            Console.WriteLine(string.Format("[shot] cap={0} list={1} drop={2} visible={3}",
                capacity, list.Size, drop.Size, drop.Visible));

            try
            {
                using (Bitmap bmp = new Bitmap(Math.Max(1, drop.Width), Math.Max(1, drop.Height)))
                {
                    drop.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                    bmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, file), ImageFormat.Png);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("[warn] DrawToBitmap failed: " + ex.Message);
            }

            drop.Close();
            Application.DoEvents();
        }
    }
}
