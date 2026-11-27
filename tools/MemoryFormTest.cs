using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class MemoryFormTest
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("usage: MemoryFormTest <core.dll> <rom>");
                return;
            }

            Application.EnableVisualStyles();

            LibretroCore core = new LibretroCore();
            core.UseAudio = false;
            core.Load(args[0]);
            core.Init();

            if (!core.LoadGame(args[1]))
            {
                Console.WriteLine("load game failed");
                return;
            }

            for (int i = 0; i < 60; i++) core.Run();

            MemorySearchForm form = new MemorySearchForm(core, delegate(bool paused) { }, "test-game", args[1]);
            form.Show();
            Application.DoEvents();

            using (Bitmap bmp = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                bmp.Save("memory-shot.png", ImageFormat.Png);
            }

            NewSearchPromptForm prompt = new NewSearchPromptForm(
                "用这个数值没有筛出任何地址。\r\n\r\n作为新搜索：保留当前列表，把这次输入当成一次全新的搜索。\r\n返回上一步：不改动当前列表，回去检查数值。");
            prompt.Show();
            Application.DoEvents();

            using (Bitmap bmp2 = new Bitmap(prompt.Width, prompt.Height))
            {
                prompt.DrawToBitmap(bmp2, new Rectangle(0, 0, prompt.Width, prompt.Height));
                bmp2.Save("prompt-shot.png", ImageFormat.Png);
            }

            prompt.Close();

            SavePathForm savePath = new SavePathForm(
                System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "test.yxmod"), "test.yxmod");
            savePath.Show();
            Application.DoEvents();

            using (Bitmap bmp3 = new Bitmap(savePath.Width, savePath.Height))
            {
                savePath.DrawToBitmap(bmp3, new Rectangle(0, 0, savePath.Width, savePath.Height));
                bmp3.Save("savepath-shot.png", ImageFormat.Png);
            }

            savePath.Close();

            form.Close();
            core.Dispose();
            Console.WriteLine("ok: memory-shot.png, prompt-shot.png, savepath-shot.png");
        }
    }
}
