using System;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>把音量提示音导出成 WAV，方便在改音色时用耳朵对比。</summary>
    internal static class ChimePreview
    {
        private static void Main(string[] args)
        {
            string path = args.Length > 0 ? args[0] : "chime-preview.wav";
            int rate = 44100;
            short[] samples = AudioPlayer.BuildChime(rate);
            int frames = samples.Length / 2;

            short peak = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                short a = samples[i];
                if (a < 0) a = (short)-a;
                if (a > peak) peak = a;
            }

            using (FileStream fs = File.Create(path))
            using (BinaryWriter w = new BinaryWriter(fs))
            {
                int dataBytes = samples.Length * 2;
                w.Write(Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + dataBytes);
                w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt "));
                w.Write(16);
                w.Write((short)1);
                w.Write((short)2);
                w.Write(rate);
                w.Write(rate * 4);
                w.Write((short)4);
                w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data"));
                w.Write(dataBytes);
                for (int i = 0; i < samples.Length; i++)
                {
                    w.Write(samples[i]);
                }
            }

            Console.WriteLine("wrote " + Path.GetFullPath(path));
            Console.WriteLine("frames=" + frames + " ms=" + (frames * 1000 / rate) + " peak=" + peak);
        }
    }
}
