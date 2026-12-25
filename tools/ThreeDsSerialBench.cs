using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;

namespace RetroTool
{
    /// <summary>
    /// 测 3DS（Azahar）核心 retro_serialize_size / retro_serialize 的耗时与状态大小，
    /// 用来判断倒带快照为什么会卡顿。
    /// 用法：ThreeDsSerialBench.exe &lt;core.dll&gt; &lt;game.cxi&gt; [frames] [samples] [--old3ds]
    /// </summary>
    internal static class ThreeDsSerialBench
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr FastSaveFn(out UIntPtr size, out int ms);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        private delegate bool FastLoadFn(IntPtr data, UIntPtr size);

        private static void Main(string[] args)
        {
            List<string> a = new List<string>(args);
            bool testFast = a.Remove("--fast");
            bool old3ds = a.Remove("--old3ds");
            if (a.Count < 2) { Console.WriteLine("usage: ThreeDsSerialBench <core> <cxi> [frames] [samples] [--old3ds]"); return; }
            int frames = a.Count > 2 ? int.Parse(a[2]) : 180;
            int samples = a.Count > 3 ? int.Parse(a[3]) : 5;

            LibretroCore c = new LibretroCore();
            c.UseAudio = false;
            c.Platform = RetroPlatform.ThreeDS;
            c.SystemDirectory = @"C:\Users\wxj85\Desktop\RetroTool\cores\NINTENDO_3DS\bios";
            c.SaveDirectory = Path.Combine(Path.GetTempPath(), "threeds-serial-bench");
            c.Load(a[0]);
            c.Init();
            if (old3ds) c.SetCoreOption("citra_is_new_3ds", "Old 3DS");
            if (!c.LoadGame(a[1])) { Console.WriteLine("game load failed"); return; }
            for (int i = 0; i < frames; i++) c.Run();
            Console.WriteLine("frames=" + frames + " old3ds=" + old3ds + " serializeSize=" + c.SerializeSize);

            for (int n = 0; n < samples; n++)
            {
                double baseWs = Process.GetCurrentProcess().WorkingSet64 / 1048576.0;
                bool sampling = true;
                double peakWs = baseWs;
                double peakAtMs = 0;
                Stopwatch timeline = Stopwatch.StartNew();
                Thread sampler = new Thread(delegate()
                {
                    while (sampling)
                    {
                        double ws = Process.GetCurrentProcess().WorkingSet64 / 1048576.0;
                        if (ws > peakWs) { peakWs = ws; peakAtMs = timeline.Elapsed.TotalMilliseconds; }
                        Thread.Sleep(2);
                    }
                });
                sampler.IsBackground = true;
                sampler.Start();
                Stopwatch sw = Stopwatch.StartNew();
                byte[] raw = c.Serialize();
                sw.Stop();
                sampling = false;
                try { sampler.Join(200); } catch { }
                long sz = raw == null ? 0 : raw.Length;
                Stopwatch zip = Stopwatch.StartNew();
                byte[] packed = null;
                if (raw != null)
                {
                    using (MemoryStream ms = new MemoryStream())
                    {
                        using (DeflateStream ds = new DeflateStream(ms, CompressionMode.Compress, true))
                            ds.Write(raw, 0, raw.Length);
                        packed = ms.ToArray();
                    }
                }
                zip.Stop();
                double unMs = 0;
                if (raw != null)
                {
                    Stopwatch usw = Stopwatch.StartNew();
                    bool ok = c.Unserialize(raw);
                    usw.Stop();
                    unMs = usw.Elapsed.TotalMilliseconds;
                    if (!ok) unMs = -1;
                }
                Console.WriteLine("n=" + n +
                    " rawMs=" + sw.Elapsed.TotalMilliseconds.ToString("0.0") +
                    " raw_size=" + sz +
                    " wsBase=" + baseWs.ToString("0") + "MB" +
                    " wsPeak=" + peakWs.ToString("0") + "MB@" + peakAtMs.ToString("0") + "ms" +
                    " zipMs=" + zip.Elapsed.TotalMilliseconds.ToString("0.0") +
                    " zip_size=" + (packed == null ? 0 : packed.Length) +
                    " unserializeMs=" + unMs.ToString("0.0"));
            }

            if (testFast)
            {
                IntPtr mod = LoadLibraryW(a[0]);
                IntPtr pSave = GetProcAddress(mod, "retro_fast_state_save");
                IntPtr pLoad = GetProcAddress(mod, "retro_fast_state_load");
                Console.WriteLine("fastExports save=" + (pSave != IntPtr.Zero) + " load=" + (pLoad != IntPtr.Zero));
                if (pSave != IntPtr.Zero && pLoad != IntPtr.Zero)
                {
                    FastSaveFn fastSave = (FastSaveFn)Marshal.GetDelegateForFunctionPointer(pSave, typeof(FastSaveFn));
                    FastLoadFn fastLoad = (FastLoadFn)Marshal.GetDelegateForFunctionPointer(pLoad, typeof(FastLoadFn));
                    byte[] blob = null;
                    for (int i = 0; i < 3; i++)
                    {
                        UIntPtr sz; int internalMs;
                        Stopwatch sw = Stopwatch.StartNew();
                        IntPtr p = fastSave(out sz, out internalMs);
                        sw.Stop();
                        long n = (long)sz.ToUInt64();
                        Console.WriteLine("fastSave i=" + i + " callMs=" + sw.Elapsed.TotalMilliseconds.ToString("0.00") +
                            " internalMs=" + internalMs + " size=" + n);
                        if (p != IntPtr.Zero && n > 0)
                        {
                            blob = new byte[n];
                            Marshal.Copy(p, blob, 0, (int)n);
                        }
                        for (int f = 0; f < 30; f++) c.Run();
                    }
                    if (blob != null)
                    {
                        for (int f = 0; f < 30; f++) c.Run();
                        byte[] pixels = null;
                        int w, h, stride;
                        pixels = c.CopyFramePixels(ref pixels, out w, out h, out stride);
                        byte[] hashBefore;
                        using (SHA256 sha = SHA256.Create()) hashBefore = sha.ComputeHash(pixels, 0, pixels.Length);
                        IntPtr native = Marshal.AllocHGlobal(blob.Length);
                        Marshal.Copy(blob, 0, native, blob.Length);
                        Stopwatch lsw = Stopwatch.StartNew();
                        bool ok = fastLoad(native, new UIntPtr((uint)blob.Length));
                        lsw.Stop();
                        Marshal.FreeHGlobal(native);
                        Console.WriteLine("fastLoad ok=" + ok + " callMs=" + lsw.Elapsed.TotalMilliseconds.ToString("0.00") +
                            " blobSize=" + blob.Length);
                        for (int f = 0; f < 60; f++) c.Run();
                        byte[] pixels2 = null;
                        pixels2 = c.CopyFramePixels(ref pixels2, out w, out h, out stride);
                        byte[] hashAfter;
                        using (SHA256 sha = SHA256.Create()) hashAfter = sha.ComputeHash(pixels2, 0, pixels2.Length);
                        int diff = 0;
                        if (pixels.Length != pixels2.Length)
                        {
                            diff = -1;
                        }
                        else
                        {
                            for (int i = 0; i < pixels.Length; i++)
                                if (pixels[i] != pixels2[i]) diff++;
                        }
                        Console.WriteLine("frameAfter60Frames equal=" + (diff == 0) + " diffBytes=" + diff +
                            " size=" + w + "x" + h + " hashBefore=" + BitConverter.ToString(hashBefore).Replace("-", "").Substring(0, 8) +
                            " hashAfter=" + BitConverter.ToString(hashAfter).Replace("-", "").Substring(0, 8));
                    }
                }
            }
            c.Dispose();
        }
    }
}
