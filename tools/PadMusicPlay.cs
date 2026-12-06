using System;
using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace RetroTool
{
    /// <summary>
    /// 用 DualSense 手柄扬声器播放一个音频文件（娱乐/验收用）。
    /// 走的是和游戏音频完全相同的链路：解码 → 48k 立体声 16bit → Opus(CELT) → HID 0x36。
    ///
    /// 用法：PadMusicPlay.exe &lt;文件&gt; [最多秒数]
    ///   FLAC/MP3/WAV 都由 Windows Media Foundation 解码（NAudio 的 MediaFoundationReader）。
    /// </summary>
    internal static class PadMusicPlay
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.WriteLine("用法: PadMusicPlay.exe <音频文件> [最多秒数]");
                return 1;
            }
            string path = args[0];
            double maxSecs = args.Length > 1 ? double.Parse(args[1]) : 0;
            if (!File.Exists(path)) { Console.WriteLine("找不到文件: " + path); return 2; }

            if (!DualSenseAudio.Instance.Enable())
            {
                Console.WriteLine("手柄音频打不开: " + DualSenseAudio.Instance.Status);
                return 3;
            }
            Console.WriteLine("手柄音频已打开: " + DualSenseAudio.Instance.Status);

            MediaFoundationReader reader;
            try { reader = new MediaFoundationReader(path); }
            catch (Exception ex) { Console.WriteLine("解码失败: " + ex.Message); return 4; }
            Console.WriteLine(string.Format("源: {0} Hz {1} ch, 时长 {2:hh\\:mm\\:ss}",
                reader.WaveFormat.SampleRate, reader.WaveFormat.Channels, reader.TotalTime));

            ISampleProvider sp = reader.ToSampleProvider();
            if (sp.WaveFormat.Channels == 1) sp = new MonoToStereoSampleProvider(sp);
            else if (sp.WaveFormat.Channels > 2)
            {
                /* 多声道：只取前两声道（够听个响，不做下混矩阵） */
                sp = new MultiplexingSampleProvider(new[] { sp }, 2);
                ((MultiplexingSampleProvider)sp).ConnectInputToOutput(0, 0);
                ((MultiplexingSampleProvider)sp).ConnectInputToOutput(0, 1);
            }
            var rs = new WdlResamplingSampleProvider(sp, 48000);

            const int BlockFrames = 512;   // 与 DualSenseAudio 的节奏一致（约 10.67ms）
            float[] fbuf = new float[BlockFrames * 2];
            short[] sbuf = new short[BlockFrames * 2];
            /* 手柄喇叭小、音量有限：给个增益（PAD_MUSIC_GAIN，默认 3.0），带软限幅 */
            double gain = 1.0;   /* 真正的增益/限幅在 DualSenseAudio.PreProcess 里做，这里保持直通 */
            string g = Environment.GetEnvironmentVariable("PAD_MUSIC_GAIN");
            if (!string.IsNullOrEmpty(g)) double.TryParse(g, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out gain);
            if (gain < 1.0) gain = 1.0;
            if (gain > 12.0) gain = 12.0;
            Console.WriteLine("增益 x" + gain.ToString("0.0"));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            double sentFrames = 0;
            long peak = 0;
            double played = 0;
            while (true)
            {
                int got = rs.Read(fbuf, 0, fbuf.Length);
                if (got <= 0) break;
                int frames = got / 2;
                for (int i = 0; i < frames * 2; i++)
                {
                    float x = Math.Max(-1f, Math.Min(1f, fbuf[i] * (float)gain));
                    int v = (int)(x * 32767);
                    sbuf[i] = (short)v;
                    if (Math.Abs(v) > peak) peak = Math.Abs(v);
                }
                DualSenseAudio.Instance.Push(sbuf, frames);
                sentFrames += frames;
                played = sentFrames / 48000.0;
                if (maxSecs > 0 && played >= maxSecs) break;
                /* 按实时节奏喂（不然会把环形缓冲灌满，音频就会跳） */
                double targetMs = played * 1000.0;
                double waitMs = targetMs - sw.Elapsed.TotalMilliseconds;
                if (waitMs > 1) System.Threading.Thread.Sleep((int)waitMs);
                if ((long)sentFrames % (48000 * 15) < BlockFrames)
                {
                    Console.WriteLine(string.Format("  {0:0.0}s 已送 {1} 帧 峰值 {2}", played, (long)sentFrames, peak));
                }
            }
            /* 让环形缓冲里的尾巴播完 */
            System.Threading.Thread.Sleep(600);
            DualSenseAudio.Instance.Disable();
            reader.Dispose();
            Console.WriteLine(string.Format("完成：{0:0.0}s 音频，峰值 {1}", played, peak));
            return 0;
        }
    }
}
