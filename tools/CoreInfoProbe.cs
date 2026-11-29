using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace RetroTool
{
    /// <summary>只读探测：核心名称/版本 + retro_get_input_descriptors 的按钮描述。</summary>
    internal static class CoreInfoProbe
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct SystemInfo
        {
            public IntPtr library_name;
            public IntPtr library_version;
            public IntPtr valid_extensions;
            public bool need_fullpath;
            public bool block_extract;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct InputDescriptor
        {
            public uint port;
            public uint device;
            public uint index;
            public uint id;
            public IntPtr description;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate bool EnvironmentFn(uint cmd, IntPtr data);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void VoidFn();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void VideoFn(IntPtr data, uint width, uint height, IntPtr pitch);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void AudioFn(short left, short right);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate UIntPtr InputPollFn();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate short InputStateFn(uint port, uint device, uint index, uint id);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibrary(string path);
        [DllImport("kernel32.dll")]
        private static extern IntPtr GetProcAddress(IntPtr h, string name);
        [DllImport("kernel32.dll")]
        private static extern bool FreeLibrary(IntPtr h);

        private static bool Env(uint cmd, IntPtr data) { return false; }
        private static void Void() { }
        private static void Video(IntPtr d, uint w, uint h, IntPtr p) { }
        private static void Audio(short l, short r) { }
        private static UIntPtr Poll() { return UIntPtr.Zero; }
        private static short Input(uint p, uint d, uint i, uint id) { return 0; }

        [STAThread]
        private static void Main(string[] args)
        {
            try { Run(args); }
            catch (Exception ex) { Console.WriteLine("[error] " + ex.GetType().Name + ": " + ex.Message); }
        }

        private static void Run(string[] args)
        {
            if (args.Length < 1) { Console.WriteLine("usage: CoreInfoProbe <core.dll>"); return; }
            IntPtr h = LoadLibrary(Path.GetFullPath(args[0]));
            if (h == IntPtr.Zero) { Console.WriteLine("load failed " + Marshal.GetLastWin32Error()); return; }
            try
            {
                var env = new EnvironmentFn(Env);
                var init = (VoidFn)Marshal.GetDelegateForFunctionPointer(GetProcAddress(h, "retro_init"), typeof(VoidFn));
                var getInfo = (GetSystemInfoFn)Marshal.GetDelegateForFunctionPointer(GetProcAddress(h, "retro_get_system_info"), typeof(GetSystemInfoFn));
                IntPtr descPtr = GetProcAddress(h, "retro_get_input_descriptors");
                GetInputDescriptorsFn getDesc = descPtr == IntPtr.Zero ? null :
                    (GetInputDescriptorsFn)Marshal.GetDelegateForFunctionPointer(descPtr, typeof(GetInputDescriptorsFn));

                var setEnv = (SetEnvFn)Marshal.GetDelegateForFunctionPointer(GetProcAddress(h, "retro_set_environment"), typeof(SetEnvFn));
                var setVideo = (SetVideoFn)Marshal.GetDelegateForFunctionPointer(GetProcAddress(h, "retro_set_video_refresh"), typeof(SetVideoFn));
                var setAudio = (SetAudioFn)Marshal.GetDelegateForFunctionPointer(GetProcAddress(h, "retro_set_audio_sample"), typeof(SetAudioFn));
                var setInputPoll = (SetInputPollFn)Marshal.GetDelegateForFunctionPointer(GetProcAddress(h, "retro_set_input_poll"), typeof(SetInputPollFn));
                var setInputState = (SetInputStateFn)Marshal.GetDelegateForFunctionPointer(GetProcAddress(h, "retro_set_input_state"), typeof(SetInputStateFn));

                setEnv(env);
                SystemInfo si;
                getInfo(out si);
                Console.WriteLine("name=" + Ptr(si.library_name));
                Console.WriteLine("version=" + Ptr(si.library_version));
                Console.WriteLine("ext=" + Ptr(si.valid_extensions));

                if (getDesc == null) { Console.WriteLine("no descriptors API"); return; }
                IntPtr p = getDesc();
                if (p == IntPtr.Zero) { Console.WriteLine("no descriptors"); return; }
                int size = Marshal.SizeOf(typeof(InputDescriptor));
                for (int i = 0; i < 256; i++)
                {
                    InputDescriptor d = (InputDescriptor)Marshal.PtrToStructure(p + i * size, typeof(InputDescriptor));
                    if (d.description == IntPtr.Zero) break;
                    Console.WriteLine(string.Format("port={0} dev={1} index={2} id={3} : {4}",
                        d.port, d.device, d.index, d.id, Ptr(d.description)));
                }
            }
            finally { FreeLibrary(h); }
        }

        private static string Ptr(IntPtr p)
        {
            return p == IntPtr.Zero ? "" : (Marshal.PtrToStringAnsi(p) ?? "");
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void GetSystemInfoFn(out SystemInfo info);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr GetInputDescriptorsFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SetEnvFn(EnvironmentFn f);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SetVideoFn(VideoFn f);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SetAudioFn(AudioFn f);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SetInputPollFn(InputPollFn f);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SetInputStateFn(InputStateFn f);
    }
}
