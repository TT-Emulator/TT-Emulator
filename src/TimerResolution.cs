using System.Runtime.InteropServices;

namespace RetroTool
{
    internal static class TimerResolution
    {
        [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
        private static extern uint timeBeginPeriod(uint uPeriod);
        [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
        private static extern uint timeEndPeriod(uint uPeriod);

        public static void Begin()
        {
            timeBeginPeriod(1);
        }

        public static void End()
        {
            timeEndPeriod(1);
        }
    }
}
