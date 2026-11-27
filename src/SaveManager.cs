using System;
using System.IO;
using System.Text;

namespace RetroTool
{
    internal static class SaveManager
    {
        public static string Sanitize(string name)
        {
            if (string.IsNullOrEmpty(name)) return "unknown";

            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                bool bad = false;
                for (int j = 0; j < invalid.Length; j++)
                {
                    if (invalid[j] == c)
                    {
                        bad = true;
                        break;
                    }
                }
                sb.Append(bad ? '_' : c);
            }

            string s = sb.ToString().Trim();
            if (s.Length == 0) s = "unknown";
            if (s.Length > 80) s = s.Substring(0, 80);
            return s;
        }

        public static string StateDirectory(string root, string platform, string game)
        {
            return Path.Combine(root, "State", Sanitize(platform), Sanitize(game));
        }

        public static string NativeDirectory(string root, string platform, string game)
        {
            return Path.Combine(root, "Native", Sanitize(platform), Sanitize(game));
        }

        public static string StatePath(string root, string platform, string game, int slot)
        {
            return Path.Combine(StateDirectory(root, platform, game), string.Format("slot_{0:00}.rhs", slot));
        }

        public static void WriteState(string path, byte[] data, string core, string coreVersion,
                                      string platform, string game, string romPath, int slot)
        {
            string dir = Path.GetDirectoryName(path);
            Directory.CreateDirectory(dir);

            StringBuilder meta = new StringBuilder();
            meta.Append("core=").Append(core).Append('\n');
            meta.Append("core_version=").Append(coreVersion).Append('\n');
            meta.Append("platform=").Append(platform).Append('\n');
            meta.Append("game=").Append(game).Append('\n');
            meta.Append("rom=").Append(romPath).Append('\n');
            meta.Append("slot=").Append(slot).Append('\n');
            meta.Append("saved_at=").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append('\n');

            byte[] metaBytes = Encoding.UTF8.GetBytes(meta.ToString());

            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (BinaryWriter bw = new BinaryWriter(fs))
            {
                bw.Write(new byte[] { (byte)'R', (byte)'H', (byte)'S', (byte)'1' });
                bw.Write((uint)1);
                bw.Write((uint)metaBytes.Length);
                bw.Write(metaBytes);
                bw.Write(data);
            }
        }

        public static byte[] ReadState(string path)
        {
            if (!File.Exists(path)) return null;

            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read))
            using (BinaryReader br = new BinaryReader(fs))
            {
                byte[] magic = br.ReadBytes(4);
                if (magic.Length != 4 || magic[0] != (byte)'R' || magic[1] != (byte)'H' ||
                    magic[2] != (byte)'S' || magic[3] != (byte)'1')
                {
                    throw new Exception("不是有效的 .rhs 存档文件：" + path);
                }

                uint version = br.ReadUInt32();
                if (version != 1)
                {
                    throw new Exception("不支持的存档版本：" + version);
                }

                uint metaLen = br.ReadUInt32();
                br.ReadBytes((int)metaLen);

                long remain = fs.Length - fs.Position;
                if (remain <= 0)
                {
                    throw new Exception("存档数据为空：" + path);
                }

                return br.ReadBytes((int)remain);
            }
        }
    }
}
