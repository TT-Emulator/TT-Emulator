using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// 光盘镜像识别回归：对 TestRoms 里每种真实样盘跑 Platforms.Detect，
    /// 打印证据（容器/卷标/根目录/匹配规则），并和期望机种逐项比对。
    ///
    /// 用法：DiscIdentifyTest.exe [TestRoms 根目录] [报告路径]
    /// 默认 TestRoms = 当前目录\TestRoms；报告默认 notes\reports\disc-identify-report.txt。
    /// </summary>
    internal static class DiscIdentifyTest
    {
        private sealed class Case
        {
            public string Relative;
            public RetroPlatform Expected;
            public string Note;
            public Case(string rel, RetroPlatform exp, string note)
            {
                Relative = rel;
                Expected = exp;
                Note = note;
            }
        }

        private static int _fail;

        [STAThread]
        private static void Main(string[] args)
        {
            string root = args.Length > 0 ? args[0] : Path.Combine(Environment.CurrentDirectory, "TestRoms");
            string reportPath = args.Length > 1
                ? args[1]
                : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "disc-identify-report.txt");
            StringBuilder log = new StringBuilder();

            Case[] cases = new Case[]
            {
                new Case(@"PS\SilentHill-JP.iso", RetroPlatform.PS, "2048；PVD sysid=PLAYSTATION + SYSTEM.CNF BOOT"),
                new Case(@"PS\SilentHill-JP.cue", RetroPlatform.PS, "cue → iso"),
                new Case(@"PS\Castlevania-SOTN-CHS.cue", RetroPlatform.PS, "多轨 MODE2/2352；首轨数据 + 音轨"),
                new Case(@"PS2\Castlevania-LoI-JP.cue", RetroPlatform.PS2, "2048；sysid=PLAYSTATION + BOOT2"),
                new Case(@"PS3\Need for Speed - Most Wanted - A Criterion Game (Japan).iso", RetroPlatform.PS3,
                    "0x800 PlayStation3 + 0x8028 PS3VOLUME"),
                new Case(@"PSP\GodOfWar-GhostOfSparta.iso", RetroPlatform.PSP, "PVD sysid=PSP GAME"),
                new Case(@"PSP\RidgeRacer2.iso", RetroPlatform.PSP, "PVD sysid=PSP GAME"),
                new Case(@"PSP\Homebrew\cube.iso", RetroPlatform.PSP, "根目录 PSP_GAME（sysid=Win32）"),
                new Case(@"SS\Castlevania-SOTN-SS.iso", RetroPlatform.SS, "扇区 0 IP.BIN"),
                new Case(@"SS\Castlevania-SOTN-SS.cue", RetroPlatform.SS, "cue → iso"),
                new Case(@"SS\Castlevania-SOTN-SS.m3u", RetroPlatform.SS, "m3u → cue"),
                new Case(@"DC\Biohazard - Code - Veronica - Kanzenban (Japan) (Disc 1)\Biohazard - Code - Veronica - Kanzenban (Japan) (Disc 1).cue",
                    RetroPlatform.Dreamcast, "GD-ROM 多轨：最长数据轨 IP.BIN"),
                new Case(@"DC\Dummy.gdi", RetroPlatform.Dreamcast, "GDI 文本头（dummy 轨文件缺失，扩展名兜底）"),
                new Case(@"PCE-CD\CastlevaniaX-RondoOfBlood.cue", RetroPlatform.PceCd,
                    "音轨 1 在前；数据轨第 1 扇区 +0x20"),
                new Case(@"GC\TalesOfSymphonia-CHS-D1.iso", RetroPlatform.GameCube, "0x1C C2339F3D"),
                new Case(@"GC\SwissHomebrew.iso", RetroPlatform.GameCube, "0x1C C2339F3D"),
                new Case(@"GC\TalesOfSymphonia-CHS.m3u", RetroPlatform.GameCube, "m3u → GC iso"),
                new Case(@"Xbox\DeadOrAlive3-Taikenban\Dead or Alive 3 (Japan) (Taikenban).iso", RetroPlatform.Xbox,
                    "0x18310000 MICROSOFT*XBOX*MEDIA"),
                new Case(@"X360\Ninja Gaiden II (Japan).iso", RetroPlatform.Xbox360,
                    "0x8028 XGD2DVD_NTSC / 固定大小"),
                new Case(@"WiiU\Zelda no Densetsu - Kaze no Takuto HD (Japan).wux", RetroPlatform.WiiU, "WUX0"),
                new Case(@"WiiU\Converted\Zelda no Densetsu - Kaze no Takuto HD (Japan).wua", RetroPlatform.WiiU,
                    "文件尾 ZArchive magic"),
                new Case(@"X68000\SugoiDennouClub\Sugoi Dennou Club (Japan).cue", RetroPlatform.X68000,
                    "PVD 根目录 HUMAN.SYS + COMMAND.X"),
                new Case(@"X68000\AkumajouDracula\Akumajou Dracula.m3u", RetroPlatform.X68000,
                    "m3u 引用 .dim（X68000 软盘）")
            };

            log.AppendLine("DiscIdentifyTest  root=" + root);
            log.AppendLine("time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            int pass = 0;
            foreach (Case c in cases)
            {
                string path = Path.Combine(root, c.Relative);
                log.AppendLine();
                log.AppendLine("------------------------------------------------------------");
                log.AppendLine("case : " + c.Relative);
                log.AppendLine("note : " + c.Note);
                if (!File.Exists(path))
                {
                    _fail++;
                    log.AppendLine("RESULT: MISSING FILE");
                    continue;
                }
                try
                {
                    DiscEvidence ev;
                    RetroPlatform actual = Platforms.Detect(path);
                    DiscIdentifier.Identify(path, out ev);
                    log.AppendLine("expect: " + Platforms.Name(c.Expected));
                    log.AppendLine("actual: " + Platforms.Name(actual));
                    log.AppendLine("evidence: " + ev);
                    if (actual == c.Expected)
                    {
                        pass++;
                        log.AppendLine("RESULT: PASS");
                    }
                    else
                    {
                        _fail++;
                        log.AppendLine("RESULT: FAIL");
                    }
                }
                catch (Exception ex)
                {
                    _fail++;
                    log.AppendLine("RESULT: EX " + ex.GetType().Name + ": " + ex.Message);
                }
            }

            log.AppendLine();
            log.AppendLine("============================================================");
            log.AppendLine("cases=" + cases.Length + " pass=" + pass + " fail=" + _fail);
            log.AppendLine(_fail == 0 ? "RESULT: PASS" : ("RESULT: FAIL (" + _fail + ")"));
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath)));
                File.WriteAllText(reportPath, log.ToString(), Encoding.UTF8);
                log.AppendLine("report: " + reportPath);
            }
            catch (Exception ex)
            {
                log.AppendLine("报告写入失败：" + ex.Message);
            }
            Console.Write(log.ToString());
            Environment.ExitCode = _fail == 0 ? 0 : 1;
        }
    }
}
