using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 按键设置中央的手柄线稿（2026-12-06 第二版）。
    ///
    /// 第一版只画了“能看出是手柄”的几何块；这一版按真机照片的比例重画：
    /// 双握把机身、肩键/扳机、十字键、面键菱位、双摇杆、Start/Select、掌机屏幕与按键区。
    /// 仍然是**线稿**（不贴照片），但轮廓、按键位置和数量按各机种真机走；
    /// 按键按钮由 KeySettingsForm 放在本控件上，引线连到线稿上的对应按键。
    /// </summary>
    internal sealed class ControllerDiagram : Panel
    {
        private enum Family
        {
            SimplePad, PlayStation, Xbox, Nintendo, N64, GameCube,
            MegaDrive, Saturn, Dreamcast, Handheld, HandheldDual, WiiU, Joystick
        }

        private Family _family = Family.SimplePad;
        private string _platformId = "";
        private const float DrawScaleX = 0.68f;
        private const float DrawScaleY = 0.90f;
        private const float DrawOffX = 0.16f;
        private const float DrawOffY = 0.03f;
        private readonly Dictionary<string, PointF> _anchors =
            new Dictionary<string, PointF>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Bitmap> SpriteCache =
            new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        private Bitmap _sprite;

        private static readonly Color Ink = Color.FromArgb(190, 52, 58, 68);
        private static readonly Color InkLight = Color.FromArgb(110, 52, 58, 68);
        private static readonly Color Paper = Color.FromArgb(252, 252, 254);

        public ControllerDiagram()
        {
            DoubleBuffered = true;
            BackColor = Color.Transparent;
            ResizeRedraw = true;
        }

        public string PlatformId { get { return _platformId; } }

        public void SetPlatform(string platformId)
        {
            _platformId = platformId ?? "";
            Build();
            _sprite = LoadSprite(_platformId);
            if (_sprite != null) ApplySpriteAnchors(_platformId);
            Invalidate();
        }

        /// <summary>
        /// 像素图是从真机正面照片生成的，按钮位置和矢量线稿不完全一样；
        /// 这里按每个机种的正面图重新标定锚点（0..1 = 图片坐标），引线才会指到真实按键。
        /// </summary>
        private void ApplySpriteAnchors(string platformId)
        {
            string id = (platformId ?? "").ToLowerInvariant();
            _anchors.Clear();
            switch (id)
            {
                case "ps": case "ps2": case "ps3":
                    A("up", .333f, .283f); A("down", .333f, .425f);
                    A("left", .286f, .354f); A("right", .381f, .354f);
                    A("x", .722f, .271f); A("b", .750f, .425f);
                    A("y", .686f, .396f); A("a", .794f, .333f);
                    A("l", .300f, .229f); A("r", .786f, .229f);
                    A("l2", .264f, .146f); A("r2", .833f, .146f);
                    A("l3", .444f, .500f); A("r3", .606f, .521f);
                    A("stickup", .444f, .440f); A("stickdown", .444f, .560f);
                    A("stickleft", .394f, .500f); A("stickright", .494f, .500f);
                    A("stick2up", .606f, .460f); A("stick2down", .606f, .580f);
                    A("stick2left", .556f, .521f); A("stick2right", .656f, .521f);
                    A("start", .556f, .417f); A("select", .506f, .417f);
                    break;
                case "xbox":
                    A("up", .236f, .340f); A("down", .236f, .450f);
                    A("left", .180f, .396f); A("right", .290f, .396f);
                    A("x", .569f, .271f); A("y", .625f, .208f);
                    A("a", .625f, .333f); A("b", .694f, .271f);
                    A("l", .570f, .167f); A("r", .694f, .167f);
                    A("l2", .167f, .146f); A("r2", .861f, .146f);
                    A("l3", .375f, .229f); A("r3", .764f, .354f);
                    A("start", .486f, .312f); A("select", .458f, .312f);
                    break;
                case "x360":
                    A("up", .417f, .417f); A("down", .417f, .500f);
                    A("left", .360f, .458f); A("right", .470f, .458f);
                    A("x", .694f, .292f); A("y", .750f, .250f);
                    A("a", .680f, .396f); A("b", .764f, .396f);
                    A("l", .222f, .125f); A("r", .833f, .125f);
                    A("l2", .167f, .083f); A("r2", .889f, .083f);
                    A("l3", .347f, .250f); A("r3", .597f, .458f);
                    A("start", .569f, .333f); A("select", .528f, .333f);
                    break;
                case "nes":
                    A("up", .236f, .300f); A("down", .236f, .410f);
                    A("left", .194f, .354f); A("right", .278f, .354f);
                    A("a", .667f, .604f); A("b", .778f, .583f);
                    A("start", .500f, .438f); A("select", .431f, .438f);
                    break;
                case "snes":
                    A("up", .194f, .310f); A("down", .194f, .440f);
                    A("left", .140f, .375f); A("right", .250f, .375f);
                    A("x", .708f, .375f); A("y", .653f, .479f);
                    A("a", .792f, .500f); A("b", .722f, .604f);
                    A("l", .060f, .125f); A("r", .940f, .125f);
                    A("start", .542f, .521f); A("select", .472f, .521f);
                    break;
                case "n64":
                    A("up", .319f, .200f); A("down", .319f, .300f);
                    A("left", .270f, .250f); A("right", .370f, .250f);
                    A("a", .653f, .292f); A("b", .722f, .312f);
                    A("mdz", .583f, .333f);
                    A("l", .194f, .146f); A("r", .861f, .146f);
                    A("start", .528f, .208f);
                    A("stickup", .458f, .360f); A("stickdown", .458f, .480f);
                    A("stickleft", .408f, .417f); A("stickright", .508f, .417f);
                    A("stick2up", .792f, .250f); A("stick2down", .792f, .375f);
                    A("stick2left", .750f, .333f); A("stick2right", .833f, .333f);
                    break;
                case "gc":
                    A("up", .389f, .480f); A("down", .389f, .600f);
                    A("left", .330f, .542f); A("right", .450f, .542f);
                    A("a", .597f, .542f); A("b", .528f, .438f);
                    A("x", .681f, .354f); A("y", .625f, .438f);
                    A("mdz", .750f, .354f);
                    A("l", .194f, .146f); A("r", .833f, .146f);
                    A("l3", .264f, .354f); A("r3", .653f, .562f);
                    A("start", .486f, .396f);
                    break;
                case "md": case "ss":
                    A("up", .22f, .42f); A("down", .22f, .57f);
                    A("left", .16f, .50f); A("right", .28f, .50f);
                    A("a", .63f, .56f); A("b", .71f, .56f); A("c", .79f, .56f);
                    A("mdx", .63f, .43f); A("mdy", .71f, .43f); A("mdz", .79f, .43f);
                    A("l", .18f, .30f); A("r", .82f, .30f);
                    A("start", .50f, .69f); A("mdmode", .50f, .78f);
                    break;
                case "dc":
                    A("up", .22f, .44f); A("down", .22f, .56f);
                    A("left", .16f, .50f); A("right", .28f, .50f);
                    A("x", .73f, .41f); A("y", .81f, .41f);
                    A("a", .81f, .50f); A("b", .73f, .50f);
                    A("l2", .18f, .25f); A("r2", .82f, .25f);
                    A("start", .50f, .31f);
                    A("stickup", .37f, .58f); A("stickdown", .37f, .70f);
                    A("stickleft", .32f, .64f); A("stickright", .42f, .64f);
                    break;
                case "wiiu":
                    A("up", .396f, .660f); A("down", .396f, .800f);
                    A("left", .330f, .734f); A("right", .450f, .734f);
                    A("x", .635f, .672f); A("y", .615f, .766f);
                    A("a", .688f, .766f); A("b", .656f, .844f);
                    A("l", .190f, .156f); A("r", .810f, .156f);
                    A("l2", .190f, .080f); A("r2", .810f, .080f);
                    A("l3", .260f, .328f); A("r3", .740f, .328f);
                    A("start", .560f, .516f); A("select", .490f, .516f);
                    break;
                case "gba":
                    A("up", .236f, .250f); A("down", .236f, .330f);
                    A("left", .180f, .292f); A("right", .290f, .292f);
                    A("a", .806f, .521f); A("b", .875f, .604f);
                    A("l", .170f, .150f); A("r", .890f, .150f);
                    A("start", .750f, .729f); A("select", .690f, .729f);
                    break;
                case "gb": case "gbc": case "ngp":
                    A("up", .38f, .62f); A("down", .38f, .74f);
                    A("left", .33f, .68f); A("right", .43f, .68f);
                    A("a", .70f, .62f); A("b", .76f, .70f);
                    A("start", .55f, .84f); A("select", .45f, .84f);
                    break;
                case "nds": case "3ds":
                    A("up", .19f, .72f); A("down", .19f, .84f);
                    A("left", .14f, .78f); A("right", .24f, .78f);
                    A("a", .86f, .72f); A("b", .79f, .81f);
                    A("x", .79f, .72f); A("y", .86f, .81f);
                    A("l", .16f, .56f); A("r", .84f, .56f);
                    A("start", .56f, .88f); A("select", .44f, .88f);
                    break;
                case "psp": case "psv":
                    A("up", .20f, .58f); A("down", .20f, .72f);
                    A("left", .15f, .65f); A("right", .25f, .65f);
                    A("x", .78f, .58f); A("y", .85f, .58f);
                    A("a", .85f, .68f); A("b", .78f, .68f);
                    A("l", .18f, .35f); A("r", .82f, .35f);
                    A("start", .56f, .78f); A("select", .44f, .78f);
                    A("stickup", .35f, .72f); A("stickdown", .35f, .82f);
                    A("stickleft", .30f, .77f); A("stickright", .40f, .77f);
                    A("stick2up", .64f, .72f); A("stick2down", .64f, .82f);
                    A("stick2left", .59f, .77f); A("stick2right", .69f, .77f);
                    break;
                case "gg": case "sms":
                    A("up", .22f, .50f); A("down", .22f, .64f);
                    A("left", .16f, .57f); A("right", .28f, .57f);
                    A("a", .72f, .48f); A("b", .80f, .58f);
                    A("start", .54f, .70f); A("select", .46f, .70f);
                    break;
                case "pce":
                    A("up", .22f, .48f); A("down", .22f, .60f);
                    A("left", .16f, .54f); A("right", .28f, .54f);
                    A("a", .70f, .49f); A("b", .78f, .57f);
                    A("start", .54f, .66f); A("select", .46f, .66f);
                    break;
                case "neogeo":
                    A("up", .38f, .36f); A("down", .38f, .50f);
                    A("left", .31f, .43f); A("right", .45f, .43f);
                    A("a", .70f, .50f); A("b", .78f, .44f);
                    A("x", .86f, .50f); A("y", .78f, .58f);
                    A("start", .53f, .78f); A("select", .47f, .78f);
                    break;
                case "msx": case "x68000":
                    A("up", .50f, .20f); A("down", .50f, .42f);
                    A("left", .40f, .31f); A("right", .60f, .31f);
                    A("a", .688f, .781f); A("b", .292f, .781f);
                    break;
            }
        }

        public PointF Anchor(string action)
        {
            PointF p;
            if (_anchors.TryGetValue(action ?? "", out p)) return p;
            return new PointF(0.5f, 0.5f);
        }

        public bool HasAnchor(string action)
        {
            return _anchors.ContainsKey(action ?? "");
        }

        private static string SpriteId(string platformId)
        {
            string id = (platformId ?? "").ToLowerInvariant();
            if (id == "ps") return "ps1";
            if (id == "ws") return "";
            /* PCE 用 6 键 Avenue Pad 6 的线稿：仓库里的 pce.png 是标准 2 键手柄，
               按上去没有 III~VI 的按钮位（2026-12-13）。 */
            if (id == "pce") return "";
            return id;
        }

        private static Bitmap LoadSprite(string platformId)
        {
            string id = SpriteId(platformId);
            if (string.IsNullOrEmpty(id)) return null;
            Bitmap cached;
            if (SpriteCache.TryGetValue(id, out cached)) return cached;
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                    "assets", "controllers", id + ".png");
                if (!File.Exists(path)) return null;
                using (Image img = Image.FromFile(path))
                {
                    Bitmap bmp = new Bitmap(img);
                    SpriteCache[id] = bmp;
                    return bmp;
                }
            }
            catch { return null; }
        }

        /// <summary>把精灵按比例放进目标矩形（不裁切）。</summary>
        private static RectangleF FitRect(Bitmap bmp, RectangleF box)
        {
            float sx = box.Width / bmp.Width;
            float sy = box.Height / bmp.Height;
            float s = Math.Min(sx, sy);
            float w = bmp.Width * s, h = bmp.Height * s;
            return new RectangleF(box.X + (box.Width - w) / 2f, box.Y + (box.Height - h) / 2f, w, h);
        }

        private void A(string action, float x, float y)
        {
            _anchors[action] = new PointF(x, y);
        }

        private void Build()
        {
            _anchors.Clear();
            string id = (_platformId ?? "").ToLowerInvariant();
            switch (id)
            {
                case "ps": case "ps2": case "ps3":
                    _family = Family.PlayStation; BuildPlayStation(); break;
                case "psv":
                    _family = Family.Handheld; BuildHandheld(true, false, true); break;
                case "psp":
                    _family = Family.Handheld; BuildHandheld(true, false, false); break;
                case "xbox": case "x360":
                    _family = Family.Xbox; BuildXbox(); break;
                case "snes":
                    _family = Family.Nintendo; BuildSnes(); break;
                case "n64":
                    _family = Family.N64; BuildN64(); break;
                case "gc":
                    _family = Family.GameCube; BuildGameCube(); break;
                case "md":
                    _family = Family.MegaDrive; BuildMegaDrive(); break;
                case "ss":
                    _family = Family.Saturn; BuildSaturn(); break;
                case "dc":
                    _family = Family.Dreamcast; BuildDreamcast(); break;
                case "wiiu":
                    _family = Family.WiiU; BuildWiiU(); break;
                case "gb": case "gbc":
                    _family = Family.Handheld; BuildHandheld(false, false, false); break;
                case "gba":
                    _family = Family.Handheld; BuildHandheld(false, false, false); break;
                case "nds": case "3ds":
                    _family = Family.HandheldDual; BuildHandheld(id == "3ds", true, false); break;
                case "gg": case "ngp":
                    _family = Family.Handheld; BuildHandheld(false, false, false); break;
                case "neogeo":
                    _family = Family.Joystick; BuildNeoGeo(); break;
                case "msx": case "x68000":
                    _family = Family.Joystick; BuildJoystick(); break;
                case "pce":
                    _family = Family.SimplePad; BuildPce6(); break;
                default:
                    _family = Family.SimplePad; BuildSimplePad(); break;
            }
        }

        // ---------------------------------------------------------------- 锚点

        private void BuildSimplePad()
        {
            A("up", 0.22f, 0.42f); A("down", 0.22f, 0.58f);
            A("left", 0.16f, 0.50f); A("right", 0.28f, 0.50f);
            A("a", 0.74f, 0.48f); A("b", 0.82f, 0.56f);
            A("start", 0.53f, 0.68f); A("select", 0.47f, 0.68f);
        }

        /// <summary>
        /// PCE Avenue Pad 6：底排从左到右 III、II、I（真机是 I/II/III 从右往左排），
        /// 上排从左到右 IV、V、VI；Select / Run 在中间下方。
        /// </summary>
        private void BuildPce6()
        {
            A("up", 0.24f, 0.42f); A("down", 0.24f, 0.58f);
            A("left", 0.18f, 0.50f); A("right", 0.30f, 0.50f);
            A("a", 0.80f, 0.57f);   // I（右下）
            A("b", 0.72f, 0.57f);   // II
            A("y", 0.64f, 0.57f);   // III（左下）
            A("x", 0.64f, 0.43f);   // IV
            A("l", 0.72f, 0.43f);   // V
            A("r", 0.80f, 0.43f);   // VI
            A("select", 0.46f, 0.70f);
            A("start", 0.54f, 0.70f);
        }

        private void BuildPlayStation()
        {
            A("up", 0.22f, 0.40f); A("down", 0.22f, 0.52f);
            A("left", 0.17f, 0.46f); A("right", 0.27f, 0.46f);
            A("x", 0.78f, 0.35f);   // △
            A("b", 0.78f, 0.45f);   // ×
            A("y", 0.73f, 0.40f);   // □
            A("a", 0.83f, 0.40f);   // ○
            A("l", 0.22f, 0.24f); A("r", 0.78f, 0.24f);
            A("l2", 0.20f, 0.14f); A("r2", 0.80f, 0.14f);
            A("l3", 0.37f, 0.66f); A("r3", 0.63f, 0.66f);
            A("stickup", 0.37f, 0.61f); A("stickdown", 0.37f, 0.71f);
            A("stickleft", 0.32f, 0.66f); A("stickright", 0.42f, 0.66f);
            A("stick2up", 0.63f, 0.61f); A("stick2down", 0.63f, 0.71f);
            A("stick2left", 0.58f, 0.66f); A("stick2right", 0.68f, 0.66f);
            A("start", 0.54f, 0.54f); A("select", 0.46f, 0.54f);
        }

        private void BuildXbox()
        {
            A("up", 0.22f, 0.48f); A("down", 0.22f, 0.60f);
            A("left", 0.17f, 0.54f); A("right", 0.27f, 0.54f);
            A("x", 0.78f, 0.35f); A("y", 0.73f, 0.40f);
            A("a", 0.78f, 0.45f); A("b", 0.83f, 0.40f);
            if (string.Equals(_platformId, "xbox", StringComparison.OrdinalIgnoreCase))
            {
                /* 初代 Xbox：White/Black 是面键，不是肩键 */
                A("l", 0.66f, 0.28f); A("r", 0.87f, 0.28f);
            }
            else
            {
                A("l", 0.22f, 0.24f); A("r", 0.78f, 0.24f);
            }
            A("l2", 0.20f, 0.14f); A("r2", 0.80f, 0.14f);
            A("l3", 0.31f, 0.42f); A("r3", 0.63f, 0.64f);
            A("stickup", 0.31f, 0.37f); A("stickdown", 0.31f, 0.47f);
            A("stickleft", 0.26f, 0.42f); A("stickright", 0.36f, 0.42f);
            A("stick2up", 0.63f, 0.59f); A("stick2down", 0.63f, 0.69f);
            A("stick2left", 0.58f, 0.64f); A("stick2right", 0.68f, 0.64f);
            A("start", 0.54f, 0.53f); A("select", 0.46f, 0.53f);
        }

        private void BuildSnes()
        {
            A("up", 0.22f, 0.40f); A("down", 0.22f, 0.56f);
            A("left", 0.16f, 0.48f); A("right", 0.28f, 0.48f);
            A("x", 0.78f, 0.36f); A("y", 0.73f, 0.42f);
            A("a", 0.83f, 0.42f); A("b", 0.78f, 0.48f);
            A("l", 0.18f, 0.28f); A("r", 0.82f, 0.28f);
            A("start", 0.54f, 0.64f); A("select", 0.46f, 0.64f);
        }

        private void BuildN64()
        {
            A("up", 0.22f, 0.34f); A("down", 0.22f, 0.48f);
            A("left", 0.16f, 0.41f); A("right", 0.28f, 0.41f);
            A("a", 0.80f, 0.40f); A("b", 0.72f, 0.52f);
            A("mdz", 0.50f, 0.56f);
            A("l", 0.20f, 0.22f); A("r", 0.80f, 0.22f);
            A("start", 0.50f, 0.38f);
            A("stickup", 0.50f, 0.63f); A("stickdown", 0.50f, 0.75f);
            A("stickleft", 0.45f, 0.69f); A("stickright", 0.55f, 0.69f);
            A("stick2up", 0.86f, 0.53f); A("stick2down", 0.86f, 0.65f);
            A("stick2left", 0.81f, 0.59f); A("stick2right", 0.91f, 0.59f);
        }

        private void BuildGameCube()
        {
            A("up", 0.22f, 0.40f); A("down", 0.22f, 0.56f);
            A("left", 0.16f, 0.48f); A("right", 0.28f, 0.48f);
            A("a", 0.79f, 0.45f); A("b", 0.67f, 0.55f);
            A("x", 0.86f, 0.34f); A("y", 0.70f, 0.34f);
            A("mdz", 0.58f, 0.24f);
            A("l", 0.18f, 0.22f); A("r", 0.82f, 0.22f);
            A("l3", 0.36f, 0.66f); A("r3", 0.64f, 0.66f);
            A("start", 0.50f, 0.52f);
            A("stickup", 0.36f, 0.61f); A("stickdown", 0.36f, 0.71f);
            A("stickleft", 0.31f, 0.66f); A("stickright", 0.41f, 0.66f);
            A("stick2up", 0.64f, 0.61f); A("stick2down", 0.64f, 0.71f);
            A("stick2left", 0.59f, 0.66f); A("stick2right", 0.69f, 0.66f);
        }

        private void BuildMegaDrive()
        {
            A("up", 0.22f, 0.40f); A("down", 0.22f, 0.56f);
            A("left", 0.16f, 0.48f); A("right", 0.28f, 0.48f);
            A("a", 0.63f, 0.56f); A("b", 0.71f, 0.56f); A("c", 0.79f, 0.56f);
            A("mdx", 0.63f, 0.43f); A("mdy", 0.71f, 0.43f); A("mdz", 0.79f, 0.43f);
            A("start", 0.50f, 0.67f); A("mdmode", 0.50f, 0.76f);
        }

        private void BuildSaturn()
        {
            A("up", 0.22f, 0.40f); A("down", 0.22f, 0.56f);
            A("left", 0.16f, 0.48f); A("right", 0.28f, 0.48f);
            A("a", 0.63f, 0.56f); A("b", 0.71f, 0.56f); A("c", 0.79f, 0.56f);
            A("x", 0.63f, 0.43f); A("y", 0.71f, 0.43f); A("mdz", 0.79f, 0.43f);
            A("l", 0.18f, 0.28f); A("r", 0.82f, 0.28f);
            A("start", 0.50f, 0.68f);
        }

        private void BuildDreamcast()
        {
            A("up", 0.22f, 0.42f); A("down", 0.22f, 0.56f);
            A("left", 0.16f, 0.49f); A("right", 0.28f, 0.49f);
            A("x", 0.73f, 0.40f); A("y", 0.81f, 0.40f);
            A("a", 0.81f, 0.49f); A("b", 0.73f, 0.49f);
            A("l2", 0.18f, 0.24f); A("r2", 0.82f, 0.24f);
            A("start", 0.50f, 0.30f);
            A("stickup", 0.37f, 0.58f); A("stickdown", 0.37f, 0.68f);
            A("stickleft", 0.32f, 0.63f); A("stickright", 0.42f, 0.63f);
        }

        private void BuildWiiU()
        {
            A("up", 0.24f, 0.54f); A("down", 0.24f, 0.66f);
            A("left", 0.19f, 0.60f); A("right", 0.29f, 0.60f);
            A("x", 0.78f, 0.48f); A("y", 0.72f, 0.53f);
            A("a", 0.78f, 0.58f); A("b", 0.84f, 0.53f);
            A("l", 0.22f, 0.28f); A("r", 0.78f, 0.28f);
            A("l2", 0.22f, 0.20f); A("r2", 0.78f, 0.20f);
            A("l3", 0.36f, 0.71f); A("r3", 0.64f, 0.71f);
            A("start", 0.54f, 0.70f); A("select", 0.46f, 0.70f);
            A("stickup", 0.36f, 0.66f); A("stickdown", 0.36f, 0.76f);
            A("stickleft", 0.31f, 0.71f); A("stickright", 0.41f, 0.71f);
            A("stick2up", 0.64f, 0.66f); A("stick2down", 0.64f, 0.76f);
            A("stick2left", 0.59f, 0.71f); A("stick2right", 0.69f, 0.71f);
        }

        private void BuildNeoGeo()
        {
            A("up", 0.36f, 0.36f); A("down", 0.36f, 0.52f);
            A("left", 0.29f, 0.44f); A("right", 0.43f, 0.44f);
            A("a", 0.70f, 0.50f); A("b", 0.78f, 0.44f);
            A("x", 0.86f, 0.50f); A("y", 0.78f, 0.58f);
            A("start", 0.53f, 0.78f); A("select", 0.47f, 0.78f);
        }

        private void BuildJoystick()
        {
            A("up", 0.36f, 0.34f); A("down", 0.36f, 0.54f);
            A("left", 0.28f, 0.44f); A("right", 0.44f, 0.44f);
            A("a", 0.70f, 0.48f); A("b", 0.78f, 0.58f);
        }

        /// <summary>掌机：vertical/horizontal/dual 三种机身；analog=true 画摇杆。</summary>
        private void BuildHandheld(bool analog, bool dual, bool psvStyle)
        {
            string id = (_platformId ?? "").ToLowerInvariant();
            bool vertical = id == "gb" || id == "gbc" || id == "ngp";
            bool wide = id == "psp" || id == "psv" || id == "gg" || id == "gba";
            if (dual)
            {
                A("up", 0.19f, 0.72f); A("down", 0.19f, 0.84f);
                A("left", 0.14f, 0.78f); A("right", 0.24f, 0.78f);
                A("x", 0.79f, 0.72f); A("y", 0.86f, 0.72f);
                A("a", 0.86f, 0.81f); A("b", 0.79f, 0.81f);
                A("l", 0.16f, 0.56f); A("r", 0.84f, 0.56f);
                A("start", 0.56f, 0.88f); A("select", 0.44f, 0.88f);
                if (analog)
                {
                    A("stickup", 0.36f, 0.78f); A("stickdown", 0.36f, 0.88f);
                    A("stickleft", 0.31f, 0.83f); A("stickright", 0.41f, 0.83f);
                    A("l3", 0.36f, 0.83f); A("r3", 0.64f, 0.83f);
                }
                return;
            }
            if (vertical)
            {
                A("up", 0.38f, 0.62f); A("down", 0.38f, 0.74f);
                A("left", 0.33f, 0.68f); A("right", 0.43f, 0.68f);
                A("a", 0.66f, 0.62f); A("b", 0.72f, 0.70f);
                A("start", 0.55f, 0.84f); A("select", 0.45f, 0.84f);
                A("l", 0.32f, 0.34f); A("r", 0.68f, 0.34f);
                return;
            }
            if (wide)
            {
                A("up", 0.20f, 0.58f); A("down", 0.20f, 0.72f);
                A("left", 0.15f, 0.65f); A("right", 0.25f, 0.65f);
                A("x", 0.78f, 0.58f); A("y", 0.85f, 0.58f);
                A("a", 0.85f, 0.68f); A("b", 0.78f, 0.68f);
                A("l", 0.18f, 0.35f); A("r", 0.82f, 0.35f);
                A("start", 0.56f, 0.78f); A("select", 0.44f, 0.78f);
                if (analog)
                {
                    A("stickup", 0.35f, 0.72f); A("stickdown", 0.35f, 0.82f);
                    A("stickleft", 0.30f, 0.77f); A("stickright", 0.40f, 0.77f);
                    A("l3", 0.35f, 0.77f);
                }
                return;
            }
            /* GBA 横版 */
            A("up", 0.22f, 0.62f); A("down", 0.22f, 0.76f);
            A("left", 0.17f, 0.69f); A("right", 0.27f, 0.69f);
            A("x", 0.78f, 0.62f); A("y", 0.85f, 0.62f);
            A("a", 0.85f, 0.72f); A("b", 0.78f, 0.72f);
            A("l", 0.18f, 0.38f); A("r", 0.82f, 0.38f);
            A("start", 0.55f, 0.82f); A("select", 0.45f, 0.82f);
        }

        // ---------------------------------------------------------------- 绘制入口

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            int w = Width, h = Height;
            if (w < 80 || h < 80) return;
            using (Pen pen = new Pen(Ink, Math.Max(1.4f, w / 440f)))
            using (Pen thin = new Pen(InkLight, 1f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                if (_sprite != null)
                {
                    RectangleF box = new RectangleF(DrawOffX * w, DrawOffY * h, DrawScaleX * w, DrawScaleY * h);
                    RectangleF dest = FitRect(_sprite, box);
                    InterpolationMode oldInterp = g.InterpolationMode;
                    PixelOffsetMode oldPixel = g.PixelOffsetMode;
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(_sprite, dest);
                    g.InterpolationMode = oldInterp;
                    g.PixelOffsetMode = oldPixel;
                }
                else
                {
                    GraphicsState state = g.Save();
                    g.TranslateTransform(w * DrawOffX, h * DrawOffY);
                    g.ScaleTransform(DrawScaleX, DrawScaleY);
                    DrawArt(g, pen, thin, w, h);
                    DrawSymbols(g, pen, w, h);
                    g.Restore(state);
                }
                DrawLeaders(g, thin, w, h);
            }
        }

        private void DrawArt(Graphics g, Pen pen, Pen thin, int w, int h)
        {
            switch (_family)
            {
                case Family.PlayStation: DrawPlayStation(g, pen, thin, w, h); break;
                case Family.Xbox: DrawXbox(g, pen, thin, w, h); break;
                case Family.Nintendo: DrawSnes(g, pen, thin, w, h); break;
                case Family.N64: DrawN64(g, pen, thin, w, h); break;
                case Family.GameCube: DrawGameCube(g, pen, thin, w, h); break;
                case Family.MegaDrive: DrawMegaDrive(g, pen, thin, w, h); break;
                case Family.Saturn: DrawSaturn(g, pen, thin, w, h); break;
                case Family.Dreamcast: DrawDreamcast(g, pen, thin, w, h); break;
                case Family.WiiU: DrawWiiU(g, pen, thin, w, h); break;
                case Family.Joystick: DrawJoystick(g, pen, thin, w, h); break;
                case Family.Handheld:
                case Family.HandheldDual:
                    DrawHandheld(g, pen, thin, w, h); break;
                default: DrawSimplePad(g, pen, thin, w, h); break;
            }
        }

        // ---------------------------------------------------------------- 各机种

        private void DrawPlayStation(Graphics g, Pen pen, Pen thin, int w, int h)
        {
            using (GraphicsPath body = new GraphicsPath())
            {
                body.StartFigure();
                float[][] p =
                {
                    new[]{.50f,.27f, .60f,.23f, .72f,.23f, .79f,.28f},
                    new[]{.79f,.28f, .85f,.32f, .86f,.42f, .84f,.52f},
                    new[]{.84f,.52f, .82f,.64f, .80f,.78f, .73f,.85f},
                    new[]{.73f,.85f, .68f,.90f, .61f,.87f, .59f,.79f},
                    new[]{.59f,.79f, .57f,.71f, .55f,.67f, .50f,.67f},
                    new[]{.50f,.67f, .45f,.67f, .43f,.71f, .41f,.79f},
                    new[]{.41f,.79f, .39f,.87f, .32f,.90f, .27f,.85f},
                    new[]{.27f,.85f, .20f,.78f, .18f,.64f, .16f,.52f},
                    new[]{.16f,.52f, .14f,.42f, .15f,.32f, .21f,.28f},
                    new[]{.21f,.28f, .28f,.23f, .40f,.23f, .50f,.27f},
                };
                AddBeziers(body, p, w, h);
                body.CloseFigure();
                FillAndDraw(g, body, pen);
            }
            DrawShoulderPair(g, pen, .22f, .22f, .78f, .22f, .20f, .14f, .80f, .14f, w, h);
            DrawCross(g, pen, .22f, .46f, .058f, w, h);
            DrawFaceDiamond(g, pen, .78f, .40f, .052f, w, h);
            DrawStick(g, pen, .37f, .68f, .058f, w, h);
            DrawStick(g, pen, .63f, .68f, .058f, w, h);
            DrawPill(g, pen, .46f, .55f, .035f, w, h);
            DrawPill(g, pen, .54f, .55f, .035f, w, h);
            if (string.Equals(_platformId, "ps3", StringComparison.OrdinalIgnoreCase))
            {
                DrawCircle(g, pen, .50f, .60f, .020f, w, h);
                DrawTextAt(g, "PS", .50f, .60f, 6f, w, h);
            }
            else
            {
                DrawPill(g, pen, .50f, .60f, .050f, w, h);
                DrawTextAt(g, "ANALOG", .50f, .60f, 4.5f, w, h);
            }
            g.DrawLine(thin, w * .46f, h * .62f, w * .54f, h * .62f);
        }

        private void DrawXbox(Graphics g, Pen pen, Pen thin, int w, int h)
        {
            using (GraphicsPath body = new GraphicsPath())
            {
                body.StartFigure();
                float[][] p =
                {
                    new[]{.50f,.25f, .60f,.21f, .72f,.22f, .79f,.27f},
                    new[]{.79f,.27f, .86f,.31f, .87f,.43f, .84f,.53f},
                    new[]{.84f,.53f, .82f,.65f, .79f,.79f, .72f,.86f},
                    new[]{.72f,.86f, .67f,.91f, .61f,.87f, .59f,.79f},
                    new[]{.59f,.79f, .57f,.71f, .55f,.67f, .50f,.67f},
                    new[]{.50f,.67f, .45f,.67f, .43f,.71f, .41f,.79f},
                    new[]{.41f,.79f, .39f,.87f, .33f,.91f, .28f,.86f},
                    new[]{.28f,.86f, .21f,.79f, .18f,.65f, .16f,.53f},
                    new[]{.16f,.53f, .13f,.43f, .14f,.31f, .21f,.27f},
                    new[]{.21f,.27f, .28f,.22f, .40f,.21f, .50f,.25f},
                };
                AddBeziers(body, p, w, h);
                body.CloseFigure();
                FillAndDraw(g, body, pen);
            }
            if (string.Equals(_platformId, "xbox", StringComparison.OrdinalIgnoreCase))
            {
                DrawRoundRectAt(g, pen, .20f, .13f, .18f, .05f, w, h);
                DrawRoundRectAt(g, pen, .80f, .13f, .18f, .05f, w, h);
            }
            else
            {
                DrawShoulderPair(g, pen, .22f, .22f, .78f, .22f, .20f, .14f, .80f, .14f, w, h);
            }
            if (string.Equals(_platformId, "xbox", StringComparison.OrdinalIgnoreCase))
            {
                /* 初代 Xbox 的 White/Black 在面键上方，肩部只有扳机 */
                DrawCircle(g, pen, .66f, .28f, .022f, w, h);
                DrawCircle(g, pen, .87f, .28f, .022f, w, h);
                DrawTextAt(g, "W", .66f, .28f, 4.5f, w, h);
                DrawTextAt(g, "B", .87f, .28f, 4.5f, w, h);
                DrawCircle(g, pen, .50f, .30f, .020f, w, h);
                DrawTextAt(g, "X", .50f, .30f, 5f, w, h);
            }
            else
            {
                DrawCircle(g, pen, .50f, .29f, .022f, w, h);
                DrawTextAt(g, "X", .50f, .29f, 5f, w, h);
            }
            DrawCross(g, pen, .22f, .54f, .052f, w, h);
            DrawStick(g, pen, .31f, .42f, .050f, w, h);
            DrawFaceDiamond(g, pen, .78f, .40f, .050f, w, h);
            DrawStick(g, pen, .63f, .66f, .050f, w, h);
            DrawPill(g, pen, .46f, .54f, .034f, w, h);
            DrawPill(g, pen, .54f, .54f, .034f, w, h);
        }

        private void DrawSnes(Graphics g, Pen pen, Pen thin, int w, int h)
        {
            using (GraphicsPath body = new GraphicsPath())
            {
                AddRound(body, new RectangleF(.18f * w, .28f * h, .64f * w, .40f * h), .09f * w);
                FillAndDraw(g, body, pen);
            }
            DrawShoulderCaps(g, pen, .22f, .30f, .78f, .30f, w, h);
            DrawCross(g, pen, .22f, .48f, .058f, w, h);
            DrawFaceDiamond(g, pen, .78f, .42f, .050f, w, h);
            DrawPill(g, pen, .46f, .64f, .035f, w, h);
            DrawPill(g, pen, .54f, .64f, .035f, w, h);
            g.DrawLine(thin, w * .30f, h * .58f, w * .70f, h * .58f);
        }

        private void DrawN64(Graphics g, Pen pen, Pen thin, int w, int h)
        {
            using (GraphicsPath body = new GraphicsPath())
            {
                body.StartFigure();
                float[][] p =
                {
                    new[]{.34f,.20f, .20f,.20f, .12f,.34f, .15f,.48f},
                    new[]{.15f,.48f, .17f,.60f, .20f,.76f, .27f,.85f},
                    new[]{.27f,.85f, .32f,.91f, .41f,.90f, .45f,.82f},
                    new[]{.45f,.82f, .47f,.76f, .47f,.68f, .50f,.64f},
                    new[]{.50f,.64f, .53f,.68f, .53f,.76f, .55f,.82f},
                    new[]{.55f,.82f, .59f,.90f, .68f,.91f, .73f,.85f},
                    new[]{.73f,.85f, .80f,.76f, .83f,.60f, .85f,.48f},
                    new[]{.85f,.48f, .88f,.34f, .80f,.20f, .66f,.20f},
                    new[]{.66f,.20f, .58f,.20f, .53f,.25f, .50f,.28f},
                    new[]{.50f,.28f, .47f,.25f, .42f,.20f, .34f,.20f},
                };
                AddBeziers(body, p, w, h);
                body.CloseFigure();
                FillAndDraw(g, body, pen);
            }
            using (GraphicsPath center = new GraphicsPath())
            {
                AddRound(center, new RectangleF(.41f * w, .56f * h, .18f * w, .36f * h), .055f * w);
                FillAndDraw(g, center, pen);
            }
            DrawShoulderPair(g, pen, .22f, .20f, .78f, .20f, .20f, .12f, .80f, .12f, w, h);
            DrawCross(g, pen, .22f, .41f, .052f, w, h);
            DrawStick(g, pen, .50f, .70f, .055f, w, h);
            DrawCircle(g, pen, .80f, .40f, .035f, w, h);
            DrawCircle(g, pen, .72f, .52f, .030f, w, h);
            DrawButtonCluster(g, pen, .86f, .59f, w, h);
            DrawPill(g, pen, .50f, .38f, .040f, w, h);
            g.DrawRectangle(pen, w * .455f, h * .555f, w * .09f, h * .035f);
        }

        private void DrawGameCube(Graphics g, Pen pen, Pen thin, int w, int h)
        {
            using (GraphicsPath body = new GraphicsPath())
            {
                body.StartFigure();
                float[][] p =
                {
                    new[]{.50f,.22f, .62f,.18f, .76f,.21f, .81f,.27f},
                    new[]{.81f,.27f, .87f,.34f, .86f,.50f, .82f,.60f},
                    new[]{.82f,.60f, .80f,.72f, .75f,.82f, .68f,.86f},
                    new[]{.68f,.86f, .62f,.89f, .57f,.82f, .56f,.73f},
                    new[]{.56f,.73f, .55f,.66f, .54f,.62f, .50f,.60f},
                    new[]{.50f,.60f, .46f,.62f, .45f,.66f, .44f,.73f},
                    new[]{.44f,.73f, .43f,.82f, .38f,.89f, .32f,.86f},
                    new[]{.32f,.86f, .25f,.82f, .20f,.72f, .18f,.60f},
                    new[]{.18f,.60f, .14f,.50f, .13f,.34f, .19f,.27f},
                    new[]{.19f,.27f, .24f,.21f, .38f,.18f, .50f,.22f},
                };
                AddBeziers(body, p, w, h);
                body.CloseFigure();
                FillAndDraw(g, body, pen);
            }
            DrawShoulderPair(g, pen, .22f, .22f, .78f, .22f, .20f, .14f, .80f, .14f, w, h);
            DrawCross(g, pen, .22f, .48f, .055f, w, h);
            DrawCircle(g, pen, .79f, .45f, .052f, w, h);
            DrawCircle(g, pen, .67f, .55f, .032f, w, h);
            DrawCircle(g, pen, .86f, .34f, .030f, w, h);
            DrawCircle(g, pen, .70f, .34f, .030f, w, h);
            g.DrawRectangle(pen, w * .555f, h * .235f, w * .05f, h * .03f);
            DrawStick(g, pen, .36f, .66f, .058f, w, h);
            DrawStick(g, pen, .64f, .66f, .045f, w, h);
            DrawPill(g, pen, .50f, .52f, .035f, w, h);
        }

        private void DrawMegaDrive(Graphics g, Pen pen, Pen thin, int w, int h)
        {
            using (GraphicsPath body = new GraphicsPath())
            {
                AddRound(body, new RectangleF(.17f * w, .33f * h, .66f * w, .40f * h), .07f * w);
                FillAndDraw(g, body, pen);
            }
            DrawCross(g, pen, .22f, .48f, .060f, w, h);
            DrawSixButtons(g, pen, .63f, .56f, .71f, .56f, .79f, .56f,
                .63f, .43f, .71f, .43f, .79f, .43f, w, h);
            DrawPill(g, pen, .50f, .68f, .038f, w, h);
            DrawPill(g, pen, .50f, .77f, .030f, w, h);
            g.DrawLine(thin, w * .14f, h * .40f, w * .14f, h * .62f);
        }

        private void DrawSaturn(Graphics g, Pen pen, Pen thin, int w, int h)
        {
            using (GraphicsPath body = new GraphicsPath())
            {
                AddRound(body, new RectangleF(.13f * w, .29f * h, .74f * w, .46f * h), .08f * w);
                FillAndDraw(g, body, pen);
            }
            DrawShoulderCaps(g, pen, .20f, .30f, .80f, .30f, w, h);
            DrawCross(g, pen, .21f, .49f, .062f, w, h);
            DrawSixButtons(g, pen, .63f, .56f, .71f, .56f, .79f, .56f,
                .63f, .43f, .71f, .43f, .79f, .43f, w, h);
            DrawPill(g, pen, .50f, .70f, .040f, w, h);
            g.DrawLine(thin, w * .13f, h * .40f, w * .13f, h * .66f);
        }

        private void DrawDreamcast(Graphics g, Pen pen, Pen thin, int w, int h)
        {
            using (GraphicsPath body = new GraphicsPath())
            {
                body.AddEllipse(.14f * w, .28f * h, .72f * w, .46f * h);
                FillAndDraw(g, body, pen);
            }
            g.DrawRectangle(pen, w * .42f, h * .32f, w * .16f, h * .14f);
            g.DrawLine(thin, w * .44f, h * .36f, w * .56f, h * .36f);
            g.DrawLine(thin, w * .44f, h * .40f, w * .56f, h * .40f);
            DrawCross(g, pen, .22f, .49f, .058f, w, h);
            DrawStick(g, pen, .37f, .63f, .055f, w, h);
            DrawFaceDiamond(g, pen, .78f, .45f, .050f, w, h);
            DrawShoulderCaps(g, pen, .18f, .27f, .82f, .27f, w, h);
            DrawPill(g, pen, .50f, .30f, .040f, w, h);
        }

        private void DrawWiiU(Graphics g, Pen pen, Pen thin, int w, int h)
        {
            using (GraphicsPath body = new GraphicsPath())
            {
                AddRound(body, new RectangleF(.18f * w, .22f * h, .64f * w, .54f * h), .10f * w);
                FillAndDraw(g, body, pen);
            }
            g.DrawRectangle(pen, w * .31f, h * .26f, w * .38f, h * .26f);
            g.DrawLine(thin, w * .32f, h * .28f, w * .68f, h * .28f);
            DrawCross(g, pen, .24f, .60f, .050f, w, h);
            DrawFaceDiamond(g, pen, .78f, .53f, .048f, w, h);
            DrawStick(g, pen, .36f, .71f, .048f, w, h);
            DrawStick(g, pen, .64f, .71f, .048f, w, h);
            DrawShoulderPair(g, pen, .22f, .28f, .78f, .28f, .22f, .20f, .78f, .20f, w, h);
            DrawPill(g, pen, .46f, .70f, .032f, w, h);
            DrawPill(g, pen, .54f, .70f, .032f, w, h);
        }

        private void DrawSimplePad(Graphics g, Pen pen, Pen thin, int w, int h)
        {
            string id = (_platformId ?? "").ToLowerInvariant();
            if (id == "nes") { DrawNesPad(g, pen, thin, w, h); return; }
            if (id == "pce") { DrawPcePad(g, pen, thin, w, h); return; }
            if (id == "sms") { DrawSmsPad(g, pen, thin, w, h); return; }
            using (GraphicsPath body = new GraphicsPath())
            {
                AddRound(body, new RectangleF(.16f * w, .32f * h, .68f * w, .40f * h), .07f * w);
                FillAndDraw(g, body, pen);
            }
            DrawCross(g, pen, .22f, .50f, .060f, w, h);
            DrawCircle(g, pen, .74f, .49f, .035f, w, h);
            DrawCircle(g, pen, .82f, .57f, .035f, w, h);
            DrawPill(g, pen, .46f, .68f, .034f, w, h);
            DrawPill(g, pen, .54f, .68f, .034f, w, h);
            g.DrawLine(thin, w * .30f, h * .40f, w * .70f, h * .40f);
        }

        private void DrawNesPad(Graphics g, Pen pen, Pen thin, int w, int h)
        {
            using (GraphicsPath body = new GraphicsPath())
            {
                AddRound(body, new RectangleF(.12f * w, .34f * h, .76f * w, .40f * h), .035f * w);
                FillAndDraw(g, body, pen);
            }
            g.DrawRectangle(thin, w * .15f, h * .38f, w * .70f, h * .32f);
            DrawCross(g, pen, .23f, .52f, .062f, w, h);
            DrawCircle(g, pen, .74f, .50f, .040f, w, h);
            DrawCircle(g, pen, .84f, .58f, .040f, w, h);
            DrawTextAt(g, "A", .74f, .50f, 6f, w, h);
            DrawTextAt(g, "B", .84f, .58f, 6f, w, h);
            DrawPill(g, pen, .46f, .66f, .032f, w, h);
            DrawPill(g, pen, .54f, .66f, .032f, w, h);
            for (int i = 0; i < 5; i++)
                g.DrawLine(thin, w * (.42f + i * .04f), h * .71f, w * (.42f + i * .04f), h * .73f);
        }

        private void DrawPcePad(Graphics g, Pen pen, Pen thin, int w, int h)
        {
            using (GraphicsPath body = new GraphicsPath())
            {
                AddRound(body, new RectangleF(.14f * w, .34f * h, .72f * w, .38f * h), .08f * w);
                FillAndDraw(g, body, pen);
            }
            DrawCross(g, pen, .24f, .50f, .056f, w, h);
            /* 底排 III / II / I，上排 IV / V / VI（Avenue Pad 6 真机排列）。 */
            DrawSixButtons(g, pen,
                .64f, .57f, .72f, .57f, .80f, .57f,
                .64f, .43f, .72f, .43f, .80f, .43f, w, h);
            DrawTextAt(g, "III", .64f, .57f, 5f, w, h);
            DrawTextAt(g, "II", .72f, .57f, 5f, w, h);
            DrawTextAt(g, "I", .80f, .57f, 5f, w, h);
            DrawTextAt(g, "IV", .64f, .43f, 5f, w, h);
            DrawTextAt(g, "V", .72f, .43f, 5f, w, h);
            DrawTextAt(g, "VI", .80f, .43f, 5f, w, h);
            DrawPill(g, pen, .46f, .70f, .028f, w, h);
            DrawPill(g, pen, .54f, .70f, .028f, w, h);
        }

        private void DrawSmsPad(Graphics g, Pen pen, Pen thin, int w, int h)
        {
            using (GraphicsPath body = new GraphicsPath())
            {
                AddRound(body, new RectangleF(.16f * w, .34f * h, .68f * w, .36f * h), .08f * w);
                FillAndDraw(g, body, pen);
            }
            DrawCross(g, pen, .23f, .52f, .058f, w, h);
            DrawCircle(g, pen, .72f, .48f, .034f, w, h);
            DrawCircle(g, pen, .80f, .56f, .034f, w, h);
            DrawTextAt(g, "1", .72f, .48f, 6f, w, h);
            DrawTextAt(g, "2", .80f, .56f, 6f, w, h);
            DrawPill(g, pen, .50f, .66f, .030f, w, h);
            DrawTextAt(g, "START", .50f, .66f, 4.5f, w, h);
        }

        private void DrawJoystick(Graphics g, Pen pen, Pen thin, int w, int h)
        {
            if (string.Equals(_platformId, "neogeo", StringComparison.OrdinalIgnoreCase))
            {
                DrawNeoGeoStick(g, pen, thin, w, h);
                return;
            }
            using (GraphicsPath basePath = new GraphicsPath())
            {
                basePath.AddEllipse(.24f * w, .30f * h, .34f * w, .38f * h);
                FillAndDraw(g, basePath, pen);
            }
            g.DrawLine(pen, w * .41f, h * .66f, w * .41f, h * .38f);
            DrawCircle(g, pen, .41f, .34f, .045f, w, h);
            DrawCircle(g, pen, .70f, .46f, .040f, w, h);
            DrawCircle(g, pen, .78f, .58f, .040f, w, h);
            g.DrawLine(thin, w * .30f, h * .34f, w * .52f, h * .34f);
        }

        private void DrawNeoGeoStick(Graphics g, Pen pen, Pen thin, int w, int h)
        {
            using (GraphicsPath basePath = new GraphicsPath())
            {
                AddRound(basePath, new RectangleF(.24f * w, .30f * h, .38f * w, .44f * h), .07f * w);
                FillAndDraw(g, basePath, pen);
            }
            g.DrawLine(pen, w * .40f, h * .62f, w * .40f, h * .35f);
            DrawCircle(g, pen, .40f, .31f, .050f, w, h);
            DrawCircleAt(g, pen, .70f * w, .50f * h, .034f * w);
            DrawCircleAt(g, pen, .78f * w, .44f * h, .034f * w);
            DrawCircleAt(g, pen, .86f * w, .50f * h, .034f * w);
            DrawCircleAt(g, pen, .78f * w, .58f * h, .034f * w);
            DrawTextAt(g, "A", .70f, .50f, 6f, w, h);
            DrawTextAt(g, "B", .78f, .44f, 6f, w, h);
            DrawTextAt(g, "C", .86f, .50f, 6f, w, h);
            DrawTextAt(g, "D", .78f, .58f, 6f, w, h);
            DrawPill(g, pen, .47f, .78f, .030f, w, h);
            DrawPill(g, pen, .53f, .78f, .030f, w, h);
        }

        private void DrawHandheld(Graphics g, Pen pen, Pen thin, int w, int h)
        {
            string id = (_platformId ?? "").ToLowerInvariant();
            bool dual = id == "nds" || id == "3ds";
            bool vertical = id == "gb" || id == "gbc" || id == "ngp";
            bool wide = id == "psp" || id == "psv";
            bool gg = id == "gg";
            bool gba = id == "gba";

            if (dual)
            {
                DrawDualScreenHandheld(g, pen, thin, w, h, id == "3ds");
                return;
            }
            if (gba)
            {
                DrawGba(g, pen, thin, w, h);
                return;
            }
            if (vertical)
            {
                DrawVerticalHandheld(g, pen, thin, w, h, id == "ngp");
                return;
            }
            if (wide)
            {
                DrawWideHandheld(g, pen, thin, w, h, id == "psv");
                return;
            }
            if (gg)
            {
                DrawWideHandheld(g, pen, thin, w, h, false);
                return;
            }
            DrawGba(g, pen, thin, w, h);
        }

        private void DrawGba(Graphics g, Pen pen, Pen thin, int w, int h)
        {
            using (GraphicsPath body = new GraphicsPath())
            {
                body.StartFigure();
                body.AddBezier(.18f * w, .38f * h, .18f * w, .30f * h, .25f * w, .26f * h, .32f * w, .26f * h);
                body.AddBezier(.32f * w, .26f * h, .44f * w, .25f * h, .56f * w, .25f * h, .68f * w, .26f * h);
                body.AddBezier(.68f * w, .26f * h, .75f * w, .26f * h, .82f * w, .30f * h, .82f * w, .38f * h);
                body.AddBezier(.82f * w, .38f * h, .82f * w, .56f * h, .82f * w, .70f * h, .78f * w, .78f * h);
                body.AddBezier(.78f * w, .78f * h, .74f * w, .84f * h, .66f * w, .86f * h, .58f * w, .86f * h);
                body.AddBezier(.58f * w, .86f * h, .50f * w, .86f * h, .42f * w, .86f * h, .34f * w, .86f * h);
                body.AddBezier(.34f * w, .86f * h, .26f * w, .86f * h, .18f * w, .82f * h, .18f * w, .74f * h);
                body.AddBezier(.18f * w, .74f * h, .18f * w, .62f * h, .18f * w, .48f * h, .18f * w, .38f * h);
                body.CloseFigure();
                FillAndDraw(g, body, pen);
            }
            /* 卡带槽 + 屏幕边框 */
            g.DrawRectangle(pen, w * .44f, h * .245f, w * .12f, h * .025f);
            using (GraphicsPath bezel = new GraphicsPath())
            {
                AddRound(bezel, new RectangleF(.31f * w, .34f * h, .38f * w, .28f * h), .018f * w);
                FillAndDraw(g, bezel, pen);
            }
            g.DrawRectangle(thin, w * .335f, h * .365f, w * .33f, h * .23f);
            /* 肩键 */
            DrawRoundRectAt(g, pen, .20f, .31f, .10f, .045f, w, h);
            DrawRoundRectAt(g, pen, .80f, .31f, .10f, .045f, w, h);
            /* 十字键 / A-B / Start-Select */
            g.DrawEllipse(pen, w * .165f, h * .60f, w * .11f, h * .18f);
            DrawCrossLines(g, pen, .22f, .69f, .052f, w, h);
            DrawCircleAt(g, pen, .78f * w, .64f * h, .034f * w);
            DrawCircleAt(g, pen, .845f * w, .72f * h, .034f * w);
            DrawPill(g, pen, .46f, .80f, .030f, w, h);
            DrawPill(g, pen, .54f, .80f, .030f, w, h);
            for (int i = 0; i < 4; i++)
                g.DrawLine(thin, w * .64f, h * (.80f + i * .012f), w * .70f, h * (.80f + i * .012f));
        }

        private void DrawVerticalHandheld(Graphics g, Pen pen, Pen thin, int w, int h, bool ngp)
        {
            using (GraphicsPath body = new GraphicsPath())
            {
                AddRound(body, new RectangleF(.30f * w, .10f * h, .40f * w, .80f * h), .08f * w);
                FillAndDraw(g, body, pen);
            }
            g.DrawRectangle(pen, w * .36f, h * .14f, w * .28f, h * .25f);
            g.DrawRectangle(thin, w * .38f, h * .17f, w * .24f, h * .19f);
            /* 十字键 */
            DrawCrossLines(g, pen, .38f, .66f, .055f, w, h);
            /* A/B */
            DrawCircleAt(g, pen, .64f * w, .62f * h, .035f * w);
            DrawCircleAt(g, pen, .70f * w, .70f * h, .035f * w);
            /* Start/Select / Option */
            DrawPill(g, pen, .45f, .82f, .030f, w, h);
            DrawPill(g, pen, .55f, .82f, .030f, w, h);
            if (!ngp)
            {
                g.DrawEllipse(pen, w * .36f, h * .48f, w * .28f, h * .05f);
            }
            for (int i = 0; i < 4; i++)
                g.DrawLine(thin, w * .62f, h * (.80f + i * .012f), w * .68f, h * (.80f + i * .012f));
        }

        private void DrawWideHandheld(Graphics g, Pen pen, Pen thin, int w, int h, bool psv)
        {
            using (GraphicsPath body = new GraphicsPath())
            {
                body.StartFigure();
                body.AddBezier(.16f * w, .36f * h, .16f * w, .30f * h, .22f * w, .27f * h, .30f * w, .27f * h);
                body.AddBezier(.30f * w, .27f * h, .42f * w, .26f * h, .58f * w, .26f * h, .70f * w, .27f * h);
                body.AddBezier(.70f * w, .27f * h, .78f * w, .27f * h, .84f * w, .30f * h, .84f * w, .36f * h);
                body.AddBezier(.84f * w, .36f * h, .84f * w, .52f * h, .84f * w, .66f * h, .80f * w, .72f * h);
                body.AddBezier(.80f * w, .72f * h, .76f * w, .78f * h, .68f * w, .79f * h, .60f * w, .79f * h);
                body.AddBezier(.60f * w, .79f * h, .50f * w, .79f * h, .40f * w, .79f * h, .32f * w, .79f * h);
                body.AddBezier(.32f * w, .79f * h, .24f * w, .79f * h, .16f * w, .76f * h, .16f * w, .70f * h);
                body.AddBezier(.16f * w, .70f * h, .16f * w, .58f * h, .16f * w, .46f * h, .16f * w, .36f * h);
                body.CloseFigure();
                FillAndDraw(g, body, pen);
            }
            using (GraphicsPath bezel = new GraphicsPath())
            {
                AddRound(bezel, new RectangleF(.31f * w, .35f * h, .38f * w, .28f * h), .015f * w);
                FillAndDraw(g, bezel, pen);
            }
            g.DrawRectangle(thin, w * .325f, h * .375f, w * .35f, h * .23f);
            DrawRoundRectAt(g, pen, .20f, .32f, .10f, .045f, w, h);
            DrawRoundRectAt(g, pen, .80f, .32f, .10f, .045f, w, h);
            DrawCrossLines(g, pen, .21f, .67f, .052f, w, h);
            DrawCircleAt(g, pen, .78f * w, .62f * h, .032f * w);
            DrawCircleAt(g, pen, .845f * w, .70f * h, .032f * w);
            DrawPill(g, pen, .46f, .75f, .030f, w, h);
            DrawPill(g, pen, .54f, .75f, .030f, w, h);
            DrawCircleAt(g, pen, .36f * w, .72f * h, .038f * w);
            if (psv)
            {
                DrawCircleAt(g, pen, .64f * w, .72f * h, .038f * w);
            }
        }

        private void DrawDualScreenHandheld(Graphics g, Pen pen, Pen thin, int w, int h, bool threeDs)
        {
            using (GraphicsPath body = new GraphicsPath())
            {
                AddRound(body, new RectangleF(.24f * w, .08f * h, .52f * w, .84f * h), .06f * w);
                FillAndDraw(g, body, pen);
            }
            g.DrawRectangle(pen, w * .32f, h * .12f, w * .36f, h * .21f);
            g.DrawRectangle(thin, w * .34f, h * .145f, w * .32f, h * .17f);
            g.DrawRectangle(pen, w * .32f, h * .40f, w * .36f, h * .21f);
            g.DrawRectangle(thin, w * .34f, h * .425f, w * .32f, h * .17f);
            g.DrawLine(pen, w * .32f, h * .375f, w * .68f, h * .375f);
            DrawRoundRectAt(g, pen, .20f, .55f, .09f, .04f, w, h);
            DrawRoundRectAt(g, pen, .80f, .55f, .09f, .04f, w, h);
            DrawCrossLines(g, pen, .20f, .78f, .050f, w, h);
            DrawCircleAt(g, pen, .78f * w, .72f * h, .032f * w);
            DrawCircleAt(g, pen, .845f * w, .80f * h, .032f * w);
            DrawPill(g, pen, .46f, .87f, .028f, w, h);
            DrawPill(g, pen, .54f, .87f, .028f, w, h);
            if (threeDs)
            {
                DrawCircleAt(g, pen, .64f * w, .78f * h, .030f * w);
                g.DrawEllipse(pen, w * .335f, h * .635f, w * .33f, h * .02f);
            }
        }

        // ---------------------------------------------------------------- 小部件

        private void DrawShoulderPair(Graphics g, Pen pen, float lx, float ly, float rx, float ry,
            float l2x, float l2y, float r2x, float r2y, int w, int h)
        {
            DrawRoundRectAt(g, pen, l2x, l2y, .18f, .06f, w, h);
            DrawRoundRectAt(g, pen, r2x, r2y, .18f, .06f, w, h);
            DrawRoundRectAt(g, pen, lx, ly, .17f, .06f, w, h);
            DrawRoundRectAt(g, pen, rx, ry, .17f, .06f, w, h);
        }

        private void DrawShoulderCaps(Graphics g, Pen pen, float lx, float ly, float rx, float ry, int w, int h)
        {
            g.DrawArc(pen, lx * w - .07f * w, ly * h - .04f * h, .14f * w, .08f * h, 190, 160);
            g.DrawArc(pen, rx * w - .07f * w, ry * h - .04f * h, .14f * w, .08f * h, 190, 160);
        }

        private void DrawRoundRectAt(Graphics g, Pen pen, float cx, float cy, float ww, float hh, int w, int h)
        {
            using (GraphicsPath p = new GraphicsPath())
            {
                AddRound(p, new RectangleF((cx - ww / 2) * w, (cy - hh / 2) * h, ww * w, hh * h), .018f * w);
                FillAndDraw(g, p, pen);
            }
        }

        private void DrawCrossLines(Graphics g, Pen pen, float cx, float cy, float r, int w, int h)
        {
            float x = cx * w, y = cy * h, rr = r * w;
            g.DrawLine(pen, x - rr, y, x + rr, y);
            g.DrawLine(pen, x, y - rr, x, y + rr);
            g.DrawEllipse(pen, x - rr * .28f, y - rr * .28f, rr * .56f, rr * .56f);
        }

        private void DrawCross(Graphics g, Pen pen, float cx, float cy, float r, int w, int h)
        {
            float x = cx * w, y = cy * h, rr = r * w;
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddLine(x - rr * .35f, y - rr, x + rr * .35f, y - rr);
                p.AddLine(x + rr * .35f, y - rr, x + rr * .35f, y - rr * .35f);
                p.AddLine(x + rr * .35f, y - rr * .35f, x + rr, y - rr * .35f);
                p.AddLine(x + rr, y - rr * .35f, x + rr, y + rr * .35f);
                p.AddLine(x + rr, y + rr * .35f, x + rr * .35f, y + rr * .35f);
                p.AddLine(x + rr * .35f, y + rr * .35f, x + rr * .35f, y + rr);
                p.AddLine(x + rr * .35f, y + rr, x - rr * .35f, y + rr);
                p.AddLine(x - rr * .35f, y + rr, x - rr * .35f, y + rr * .35f);
                p.AddLine(x - rr * .35f, y + rr * .35f, x - rr, y + rr * .35f);
                p.AddLine(x - rr, y + rr * .35f, x - rr, y - rr * .35f);
                p.AddLine(x - rr, y - rr * .35f, x - rr * .35f, y - rr * .35f);
                p.AddLine(x - rr * .35f, y - rr * .35f, x - rr * .35f, y - rr);
                p.CloseFigure();
                using (SolidBrush fill = new SolidBrush(Paper)) g.FillPath(fill, p);
                g.DrawPath(pen, p);
            }
            g.DrawLine(pen, x - rr * .18f, y, x + rr * .18f, y);
            g.DrawLine(pen, x, y - rr * .18f, x, y + rr * .18f);
        }

        private void DrawFaceDiamond(Graphics g, Pen pen, float cx, float cy, float r, int w, int h)
        {
            float x = cx * w, y = cy * h, rr = r * w;
            DrawCircleAt(g, pen, x, y - rr * 1.65f, rr * .52f);
            DrawCircleAt(g, pen, x, y + rr * 1.65f, rr * .52f);
            DrawCircleAt(g, pen, x - rr * 1.65f, y, rr * .52f);
            DrawCircleAt(g, pen, x + rr * 1.65f, y, rr * .52f);
            DrawCircleAt(g, pen, x, y, rr * .40f);
        }

        private void DrawStick(Graphics g, Pen pen, float cx, float cy, float r, int w, int h)
        {
            float x = cx * w, y = cy * h, rr = r * w;
            DrawCircleAt(g, pen, x, y, rr);
            DrawCircleAt(g, pen, x, y, rr * .55f);
        }

        private void DrawCircle(Graphics g, Pen pen, float cx, float cy, float r, int w, int h)
        {
            DrawCircleAt(g, pen, cx * w, cy * h, r * w);
        }

        private void DrawCircleAt(Graphics g, Pen pen, float x, float y, float r)
        {
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddEllipse(x - r, y - r, r * 2, r * 2);
                using (SolidBrush fill = new SolidBrush(Paper)) g.FillPath(fill, p);
                g.DrawPath(pen, p);
            }
        }

        private void DrawPill(Graphics g, Pen pen, float cx, float cy, float r, int w, int h)
        {
            float x = cx * w, y = cy * h, ww = r * w * 2.2f, hh = r * h * 1.1f;
            using (GraphicsPath p = new GraphicsPath())
            {
                AddRound(p, new RectangleF(x - ww / 2, y - hh / 2, ww, hh), hh / 2);
                using (SolidBrush fill = new SolidBrush(Paper)) g.FillPath(fill, p);
                g.DrawPath(pen, p);
            }
        }

        private void DrawSixButtons(Graphics g, Pen pen, float ax, float ay, float bx, float by, float cx, float cy,
            float dx, float dy, float ex, float ey, float fx, float fy, int w, int h)
        {
            DrawSmallButton(g, pen, ax, ay, w, h);
            DrawSmallButton(g, pen, bx, by, w, h);
            DrawSmallButton(g, pen, cx, cy, w, h);
            DrawSmallButton(g, pen, dx, dy, w, h);
            DrawSmallButton(g, pen, ex, ey, w, h);
            DrawSmallButton(g, pen, fx, fy, w, h);
        }

        private void DrawSmallButton(Graphics g, Pen pen, float cx, float cy, int w, int h)
        {
            DrawCircleAt(g, pen, cx * w, cy * h, .032f * w);
        }

        private void DrawButtonCluster(Graphics g, Pen pen, float cx, float cy, int w, int h)
        {
            float x = cx * w, y = cy * h, r = .030f * w;
            DrawCircleAt(g, pen, x, y - r * 2f, r);
            DrawCircleAt(g, pen, x, y + r * 2f, r);
            DrawCircleAt(g, pen, x - r * 2f, y, r);
            DrawCircleAt(g, pen, x + r * 2f, y, r);
        }

        private static void AddBeziers(GraphicsPath path, float[][] segments, int w, int h)
        {
            foreach (float[] s in segments)
            {
                path.AddBezier(s[0] * w, s[1] * h, s[2] * w, s[3] * h, s[4] * w, s[5] * h, s[6] * w, s[7] * h);
            }
        }

        private static void FillAndDraw(Graphics g, GraphicsPath path, Pen pen)
        {
            using (SolidBrush fill = new SolidBrush(Paper)) g.FillPath(fill, path);
            g.DrawPath(pen, path);
        }

        // ---------------------------------------------------------------- 符号/引线

        private void DrawTextAt(Graphics g, string text, float cx, float cy, float size, int w, int h)
        {
            using (Font f = new Font("Microsoft YaHei", Math.Max(5f, size), FontStyle.Regular))
            using (Brush b = new SolidBrush(Color.FromArgb(150, 52, 58, 68)))
            {
                SizeF s = g.MeasureString(text, f);
                g.DrawString(text, f, b, cx * w - s.Width / 2f, cy * h - s.Height / 2f);
            }
        }

        private void DrawSymbols(Graphics g, Pen pen, int w, int h)
        {
            FontFamily family = null;
            try { family = new FontFamily("Segoe UI Symbol"); } catch { }
            using (Font f = new Font(family ?? FontFamily.GenericSansSerif, Math.Max(7f, w / 72f), FontStyle.Regular))
            using (Font small = new Font("Consolas", Math.Max(6f, w / 90f), FontStyle.Regular))
            using (Brush b = new SolidBrush(Color.FromArgb(170, 52, 58, 68)))
            {
                foreach (KeyValuePair<string, PointF> kv in _anchors)
                {
                    string label = ButtonSymbol(kv.Key);
                    if (label.Length == 0) continue;
                    float x = kv.Value.X * w, y = kv.Value.Y * h;
                    SizeF s = g.MeasureString(label, f);
                    g.DrawString(label, f, b, x - s.Width / 2f, y - s.Height / 2f);
                }
            }
        }

        private string ButtonSymbol(string action)
        {
            if (_family == Family.PlayStation)
            {
                switch (action)
                {
                    case "a": return "○";
                    case "b": return "×";
                    case "x": return "△";
                    case "y": return "□";
                }
            }
            switch (action)
            {
                case "a": return "A";
                case "b": return "B";
                case "x": return "X";
                case "y": return "Y";
                case "l": return "L1";
                case "r": return "R1";
                case "l2": return "L2";
                case "r2": return "R2";
                case "l3": return "L3";
                case "r3": return "R3";
                case "start": return "START";
                case "select": return "SELECT";
                case "mdx": return "X";
                case "mdy": return "Y";
                case "mdz": return "Z";
                case "mdmode": return "MODE";
                default: return "";
            }
        }

        private void DrawLeaders(Graphics g, Pen pen, int w, int h)
        {
            RectangleF spriteRect = RectangleF.Empty;
            if (_sprite != null)
            {
                RectangleF box = new RectangleF(DrawOffX * w, DrawOffY * h, DrawScaleX * w, DrawScaleY * h);
                spriteRect = FitRect(_sprite, box);
            }
            foreach (Control c in Controls)
            {
                if (!(c is Button) || c.Tag == null) continue;
                string action = c.Tag as string;
                if (action == null || !_anchors.ContainsKey(action)) continue;
                PointF a = _anchors[action];
                PointF p;
                if (_sprite != null)
                {
                    p = new PointF(spriteRect.X + a.X * spriteRect.Width,
                        spriteRect.Y + a.Y * spriteRect.Height);
                }
                else
                {
                    p = new PointF((DrawOffX + a.X * DrawScaleX) * w,
                        (DrawOffY + a.Y * DrawScaleY) * h);
                }
                Rectangle r = c.Bounds;
                PointF q = new PointF(r.Left + r.Width / 2f, r.Top + r.Height / 2f);
                if (r.Left > p.X) q.X = r.Left;
                else if (r.Right < p.X) q.X = r.Right;
                if (r.Top > p.Y) q.Y = r.Top;
                else if (r.Bottom < p.Y) q.Y = r.Bottom;
                g.DrawLine(pen, p, q);
                g.FillEllipse(Brushes.White, p.X - 2, p.Y - 2, 4, 4);
                g.DrawEllipse(pen, p.X - 2, p.Y - 2, 4, 4);
            }
        }

        private static void AddRound(GraphicsPath path, RectangleF r, float radius)
        {
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
        }
    }
}
