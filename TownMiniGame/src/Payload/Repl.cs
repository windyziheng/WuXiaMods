// Repl.cs - TownMiniGame REPL 调试与自检命令（craft / tmg ...）。
using System;
using System.Globalization;
using System.Text;
using WuxiaMod;

namespace TownMiniGame
{
    public static class Repl
    {
        public static string Execute(string line)
        {
            return ReplCore.Execute(line);
        }

        public static string ModCommand(string[] p)
        {
            string cmd = p[0].ToLowerInvariant();
            if (cmd != "craft" && cmd != "tmg" && cmd != "townminigame") return null;
            string sub = p.Length > 1 ? p[1].ToLowerInvariant() : "status";

            switch (sub)
            {
                case "status": return Status();
                case "check": return CheckTalkGroups();
                case "time": return MapSmallGameTimeTuner.DescribeSpots();
                case "talk":
                    if (p.Length < 3) return "usage: craft talk <talkGroupId>";
                    return CraftTalkInjector.PreviewTalkGroup(p[2]);
                case "click":
                    return CraftTalkInjector.TriggerInjectedClickForTest() ? "clicked injected slot" : "no active injected slot";
                case "open":
                    {
                        if (p.Length < 3) return "usage: craft open <blacksmith|alchemy>";
                        string arg = p[2].ToLowerInvariant();
                        CraftKind k = (arg == "b" || arg == "bs" || arg == "blacksmith" || arg == "tie")
                            ? CraftKind.Blacksmith
                            : ((arg == "a" || arg == "al" || arg == "alchemy" || arg == "dan") ? CraftKind.Alchemy : CraftKind.None);
                        return CraftTalkInjector.LaunchCraftGame(k, true);
                    }
                case "close":
                    return CraftTalkInjector.CloseActiveCraftWindow() ? "closed active craft window" : "no active craft window";
                case "reload":
                    Config.Load();
                    return "reloaded config (" + Config.Summary() + ")";
                case "set":
                    {
                        if (p.Length < 4) return "usage: craft set <key> <val>";
                        string k = p[2].ToLowerInvariant();
                        string v = p[3];
                        if (k == "enabled" || k == "enable_blacksmith" || k == "enable_alchemy" ||
                            k == "override_map_game_time" || k == "log")
                        {
                            v = (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase)) ? "1" : "0";
                        }
                        Config.SetKey(k, v);
                        return "set " + k + "=" + v + " (" + Config.Summary() + ")";
                    }
                case "reset":
                    {
                        string[] keys = new string[] {
                            "enabled",
                            "enable_blacksmith", "blacksmith_time_minutes", "blacksmith_cost_money",
                            "enable_alchemy", "alchemy_time_minutes", "alchemy_cost_money",
                            "override_map_game_time", "mining_time_minutes", "herbs_time_minutes", "hunt_time_minutes", "fish_time_minutes",
                            "log"
                        };
                        int n = 0;
                        for (int i = 0; i < keys.Length; i++) if (Config.RemoveKey(keys[i])) n++;
                        return "reset " + n + " keys (" + Config.Summary() + ")";
                    }
                case "teardown":
                    CraftTalkInjector.Teardown();
                    MapSmallGameTimeTuner.Teardown();
                    return "restored injected talk slot & smallgame times";
                case "selftest": return SelfTest();
                default:
                    return "unknown craft subcommand: " + sub + "  (try: craft status)";
            }
        }

        public static string ModHelp()
        {
            return string.Join("\n", new string[] {
                "-- TownMiniGame 城镇小游戏 --",
                "craft status             - 门控/当前场景/Money与Hour/打铁与炼丹解锁与会话状态",
                "craft check              - 校验四城全部铁匠药铺对话组与非目标对照组命中情况",
                "craft time               - 查看当前场景大地图 SmallGame 耗时覆盖状态",
                "craft talk <groupId>     - 在当前场景预览指定对话组并检查注入选项布局",
                "craft click              - 触发当前已注入对话选项的点击",
                "craft open <b|a>         - 按当前费用/时间规则拉起打铁(b)/炼丹(a)界面测试",
                "craft close              - 关闭当前打开的打铁/炼丹界面（触发退出结算检测）",
                "craft reload             - 热重载 config.txt",
                "craft set <key> <val>    - 动态修改配置项",
                "craft reset              - 重置全部配置项回默认",
                "craft selftest           - 全自动端到端自检"
            });
        }

        static string Status()
        {
            CraftTalkInjector.EnsureResolved();
            MapSmallGameTimeTuner.EnsureResolved();
            string sc = CraftTalkInjector.CurrentScene();
            bool inTown = CraftTalkInjector.IsTargetTownScene(sc);
            bool bsUnlocked = CraftTalkInjector.IsDevelopSkillUnlocked(CraftTalkInjector.DevelopBtnBlacksmith);
            bool alUnlocked = CraftTalkInjector.IsDevelopSkillUnlocked(CraftTalkInjector.DevelopBtnAlchemy);
            int money = CraftTalkInjector.GetPlayerMoney();
            float hour = CraftTalkInjector.GetTownHour();

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("TownMiniGame status:");
            sb.AppendLine("  gate=" + (TownMiniGameDriver.IsGateEnabled ? "ON" : "OFF") + "  " + Config.Summary());
            sb.AppendLine("  scene=" + sc + "(" + CraftTalkInjector.TownDisplayName(sc) + ") targetTown=" + inTown +
                          "  money=" + money + "  hour=" + hour.ToString("0.###", CultureInfo.InvariantCulture));
            sb.AppendLine("  blacksmithUnlocked(40006)=" + bsUnlocked + "(recipes=" + CraftTalkInjector.GetRecipeCount(CraftKind.Blacksmith) + ")" +
                          "  alchemyUnlocked(40005)=" + alUnlocked + "(recipes=" + CraftTalkInjector.GetRecipeCount(CraftKind.Alchemy) + ")");
            sb.AppendLine("  state=" + CraftTalkInjector.LastState +
                          "  injectedActive=" + CraftTalkInjector.HasInjectedSlot +
                          "  sessionActive=" + CraftTalkInjector.HasActiveSession +
                          "  mapTimeActive=" + MapSmallGameTimeTuner.HasActiveOverrides);
            sb.Append("  stats: launches=" + CraftTalkInjector.TotalLaunches +
                      " settled=" + CraftTalkInjector.TotalSettled +
                      " cancelledFree=" + CraftTalkInjector.TotalCancelledFree +
                      " last=" + CraftTalkInjector.LastLaunchInfo);
            return sb.ToString();
        }

        sealed class ProbeCase
        {
            public string Scene;
            public string Label;
            public string GroupId;
            public CraftKind Expected;
            public int ExpectedStore;
        }

        static ProbeCase[] BuildProbeCases()
        {
            return new ProbeCase[] {
                new ProbeCase { Scene = "M0005", Label = "杜康村-铁匠老板", GroupId = "N100158101", Expected = CraftKind.Blacksmith, ExpectedStore = 1100014 },
                new ProbeCase { Scene = "M0005", Label = "杜康村-李郎中", GroupId = "N50501001", Expected = CraftKind.Alchemy, ExpectedStore = 5100002 },
                new ProbeCase { Scene = "M0001", Label = "洛阳-铁匠老板(常规)", GroupId = "N100158001", Expected = CraftKind.Blacksmith, ExpectedStore = 1100014 },
                new ProbeCase { Scene = "M0001", Label = "洛阳-铁匠老板(铜矿任务)", GroupId = "10039001", Expected = CraftKind.Blacksmith, ExpectedStore = 1100014 },
                new ProbeCase { Scene = "M0001", Label = "洛阳-药铺老板(常规)", GroupId = "N100155001", Expected = CraftKind.Alchemy, ExpectedStore = 1100011 },
                new ProbeCase { Scene = "M0001", Label = "洛阳-药铺老板(末期)", GroupId = "N100155901", Expected = CraftKind.Alchemy, ExpectedStore = 1100011 },
                new ProbeCase { Scene = "M0013", Label = "杭州-徐铁匠", GroupId = "N1000983", Expected = CraftKind.Blacksmith, ExpectedStore = 1100021 },
                new ProbeCase { Scene = "M0013", Label = "杭州-药店老板", GroupId = "N1000982", Expected = CraftKind.Alchemy, ExpectedStore = 1100020 },
                new ProbeCase { Scene = "M0019", Label = "成都-铁匠老板(常规)", GroupId = "N100158011", Expected = CraftKind.Blacksmith, ExpectedStore = 1120010 },
                new ProbeCase { Scene = "M0019", Label = "成都-铁匠老板(末期)", GroupId = "N100158901", Expected = CraftKind.Blacksmith, ExpectedStore = 1120010 },
                new ProbeCase { Scene = "M0019", Label = "成都-药铺老板", GroupId = "N100155011", Expected = CraftKind.Alchemy, ExpectedStore = 1120008 },
                // 非目标对照组（必须全部返回 None）
                new ProbeCase { Scene = "M0013", Label = "对照组-杭州黑市商人", GroupId = "N1000963", Expected = CraftKind.None, ExpectedStore = 0 },
                new ProbeCase { Scene = "M0001", Label = "对照组-洛阳杂货铺", GroupId = "N10015901", Expected = CraftKind.None, ExpectedStore = 0 },
                new ProbeCase { Scene = "M0019", Label = "对照组-成都药膳铺", GroupId = "N400017001", Expected = CraftKind.None, ExpectedStore = 0 },
                new ProbeCase { Scene = "M0019", Label = "对照组-百草门巩光杰", GroupId = "N100096104", Expected = CraftKind.None, ExpectedStore = 0 },
            };
        }

        static string CheckTalkGroups()
        {
            ProbeCase[] cases = BuildProbeCases();
            StringBuilder sb = new StringBuilder();
            int hitOk = 0;
            for (int i = 0; i < cases.Length; i++)
            {
                ProbeCase c = cases[i];
                int ord, sid, bcnt, dir;
                CraftKind actual = CraftTalkInjector.ProbeTalkGroup(c.GroupId, out ord, out sid, out bcnt, out dir);
                bool ok = (actual == c.Expected) && (c.Expected == CraftKind.None || (sid == c.ExpectedStore && bcnt > 0 && bcnt < 4));
                if (ok) hitOk++;
                sb.AppendLine("  [" + (ok ? "PASS" : "FAIL") + "] " + c.Scene + " " + c.Label + " (" + c.GroupId + ") -> " +
                              actual + " store=" + sid + " ord=" + ord + " dir=" + dir + " btns=" + bcnt);
            }
            sb.Append("total: " + hitOk + "/" + cases.Length + " passed");
            return sb.ToString();
        }

        static string SelfTest()
        {
            StringBuilder sb = new StringBuilder();
            int pass = 0, warn = 0, fail = 0;
            sb.AppendLine("townminigame selftest " + DateTime.Now.ToString("HH:mm:ss"));

            bool resOk = CraftTalkInjector.EnsureResolved();
            Check(sb, ref pass, ref warn, ref fail, "核心游戏类型与 NGUI 反射解析", resOk, "resolved=" + resOk, false);

            bool timeOk = MapSmallGameTimeTuner.EnsureResolved();
            Check(sb, ref pass, ref warn, ref fail, "大地图 SmallGame 反射解析", timeOk, "resolved=" + timeOk, false);

            bool bsUnlocked = CraftTalkInjector.IsDevelopSkillUnlocked(CraftTalkInjector.DevelopBtnBlacksmith);
            bool alUnlocked = CraftTalkInjector.IsDevelopSkillUnlocked(CraftTalkInjector.DevelopBtnAlchemy);
            Check(sb, ref pass, ref warn, ref fail, "养成解锁状态读取 (40006/40005)", true,
                "打铁=" + bsUnlocked + "(recipes=" + CraftTalkInjector.GetRecipeCount(CraftKind.Blacksmith) + ") 炼丹=" + alUnlocked + "(recipes=" + CraftTalkInjector.GetRecipeCount(CraftKind.Alchemy) + ")", false);

            ProbeCase[] cases = BuildProbeCases();
            int okCases = 0;
            for (int i = 0; i < cases.Length; i++)
            {
                ProbeCase c = cases[i];
                int ord, sid, bcnt, dir;
                CraftKind actual = CraftTalkInjector.ProbeTalkGroup(c.GroupId, out ord, out sid, out bcnt, out dir);
                if (actual == c.Expected && (c.Expected == CraftKind.None || (sid == c.ExpectedStore && bcnt > 0 && bcnt < 4)))
                    okCases++;
            }
            Check(sb, ref pass, ref warn, ref fail, "四城铁匠/药铺正负样本 MapTalk 匹配", okCases == cases.Length,
                okCases + "/" + cases.Length + " matched", false);

            bool sceneWhitelistOk =
                CraftTalkInjector.IsTargetTownScene("M0005") &&
                CraftTalkInjector.IsTargetTownScene("M0001") &&
                CraftTalkInjector.IsTargetTownScene("M0013") &&
                CraftTalkInjector.IsTargetTownScene("M0019") &&
                !CraftTalkInjector.IsTargetTownScene("M0000") &&
                !CraftTalkInjector.IsTargetTownScene("M0004") &&
                !CraftTalkInjector.IsTargetTownScene("M0028");
            Check(sb, ref pass, ref warn, ref fail, "场景白名单严格隔离", sceneWhitelistOk,
                "仅放行 M0005/M0001/M0013/M0019", false);

            int errCount = Errors.Total;
            Check(sb, ref pass, ref warn, ref fail, "运行期错误计数", errCount == 0, "errors=" + errCount, false);

            sb.Append("summary: " + pass + " pass, " + warn + " warn, " + fail + " fail");
            return sb.ToString();
        }

        static void Check(StringBuilder sb, ref int pass, ref int warn, ref int fail,
            string name, bool ok, string detail, bool soft)
        {
            string tag = ok ? "PASS" : (soft ? "WARN" : "FAIL");
            if (ok) pass++; else if (soft) warn++; else fail++;
            sb.AppendLine("  [" + tag + "] " + name + " — " + detail);
        }
    }
}
