// ProgressEvaluator.cs - Part 2 八大关键进度与条件达成实时计算引擎（纯数据模型，零 UI 耦合）。
//
// 严格对齐《侠客风云传》v1.0.3.1 原版源码实测标记、好感与属性门槛，输出 4 态语义：
//   Done (✅ 已达成) / InProgress (⏳ 进行中) / Locked (🔒 未到窗口) / Failed (❌ 已锁死或互斥)。
using System;
using System.Collections.Generic;

namespace WuxiaCodex
{
    public enum CondState
    {
        Done = 0,        // ✅ 已达成（青绿）
        InProgress = 1,  // ⏳ 进行中/仍可达（鎏金）
        Locked = 2,      // 🔒 未到时间窗口（雾青）
        Failed = 3       // ❌ 已锁死/互斥失败（朱红）
    }

    public sealed class CondItem
    {
        public string Label;
        public string ValueText;
        public CondState State;
        public float Ratio;      // -1 表示不显示进度条，0..1 显示数值进度条
        public string LinkUri;
    }

    public enum HeroineStepState
    {
        Done = 0,            // ✓ 已完成（青绿）
        AvailableNow = 1,    // ● 当前可做（翡翠高亮/临期预警）
        InWindowBlocked = 2, // ▲ 窗口内·缺前置（鎏金）
        Upcoming = 3,        // ○ 未到回合/大地图（雾青）
        Missed = 4,          // ✗ 已错过（朱红）
        Conflict = 5         // ✗ 已冲突/断链/上游已断（朱红）
    }

    public sealed class HeroineStepItem
    {
        public int Seq;
        public string StepId, Title, Mode;
        public int RoundStart, RoundEnd;
        public string WindowText;
        public HeroineStepState State;
        public bool IsUrgent;
        public bool IsUpstreamCascade;
        public string StatusBadge;
        public string ReqSummary;
        public string ConflictText;
        public string TriggeredReason;
    }

    public sealed class ProgressCard
    {
        public string Id;
        public string Title;
        public string Badge;
        public string Summary;
        public string AvatarQHead;
        public string AvatarChar;
        public string EndingImage;  // 原生结局图（Game.g_Achievement -> Achi*）
        public string IconSpec;     // 原生武功/内功/天书图标（routine:/neigong:/sprite:）
        public CondState OverallState;
        public float ProgressRatio; // 0..1 总体达成比
        public string RatioText;    // 如 "8/11" 或 "好感 85/100"
        public string ActionLabel;
        public string ActionUri;
        public bool IsSpoiler;
        public int NpcId;
        public int LiveAff = -999;  // >= -1 时用于「仅看未满100」筛选
        public List<CondItem> Conds = new List<CondItem>();
        public List<HeroineStepItem> HeroineSteps = new List<HeroineStepItem>();
        public int StepsDone, StepsAvailable, StepsBlocked, StepsMissed, StepsConflict;
    }

    public sealed class ProgressSummaryBanner
    {
        public string Title;
        public string Subtitle;
        public string CounterText;
        public float Ratio;
        public string WarningText;
        public string BannerImage;  // 可选横幅结局图（如情圣 Achi21012）
    }

    public static class ProgressEvaluator
    {
        static CondItem MakeCond(string label, string val, CondState st, float ratio, string uri)
        {
            CondItem c = new CondItem();
            c.Label = label; c.ValueText = val; c.State = st; c.Ratio = ratio; c.LinkUri = uri ?? "";
            return c;
        }

        static CondItem FlagCond(SaveSnapshot s, string label, string flagId, int maxRound, string uri)
        {
            if (s.HasFlag(flagId)) return MakeCond(label, "已触发", CondState.Done, -1f, uri);
            if (maxRound > 0 && s.Round > maxRound) return MakeCond(label, "已过期(" + SaveSnapshot.RoundToCnDate(maxRound) + ")", CondState.Failed, -1f, uri);
            return MakeCond(label, maxRound > 0 ? ("待触发·止" + SaveSnapshot.RoundToCnDate(maxRound)) : "待触发", CondState.InProgress, -1f, uri);
        }

        static CondItem PropCond(SaveSnapshot s, string label, int g, int idx, int need, string uri)
        {
            int cur = s.Prop(g, idx);
            float r = need > 0 ? Math.Min(1f, (float)cur / need) : 1f;
            return MakeCond(label, cur + "/" + need, cur >= need ? CondState.Done : CondState.InProgress, r, uri);
        }

        static CondItem AffCond(SaveSnapshot s, string label, int npcId, int need)
        {
            int cur = s.Aff(npcId);
            if (cur < 0) return MakeCond(label, "未结识 (需" + need + ")", CondState.Locked, 0f, "codex://guide/gift/" + npcId);
            float r = need > 0 ? Math.Min(1f, (float)cur / need) : 1f;
            return MakeCond(label, cur + "/" + need, cur >= need ? CondState.Done : CondState.InProgress, r, "codex://guide/gift/" + npcId);
        }

        static void FinalizeCardRatio(ProgressCard card)
        {
            if (card.Conds.Count == 0) return;
            int done = 0;
            bool anyFail = false;
            for (int i = 0; i < card.Conds.Count; i++)
            {
                if (card.Conds[i].State == CondState.Done) done++;
                else if (card.Conds[i].State == CondState.Failed) anyFail = true;
            }
            card.ProgressRatio = (float)done / card.Conds.Count;
            if (string.IsNullOrEmpty(card.RatioText)) card.RatioText = done + "/" + card.Conds.Count;
            if (anyFail) card.OverallState = CondState.Failed;
            else if (done == card.Conds.Count) card.OverallState = CondState.Done;
            else card.OverallState = CondState.InProgress;
        }

        // 检查 12 项红颜零攻略红线（供辟邪剑法、仙音、沈澜紫兮衣兮共用）
        struct HeroineCheck { public string Name; public string Flag; public bool IsCol; }
        static readonly HeroineCheck[] Bixie12 = new HeroineCheck[] {
            new HeroineCheck { Name = "夜叉(7800020)", Flag = "7800020", IsCol = false },
            new HeroineCheck { Name = "史燕", Flag = "9009543", IsCol = false },
            new HeroineCheck { Name = "王蓉", Flag = "3032009", IsCol = false },
            new HeroineCheck { Name = "纪玟", Flag = "9009765", IsCol = false },
            new HeroineCheck { Name = "沈湘芸", Flag = "8051204", IsCol = false },
            new HeroineCheck { Name = "齐丽", Flag = "8054072", IsCol = false },
            new HeroineCheck { Name = "秦红殇", Flag = "9007005", IsCol = false },
            new HeroineCheck { Name = "风吹雪", Flag = "9009677", IsCol = false },
            new HeroineCheck { Name = "赵雅儿", Flag = "9008518", IsCol = false },
            new HeroineCheck { Name = "任清璇", Flag = "9101053", IsCol = false },
            new HeroineCheck { Name = "薇霓", Flag = "7900073", IsCol = false },
            new HeroineCheck { Name = "沈澜", Flag = "7910058", IsCol = false },
            new HeroineCheck { Name = "蓝婷(告白)", Flag = "10015003", IsCol = true }
        };

        static List<string> FindTriggeredHeroines(SaveSnapshot s, string ignoreFlag)
        {
            List<string> hits = new List<string>();
            for (int i = 0; i < Bixie12.Length; i++)
            {
                if (!string.IsNullOrEmpty(ignoreFlag) && Bixie12[i].Flag == ignoreFlag) continue;
                bool has = Bixie12[i].IsCol ? s.HasCollection(Bixie12[i].Flag) : s.HasFlag(Bixie12[i].Flag);
                if (has) hits.Add(Bixie12[i].Name);
            }
            return hits;
        }

        // ── 组 1 · 主线结局与六大路线 ─────────────────────────────────────────
        public static List<ProgressCard> EvalEndings(SaveSnapshot s, out ProgressSummaryBanner banner)
        {
            List<ProgressCard> list = new List<ProgressCard>();
            int fame = s.Prop(0, 3);
            int ethics = s.Prop(0, 2);

            banner = new ProgressSummaryBanner();
            banner.Title = "五大主线结局";
            banner.Subtitle = "当前名声 " + fame + " · 道德 " + ethics + " · 悟性 " + s.Prop(0, 4) + "（所有结局门槛均由 v1.0.3.1 源码实测）";
            banner.CounterText = s.InDevelop ? ("第 " + s.Round + "/180 回合") : s.SceneCn;
            banner.Ratio = Math.Min(1f, s.Round / 180f);

            // 1. 盟主线
            ProgressCard cMz = new ProgressCard();
            cMz.Id = "mengzhu"; cMz.Title = "武林盟主线"; cMz.Badge = "正派王道";
            cMz.Summary = "涵盖武林盟主、逍遥掌门、圣堂时空旅者；4年8月底留正道进大地图，救荆棘与掌门均有硬门槛。";
            cMz.AvatarQHead = "100017_01"; cMz.AvatarChar = "盟"; cMz.EndingImage = "Achi10001";
            cMz.ActionLabel = "看盟主大地图攻略 →"; cMz.ActionUri = "codex://guide/scene/end_mengzhu";
            cMz.Conds.Add(PropCond(s, "救荆棘① 轻功≥100", 1, 4, 100, ""));
            cMz.Conds.Add(AffCond(s, "救荆棘② 荆棘好感≥100", 100016, 100));
            cMz.Conds.Add(PropCond(s, "救活荆棘③ 医术≥100", 4, 3, 100, ""));
            cMz.Conds.Add(PropCond(s, "逍遥掌门① 道德≥100", 0, 2, 100, ""));
            cMz.Conds.Add(AffCond(s, "逍遥掌门② 无瑕子≥90", 100017, 90));
            cMz.Conds.Add(PropCond(s, "北丑圣堂之钥 名声≥500", 0, 3, 500, "codex://progress/temple"));
            FinalizeCardRatio(cMz);
            list.Add(cMz);

            // 2. 天王归来线
            ProgressCard cTw = new ProgressCard();
            cTw.Id = "tianwang"; cTw.Title = "天王归来线"; cTw.Badge = "安国侯";
            cTw.Summary = "大团圆真结局！支持情圣与全部红颜子结局结算（iChildEndPlay=1），并可免费习得北冥神功与洗髓经。";
            cTw.AvatarQHead = "100061_02"; cTw.AvatarChar = "天"; cTw.EndingImage = "Achi10003";
            cTw.ActionLabel = "看天王大地图攻略 →"; cTw.ActionUri = "codex://guide/scene/end_tianwang";
            bool metXiang = s.HasFlag("M00130501") || s.HasFlag("M00130722");
            int minArt = Math.Min(Math.Min(s.Prop(4, 0), s.Prop(4, 1)), Math.Min(s.Prop(4, 5), s.Prop(4, 4)));
            cTw.Conds.Add(metXiang
                ? MakeCond("杭州怡春院见香儿", "已完成", CondState.Done, 1f, "codex://guide/scene/hangzhou")
                : MakeCond("杭州见香儿(琴棋书画≥40)", s.Round > 73 ? "已过杭州(未查到标记)" : ("四艺最低 " + minArt + "/40"), s.Round > 73 ? CondState.Failed : (minArt >= 40 ? CondState.Done : CondState.InProgress), Math.Min(1f, minArt / 40f), "codex://guide/scene/hangzhou"));
            cTw.Conds.Add(FlagCond(s, "风吹雪关键线(9009670/9009677)", "9009677", 170, "codex://progress/heroine/100061"));
            cTw.Conds.Add(FlagCond(s, "4年8月森林助香儿(9100005)", "9100005", 178, "codex://guide/scene/end_tianwang"));
            cTw.Conds.Add(FlagCond(s, "天王线大地图主线开启(6002117)", "6002117", 180, "codex://guide/scene/end_tianwang"));
            FinalizeCardRatio(cTw);
            list.Add(cTw);

            // 3. 龙王霸主线
            ProgressCard cLw = new ProgressCard();
            cLw.Id = "longwang"; cLw.Title = "龙王霸主线"; cLw.Badge = "天下霸图";
            cLw.Summary = "含天下霸图、武林霸主与浪子回头；源码实测最终名声≥500进天下霸图，<500进武林霸主（不播常规红颜子结局）。";
            cLw.AvatarQHead = "100016_01"; cLw.AvatarChar = "龙"; cLw.EndingImage = "Achi10002";
            cLw.ActionLabel = "看龙王大地图攻略 →"; cLw.ActionUri = "codex://guide/scene/end_longwang";
            bool yachaBlocks = s.HasFlag("7800041") || s.HasFlag("7800037");
            cLw.Conds.Add(yachaBlocks
                ? MakeCond("夜叉线互斥检查", "已攻略夜叉·阻断龙王线！", CondState.Failed, -1f, "codex://progress/heroine/100011")
                : MakeCond("夜叉线互斥检查", "无冲突，可进龙王线", CondState.Done, -1f, ""));
            cLw.Conds.Add(AffCond(s, "二师兄荆棘离谷门槛≥70", 100016, 70));
            cLw.Conds.Add(MakeCond(fame >= 500 ? "天下霸图名声≥500（已达标）" : "天下霸图名声≥500（现武林霸主）", fame + "/500", fame >= 500 ? CondState.Done : CondState.InProgress, Math.Min(1f, fame / 500f), ""));
            cLw.Conds.Add(FlagCond(s, "大地图加入天龙教(M00202006)", "M00202006", 0, "codex://guide/scene/end_longwang"));
            FinalizeCardRatio(cLw);
            list.Add(cLw);

            // 4. 朝廷·东厂/大忠线
            ProgressCard cCt = new ProgressCard();
            cCt.Id = "court"; cCt.Title = "朝廷 · 东厂与大忠线"; cCt.Badge = "宝藏王 / 入朝";
            cCt.Summary = "涵盖开国功臣、入朝为相、宝藏王、西域使节与紫兮衣兮；杭州海鲨帮双通，3年9月放丁泓为总入口。";
            cCt.AvatarQHead = "100098_01"; cCt.AvatarChar = "朝"; cCt.EndingImage = "Achi10004";
            cCt.ActionLabel = "看东厂大忠攻略 →"; cCt.ActionUri = "codex://guide/scene/end_court";
            cCt.Conds.Add(FlagCond(s, "3年9月森林放走丁泓(9010101)", "9010101", 150, ""));
            cCt.Conds.Add(s.HasFlag("10013004")
                ? MakeCond("杭州丐帮站队", "已选海鲨帮(东厂/大忠双通)", CondState.Done, -1f, "codex://guide/scene/hangzhou")
                : MakeCond("杭州丐帮站队", "未记海鲨帮(可走大忠线)", CondState.InProgress, -1f, "codex://guide/scene/hangzhou"));
            cCt.Conds.Add(AffCond(s, "萧遥好感（大忠/薇霓关联）", 100098, 80));
            bool hasWn = s.HasFlag("7900083") || s.HasCollection("M99000169");
            bool hasSl = s.HasFlag("7910058");
            cCt.Conds.Add((hasWn && hasSl)
                ? MakeCond("薇霓 vs 沈澜紫兮衣兮", "同时触发·薇霓将覆盖沈澜！", CondState.Failed, -1f, "codex://progress/heroine/100033")
                : MakeCond("薇霓/沈澜分支状态", hasWn ? "已携薇霓(西域使节)" : (hasSl ? "已追沈澜(可冲紫兮衣兮)" : "常规朝廷/宝藏王"), CondState.InProgress, -1f, ""));
            FinalizeCardRatio(cCt);
            list.Add(cCt);

            // 5. 夜叉·云舟侠侣
            ProgressCard cYc = new ProgressCard();
            cYc.Id = "yacha"; cYc.Title = "夜叉线"; cYc.Badge = "云舟侠侣";
            cYc.Summary = "初遇夜叉为硬前置（解锁洛阳分支）；攻略后阻断龙王线，需走盟主线最终抉择。";
            cYc.AvatarQHead = "100011_01"; cYc.AvatarChar = "夜"; cYc.EndingImage = "Achi10012";
            cYc.ActionLabel = "查看夜叉详细进度 →"; cYc.ActionUri = "codex://progress/heroine/100011";
            cYc.Conds.Add(FlagCond(s, "森林初遇夜叉硬前置(7800003)", "7800003", 60, ""));
            cYc.Conds.Add(FlagCond(s, "地宫/古墓幽会定情(7800037)", "7800037", 170, ""));
            cYc.Conds.Add(FlagCond(s, "胜战得夜叉攻略标记(7800041)", "7800041", 175, ""));
            FinalizeCardRatio(cYc);
            list.Add(cYc);

            return list;
        }

        // ── 组 2 · 情圣与全 14 红颜进度（含实时好感 + 专属结局图）────────────────
        struct HeroineDef
        {
            public int NpcId;
            public string Name, QHead, EndingImg, Flag, NextHint;
            public bool IsCol, IsSpecial;
        }
        static readonly HeroineDef[] AllHeroines = new HeroineDef[] {
            new HeroineDef { NpcId=100059, Name="史燕", QHead="100059_01", EndingImg="Achi21001", Flag="9009543", NextHint="助史燕盗药→地宫鉴定≥50战夜叉→孤儿院告白(9009543)", IsCol=false, IsSpecial=false },
            new HeroineDef { NpcId=100058, Name="蓝婷", QHead="100058_01", EndingImg="Achi21002", Flag="10015003", NextHint="杭州赎金发簪→森林寻朱蛤→剑湖宫(1100030)→毒龙教告白(10015003)", IsCol=true, IsSpecial=false },
            new HeroineDef { NpcId=100056, Name="纪玟", QHead="100056_01", EndingImg="Achi21003", Flag="9009765", NextHint="毒蛇救美→茶馆/打猎≥50→美人出浴→兽王庄招亲(9009765)", IsCol=false, IsSpecial=false },
            new HeroineDef { NpcId=100035, Name="沈湘芸", QHead="100035_01", EndingImg="Achi21004", Flag="8051204", NextHint="按顺序完成 8051201(忘忧)→02(忘忧)→03(市集)→04(忘忧·8051204)", IsCol=false, IsSpecial=false },
            new HeroineDef { NpcId=100060, Name="齐丽", QHead="100060_02", EndingImg="Achi21005", Flag="8054072", NextHint="市集帮卖艺→学一阳指(9009946)+医术≥60救齐老→完成(8054072)", IsCol=false, IsSpecial=false },
            new HeroineDef { NpcId=100057, Name="秦红殇", QHead="100057_01", EndingImg="Achi21006", Flag="9007005", NextHint="杭州送禅地玉册→酒馆拼酒/湖畔憋气→霹雳堂助战(9007005)", IsCol=false, IsSpecial=false },
            new HeroineDef { NpcId=100061, Name="风吹雪", QHead="100061_02", EndingImg="Achi21007", Flag="9009677", NextHint="高危断链！城镇初遇→酒馆→金员外→截杀→天意城终战告白(9009677)", IsCol=false, IsSpecial=false },
            new HeroineDef { NpcId=100055, Name="赵雅儿", QHead="100055_01", EndingImg="Achi21008", Flag="9008518", NextHint="森林护雅儿战胜(败走剑侠情缘)→乐理≥70忘忧抚琴(9008518)", IsCol=false, IsSpecial=false },
            new HeroineDef { NpcId=100054, Name="任清璇", QHead="100054_02", EndingImg="Achi21009", Flag="9101053", NextHint="救岚儿→种出醉芙蓉→4年7月七夕赴忘忧/修罗宫(9101053)", IsCol=false, IsSpecial=false },
            new HeroineDef { NpcId=100021, Name="王蓉", QHead="100021_02", EndingImg="Achi21010", Flag="3032009", NextHint="小师妹习武1~3→荒山救蓉(6002123必做！)→厨艺终章(3032009)", IsCol=false, IsSpecial=false },
            // 4 位特殊红颜
            new HeroineDef { NpcId=100011, Name="夜叉", QHead="100011_01", EndingImg="Achi10012", Flag="7800041", NextHint="森林初遇(7800003)→洛阳正确对白→地宫幽会(7800037)→胜战(7800041)", IsCol=false, IsSpecial=true },
            new HeroineDef { NpcId=100033, Name="沈澜", QHead="100033_01", EndingImg="Achi10032", Flag="7910058", NextHint="怪医试毒五毒赤焰功→未拿唯我毒尊→朝廷线豹房选①「因为我是个傻蛋」", IsCol=false, IsSpecial=true },
            new HeroineDef { NpcId=990031, Name="薇霓公主", QHead="990031_03", EndingImg="Achi22008", Flag="7900083", NextHint="湖边纸鸢(7900065)+徐子骐≥50+萧遥≥80→朝廷线西域使节(M99000169)", IsCol=false, IsSpecial=true },
            new HeroineDef { NpcId=100029, Name="仙音", QHead="100029_01", EndingImg="Achi21013", Flag="M99000166", NextHint="乐理100+持百鸟朝凤+零其他红颜→天王线西域盲眼女子3-1-3-2(M99000166)", IsCol=true, IsSpecial=true }
        };

        public static List<ProgressCard> EvalHeroines(SaveSnapshot s, out ProgressSummaryBanner banner)
        {
            List<ProgressCard> list = new List<ProgressCard>();
            int stdDone = 0;
            for (int i = 0; i < AllHeroines.Length; i++)
            {
                HeroineDef h = AllHeroines[i];
                bool got = h.IsCol ? s.HasCollection(h.Flag) : s.HasFlag(h.Flag);
                if (!h.IsSpecial && got) stdDone++;
            }
            bool savedRong = s.HasFlag("6002123");

            banner = new ProgressSummaryBanner();
            banner.Title = "情圣与红颜进度";
            banner.CounterText = stdDone + " / 10 情圣";
            banner.Ratio = stdDone / 10f;
            banner.BannerImage = "Achi21012";
            banner.WarningText = "提示：通关仅在盟主/安国侯/宝藏王/开国功臣/入朝为相等 iChildEndPlay=1 路线才播情圣与红颜子结局 CG！";

            int totalAvailSteps = 0;
            int totalBrokenHeroines = 0;

            for (int i = 0; i < AllHeroines.Length; i++)
            {
                HeroineDef h = AllHeroines[i];
                int aff = s.Aff(h.NpcId);
                bool got = h.IsCol ? s.HasCollection(h.Flag) : s.HasFlag(h.Flag);

                ProgressCard card = new ProgressCard();
                card.Id = h.NpcId.ToString();
                card.NpcId = h.NpcId;
                card.LiveAff = aff;
                card.Title = h.Name;
                card.Badge = got ? "已攻略" : (h.IsSpecial ? "特殊红颜" : "情圣十女主");
                card.Summary = h.NextHint;
                card.AvatarQHead = h.QHead;
                card.AvatarChar = h.Name.Substring(0, 1);
                card.EndingImage = h.EndingImg;
                card.ActionLabel = "送礼偏好 →";
                card.ActionUri = "codex://guide/gift/" + h.NpcId;
                card.IsSpoiler = h.IsSpecial && Config.SpoilerGuard && aff < 0 && !got;

                // 条件1：实时好感度
                if (h.NpcId == 100011)
                    card.Conds.Add(MakeCond("夜叉专属事件推进", got ? "已获攻略标记" : "无好感栏，靠事件链推进", got ? CondState.Done : CondState.InProgress, got ? 1f : 0.35f, ""));
                else
                    card.Conds.Add(AffCond(s, h.Name + "实时好感", h.NpcId, 100));

                // 条件2：核心攻略标记（布尔项不画空进度条，ratio=-1f）
                card.Conds.Add(MakeCond("攻略完结标记(" + h.Flag + ")", got ? "已写入" : "尚未达成", got ? CondState.Done : CondState.InProgress, -1f, ""));

                // 特殊额外核查
                if (h.NpcId == 100055) card.Conds.Add(PropCond(s, "乐理要求≥70", 4, 0, 70, ""));
                if (h.NpcId == 100060) card.Conds.Add(FlagCond(s, "一阳指前置(9009946)", "9009946", 180, ""));
                if (h.NpcId == 100021) card.Conds.Add(FlagCond(s, "荒山救蓉必做(6002123)", "6002123", 95, ""));
                if (h.NpcId == 100011) card.Conds.Add(FlagCond(s, "森林初遇硬前置(7800003)", "7800003", 29, ""));
                if (h.NpcId == 100033)
                {
                    bool hasVenomBook = s.HasAbility(12013);
                    card.Conds.Add(hasVenomBook
                        ? MakeCond("互斥：毒天书唯我毒尊", "已学唯我毒尊·与沈澜冲突！", CondState.Failed, -1f, "codex://progress/tactic/12013")
                        : MakeCond("互斥：毒天书唯我毒尊", "未学唯我毒尊（安全）", CondState.Done, -1f, ""));
                    List<string> others = FindTriggeredHeroines(s, "7910058");
                    card.Conds.Add(others.Count > 0
                        ? MakeCond("紫兮衣兮独追红线", "已攻略" + others[0] + "等" + others.Count + "人(互斥!)", CondState.Failed, -1f, "")
                        : MakeCond("紫兮衣兮独追红线", "目前零其他红颜（满足）", CondState.Done, -1f, ""));
                }
                if (h.NpcId == 990031)
                {
                    card.Conds.Add(AffCond(s, "关联：萧遥好感≥80", 100098, 80));
                    card.Conds.Add(AffCond(s, "关联：徐子骐好感≥50", 100135, 50));
                }
                if (h.NpcId == 100029)
                {
                    card.Conds.Add(PropCond(s, "乐理要求≥100", 4, 0, 100, ""));
                    List<string> others = FindTriggeredHeroines(s, "");
                    card.Conds.Add(others.Count > 0
                        ? MakeCond("仙音独追零红颜红线", "已攻略" + others[0] + "等" + others.Count + "人(阻断!)", CondState.Failed, -1f, "")
                        : MakeCond("仙音独追零红颜红线", "目前零其他红颜（满足）", CondState.Done, -1f, ""));
                }

                FinalizeCardRatio(card);
                EvaluateHeroineSteps(s, card, got);
                if (!got)
                {
                    totalAvailSteps += card.StepsAvailable;
                    if (card.StepsConflict > 0 || card.StepsMissed > 0 || card.OverallState == CondState.Failed)
                        totalBrokenHeroines++;
                }
                if (h.NpcId != 100011) card.RatioText = aff < 0 ? "未结识" : ("好感 " + aff + "/100");
                list.Add(card);
            }

            string roundInfo = (s.Round > 0 && s.Round <= 180)
                ? ("当前 " + ShortCnDate(s.Round) + "(R" + s.Round + "/180)")
                : (s.Round >= 180 ? "当前终局大地图" : "当前未进入养成");
            banner.Subtitle = roundInfo + " · 十女主 " + stdDone + "/10 · 救小师妹(6002123)：" + (savedRong ? "已达成" : "待完成") +
                              " · 当前可做 " + totalAvailSteps + " 项 · 错过/断链 " + totalBrokenHeroines + " 位";
            return list;
        }

        static readonly string[] ShortYear = { "", "1年", "2年", "3年", "4年", "5年" };
        static readonly string[] ShortMonth = { "", "1月", "2月", "3月", "4月", "5月", "6月", "7月", "8月", "9月", "10月", "11月", "12月" };
        static readonly string[] ShortIntv = { "初", "上旬", "中旬", "下旬", "底" };

        public static string ShortCnDate(int round)
        {
            if (round <= 0) return "序章";
            int offset = round - 1;
            int totalMonths = 8 + (offset / 5);
            int year = 1 + (totalMonths / 12);
            int month = 1 + (totalMonths % 12);
            int intv = offset % 5;
            string yStr = (year >= 1 && year < ShortYear.Length) ? ShortYear[year] : (year + "年");
            string mStr = (month >= 1 && month < ShortMonth.Length) ? ShortMonth[month] : (month + "月");
            return yStr + mStr + ShortIntv[intv];
        }

        static string FormatRoundWindow(int rs, int re)
        {
            if (rs >= 181) return "终局大地图阶段";
            if (rs <= 1 && re >= 180) return "养成全程 (R1~R180)";
            if (rs == re) return ShortCnDate(rs) + " (R" + rs + ")";
            return ShortCnDate(rs) + "~" + ShortCnDate(re) + " (R" + rs + "~R" + re + ")";
        }

        static bool HasAnyFlagCsv(SaveSnapshot s, string csv)
        {
            if (string.IsNullOrEmpty(csv)) return false;
            string[] parts = csv.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string f = parts[i].Trim();
                if (f.Length > 0 && s.HasFlag(f)) return true;
            }
            return false;
        }

        static string CheckFailExpr(SaveSnapshot s, string failExprs)
        {
            if (string.IsNullOrEmpty(failExprs)) return "";
            string[] clauses = failExprs.Split(';');
            for (int i = 0; i < clauses.Length; i++)
            {
                string cl = clauses[i].Trim();
                if (cl.Length == 0) continue;
                int bang = cl.IndexOf('!');
                if (bang < 0)
                {
                    if (s.HasFlag(cl)) return "已触发断链标记 " + cl;
                }
                else
                {
                    string entry = cl.Substring(0, bang).Trim();
                    string okList = cl.Substring(bang + 1).Trim();
                    if (s.HasFlag(entry))
                    {
                        string[] oks = okList.Split('|');
                        bool anyOk = false;
                        for (int k = 0; k < oks.Length; k++)
                        {
                            string okF = oks[k].Trim();
                            if (okF.Length > 0 && s.HasFlag(okF)) { anyOk = true; break; }
                        }
                        if (!anyOk) return "已触发一次性事件 " + entry + " 且未达成成功标记 " + okList;
                    }
                }
            }
            return "";
        }

        static string CheckConflictExpr(SaveSnapshot s, string conflictCsv)
        {
            if (string.IsNullOrEmpty(conflictCsv)) return "";
            string[] parts = conflictCsv.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string tk = parts[i].Trim();
                if (tk.Length == 0) continue;
                if (tk.StartsWith("ab:", StringComparison.OrdinalIgnoreCase))
                {
                    int abId;
                    if (int.TryParse(tk.Substring(3), out abId) && s.HasAbility(abId))
                        return "已习得互斥天书(" + abId + ")";
                }
                else if (tk.StartsWith("anyother:", StringComparison.OrdinalIgnoreCase))
                {
                    string ignore = tk.Substring(9).Trim();
                    List<string> others = FindTriggeredHeroines(s, ignore);
                    if (others.Count > 0)
                        return "已攻略互斥红颜(" + others[0] + (others.Count > 1 ? ("等" + others.Count + "人") : "") + ")";
                }
                else if (s.HasFlag(tk))
                {
                    return "已触发互斥/失败标记 " + tk;
                }
            }
            return "";
        }

        static bool EvalSingleStatToken(SaveSnapshot s, string tok, out string textOut)
        {
            textOut = "";
            if (string.IsNullOrEmpty(tok)) return true;

            if (tok.StartsWith("flagor:", StringComparison.OrdinalIgnoreCase))
            {
                int bar = tok.IndexOf('|');
                if (bar > 7)
                {
                    string fId = tok.Substring(7, bar - 7).Trim();
                    string sub = tok.Substring(bar + 1).Trim();
                    string subText;
                    bool subOk = EvalSingleStatToken(s, sub, out subText);
                    if (s.HasFlag(fId))
                    {
                        textOut = "已完" + fId + "免门槛(✓)";
                        return true;
                    }
                    textOut = subText;
                    return subOk;
                }
            }

            string[] p = tok.Split(':');
            string kind = p[0].ToLowerInvariant();
            if (kind == "aff" && p.Length >= 4)
            {
                int nid, need;
                int.TryParse(p[1], out nid);
                int.TryParse(p[2], out need);
                string lbl = p[3];
                int cur = s.Aff(nid);
                bool ok = cur >= need;
                textOut = lbl + " (" + (cur < 0 ? "未结识" : (cur + "/" + need)) + (ok ? " ✓" : " 缺") + ")";
                return ok;
            }
            if (kind == "prop" && p.Length >= 5)
            {
                int g, idx, need;
                int.TryParse(p[1], out g);
                int.TryParse(p[2], out idx);
                int.TryParse(p[3], out need);
                string lbl = p[4];
                int cur = s.Prop(g, idx);
                bool ok = cur >= need;
                textOut = lbl + " (" + cur + "/" + need + (ok ? " ✓" : " 缺") + ")";
                return ok;
            }
            if (kind == "anyprop" && p.Length >= 3)
            {
                // 格式 anyprop:3:3:50/3:2:50/3:0:50:标签 中斜杠间含有冒号，合并 p[1..p.Length-2]
                string fullSpec = p[1];
                for (int k = 2; k < p.Length - 1; k++) fullSpec += ":" + p[k];
                string lbl = p[p.Length - 1];
                string[] alts = fullSpec.Split('/');
                bool ok = false;
                int bestCur = 0, bestNeed = 0;
                for (int i = 0; i < alts.Length; i++)
                {
                    string[] q = alts[i].Split(':');
                    if (q.Length < 3) continue;
                    int g, idx, need;
                    if (!int.TryParse(q[0], out g) || !int.TryParse(q[1], out idx) || !int.TryParse(q[2], out need)) continue;
                    int cur = s.Prop(g, idx);
                    if (cur >= need) ok = true;
                    if (i == 0 || cur > bestCur) { bestCur = cur; bestNeed = need; }
                }
                textOut = lbl + " (最高" + bestCur + "/" + bestNeed + (ok ? " ✓" : " 缺") + ")";
                return ok;
            }
            if (kind == "item" && p.Length >= 4)
            {
                int iid, need;
                int.TryParse(p[1], out iid);
                int.TryParse(p[2], out need);
                string lbl = p[3];
                int cur = s.ItemCount(iid);
                bool ok = cur >= need;
                textOut = lbl + " (" + cur + "/" + need + (ok ? " ✓" : " 缺") + ")";
                return ok;
            }
            if (kind == "money" && p.Length >= 3)
            {
                int need;
                int.TryParse(p[1], out need);
                string lbl = p[2];
                bool ok = s.Money >= need;
                textOut = lbl + " (现银" + s.Money + (ok ? " ✓" : " 缺") + ")";
                return ok;
            }
            return true;
        }

        static void EvaluateHeroineSteps(SaveSnapshot s, ProgressCard card, bool heroineDone)
        {
            List<HeroineEventDef> defs = CodexData.HeroineEventsFor(card.NpcId);
            if (defs == null || defs.Count == 0) return;

            bool hasSave = s != null && s.HasSave;
            bool inEndgameMap = hasSave && !s.InDevelop && s.Round >= 180;
            bool hasDirectConflict = false;
            Dictionary<string, string> brokenUpstream = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < defs.Count; i++)
            {
                HeroineEventDef e = defs[i];
                HeroineStepItem item = new HeroineStepItem();
                item.Seq = e.Seq;
                item.StepId = e.StepId;
                item.Title = e.Title;
                item.Mode = e.Mode;
                item.RoundStart = e.RoundStart;
                item.RoundEnd = e.RoundEnd;
                item.WindowText = FormatRoundWindow(e.RoundStart, e.RoundEnd);
                item.ConflictText = e.ConflictText ?? "";

                // 统计门槛与前置
                List<string> reqParts = new List<string>();
                bool allReqsOk = true;
                string upstreamBrokenBy = "";

                if (!string.IsNullOrEmpty(e.ReqFlags))
                {
                    string[] clauses = e.ReqFlags.Split(',');
                    for (int ci = 0; ci < clauses.Length; ci++)
                    {
                        string cl = clauses[ci].Trim();
                        if (cl.Length == 0) continue;
                        string[] alts = cl.Split('|');
                        bool clOk = false;
                        string brokenHit = "";
                        for (int ai = 0; ai < alts.Length; ai++)
                        {
                            string af = alts[ai].Trim();
                            if (af.Length == 0) continue;
                            if (hasSave && s.HasFlag(af)) { clOk = true; break; }
                            string bt;
                            if (brokenUpstream.TryGetValue(af, out bt)) brokenHit = bt;
                        }
                        if (!clOk) allReqsOk = false;
                        if (!clOk && brokenHit.Length > 0 && upstreamBrokenBy.Length == 0)
                            upstreamBrokenBy = brokenHit;
                        reqParts.Add("前置" + cl + (hasSave ? (clOk ? "(✓)" : "(缺)") : ""));
                    }
                }

                if (!string.IsNullOrEmpty(e.ReqStats))
                {
                    string[] stoks = e.ReqStats.Split(',');
                    for (int si = 0; si < stoks.Length; si++)
                    {
                        string st = stoks[si].Trim();
                        if (st.Length == 0) continue;
                        string txt = "";
                        bool ok = !hasSave || EvalSingleStatToken(s, st, out txt);
                        if (!ok) allReqsOk = false;
                        if (!string.IsNullOrEmpty(txt)) reqParts.Add(txt);
                    }
                }
                item.ReqSummary = reqParts.Count > 0 ? string.Join(" · ", reqParts.ToArray()) : "无前置门槛";

                // 判定当前步状态
                if (!hasSave)
                {
                    item.State = HeroineStepState.Upcoming;
                    item.StatusBadge = e.RoundStart >= 181 ? "○ 终局大地图" : ("○ " + ShortCnDate(e.RoundStart) + "开");
                }
                else
                {
                    bool doneFlagHit = HasAnyFlagCsv(s, e.DoneFlags);
                    string failReason = CheckFailExpr(s, e.FailFlags);
                    string confReason = CheckConflictExpr(s, e.ConflictFlags);

                    // 仙音第1步特殊处理：虽最终收集 M99000166 在终局写入，但养成三条件齐备且无冲突即标记筹备齐备
                    bool xianYinReady = (e.StepId == "仙音筹备" && !doneFlagHit && string.IsNullOrEmpty(failReason) && string.IsNullOrEmpty(confReason) && allReqsOk);

                    if (doneFlagHit || xianYinReady)
                    {
                        item.State = HeroineStepState.Done;
                        item.StatusBadge = xianYinReady ? "✓ 筹备齐备" : "✓ 已完成";
                    }
                    else if (!string.IsNullOrEmpty(failReason) || !string.IsNullOrEmpty(confReason))
                    {
                        hasDirectConflict = true;
                        item.State = HeroineStepState.Conflict;
                        item.TriggeredReason = !string.IsNullOrEmpty(failReason) ? failReason : confReason;
                        item.StatusBadge = "✗ 已冲突断链";
                    }
                    else if (!heroineDone && !string.IsNullOrEmpty(upstreamBrokenBy))
                    {
                        item.IsUpstreamCascade = true;
                        item.State = HeroineStepState.Conflict;
                        item.TriggeredReason = "上游步骤「" + upstreamBrokenBy + "」已错过或断链";
                        item.StatusBadge = "✗ 上游已断";
                    }
                    else if (e.RoundStart >= 181)
                    {
                        if (inEndgameMap)
                        {
                            if (allReqsOk)
                            {
                                item.State = HeroineStepState.AvailableNow;
                                item.StatusBadge = "● 当前可做";
                            }
                            else
                            {
                                item.State = HeroineStepState.InWindowBlocked;
                                item.StatusBadge = "▲ 缺前置";
                            }
                        }
                        else
                        {
                            item.State = HeroineStepState.Upcoming;
                            item.StatusBadge = "○ 终局大地图";
                        }
                    }
                    else if (s.Round > 0 && s.Round > e.RoundEnd)
                    {
                        item.State = HeroineStepState.Missed;
                        item.StatusBadge = "✗ 已错过";
                    }
                    else if (s.Round >= e.RoundStart && s.Round <= e.RoundEnd)
                    {
                        int rem = e.RoundEnd - s.Round + 1;
                        if (allReqsOk)
                        {
                            item.State = HeroineStepState.AvailableNow;
                            item.IsUrgent = (e.RoundStart == e.RoundEnd) || (rem <= 5);
                            item.StatusBadge = (e.RoundStart == e.RoundEnd) ? "● 本回合触发!" : ("● 可做·剩" + rem + "回");
                        }
                        else
                        {
                            item.State = HeroineStepState.InWindowBlocked;
                            item.StatusBadge = (e.RoundStart == e.RoundEnd) ? "▲ 缺前置·本回" : ("▲ 缺前置·剩" + rem + "回");
                        }
                    }
                    else
                    {
                        item.State = HeroineStepState.Upcoming;
                        item.StatusBadge = s.Round > 0 ? ("○ 差" + (e.RoundStart - s.Round) + "回") : ("○ " + ShortCnDate(e.RoundStart) + "开");
                    }
                }

                // 若本步已错过或断链且未攻略完结，将本步产出标记登记为上游断链（沈澜第7步朝廷线结局冲突除外，以免误标）
                if ((item.State == HeroineStepState.Missed || item.State == HeroineStepState.Conflict) &&
                    !string.IsNullOrEmpty(e.DoneFlags) && !heroineDone)
                {
                    string[] dfs = e.DoneFlags.Split(',');
                    for (int di = 0; di < dfs.Length; di++)
                    {
                        string df = dfs[di].Trim();
                        if (df.Length > 0 && !brokenUpstream.ContainsKey(df))
                            brokenUpstream[df] = e.Title;
                    }
                }

                if (item.State == HeroineStepState.Done) card.StepsDone++;
                else if (item.State == HeroineStepState.AvailableNow) card.StepsAvailable++;
                else if (item.State == HeroineStepState.InWindowBlocked) card.StepsBlocked++;
                else if (item.State == HeroineStepState.Missed) card.StepsMissed++;
                else if (item.State == HeroineStepState.Conflict) card.StepsConflict++;

                card.HeroineSteps.Add(item);
            }

            if (card.HeroineSteps.Count > 0)
            {
                if (heroineDone)
                {
                    card.OverallState = CondState.Done;
                    card.Badge = "已攻略";
                    card.ProgressRatio = 1f;
                }
                else if (card.StepsConflict > 0 || card.StepsMissed > 0 || card.OverallState == CondState.Failed)
                {
                    card.OverallState = CondState.Failed;
                    card.Badge = hasDirectConflict ? "已冲突断链" : (card.StepsMissed > 0 ? "有事件错过" : "已冲突断链");
                    card.ProgressRatio = (float)card.StepsDone / card.HeroineSteps.Count;
                }
                else if (card.StepsAvailable > 0)
                {
                    card.OverallState = CondState.InProgress;
                    card.Badge = "当前可做 " + card.StepsAvailable + " 项";
                    card.ProgressRatio = (float)card.StepsDone / card.HeroineSteps.Count;
                }
                else
                {
                    card.ProgressRatio = (float)card.StepsDone / card.HeroineSteps.Count;
                }
            }
        }

        // ── 组 3 · 再世孟尝（4 硬标记 + 15 男实时好感矩阵）──────────────────────
        struct MaleDef { public int NpcId; public string Name, QHead, Trait; }
        static readonly MaleDef[] Mengchang15 = new MaleDef[] {
            new MaleDef { NpcId=100091, Name="杨云", QHead="100091_01", Trait="爱美酒(百年酒+100)" },
            new MaleDef { NpcId=100092, Name="傅剑寒", QHead="100092_01", Trait="爱美酒(百年酒+100)" },
            new MaleDef { NpcId=100094, Name="任剑南", QHead="100094_01", Trait="爱琴谱/名画/百鸟朝凤" },
            new MaleDef { NpcId=100098, Name="萧遥", QHead="100098_01", Trait="爱美食/古籍" },
            new MaleDef { NpcId=100297, Name="陆少临", QHead="B100297", Trait="爱黄纸/美酒" },
            new MaleDef { NpcId=100299, Name="燕宇", QHead="100299_01", Trait="爱名剑/古董" },
            new MaleDef { NpcId=100072, Name="西门峰", QHead="100072_01", Trait="爱名剑/古董" },
            new MaleDef { NpcId=100085, Name="夏侯非", QHead="100085_01", Trait="爱茶叶/名刀" },
            new MaleDef { NpcId=100078, Name="关伟", QHead="100078_01", Trait="爱字帖/名刀" },
            new MaleDef { NpcId=100036, Name="古实", QHead="100036_01", Trait="爱茶叶/紫砂壶" },
            new MaleDef { NpcId=100043, Name="虚真", QHead="100043_02", Trait="爱经书/茶叶" },
            new MaleDef { NpcId=100089, Name="商仲仁", QHead="100089_01", Trait="爱字帖/刀剑" },
            new MaleDef { NpcId=100081, Name="唐冠南", QHead="100081_01", Trait="爱暗器/毒物/古玩" },
            new MaleDef { NpcId=100096, Name="巩光杰", QHead="100096_02", Trait="爱古董/药材" },
            new MaleDef { NpcId=100066, Name="史义", QHead="100066_01", Trait="爱美酒(百年酒+100)" }
        };

        public static List<ProgressCard> EvalMengchang(SaveSnapshot s, bool onlyUnfinished, out ProgressSummaryBanner banner)
        {
            List<ProgressCard> list = new List<ProgressCard>();
            int maxed = 0;
            for (int i = 0; i < Mengchang15.Length; i++)
                if (s.Aff(Mengchang15[i].NpcId) >= 100) maxed++;

            int flagDone = (s.HasFlag("7920123") ? 1 : 0) + (s.HasFlag("7900129") ? 1 : 0) +
                           (s.HasCollection("10007001") ? 1 : 0) + (s.HasFlag("4050001") ? 1 : 0);

            banner = new ProgressSummaryBanner();
            banner.Title = "再世孟尝";
            banner.Subtitle = "子结局 79 · 4 项硬性剧情标记 " + flagDone + "/4 · 15 位男性好友生死之交 " + maxed + "/15（点击任意角色直跳最爱礼物）";
            banner.CounterText = maxed + " / 15 满百";
            banner.Ratio = (maxed + flagDone) / 19f;

            // 顶部 4 项硬性事件总卡
            ProgressCard flagCard = new ProgressCard();
            flagCard.Id = "mc_flags";
            flagCard.Title = "硬性剧情与收集标记";
            flagCard.Badge = flagDone == 4 ? "全部达标" : ("已完成 " + flagDone + "/4");
            flagCard.Summary = "除 15 位男性好友全部好感 100 外，必须同时完成以下 4 个核心标记方可触发再世孟尝！";
            flagCard.AvatarQHead = "100092_01"; flagCard.AvatarChar = "孟"; flagCard.EndingImage = "Achi22010";
            flagCard.Conds.Add(FlagCond(s, "1. 酒馆豪饮终章(7920123 · 回合156~176)", "7920123", 176, ""));
            flagCard.Conds.Add(FlagCond(s, "2. 森林唐冠南/商仲仁战(7900129 · 需二人≥90)", "7900129", 180, ""));
            flagCard.Conds.Add(s.HasCollection("10007001")
                ? MakeCond("3. 武当寿宴相助古实(收集10007001)", "已达成", CondState.Done, -1f, "")
                : MakeCond("3. 武当寿宴相助古实(收集10007001)", "待触发", CondState.InProgress, -1f, ""));
            flagCard.Conds.Add(FlagCond(s, "4. 助巩光杰攻毒龙教(4050001 · 前置9009896)", "4050001", 170, ""));
            FinalizeCardRatio(flagCard);
            list.Add(flagCard);

            // 15 位男性好友卡片
            for (int i = 0; i < Mengchang15.Length; i++)
            {
                MaleDef m = Mengchang15[i];
                int aff = s.Aff(m.NpcId);
                if (onlyUnfinished && aff >= 100) continue;

                ProgressCard c = new ProgressCard();
                c.Id = "mc_" + m.NpcId;
                c.NpcId = m.NpcId;
                c.LiveAff = aff;
                c.Title = m.Name;
                c.Badge = aff >= 100 ? "生死之交" : (aff < 0 ? "未结识" : ("差 " + (100 - aff)));
                c.Summary = m.Trait;
                c.AvatarQHead = m.QHead;
                c.AvatarChar = m.Name.Substring(0, 1);
                c.OverallState = aff >= 100 ? CondState.Done : (aff < 0 ? CondState.Locked : CondState.InProgress);
                c.ProgressRatio = aff > 0 ? Math.Min(1f, aff / 100f) : 0f;
                c.RatioText = aff < 0 ? "未结识" : (aff + " / 100");
                c.ActionLabel = "送礼偏好 →";
                c.ActionUri = "codex://guide/gift/" + m.NpcId;
                c.Conds.Add(AffCond(s, "当前好感度", m.NpcId, 100));
                list.Add(c);
            }
            return list;
        }

        static string RoutineIconSpec(int id)
        {
            TongjianRoutineInfo r = CodexData.FindTongjianRoutine(id);
            return (r != null && !string.IsNullOrEmpty(r.Icon)) ? ("routine:" + r.Icon) : "";
        }

        static string NeigongIconSpec(int id)
        {
            TongjianNeigongInfo n = CodexData.FindTongjianNeigong(id);
            return (n != null && !string.IsNullOrEmpty(n.Icon)) ? ("neigong:" + n.Icon) : "";
        }

        // ── 组 4 · 顶级绝学与心法获取进度（凌波/辟邪/六脉 + 6 门易漏神功）──────
        public static List<ProgressCard> EvalKeyArts(SaveSnapshot s, out ProgressSummaryBanner banner)
        {
            List<ProgressCard> list = new List<ProgressCard>();
            int learned = 0;
            if (s.NeigongLv(60013) > 0) learned++;
            if (s.RoutineLv(70052) > 0) learned++;
            if (s.RoutineLv(70012) > 0) learned++;
            if (s.RoutineLv(70007) > 0) learned++;
            if (s.RoutineLv(10709) > 0) learned++;
            if (s.RoutineLv(70013) > 0) learned++;
            if (s.RoutineLv(70002) > 0) learned++;
            if (s.NeigongLv(60010) > 0) learned++;
            if (s.NeigongLv(60014) > 0 || s.NeigongLv(60011) > 0 || s.NeigongLv(60012) > 0) learned++;

            banner = new ProgressSummaryBanner();
            banner.Title = "顶级绝学前置";
            banner.Subtitle = "追踪凌波微步(11前置)、辟邪剑法(求剑前置+零红颜)、六脉神剑(6基本功)及 6 门高人气易漏神功。";
            banner.CounterText = "已习 " + learned + " / 9 组";
            banner.Ratio = learned / 9f;

            // 1. 凌波微步 (60013) — 11 项实测硬前置
            ProgressCard lb = new ProgressCard();
            lb.Id = "60013"; lb.Title = "凌波微步";
            bool hasLb = s.NeigongLv(60013) > 0;
            lb.Badge = hasLb ? ("已习 Lv." + s.NeigongLv(60013)) : "11项硬前置";
            lb.Summary = "闪避续航神功！闲逛逍遥谷事件 7920111（4年1月初~4年6月底）必须全部满足以下 11 项前置标记。";
            lb.AvatarQHead = "100017_01"; lb.AvatarChar = "凌"; lb.IconSpec = NeigongIconSpec(60013);
            lb.ActionLabel = "查看内功详情 →"; lb.ActionUri = "codex://guide/ng/60013";
            string[][] lbReqs = new string[][] {
                new string[] { "习得小无相功(1010607)", "1010607" },
                new string[] { "师父传艺前置(1010007)", "1010007" },
                new string[] { "忘忧前置·七贤(7900013)", "7900013" },
                new string[] { "忘忧书画链(2063004)", "2063004" },
                new string[] { "忘忧进阶链(7900008)", "7900008" },
                new string[] { "醉仙忘忧链(7700401)", "7700401" },
                new string[] { "忘忧汇合前置(7920001)", "7920001" },
                new string[] { "橘叟棋艺链①(7100151)", "7100151" },
                new string[] { "橘叟棋艺链②(7100171)", "7100171" },
                new string[] { "仙音乐理链(7000311)", "7000311" },
                new string[] { "忘忧收集标记(M00310014)", "M00310014" }
            };
            for (int i = 0; i < lbReqs.Length; i++)
                lb.Conds.Add(FlagCond(s, lbReqs[i][0], lbReqs[i][1], hasLb ? 0 : 170, ""));
            FinalizeCardRatio(lb);
            if (hasLb) { lb.OverallState = CondState.Done; lb.ProgressRatio = 1f; lb.RatioText = "已习得"; }
            list.Add(lb);

            // 2. 辟邪剑法 (70052) — 求剑全前置链 + 13 项红颜零攻略红线 + 七夕练功自宫
            ProgressCard px = new ProgressCard();
            px.Id = "70052"; px.Title = "辟邪剑法";
            bool hasPx = s.RoutineLv(70052) > 0;
            bool has9403 = s.HasFlag("9009403");
            bool fail9403Choice = !has9403 && (s.HasFlag("9009407") || s.HasFlag("9009402") || s.HasFlag("9009401"));
            bool miss9403Time = !has9403 && !hasPx && s.Round > 72;
            bool qiujianPreBlocked = fail9403Choice || miss9403Time;

            bool has7920029 = s.HasFlag("7920029");
            bool hasRawSword = s.OwnsItem(600052);
            bool hasAwakenSword = s.OwnsItem(600053);
            bool doneQiujian = hasPx || has7920029 || hasRawSword || hasAwakenSword;
            bool failQiujianWrong = !doneQiujian && s.HasFlag("7920002");
            bool missQiujianTime = !doneQiujian && !hasPx && s.Round > 156;
            List<string> blockers = FindTriggeredHeroines(s, "");

            px.Summary = "连击连斩天花板！完整链：2年市集劝齐丽屈服(9009403) → 4年1~4月剑法≥70逍遥谷求剑选「斑驳的牢房」(7920029) → 4年7月初七夕零红颜自宫(20400007，独追仙音可兼容)。";
            px.AvatarQHead = "100094_01"; px.AvatarChar = "辟"; px.IconSpec = RoutineIconSpec(70052);
            px.ActionLabel = "查看武功详情 →"; px.ActionUri = "codex://guide/ma/70052";

            // 1) 求剑前置：2年市集劝齐丽父女屈服 (9009403)
            if (has9403 || doneQiujian)
                px.Conds.Add(MakeCond("① 求剑前置·市集劝齐丽(9009403)", "已达成 (9009403)", CondState.Done, -1f, "codex://progress/heroine/100060"));
            else if (fail9403Choice)
                px.Conds.Add(MakeCond("① 求剑前置·市集劝齐丽(9009403)", "已锁死(选帮齐丽9009407)", CondState.Failed, -1f, "codex://progress/heroine/100060"));
            else if (miss9403Time)
                px.Conds.Add(MakeCond("① 求剑前置·市集劝齐丽(9009403)", "已错过(止2年11月上旬/R72)", CondState.Failed, -1f, "codex://progress/heroine/100060"));
            else if (s.Round >= 50)
                px.Conds.Add(MakeCond("① 求剑前置·市集劝齐丽(9009403)", "可做·市集选劝屈服(剩" + (72 - s.Round + 1) + "回)", CondState.InProgress, -1f, "codex://progress/heroine/100060"));
            else
                px.Conds.Add(MakeCond("① 求剑前置·市集劝齐丽(9009403)", "2年6月底~11月上旬(R50~72)市集", CondState.Locked, -1f, "codex://progress/heroine/100060"));

            // 2) 求剑硬门槛：剑法 ≥ 70
            if (doneQiujian && s.Prop(2, 3) < 70)
                px.Conds.Add(MakeCond("② 求剑硬门槛·剑法≥70", "已过求剑 (" + s.Prop(2, 3) + "/70)", CondState.Done, 1f, ""));
            else
                px.Conds.Add(PropCond(s, "② 求剑硬门槛·剑法≥70", 2, 3, 70, ""));

            // 3) 铸剑求剑选「斑驳的牢房」(7920029 / 600052)
            if (doneQiujian)
            {
                string qjMsg = hasPx ? "已完成求剑并习得剑法" :
                               (hasRawSword ? "已持铁剑辟邪(600052)" :
                               (hasAwakenSword ? "已觉醒连斩剑(600053)" : "已达成 (7920029)"));
                px.Conds.Add(MakeCond("③ 铸剑求剑·斑驳牢房(7920029)", qjMsg, CondState.Done, -1f, "codex://collect/eq/600052"));
            }
            else if (failQiujianWrong)
                px.Conds.Add(MakeCond("③ 铸剑求剑·斑驳牢房(7920029)", "已锁死(未选牢房/战败)", CondState.Failed, -1f, "codex://collect/eq/600052"));
            else if (qiujianPreBlocked)
                px.Conds.Add(MakeCond("③ 铸剑求剑·斑驳牢房(7920029)", "上游已断(缺9009403)", CondState.Failed, -1f, "codex://collect/eq/600052"));
            else if (missQiujianTime)
                px.Conds.Add(MakeCond("③ 铸剑求剑·斑驳牢房(7920029)", "已错过(止4年4月初/R156)", CondState.Failed, -1f, "codex://collect/eq/600052"));
            else if (s.Round >= 141)
            {
                string wMsg = (has9403 && s.Prop(2, 3) >= 70)
                    ? ("可做·逍遥谷选三(剩" + (156 - s.Round + 1) + "回)")
                    : ("窗口内·缺前置/剑法(剩" + (156 - s.Round + 1) + "回)");
                px.Conds.Add(MakeCond("③ 铸剑求剑·斑驳牢房(7920029)", wMsg, CondState.InProgress, -1f, "codex://collect/eq/600052"));
            }
            else
                px.Conds.Add(MakeCond("③ 铸剑求剑·斑驳牢房(7920029)", "4年1月初~4月初(R141~156)逍遥谷", CondState.Locked, -1f, "codex://collect/eq/600052"));

            // 4) 求剑减难：花卉 ≥ 50 破曼陀罗幻觉
            if (doneQiujian)
                px.Conds.Add(MakeCond("④ 求剑减难·花卉≥50(破幻觉)", "已过考验 (" + s.Prop(4, 7) + "/50)", CondState.Done, 1f, ""));
            else
                px.Conds.Add(PropCond(s, "④ 求剑减难·花卉≥50(破幻觉)", 4, 7, 50, ""));

            // 5) 13 项红颜零攻略红线
            px.Conds.Add(blockers.Count > 0
                ? MakeCond("⑤ 13项红颜零攻略红线", "已锁死！冲突：" + string.Join("、", blockers.ToArray()), CondState.Failed, -1f, "codex://progress/heroine")
                : MakeCond("⑤ 13项红颜零攻略红线", "全未触发 · 满足自宫条件", CondState.Done, -1f, ""));

            // 6) 七夕选练功(3071009)三连自宫(20400007)
            if (hasPx)
                px.Conds.Add(MakeCond("⑥ 七夕自宫·选练功(3071009)", "已习得 Lv." + s.RoutineLv(70052) + "/10", CondState.Done, -1f, ""));
            else if (s.HasFlag("3071008") || hasAwakenSword)
                px.Conds.Add(MakeCond("⑥ 七夕自宫·选练功(3071009)", "已弃自宫(选3071008/600053)", CondState.Failed, -1f, ""));
            else if (s.Round > 172)
                px.Conds.Add(MakeCond("⑥ 七夕自宫·选练功(3071009)", "已过4年7月七夕(未自宫)", CondState.Failed, -1f, ""));
            else if (failQiujianWrong || qiujianPreBlocked || missQiujianTime || blockers.Count > 0)
                px.Conds.Add(MakeCond("⑥ 七夕自宫·选练功(3071009)", "前置已断，无法触发自宫", CondState.Failed, -1f, ""));
            else if (doneQiujian)
                px.Conds.Add(MakeCond("⑥ 七夕自宫·选练功(3071009)", "就绪·4年7月初选二三连自宫", CondState.InProgress, -1f, ""));
            else
                px.Conds.Add(MakeCond("⑥ 七夕自宫·选练功(3071009)", "待求剑且零红颜后4年7月触发", CondState.Locked, -1f, ""));

            FinalizeCardRatio(px);
            if (hasPx)
            {
                px.Badge = "已习 Lv." + s.RoutineLv(70052);
                px.OverallState = CondState.Done;
                px.ProgressRatio = 1f;
                px.RatioText = "已习得";
            }
            else if (px.OverallState == CondState.Failed)
                px.Badge = "已锁死/错过";
            else if (!has9403)
                px.Badge = (s.Round >= 50 && s.Round <= 72) ? "可做·市集劝屈服" : "先做求剑前置";
            else if (!doneQiujian)
                px.Badge = (s.Round >= 141 && s.Round <= 156) ? "当前可做·求剑" : "待4年1~4月求剑";
            else
                px.Badge = "待4年7月七夕自宫";
            list.Add(px);

            // 3. 六脉神剑 (70012) — 6 项基本功全 100 + 蓝婷 80
            ProgressCard lm = new ProgressCard();
            lm.Id = "70012"; lm.Title = "六脉神剑";
            bool hasLm = s.RoutineLv(70012) > 0;
            lm.Badge = hasLm ? ("已习 Lv." + s.RoutineLv(70012)) : "6基本功全满";
            lm.Summary = "指爪范围割草之王！3年8月底~4年4月中旬蓝婷邀约剑湖宫(1100030)；若未全满，一阳指+内功100可保底学少商剑法。";
            lm.AvatarQHead = "100058_01"; lm.AvatarChar = "脉"; lm.IconSpec = RoutineIconSpec(70012);
            lm.ActionLabel = "查看武功详情 →"; lm.ActionUri = "codex://guide/ma/70012";
            lm.Conds.Add(AffCond(s, "蓝婷好感≥80", 100058, 80));
            lm.Conds.Add(FlagCond(s, "蓝婷剑湖宫前置(1100022)", "1100022", hasLm ? 0 : 158, "codex://progress/heroine/100058"));
            string[] bNames = new string[] { "眼功", "耳功", "软功", "硬功", "轻功", "内功" };
            for (int i = 0; i < 6; i++) lm.Conds.Add(PropCond(s, "基本功·" + bNames[i], 1, i, 100, ""));
            bool canBackup = s.HasFlag("9009946") && s.Prop(1, 5) >= 100;
            lm.Conds.Add(MakeCond("保底·少商剑法(一阳指+内功100)", canBackup ? "满足保底" : "未满足保底", canBackup ? CondState.Done : CondState.Locked, -1f, ""));
            FinalizeCardRatio(lm);
            if (hasLm) { lm.OverallState = CondState.Done; lm.ProgressRatio = 1f; lm.RatioText = "已习得"; }
            list.Add(lm);

            // 4. 降龙十八掌 (70007)
            ProgressCard xl = new ProgressCard();
            xl.Id = "70007"; xl.Title = "降龙十八掌";
            bool hasXl = s.RoutineLv(70007) > 0;
            xl.Badge = hasXl ? ("已习 Lv." + s.RoutineLv(70007)) : "4年5月初厨艺赛";
            xl.Summary = "杭州帮海鲨帮结识萧遥→养成多次喂食(8004041)→4年5月初萧遥带去厨艺大赛习得。";
            xl.AvatarQHead = "100098_01"; xl.AvatarChar = "龙"; xl.IconSpec = RoutineIconSpec(70007);
            xl.ActionLabel = "查看武功详情 →"; xl.ActionUri = "codex://guide/ma/70007";
            xl.Conds.Add(FlagCond(s, "杭州帮海鲨帮(10013004)", "10013004", hasXl ? 0 : 73, "codex://guide/scene/hangzhou"));
            xl.Conds.Add(FlagCond(s, "萧遥讨食链(8004041)", "8004041", hasXl ? 0 : 160, ""));
            xl.Conds.Add(AffCond(s, "萧遥好感≥60", 100098, 60));
            xl.Conds.Add(PropCond(s, "厨艺≥80（稳拿）", 3, 8, 80, ""));
            FinalizeCardRatio(xl);
            if (hasXl) { xl.OverallState = CondState.Done; xl.ProgressRatio = 1f; xl.RatioText = "已习得"; }
            list.Add(xl);

            // 5. 无敌极限流 (10709)
            ProgressCard wd = new ProgressCard();
            wd.Id = "10709"; wd.Title = "无敌极限流";
            bool hasWd = s.RoutineLv(10709) > 0;
            wd.Badge = hasWd ? ("已习 Lv." + s.RoutineLv(10709)) : "洛阳格斗场";
            wd.Summary = "杜康鸡神功进阶绝学！须杜康村轻功<30学鸡神功，再于洛阳格斗场悟性=100时单挑赢无戒。";
            wd.AvatarQHead = "B100014"; wd.AvatarChar = "鸡"; wd.IconSpec = RoutineIconSpec(10709);
            wd.ActionLabel = "查看武功详情 →"; wd.ActionUri = "codex://guide/ma/10709";
            bool hasChicken = s.RoutineLv(10708) > 0;
            wd.Conds.Add(MakeCond("前置：已习《杜康鸡神功》", hasChicken ? "已习得" : "未习得（杜康村限定）", hasChicken ? CondState.Done : (s.Round > 1 ? CondState.Failed : CondState.InProgress), -1f, "codex://guide/scene/dukang"));
            wd.Conds.Add(PropCond(s, "洛阳前悟性达到 100", 0, 4, 100, "codex://guide/scene/luoyang"));
            FinalizeCardRatio(wd);
            if (hasWd) { wd.OverallState = CondState.Done; wd.ProgressRatio = 1f; wd.RatioText = "已习得"; }
            list.Add(wd);

            // 6. 情意七剑 (70013)
            ProgressCard qy = new ProgressCard();
            qy.Id = "70013"; qy.Title = "情意七剑";
            bool hasQy = s.RoutineLv(70013) > 0;
            qy.Badge = hasQy ? ("已习 Lv." + s.RoutineLv(70013)) : "任清璇七夕线";
            qy.Summary = "最强情感续航剑法！需走完任清璇路线并在 4 年 7 月七夕赴忘忧谷/修罗宫择剑习得（受花卉加成）。";
            qy.AvatarQHead = "100054_02"; qy.AvatarChar = "情"; qy.IconSpec = RoutineIconSpec(70013);
            qy.ActionLabel = "查看武功详情 →"; qy.ActionUri = "codex://guide/ma/70013";
            qy.Conds.Add(MakeCond("《情意七剑》状态", hasQy ? ("已习 Lv." + s.RoutineLv(70013)) : "待七夕抉择后习得", hasQy ? CondState.Done : CondState.InProgress, -1f, "codex://progress/heroine/100054"));
            qy.Conds.Add(FlagCond(s, "任清璇攻略线(9101053)", "9101053", hasQy ? 0 : 172, "codex://progress/heroine/100054"));
            qy.Conds.Add(PropCond(s, "情意七剑加成·花卉≥100", 4, 7, 100, ""));
            FinalizeCardRatio(qy);
            if (hasQy) { qy.OverallState = CondState.Done; qy.ProgressRatio = 1f; qy.RatioText = "已习得"; }
            list.Add(qy);

            // 7. 野球拳 (70002)
            ProgressCard yq = new ProgressCard();
            yq.Id = "70002"; yq.Title = "野球拳";
            bool hasYq = s.RoutineLv(70002) > 0;
            yq.Badge = hasYq ? ("已习 Lv." + s.RoutineLv(70002)) : "齐丽七夕赠谱";
            yq.Summary = "高爆发传承神掌！需先完成齐丽攻略线，再于 4 年 7 月七夕拜访齐丽获赠《野球拳谱》（920015），满足实战≥150 研读习得。";
            yq.AvatarQHead = "100060_02"; yq.AvatarChar = "拳"; yq.IconSpec = RoutineIconSpec(70002);
            yq.ActionLabel = "查看武功详情 →"; yq.ActionUri = "codex://guide/ma/70002";
            yq.Conds.Add(MakeCond("《野球拳》状态", hasYq ? ("已习 Lv." + s.RoutineLv(70002)) : (s.OwnsItem(920015) ? "已持拳谱待研读" : "齐丽线4年7月七夕拜访赠谱"), hasYq ? CondState.Done : CondState.InProgress, -1f, "codex://progress/heroine/100060"));
            yq.Conds.Add(FlagCond(s, "齐丽攻略线(8054072)", "8054072", hasYq ? 0 : 172, "codex://progress/heroine/100060"));
            yq.Conds.Add(PropCond(s, "研读门槛·实战≥150", 0, 0, 150, ""));
            FinalizeCardRatio(yq);
            if (hasYq) { yq.OverallState = CondState.Done; yq.ProgressRatio = 1f; yq.RatioText = "已习得"; }
            list.Add(yq);

            // 8. 小无相功 vs 日月神功（42回合分水岭）
            ProgressCard xw = new ProgressCard();
            xw.Id = "60010"; xw.Title = "小无相功 vs 日月神功";
            bool hasXw = s.NeigongLv(60010) > 0, hasRy = s.NeigongLv(60002) > 0;
            xw.Badge = hasXw ? "已习小无相功" : (hasRy ? "已习日月神功" : (s.Round <= 42 ? ("距42回合剩 " + (42 - s.Round) + " 回合") : "已过第42回合"));
            xw.Summary = "2年5月上旬（第42回合）无瑕子传功：眼、耳、软、硬、轻五项基本功全≥60 习《小无相功》（凌波微步唯一硬前置，不含内功！），否则习《日月神功》。";
            xw.AvatarQHead = "100017_01"; xw.AvatarChar = "相"; xw.IconSpec = NeigongIconSpec(60010);
            xw.ActionLabel = "查看小无相功 →"; xw.ActionUri = "codex://guide/ng/60010";
            for (int i = 0; i < 5; i++) xw.Conds.Add(PropCond(s, bNames[i] + "≥60", 1, i, 60, ""));
            FinalizeCardRatio(xw);
            if (hasXw) { xw.OverallState = CondState.Done; xw.ProgressRatio = 1f; xw.RatioText = "已习小无相功"; }
            else if (hasRy) { xw.OverallState = CondState.Failed; xw.RatioText = "已转为日月神功"; }
            list.Add(xw);

            // 8. 大地图三大毕业内功
            ProgressCard b3 = new ProgressCard();
            b3.Id = "60014"; b3.Title = "大地图三大毕业内功";
            b3.Badge = "终局大地图";
            b3.Summary = "盟主线天山阿忠交怪鲶鱼拿《九阳神功》；天王线少林还经拿《洗髓经》、回逍遥谷拿《北冥神功》！";
            b3.AvatarQHead = "100043_02"; b3.AvatarChar = "阳"; b3.IconSpec = NeigongIconSpec(60014);
            b3.ActionLabel = "看终局大地图攻略 →"; b3.ActionUri = "codex://guide/scene/end_mengzhu";
            b3.Conds.Add(MakeCond("《九阳神功》(盟主·天山怪鲶鱼)", s.NeigongLv(60014) > 0 ? ("已习 Lv." + s.NeigongLv(60014)) : (s.HasCollection("M00225006") ? "已交怪鲶鱼" : "盟主线天山找阿忠"), s.NeigongLv(60014) > 0 ? CondState.Done : CondState.InProgress, -1f, "codex://guide/scene/end_mengzhu"));
            b3.Conds.Add(MakeCond("《北冥神功》(天王·逍遥谷)", s.NeigongLv(60011) > 0 ? ("已习 Lv." + s.NeigongLv(60011)) : "天王线大地图回逍遥谷触发", s.NeigongLv(60011) > 0 ? CondState.Done : CondState.InProgress, -1f, "codex://guide/scene/end_tianwang"));
            b3.Conds.Add(MakeCond("《洗髓经》(天王·少林还经)", s.NeigongLv(60012) > 0 ? ("已习 Lv." + s.NeigongLv(60012)) : "天王线少林归还易筋经触发", s.NeigongLv(60012) > 0 ? CondState.Done : CondState.InProgress, -1f, "codex://guide/scene/end_tianwang"));
            FinalizeCardRatio(b3);
            list.Add(b3);

            return list;
        }

        // ── 组 5 · 十四天书策略总控（含唯我毒尊互斥红灯）────────────────────────
        public static List<ProgressCard> EvalTactics(SaveSnapshot s, out ProgressSummaryBanner banner)
        {
            List<ProgressCard> list = new List<ProgressCard>();
            List<TacticInfo> all = CodexData.Tactics();
            int gotCount = 0;
            for (int i = 0; i < all.Count; i++) if (s.HasAbility(all[i].Id)) gotCount++;

            banner = new ProgressSummaryBanner();
            banner.Title = "十四天书总控";
            banner.Subtitle = "传闻前置(60021xx) → 对应技能满 100 且关联好友≥60 → 3年末~4年中（毒术R128~158/打猎R135~170/医术R100~170）夺宝战。";
            banner.CounterText = "已习 " + gotCount + " / " + all.Count;
            banner.Ratio = all.Count > 0 ? (float)gotCount / all.Count : 0f;
            if (s.HasFlag("7910001")) banner.WarningText = "【互斥警告】检测到已触发沈澜五毒宝典(7910001)，毒天书「唯我毒尊」已互斥锁定！";

            for (int i = 0; i < all.Count; i++)
            {
                TacticInfo t = all[i];
                bool got = s.HasAbility(t.Id);
                bool conflict = !string.IsNullOrEmpty(t.ConflictFlag) && s.HasFlag(t.ConflictFlag);
                bool isUnmounted = (t.Id == 12014);
                int endLimit = t.Id == 12013 ? 158 : 170;

                ProgressCard c = new ProgressCard();
                c.Id = t.Id.ToString();
                c.Title = t.Name;
                c.Badge = got ? "已习得" : (conflict ? "互斥锁死" : (isUnmounted ? "原版未挂载" : (t.Cost + "策略点")));
                c.Summary = t.Desc + " · " + t.NpcText;
                c.AvatarChar = t.Name.Substring(0, 1);
                c.IconSpec = t.Icon;
                c.ActionLabel = "天书收集 →"; c.ActionUri = "codex://collect/tactic/" + t.Id;

                if (isUnmounted && !got)
                    c.Conds.Add(MakeCond("原版 v1.0.3.1 数据表异常", "6002114/6001601 为 iType=0，纯原版常规无法刷出", CondState.Locked, -1f, ""));
                if (conflict && !got)
                    c.Conds.Add(MakeCond("互斥检测：沈澜五毒宝典(7910001)", "已触发沈澜线·本档不可拿唯我毒尊！", CondState.Failed, -1f, "codex://progress/heroine/100033"));
                if (t.PreludeId > 0)
                    c.Conds.Add(FlagCond(s, "传闻前置(" + t.PreludeId + ")", t.PreludeId.ToString(), (got || isUnmounted) ? 0 : endLimit, ""));
                if (t.SkillGroup >= 0 && t.SkillIdx >= 0)
                    c.Conds.Add(PropCond(s, t.SkillName + "修为", t.SkillGroup, t.SkillIdx, t.SkillNeed, ""));
                if (t.Id == 12009) c.Conds.Add(PropCond(s, "打铁修为", 3, 5, 100, ""));
                if (t.Id == 12011)
                {
                    c.Conds.Add(PropCond(s, "棋艺修为", 4, 1, 100, ""));
                    c.Conds.Add(PropCond(s, "绘画修为", 4, 4, 100, ""));
                    c.Conds.Add(PropCond(s, "书法修为", 4, 5, 100, ""));
                }
                if (t.Id == 12012)
                {
                    c.Conds.Add(PropCond(s, "炼丹修为", 3, 4, 100, ""));
                    c.Conds.Add(PropCond(s, "医术修为", 4, 3, 100, ""));
                }

                int npcOk = 0;
                for (int k = 0; k < t.NpcIds.Length; k++)
                    if (s.Aff(t.NpcIds[k]) >= t.NpcNeed) npcOk++;
                if (t.NpcIds.Length > 0)
                {
                    c.Conds.Add(MakeCond("好友≥" + t.NpcNeed + "（" + CodexData.Trunc(t.NpcText, 18) + "）",
                        npcOk + "/" + t.NpcIds.Length + " 人",
                        npcOk == t.NpcIds.Length ? CondState.Done : CondState.InProgress, (float)npcOk / t.NpcIds.Length, ""));
                }

                FinalizeCardRatio(c);
                if (got) { c.OverallState = CondState.Done; c.ProgressRatio = 1f; c.RatioText = "已习得"; }
                else if (conflict) { c.OverallState = CondState.Failed; c.RatioText = "互斥锁死"; }
                else if (isUnmounted) { c.OverallState = CondState.Locked; c.RatioText = "原版未挂载"; }
                list.Add(c);
            }
            return list;
        }

        // ── 组 6 · 经典组合子结局（6 大子结局严格对齐 ChildEndData）─────────────────
        public static List<ProgressCard> EvalCombos(SaveSnapshot s, out ProgressSummaryBanner banner)
        {
            List<ProgressCard> list = new List<ProgressCard>();
            banner = new ProgressSummaryBanner();
            banner.Title = "组合子结局";
            banner.Subtitle = "严格对齐原版 ChildEndData：追踪合家团圆、共饮杜康、济世救人、东瀛浪客、欢喜冤家、剑侠情缘 6 大组合结局。";

            bool inTw = s.HasFlag("6014034");
            bool inMz = s.HasFlag("6014030");

            // 1. 合家团圆 (CE 74)
            ProgressCard hj = new ProgressCard();
            hj.Id = "hejia"; hj.Title = "合家团圆"; hj.Badge = "逍遥五人 · 天王线";
            hj.Summary = "无瑕子、谷月轩、荆棘、老胡、王蓉好感度全部达到 100（且须完成天王线 6014034）。";
            hj.AvatarQHead = "100015_01"; hj.AvatarChar = "家"; hj.EndingImage = "Achi22007";
            hj.Conds.Add(AffCond(s, "无瑕子好感", 100017, 100));
            hj.Conds.Add(AffCond(s, "谷月轩好感", 100015, 100));
            hj.Conds.Add(AffCond(s, "荆棘好感", 100016, 100));
            hj.Conds.Add(AffCond(s, "老胡好感", 100019, 100));
            hj.Conds.Add(AffCond(s, "王蓉好感", 100021, 100));
            hj.Conds.Add(MakeCond("主线要求：天王归来(6014034)", inTw ? "已触发" : "须走天王线通关结算", inTw ? CondState.Done : CondState.InProgress, -1f, "codex://progress/ending/tianwang"));
            FinalizeCardRatio(hj); list.Add(hj);

            // 2. 共饮杜康 (CE 46 / CE 47)
            ProgressCard dk = new ProgressCard();
            dk.Id = "dukang_drink"; dk.Title = "共饮杜康"; dk.Badge = "酒剑三人 · 盟主/天王";
            dk.Summary = "杨云、傅剑寒、任剑南三人好感全满 100，完成共饮杜康事件(7900003)并于盟主或天王线通关。";
            dk.AvatarQHead = "100092_01"; dk.AvatarChar = "酒"; dk.EndingImage = "Achi22006";
            dk.Conds.Add(FlagCond(s, "共饮杜康事件(7900003)", "7900003", 175, ""));
            dk.Conds.Add(AffCond(s, "杨云好感", 100091, 100));
            dk.Conds.Add(AffCond(s, "傅剑寒好感", 100092, 100));
            dk.Conds.Add(AffCond(s, "任剑南好感", 100094, 100));
            dk.Conds.Add(MakeCond("主线要求：盟主或天王线", (inTw || inMz) ? "已进入兼容路线" : "须走盟主(6014030)或天王(6014034)线", (inTw || inMz) ? CondState.Done : CondState.InProgress, -1f, ""));
            FinalizeCardRatio(dk); list.Add(dk);

            // 3. 济世救人 (CE 71)
            ProgressCard js = new ProgressCard();
            js.Id = "jishi"; js.Title = "济世救人"; js.Badge = "杏林双沈 · 天王线";
            js.Summary = "医术达到 100、沈湘芸与怪医沈澜好感均满 100、完成关键事件(2073007)并走天王线(6014034)通关。";
            js.AvatarQHead = "100035_01"; js.AvatarChar = "医"; js.EndingImage = "Achi22005";
            js.Conds.Add(PropCond(s, "医术修为", 4, 3, 100, ""));
            js.Conds.Add(AffCond(s, "沈湘芸好感", 100035, 100));
            js.Conds.Add(AffCond(s, "沈澜好感", 100033, 100));
            js.Conds.Add(FlagCond(s, "医道关键事件(2073007)", "2073007", 175, ""));
            js.Conds.Add(MakeCond("主线要求：天王归来(6014034)", inTw ? "已触发" : "须走天王线通关结算", inTw ? CondState.Done : CondState.InProgress, -1f, "codex://progress/ending/tianwang"));
            FinalizeCardRatio(js); list.Add(js);

            // 4. 东瀛浪客 (CE 73)
            ProgressCard dy = new ProgressCard();
            dy.Id = "dongying"; dy.Title = "东瀛浪客"; dy.Badge = "攻略王蓉 · 天王线";
            dy.Summary = "攻略王蓉(好感100+厨艺终章3032009)且完成荒山救蓉(6002123)，于天王线(6014034)通关触发。";
            dy.AvatarQHead = "100021_02"; dy.AvatarChar = "蓉"; dy.EndingImage = "Achi22004";
            dy.ActionLabel = "看王蓉进度 →"; dy.ActionUri = "codex://progress/heroine/100021";
            dy.Conds.Add(AffCond(s, "王蓉好感", 100021, 100));
            dy.Conds.Add(FlagCond(s, "荒山救蓉(6002123)", "6002123", 150, ""));
            dy.Conds.Add(FlagCond(s, "小师妹厨艺终章(3032009)", "3032009", 170, ""));
            dy.Conds.Add(MakeCond("主线要求：天王归来(6014034)", inTw ? "已触发" : "须走天王线通关结算", inTw ? CondState.Done : CondState.InProgress, -1f, "codex://progress/ending/tianwang"));
            FinalizeCardRatio(dy); list.Add(dy);

            // 5. 欢喜冤家 (CE 72)
            ProgressCard hx = new ProgressCard();
            hx.Id = "huanxi"; hx.Title = "欢喜冤家"; hx.Badge = "小师妹普通 · 天王线";
            hx.Summary = "小师妹普通结局分支(3032008 · 未进攻略终章3032009)且走天王线(6014034)通关触发。";
            hx.AvatarQHead = "100021_02"; hx.AvatarChar = "欢"; hx.EndingImage = "Achi22004";
            hx.ActionLabel = "看王蓉进度 →"; hx.ActionUri = "codex://progress/heroine/100021";
            hx.Conds.Add(FlagCond(s, "小师妹普通结局标记(3032008)", "3032008", 170, ""));
            hx.Conds.Add(MakeCond("主线要求：天王归来(6014034)", inTw ? "已触发" : "须走天王线通关结算", inTw ? CondState.Done : CondState.InProgress, -1f, "codex://progress/ending/tianwang"));
            FinalizeCardRatio(hx); list.Add(hx);

            // 6. 剑侠情缘 (CE 48)
            ProgressCard jx = new ProgressCard();
            jx.Id = "jianxia"; jx.Title = "剑侠情缘"; jx.Badge = "傅剑寒 & 赵雅儿";
            jx.Summary = "源码实测唯一硬条件为森林护雅儿战败触发事件(9008507)，由傅剑寒救场并成全二人（与赵雅儿正线互斥）。";
            jx.AvatarQHead = "100055_01"; jx.AvatarChar = "侠"; jx.EndingImage = "Achi22001";
            jx.ActionLabel = "看赵雅儿进度 →"; jx.ActionUri = "codex://progress/heroine/100055";
            jx.Conds.Add(FlagCond(s, "森林护雅儿战败事件(9008507)", "9008507", 150, ""));
            jx.Conds.Add(s.HasFlag("9008518")
                ? MakeCond("与赵雅儿正线互斥", "已攻略赵雅儿(9008518)，本分支关闭", CondState.Failed, -1f, "")
                : MakeCond("分支兼容性", "未进赵雅儿正线(9008518)", CondState.Done, -1f, ""));
            FinalizeCardRatio(jx); list.Add(jx);

            int doneCount = 0;
            for (int i = 0; i < list.Count; i++)
                if (list[i].OverallState == CondState.Done) doneCount++;
            banner.CounterText = "达标 " + doneCount + " / " + list.Count + " 组";
            banner.Ratio = list.Count > 0 ? (float)doneCount / list.Count : 0f;
            return list;
        }

        // ── 组 7 · 当前回合与临期防错过雷达 ────────────────────────────────────
        public static List<ProgressCard> EvalRadar(SaveSnapshot s, out ProgressSummaryBanner banner)
        {
            List<ProgressCard> list = new List<ProgressCard>();
            int r = s.Round;
            banner = new ProgressSummaryBanner();
            banner.Title = "临期防错过雷达";
            banner.Subtitle = r > 0 && r <= 180
                ? ("当前 " + SaveSnapshot.RoundToCnDate(r) + "（第 " + r + "/180 回合），自动扫描未来 10 回合内即将过期的闲逛、光棍节与大地图节点。")
                : "当前处于大地图或序章阶段，以下列出全局光棍节与大地图行前提醒。";

            // 1. 光棍节 & 重要大地图里程碑倒计时卡
            ProgressCard mile = new ProgressCard();
            mile.Id = "milestones";
            mile.Title = "光棍节与大地图里程碑";
            mile.Badge = r <= 180 ? ("当前第 " + r + " 回合") : "已进大地图";
            mile.Summary = "提前备钱和材料，绝不错过绝版秘籍与四城限时支线！";
            mile.AvatarChar = "时";
            mile.ActionLabel = "查看养成 180 轴 →"; mile.ActionUri = "codex://guide/ref/timeline";

            AddMilestone(mile, r, 12, "1年光棍节 · 东方宝典(2000钱)", "codex://guide/ng/60003");
            AddMilestone(mile, r, 30, "洛阳城之行（备熊掌/虫草/3貂皮/金刚经/2万钱）", "codex://guide/scene/luoyang");
            AddMilestone(mile, r, 42, "师父传功（五项基本功全≥60→小无相功，否则日月）", "codex://progress/art/60010");
            AddMilestone(mile, r, 72, "2年光棍节 · 万年何首乌(20000钱)", "codex://guide/store/all");
            AddMilestone(mile, r, 73, "杭州城之行（备琴棋书画≥40/鉴定≥70/3万钱）", "codex://guide/scene/hangzhou");
            AddMilestone(mile, r, 101, "成都城之行（备战唐门毒尸案/扫骨尺剑齐天棍）", "codex://guide/scene/chengdu");
            AddMilestone(mile, r, 132, "3年光棍节 · 残花宝鉴(50000钱！)", "codex://guide/ng/60004");
            AddMilestone(mile, r, 136, "3年12月初 · 少年英雄会资格选拔", "codex://guide/quiz");
            AddMilestone(mile, r, 140, "3年12月底 · 华山少年英雄会（文试+武试夺冠）", "codex://guide/quiz");
            AddMilestone(mile, r, 172, "4年7月上旬 · 七夕抉择（情意七剑/野球拳谱/辟邪剑法）", "codex://progress/art/70052");
            AddMilestone(mile, r, 180, "4年8月底 · 终局大地图五线分流", "codex://progress/ending/mengzhu");
            FinalizeCardRatio(mile);
            list.Add(mile);

            // 2. 扫描未来 10 回合内即将过期的未完成闲逛事件
            int urgentCount = 0;
            if (r > 0 && r <= 180)
            {
                List<WanderDeadlineInfo> ws = CodexData.Wanders();
                List<WanderDeadlineInfo> due = new List<WanderDeadlineInfo>();
                for (int i = 0; i < ws.Count; i++)
                {
                    WanderDeadlineInfo w = ws[i];
                    if (w.IsPerm) continue;
                    if (s.HasFlag(w.Id)) continue;
                    if (r < w.RoundStart || r > w.RoundEnd) continue;
                    int rem = w.RoundEnd - r + 1;
                    if (rem <= 10) due.Add(w);
                }
                due.Sort(delegate(WanderDeadlineInfo a, WanderDeadlineInfo b)
                {
                    int ra = a.RoundEnd - r;
                    int rb = b.RoundEnd - r;
                    int cmp = ra.CompareTo(rb);
                    if (cmp != 0) return cmp;
                    int ta = string.IsNullOrEmpty(a.Tags) ? 1 : 0;
                    int tb = string.IsNullOrEmpty(b.Tags) ? 1 : 0;
                    return ta.CompareTo(tb);
                });

                urgentCount = due.Count;
                int cap = Math.Min(due.Count, 24);
                for (int i = 0; i < cap; i++)
                {
                    WanderDeadlineInfo w = due[i];
                    int rem = w.RoundEnd - r + 1;
                    ProgressCard wc = new ProgressCard();
                    wc.Id = "w_" + w.Id;
                    wc.Title = "[" + w.Location + "] " + w.Title;
                    wc.Badge = rem <= 1 ? "最后1回合！" : ("剩 " + rem + " 回合");
                    wc.Summary = (string.IsNullOrEmpty(w.Tags) ? "" : ("【" + w.Tags + "】")) + w.Summary +
                                 "（截止：" + SaveSnapshot.RoundToCnDate(w.RoundEnd) + "）";
                    wc.AvatarChar = w.Location.Length > 0 ? w.Location.Substring(0, 1) : "闲";
                    if (!string.IsNullOrEmpty(w.PrimaryNpc))
                    {
                        TongjianPersonInfo pi = CodexData.FindPerson(w.PrimaryNpc);
                        if (pi != null && !string.IsNullOrEmpty(pi.Portrait)) wc.AvatarQHead = pi.Portrait;
                    }
                    wc.OverallState = rem <= 2 ? CondState.Failed : CondState.InProgress;
                    wc.ProgressRatio = Math.Max(0.05f, 1f - (rem / 10f));
                    wc.RatioText = "止 " + SaveSnapshot.RoundToCnDate(w.RoundEnd);
                    if (!string.IsNullOrEmpty(w.Conditions))
                        wc.Conds.Add(MakeCond("触发条件", w.Conditions, CondState.InProgress, -1f, ""));
                    list.Add(wc);
                }
            }

            banner.CounterText = urgentCount > 0 ? (urgentCount + " 条临期") : "近期安全";
            banner.Ratio = urgentCount > 0 ? 0.9f : 0.1f;
            if (urgentCount > 0) banner.WarningText = "【临期预警】发现 " + urgentCount + " 条未完成的闲逛事件将在 10 回合内截止，建议优先安排体力触发！";
            return list;
        }

        static void AddMilestone(ProgressCard card, int curRound, int targetRound, string title, string uri)
        {
            if (curRound > targetRound)
            {
                card.Conds.Add(MakeCond(title, "已过(第" + targetRound + "回合)", CondState.Done, -1f, uri));
            }
            else if (curRound == targetRound)
            {
                card.Conds.Add(MakeCond(title, "就是本回合！立即执行！", CondState.Failed, 1f, uri));
            }
            else
            {
                int diff = targetRound - curRound;
                card.Conds.Add(MakeCond(title, "还有 " + diff + " 回合 (" + SaveSnapshot.RoundToCnDate(targetRound) + ")",
                    diff <= 5 ? CondState.InProgress : CondState.Locked, -1f, uri));
            }
        }

        // ── 组 8 · 圣堂隐藏难度 & 9 大可解锁天赋（跨周目 RoundManager）─────────
        public static List<ProgressCard> EvalTempleAndTalents(SaveSnapshot s, out ProgressSummaryBanner banner)
        {
            List<ProgressCard> list = new List<ProgressCard>();
            banner = new ProgressSummaryBanner();
            banner.Title = "圣堂与天赋解锁";
            banner.Subtitle = "跨周目云存档计数 · 累计通关 " + s.RoundFinishCount + " 次 · 圣堂之力 " + s.RoundTempleCount + " 层 · 乞丐通关 " + s.RoundBeggerCount + " 次";
            banner.CounterText = "通关 " + s.RoundFinishCount + " 次";
            banner.Ratio = Math.Min(1f, s.RoundFinishCount / 3f);

            // 圣堂入口与红蓝球卡片
            ProgressCard st = new ProgressCard();
            st.Id = "temple_gate";
            st.Title = "圣堂隐藏难度";
            st.Badge = s.RoundTempleCount > 0 ? ("已解锁 " + s.RoundTempleCount + " 层") : "未解锁";
            st.Summary = "盟主线名声≥500触发北丑授钥进圣堂，击败高难守卫后选红球可开启隐藏高难与圣堂之力叠加！";
            st.AvatarChar = "圣"; st.EndingImage = "Achi10008";
            st.ActionLabel = "看盟主圣堂攻略 →"; st.ActionUri = "codex://guide/scene/end_mengzhu";
            st.Conds.Add(PropCond(s, "本档名声（北丑授钥≥500）", 0, 3, 500, ""));
            st.Conds.Add(PropCond(s, "本档道德（掌门≥100）", 0, 2, 100, ""));
            st.Conds.Add(MakeCond("跨周目已获得圣堂之力层数", s.RoundTempleCount + " 层", s.RoundTempleCount > 0 ? CondState.Done : CondState.InProgress, -1f, ""));
            FinalizeCardRatio(st);
            list.Add(st);

            // 9 个可解锁天赋（来自 talents.tsv 中 isDefault == false）
            List<TalentInfo> tals = CodexData.Talents();
            int unlocked = 0, total = 0;
            for (int i = 0; i < tals.Count; i++)
            {
                TalentInfo t = tals[i];
                if (t.IsDefault) continue;
                total++;
                bool ok = IsTalentUnlocked(s, t);
                if (ok) unlocked++;

                ProgressCard tc = new ProgressCard();
                tc.Id = "tal_" + t.Id;
                tc.Title = "【" + t.GroupName + "】" + t.Name;
                tc.Badge = ok ? "已解锁" : "未解锁";
                tc.Summary = t.Desc;
                tc.AvatarChar = t.Name.Substring(0, 1);
                if (t.Id == 214) tc.EndingImage = "Achi21012";
                else if (t.Id == 304) tc.EndingImage = "Achi10007";
                else if (t.Id == 216) tc.EndingImage = "Achi31022";
                else if (t.Id == 218) tc.EndingImage = "Achi31047";
                else if (t.Id == 217) tc.EndingImage = "Achi10015";
                else if (t.Id == 215 || t.Id == 305 || t.Id == 306 || t.Id == 307) tc.EndingImage = "Achi10001";
                tc.OverallState = ok ? CondState.Done : CondState.InProgress;
                tc.ProgressRatio = ok ? 1f : 0f;
                tc.RatioText = ok ? "已解锁" : "待达成";
                tc.Conds.Add(MakeCond("解锁条件", t.UnlockText, ok ? CondState.Done : CondState.InProgress, -1f, ""));
                list.Add(tc);
            }
            banner.CounterText = "天赋解锁 " + unlocked + "/" + total;
            banner.Ratio = total > 0 ? (float)unlocked / total : 0f;
            return list;
        }

        static bool IsTalentUnlocked(SaveSnapshot s, TalentInfo t)
        {
            if (t.IsDefault) return true;
            // 严格对齐 UIStart IL 与 talents.tsv 实测解锁条件
            if (t.Id == 215 || t.Id == 305 || t.Id == 306 || t.Id == 307) return s.RoundFinishCount >= 1;
            if (t.Id == 216) return s.GetAchiNow(31022) >= 1;
            if (t.Id == 214) return s.IsAchiOpen(21012);
            if (t.Id == 218) return s.IsAchiOpen(31047);
            if (t.Id == 304) return s.IsAchiOpen(10007) || s.IsAchiOpen(20007);
            if (t.Id == 217) return s.RoundBeggerCount >= 1;
            return s.RoundFinishCount >= 1 && t.UnlockType == 1;
        }
    }
}
