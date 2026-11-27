using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Reflection;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// 外设（6 轴 / 模拟摇杆 / 麦克风）离线验收（不需要游戏）：
    ///   1) 模拟摇杆：按住方向键/设置数值后，OnInputState(ANALOG) 返回对应值；
    ///   2) 6 轴：SetMotion 后 get_input 返回同样的值，enable/disable 状态正确；
    ///   3) 麦克风：none/static/noise 三种源生成的样本符合预期（静音=0、底噪小、噪声大）。
    /// </summary>
    internal static class PeripheralTest
    {
        private static string _report;
        private static int _fail;
        private static readonly BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;

        private static void Check(bool ok, string name)
        {
            _report += (ok ? "[ok]   " : "[FAIL] ") + name + "\r\n";
            if (!ok) _fail++;
        }

        [STAThread]
        private static void Main()
        {
            try
            {
                using (LibretroCore core = new LibretroCore())
                {
                    CheckAnalog(core);
                    CheckMotion(core);
                    CheckMic(core);
                }
                CheckMainFormWiring();
                CheckCamera();
            }
            catch (Exception ex)
            {
                _report += "[error] " + ex + "\r\n";
                _fail++;
            }

            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "peripheral-report.txt"),
                _report, Encoding.UTF8);
            Console.Write(_report);
            Console.WriteLine(_fail == 0 ? "[done] all ok" : "[done] failures: " + _fail);
            Environment.ExitCode = _fail == 0 ? 0 : 1;
        }

        private static short Input(LibretroCore core, uint device, uint index, uint id)
        {
            MethodInfo m = typeof(LibretroCore).GetMethod("OnInputState", Flags);
            return (short)m.Invoke(core, new object[] { 0u, device, index, id });
        }

        private static void CheckAnalog(LibretroCore core)
        {
            /* 先清零（SetAnalog(0,0,0,0)）再按方向键：模拟摇杆应满偏 */
            core.SetAnalog(0, 0, 0, 0);
            core.SetButton(7, true);   // RIGHT (id 7)
            short ax = Input(core, 5, 0, 0);
            core.SetButton(7, false);
            Check(ax == 32767, "按右键 → 左摇杆 X 满偏（" + ax + "）");

            core.SetButton(4, true);   // UP
            short ay = Input(core, 5, 0, 1);
            core.SetButton(4, false);
            Check(ay == -32767, "按上键 → 左摇杆 Y = -32767（" + ay + "）");

            core.SetButton(6, true);
            core.SetButton(5, true);
            short lx = Input(core, 5, 0, 0);
            short ly = Input(core, 5, 0, 1);
            core.SetButton(6, false);
            core.SetButton(5, false);
            Check(lx == -32767 && ly == 32767, "按左下 → 摇杆左下（" + lx + "," + ly + "）");

            core.SetAnalog(12000, -8000, 3000, -2000);
            Check(Input(core, 5, 0, 0) == 12000 && Input(core, 5, 0, 1) == -8000,
                "显式 SetAnalog 优先（" + Input(core, 5, 0, 0) + "," + Input(core, 5, 0, 1) + "）");
            Check(Input(core, 5, 1, 0) == 3000 && Input(core, 5, 1, 1) == -2000, "右摇杆（C 摇杆）可独立设置");
            core.SetAnalog(0, 0, 0, 0);
        }

        private static void CheckMotion(LibretroCore core)
        {
            core.SetMotion(0.1f, -0.9f, 0.2f, 0.3f, -0.4f, 0.5f);
            MethodInfo get = typeof(LibretroCore).GetMethod("SensorGetInput", Flags);
            Check((float)get.Invoke(core, new object[] { 0u, 0u }) == 0.1f, "加速度 X 读取");
            Check((float)get.Invoke(core, new object[] { 0u, 1u }) == -0.9f, "加速度 Y 读取");
            Check((float)get.Invoke(core, new object[] { 0u, 2u }) == 0.2f, "加速度 Z 读取");
            Check((float)get.Invoke(core, new object[] { 0u, 3u }) == 0.3f, "陀螺仪 X 读取");
            Check((float)get.Invoke(core, new object[] { 0u, 4u }) == -0.4f, "陀螺仪 Y 读取");
            Check((float)get.Invoke(core, new object[] { 0u, 5u }) == 0.5f, "陀螺仪 Z 读取");

            MethodInfo set = typeof(LibretroCore).GetMethod("SensorSetState", Flags);
            Check((bool)set.Invoke(core, new object[] { 0u, 0, 60u }), "开启加速度计成功");
            Check(core.SensorAccelEnabled, "加速度计状态已开启");
            Check((bool)set.Invoke(core, new object[] { 0u, 2, 60u }), "开启陀螺仪成功");
            Check(core.SensorGyroEnabled, "陀螺仪状态已开启");
            Check((bool)set.Invoke(core, new object[] { 0u, 1, 0u }), "关闭加速度计成功");
            Check(!core.SensorAccelEnabled, "加速度计状态已关闭");
        }

        private static void CheckMic(LibretroCore core)
        {
            core.MicrophoneSource = LibretroCore.MicSource.None;
            short[] none = core.ReadMicSamplesForTest(512);
            int maxNone = MaxAbs(none);
            Check(maxNone == 0, "麦克风=关：输出静音（峰值 " + maxNone + "）");

            core.MicrophoneSource = LibretroCore.MicSource.Static;
            short[] st = core.ReadMicSamplesForTest(512);
            int maxSt = MaxAbs(st);
            Check(maxSt > 0 && maxSt < 500, "麦克风=底噪：有小幅噪声（峰值 " + maxSt + "）");

            core.MicrophoneSource = LibretroCore.MicSource.Noise;
            short[] nz = core.ReadMicSamplesForTest(512);
            int maxNz = MaxAbs(nz);
            Check(maxNz > maxSt, "麦克风=噪声/吹气：幅度更大（峰值 " + maxNz + " > " + maxSt + "）");
            core.MicrophoneSource = LibretroCore.MicSource.None;
        }

        private static void CheckCamera()
        {
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch");
                Directory.CreateDirectory(dir);
                string jpg1 = Path.Combine(dir, "cam-a.jpg");
                string jpg2 = Path.Combine(dir, "cam-b.jpg");
                using (Bitmap a = new Bitmap(64, 48)) { using (Graphics g = Graphics.FromImage(a)) g.Clear(Color.Red); a.Save(jpg1, System.Drawing.Imaging.ImageFormat.Jpeg); }
                using (Bitmap b = new Bitmap(64, 48)) { using (Graphics g = Graphics.FromImage(b)) g.Clear(Color.Blue); b.Save(jpg2, System.Drawing.Imaging.ImageFormat.Jpeg); }

                byte[] j1 = File.ReadAllBytes(jpg1);
                byte[] j2 = File.ReadAllBytes(jpg2);
                byte[] mpo = new byte[j1.Length + j2.Length];
                Array.Copy(j1, mpo, j1.Length);
                Array.Copy(j2, 0, mpo, j1.Length, j2.Length);
                string mpoPath = Path.Combine(dir, "cam-3d.mpo");
                File.WriteAllBytes(mpoPath, mpo);

                System.Collections.IList frames = (System.Collections.IList)typeof(LibretroCore)
                    .GetMethod("SplitMpo", BindingFlags.NonPublic | BindingFlags.Static)
                    .Invoke(null, new object[] { mpoPath });
                Check(frames != null && frames.Count == 2, "3DS 3D 照片（MPO）能拆出左右 2 张（" + (frames == null ? 0 : frames.Count) + "）");
                if (frames != null) foreach (Bitmap b in frames) b.Dispose();

                using (LibretroCore core = new LibretroCore())
                {
                    core.CameraImagePath = jpg1;
                    Check(Path.GetFileName(core.CameraImagePath) == "cam-a.jpg", "摄像头图片路径设置");
                    core.CameraImagePath = mpoPath;
                    Check(Path.GetFileName(core.CameraImagePath) == "cam-3d.mpo", "MPO 也能作为摄像头图片");
                    core.CameraImagePath = "";
                }
            }
            catch (Exception ex)
            {
                Check(false, "摄像头上传检查失败：" + ex.Message);
            }
        }

        private static void CheckMainFormWiring()
        {
            string cfg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "settings.txt");
            string backup = File.Exists(cfg) ? File.ReadAllText(cfg) : "";
            try
            {
                string patched = System.Text.RegularExpressions.Regex.Replace(backup, "(?m)^micsrc=.*$", "micsrc=noise");
                patched = System.Text.RegularExpressions.Regex.Replace(patched, "(?m)^motion3d=.*$", "motion3d=Off");
                if (!patched.Contains("micsrc=")) patched += "\r\nmicsrc=noise\r\n";
                if (!patched.Contains("motion3d=")) patched += "\r\nmotion3d=Off\r\n";
                File.WriteAllText(cfg, patched);

                using (MainForm f = new MainForm(null, null, true, null, null, 0, true))
                {
                    BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                    Check((string)typeof(MainForm).GetField("_micSource", flags).GetValue(f) == "noise",
                        "设置文件里的 micsrc=noise 被读入");
                    Check(!(bool)typeof(MainForm).GetField("_motion3d", flags).GetValue(f),
                        "设置文件里的 motion3d=Off 被读入");

                    bool hasPeriph = false, hasMic = false;
                    foreach (ToolStripItem top in f.MainMenuStrip.Items)
                    {
                        ToolStripMenuItem mi = top as ToolStripMenuItem;
                        if (mi == null) continue;
                        foreach (ToolStripItem sub in mi.DropDownItems)
                        {
                            ToolStripMenuItem s2 = sub as ToolStripMenuItem;
                            if (s2 == null) continue;
                            if (s2.Text == "3DS 外设") hasPeriph = true;
                            if (s2.Text == "3DS 外设")
                            {
                                foreach (ToolStripItem s3 in s2.DropDownItems)
                                {
                                    if ((s3 as ToolStripMenuItem) != null && s3.Text == "麦克风") hasMic = true;
                                }
                            }
                        }
                    }
                    Check(hasPeriph, "视图菜单里有“3DS 外设”");
                    Check(hasMic, "3DS 外设里有“麦克风”子菜单（关/底噪/噪声）");
                }
            }
            catch (Exception ex)
            {
                Check(false, "MainForm 外设接线检查失败：" + ex.Message);
            }
            finally
            {
                try { File.WriteAllText(cfg, backup); } catch { }
            }
        }

        private static int MaxAbs(short[] a)
        {
            int m = 0;
            foreach (short s in a)
            {
                int v = Math.Abs((int)s);
                if (v > m) m = v;
            }
            return m;
        }
    }
}
