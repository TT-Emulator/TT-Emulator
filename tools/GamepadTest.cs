using System;

namespace RetroTool
{
    internal static class GamepadTest
    {
        private static int _fails;

        private static void Check(bool ok, string name)
        {
            Console.WriteLine((ok ? "[ok]   " : "[FAIL] ") + name);
            if (!ok) _fails++;
        }

        [STAThread]
        private static void Main()
        {
            bool up, down, left, right;

            Gamepad.StickToDPad(0.9f, 0.1f, out up, out down, out left, out right);
            Check(right && !up && !down && !left, "右推 + 轻微向上偏 → 只算右（不误触上）");

            Gamepad.StickToDPad(0.85f, -0.2f, out up, out down, out left, out right);
            Check(right && !up && !down && !left, "右推 + 明显偏上（比例 4:1）→ 仍只算右");

            Gamepad.StickToDPad(0.1f, -0.9f, out up, out down, out left, out right);
            Check(up && !down && !left && !right, "上推 → 只算上");

            Gamepad.StickToDPad(-0.2f, 0.85f, out up, out down, out left, out right);
            Check(down && !up && !left && !right, "下推 + 轻微偏左 → 只算下");

            Gamepad.StickToDPad(0.55f, 0.5f, out up, out down, out left, out right);
            Check(right && down && !up && !left, "接近 45° → 认成右下（允许真斜向）");

            Gamepad.StickToDPad(0.2f, 0.2f, out up, out down, out left, out right);
            Check(!up && !down && !left && !right, "死区内 → 不按任何方向");

            Gamepad.StickToDPad(0.3f, 0.9f, out up, out down, out left, out right);
            Check(down && !right && !up && !left, "下推 + 偏右（比例 3:1）→ 只算下");

            int sx, sy;
            Actions.StickVector(false, false, false, true, out sx, out sy);
            Check(sx == 32767 && sy == 0, "键盘摇杆：单按右 = 满偏 (32767,0)");
            Actions.StickVector(true, false, false, true, out sx, out sy);
            Check(Math.Abs(sx - 23170) <= 2 && Math.Abs(sy + 23170) <= 2,
                "键盘摇杆：上+右 = 45°（23170,-23170）");

            Check(Math.Abs(MainForm.MoveToward(0f, 1f, 0.28f) - 0.28f) < 0.0001f, "姿态平滑：每帧只走 0.28（不瞬间到位）");
            Check(Math.Abs(MainForm.MoveToward(1f, 0f, 0.6f) - 0.4f) < 0.0001f, "姿态回正：每帧 0.6（较快回中）");
            Check(Math.Abs(MainForm.MoveToward(0.9f, 1f, 0.6f) - 1f) < 0.0001f, "接近目标时不越过");

            GamepadMapping gm = GamepadMapping.CreateDefault();
            Check(gm.Get(Actions.A) == GamepadInput.A && gm.Get(Actions.L) == GamepadInput.LeftShoulder,
                "默认映射 A→A / L→LB");
            string gp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gamepad-test.txt");
            gm.Set(Actions.B, GamepadInput.RightTrigger);
            gm.Save(gp);
            GamepadMapping gm2 = GamepadMapping.Load(gp);
            Check(gm2.Get(Actions.B) == GamepadInput.RightTrigger, "映射可保存/读取（B→RT）");

            Gamepad.State st = Gamepad.Poll();
            Console.WriteLine("[info] xinput connected=" + st.Connected + " LX=" + st.LX.ToString("0.00"));

            Check(Gamepad.HasNativeAnalog(RetroPlatform.PSP), "PSP 被识别为原生摇杆机种（左滑杆走 ANALOG）");
            Check(Gamepad.HasNativeAnalog(RetroPlatform.ThreeDS), "3DS 仍是原生摇杆机种");
            Check(!Gamepad.HasNativeAnalog(RetroPlatform.GBA), "GBA 不走原生摇杆（摇杆映射十字键）");

            Console.WriteLine("fails=" + _fails);
            Environment.ExitCode = _fails == 0 ? 0 : 1;
        }
    }
}
