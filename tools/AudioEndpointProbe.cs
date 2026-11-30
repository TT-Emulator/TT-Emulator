using System;
using System.IO;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using System.Runtime.InteropServices;

namespace RetroTool
{
    /// <summary>列出 WASAPI 播放设备（音量/静音），并可选向 DualSense 扬声器播放测试音。</summary>
    internal static class AudioEndpointProbe
    {
        [DllImport("winmm.dll")] private static extern int waveOutGetVolume(IntPtr hwo, out uint vol);
        [DllImport("winmm.dll")] private static extern int waveOutSetVolume(IntPtr hwo, uint vol);

        private static void Main(string[] args)
        {
            bool native = args.Length > 0 && args[0] == "native";
            if (native)
            {
                using (MMDeviceEnumerator en = new MMDeviceEnumerator())
                {
                    foreach (MMDevice d in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                    {
                        if (d.FriendlyName.IndexOf("DualSense", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        var mf = d.AudioClient.MixFormat;
                        Console.WriteLine("native mix=" + mf.SampleRate + "Hz ch=" + mf.Channels + " bits=" + mf.BitsPerSample + " enc=" + mf.Encoding);
                        d.AudioEndpointVolume.Mute = false;
                        d.AudioEndpointVolume.MasterVolumeLevelScalar = 1.0f;
                        int ch = mf.Channels; int rate = mf.SampleRate; int frames = rate * 6;
                        float[] f = new float[frames * ch];
                        for (int i = 0; i < frames; i++)
                        {
                            float v = (float)(Math.Sin(2 * Math.PI * 1000.0 * i / rate) * 0.3);
                            if (ch > 0) f[i * ch] = v;
                            if (ch > 1) f[i * ch + 1] = v;
                        }
                        byte[] bytes = new byte[f.Length * 4];
                        Buffer.BlockCopy(f, 0, bytes, 0, bytes.Length);
                        WaveFormat wf = WaveFormat.CreateIeeeFloatWaveFormat(rate, ch);
                        RawSourceWaveStream raw = new RawSourceWaveStream(new MemoryStream(bytes), wf);
                        using (WasapiOut wo = new WasapiOut(d, AudioClientShareMode.Shared, false, 100))
                        {
                            wo.Init(raw);
                            wo.Play();
                            System.Threading.Thread.Sleep(6500);
                            wo.Stop();
                        }
                        Console.WriteLine("native playback done");
                        return;
                    }
                }
            }
            bool play = args.Length > 0 && args[0] == "play";
            int n = WaveOut.DeviceCount;
            for (int i = 0; i < n; i++)
            {
                uint v; int r = waveOutGetVolume((IntPtr)i, out v);
                WaveOutCapabilities cap = WaveOut.GetCapabilities(i);
                Console.WriteLine("WAVEOUT " + i + " " + cap.ProductName + " vol=0x" + v.ToString("X8") + " r=" + r);
            }
            using (MMDeviceEnumerator en = new MMDeviceEnumerator())
            {
                foreach (MMDevice d in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                {
                    string name = d.FriendlyName;
                    float vol = -1; bool mute = false;
                    try
                    {
                        vol = d.AudioEndpointVolume.MasterVolumeLevelScalar;
                        mute = d.AudioEndpointVolume.Mute;
                    }
                    catch { }
                    string fmt = "";
                    try { var mf = d.AudioClient.MixFormat; fmt = " mix=" + mf.SampleRate + "Hz/" + mf.Channels + "ch/" + mf.BitsPerSample + "bit enc=" + mf.Encoding; } catch { }
                    Console.WriteLine("OUT  " + name + "  vol=" + (vol < 0 ? "?" : (vol * 100).ToString("0") + "%") +
                        " mute=" + mute + fmt);
                    if (play && (name.IndexOf("DualSense", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 name.IndexOf("Wireless Controller", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        try
                        {
                            var epv = d.AudioEndpointVolume;
                            epv.Mute = false;
                            if (epv.MasterVolumeLevelScalar < 0.5f) epv.MasterVolumeLevelScalar = 1.0f;
                            int rate = 48000;
                            int frames = rate;
                            byte[] pcm = new byte[frames * 4];
                            for (int i = 0; i < frames; i++)
                            {
                                short v = (short)(Math.Sin(2 * Math.PI * 1000.0 * i / rate) * 0.3 * 32767);
                                pcm[i * 4] = (byte)(v & 0xFF); pcm[i * 4 + 1] = (byte)((v >> 8) & 0xFF);
                                pcm[i * 4 + 2] = pcm[i * 4]; pcm[i * 4 + 3] = pcm[i * 4 + 1];
                            }
                            RawSourceWaveStream raw = new RawSourceWaveStream(new MemoryStream(pcm), new WaveFormat(rate, 16, 2));
                            using (WasapiOut wo = new WasapiOut(d, AudioClientShareMode.Shared, false, 100))
                            {
                                wo.Init(raw);
                                wo.Play();
                                System.Threading.Thread.Sleep(1200);
                                wo.Stop();
                            }
                            Console.WriteLine("WASAPI played to " + name);
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine("WASAPI play FAILED: " + ex.Message);
                        }
                    }
                }
                foreach (MMDevice d in en.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
                {
                    string name = d.FriendlyName;
                    try
                    {
                        var v = d.AudioEndpointVolume;
                        Console.WriteLine("IN   " + name + "  vol=" + (v.MasterVolumeLevelScalar * 100).ToString("0") + "% mute=" + v.Mute);
                    }
                    catch
                    {
                        Console.WriteLine("IN   " + name);
                    }
                }
            }
        }
    }
}
