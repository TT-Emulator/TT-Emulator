using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// PS2 存档缩略图：icon.sys（PS2D，964 B）给出图标文件名；图标文件是 3D 模型
    /// （20 B 头 + 顶点段 + 动画段 + 128×128 BGR555 TIM 纹理，可 RLE 压缩）。
    /// 参考：caol64《解析PS2游戏存档3D图标》/ ps2savetools icon.sys 格式。
    /// </summary>
    internal static class Ps2Icon
    {
        public static Bitmap FromSave(Ps2Save save)
        {
            if (save == null || save.Files == null) return null;
            Ps2SaveFile sys = Find(save, "icon.sys");
            string iconName = null;
            if (sys != null && sys.Data != null && sys.Data.Length >= 452)
            {
                iconName = AsciiZ(sys.Data, 0x104, 64);
                if (iconName.Length == 0) iconName = AsciiZ(sys.Data, 0x144, 64);
                if (iconName.Length == 0) iconName = AsciiZ(sys.Data, 0x184, 64);
            }
            Ps2SaveFile icon = Find(save, iconName);
            if (icon == null)
            {
                foreach (Ps2SaveFile f in save.Files)
                {
                    string n = (f.Name ?? "").ToLowerInvariant();
                    if (n.EndsWith(".icn") || n.EndsWith(".ico")) { icon = f; break; }
                }
            }
            if (icon == null || icon.Data == null) return null;
            try
            {
                return Decode(icon.Data);
            }
            catch
            {
                return null;
            }
        }

        private static Ps2SaveFile Find(Ps2Save save, string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (Ps2SaveFile f in save.Files)
            {
                if (string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)) return f;
            }
            return null;
        }

        private static Bitmap Decode(byte[] data)
        {
            if (data.Length < 20) return null;
            uint magic = U32(data, 0);
            if (magic != 0x00010000) return null;
            uint shapes = U32(data, 4);
            uint texType = U32(data, 8);
            uint vertexCount = U32(data, 16);
            if (shapes == 0 || shapes > 64 || vertexCount > 100000) return null;
            long off = 20;
            off += (long)vertexCount * (shapes * 8 + 16);
            if (off + 20 > data.Length) return null;
            if (U32(data, (int)off) != 1) return null;   // 动画头 magic
            uint frameCount = U32(data, (int)off + 16);
            off += 20;
            for (uint i = 0; i < frameCount; i++)
            {
                if (off + 16 > data.Length) return null;
                uint keys = U32(data, (int)off + 4);
                off += 16;
                if (keys > 1) off += (long)(keys - 1) * 8;
                if (off > data.Length) return null;
            }
            if ((texType & 0b0100) == 0) return null;    // 没有纹理
            byte[] tex;
            if ((texType & 0b1000) != 0)
            {
                if (off + 4 > data.Length) return null;
                uint compressed = U32(data, (int)off);
                off += 4;
                if (compressed > data.Length - off) return null;
                tex = DecodeRle(data, (int)off, (int)compressed);
            }
            else
            {
                if (off + 32768 > data.Length) return null;
                tex = new byte[32768];
                Buffer.BlockCopy(data, (int)off, tex, 0, 32768);
            }
            return ToBitmap(tex);
        }

        /// <summary>PS2 图标 RLE：code &gt;= 0xFF00 时复制 (0x10000-code) 个字；否则重复下一个字 code 次。</summary>
        private static byte[] DecodeRle(byte[] data, int off, int length)
        {
            byte[] outp = new byte[32768];
            int pos = off, end = Math.Min(data.Length, off + length);
            int written = 0;
            while (pos + 2 <= end && written < outp.Length)
            {
                int code = data[pos] | (data[pos + 1] << 8);
                pos += 2;
                if (code >= 0xFF00)
                {
                    int words = 0x10000 - code;
                    int bytes = words * 2;
                    if (pos + bytes > end) break;
                    int copy = Math.Min(bytes, outp.Length - written);
                    Buffer.BlockCopy(data, pos, outp, written, copy);
                    written += copy;
                    pos += bytes;
                }
                else
                {
                    if (pos + 2 > end) break;
                    byte lo = data[pos], hi = data[pos + 1];
                    pos += 2;
                    int bytes = code * 2;
                    int copy = Math.Min(bytes, outp.Length - written);
                    for (int i = 0; i < copy; i += 2)
                    {
                        outp[written + i] = lo;
                        if (i + 1 < copy) outp[written + i + 1] = hi;
                    }
                    written += copy;
                }
            }
            if (written < outp.Length) Array.Resize(ref outp, written);
            return outp;
        }

        private static Bitmap ToBitmap(byte[] tex)
        {
            int pixels = tex.Length / 2;
            int width = 128;
            int height = Math.Max(1, pixels / width);
            Bitmap bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            byte[] argb = new byte[pixels * 4];
            for (int i = 0; i < pixels; i++)
            {
                int v = tex[i * 2] | (tex[i * 2 + 1] << 8);
                int r = (v & 0x1F) << 3;
                int g = ((v >> 5) & 0x1F) << 3;
                int b = ((v >> 10) & 0x1F) << 3;
                argb[i * 4 + 0] = (byte)b;
                argb[i * 4 + 1] = (byte)g;
                argb[i * 4 + 2] = (byte)r;
                argb[i * 4 + 3] = 0xFF;
            }
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                System.Runtime.InteropServices.Marshal.Copy(argb, 0, bd.Scan0, argb.Length);
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
            return bmp;
        }

        private static string AsciiZ(byte[] d, int off, int len)
        {
            int n = 0;
            while (n < len && off + n < d.Length && d[off + n] != 0) n++;
            return Encoding.ASCII.GetString(d, off, n).Trim();
        }

        private static uint U32(byte[] d, int o)
        {
            return (uint)(d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24));
        }
    }
}
