using System;
using System.Drawing;
using System.Reflection;

namespace RetroTool
{
    /// <summary>
    /// WiiU 合帧切分/单窗口上下布局的纯几何回归（不需要核心/游戏）。
    /// 用法：WiiUScreenGeometryTest.exe
    /// </summary>
    internal static class WiiUScreenGeometryTest
    {
        private static int _pass;
        private static int _fail;

        private static void Check(bool ok, string name, string detail)
        {
            if (ok) { _pass++; Console.WriteLine("[ok]   " + name); }
            else { _fail++; Console.WriteLine("[FAIL] " + name + "  " + detail); }
        }

        private static void Main()
        {
            // 720p：电视 1280x720 + PAD 854x480（y=120）
            using (Bitmap f = new Bitmap(2134, 720))
            {
                Check(ScreenGeometry.IsWiiUTwoScreenFrame(f), "720p 合帧被识别为双屏", "");
                Rectangle tv = ScreenGeometry.WiiUTvRect(f);
                Rectangle pad = ScreenGeometry.WiiUPadRect(f);
                Check(tv == new Rectangle(0, 0, 1280, 720), "720p 电视矩形", tv.ToString());
                Check(pad == new Rectangle(1280, 120, 854, 480), "720p PAD 矩形", pad.ToString());
            }
            // 1080p：电视 1920x1080 + PAD 854x480（y=300）
            using (Bitmap f = new Bitmap(2774, 1080))
            using (Bitmap f4k = new Bitmap(4694, 2160))
            {
                Rectangle tv = ScreenGeometry.WiiUTvRect(f);
                Rectangle pad = ScreenGeometry.WiiUPadRect(f);
                Check(tv == new Rectangle(0, 0, 1920, 1080), "1080p 电视矩形", tv.ToString());
                Check(pad == new Rectangle(1920, 300, 854, 480), "1080p PAD 矩形", pad.ToString());
                Check(ScreenGeometry.IsWiiUTwoScreenFrame(f4k), "2160p 合帧被识别为双屏", "");
            }
            // 单屏帧不能被当成双屏
            using (Bitmap f = new Bitmap(1280, 720))
            using (Bitmap padOnly = new Bitmap(854, 480))
            {
                Check(!ScreenGeometry.IsWiiUTwoScreenFrame(f), "720p 单屏不误判", "");
                Check(!ScreenGeometry.IsWiiUTwoScreenFrame(padOnly), "PAD 单屏不误判", "");
                Check(ScreenGeometry.WiiUPadRect(padOnly) == new Rectangle(0, 0, 854, 480), "PAD 单屏整帧", ScreenGeometry.WiiUPadRect(padOnly).ToString());
            }
            // 单窗口上下叠放：同宽、无间距、总高不超可用高度
            MethodInfo stack = typeof(MainForm).GetMethod("WiiUStackRects",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (stack != null)
            {
                object form = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(MainForm));
                object[] args = { new Rectangle(0, 0, 1200, 900), 0, null, null };
                stack.Invoke(form, args);
                Rectangle tv = (Rectangle)args[2];
                Rectangle pad = (Rectangle)args[3];
                Check(tv.Width == pad.Width && tv.X == pad.X, "单窗口上下同宽对齐", tv + " / " + pad);
                Check(pad.Y == tv.Bottom, "两屏之间无固定间距", "tv=" + tv + " pad=" + pad);
                Check(tv.Bottom <= 900 && pad.Bottom <= 900, "总高不超可用高度", pad.ToString());
            }
            else
            {
                Check(false, "找到 WiiUStackRects", "reflection null");
            }

            Console.WriteLine("RESULT: " + (_fail == 0 ? "PASS" : "FAIL") + "  pass=" + _pass + " fail=" + _fail);
            Environment.ExitCode = _fail == 0 ? 0 : 1;
        }
    }
}
