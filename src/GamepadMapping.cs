using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>手柄上的一个物理输入（用于自定义映射）。</summary>
    internal enum GamepadInput
    {
        None = 0,
        A, B, X, Y,
        LeftShoulder, RightShoulder,
        LeftTrigger, RightTrigger,
        Back, Start,
        DPadUp, DPadDown, DPadLeft, DPadRight,
        LeftStick, RightStick
    }

    /// <summary>
    /// 手柄物理输入 → libretro 按键 的映射（所有机种共用）。
    /// 默认 Xbox 布局；用户可以在“按键设置 → 手柄映射”里改。
    /// </summary>
    internal sealed class GamepadMapping
    {
        private readonly Dictionary<string, GamepadInput> _map =
            new Dictionary<string, GamepadInput>(StringComparer.Ordinal);

        /// <summary>摇杆灵敏度倍率（0.5~2.0，1.0=原始）。左右分别设置。</summary>
        public float SensitivityLeft = 1f;
        public float SensitivityRight = 1f;
        public bool SwapSticks;

        public void Reset()
        {
            _map.Clear();
            SensitivityLeft = 1f;
            SensitivityRight = 1f;
            SwapSticks = false;
            _map[Actions.A] = GamepadInput.A;
            _map[Actions.B] = GamepadInput.B;
            _map[Actions.X] = GamepadInput.X;
            _map[Actions.Y] = GamepadInput.Y;
            _map[Actions.C] = GamepadInput.X;
            _map[Actions.MdX] = GamepadInput.LeftShoulder;
            _map[Actions.MdY] = GamepadInput.X;
            _map[Actions.MdZ] = GamepadInput.RightShoulder;
            _map[Actions.MdMode] = GamepadInput.Back;
            _map[Actions.L] = GamepadInput.LeftShoulder;
            _map[Actions.R] = GamepadInput.RightShoulder;
            _map[Actions.L2] = GamepadInput.LeftTrigger;
            _map[Actions.R2] = GamepadInput.RightTrigger;
            _map[Actions.L3] = GamepadInput.LeftStick;
            _map[Actions.R3] = GamepadInput.RightStick;
            _map[Actions.Start] = GamepadInput.Start;
            _map[Actions.Select] = GamepadInput.Back;
            _map[Actions.Up] = GamepadInput.DPadUp;
            _map[Actions.Down] = GamepadInput.DPadDown;
            _map[Actions.Left] = GamepadInput.DPadLeft;
            _map[Actions.Right] = GamepadInput.DPadRight;
            /* 街机 1~8 号键：手柄四键 + 双肩 + 双扳机（面板位置由按键设置里再调）。 */
            _map[Actions.Arc1] = GamepadInput.A;
            _map[Actions.Arc2] = GamepadInput.B;
            _map[Actions.Arc3] = GamepadInput.X;
            _map[Actions.Arc4] = GamepadInput.Y;
            _map[Actions.Arc5] = GamepadInput.LeftShoulder;
            _map[Actions.Arc6] = GamepadInput.RightShoulder;
            _map[Actions.Arc7] = GamepadInput.LeftTrigger;
            _map[Actions.Arc8] = GamepadInput.RightTrigger;
        }

        public static GamepadMapping CreateDefault()
        {
            GamepadMapping m = new GamepadMapping();
            m.Reset();
            return m;
        }

        public GamepadInput Get(string action)
        {
            GamepadInput v;
            return _map.TryGetValue(action, out v) ? v : GamepadInput.None;
        }

        public void Set(string action, GamepadInput input)
        {
            _map[action] = input;
        }

        /// <summary>
        /// 按机种给“物理手柄位置”做默认映射：
        /// 任天堂/PS 的 A/B/X/Y 与 Xbox 手柄的 A/B/X/Y 位置不同，不能直接同名对应。
        /// PS：△=X、○=A、×=B、□=Y（Xbox 的 A/B/X/Y 按南/东/西/北落位）。
        /// </summary>
        public static GamepadMapping CreateDefaultFor(string platformId)
        {
            GamepadMapping m = CreateDefault();
            string id = (platformId ?? "").ToLowerInvariant();
            if (id == "ps" || id == "ps2" || id == "ps3" || id == "psp" || id == "psv")
            {
                m.Set(Actions.A, GamepadInput.B);   // ○ = 东
                m.Set(Actions.B, GamepadInput.A);   // × = 南
                m.Set(Actions.X, GamepadInput.Y);   // △ = 北
                m.Set(Actions.Y, GamepadInput.X);   // □ = 西
            }
            else if (id == "gbc" || id == "gba" || id == "nes" || id == "snes" || id == "nds" || id == "3ds")
            {
                m.Set(Actions.A, GamepadInput.B);   // 任天堂 A = 东
                m.Set(Actions.B, GamepadInput.A);   // 任天堂 B = 南
                m.Set(Actions.X, GamepadInput.Y);   // X = 北
                m.Set(Actions.Y, GamepadInput.X);   // Y = 西
            }
            return m;
        }

        /// <summary>是否仍是“Xbox 同名默认”；用于把旧配置迁移到按机种默认。</summary>
        /// <summary>按机种恢复默认（重置按钮用）。</summary>
        public void ResetFor(string platformId)
        {
            GamepadMapping d = CreateDefaultFor(platformId);
            _map.Clear();
            foreach (var kv in d._map) _map[kv.Key] = kv.Value;
            SensitivityLeft = 1f;
            SensitivityRight = 1f;
        }
        public bool IsPlainDefault()
        {
            GamepadMapping d = CreateDefault();
            foreach (var kv in d._map)
            {
                if (Get(kv.Key) != kv.Value) return false;
            }
            return Math.Abs(SensitivityLeft - 1f) < 0.001f && Math.Abs(SensitivityRight - 1f) < 0.001f && !SwapSticks;
        }
        public GamepadMapping Clone()
        {
            GamepadMapping m = new GamepadMapping();
            foreach (KeyValuePair<string, GamepadInput> kv in _map) m._map[kv.Key] = kv.Value;
            m.SensitivityLeft = SensitivityLeft;
            m.SensitivityRight = SensitivityRight;
            m.SwapSticks = SwapSticks;
            return m;
        }

        public static GamepadMapping Load(string path)
        {
            GamepadMapping m = CreateDefault();
            if (!File.Exists(path)) return m;
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim();
                string val = line.Substring(eq + 1).Trim();
                float f;
                if (string.Equals(key, "sensleft", StringComparison.OrdinalIgnoreCase) && float.TryParse(val, out f))
                {
                    m.SensitivityLeft = ClampSensitivity(f);
                    continue;
                }
                if (string.Equals(key, "sensright", StringComparison.OrdinalIgnoreCase) && float.TryParse(val, out f))
                {
                    m.SensitivityRight = ClampSensitivity(f);
                    continue;
                }
                if (string.Equals(key, "swapsticks", StringComparison.OrdinalIgnoreCase))
                {
                    m.SwapSticks = val == "1" || string.Equals(val, "true", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(val, "on", StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                try
                {
                    m._map[key] = (GamepadInput)Enum.Parse(typeof(GamepadInput), val, true);
                }
                catch { }
            }
            return m;
        }

        public static float ClampSensitivity(float v)
        {
            if (v < 0.5f) return 0.5f;
            if (v > 2f) return 2f;
            return v;
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < Actions.GameActions.Length; i++)
            {
                string id = Actions.GameActions[i];
                sb.Append(id).Append('=').Append(Get(id).ToString()).Append('\n');
            }
            sb.Append(Actions.C).Append('=').Append(Get(Actions.C).ToString()).Append('\n');
            sb.Append(Actions.L3).Append('=').Append(Get(Actions.L3).ToString()).Append('\n');
            sb.Append(Actions.R3).Append('=').Append(Get(Actions.R3).ToString()).Append('\n');
            sb.Append(Actions.MdX).Append('=').Append(Get(Actions.MdX).ToString()).Append('\n');
            sb.Append(Actions.MdY).Append('=').Append(Get(Actions.MdY).ToString()).Append('\n');
            sb.Append(Actions.MdZ).Append('=').Append(Get(Actions.MdZ).ToString()).Append('\n');
            sb.Append(Actions.MdMode).Append('=').Append(Get(Actions.MdMode).ToString()).Append('\n');
            for (int i = 0; i < Actions.ArcActions.Length; i++)
            {
                string id = Actions.ArcActions[i];
                sb.Append(id).Append('=').Append(Get(id).ToString()).Append('\n');
            }
            sb.Append("sensleft=").Append(SensitivityLeft.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("sensright=").Append(SensitivityRight.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("swapsticks=").Append(SwapSticks ? "1" : "0").Append('\n');
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        /// <summary>把旧手柄配置对齐到当前真机布局：不存在的动作清 None，缺的补默认。</summary>
        public void NormalizeFor(string platformId)
        {
            GamepadMapping def = CreateDefaultFor(platformId);
            string[] allowed = Actions.GameActionsFor(platformId);
            string[] all = new string[]
            {
                Actions.Up, Actions.Down, Actions.Left, Actions.Right,
                Actions.A, Actions.B, Actions.X, Actions.Y, Actions.L, Actions.R,
                Actions.L2, Actions.R2, Actions.L3, Actions.R3,
                Actions.Start, Actions.Select, Actions.C,
                Actions.MdX, Actions.MdY, Actions.MdZ, Actions.MdMode,
                Actions.Arc1, Actions.Arc2, Actions.Arc3, Actions.Arc4,
                Actions.Arc5, Actions.Arc6, Actions.Arc7, Actions.Arc8
            };
            foreach (string id in all)
            {
                if (Array.IndexOf(allowed, id) < 0 || Actions.LibretroIdFor(platformId, id) < 0)
                {
                    _map[id] = GamepadInput.None;
                    continue;
                }
                if (Get(id) == GamepadInput.None && def.Get(id) != GamepadInput.None)
                    _map[id] = def.Get(id);
            }
        }

        public static string Label(GamepadInput input)
        {
            switch (input)
            {
                case GamepadInput.A: return "A";
                case GamepadInput.B: return "B";
                case GamepadInput.X: return "X";
                case GamepadInput.Y: return "Y";
                case GamepadInput.LeftShoulder: return "LB";
                case GamepadInput.RightShoulder: return "RB";
                case GamepadInput.LeftTrigger: return "LT";
                case GamepadInput.RightTrigger: return "RT";
                case GamepadInput.Back: return "Back";
                case GamepadInput.Start: return "Start";
                case GamepadInput.DPadUp: return "十字键 上";
                case GamepadInput.DPadDown: return "十字键 下";
                case GamepadInput.DPadLeft: return "十字键 左";
                case GamepadInput.DPadRight: return "十字键 右";
                case GamepadInput.LeftStick: return "左摇杆按下";
                case GamepadInput.RightStick: return "右摇杆按下";
                default: return "（未设置）";
            }
        }

        public static string LabelShort(GamepadInput input)
        {
            switch (input)
            {
                case GamepadInput.A: return "A";
                case GamepadInput.B: return "B";
                case GamepadInput.X: return "X";
                case GamepadInput.Y: return "Y";
                case GamepadInput.LeftShoulder: return "LB";
                case GamepadInput.RightShoulder: return "RB";
                case GamepadInput.LeftTrigger: return "LT";
                case GamepadInput.RightTrigger: return "RT";
                case GamepadInput.Back: return "Back";
                case GamepadInput.Start: return "Start";
                case GamepadInput.DPadUp: return "↑";
                case GamepadInput.DPadDown: return "↓";
                case GamepadInput.DPadLeft: return "←";
                case GamepadInput.DPadRight: return "→";
                case GamepadInput.LeftStick: return "L3";
                case GamepadInput.RightStick: return "R3";
                default: return "—";
            }
        }

        /// <summary>当前手柄状态下，这个物理输入是否按下。</summary>
        public static bool IsDown(GamepadInput input, Gamepad.State st)
        {
            if (input == GamepadInput.None || !st.Connected) return false;
            switch (input)
            {
                case GamepadInput.A: return (st.Buttons & Gamepad.A) != 0;
                case GamepadInput.B: return (st.Buttons & Gamepad.B) != 0;
                case GamepadInput.X: return (st.Buttons & Gamepad.X) != 0;
                case GamepadInput.Y: return (st.Buttons & Gamepad.Y) != 0;
                case GamepadInput.LeftShoulder: return (st.Buttons & Gamepad.LeftShoulder) != 0;
                case GamepadInput.RightShoulder: return (st.Buttons & Gamepad.RightShoulder) != 0;
                case GamepadInput.LeftTrigger: return st.LT >= Gamepad.TriggerThreshold;
                case GamepadInput.RightTrigger: return st.RT >= Gamepad.TriggerThreshold;
                case GamepadInput.Back: return (st.Buttons & Gamepad.Back) != 0;
                case GamepadInput.Start: return (st.Buttons & Gamepad.Start) != 0;
                case GamepadInput.DPadUp: return (st.Buttons & Gamepad.DPadUp) != 0;
                case GamepadInput.DPadDown: return (st.Buttons & Gamepad.DPadDown) != 0;
                case GamepadInput.DPadLeft: return (st.Buttons & Gamepad.DPadLeft) != 0;
                case GamepadInput.DPadRight: return (st.Buttons & Gamepad.DPadRight) != 0;
                case GamepadInput.LeftStick: return (st.Buttons & Gamepad.LeftThumb) != 0;
                case GamepadInput.RightStick: return (st.Buttons & Gamepad.RightThumb) != 0;
                default: return false;
            }
        }
    }
}
