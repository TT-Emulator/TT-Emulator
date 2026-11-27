using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace RetroTool
{
    /// <summary>
    /// 设置窗口左侧导航的机种图标：100×100 设计空间，抗锯齿矢量绘制（非硬像素风），
    /// 机身用米白/浅灰而非纯白，避免和浅色背景融在一起。
    /// 每个图案按真机外形画：FC 红白机（含双手柄）、SFC 四色键、MD 黑机身红条、
    /// PCE+CD、SS/PS 圆形光仓、GB/C 紫机绿屏、GBA、NDS 双屏、3DS 上宽下窄、
    /// PSP/PSV、NeoGeo 红卡带、NGP、WS。
    /// </summary>
    internal static class PlatformIcons
    {
        private const float S = 100f;    // 设计空间

        // 机身色（刻意避开纯白）
        private static readonly Color OffWhite = Color.FromArgb(230, 228, 221);
        private static readonly Color Cream = Color.FromArgb(222, 214, 196);
        private static readonly Color Silver = Color.FromArgb(196, 201, 209);
        private static readonly Color SilverDark = Color.FromArgb(160, 166, 176);
        private static readonly Color Grey = Color.FromArgb(124, 130, 140);
        private static readonly Color GreyDark = Color.FromArgb(84, 89, 98);
        private static readonly Color Charcoal = Color.FromArgb(52, 56, 64);
        private static readonly Color Black = Color.FromArgb(30, 32, 36);
        private static readonly Color Red = Color.FromArgb(190, 56, 48);
        private static readonly Color RedDark = Color.FromArgb(132, 34, 30);
        private static readonly Color Purple = Color.FromArgb(108, 92, 160);
        private static readonly Color PurpleDark = Color.FromArgb(74, 62, 118);
        private static readonly Color Magenta = Color.FromArgb(186, 62, 122);
        private static readonly Color ScreenGreen = Color.FromArgb(146, 202, 110);
        private static readonly Color ScreenBlue = Color.FromArgb(88, 128, 186);
        private static readonly Color ScreenNavy = Color.FromArgb(36, 48, 78);
        private static readonly Color Gold = Color.FromArgb(206, 166, 74);
        private static readonly Color Orange = Color.FromArgb(220, 140, 62);
        private static readonly Color Yellow = Color.FromArgb(224, 196, 78);
        private static readonly Color Blue = Color.FromArgb(72, 108, 176);
        private static readonly Color Green = Color.FromArgb(96, 160, 96);
        private static readonly Color Beige = Color.FromArgb(208, 196, 170);
        private static readonly Color Cyan = Color.FromArgb(92, 178, 188);

        public static Bitmap Create(string id, int size)
        {
            Bitmap bmp = new Bitmap(Math.Max(1, size), Math.Max(1, size));
            /* 优先用 assets\icons\<id>.png（由真机照片像素化而来）；没有则用矢量兜底。 */
            try
            {
                string file = PlatformIconFile(id);
                if (file != null)
                {
                    using (Bitmap src = new Bitmap(file))
                    using (Graphics gb = Graphics.FromImage(bmp))
                    {
                        gb.SmoothingMode = SmoothingMode.AntiAlias;
                        gb.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        gb.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        gb.Clear(Color.Transparent);
                        gb.DrawImage(src, new Rectangle(0, 0, bmp.Width, bmp.Height));
                    }
                    return bmp;
                }
            }
            catch { }
            using (Graphics g = Graphics.FromImage(bmp))
            using (Pen outline = new Pen(Color.FromArgb(120, GreyDark), 1.1f))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.Clear(Color.Transparent);
                g.ScaleTransform(size / S, size / S);
                switch ((id ?? "").ToLowerInvariant())
                {
                    case "general": DrawGears(g); break;
                    case "gamepad": DrawGamepad(g, outline); break;
                    case "msx": DrawMsx(g, outline); break;
                    case "x68000": DrawX68000(g, outline); break;
                    case "nes": DrawFamicom(g, outline); break;
                    case "snes": DrawSuperFamicom(g, outline); break;
                    case "md": DrawMegaDrive(g, outline); break;
                    case "pce": DrawPcEngine(g, outline); break;
                    case "ss": DrawSaturn(g, outline); break;
                    case "ps": DrawPlayStation(g, outline); break;
                    case "gbc": DrawGameBoyColor(g, outline); break;
                    case "gba": DrawGba(g, outline); break;
                    case "nds": DrawNds(g, outline); break;
                    case "3ds": Draw3ds(g, outline); break;
                    case "psp": DrawPsp(g, outline); break;
                    case "psv": DrawVita(g, outline); break;
                    case "neogeo": DrawNeoGeo(g, outline); break;
                    case "ngp": DrawNeoGeoPocket(g, outline); break;
                    case "ws": DrawWonderSwan(g, outline); break;
                    default: DrawGeneric(g, outline); break;
                }
            }
            return bmp;
        }

        private static string PlatformIconFile(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            string dir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "icons");
            string f = System.IO.Path.Combine(dir, id.ToLowerInvariant() + ".png");
            return System.IO.File.Exists(f) ? f : null;
        }

        // ---------------------------------------------------------------- 基元

        private static GraphicsPath RR(float x, float y, float w, float h, float r)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(r * 2, Math.Min(w, h));
            if (d <= 0.1f) { p.AddRectangle(new RectangleF(x, y, w, h)); return p; }
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        private static void Fill(Graphics g, Brush b, float x, float y, float w, float h, float r)
        {
            using (GraphicsPath p = RR(x, y, w, h, r)) g.FillPath(b, p);
        }

        private static void Both(Graphics g, Brush b, Pen pen, float x, float y, float w, float h, float r)
        {
            using (GraphicsPath p = RR(x, y, w, h, r))
            {
                g.FillPath(b, p);
                if (pen != null) g.DrawPath(pen, p);
            }
        }

        private static void Dot(Graphics g, Brush b, float cx, float cy, float r, Pen pen)
        {
            g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
            if (pen != null) g.DrawEllipse(pen, cx - r, cy - r, r * 2, r * 2);
        }

        private static void Cross(Graphics g, Brush b, float cx, float cy, float arm, float thick)
        {
            g.FillRectangle(b, cx - thick / 2, cy - arm, thick, arm * 2);
            g.FillRectangle(b, cx - arm, cy - thick / 2, arm * 2, thick);
        }

        private static void Glare(Graphics g, float x, float y, float w, float h)
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
            {
                g.FillRectangle(b, x, y, w, h);
            }
        }

        private static void Screen(Graphics g, Pen pen, Color fill, float x, float y, float w, float h, float r)
        {
            using (SolidBrush b = new SolidBrush(fill))
            {
                Both(g, b, pen, x, y, w, h, r);
            }
            Glare(g, x + w * 0.12f, y + h * 0.10f, w * 0.34f, Math.Max(1f, h * 0.10f));
        }

        // ---------------------------------------------------------------- 系统

        private static void DrawGears(Graphics g)
        {
            Gear(g, Charcoal, 40, 42, 24);
            Gear(g, Grey, 64, 66, 18);
        }

        private static void Gear(Graphics g, Color color, float cx, float cy, float r)
        {
            using (SolidBrush b = new SolidBrush(color))
            {
                g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4.0;
                    float tx = cx + (float)Math.Cos(a) * (r + 4) - 6;
                    float ty = cy + (float)Math.Sin(a) * (r + 4) - 6;
                    g.FillRectangle(b, tx, ty, 12, 12);
                }
            }
            using (SolidBrush hole = new SolidBrush(Color.FromArgb(244, 245, 247)))
            {
                g.FillEllipse(hole, cx - r * 0.34f, cy - r * 0.34f, r * 0.68f, r * 0.68f);
            }
            using (Pen pen = new Pen(Color.FromArgb(80, 30, 32, 36), 1.4f))
            {
                g.DrawEllipse(pen, cx - r, cy - r, r * 2, r * 2);
            }
        }

                private static void DrawGamepad(Graphics g, Pen pen)
        {
            using (SolidBrush body = new SolidBrush(Color.FromArgb(58, 62, 70)))
            {
                Both(g, body, pen, 8, 30, 84, 42, 16);
            }
            using (SolidBrush grip = new SolidBrush(Color.FromArgb(44, 48, 54)))
            {
                Both(g, grip, pen, 12, 44, 22, 28, 10);
                Both(g, grip, pen, 66, 44, 22, 28, 10);
            }
            using (SolidBrush light = new SolidBrush(Color.FromArgb(196, 201, 209)))
            {
                Cross(g, light, 30, 50, 9, 5);
                Dot(g, light, 66, 44, 4.2f, pen);
                Dot(g, light, 76, 50, 4.2f, pen);
                Dot(g, light, 66, 58, 4.2f, pen);
                Dot(g, light, 56, 50, 4.2f, pen);
                Dot(g, new SolidBrush(Color.FromArgb(120, 126, 136)), 44, 46, 2.4f, null);
                Dot(g, new SolidBrush(Color.FromArgb(120, 126, 136)), 50, 46, 2.4f, null);
            }
        }

private static void DrawGeneric(Graphics g, Pen pen)
        {
            using (SolidBrush b = new SolidBrush(Silver))
            {
                Both(g, b, pen, 10, 26, 80, 52, 8);
            }
            Screen(g, pen, ScreenBlue, 20, 34, 60, 34, 3);
            using (SolidBrush b = new SolidBrush(Grey))
            {
                g.FillRectangle(b, 20, 72, 60, 3);
            }
        }

        // ---------------------------------------------------------------- 电脑

        private static void DrawMsx(Graphics g, Pen pen)
        {
            /* MSX：米色键盘一体机、顶部卡带槽、黑色按键 */
            using (SolidBrush body = new SolidBrush(Beige))
            {
                Both(g, body, pen, 10, 60, 80, 26, 4);
            }
            using (SolidBrush shade = new SolidBrush(Color.FromArgb(188, 176, 152)))
            {
                g.FillRectangle(shade, 12, 82, 76, 3);
            }
            using (SolidBrush key = new SolidBrush(Charcoal))
            {
                for (int row = 0; row < 3; row++)
                {
                    for (int i = 0; i < 9; i++)
                    {
                        g.FillRectangle(key, 16 + i * 8, 66 + row * 5, 6, 3.4f);
                    }
                }
            }
            using (SolidBrush slot = new SolidBrush(Charcoal))
            {
                Both(g, slot, pen, 32, 54, 36, 8, 2);
            }
            using (SolidBrush cart = new SolidBrush(Red))
            {
                Both(g, cart, pen, 38, 38, 24, 18, 2);
            }
            using (SolidBrush label = new SolidBrush(OffWhite))
            {
                g.FillRectangle(label, 41, 42, 18, 5);
            }
            Dot(g, new SolidBrush(Red), 18, 63, 2.4f, null);
        }

        private static void DrawX68000(Graphics g, Pen pen)
        {
            /* X68000：深灰卧式主机（双 5 寸软驱）+ 前部键盘 */
            using (SolidBrush body = new SolidBrush(GreyDark))
            {
                Both(g, body, pen, 10, 40, 80, 34, 4);
            }
            using (SolidBrush top = new SolidBrush(Color.FromArgb(104, 110, 120)))
            {
                g.FillRectangle(top, 11, 41, 78, 3);
            }
            using (SolidBrush slot = new SolidBrush(Black))
            {
                Both(g, slot, pen, 54, 46, 30, 9, 1);
                Both(g, slot, pen, 54, 58, 30, 9, 1);
            }
            using (SolidBrush eject = new SolidBrush(Silver))
            {
                g.FillRectangle(eject, 78, 49, 4, 3);
                g.FillRectangle(eject, 78, 61, 4, 3);
            }
            using (SolidBrush vent = new SolidBrush(Color.FromArgb(64, 68, 76)))
            {
                for (int i = 0; i < 5; i++) g.FillRectangle(vent, 16, 47 + i * 5, 28, 2);
            }
            using (SolidBrush power = new SolidBrush(Silver))
            {
                Both(g, power, pen, 16, 66, 10, 6, 2);
            }
            Dot(g, new SolidBrush(Red), 18, 74, 2.2f, null);
            using (SolidBrush kb = new SolidBrush(Silver))
            {
                Both(g, kb, pen, 10, 78, 62, 12, 3);
            }
            using (SolidBrush key = new SolidBrush(Grey))
            {
                for (int i = 0; i < 8; i++) g.FillRectangle(key, 13 + i * 7, 81, 5, 2.5f);
                for (int i = 0; i < 8; i++) g.FillRectangle(key, 13 + i * 7, 85, 5, 2.5f);
            }
        }

        // ---------------------------------------------------------------- 任天堂

        private static void DrawFamicom(Graphics g, Pen pen)
        {
            /* FC：红白机（白机身、红上盖、卡带、两个硬连线手柄） */
            using (SolidBrush white = new SolidBrush(OffWhite))
            {
                Both(g, white, pen, 14, 40, 72, 40, 4);
            }
            using (SolidBrush red = new SolidBrush(Red))
            {
                Both(g, red, pen, 14, 26, 72, 16, 3);
            }
            using (SolidBrush darkred = new SolidBrush(RedDark))
            {
                g.FillRectangle(darkred, 15, 38, 70, 4);
            }
            using (SolidBrush cart = new SolidBrush(Color.FromArgb(198, 176, 120)))
            {
                Both(g, cart, pen, 36, 14, 28, 16, 2);
            }
            using (SolidBrush slot = new SolidBrush(Charcoal))
            {
                Both(g, slot, pen, 36, 30, 28, 8, 1);
            }
            /* 机身正面：电源/复位、卡带槽、两个圆钮 */
            using (SolidBrush dark = new SolidBrush(Charcoal))
            {
                g.FillRectangle(dark, 42, 50, 16, 6);
            }
            Dot(g, new SolidBrush(Red), 30, 60, 3.4f, pen);
            Dot(g, new SolidBrush(Charcoal), 70, 60, 3.4f, pen);
            using (SolidBrush grille = new SolidBrush(Color.FromArgb(210, 206, 196)))
            {
                for (int i = 0; i < 4; i++) g.FillRectangle(grille, 24, 68 + i * 3, 14, 1.6f);
            }
            /* 手柄 1 / 2 */
            HandheldGamepad(g, pen, 4, 84, 30, 12, false);
            HandheldGamepad(g, pen, 66, 84, 30, 12, true);
        }

        private static void HandheldGamepad(Graphics g, Pen pen, float x, float y, float w, float h, bool mirror)
        {
            using (SolidBrush body = new SolidBrush(Color.FromArgb(206, 200, 188)))
            {
                Both(g, body, pen, x, y, w, h, 3);
            }
            float cx = mirror ? x + w * 0.68f : x + w * 0.32f;
            Cross(g, new SolidBrush(Charcoal), cx, y + h * 0.5f, 3.2f, 2.2f);
            Dot(g, new SolidBrush(Red), mirror ? x + w * 0.30f : x + w * 0.70f, y + h * 0.5f, 2.2f, null);
        }

        private static void DrawSuperFamicom(Graphics g, Pen pen)
        {
            /* SFC：浅灰机身、紫色电源/复位、四色按钮、顶部卡带 */
            using (SolidBrush body = new SolidBrush(Silver))
            {
                Both(g, body, pen, 10, 40, 80, 42, 6);
            }
            using (SolidBrush top = new SolidBrush(Color.FromArgb(214, 218, 224)))
            {
                g.FillRectangle(top, 11, 41, 78, 4);
            }
            using (SolidBrush cart = new SolidBrush(Color.FromArgb(206, 202, 194)))
            {
                Both(g, cart, pen, 34, 22, 32, 18, 2);
            }
            using (SolidBrush slot = new SolidBrush(GreyDark))
            {
                Both(g, slot, pen, 32, 38, 36, 8, 2);
            }
            using (SolidBrush purple = new SolidBrush(Purple))
            {
                Both(g, purple, pen, 16, 48, 12, 5, 2);
                Both(g, purple, pen, 16, 56, 12, 5, 2);
            }
            /* 四色按钮（X/Y/A/B） */
            Dot(g, new SolidBrush(Yellow), 72, 52, 4.2f, pen);
            Dot(g, new SolidBrush(Red), 82, 58, 4.2f, pen);
            Dot(g, new SolidBrush(Green), 72, 64, 4.2f, pen);
            Dot(g, new SolidBrush(Blue), 62, 58, 4.2f, pen);
            using (SolidBrush dark = new SolidBrush(GreyDark))
            {
                g.FillRectangle(dark, 20, 72, 18, 3);
                g.FillRectangle(dark, 62, 72, 18, 3);
            }
            using (SolidBrush eject = new SolidBrush(SilverDark))
            {
                Both(g, eject, pen, 46, 46, 10, 5, 2);
            }
        }

        private static void DrawGameBoyColor(Graphics g, Pen pen)
        {
            /* GBC：紫色机身、深色屏框、绿屏、十字键、洋红 AB、扬声器 */
            using (SolidBrush body = new SolidBrush(Purple))
            {
                Both(g, body, pen, 28, 6, 44, 88, 8);
            }
            using (SolidBrush shade = new SolidBrush(PurpleDark))
            {
                g.FillRectangle(shade, 29, 88, 42, 5);
            }
            using (SolidBrush bezel = new SolidBrush(Charcoal))
            {
                Both(g, bezel, pen, 33, 12, 34, 34, 4);
            }
            Screen(g, pen, ScreenGreen, 36, 15, 28, 28, 2);
            using (SolidBrush dark = new SolidBrush(Charcoal))
            {
                Cross(g, dark, 40, 58, 7, 4.2f);
            }
            Dot(g, new SolidBrush(Magenta), 64, 54, 4.4f, pen);
            Dot(g, new SolidBrush(Magenta), 72, 46, 4.4f, pen);
            using (SolidBrush small = new SolidBrush(Charcoal))
            {
                g.FillRectangle(small, 46, 76, 8, 2.4f);
                g.FillRectangle(small, 56, 80, 8, 2.4f);
                for (int i = 0; i < 4; i++) g.FillRectangle(small, 64 + i * 2, 84, 1.4f, 3);
            }
        }

        private static void DrawGba(Graphics g, Pen pen)
        {
            /* GBA：横版紫机身、中央屏、十字键、AB、肩键 */
            using (SolidBrush body = new SolidBrush(Purple))
            {
                Both(g, body, pen, 6, 38, 88, 34, 10);
            }
            using (SolidBrush shoulder = new SolidBrush(PurpleDark))
            {
                Both(g, shoulder, pen, 12, 32, 18, 10, 4);
                Both(g, shoulder, pen, 70, 32, 18, 10, 4);
            }
            using (SolidBrush bezel = new SolidBrush(Charcoal))
            {
                Both(g, bezel, pen, 33, 42, 34, 26, 3);
            }
            Screen(g, pen, ScreenGreen, 35, 44, 30, 22, 2);
            Cross(g, new SolidBrush(Charcoal), 20, 55, 7, 4);
            Dot(g, new SolidBrush(Magenta), 72, 52, 4.2f, pen);
            Dot(g, new SolidBrush(Magenta), 79, 60, 4.2f, pen);
        }

        private static void DrawNds(Graphics g, Pen pen)
        {
            /* NDS：上下等大机身 + 转轴 */
            using (SolidBrush body = new SolidBrush(Silver))
            {
                Both(g, body, pen, 17, 6, 66, 40, 6);
            }
            using (SolidBrush bezel = new SolidBrush(Charcoal))
            {
                Both(g, bezel, pen, 21, 10, 58, 32, 3);
            }
            Screen(g, pen, ScreenGreen, 23, 12, 54, 28, 2);
            using (SolidBrush hinge = new SolidBrush(SilverDark))
            {
                Both(g, hinge, pen, 17, 46, 66, 6, 3);
            }
            using (SolidBrush body2 = new SolidBrush(Silver))
            {
                Both(g, body2, pen, 17, 52, 66, 42, 6);
            }
            using (SolidBrush bezel2 = new SolidBrush(Charcoal))
            {
                Both(g, bezel2, pen, 23, 56, 54, 32, 3);
            }
            Screen(g, pen, ScreenGreen, 25, 58, 50, 28, 2);
            Cross(g, new SolidBrush(Charcoal), 27, 84, 5, 3.4f);
            Dot(g, new SolidBrush(Charcoal), 70, 78, 3, pen);
            Dot(g, new SolidBrush(Charcoal), 76, 84, 3, pen);
            using (SolidBrush small = new SolidBrush(Grey))
            {
                g.FillRectangle(small, 66, 90, 6, 2);
            }
        }

        private static void Draw3ds(Graphics g, Pen pen)
        {
            /* 3DS：上屏 5:3 更宽、下屏 4:3，摄像头、圆盘摇杆 */
            using (SolidBrush body = new SolidBrush(Silver))
            {
                Both(g, body, pen, 10, 6, 80, 36, 6);
            }
            using (SolidBrush bezel = new SolidBrush(Charcoal))
            {
                Both(g, bezel, pen, 13, 9, 74, 30, 3);
            }
            Screen(g, pen, ScreenBlue, 15, 11, 70, 26, 2);
            Dot(g, new SolidBrush(Black), 14, 8, 1.8f, null);
            Dot(g, new SolidBrush(Black), 18, 8, 1.8f, null);
            using (SolidBrush hinge = new SolidBrush(SilverDark))
            {
                Both(g, hinge, pen, 12, 42, 76, 5, 2.5f);
            }
            using (SolidBrush body2 = new SolidBrush(Silver))
            {
                Both(g, body2, pen, 15, 47, 70, 46, 6);
            }
            using (SolidBrush bezel2 = new SolidBrush(Charcoal))
            {
                Both(g, bezel2, pen, 22, 51, 56, 34, 3);
            }
            Screen(g, pen, ScreenBlue, 24, 53, 52, 30, 2);
            using (SolidBrush pad = new SolidBrush(Grey))
            {
                Dot(g, pad, 26, 74, 6, pen);
            }
            Dot(g, new SolidBrush(Charcoal), 66, 66, 3, pen);
            Dot(g, new SolidBrush(Charcoal), 74, 76, 3, pen);
            Dot(g, new SolidBrush(Charcoal), 66, 84, 3, pen);
            Dot(g, new SolidBrush(Charcoal), 58, 76, 3, pen);
            using (SolidBrush home = new SolidBrush(Grey))
            {
                Both(g, home, pen, 42, 87, 12, 4, 2);
            }
        }

        // ---------------------------------------------------------------- 世嘉

        private static void DrawMegaDrive(Graphics g, Pen pen)
        {
            /* MD：黑色横置机身、红色 16-BIT 条、卡带、圆电源键 */
            using (SolidBrush body = new SolidBrush(Black))
            {
                Both(g, body, pen, 8, 42, 84, 34, 4);
            }
            using (SolidBrush top = new SolidBrush(Charcoal))
            {
                g.FillRectangle(top, 9, 43, 82, 3);
            }
            using (SolidBrush cart = new SolidBrush(Charcoal))
            {
                Both(g, cart, pen, 26, 22, 34, 22, 2);
            }
            using (SolidBrush label = new SolidBrush(Color.FromArgb(70, 74, 82)))
            {
                g.FillRectangle(label, 30, 26, 26, 8);
            }
            using (SolidBrush slot = new SolidBrush(Black))
            {
                Both(g, slot, pen, 24, 40, 38, 8, 1);
            }
            using (SolidBrush red = new SolidBrush(Red))
            {
                g.FillRectangle(red, 16, 48, 22, 6);
            }
            using (SolidBrush txt = new SolidBrush(Color.FromArgb(220, 216, 208)))
            {
                g.FillRectangle(txt, 18, 50, 6, 2);
                g.FillRectangle(txt, 26, 50, 4, 2);
            }
            Dot(g, new SolidBrush(Grey), 80, 54, 5, pen);
            using (SolidBrush port = new SolidBrush(Charcoal))
            {
                Both(g, port, pen, 16, 70, 16, 4, 1);
                Both(g, port, pen, 62, 70, 16, 4, 1);
            }
            using (SolidBrush hp = new SolidBrush(Grey))
            {
                Dot(g, hp, 48, 72, 2.4f, pen);
            }
        }

        private static void DrawSaturn(Graphics g, Pen pen)
        {
            /* SS：灰色机身、椭圆光仓盖、两颗椭圆按键、电源灯 */
            using (SolidBrush body = new SolidBrush(Silver))
            {
                Both(g, body, pen, 8, 42, 84, 34, 6);
            }
            using (SolidBrush top = new SolidBrush(Color.FromArgb(214, 218, 224)))
            {
                g.FillRectangle(top, 9, 43, 82, 4);
            }
            using (SolidBrush lid = new SolidBrush(Grey))
            {
                g.FillEllipse(lid, 16, 48, 40, 24);
            }
            using (SolidBrush inner = new SolidBrush(Silver))
            {
                g.FillEllipse(inner, 24, 52, 24, 16);
            }
            using (Pen ring = new Pen(GreyDark, 1.2f))
            {
                g.DrawEllipse(ring, 16, 48, 40, 24);
            }
            using (SolidBrush btn = new SolidBrush(Grey))
            {
                Both(g, btn, pen, 66, 52, 10, 6, 2);
                Both(g, btn, pen, 66, 62, 10, 6, 2);
            }
            Dot(g, new SolidBrush(Red), 84, 72, 2.2f, null);
            using (SolidBrush port = new SolidBrush(Charcoal))
            {
                g.FillRectangle(port, 20, 74, 14, 3);
                g.FillRectangle(port, 40, 74, 14, 3);
            }
        }

        // ---------------------------------------------------------------- 索尼

        private static void DrawPlayStation(Graphics g, Pen pen)
        {
            /* PS：灰色机身、圆形光仓盖、记忆卡/手柄口、彩色小点 */
            using (SolidBrush body = new SolidBrush(Color.FromArgb(206, 210, 216)))
            {
                Both(g, body, pen, 8, 44, 84, 32, 6);
            }
            using (SolidBrush top = new SolidBrush(Color.FromArgb(226, 230, 236)))
            {
                g.FillRectangle(top, 9, 45, 82, 4);
            }
            using (SolidBrush lid = new SolidBrush(SilverDark))
            {
                g.FillEllipse(lid, 14, 50, 38, 22);
            }
            using (SolidBrush inner = new SolidBrush(Grey))
            {
                g.FillEllipse(inner, 22, 54, 22, 14);
            }
            using (SolidBrush dark = new SolidBrush(Charcoal))
            {
                g.FillEllipse(dark, 28, 58, 10, 6);
                g.FillRectangle(dark, 58, 54, 24, 4);
                g.FillRectangle(dark, 58, 62, 24, 4);
            }
            Dot(g, new SolidBrush(Red), 84, 72, 2.2f, null);
            Dot(g, new SolidBrush(Blue), 24, 72, 2.2f, null);
            Dot(g, new SolidBrush(Green), 30, 72, 2.2f, null);
            Dot(g, new SolidBrush(Yellow), 36, 72, 2.2f, null);
        }

        private static void DrawPsp(Graphics g, Pen pen)
        {
            /* PSP：黑色宽机身、大屏、摇杆、十字键、四键 */
            using (SolidBrush body = new SolidBrush(Black))
            {
                Both(g, body, pen, 4, 38, 92, 32, 10);
            }
            using (SolidBrush bezel = new SolidBrush(Color.FromArgb(46, 50, 58)))
            {
                Both(g, bezel, pen, 22, 42, 56, 24, 3);
            }
            Screen(g, pen, ScreenNavy, 24, 44, 52, 20, 2);
            Dot(g, new SolidBrush(Grey), 14, 54, 5.5f, pen);
            Cross(g, new SolidBrush(Grey), 12, 44, 5, 3);
            Dot(g, new SolidBrush(Grey), 80, 46, 3.2f, pen);
            Dot(g, new SolidBrush(Grey), 86, 53, 3.2f, pen);
            Dot(g, new SolidBrush(Grey), 80, 60, 3.2f, pen);
            Dot(g, new SolidBrush(Grey), 74, 53, 3.2f, pen);
            using (SolidBrush small = new SolidBrush(Grey))
            {
                g.FillRectangle(small, 44, 64, 8, 2);
                g.FillRectangle(small, 56, 64, 8, 2);
            }
        }

        private static void DrawVita(Graphics g, Pen pen)
        {
            /* PSV：黑机身、双摇杆、触摸屏、四键 */
            using (SolidBrush body = new SolidBrush(Black))
            {
                Both(g, body, pen, 4, 36, 92, 36, 10);
            }
            using (SolidBrush bezel = new SolidBrush(Color.FromArgb(46, 50, 58)))
            {
                Both(g, bezel, pen, 20, 40, 60, 28, 3);
            }
            Screen(g, pen, ScreenNavy, 22, 42, 56, 24, 2);
            Dot(g, new SolidBrush(Grey), 12, 52, 6, pen);
            Dot(g, new SolidBrush(Grey), 88, 52, 6, pen);
            Dot(g, new SolidBrush(Grey), 78, 46, 2.8f, pen);
            Dot(g, new SolidBrush(Grey), 84, 52, 2.8f, pen);
            Dot(g, new SolidBrush(Grey), 78, 58, 2.8f, pen);
            Dot(g, new SolidBrush(Grey), 72, 52, 2.8f, pen);
            using (SolidBrush small = new SolidBrush(Grey))
            {
                g.FillRectangle(small, 42, 62, 8, 2);
                g.FillRectangle(small, 52, 62, 8, 2);
            }
        }

        // ---------------------------------------------------------------- 其他

        private static void DrawPcEngine(Graphics g, Pen pen)
        {
            /* PCE：白色小主机 + 灰色 CD-ROM² 底座 */
            using (SolidBrush cd = new SolidBrush(Grey))
            {
                Both(g, cd, pen, 10, 60, 80, 26, 4);
            }
            using (SolidBrush tray = new SolidBrush(SilverDark))
            {
                g.FillEllipse(tray, 44, 64, 34, 16);
            }
            using (SolidBrush inner = new SolidBrush(GreyDark))
            {
                g.FillEllipse(inner, 56, 68, 12, 8);
            }
            using (SolidBrush pce = new SolidBrush(OffWhite))
            {
                Both(g, pce, pen, 18, 36, 44, 26, 4);
            }
            using (SolidBrush slot = new SolidBrush(Charcoal))
            {
                Both(g, slot, pen, 26, 32, 28, 6, 1);
            }
            Dot(g, new SolidBrush(Orange), 24, 56, 2.4f, null);
            Dot(g, new SolidBrush(Blue), 30, 56, 2.4f, null);
            using (SolidBrush label = new SolidBrush(Color.FromArgb(190, 186, 178)))
            {
                g.FillRectangle(label, 24, 44, 32, 4);
            }
        }

        private static void DrawNeoGeo(Graphics g, Pen pen)
        {
            /* NeoGeo AES：黑机身、顶部红色卡带、金色标签、手柄口 */
            using (SolidBrush body = new SolidBrush(Black))
            {
                Both(g, body, pen, 10, 44, 80, 34, 4);
            }
            using (SolidBrush top = new SolidBrush(Charcoal))
            {
                g.FillRectangle(top, 11, 45, 78, 3);
            }
            using (SolidBrush slot = new SolidBrush(Charcoal))
            {
                Both(g, slot, pen, 28, 38, 44, 8, 2);
            }
            using (SolidBrush cart = new SolidBrush(Red))
            {
                Both(g, cart, pen, 32, 14, 36, 26, 2);
            }
            using (SolidBrush label = new SolidBrush(Gold))
            {
                g.FillRectangle(label, 35, 18, 30, 6);
            }
            using (SolidBrush white = new SolidBrush(OffWhite))
            {
                g.FillRectangle(white, 36, 19, 12, 2);
            }
            using (SolidBrush port = new SolidBrush(Charcoal))
            {
                g.FillRectangle(port, 16, 70, 14, 4);
                g.FillRectangle(port, 70, 70, 14, 4);
            }
            Dot(g, new SolidBrush(Gold), 62, 54, 3.4f, pen);
            Dot(g, new SolidBrush(Red), 72, 54, 3.4f, pen);
            using (SolidBrush vent = new SolidBrush(Charcoal))
            {
                for (int i = 0; i < 3; i++) g.FillRectangle(vent, 20, 54 + i * 4, 20, 1.6f);
            }
        }

        private static void DrawNeoGeoPocket(Graphics g, Pen pen)
        {
            /* NGP：竖版深色掌机、方形屏、小摇杆、AB */
            using (SolidBrush body = new SolidBrush(Charcoal))
            {
                Both(g, body, pen, 32, 6, 36, 88, 8);
            }
            using (SolidBrush shade = new SolidBrush(Color.FromArgb(40, 44, 50)))
            {
                g.FillRectangle(shade, 33, 88, 34, 5);
            }
            using (SolidBrush bezel = new SolidBrush(Black))
            {
                Both(g, bezel, pen, 36, 12, 28, 26, 3);
            }
            Screen(g, pen, ScreenGreen, 38, 14, 24, 22, 2);
            Dot(g, new SolidBrush(Silver), 42, 50, 8, pen);
            Dot(g, new SolidBrush(Grey), 42, 50, 3, null);
            Dot(g, new SolidBrush(Red), 60, 50, 4, pen);
            Dot(g, new SolidBrush(Red), 60, 60, 4, pen);
            using (SolidBrush small = new SolidBrush(Grey))
            {
                g.FillRectangle(small, 40, 74, 20, 2);
                for (int i = 0; i < 3; i++) g.FillRectangle(small, 60, 80 + i * 2, 4, 1.2f);
            }
        }

        private static void DrawWonderSwan(Graphics g, Pen pen)
        {
            /* WS：白色横版机身、竖屏、左右方向键、AB、扬声器 */
            using (SolidBrush body = new SolidBrush(OffWhite))
            {
                Both(g, body, pen, 6, 40, 88, 30, 10);
            }
            using (SolidBrush shade = new SolidBrush(Color.FromArgb(206, 202, 194)))
            {
                g.FillRectangle(shade, 8, 66, 84, 3);
            }
            using (SolidBrush bezel = new SolidBrush(Charcoal))
            {
                Both(g, bezel, pen, 38, 42, 24, 26, 3);
            }
            Screen(g, pen, ScreenBlue, 40, 44, 20, 22, 2);
            Cross(g, new SolidBrush(Charcoal), 22, 54, 7, 4);
            Cross(g, new SolidBrush(Charcoal), 78, 54, 5, 3);
            Dot(g, new SolidBrush(Red), 66, 60, 3, pen);
            Dot(g, new SolidBrush(Blue), 72, 66, 3, pen);
        }
    }
}
