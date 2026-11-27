using System;
using System.Threading;

namespace RetroTool
{
    internal static class AudioTest
    {
        private static int _fail;

        private static void Check(bool ok, string name)
        {
            Console.WriteLine((ok ? "[ok]   " : "[FAIL] ") + name);
            if (!ok) _fail++;
        }

        private static void PlayTone(AudioPlayer p, int milliseconds, double amplitude)
        {
            int rate = p.OutputRate;
            if (rate <= 0) return;

            int frames = rate * milliseconds / 1000;
            short[] buf = new short[frames * 2];
            for (int i = 0; i < frames; i++)
            {
                double t = (double)i / rate;
                short s = (short)(Math.Sin(2.0 * Math.PI * 440.0 * t) * 32000.0 * amplitude);
                buf[i * 2] = s;
                buf[i * 2 + 1] = s;
            }

            p.Write(buf, frames);
            Thread.Sleep(milliseconds + 200);
        }

        private static int Main()
        {
            AudioDeviceInfo[] devices = AudioPlayer.GetDevices();
            Console.WriteLine("devices=" + devices.Length);
            for (int i = 0; i < devices.Length; i++)
            {
                Console.WriteLine("  [" + devices[i].Id + "] " + devices[i].Name);
            }
            Check(devices.Length > 0, "at least one output device");
            Check(AudioPlayer.FindDeviceId("") == AudioPlayer.DefaultDevice, "empty name means default");
            Check(AudioPlayer.FindDeviceId("No Such Device 999") == AudioPlayer.DefaultDevice,
                "unknown name falls back to default");
            Check(AudioPlayer.GetDeviceName(AudioPlayer.DefaultDevice) == "系统默认设备",
                "default device display name");

            AudioPlayer p = new AudioPlayer();
            Check(p.Open(65536), "open default device at 65536 input rate");
            Console.WriteLine("  output=" + p.OutputRate + " Hz, device=" + p.DeviceName);
            Check(p.OutputRate == 48000 || p.OutputRate == 44100 || p.OutputRate == 65536,
                "output rate is 48k / 44.1k / source");
            Check(p.DeviceId == AudioPlayer.DefaultDevice, "default device id reported");

            p.Volume = 2.0f;
            Check(Math.Abs(p.Volume - 1.0f) < 0.001f, "volume clamps at 1.0");
            p.Volume = -1.0f;
            Check(Math.Abs(p.Volume - 0.0f) < 0.001f, "volume clamps at 0.0");
            p.Volume = 0.25f;
            Check(Math.Abs(p.Volume - 0.25f) < 0.001f, "volume accepts 0.25");

            PlayTone(p, 300, 0.3);
            Check(p.IsOpen, "still open after playback");
            p.Close();
            Check(!p.IsOpen, "closed");

            int tones = AudioPlayer.PlayedToneCount;
            Check(AudioPlayer.PlayTone(AudioPlayer.DefaultDevice, 0.5f, 660.0, 200),
                "play confirmation tone");
            Check(AudioPlayer.PlayedToneCount == tones + 1, "tone counter increments");

            short[] chime = AudioPlayer.BuildChime(44100);
            int chimeFrames = chime.Length / 2;
            Check(chimeFrames > 44100 / 2, "chime is at least 0.5 s");
            Check(chimeFrames < 44100, "chime is under 1 s");

            int chimePeak = 0;
            for (int i = 0; i < chime.Length; i++)
            {
                int a = Math.Abs((int)chime[i]);
                if (a > chimePeak) chimePeak = a;
            }
            Check(chimePeak > 8000 && chimePeak <= 19000, "chime peak is sane: " + chimePeak);

            int chimes = AudioPlayer.PlayedToneCount;
            Check(AudioPlayer.PlayChime(AudioPlayer.DefaultDevice, 0.5f), "play chime");
            Check(AudioPlayer.PlayedToneCount == chimes + 1, "chime counter increments");

            AudioPlayer again = new AudioPlayer();
            Check(again.Open(44100, AudioPlayer.DefaultDevice), "reopen default device");
            PlayTone(again, 120, 0.2);
            again.Close();

            if (devices.Length > 1)
            {
                AudioPlayer q = new AudioPlayer();
                bool ok = q.Open(48000, devices[devices.Length - 1].Id);
                Check(ok, "open a specific device: " + devices[devices.Length - 1].Name);
                if (ok)
                {
                    Check(q.DeviceId == devices[devices.Length - 1].Id, "specific device id reported");
                    q.Close();
                }
            }

            AudioPlayer fallback = new AudioPlayer();
            bool fallbackOk = fallback.Open(44100, 9999);
            Check(fallbackOk, "unknown device id falls back to default");
            if (fallbackOk)
            {
                Check(fallback.DeviceId == AudioPlayer.DefaultDevice, "fallback uses default device");
                fallback.Close();
            }

            Console.WriteLine(_fail == 0 ? "[done] all ok" : "[done] failures: " + _fail);
            Environment.ExitCode = _fail == 0 ? 0 : 1;
            return _fail;
        }
    }
}
