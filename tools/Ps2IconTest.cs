using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;

namespace RetroTool
{
    /// <summary>PS2 3D 图标（icon.sys + icon.icn）解析自检：未压缩纹理与 RLE 两种。</summary>
    internal static class Ps2IconTest
    {
        private static int _fail;

        private static void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
            if (!ok) _fail++;
        }

        private static byte[] IconSys(string iconName)
        {
            byte[] d = new byte[964];
            d[0] = (byte)'P'; d[1] = (byte)'S'; d[2] = (byte)'2'; d[3] = (byte)'D';
            byte[] n = Encoding.ASCII.GetBytes(iconName);
            Buffer.BlockCopy(n, 0, d, 0x104, Math.Min(n.Length, 63));
            return d;
        }

        private static byte[] Icon3D(bool rle, out byte[] tex)
        {
            /* 纹理：128×128 BGR555，前三个像素红/绿/蓝，其余黑 */
            tex = new byte[32768];
            Put555(tex, 0, 0x001F);   // red
            Put555(tex, 1, 0x03E0);   // green
            Put555(tex, 2, 0x7C00);   // blue

            var body = new List<byte>();
            byte[] hdr = new byte[20];
            Put32(hdr, 0, 0x00010000);
            Put32(hdr, 4, 1);                                  // shapes
            Put32(hdr, 8, (uint)(rle ? 0x0000000C : 0x00000004));      // tex_type: texture (+RLE)
            Put32(hdr, 12, 0x3F800000u);
            Put32(hdr, 16, 3);                                 // vertices
            body.AddRange(hdr);
            /* 3 个顶点：1 个 shape 的坐标(8) + 法线(8) + uv(4) + rgba(4) = 24 */
            body.AddRange(new byte[3 * 24]);
            /* 动画头 */
            byte[] anim = new byte[20];
            Put32(anim, 0, 1);          // magic
            Put32(anim, 4, 1);          // frame length
            Put32(anim, 8, 0x3F800000u); // speed 1.0
            Put32(anim, 12, 0);
            Put32(anim, 16, 0);         // frame count 0
            body.AddRange(anim);
            if (rle)
            {
                /* 16384 个 0x001F：code=0x4000 (<0xFF00) 重复下一个字 */
                byte[] comp = new byte[8];
                Put32(comp, 0, 4);
                comp[4] = 0x00; comp[5] = 0x40;
                comp[6] = 0x1F; comp[7] = 0x00;
                body.AddRange(comp);
            }
            else
            {
                body.AddRange(tex);
            }
            return body.ToArray();
        }

        private static void Put555(byte[] tex, int index, int v)
        {
            tex[index * 2] = (byte)(v & 0xFF);
            tex[index * 2 + 1] = (byte)((v >> 8) & 0xFF);
        }

        private static void Put32(byte[] d, int o, uint v)
        {
            d[o] = (byte)(v & 0xFF); d[o + 1] = (byte)((v >> 8) & 0xFF);
            d[o + 2] = (byte)((v >> 16) & 0xFF); d[o + 3] = (byte)((v >> 24) & 0xFF);
        }

        private static void RunCase(bool rle, string label)
        {
            byte[] tex;
            var save = new Ps2Save { Name = "BASLUS-00001" };
            save.Files.Add(new Ps2SaveFile { Name = "icon.sys", Data = IconSys("icon.icn") });
            save.Files.Add(new Ps2SaveFile { Name = "icon.icn", Data = Icon3D(rle, out tex) });
            Bitmap bmp = Ps2Icon.FromSave(save);
            Check(bmp != null, label + ": bitmap");
            if (bmp == null) return;
            Check(bmp.Width == 128 && bmp.Height == 128, label + ": size " + bmp.Width + "x" + bmp.Height);
            Color c0 = bmp.GetPixel(0, 0);
            Color c1 = bmp.GetPixel(1, 0);
            if (rle)
            {
                Check(c0.R > 240 && c0.G < 16 && c0.B < 16, label + ": all-red pixel " + c0);
            }
            else
            {
                Check(c0.R > 240 && c0.G < 16 && c0.B < 16, label + ": red " + c0);
                Check(c1.G > 240 && c1.R < 16 && c1.B < 16, label + ": green " + c1);
            }
            bmp.Dispose();
        }

        private static void Main()
        {
            try
            {
                RunCase(false, "plain");
                RunCase(true, "rle");
            }
            catch (Exception ex)
            {
                Console.WriteLine("ERROR " + ex);
                _fail++;
            }
            Console.WriteLine(_fail == 0 ? "ALL PASS" : ("FAILURES: " + _fail));
            Environment.ExitCode = _fail == 0 ? 0 : 1;
        }
    }
}
