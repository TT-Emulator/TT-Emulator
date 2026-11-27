using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;
using NAudio.Wave;

namespace RetroTool
{
    internal static class LatencyProbe
    {
        [STAThread]
        private static void Main()
        {
            TimerResolution.Begin();
            try
            {
                Run();
            }
            catch (Exception ex)
            {
                Console.WriteLine("[error] " + ex.Message);
            }
            finally
            {
                TimerResolution.End();
            }
        }

        private static void Run()
        {
            List<float> recorded = new List<float>();
            object gate = new object();
            Stopwatch sw = Stopwatch.StartNew();
            double lastEventMs = 0;

            WasapiLoopbackCapture capture = new WasapiLoopbackCapture();
            WaveFormat fmt = capture.WaveFormat;
            int sampleRate = fmt.SampleRate;
            int channels = fmt.Channels;
            bool isFloat = fmt.Encoding == WaveFormatEncoding.IeeeFloat && fmt.BitsPerSample == 32;
            bool isPcm16 = fmt.Encoding == WaveFormatEncoding.Pcm && fmt.BitsPerSample == 16;

            Console.WriteLine(string.Format("capture: {0} Hz, {1} ch, {2} {3}-bit",
                sampleRate, channels, fmt.Encoding, fmt.BitsPerSample));

            if (!isFloat && !isPcm16)
            {
                Console.WriteLine("unsupported capture format");
                return;
            }

            capture.DataAvailable += delegate(object sender, WaveInEventArgs a)
            {
                lock (gate)
                {
                    if (isFloat)
                    {
                        int n = a.BytesRecorded / 4;
                        for (int i = 0; i + channels <= n; i += channels)
                        {
                            float sum = 0f;
                            for (int c = 0; c < channels; c++)
                            {
                                sum += BitConverter.ToSingle(a.Buffer, (i + c) * 4);
                            }
                            recorded.Add(sum / channels);
                        }
                    }
                    else
                    {
                        int n = a.BytesRecorded / 2;
                        for (int i = 0; i + channels <= n; i += channels)
                        {
                            float sum = 0f;
                            for (int c = 0; c < channels; c++)
                            {
                                sum += BitConverter.ToInt16(a.Buffer, (i + c) * 2) / 32768f;
                            }
                            recorded.Add(sum / channels);
                        }
                    }
                }

                lastEventMs = sw.Elapsed.TotalMilliseconds;
            };

            capture.StartRecording();
            Thread.Sleep(500);

            AudioPlayer audio = new AudioPlayer();
            audio.Open(48000);

            double playMs = sw.Elapsed.TotalMilliseconds;
            short[] click = MakeClick(48000, 60);
            audio.Write(click, click.Length / 2);

            Thread.Sleep(900);
            capture.StopRecording();
            audio.Dispose();
            Thread.Sleep(150);

            float[] data;
            lock (gate)
            {
                data = recorded.ToArray();
            }

            if (data.Length == 0)
            {
                Console.WriteLine("no audio captured");
                return;
            }

            double durationMs = data.Length * 1000.0 / sampleRate;
            double captureStartMs = lastEventMs - durationMs;
            if (captureStartMs < 0) captureStartMs = 0;
            double playRelMs = playMs - captureStartMs;

            float max = 0f;
            int maxIndex = 0;
            for (int i = 0; i < data.Length; i++)
            {
                float a = Math.Abs(data[i]);
                if (a > max) { max = a; maxIndex = i; }
            }

            Console.WriteLine(string.Format("captured {0:0.0} ms, start offset {1:0.0} ms, peak {2:0.00} at {3:0.0} ms",
                durationMs, captureStartMs, max, maxIndex * 1000.0 / sampleRate));
            Console.WriteLine(string.Format("play at {0:0.0} ms (relative to recording)", playRelMs));

            int searchStart = Math.Max(0, (int)((playRelMs - 80.0) * sampleRate / 1000.0));
            int onset = -1;

            for (int i = searchStart; i + 3 < data.Length; i++)
            {
                if (Math.Abs(data[i]) > 0.08f &&
                    Math.Abs(data[i + 1]) > 0.08f &&
                    Math.Abs(data[i + 2]) > 0.08f)
                {
                    onset = i;
                    break;
                }
            }

            if (onset < 0)
            {
                Console.WriteLine("click not detected");
                SavePlot(data, playRelMs, -1, durationMs, "latency-probe.png");
                return;
            }

            double onsetRelMs = onset * 1000.0 / sampleRate;
            double delay = onsetRelMs - playRelMs;

            Console.WriteLine(string.Format("onset at {0:0.0} ms (relative to recording)", onsetRelMs));
            Console.WriteLine(string.Format("software latency: {0:0.0} ms", delay));

            SavePlot(data, playRelMs, onsetRelMs, durationMs, "latency-probe.png");
            Console.WriteLine("plot: latency-probe.png");
        }

        private static short[] MakeClick(int rate, int ms)
        {
            int frames = rate * ms / 1000;
            short[] buf = new short[frames * 2];
            int fade = rate / 500;

            for (int i = 0; i < frames; i++)
            {
                double t = (double)i / rate;
                double env = 1.0;
                if (i < fade) env = (double)i / fade;
                if (i > frames - fade) env = (double)(frames - i) / fade;
                short s = (short)(Math.Sin(2.0 * Math.PI * 1200.0 * t) * 12000.0 * env);
                buf[i * 2] = s;
                buf[i * 2 + 1] = s;
            }
            return buf;
        }

        private static void SavePlot(float[] data, double playMs, double onsetMs, double durationMs, string path)
        {
            int w = 1200;
            int h = 320;
            int mid = h / 2;

            float max = 0.01f;
            for (int i = 0; i < data.Length; i++)
            {
                float a = Math.Abs(data[i]);
                if (a > max) max = a;
            }

            using (Bitmap bmp = new Bitmap(w, h))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);

                using (Pen pen = new Pen(Color.SteelBlue, 1f))
                {
                    for (int x = 0; x < w; x++)
                    {
                        int s0 = (int)((double)x / w * data.Length);
                        int s1 = (int)((double)(x + 1) / w * data.Length);
                        if (s1 > data.Length) s1 = data.Length;
                        if (s1 <= s0) s1 = s0 + 1;

                        float mn = 0f;
                        float mx = 0f;
                        for (int i = s0; i < s1 && i < data.Length; i++)
                        {
                            if (data[i] < mn) mn = data[i];
                            if (data[i] > mx) mx = data[i];
                        }

                        int y0 = mid - (int)(mx / max * (mid - 12));
                        int y1 = mid - (int)(mn / max * (mid - 12));
                        g.DrawLine(pen, x, y0, x, y1);
                    }
                }

                DrawMarker(g, w, h, playMs, durationMs, Color.Red);
                if (onsetMs >= 0)
                {
                    DrawMarker(g, w, h, onsetMs, durationMs, Color.ForestGreen);
                }

                using (Font font = new Font("Consolas", 12f))
                {
                    string text;
                    if (onsetMs >= 0)
                    {
                        text = string.Format("play {0:0.0} ms   onset {1:0.0} ms   delay {2:0.0} ms",
                            playMs, onsetMs, onsetMs - playMs);
                    }
                    else
                    {
                        text = "click not detected";
                    }
                    g.DrawString(text, font, Brushes.Black, 10, 8);
                }

                bmp.Save(path, ImageFormat.Png);
            }
        }

        private static void DrawMarker(Graphics g, int w, int h, double ms, double durationMs, Color color)
        {
            if (durationMs <= 0) return;
            int x = (int)(ms / durationMs * w);
            if (x < 0) x = 0;
            if (x >= w) x = w - 1;
            using (Pen pen = new Pen(color, 2f))
            {
                g.DrawLine(pen, x, 0, x, h);
            }
        }
    }
}
