using System;
using System.Threading;

namespace RetroTool
{
    internal static class GamepadProbeTest
    {
        private static void Main()
        {
            for (int t = 0; t < 10; t++)
            {
                Gamepad.State s = Gamepad.Poll(0);
                float ax, ay, az, gx, gy, gz;
                bool motion = Gamepad.GetMotion(0, out ax, out ay, out az, out gx, out gy, out gz);
                float tx, ty;
                bool touch;
                bool hasTouch = Gamepad.GetTouchpad(0, out tx, out ty, out touch);
                Console.WriteLine("t=" + t + " connected=" + s.Connected + " buttons=0x" + s.Buttons.ToString("X4") +
                    " LX=" + s.LX.ToString("0.00") + " LY=" + s.LY.ToString("0.00") +
                    " LT=" + s.LT + " RT=" + s.RT +
                    " motion=" + motion + (motion ? " acc=" + ax.ToString("0.0") + "," + ay.ToString("0.0") + "," + az.ToString("0.0") +
                        " gyro=" + gx.ToString("0.0") + "," + gy.ToString("0.0") + "," + gz.ToString("0.0") : "") +
                    " touch=" + hasTouch + (hasTouch ? " x=" + tx.ToString("0.00") + " y=" + ty.ToString("0.00") + " down=" + touch : ""));
                Thread.Sleep(500);
            }
        }
    }
}
