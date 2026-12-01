using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using NAudio.Wave;

namespace RetroTool
{
    /// <summary>
    /// 调试模式音频取证：用 WASAPI loopback 录 **Windows 正在播放的声音**（默认输出设备的混音），
    /// 计算峰值/均方根/削波计数，并把最近约 2 秒的波形画成 PNG。
    /// 用途：没人看着时也能判断"游戏到底有没有出声、声音是否正常"。
    /// 注意：录的是默认输出设备；若把音频输出切到别的设备（例如手柄扬声器），这里就看不到。
    /// </summary>
    internal sealed class AudioScope : IDisposable
    {
        private WasapiLoopbackCapture _capture;
        private readonly object _gate = new object();
        private readonly List<float> _window = new List<float>(192000);
        private int _sampleRate = 48000;
        private int _channels = 2;
        private bool _isFloat;
        private bool _isPcm16;
        private bool _started;
        private int _pumpCount;

        public float PeakDb = -120f;
        public float RmsDb = -120f;
        public int ClipCount;
        public string Status = "未启动";
        /// <summary>是否已经抓到过非静音数据。</summary>
        public bool HeardSound;

        public void Start()
        {
            if (_started) return;
            _started = true;
            try
            {
                _capture = new WasapiLoopbackCapture();
                WaveFormat format = _capture.WaveFormat;
                _sampleRate = format.SampleRate;
                _channels = Math.Max(1, format.Channels);
                _isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32;
                _isPcm16 = format.Encoding == WaveFormatEncoding.Pcm && format.BitsPerSample == 16;
                if (!_isFloat && !_isPcm16)
                {
                    Status = "不支持的格式 " + format.Encoding + "/" + format.BitsPerSample;
                    _capture.Dispose();
                    _capture = null;
                    return;
                }
                _capture.DataAvailable += OnData;
                _capture.StartRecording();
                Status = _sampleRate + "Hz/" + _channels + "ch " + (_isFloat ? "float32" : "pcm16");
            }
            catch (Exception ex)
            {
                Status = "失败：" + ex.Message;
                _capture = null;
            }
        }

        private void OnData(object sender, WaveInEventArgs e)
        {
            if (e.BytesRecorded <= 0) return;
            int bps = _isFloat ? 4 : 2;
            int frames = e.BytesRecorded / (bps * _channels);
            lock (_gate)
            {
                for (int i = 0; i < frames; i++)
                {
                    float sum = 0f;
                    for (int c = 0; c < _channels; c++)
                    {
                        int offset = (i * _channels + c) * bps;
                        sum += _isFloat
                            ? BitConverter.ToSingle(e.Buffer, offset)
                            : BitConverter.ToInt16(e.Buffer, offset) / 32768f;
                    }
                    _window.Add(sum / _channels);
                }
                int maxKeep = _sampleRate * 2;
                if (_window.Count > maxKeep)
                {
                    _window.RemoveRange(0, _window.Count - maxKeep);
                }
            }
        }

        /// <summary>由 UI 线程定时调用：更新统计，按需写日志与波形图。</summary>
        public void Pump()
        {
            float peak = 0f;
            double sumSquares = 0;
            int count;
            int clips = 0;
            lock (_gate)
            {
                count = _window.Count;
                for (int i = 0; i < count; i++)
                {
                    float v = _window[i];
                    float a = v < 0 ? -v : v;
                    if (a > peak) peak = a;
                    if (a >= 0.999f) clips++;
                    sumSquares += (double)v * v;
                }
            }
            if (count > 0)
            {
                float rms = (float)Math.Sqrt(sumSquares / count);
                PeakDb = ToDb(peak);
                RmsDb = ToDb(rms);
                if (peak > 0.0005f) HeardSound = true;
            }
            ClipCount += clips;
            _pumpCount++;
            if (_pumpCount % 2 == 0)
            {
                AppendLog();
            }
            if (_pumpCount % 4 == 0)
            {
                WriteWaveform();
            }
        }

        private static float ToDb(float value)
        {
            if (value <= 0.0000001f) return -120f;
            return (float)(20.0 * Math.Log10(value));
        }

        private void AppendLog()
        {
            try
            {
                File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "audio-scope.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " peak=" + PeakDb.ToString("0.0") + "dBFS rms="
                    + RmsDb.ToString("0.0") + "dBFS clip=" + ClipCount + " heard=" + HeardSound
                    + " " + Status + Environment.NewLine);
            }
            catch
            {
            }
        }

        /// <summary>把最近约 2 秒波形画成 PNG（覆盖写，AI 截图时取最新一张）。</summary>
        public void WriteWaveform()
        {
            float[] samples;
            lock (_gate)
            {
                samples = _window.ToArray();
            }
            const int width = 720;
            const int height = 140;
            try
            {
                using (Bitmap bmp = new Bitmap(width, height, PixelFormat.Format24bppRgb))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Black);
                    using (Pen mid = new Pen(Color.FromArgb(70, 70, 70), 1f))
                    {
                        g.DrawLine(mid, 0, height / 2, width, height / 2);
                    }
                    if (samples.Length > 1)
                    {
                        using (Pen wave = new Pen(Color.FromArgb(0, 230, 0), 1f))
                        {
                            int step = Math.Max(1, samples.Length / width);
                            int half = height / 2 - 2;
                            for (int x = 0; x < width; x++)
                            {
                                int start = x * step;
                                if (start >= samples.Length) break;
                                float peak = 0f;
                                for (int i = start; i < Math.Min(start + step, samples.Length); i++)
                                {
                                    float a = samples[i] < 0 ? -samples[i] : samples[i];
                                    if (a > peak) peak = a;
                                }
                                /* 用 dB 刻度（-60dB..0dB → 0..满高）：音乐常常只有 -30dBFS，
                                   线性刻度下波形只有 1 像素高，等于看不见。 */
                                float db = peak <= 0.0000001f ? -60f : (float)(20.0 * Math.Log10(peak));
                                float norm = (db + 60f) / 60f;
                                if (norm < 0f) norm = 0f;
                                if (norm > 1f) norm = 1f;
                                int h = (int)Math.Round(norm * half);
                                if (h < 1) h = 1;
                                g.DrawLine(wave, x, height / 2 - h, x, height / 2 + h);
                            }
                        }
                    }
                    bmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "audio-scope.png"), ImageFormat.Png);
                }
            }
            catch
            {
            }
        }

        public void Stop()
        {
            try
            {
                if (_capture != null)
                {
                    _capture.DataAvailable -= OnData;
                    _capture.StopRecording();
                    _capture.Dispose();
                }
            }
            catch
            {
            }
            finally
            {
                _capture = null;
                _started = false;
                Status = "已停止";
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
