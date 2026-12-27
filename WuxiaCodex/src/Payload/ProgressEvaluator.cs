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
        public string MeetGuide;    // 结识方法（再世孟尝 15 位男性好友卡片展示）
        public string StepsLabel;   // 自定义时间轴区标签（如 "前置步骤" / "倒推步骤"，空则默认 "关键事件"）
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

        static HeroineStepItem BuildStepItem(SaveSnapshot s, int seq, string stepId, string title, string mode,
            int rs, int re, bool done, string doneBadgeOverride, string conflictReason, string upstreamBrokenReason,
            bool allReqsOk, string reqSummary, string conflictText)
        {
            bool hasSave = s != null && s.HasSave;
            HeroineStepItem item = new HeroineStepItem();
            item.Seq = seq;
            item.StepId = stepId ?? "";
            item.Title = title;
            item.Mode = mode;
            item.RoundStart = rs;
            item.RoundEnd = re;
            item.WindowText = FormatRoundWindow(rs, re);
            item.ReqSummary = string.IsNullOrEmpty(reqSummary) ? "无前置门槛" : reqSummary;
            item.ConflictText = conflictText ?? "";

            if (!hasSave)
            {
                item.State = HeroineStepState.Upcoming;
                item.StatusBadge = rs >= 181 ? "○ 终局大地图" : ("○ " + ShortCnDate(rs) + "开");
                return item;
            }

            if (done)
            {
                item.State = HeroineStepState.Done;
                item.StatusBadge = string.IsNullOrEmpty(doneBadgeOverride) ? "✓ 已完成" : doneBadgeOverride;
            }
            else if (!string.IsNullOrEmpty(conflictReason))
            {
                item.State = HeroineStepState.Conflict;
                item.TriggeredReason = conflictReason;
                item.StatusBadge = "✗ 已冲突断链";
            }
            else if (!string.IsNullOrEmpty(upstreamBrokenReason))
            {
                item.IsUpstreamCascade = true;
                item.State = HeroineStepState.Conflict;
                item.TriggeredReason = upstreamBrokenReason;
                item.StatusBadge = "✗ 上游已断";
            }
            else if (s.Round > 0 && re > 0 && s.Round > re)
            {
                item.State = HeroineStepState.Missed;
                item.StatusBadge = "✗ 已错过";
            }
            else if (rs <= 0 || (s.Round >= rs && (re <= 0 || s.Round <= re)))
            {
                int rem = re > 0 ? (re - s.Round + 1) : 99;
                if (allReqsOk)
                {
                    item.State = HeroineStepState.AvailableNow;
                    item.IsUrgent = (rs == re) || (re > 0 && rem <= 5);
                    if (rs == re && rs > 0) item.StatusBadge = "● 本回合触发!";
                    else if (re > 0) item.StatusBadge = "● 可做·剩" + rem + "回";
                    else item.StatusBadge = "● 当前可做";
                }
                else
                {
                    item.State = HeroineStepState.InWindowBlocked;
                    if (rs == re && rs > 0) item.StatusBadge = "▲ 缺前置·本回";
                    else if (re > 0) item.StatusBadge = "▲ 缺前置·剩" + rem + "回";
                    else item.StatusBadge = "▲ 缺前置";
                }
            }
            else
            {
                item.State = HeroineStepState.Upcoming;
                item.StatusBadge = s.Round > 0 ? ("○ 差" + (rs - s.Round) + "回") : ("○ " + ShortCnDate(rs) + "开");
            }
            return item;
        }

        static void AddStepAndTally(ProgressCard card, HeroineStepItem item)
        {
            if (item.State == HeroineStepState.Done) card.StepsDone++;
            else if (item.State == HeroineStepState.AvailableNow) card.StepsAvailable++;
            else if (item.State == HeroineStepState.InWindowBlocked) card.StepsBlocked++;
            else if (item.State == HeroineStepState.Missed) card.StepsMissed++;
            else if (item.State == HeroineStepState.Conflict) card.StepsConflict++;
            card.HeroineSteps.Add(item);
        }

        static void FinalizeCustomTimeline(ProgressCard card, bool allDone, string doneBadge, string waitBadge)
        {
            if (card.HeroineSteps.Count == 0) return;
            bool hasDirectConflict = false;
            for (int i = 0; i < card.HeroineSteps.Count; i++)
            {
                HeroineStepItem st = card.HeroineSteps[i];
                if (st.State == HeroineStepState.Conflict && !st.IsUpstreamCascade) hasDirectConflict = true;
            }
            card.ProgressRatio = (float)card.StepsDone / card.HeroineSteps.Count;
            if (allDone)
            {
                card.OverallState = CondState.Done;
                card.Badge = doneBadge;
                card.ProgressRatio = 1f;
                card.RatioText = doneBadge;
            }
            else if (card.StepsConflict > 0 || card.StepsMissed > 0)
            {
                card.OverallState = CondState.Failed;
                card.Badge = hasDirectConflict ? "已冲突断链" : (card.StepsMissed > 0 ? "有事件错过" : "已冲突断链");
                card.RatioText = card.StepsDone + "/" + card.HeroineSteps.Count + " 步";
            }
            else if (card.StepsAvailable > 0)
            {
                card.OverallState = CondState.InProgress;
                card.Badge = "当前可做 " + card.StepsAvailable + " 项";
                card.RatioText = card.StepsDone + "/" + card.HeroineSteps.Count + " 步";
            }
            else
            {
                card.OverallState = CondState.InProgress;
                card.Badge = string.IsNullOrEmpty(waitBadge) ? ("进行中 " + card.StepsDone + "/" + card.HeroineSteps.Count) : waitBadge;
                card.RatioText = card.StepsDone + "/" + card.HeroineSteps.Count + " 步";
            }
        }

        static Dictionary<string, string> flagTitlesCache;
        static readonly string[] FlagTitlePairs = new string[] {
            "10031001", "忘忧谷打嫖获胜",
            "9009810", "森林初遇助史燕夺药",
            "9009815", "森林站巩光杰或旁观",
            "9009820", "森林助史燕夺药",
            "9009501", "城镇史燕被捕",
            "9009506", "城镇替史燕求情",
            "9009520", "森林探地宫",
            "9009530", "森林探地宫告白",
            "9009531", "地宫放弃或战败",
            "9009532", "地宫选无言以对",
            "9009540", "善良的史燕孤儿院事件",
            "9009543", "孤儿院定情",
            "7800020", "成都地宫定情夜叉",
            "1100010", "森林寻莽牯朱蛤",
            "1100019", "森林助蓝婷寻朱蛤",
            "1100021", "市集百草与毒龙之争",
            "1100022", "市集帮蓝婷说话",
            "1100030", "逍遥谷剑湖宫之约",
            "1100031", "答应蓝婷剑湖宫邀约",
            "1100040", "蓝婷对歌邀约",
            "1100041", "答应蓝婷对歌邀约",
            "10015003", "毒龙教向蓝婷告白",
            "9009700", "森林初遇救纪玟",
            "9109715", "森林救纪玟战巨蟒",
            "9009701", "茶馆品茗识蓝婷纪玟",
            "9009706", "茶馆招呼结识纪玟",
            "9009708", "茶馆再遇纪玟赠麻背弓",
            "9009710", "森林史义杀豹事件",
            "9009722", "森林助纪玟胜史义",
            "9009730", "茶馆偶遇同游邀约",
            "9009735", "茶馆选同游森林胜战",
            "9009737", "茶馆选同游酒馆",
            "9009738", "森林打猎护雏鸟",
            "9009739", "森林打猎护雏鸟战败",
            "9009742", "森林护雏鸟胜战",
            "9009744", "森林美人出浴",
            "9009747", "森林美人出浴退唐商",
            "9009750", "纪玟邀参加打猎招亲",
            "9009751", "答应参加打猎招亲",
            "9009758", "兽王庄招亲战巩光杰",
            "9009765", "兽王庄打猎招亲定情",
            "8051101", "忘忧谷湘芸救伤",
            "8051201", "忘忧谷小病童宛儿",
            "8051202", "忘忧谷宛儿读信",
            "8051203", "市集驿站寄礼予宛儿",
            "8051204", "忘忧谷宛儿康复告白",
            "9009401", "市集西门峰强买地",
            "9009403", "劝齐丽父女屈服",
            "9009407", "帮齐丽父女胜西门峰",
            "8054051", "市集代父卖艺碎大石",
            "8054055", "代齐师傅碎大石成功",
            "8054091", "市集帮齐丽卖艺一",
            "8054092", "同意帮齐丽卖艺",
            "8054101", "市集帮齐丽卖艺二",
            "8054201", "市集帮齐丽卖艺三",
            "8054301", "市集帮齐丽卖艺四",
            "7900093", "市集齐丽熬粥探病",
            "7900097", "喝下齐丽熬的粥",
            "9009936", "湖畔助李微之救金灵芝",
            "9009945", "李微之救金灵芝失手",
            "9009946", "湖畔习得一阳指",
            "9009215", "告知关伟对阿丽无意",
            "8054067", "尚无一阳指暂别齐老",
            "8054072", "一阳指救治齐老定情",
            "9001001", "城镇初遇秦红殇",
            "9001005", "城镇助秦红殇擒汉奸",
            "9002001", "湖畔吹笛猜曲",
            "9002002", "湖畔猜对春之曲",
            "9003001", "酒馆风波遇唐冠南",
            "9003015", "酒馆助秦红殇胜唐冠南",
            "9004001", "湖畔比试闭气",
            "9004007", "完成湖畔比试闭气",
            "9006001", "酒馆拼酒后邀约",
            "9006009", "选湖边散步吐真情",
            "9007001", "湖畔出海抗倭",
            "9007005", "出海抗倭决战定情",
            "8011003", "城镇高利贷初遇江瑜",
            "8011011", "城镇江瑜引荐风吹雪",
            "9009601", "酒馆与风吹雪品酒",
            "9009604", "酒馆答应风吹雪邀约",
            "9009610", "洛阳佳丽大会再遇吹雪",
            "9009612", "洛阳佳丽大会同行",
            "9009620", "湖畔偶听百花楼秘闻",
            "9009622", "识破百花楼秘闻",
            "9009625", "忘忧谷仙音谈百花楼",
            "9009626", "森林天龙教截杀",
            "9009631", "森林天龙教截杀救吹雪",
            "9009632", "逍遥谷金员外护卫",
            "9009641", "金员外护卫认同吹雪",
            "9009650", "茶馆刺杀卓人清救吹雪",
            "9009662", "茶馆胜战护下吹雪",
            "9009670", "森林天意城终战",
            "9009677", "天意城终战告白吹雪",
            "9009678", "与风吹雪结拜义兄妹",
            "9009682", "风吹雪天意城终战胜",
            "8000000", "湖畔初识傅剑寒",
            "9009004", "酒馆与傅剑寒两次饮酒",
            "9008001", "城镇姑妈认亲骗局",
            "9008002", "城镇选信任姑妈",
            "9008301", "三次表妹剧情切磋",
            "9009005", "城镇识破姑妈骗局",
            "9008401", "城镇西门峰被骗",
            "9008402", "帮西门峰抓女骗子",
            "9008403", "出手救助女骗子赵雅儿",
            "9008501", "森林护雅儿遇袭",
            "9008507", "森林护雅儿战败(剑侠情缘)",
            "9008508", "森林护雅儿胜战",
            "9008513", "忘忧谷邀游庙会",
            "9008516", "答应同游庙会",
            "9008518", "忘忧谷抚琴定情赵雅儿",
            "9101001", "湖畔初见任清璇",
            "9101009", "森林拯救岚儿再遇任清璇",
            "9101015", "森林救岚儿胜战",
            "9101016", "森林救岚儿战败",
            "9101005", "花痴授牡丹嫁接之术",
            "9101033", "洛阳花会得醉芙蓉花种",
            "7900123", "培育醉芙蓉赴忘忧谷",
            "7900125", "逍遥谷寻花痴培育醉芙蓉",
            "9101053", "七夕赴修罗宫定情",
            "3013001", "逍遥谷小师妹习武一",
            "3016001", "逍遥谷小师妹习武二",
            "3023001", "逍遥谷小师妹习武三",
            "6002120", "逍遥谷荒山救蓉",
            "6002123", "荒山救蓉胜野狼",
            "7900084", "逍遥谷小师妹采菇",
            "7900090", "小师妹采菇成功",
            "3032008", "小师妹欢喜冤家分支",
            "3032009", "小师妹厨房临别定情",
            "7800001", "森林初遇战黑熊",
            "7800003", "森林初遇助夜叉胜",
            "10001001", "洛阳江府寿宴不伤夜叉",
            "7800005", "森林遇袭救夜叉",
            "7800009", "森林救夜叉并应地宫之约",
            "2111003", "选择随师兄去杭州",
            "7800019", "未随行赴城地宫断链",
            "7800024", "杭州地宫密会夜叉",
            "4041007", "选择替师父去成都",
            "7800033", "第三次地宫定情与终战",
            "7800041", "成都外终战助夜叉获胜",
            "2073099", "怪医五次试毒出师",
            "6002112", "毒龙教蓝婷紧急求救传闻",
            "7910001", "森林七彩蛊王救沈澜",
            "7910008", "帮蓝婷夺五毒宝典",
            "7910019", "森林阻止蓝婷救沈澜",
            "7910025", "忘忧谷探望沈澜",
            "7910027", "忘忧谷再探沈澜(阻断天王线)",
            "7910042", "忘忧谷战夜叉护沈澜",
            "7910043", "医术70救治沈澜",
            "7910049", "医术不足沈澜断链",
            "7910058", "离谷追沈澜终章",
            "7900049", "城镇解围五岳四龙",
            "7900055", "城镇解围初识薇霓",
            "7900056", "茶馆再遇薇霓",
            "7900058", "茶馆随徐子骐营救薇霓",
            "7900065", "逍遥谷湖边纸鸢传情",
            "7900070", "城镇萧遥助营救薇霓",
            "7900073", "城镇救出薇霓",
            "7900078", "薇霓告别选沉默或战败",
            "7900079", "薇霓告别战败断链",
            "7900083", "薇霓告别选跟我走",
            "M99000168", "朝廷线黄沙紫衣",
            "M99000169", "朝廷线西域使节",
            "7900047", "将百鸟朝凤送给任剑南",
            "9100005", "森林助香儿入天王线",
            "6002117", "4年8月初开启天王线",
            "M99000088", "南贤居天王病倒",
            "M99000155", "西域雨枫问答",
            "M99000156", "洛阳小白豆浆",
            "M99000157", "任天翔过往记录",
            "M99000160", "蜀锦回报坏分支",
            "M99000161", "成都蜀锦回报完成",
            "M99000164", "忘忧谷把妹仙音对话",
            "M99000165", "忘忧谷邀仙音入队",
            "M99000166", "忘忧谷情订仙音",
            "6002101", "三才剑阵传闻前置",
            "6002102", "四象刀阵传闻前置",
            "6002103", "五行拳阵传闻前置",
            "6002104", "六合棍阵传闻前置",
            "6002105", "七星镖阵传闻前置",
            "6002106", "明察秋毫传闻前置",
            "6002107", "庖丁解牛传闻前置",
            "6002108", "动如脱兔传闻前置",
            "6002109", "铜墙铁壁传闻前置",
            "6002110", "愿者上钩传闻前置",
            "6002111", "左右开弓传闻前置",
            "6002113", "气汇百川传闻前置",
            "6002114", "惺惺相惜传闻前置"
        };

        static void EnsureFlagTitles()
        {
            if (flagTitlesCache != null) return;
            flagTitlesCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i + 1 < FlagTitlePairs.Length; i += 2)
                flagTitlesCache[FlagTitlePairs[i]] = FlagTitlePairs[i + 1];
        }

        static string FlagLabel(string id, Dictionary<string, string> localTitles)
        {
            if (string.IsNullOrEmpty(id)) return "关联事件";
            EnsureFlagTitles();
            string v;
            if (flagTitlesCache.TryGetValue(id, out v)) return v;
            if (localTitles != null && localTitles.TryGetValue(id, out v)) return v;
            return "关联事件";
        }

        static string FormatFlagExpr(string expr, Dictionary<string, string> localTitles)
        {
            if (string.IsNullOrEmpty(expr)) return "关联事件";
            string[] parts = expr.Split('|');
            List<string> labels = new List<string>();
            for (int i = 0; i < parts.Length; i++)
            {
                string tk = parts[i].Trim();
                if (tk.Length == 0) continue;
                string lb = FlagLabel(tk, localTitles);
                if (!labels.Contains(lb)) labels.Add(lb);
            }
            return labels.Count > 0 ? string.Join(" 或 ", labels.ToArray()) : "关联事件";
        }

        static string AbilityLabel(int abId)
        {
            if (abId == 12013) return "唯我毒尊";
            return "互斥天书";
        }

        // 检查 12 项红颜零攻略红线（供辟邪剑法、仙音、沈澜紫兮衣兮共用）
        struct HeroineCheck { public string Name; public string Flag; public bool IsCol; }
        static readonly HeroineCheck[] Bixie12 = new HeroineCheck[] {
            new HeroineCheck { Name = "夜叉", Flag = "7800020", IsCol = false },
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

        // 仙音(M0031#29981003) 与 沈澜紫兮衣兮(M0039#23990008) 实际检查夜叉终战(7800041)与薇霓告别(7900083)
        static List<string> FindEndingMutexHeroines(SaveSnapshot s, string ignoreFlag, bool checkWeiNiOverride)
        {
            List<string> hits = new List<string>();
            for (int i = 0; i < Bixie12.Length; i++)
            {
                string f = Bixie12[i].Flag;
                if (f == "7800020") f = "7800041";
                else if (f == "7900073") f = "7900083";
                if (!string.IsNullOrEmpty(ignoreFlag) && f == ignoreFlag) continue;
                if (f == "7900083")
                {
                    if (checkWeiNiOverride && (s.HasFlag("7900083") || s.HasCollection("M99000169")))
                        hits.Add(Bixie12[i].Name);
                    else if (!checkWeiNiOverride && s.HasFlag("7900083"))
                        hits.Add(Bixie12[i].Name);
                    continue;
                }
                bool has = Bixie12[i].IsCol ? s.HasCollection(f) : s.HasFlag(f);
                if (has) hits.Add(Bixie12[i].Name);
            }
            return hits;
        }

        // ── 组 1 · 主线结局与六大路线（可折叠完整条件+流程）──────────────────────
        public static List<ProgressCard> EvalEndings(SaveSnapshot s, out ProgressSummaryBanner banner)
        {
            List<ProgressCard> list = new List<ProgressCard>();
            int fame = s.Prop(0, 3);
            int ethics = s.Prop(0, 2);
            bool hasSave = s != null && s.HasSave;

            banner = new ProgressSummaryBanner();
            banner.Title = "六大主线与全结局触发条件";
            banner.Subtitle = "当前名声 " + fame + " · 道德 " + ethics + " · 悟性 " + s.Prop(0, 4) + "（所有入口回合、互斥标记、终战分支与 13 乞丐均按 v1.0.3.1 源码实测，点击可展开完整路线）";
            banner.CounterText = s.InDevelop ? ("第 " + s.Round + "/180 回合") : s.SceneCn;
            banner.Ratio = Math.Min(1f, s.Round / 180f);

            bool isEndgame = hasSave && s.Round >= 181;
            int minArt = Math.Min(Math.Min(s.Prop(4, 0), s.Prop(4, 1)), Math.Min(s.Prop(4, 5), s.Prop(4, 4)));
            bool metXiang = s.HasFlag("10013002") || s.HasFlag("M00130722") || s.HasFlag("M00130501");
            bool fcxCleared = s.HasFlag("9009682") || s.HasFlag("9009677") || s.HasFlag("9009678");
            bool shenLanProtected = s.HasFlag("7910027");
            bool twHelpedXiang = s.HasFlag("9100005");
            bool twGate = s.HasFlag("6002115") || s.HasFlag("6002117");
            bool hasWn = s.HasFlag("7900083") || s.HasCollection("M99000169");
            bool hasSl = s.HasFlag("7910058");

            // 1. 武林盟主线
            ProgressCard cMz = new ProgressCard();
            cMz.Id = "mengzhu"; cMz.Title = "武林盟主线"; cMz.Badge = "正派王道";
            cMz.Summary = "正派主线含武林盟主(1)、逍遥掌门(9)、逍遥大侠(10)及圣堂时空旅者(8)/白色异界(11)；夜叉攻略者可通云舟侠侣(12)。";
            cMz.AvatarQHead = "100017_01"; cMz.AvatarChar = "盟"; cMz.EndingImage = "Achi10001";
            cMz.ActionLabel = "盟主大地图攻略 →"; cMz.ActionUri = "codex://guide/scene/end_mengzhu";
            cMz.StepsLabel = "路线流程";
            cMz.Conds.Add(PropCond(s, "救荆棘① 轻功≥100", 1, 4, 100, ""));
            cMz.Conds.Add(AffCond(s, "救荆棘② 荆棘好感≥100", 100016, 100));
            cMz.Conds.Add(PropCond(s, "救活荆棘③ 医术≥100", 4, 3, 100, ""));
            cMz.Conds.Add(PropCond(s, "逍遥掌门① 道德≥100", 0, 2, 100, ""));
            cMz.Conds.Add(AffCond(s, "逍遥掌门② 无瑕子≥90", 100017, 90));
            cMz.Conds.Add(PropCond(s, "圣堂钥匙 名声≥500", 0, 3, 500, "codex://progress/temple"));
            bool mzEntered = s.HasFlag("6014030") ||
                (isEndgame && !s.HasFlag("6002117") && !s.HasQuest("M00202006") &&
                 !s.HasFlag("9010111") && !s.HasFlag("9010112") &&
                 !s.HasFlag("M00080001") && !s.HasFlag("M00131006"));
            AddStepAndTally(cMz, BuildStepItem(s, 1, "留正道", "4年8月底选留逍遥谷/正道", "养成入口", 180, 180, mzEntered, "✓ 已留正道", "", "", true,
                "R180 未随荆棘进天龙教，也不在 R176/177 转进天王/东厂/大忠", "终战战败→结局91「正义的乞丐」"));
            AddStepAndTally(cMz, BuildStepItem(s, 2, "M00996001", "武当抓方云华（大会硬标①）", "大地图主线", 181, 0, s.HasFlag("M00996001"), "", "", "", true,
                "诊断卓人清→取金翅鸟血/火凤凰/怪鲶鱼治愈→抓方云华", ""));
            AddStepAndTally(cMz, BuildStepItem(s, 3, "M99000039", "杭州丐帮 3 钥匙（大会硬标②）", "大地图主线", 181, 0, s.HasFlag("M99000039"), "", "", "", true,
                "杭州丐帮夺回 3 把火库钥匙交李浩", ""));
            AddStepAndTally(cMz, BuildStepItem(s, 4, "M00106001", "铸剑山庄解围（大会硬标③）", "大地图主线", 181, 0, s.HasFlag("M00106001"), "", "", "", true,
                "击退玄冥子/荆棘获神兵幽冥剑", ""));
            AddStepAndTally(cMz, BuildStepItem(s, 5, "M00160026", "乐山刀剑合一（大会硬标④）", "大地图主线", 181, 0, s.HasFlag("M00160026"), "", "", "", true,
                "调解天剑门与绝刀门（剑刀双100领悟《刀剑归真》）", ""));
            AddStepAndTally(cMz, BuildStepItem(s, 6, "M00346003", "援救华山 & 华山武林大会", "大地图主线", 181, 0, s.HasFlag("M00346003"), "", "", "",
                s.HasFlag("M00996001") && s.HasFlag("M00160026") && s.HasFlag("M99000039") && s.HasFlag("M00106001"),
                "4 项硬标全齐后找曹岱召开武林大会，战胜关长虹直攻天龙教", ""));
            AddStepAndTally(cMz, BuildStepItem(s, 7, "20000036", "洛阳李三 · 银雪狼皮换《雪狼大衣》", "可选前置", 181, 0, s.HasQuest("20000036") || s.OwnsItem(660022) || s.NeigongLv(60014) > 0, "", "", "", true,
                "不带纪玟大地图打狼得银雪狼皮→洛阳城外李三交灌铅骰子换「雪狼大衣」（⚠️与纪玟收狼互斥）", ""));
            AddStepAndTally(cMz, BuildStepItem(s, 8, "60014", "天山阿忠 · 习得《九阳神功》", "可选绝学", 181, 0, s.NeigongLv(60014) > 0, "", "", "", true,
                "携「雪狼大衣」交天山阿忠直习满级 10 重《九阳神功》（仅拿大衣不算完成！）", ""));
            AddStepAndTally(cMz, BuildStepItem(s, 9, "120405", "天龙教终战救荆棘 & 夜叉变体", "关键终战", 181, 0, s.HasMovieEvent(22040011) || s.HasMovieEvent(22040013) || s.HasMovieEvent(22040016), "", "", "",
                s.Prop(1, 4) >= 100 && s.Aff(100016) >= 100 && s.Prop(4, 3) >= 100,
                "拉住荆棘需轻功≥100+荆棘≥100，救活需再加医术≥100；若已攻略夜叉会进入变体战直接跳过龙王战直击荆棘",
                "战败→91 正义的乞丐"));
            AddStepAndTally(cMz, BuildStepItem(s, 10, "回谷分流", "盟主(1) / 掌门(9) / 大侠(10) / 云舟(12)", "结局分流", 181, 0, false, "", "", "",
                ethics >= 100 && s.Aff(100017) >= 90,
                "不达标(道德<100或无瑕子<90)→1武林盟主；双达标选①→9逍遥掌门 / 选②→10逍遥大侠；攻略夜叉选①→12云舟侠侣",
                "1/9/10 结算红颜子结局，12 无常规子结局"));
            AddStepAndTally(cMz, BuildStepItem(s, 11, "20000017", "北丑圣堂红蓝球", "圣堂隐藏", 181, 0, s.HasFlag("20000017") || s.HasFlag("20000018"), "", "", "",
                ethics >= 100 && s.Aff(100017) >= 90 && fame >= 500,
                "掌门且名声≥500触发北丑授钥，胜圣堂守卫进异界之门：蓝球→8时空旅者，红球→跨周目圣堂之力（当前跨周目圣堂之力 " + s.RoundTempleCount + " 层）",
                "圣堂战败→11 白色异界；进圣堂不播子结局"));
            FinalizeCardRatio(cMz);
            list.Add(cMz);

            // 2. 天王归来线
            ProgressCard cTw = new ProgressCard();
            cTw.Id = "tianwang"; cTw.Title = "天王归来线"; cTw.Badge = "安国侯真结局";
            cTw.Summary = "4年8月初(第176回合)天王总闸门：森林助香儿 ∧ 风吹雪终战胜；大地图拿《洗髓经》《北冥神功》，完整结算情圣与全部红颜子结局！";
            cTw.AvatarQHead = "100061_02"; cTw.AvatarChar = "天"; cTw.EndingImage = "Achi10003";
            cTw.ActionLabel = "天王大地图攻略 →"; cTw.ActionUri = "codex://guide/scene/end_tianwang";
            cTw.StepsLabel = "路线流程";
            cTw.Conds.Add(metXiang
                ? MakeCond("①杭州见香儿", "已完成", CondState.Done, 1f, "codex://guide/scene/hangzhou")
                : MakeCond("①杭州见香儿(四艺≥40)", s.Round > 73 ? "已过杭州(未见香儿!)" : ("最低四艺 " + minArt + "/40"), s.Round > 73 ? CondState.Failed : (minArt >= 40 ? CondState.Done : CondState.InProgress), Math.Min(1f, minArt / 40f), "codex://guide/scene/hangzhou"));
            cTw.Conds.Add(fcxCleared
                ? MakeCond("②风吹雪终战胜", "已达成(告白或兄妹皆可)", CondState.Done, -1f, "codex://progress/heroine/100061")
                : FlagCond(s, "②风吹雪终战胜", "9009682", 170, "codex://progress/heroine/100061"));
            cTw.Conds.Add(shenLanProtected
                ? MakeCond("③互斥：未走沈澜护花", "已触发忘忧谷再探沈澜·阻断森林助香儿！", CondState.Failed, -1f, "codex://progress/heroine/100033")
                : MakeCond("③互斥：未走沈澜护花", "无冲突", CondState.Done, -1f, ""));
            cTw.Conds.Add(twGate
                ? MakeCond("④4年8月初总闸门", "已触发进入天王线", CondState.Done, -1f, "codex://guide/scene/end_tianwang")
                : FlagCond(s, "④4年8月初助香儿入线", "9100005", 176, "codex://guide/scene/end_tianwang"));

            string twFailXiang = (!metXiang && hasSave && s.Round > 73) ? "杭州未满足琴棋书画全≥40见香儿，无法触发森林助香儿" : "";
            string twConfSl = (shenLanProtected && !twHelpedXiang) ? "已触发沈澜护花「忘忧谷再探战夜叉」，永久阻断森林助香儿" : "";
            AddStepAndTally(cTw, BuildStepItem(s, 1, "10013002", "杭州怡春院见香儿", "杭州73回", 73, 73, metXiang, "", "", "",
                minArt >= 40, "琴、棋、书、画四项全部 ≥40 进怡春院阁楼见到香儿（开启「爱上香儿」标记）", "零红颜档亦必须去见香儿！"));
            AddStepAndTally(cTw, BuildStepItem(s, 2, "9009682", "风吹雪天意城终战胜", "养成红颜", 43, 170, fcxCleared, "", "", "",
                true, "完成风吹雪前置并在天意城终战获胜（选告白或义兄妹皆算通关！故零红颜仙音/辟邪档也可进）",
                "三大断链坑：城镇初识须早于酒馆品酒；金员外护卫须早于湖畔一阳指；茶馆刺杀止第154回合！"));
            AddStepAndTally(cTw, BuildStepItem(s, 3, "9100005", "森林助香儿入天王线", "养成关键", 126, 174, twHelpedXiang, "", twConfSl, twFailXiang,
                metXiang && fcxCleared, "常规线第156~174回合闲逛森林助香儿；若走夜叉兼容线则第126~155回合森林触发",
                "严禁触发沈澜护花「忘忧谷再探战夜叉」！"));
            AddStepAndTally(cTw, BuildStepItem(s, 4, "6002115", "4年8月初总闸门开启天王线", "入口校验", 176, 176, twGate, "✓ 已入天王线", twConfSl,
                (!twHelpedXiang && hasSave && s.Round > 176) ? "未在4年8月初同时持有森林助香儿与风吹雪终战胜" : "", twHelpedXiang && fcxCleared,
                "第 176 回合唯一判定窗口：同时满足「森林助香儿」∧「风吹雪终战胜」即可入线", ""));
            int twTmzCnt = s.ItemCount(990125);
            bool twSaved = s.HasQuest("M99000086");
            bool twFdh = s.HasFlag("M99000102");
            bool twHasYj = s.ItemCount(990124) > 0 || s.HasFlag("M99000121") || s.NeigongLv(60012) > 0;
            bool twSick = s.HasFlag("M99000088");
            int twPleaCnt = (s.HasFlag("M99000092") ? 1 : 0) + (s.HasFlag("M99000093") ? 1 : 0) + (s.HasFlag("M99000094") ? 1 : 0) + (s.HasFlag("M99000095") ? 1 : 0) + (s.HasFlag("M99000096") ? 1 : 0);
            bool twGotGu = s.HasFlag("M99000089");
            bool twPleaDone = twPleaCnt >= 5 || twGotGu || s.HasFlag("M99000098") || s.HasFlag("M99000100");
            bool twTmzStarted = s.HasFlag("M99000100");
            bool twShaolinDone = s.NeigongLv(60012) > 0 || s.HasFlag("M99000121");
            bool twWudangDone = s.HasFlag("M99000104");
            bool twZhuJianDone = s.HasFlag("M99000111");
            bool twBaoZangDone = s.HasFlag("M99000112");
            bool twDaoJianDone = s.HasFlag("M00160026");
            bool twDuLongDone = s.HasFlag("M99000117");
            bool twXiuLuoDone = s.HasFlag("M99000109");
            bool twPiLiDone = s.HasFlag("M99000126");
            bool twDisguiseDone = s.HasFlag("M99000056") || s.HasFlag("M99000058");
            bool twLantingOk = s.HasFlag("10015003");
            int twLuAff = s.Aff(100297), twXyAff = s.Aff(100098);
            if (twGate)
            {
                cTw.Conds.Add(MakeCond("⑤救出天王厉苍天", twSaved ? "已完成(M99000086)" : "待易容→救人质→灵隐→洛阳地牢", twSaved ? CondState.Done : CondState.InProgress, -1f, "codex://guide/scene/end_tianwang"));
                cTw.Conds.Add(MakeCond("⑥投名状道具(≥5份)", twTmzCnt + "/5 份(8处共可拿9份)", twTmzCnt >= 5 ? CondState.Done : CondState.InProgress, Math.Min(1f, twTmzCnt / 5f), "codex://guide/scene/end_tianwang"));
                cTw.Conds.Add(MakeCond("⑦交差硬前置·武当抓方云华", twFdh ? "已完成(M99000102)" : "待触发(交投名状必检!)", twFdh ? CondState.Done : CondState.InProgress, -1f, "codex://guide/scene/end_tianwang"));
            }
            AddStepAndTally(cTw, BuildStepItem(s, 5, "M99000055", "杭州见易容高手苏三", "大地图主线", 181, 0, s.HasFlag("M99000055"), "", "", "", twGate,
                "先备神鱼×3(鱼贩16000钱/条或钓；当前 " + s.ItemCount(100205) + "/3)赴杭州见苏三", ""));
            AddStepAndTally(cTw, BuildStepItem(s, 6, "M99000056", "凑齐苏三三料（史燕或雷震天）", "大地图主线", 181, 0, twDisguiseDone, "", "", "", s.HasFlag("M99000055"),
                "史燕(M99000056)/雷震天(M99000058)互斥：①蓝晶矿×10换染料 ②七星棍换神奇面粉 ③唐伯虎点秋香4步换歌扇", ""));
            string twTongShenConf = (s.HasCollection("M99000084") && !s.HasTitle(20405))
                ? "已写入「等姨婆做好辣加」(M99000084)，人质判定全死，永久错过称号「通天神探」与10万钱！" : "";
            AddStepAndTally(cTw, BuildStepItem(s, 7, "20405", "成都疯人院救人质（通天神探）", "大地图主线", 181, 0, s.HasTitle(20405), "", twTongShenConf, "", twGate,
                "姨婆只问一次(切勿再对话免误触M99000084!)→宝福楼皮掌柜→海棉葆35000买(0道德)或强夺(-20道德,败→93)→秘方交皮掌柜(-20道德)→救人质获「通天神探」+10万钱", ""));
            AddStepAndTally(cTw, BuildStepItem(s, 8, "M99000076", "灵隐寺见「狂」拿地道钥匙", "大地图主线", 181, 0, s.HasFlag("M99000076"), "", "", "", twDisguiseDone,
                "前往杭州灵隐寺见「狂」拿到洛阳地道钥匙（仅代表已见狂，不代表已救出天王！）", ""));
            AddStepAndTally(cTw, BuildStepItem(s, 9, "M99000086", "洛阳地下迷宫击败「浪」救出天王", "大地图主线", 181, 0, twSaved, "", "", "", s.HasFlag("M99000076"),
                "持钥匙潜入洛阳地下迷宫击败看守「浪」(133001)真正救出天王厉苍天（写 M99000086）", ""));
            AddStepAndTally(cTw, BuildStepItem(s, 10, "990124", "大漠击退无戒夺《易筋经》", "大地图主线", 181, 0, twHasYj, "", "", "", twSaved,
                "大漠击退马贼无戒与沙漠黑盗(210103)夺取《易筋经》(990124)，用于少林归还习《洗髓经》", ""));
            AddStepAndTally(cTw, BuildStepItem(s, 11, "M99000088", "南贤居战关长虹 & 天王病倒", "大地图主线", 181, 0, twSick, "", "", "", twSaved,
                "南贤居战关长虹→天王病倒(医术≥80或曾怪医出师)；同时解锁仙音线小白与西域雨枫(M00278)！", ""));
            AddStepAndTally(cTw, BuildStepItem(s, 12, "M99000096", "西域 5 位民众求情说服怪医", "大地图主线", 181, 0, twPleaDone, "", "", "", twSick,
                "西域村落找 5 位胡族民众求情（已求情 " + twPleaCnt + "/5，M99000092~96）", ""));
            AddStepAndTally(cTw, BuildStepItem(s, 13, "M99000089", "说服怪医少女获七彩蛊王", "大地图主线", 181, 0, twGotGu, "", "", "", twPleaDone,
                "5 人求情完毕后找西域怪医沈澜取得「七彩蛊王」(M99000089)", ""));
            AddStepAndTally(cTw, BuildStepItem(s, 14, "M99000100", "南贤居治好天王并领投名状任务", "大地图主线", 181, 0, twTmzStarted, "", "", "", twGotGu || s.HasFlag("M99000098"),
                "回南贤居治好天王(M99000098)后对话天王接投名状差事(播放 29980036 写入 M99000100)", ""));
            AddStepAndTally(cTw, BuildStepItem(s, 15, "M99000124", "逍遥谷传承《北冥神功》", "毕业心法", 181, 0, s.NeigongLv(60011) > 0 || s.HasFlag("M99000124"), "", "", "", twGate,
                "回逍遥谷触发传承直接习得满级 10 重《北冥神功》", ""));
            AddStepAndTally(cTw, BuildStepItem(s, 16, "M99000121", "投名状① 少林还经习《洗髓经》(+1份)", "投名状", 181, 0, twShaolinDone, "", "", "", twTmzStarted && twHasYj,
                "领投名状后赴少林寺还《易筋经》习满级 10 重《洗髓经》，虚真另赠投名状×1" + (s.HasFlag("M99000123") ? "(已领✓)" : "(待触发M99000123)"), ""));
            AddStepAndTally(cTw, BuildStepItem(s, 17, "M99000104", "投名状② 武当抓方云华&古实签状(+1份·必做)", "投名状·硬前置", 181, 0, twWudangDone, "", "", "", twTmzStarted,
                "武当抓方云华 M99000102" + (twFdh ? "(✓)" : "(缺)") + " → 找古实签投名状 M99000104（M99000102 是交差硬前置！）", ""));
            AddStepAndTally(cTw, BuildStepItem(s, 18, "M99000111", "投名状③ 铸剑山庄解围(+1份)", "投名状", 181, 0, twZhuJianDone, "", "", "", twTmzStarted,
                "援救铸剑山庄(战210106)得幽冥剑 + 任剑南好感100 + 名声+30 + 投名状×1", ""));
            AddStepAndTally(cTw, BuildStepItem(s, 19, "M99000112", "投名状④ 宝藏岛三少百人斩(+1份)", "投名状", 181, 0, twBaoZangDone, "", "", "", twTmzStarted && twLuAff >= 60 && twXyAff >= 60,
                "杭州出海宝藏岛百人斩(战210107)：陆少临 " + Math.Max(0, twLuAff) + "/60 · 萧遥 " + Math.Max(0, twXyAff) + "/60", ""));
            AddStepAndTally(cTw, BuildStepItem(s, 20, "M00160026", "投名状⑤ 乐山大佛刀剑合一(+2份)", "投名状", 181, 0, twDaoJianDone, "", "", "", twTmzStarted,
                "乐山大佛调停天剑/绝刀门得投名状×2(516801)；剑刀双100同步领悟《刀剑归真》", ""));
            AddStepAndTally(cTw, BuildStepItem(s, 21, "M99000117", "投名状⑥ 毒龙教蓝婷(+1份)", "投名状", 181, 0, twDuLongDone, "", "", "", twTmzStarted && twLantingOk,
                "须已完成蓝婷线 10015003" + (twLantingOk ? "(✓)" : "(缺)") + " 后赴毒龙教领投名状×1", ""));
            AddStepAndTally(cTw, BuildStepItem(s, 22, "M99000109", "投名状⑦ 修罗宫救巩光杰(+1份)", "投名状", 181, 0, twXiuLuoDone, "", "", "", twTmzStarted,
                "百草门问讯(M99000108)→赴修罗宫击退阿修罗(战210105)救巩光杰得投名状×1", ""));
            AddStepAndTally(cTw, BuildStepItem(s, 23, "M99000126", "投名状⑧ 霹雳堂救秦斯龙(+1份)", "投名状", 181, 0, twPiLiDone, "", "", "", twTmzStarted,
                "杭州破庙秦红殇→绝龙骨×3换毽子→水蛭→蜡烛→铁匠钥匙→战秦红殇(210108)拿投名状×1", ""));
            AddStepAndTally(cTw, BuildStepItem(s, 24, "M99000099", "南贤居交 5 份投名状开启天都峰", "终战闸门", 181, 0, false, "", "", "", twTmzStarted && twTmzCnt >= 5 && twFdh,
                "当前持有投名状 " + twTmzCnt + "/5 份(8处共9份) · 武当抓方云华" + (twFdh ? "(✓)" : "(缺)") + "；选一立即进终战，选二可继续收人/做仙音线",
                "29980053 实检少林/毒龙/宝藏/刀剑/铸剑/修罗/霹雳 7 项阵营出场(无霹雳时默认古实)"));
            AddStepAndTally(cTw, BuildStepItem(s, 25, "120802", "天都峰三连战封「安国侯」", "结局终战", 181, 0, false, "", "", "", false,
                "真实战序：①战龙王(败→结局93有理想的乞丐) → ②护卫战黑衣人(选二可跳过!) → ③战朝廷戚将军(败→结局98火烧天都峰)",
                "全胜→结局3「安国侯」(完整结算情圣与全部红颜/组合子结局)"));
            FinalizeCardRatio(cTw);
            if (twGate) cTw.OverallState = CondState.Done;
            else if (shenLanProtected || (hasSave && s.Round > 176)) cTw.OverallState = CondState.Failed;
            list.Add(cTw);

            // 3. 龙王霸主线
            ProgressCard cLw = new ProgressCard();
            cLw.Id = "longwang"; cLw.Title = "龙王霸主线"; cLw.Badge = "天下霸图 / 武林霸主";
            cLw.Summary = "4年8月底(第180回合)龙王线精确 6 项条件(不查道德/名声/玄冥子!)；大漠含北风其凉(18)/浪子回头(97)/双霸主三分流！";
            cLw.AvatarQHead = "100016_01"; cLw.AvatarChar = "龙"; cLw.EndingImage = "Achi10002";
            cLw.ActionLabel = "龙王大地图攻略 →"; cLw.ActionUri = "codex://guide/scene/end_longwang";
            cLw.StepsLabel = "路线流程";
            bool lwEntered = s.HasFlag("6014012") || s.HasQuest("M00202006") || s.HasFlag("M00202021");
            bool lwToxicDone = s.HasFlag("2115016");
            bool lwTrialDone = s.HasFlag("2073099");
            bool lwLeshanDone = s.HasFlag("10016003");
            bool ycBlocks = s.HasFlag("7800041");
            bool dlBlocks = s.HasFlag("7910062");
            bool slMedBlocks = s.HasFlag("7910085");
            bool anyLwMutex = ycBlocks || dlBlocks || slMedBlocks;
            string lwMutexTxt = ycBlocks ? "已通夜叉线" : (dlBlocks ? "毒龙教与蓝婷翻脸" : (slMedBlocks ? "沈澜医术<70失败" : ""));

            cLw.Conds.Add(AffCond(s, "①荆棘好感≥70", 100016, 70));
            cLw.Conds.Add(lwToxicDone
                ? MakeCond("②学摧魂腐心掌", "已达成", CondState.Done, -1f, "")
                : FlagCond(s, "②试毒→学师叔掌", "2115016", 70, "codex://guide/scene/wangyou"));
            cLw.Conds.Add(FlagCond(s, "③乐山帮荆棘胜", "10016003", 168, ""));
            cLw.Conds.Add(anyLwMutex
                ? MakeCond("④三项互斥红线", "已阻断：" + lwMutexTxt, CondState.Failed, -1f, "")
                : MakeCond("④三项互斥红线", "无冲突(未通夜叉/未毒龙翻脸/未沈澜失败)", CondState.Done, -1f, ""));
            cLw.Conds.Add(MakeCond("⑤名声≥500分界(天下霸图)", fame >= 500 ? ("已达标 " + fame + "/500") : (fame + "/500(当前武林霸主)"), fame >= 500 ? CondState.Done : CondState.InProgress, Math.Min(1f, fame / 500f), ""));
            cLw.Conds.Add(FlagCond(s, "⑥入天龙教", "M00202006", 0, "codex://guide/scene/end_longwang"));

            string lwMissTrial = (!lwTrialDone && !lwToxicDone && hasSave && s.Round >= 70) ? "未在2年10月下旬前完成5次怪医试毒出师，无法于第70回合见师叔！" : "";
            AddStepAndTally(cLw, BuildStepItem(s, 1, "2073099", "忘忧谷完成 5 次怪医试毒出师", "忘忧谷≤69", 1, 69, lwTrialDone || lwToxicDone, "", "", "",
                true, "务必在 2年10月下旬(第70回合)之前赴忘忧谷找沈澜做完 5 次试毒习《五毒赤焰功》", "龙王线核心早期限时门槛！"));
            AddStepAndTally(cLw, BuildStepItem(s, 2, "2115016", "第70回合师叔传《摧魂腐心掌》", "自动事件", 70, 70, lwToxicDone, "", "", lwMissTrial,
                lwTrialDone, "2年10月下旬自动触发：已完成5次试毒出师即可见玄冥子学掌", "错过第70回合即永久无缘龙王线！"));
            AddStepAndTally(cLw, BuildStepItem(s, 3, "10016003", "荆棘≥70 & 乐山大佛助抢佛剑魔刀", "养成+剧情", 168, 168, lwLeshanDone, "", anyLwMutex ? lwMutexTxt : "", "",
                s.Aff(100016) >= 70, "4年6月中下旬乐山大佛帮二师兄战胜；且严禁夜叉线 / 毒龙教翻脸 / 沈澜医术败", "夜叉终战与龙王线严格互斥！"));
            AddStepAndTally(cLw, BuildStepItem(s, 4, "6014012", "4年8月底离谷进天龙教", "大地图入口", 180, 180, lwEntered, "✓ 已入天龙教", anyLwMutex ? lwMutexTxt : "",
                (!lwToxicDone && hasSave && s.Round > 70) ? "未习师叔摧魂腐心掌" : "", s.Aff(100016) >= 70 && lwToxicDone && lwLeshanDone && !anyLwMutex,
                "第180回合(4年8月底)6项条件全过→随荆棘入天龙教打服各大门派", "本开关不检查道德、名声与玄冥子好感！"));
            AddStepAndTally(cLw, BuildStepItem(s, 5, "M00202033", "大漠三分流：北风其凉 vs 浪子回头 vs 谋反", "大漠决断", 181, 0, s.HasFlag("M00202021") || s.HasFlag("M00202033"), "", "", "", true,
                "①追沈澜且大漠战胜→结局18「北风其凉」(败→86大漠孤魂)；②未追沈澜且选不搜怪医少女尸体→潜回逍遥谷战胜→结局97「浪子回头」",
                "若想登顶天下霸图，大漠必须搜尸走谋反线！"));
            AddStepAndTally(cLw, BuildStepItem(s, 6, "210067", "杀龙王·杀玄冥子·终战天王", "结局终战", 181, 0, false, "", "", "", fame >= 500,
                "联手玄冥子杀龙王→反杀玄冥子→正面胜天王：最终名声≥500→结局2「天下霸图」，<500→结局6「武林霸主」",
                "终战败→92 野心的乞丐；霸主线全程不播常规子结局"));
            FinalizeCardRatio(cLw);
            if (anyLwMutex || (!lwToxicDone && hasSave && s.Round > 70 && !lwEntered)) cLw.OverallState = CondState.Failed;
            list.Add(cLw);

            // 4. 朝廷 · 东厂线
            ProgressCard cDc = new ProgressCard();
            cDc.Id = "dongchang"; cDc.Title = "朝廷 · 东厂线"; cDc.Badge = "诚王 / 宝藏王 / 开国功臣";
            cDc.Summary = "杭州破庙必选海鲨帮 + 森林放走丁泓；4年8月上旬选诚王登宝藏岛，含宝藏王(7)/开国功臣(16)/西域使节(15)/紫兮衣兮(17)。";
            cDc.AvatarQHead = "100100_01"; cDc.AvatarChar = "东"; cDc.EndingImage = "Achi10007";
            cDc.ActionLabel = "东厂线大地图攻略 →"; cDc.ActionUri = "codex://guide/scene/end_dongchang";
            cDc.StepsLabel = "路线流程";
            bool dingDone = s.HasFlag("9010103");
            bool dingPre = s.HasFlag("9010100") || s.HasFlag("9010101");
            bool shaDone = s.HasFlag("10013004");
            bool qiDone = s.HasFlag("10013003");
            bool courtSealed = s.HasFlag("7900014");
            bool dcEntered = s.HasFlag("M00080001") || s.HasFlag("9010111");
            cDc.Conds.Add(dingDone
                ? MakeCond("①森林放走丁泓", "已达成", CondState.Done, -1f, "")
                : FlagCond(s, "①森林放走丁泓", "9010103", 176, ""));
            cDc.Conds.Add(shaDone
                ? MakeCond("②杭州必选海鲨帮", "已达成(安全双通)", CondState.Done, -1f, "codex://guide/scene/hangzhou")
                : MakeCond("②杭州必选海鲨帮", qiDone ? "杭州选了救戚将军·东厂锁死！" : (s.Round > 73 ? "杭州未选海鲨帮·锁死！" : "待杭州选海鲨帮"), s.Round > 73 ? CondState.Failed : CondState.InProgress, -1f, "codex://guide/scene/hangzhou"));
            cDc.Conds.Add(courtSealed
                ? MakeCond("③朝廷封线雷区(未撞利空)", "已触发森林遇利空法王·朝廷全封！", CondState.Failed, -1f, "")
                : MakeCond("③朝廷封线雷区(未撞利空)", "无封线雷", CondState.Done, -1f, ""));
            cDc.Conds.Add((hasWn && hasSl)
                ? MakeCond("④薇霓 vs 沈澜分支", "薇霓将覆盖沈澜紫兮衣兮", CondState.InProgress, -1f, "")
                : MakeCond("④薇霓/沈澜分支", hasWn ? "持薇霓→15西域使节" : (hasSl ? "独追沈澜→17紫兮衣兮" : "常规→7宝藏王/16开国功臣"), CondState.InProgress, -1f, ""));

            string dcBlock = qiDone ? "杭州破庙选了灵隐寺救戚将军，东厂线已锁死！" : ((!shaDone && hasSave && s.Round > 73) ? "杭州未取得海鲨帮线标记" : "");
            AddStepAndTally(cDc, BuildStepItem(s, 1, "10013004", "杭州破庙必选码头剿灭海鲨帮", "杭州73回", 73, 73, shaDone, "", qiDone ? "选了灵隐寺救戚将军" : "", "",
                true, "杭州破庙站队选二剿灭海鲨帮（注：萧遥好感仅影响薇霓，不影响进东厂/大忠线）", "选灵隐寺救戚将军会直接锁死东厂线！"));
            AddStepAndTally(cDc, BuildStepItem(s, 2, "9010103", "城镇遇萧遥 → 森林放走丁泓", "R121~176", 121, 176, dingDone, "", courtSealed ? "已触发森林遇利空封朝廷线" : "", dcBlock,
                shaDone || s.Round <= 73, (dingPre ? "已触发城镇遇史捕头，速去森林选二放走丁泓" : "先3年9月初~4年8月初城镇闲逛遇事，再去森林选二放走丁泓"), ""));
            AddStepAndTally(cDc, BuildStepItem(s, 3, "9010111", "4年8月上旬选一坚持帮助萧遥", "R177分流", 177, 177, dcEntered, "✓ 已入东厂线", courtSealed ? "已触发朝廷封线" : "", dcBlock,
                dingDone && shaDone, "第 177 回合(4年8月上旬)触发，选一「坚持帮助萧遥」（检海鲨帮10013004）→进东厂大地图", ""));
            AddStepAndTally(cDc, BuildStepItem(s, 4, "131001003", "杭州金风镖局事件", "大地图", 181, 0, s.HasFlag("131001003") || s.HasFlag("M00131003"), "", "", "", true,
                "完成杭州金风镖局东厂事件链并引出渡口陆少临", ""));
            AddStepAndTally(cDc, BuildStepItem(s, 5, "M00251003", "成都解救燕宇", "大地图", 181, 0, s.HasFlag("M00251003"), "", "", "", true,
                "赴成都及破庙解救被围攻的燕宇", ""));
            AddStepAndTally(cDc, BuildStepItem(s, 6, "M00080001", "扫平海鲨帮 3 连战", "大地图", 181, 0, s.HasFlag("20800001") || s.HasFlag("M00080001"), "", "", "", true,
                "扫平海鲨帮 3 连战", "前期任意主线战斗失败→结局94「诚王喜欢的乞丐」"));
            AddStepAndTally(cDc, BuildStepItem(s, 7, "28001003", "灵隐寺 2 连战", "大地图", 181, 0, s.HasFlag("28001003") || s.HasFlag("M00280007"), "", "", "", true,
                "灵隐寺协助诚王完成 2 连战", ""));
            AddStepAndTally(cDc, BuildStepItem(s, 8, "270001004", "西域村落 2 连战", "大地图", 181, 0, s.HasFlag("270001004") || s.HasFlag("M00270004"), "", "", "", true,
                "西域村落完成 2 连战", ""));
            AddStepAndTally(cDc, BuildStepItem(s, 9, "M003001", "随陆少临登宝藏岛 · 归隐 vs 入朝", "关键抉择", 181, 0, false, "", "", "", true,
                "扫光宝藏岛 41 箱并胜敌后二选一：①放弃当官归隐→结局7「宝藏王」(解锁老子有钱+播子结局)；②入朝为官进终战", ""));
            AddStepAndTally(cDc, BuildStepItem(s, 10, "21190008", "玄漓公战 → 大漠怪医 & 豹房终局", "结局分支", 181, 0, false, "", "", "", true,
                "玄漓公战(败→89可怜的乞丐)→大漠找怪医结算：①有薇霓线→15西域使节·东厂；②无薇霓+独追沈澜+零11红颜+豹房选①「傻蛋」→17紫兮衣兮；③其余→16开国功臣(后败→90)",
                "15/16 均播红颜子结局，17 独占沈澜无常规子结局"));
            FinalizeCardRatio(cDc);
            if (courtSealed || qiDone || (!shaDone && hasSave && s.Round > 73)) cDc.OverallState = CondState.Failed;
            list.Add(cDc);

            // 5. 朝廷 · 大忠线
            ProgressCard cDz = new ProgressCard();
            cDz.Id = "dazhong"; cDz.Title = "朝廷 · 大忠线"; cDz.Badge = "柯降龙 / 入朝为相";
            cDz.Summary = "只需森林放走丁泓且避开森林遇利空法王封线雷区（不锁杭州站队！）；含宝藏王(7)/入朝为相(14)/西域使节(13)/紫兮衣兮(17)。";
            cDz.AvatarQHead = "100098_01"; cDz.AvatarChar = "忠"; cDz.EndingImage = "Achi10004";
            cDz.ActionLabel = "大忠线大地图攻略 →"; cDz.ActionUri = "codex://guide/scene/end_dazhong";
            cDz.StepsLabel = "路线流程";
            bool dzEntered = s.HasFlag("M00131006") || s.HasFlag("9010112");
            cDz.Conds.Add(dingDone
                ? MakeCond("①森林放走丁泓", "已达成", CondState.Done, -1f, "")
                : FlagCond(s, "①森林放走丁泓", "9010103", 176, ""));
            cDz.Conds.Add(courtSealed
                ? MakeCond("②朝廷封线雷区(未撞利空)", "已触发森林遇利空法王·大忠全封！", CondState.Failed, -1f, "")
                : MakeCond("②朝廷封线防雷(未撞利空)", (metXiang && qiDone && s.Round >= 150 && s.Round <= 171) ? "高危!见香儿+救戚将军,R156~171勿去森林" : "安全(未触发封线)", CondState.Done, -1f, ""));
            cDz.Conds.Add(MakeCond("③杭州站队门槛", shaDone ? "已选海鲨帮(免疫森林封线)" : (qiDone ? "已选救戚将军(通大忠)" : "不强制锁死"), CondState.Done, -1f, "codex://guide/scene/hangzhou"));
            cDz.Conds.Add((hasWn && hasSl)
                ? MakeCond("④薇霓 vs 沈澜分支", "薇霓将覆盖沈澜紫兮衣兮", CondState.InProgress, -1f, "")
                : MakeCond("④薇霓/沈澜分支", hasWn ? "持薇霓→13西域使节" : (hasSl ? "独追沈澜→17紫兮衣兮" : "常规→7宝藏王/14入朝为相"), CondState.InProgress, -1f, ""));

            string dzSealTxt = courtSealed ? "杭州见香儿+救戚将军后在森林撞利空法王，已封死全部朝廷线！" : "";
            AddStepAndTally(cDz, BuildStepItem(s, 1, "站队自由", "杭州破庙站队（不卡大忠线）", "杭州73回", 73, 73, shaDone || qiDone || s.Round > 73, "", "", "",
                true, "选海鲨帮或救戚将军均可进大忠线；若见香儿且救戚将军，4年4~7月必须避开森林遇利空法王！", "强烈建议杭州选海鲨帮一劳永逸！"));
            AddStepAndTally(cDz, BuildStepItem(s, 2, "9010103", "城镇遇萧遥 → 森林放走丁泓", "R121~176", 121, 176, dingDone, "", dzSealTxt, "",
                true, "3年9月初~4年8月初城镇闲逛遇事，再去森林选二放走丁泓", ""));
            AddStepAndTally(cDz, BuildStepItem(s, 3, "7900014", "避开4年4~7月森林利空法王封线雷区", "防雷检查", 156, 171, shaDone || (!courtSealed && s.Round > 171), "✓ 已安全度过", dzSealTxt, "",
                true, "同时满足见香儿 + 救戚将军且4年4~7月初进森林会遇利空法王封死全部朝廷线！", ""));
            AddStepAndTally(cDz, BuildStepItem(s, 4, "9010112", "4年8月上旬选二联系丐帮", "R177分流", 177, 177, dzEntered, "✓ 已入大忠线", dzSealTxt,
                (!dingDone && hasSave && s.Round > 177) ? "未在森林放走丁泓" : "", dingDone && !courtSealed,
                "第 177 回合(4年8月上旬)选二「联系丐帮」（直跳9010112，不检杭州站队）入大忠线", "前期败→结局95「皇帝喜欢的乞丐」"));
            AddStepAndTally(cDz, BuildStepItem(s, 5, "M00131006", "杭州破庙会合柯降龙加入", "大地图", 181, 0, s.HasFlag("M00131006"), "", "", "", true,
                "赴杭州破庙会合柯降龙", ""));
            AddStepAndTally(cDz, BuildStepItem(s, 6, "M00193002", "成都找燕宇", "大地图", 181, 0, s.HasFlag("M00193002"), "", "", "", true,
                "赴成都联络燕宇", ""));
            AddStepAndTally(cDz, BuildStepItem(s, 7, "131001006", "海鲨帮 2 连战", "大地图", 181, 0, s.HasFlag("131001006") || s.HasFlag("M00080008"), "", "", "", true,
                "扫平海鲨帮 2 连战", ""));
            AddStepAndTally(cDz, BuildStepItem(s, 8, "M00280010", "灵隐寺追萧遥 2 连战", "大地图", 181, 0, s.HasFlag("M00280010"), "", "", "", true,
                "赴灵隐寺追萧遥完成 2 连战", ""));
            AddStepAndTally(cDz, BuildStepItem(s, 9, "M003001", "随李浩登宝藏岛 · 归隐 vs 入朝", "关键抉择", 181, 0, false, "", "", "", true,
                "扫光宝藏岛 41 箱并胜敌后二选一：①放弃当官归隐→结局7「宝藏王」(解锁老子有钱+播子结局)；②入朝进终局", ""));
            AddStepAndTally(cDz, BuildStepItem(s, 10, "21190007", "玄漓公战 → 大漠怪医 & 豹房终局", "结局分支", 181, 0, false, "", "", "", true,
                "玄漓公战(败→87被背叛的乞丐)→大漠找怪医结算：①有薇霓线→13西域使节·大忠；②无薇霓+独追沈澜+零11红颜+豹房选①→17紫兮衣兮；③其余→14入朝为相(后败→88)",
                "13/14 均播红颜子结局，17 无常规子结局"));
            FinalizeCardRatio(cDz);
            if (courtSealed) cDz.OverallState = CondState.Failed;
            list.Add(cDz);

            // 6. 夜叉线
            ProgressCard cYc = new ProgressCard();
            cYc.Id = "yacha"; cYc.Title = "夜叉线 · 云舟侠侣"; cYc.Badge = "严格 6 步硬链";
            cYc.Summary = "2年2月森林初遇→洛阳寿宴前3回合不伤→地宫双约→4年7月中旬终战获胜；盟主线主结局 12 云舟侠侣，或兼容天王线拿子结局 49 夜叉！";
            cYc.AvatarQHead = "100011_01"; cYc.AvatarChar = "夜"; cYc.EndingImage = "Achi10012";
            cYc.ActionLabel = "夜叉红颜明细 →"; cYc.ActionUri = "codex://progress/heroine/100011";
            cYc.StepsLabel = "6步硬链";
            bool y1 = s.HasFlag("7800003"), y2 = s.HasFlag("10001001"), y3 = s.HasFlag("7800009");
            bool y4 = s.HasFlag("7800024"), y5 = s.HasFlag("7800020"), y6 = s.HasFlag("7800041");
            cYc.Conds.Add(FlagCond(s, "①森林初遇助夜叉", "7800003", 29, ""));
            cYc.Conds.Add(FlagCond(s, "②洛阳寿宴不伤夜叉", "10001001", 30, "codex://guide/scene/luoyang"));
            cYc.Conds.Add(FlagCond(s, "③森林救夜叉选接受", "7800009", 49, ""));
            cYc.Conds.Add(FlagCond(s, "④杭州地宫密会", "7800024", 74, "codex://guide/scene/hangzhou"));
            cYc.Conds.Add(FlagCond(s, "⑤成都地宫定情", "7800020", 103, "codex://guide/scene/chengdu"));
            cYc.Conds.Add(FlagCond(s, "⑥终战助夜叉通关", "7800041", 174, ""));

            string ycU1 = (!y1 && hasSave && s.Round > 29) ? "已错过2年2月森林初遇助夜叉" : "";
            string ycU2 = ycU1.Length > 0 ? ycU1 : ((!y2 && hasSave && s.Round > 30) ? "洛阳寿宴未完成前3回合不伤夜叉" : "");
            string ycU3 = ycU2.Length > 0 ? ycU2 : ((!y3 && hasSave && s.Round > 49) ? "已错过2年4~6月森林救夜叉定情" : "");
            string ycU4 = ycU3.Length > 0 ? ycU3 : ((!y4 && hasSave && s.Round > 74) ? "已错过杭州地宫约会" : "");
            string ycU5 = ycU4.Length > 0 ? ycU4 : ((!y5 && hasSave && s.Round > 103) ? "已错过成都地宫约会" : "");
            AddStepAndTally(cYc, BuildStepItem(s, 1, "7800003", "森林初遇助夜叉胜", "森林窗口", 25, 29, y1, "", "", "", true,
                "2年2月初~2月底闲逛森林助夜叉战斗获胜", "超窗后后续全锁！"));
            AddStepAndTally(cYc, BuildStepItem(s, 2, "10001001", "洛阳江府寿宴前 3 回合绝不伤夜叉", "洛阳30回", 30, 30, y2, "", "", ycU1, y1,
                "酉时寿宴战前 3 回合不能打伤夜叉即可触发对白保留夜叉线", "不可用范围群攻误伤夜叉！"));
            AddStepAndTally(cYc, BuildStepItem(s, 3, "7800009", "森林再遇夜叉胜且选接受", "森林窗口", 36, 49, y3, "", "", ycU2, y2,
                "2年4月初~6月中旬闲逛森林胜战选「接受」", ""));
            AddStepAndTally(cYc, BuildStepItem(s, 4, "7800024", "去杭州 → 5 月初地宫密会", "R72~74", 72, 74, y4, "", "", ycU3, y3,
                "2年10月下旬选去杭州触发前置后，地宫再会夜叉", ""));
            AddStepAndTally(cYc, BuildStepItem(s, 5, "7800020", "去成都 → 5 月下旬地宫定情", "R101~103", 101, 103, y5, "", "", ycU4, y4,
                "3年5月初选去成都后，地宫幽会定情（注意：此处也计入 12 红颜禁线）", "若冲辟邪/仙音则勿攻略夜叉！"));
            AddStepAndTally(cYc, BuildStepItem(s, 6, "7800041", "4年7月中旬终战选一助夜叉胜", "R174终章", 174, 174, y6, "", "", ycU5, y5,
                "第174回合自动剧情选一相助并战胜（同时永久阻断龙王线！）", "此战败→结局99「讨厌蛇的乞丐」"));
            AddStepAndTally(cYc, BuildStepItem(s, 7, "22040016", "盟主线云舟侠侣 vs 天王线兼容", "结局二选一", 181, 0, s.HasMovieEvent(22040016), "", "", "", y6,
                "①走盟主线胜变体战(跳过龙王)选①→结局12「云舟侠侣」；②或第126~155回合森林助香儿走天王线→子结局49「夜叉」", ""));
            FinalizeCardRatio(cYc);
            if (y6) cYc.OverallState = CondState.Done;
            else if (ycU5.Length > 0 && hasSave && s.Round > 103) cYc.OverallState = CondState.Failed;
            list.Add(cYc);

            // 7. 特殊结局 · 子结局规则与全 13 乞丐图鉴
            ProgressCard cBg = new ProgressCard();
            int[] beggarIds = new int[] { 10015, 10016, 10017, 10018, 10019, 10020, 10021, 10022, 10023, 10024, 10025, 10026, 10027 };
            int begOpen = 0;
            List<string> missingBeg = new List<string>();
            string[] begNames = new string[] {
                "15正义(盟主败)", "16野心(龙王败)", "17有理想(天王龙王败)", "18诚王喜欢(东厂前败)", "19皇帝喜欢(大忠前败)",
                "20有妹子(唐冠南败)", "21讨厌蛇(夜叉R174败)", "22弱鸡侠(杜康鸡败)", "23大漠孤魂(沈澜龙王败)",
                "24被背叛(大忠玄漓败)", "25失败(大忠后败)", "26可怜(东厂玄漓败)", "27悲剧(东厂后败)"
            };
            for (int i = 0; i < beggarIds.Length; i++)
            {
                if (s.IsAchiOpen(beggarIds[i])) begOpen++;
                else missingBeg.Add(begNames[i]);
            }
            cBg.Id = "special_beggar";
            cBg.Title = "特殊结局 · 子结局规则与全 13 乞丐";
            cBg.Badge = begOpen + "/13 乞丐";
            cBg.Summary = "汇总 2 大早期战败彩蛋结局、13 种乞丐结局池（关联开局金饭碗与天赋「天生废柴」）及子结局生效总表。";
            cBg.AvatarChar = "丐"; cBg.EndingImage = "Achi10015";
            cBg.ActionLabel = "成就收集一览 →"; cBg.ActionUri = "codex://collect/achi";
            cBg.StepsLabel = "结局速查";
            cBg.Conds.Add(MakeCond("全 13 乞丐图鉴解锁", begOpen + "/13 种", begOpen >= 13 ? CondState.Done : CondState.InProgress, begOpen / 13f, "codex://collect/achi"));
            cBg.Conds.Add(MakeCond("乞丐中的霸主(金饭碗≥5种)", begOpen >= 5 ? ("已达标 (" + begOpen + "/5)") : (begOpen + "/5"), begOpen >= 5 ? CondState.Done : CondState.InProgress, Math.Min(1f, begOpen / 5f), ""));
            bool feiChaiUnlocked = s.GetAchiNow(31022) >= 1;
            cBg.Conds.Add(MakeCond("天赋·天生废柴(任意≥1乞丐)", feiChaiUnlocked ? ("已解锁 · 携废柴通关 " + s.RoundBeggerCount + " 次") : ("差 1 个乞丐结局（已解锁 " + begOpen + "/13）"), feiChaiUnlocked ? CondState.Done : CondState.InProgress, -1f, "codex://progress/temple"));
            cBg.Conds.Add(MakeCond("仅 9 个主结局播子结局", "1盟主/3安国侯/7宝藏王/9掌门/10大侠/13-16朝廷", CondState.Done, -1f, ""));

            AddStepAndTally(cBg, BuildStepItem(s, 1, "33 / 32", "早期两大特殊战败：弱鸡侠 & 有妹子的乞丐", "早期彩蛋", 0, 0, s.IsAchiOpen(10022) && s.IsAchiOpen(10020), "", "", "", true,
                "①33「弱鸡侠」：杜康村抓鸡 3 场任一场战败直接结束游戏！②32「有妹子的乞丐」：成都唐冠南战败且未完怪医 5 次试毒出师！", ""));
            AddStepAndTally(cBg, BuildStepItem(s, 2, "正邪4线+夜叉", "正邪五线终战败乞丐 / 大漠孤魂", "大线战败", 0, 0,
                s.IsAchiOpen(10015) && s.IsAchiOpen(10016) && s.IsAchiOpen(10017) && s.IsAchiOpen(10021) && s.IsAchiOpen(10023), "", "", "", true,
                "91正义的乞丐=盟主败 ｜ 92野心的乞丐=龙王败 ｜ 93有理想的乞丐=天王龙王战败 ｜ 98火烧天都峰=天王戚战败 ｜ 86大漠孤魂=霸主追沈澜败 ｜ 99讨厌蛇的乞丐=夜叉终战败", ""));
            AddStepAndTally(cBg, BuildStepItem(s, 3, "朝廷6乞丐", "东厂 & 大忠线 6 种乞丐失败分支", "朝廷战败", 0, 0,
                s.IsAchiOpen(10018) && s.IsAchiOpen(10019) && s.IsAchiOpen(10024) && s.IsAchiOpen(10025) && s.IsAchiOpen(10026) && s.IsAchiOpen(10027), "", "", "", true,
                "东厂：94诚王喜欢(前期败) / 89可怜(宝藏岛战玄漓公败) / 90悲剧(岛后败) ｜ 大忠：95皇帝喜欢(前期败) / 87被背叛(对玄漓公败) / 88失败(岛后败)",
                missingBeg.Count > 0 ? ("尚未解锁：" + string.Join("、", missingBeg.ToArray())) : "恭喜！13 种乞丐结局已全解锁！"));
            AddStepAndTally(cBg, BuildStepItem(s, 4, "iChildEndPlay", "全 33 主结局编号与子结局生效规则", "机制总表", 0, 0, true, "", "", "", true,
                "仅以下 9 个主结局结算红颜/技艺/组合子结局：1武林盟主、3安国侯、7宝藏王、9逍遥掌门、10逍遥大侠、13西域使节·大忠、14入朝为相、15西域使节·东厂、16开国功臣；其余均不播子结局（原版4/5号结局不可达）。", ""));
            FinalizeCardRatio(cBg);
            cBg.OverallState = begOpen >= 13 ? CondState.Done : CondState.InProgress;
            cBg.Badge = begOpen + "/13 乞丐";
            cBg.ProgressRatio = begOpen / 13f;
            cBg.RatioText = begOpen + "/13 已解锁";
            list.Add(cBg);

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
            new HeroineDef { NpcId=100059, Name="史燕", QHead="100059_01", EndingImg="Achi21001", Flag="9009543", NextHint="助史燕盗药→地宫鉴定≥50战夜叉→孤儿院告白定情", IsCol=false, IsSpecial=false },
            new HeroineDef { NpcId=100058, Name="蓝婷", QHead="100058_01", EndingImg="Achi21002", Flag="10015003", NextHint="杭州赎金发簪→森林寻朱蛤→剑湖宫邀约→毒龙教告白", IsCol=true, IsSpecial=false },
            new HeroineDef { NpcId=100056, Name="纪玟", QHead="100056_01", EndingImg="Achi21003", Flag="9009765", NextHint="毒蛇救美→茶馆/打猎≥50→美人出浴→兽王庄招亲", IsCol=false, IsSpecial=false },
            new HeroineDef { NpcId=100035, Name="沈湘芸", QHead="100035_01", EndingImg="Achi21004", Flag="8051204", NextHint="按顺序完成：小病童宛儿(忘忧)→宛儿读信(忘忧)→驿站寄礼(市集)→宛儿康复告白(忘忧)", IsCol=false, IsSpecial=false },
            new HeroineDef { NpcId=100060, Name="齐丽", QHead="100060_02", EndingImg="Achi21005", Flag="8054072", NextHint="市集帮卖艺→学一阳指+医术≥60救齐老", IsCol=false, IsSpecial=false },
            new HeroineDef { NpcId=100057, Name="秦红殇", QHead="100057_01", EndingImg="Achi21006", Flag="9007005", NextHint="杭州送禅地玉册→酒馆拼酒/湖畔憋气→出海抗倭助战", IsCol=false, IsSpecial=false },
            new HeroineDef { NpcId=100061, Name="风吹雪", QHead="100061_02", EndingImg="Achi21007", Flag="9009677", NextHint="高危断链！城镇初遇→酒馆→金员外→截杀→天意城终战告白", IsCol=false, IsSpecial=false },
            new HeroineDef { NpcId=100055, Name="赵雅儿", QHead="100055_01", EndingImg="Achi21008", Flag="9008518", NextHint="森林护雅儿战胜(败走剑侠情缘)→乐理≥70忘忧抚琴", IsCol=false, IsSpecial=false },
            new HeroineDef { NpcId=100054, Name="任清璇", QHead="100054_02", EndingImg="Achi21009", Flag="9101053", NextHint="救岚儿→种出醉芙蓉→4年7月七夕赴忘忧/修罗宫", IsCol=false, IsSpecial=false },
            new HeroineDef { NpcId=100021, Name="王蓉", QHead="100021_02", EndingImg="Achi21010", Flag="3032009", NextHint="小师妹习武1~3→荒山救蓉(必做！)→厨房临别定情", IsCol=false, IsSpecial=false },
            // 4 位特殊红颜
            new HeroineDef { NpcId=100011, Name="夜叉", QHead="100011_01", EndingImg="Achi10012", Flag="7800041", NextHint="森林初遇→洛阳寿宴不伤→杭州/成都地宫双约→4年7月终战胜战", IsCol=false, IsSpecial=true },
            new HeroineDef { NpcId=100033, Name="沈澜", QHead="100033_01", EndingImg="Achi10032", Flag="7910058", NextHint="怪医试毒五毒赤焰功→未拿唯我毒尊→朝廷线豹房选①「因为我是个傻蛋」", IsCol=false, IsSpecial=true },
            new HeroineDef { NpcId=990031, Name="薇霓公主", QHead="990031_03", EndingImg="Achi22008", Flag="7900083", NextHint="湖边纸鸢+徐子骐≥50+萧遥≥80→告别选跟我走→朝廷线西域使节", IsCol=false, IsSpecial=true },
            new HeroineDef { NpcId=100029, Name="仙音", QHead="100029_01", EndingImg="Achi21013", Flag="M99000166", NextHint="8051101(停在此步)+百鸟朝凤+乐理100+零其他红颜→天王病倒后小白→雨枫3-1-3-2→蜀锦真回报→忘忧谷情订", IsCol=true, IsSpecial=true }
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
            banner.WarningText = "提示：仅盟主、安国侯、宝藏王、逍遥掌门、逍遥大侠及朝廷正常通关路线结算情圣与红颜子结局 CG！";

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
                card.Conds.Add(MakeCond("红颜攻略完结", got ? "已达成" : "尚未达成", got ? CondState.Done : CondState.InProgress, -1f, ""));

                // 特殊额外核查
                if (h.NpcId == 100055) card.Conds.Add(PropCond(s, "乐理要求≥70", 4, 0, 70, ""));
                if (h.NpcId == 100060) card.Conds.Add(FlagCond(s, "一阳指前置", "9009946", 180, ""));
                if (h.NpcId == 100021) card.Conds.Add(FlagCond(s, "荒山救蓉必做", "6002123", 95, ""));
                if (h.NpcId == 100011) card.Conds.Add(FlagCond(s, "森林初遇硬前置", "7800003", 29, ""));
                if (h.NpcId == 100033)
                {
                    bool hasVenomBook = s.HasAbility(12013);
                    card.Conds.Add(hasVenomBook
                        ? MakeCond("互斥：毒天书唯我毒尊", "已学唯我毒尊·与沈澜冲突！", CondState.Failed, -1f, "codex://progress/tactic/12013")
                        : MakeCond("互斥：毒天书唯我毒尊", "未学唯我毒尊（安全）", CondState.Done, -1f, ""));
                    List<string> others = FindEndingMutexHeroines(s, "7910058", true);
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
                    int bncf = s.ItemCount(220382);
                    if (s.HasFlag("7900047"))
                        card.Conds.Add(MakeCond("保留《百鸟朝凤》(220382)", "已送给任剑南·缺谱阻断！", CondState.Failed, -1f, ""));
                    else if (bncf >= 1)
                        card.Conds.Add(MakeCond("保留《百鸟朝凤》(220382)", "背包持有×" + bncf + "（只检不耗）", CondState.Done, -1f, ""));
                    else
                        card.Conds.Add(MakeCond("保留《百鸟朝凤》(220382)", "尚未取得（杜康村虎鞭换招弟）", CondState.InProgress, -1f, "codex://guide/scene/dukang"));

                    if (s.HasFlag("8051101"))
                        card.Conds.Add(MakeCond("隐藏前置：沈湘芸救伤(8051101)", "已完成（切勿推进至8051204）", CondState.Done, -1f, ""));
                    else if (s.HasSave && s.Round > 100 && !got)
                        card.Conds.Add(MakeCond("隐藏前置：沈湘芸救伤(8051101)", "已过 R100 窗口·无法写 M99000157！", CondState.Failed, -1f, ""));
                    else
                        card.Conds.Add(MakeCond("隐藏前置：沈湘芸救伤(8051101)", "需 R70~100 忘忧谷触发（湘芸≥50）", CondState.InProgress, -1f, ""));

                    if (!got)
                    {
                        if (s.HasCollection("M99000155") && s.ItemCount(990131) <= 0 && !s.HasCollection("M99000161"))
                            card.Conds.Add(MakeCond("西域雨枫问答(M99000155)", "已结束但无眼泪结晶·答错锁死！", CondState.Failed, -1f, ""));
                        if (s.HasCollection("M99000156") && !s.HasCollection("M99000157"))
                            card.Conds.Add(MakeCond("洛阳小白豆浆(M99000156)", "已喝但缺任天翔过往·时序/前置锁死！", CondState.Failed, -1f, ""));
                        if (s.HasCollection("M99000160"))
                            card.Conds.Add(MakeCond("成都蜀锦回报互斥锁", "已误触坏分支 M99000160·永久锁死！", CondState.Failed, -1f, ""));
                    }

                    List<string> others = FindEndingMutexHeroines(s, "", false);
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
            banner.Subtitle = roundInfo + " · 十女主 " + stdDone + "/10 · 荒山救小师妹：" + (savedRong ? "已达成" : "待完成") +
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

        static string CheckFailExpr(SaveSnapshot s, string failExprs, Dictionary<string, string> localTitles)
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
                    if (s.HasFlag(cl)) return "已触发断链条件：" + FlagLabel(cl, localTitles);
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
                        if (!anyOk) return "已触发「" + FlagLabel(entry, localTitles) + "」但未达成「" + FormatFlagExpr(okList, localTitles) + "」";
                    }
                }
            }
            return "";
        }

        static string CheckConflictExpr(SaveSnapshot s, string conflictCsv, Dictionary<string, string> localTitles)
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
                        return "已习得互斥天书（" + AbilityLabel(abId) + "）";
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
                    return "已触发互斥或失败条件：" + FlagLabel(tk, localTitles);
                }
            }
            return "";
        }

        static bool EvalSingleStatToken(SaveSnapshot s, string tok, Dictionary<string, string> localTitles, out string textOut)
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
                    bool subOk = EvalSingleStatToken(s, sub, localTitles, out subText);
                    if (s.HasFlag(fId))
                    {
                        textOut = "已完成「" + FlagLabel(fId, localTitles) + "」免门槛(✓)";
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

            Dictionary<string, string> localTitles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int di = 0; di < defs.Count; di++)
            {
                HeroineEventDef d = defs[di];
                if (string.IsNullOrEmpty(d.Title)) continue;
                if (!string.IsNullOrEmpty(d.StepId)) localTitles[d.StepId] = d.Title;
                if (!string.IsNullOrEmpty(d.DoneFlags))
                {
                    string[] dfs = d.DoneFlags.Split(',');
                    for (int fi = 0; fi < dfs.Length; fi++)
                    {
                        string df = dfs[fi].Trim();
                        if (df.Length > 0 && !localTitles.ContainsKey(df)) localTitles[df] = d.Title;
                    }
                }
            }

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
                        reqParts.Add("前置：" + FormatFlagExpr(cl, localTitles) + (hasSave ? (clOk ? "(✓)" : "(缺)") : ""));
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
                        bool ok = !hasSave || EvalSingleStatToken(s, st, localTitles, out txt);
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
                    string failReason = CheckFailExpr(s, e.FailFlags, localTitles);
                    string confReason = CheckConflictExpr(s, e.ConflictFlags, localTitles);

                    // 仙音特殊校验：M99000155 无论答对答错都会写入集合，须配合眼泪结晶(990131)或已完成 M99000161 区分
                    if (card.NpcId == 100029 && !heroineDone)
                    {
                        bool yufengWrong = s.HasCollection("M99000155") && s.ItemCount(990131) <= 0 && !s.HasCollection("M99000161");
                        if (yufengWrong)
                        {
                            if (e.StepId == "M99000155")
                            {
                                doneFlagHit = false;
                                if (string.IsNullOrEmpty(failReason))
                                    failReason = "西域雨枫问答已结束但未获眼泪结晶(答错无补救)";
                            }
                            else if ((e.StepId == "M99000161" || e.StepId == "M99000162") && string.IsNullOrEmpty(upstreamBrokenBy))
                            {
                                upstreamBrokenBy = "终局·西域雨枫问答（眼泪结晶）";
                            }
                        }
                    }

                    // 仙音第2步特殊处理：虽最终收集 M99000166 在终局写入，但养成三条件齐备且无冲突即标记筹备齐备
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

        // ── 组 3 · 再世孟尝（4 条倒推事件链 + 15 位男性好友结识方法与好感矩阵）─────────
        struct MaleDef { public int NpcId; public string Name, QHead, Trait, Meet; }
        static readonly MaleDef[] Mengchang15 = new MaleDef[] {
            new MaleDef { NpcId=100091, Name="杨云", QHead="100091_01", Trait="爱美酒(百年酒+100)",
                Meet="2年3月初起湖畔先识傅剑寒，再于2年2月底~3年6月底闲逛酒馆由傅剑寒引荐" },
            new MaleDef { NpcId=100092, Name="傅剑寒", QHead="100092_01", Trait="爱美酒(百年酒+100)",
                Meet="2年3月初~3年2月底闲逛湖畔遇其练剑，选切磋或深入结交并答应赴酒馆对饮即结识" },
            new MaleDef { NpcId=100094, Name="任剑南", QHead="100094_01", Trait="爱琴谱/名画/百鸟朝凤",
                Meet="2年2月底洛阳江府寿宴对话结识；亦可在2年2月底~3年11月底闲逛酒馆由傅剑寒引荐" },
            new MaleDef { NpcId=100098, Name="萧遥", QHead="100098_01", Trait="爱美食/古籍",
                Meet="2年11月上旬~4年6月底闲逛市集遇其讨食，选施舍并邀常来；2年11月杭州亦可提前结交" },
            new MaleDef { NpcId=100297, Name="陆少临", QHead="B100297", Trait="爱黄纸/美酒",
                Meet="2年11月中旬~3年8月底闲逛市集遇丐帮抢虚真，必选「出手相助」打赢方结识" },
            new MaleDef { NpcId=100299, Name="燕宇", QHead="100299_01", Trait="爱名剑/古董",
                Meet="2年2月底洛阳江府寿宴对话结识；2年3月初~11月初闲逛森林亦可助其击退天龙教众" },
            new MaleDef { NpcId=100072, Name="西门峰", QHead="100072_01", Trait="爱名剑/古董",
                Meet="2年2月底洛阳城客栈或江府寿宴对话结识；2年2月底~3年8月底闲逛城镇「刀剑之争」亦可互动" },
            new MaleDef { NpcId=100085, Name="夏侯非", QHead="100085_01", Trait="爱茶叶/名刀",
                Meet="2年2月底洛阳江府寿宴对话结识；2年2月底~3年8月底城镇「刀剑之争」与逍遥谷登门亦可互动" },
            new MaleDef { NpcId=100078, Name="关伟", QHead="100078_01", Trait="爱字帖/名刀",
                Meet="2年2月底洛阳长虹镖局或江府寿宴对话结识；2年6月初~3年8月底城镇/森林镖局事件亦可升好感" },
            new MaleDef { NpcId=100036, Name="古实", QHead="100036_01", Trait="爱茶叶/紫砂壶",
                Meet="2年2月底洛阳城郊或江府寿宴对话结识；2年6月初~3年9月初闲逛湖畔帮其解围好感+30" },
            new MaleDef { NpcId=100043, Name="虚真", QHead="100043_02", Trait="爱经书/茶叶",
                Meet="2年2月底洛阳白马寺或江府寿宴对话结识；2年11月中旬市集助虚真及3年5月初来访均可升好感" },
            new MaleDef { NpcId=100089, Name="商仲仁", QHead="100089_01", Trait="爱字帖/刀剑",
                Meet="2年2月底洛阳城擂台或江府寿宴对话结识（记得4年1月底前送礼拉至≥90，供森林退敌事件）" },
            new MaleDef { NpcId=100081, Name="唐冠南", QHead="100081_01", Trait="爱暗器/毒物/古玩",
                Meet="2年2月底洛阳江府寿宴对话结识（3年5月成都勿帮唐中慧；4年1月底前送礼拉至≥90）" },
            new MaleDef { NpcId=100096, Name="巩光杰", QHead="100096_02", Trait="爱古董/药材",
                Meet="2年2月底洛阳江府寿宴对话结识；市集囤药与忘忧谷寻怪医事件亦可大幅升好感" },
            new MaleDef { NpcId=100066, Name="史义", QHead="100066_01", Trait="爱美酒(百年酒+100)",
                Meet="最稳：大师兄≥50于3年2月上黑风寨牢房救出直满100；或2年11月杭州城对话结识(勿信森林杀豹)" }
        };

        public static List<ProgressCard> EvalMengchang(SaveSnapshot s, bool onlyUnfinished, out ProgressSummaryBanner banner)
        {
            List<ProgressCard> list = new List<ProgressCard>();
            int maxed = 0;
            for (int i = 0; i < Mengchang15.Length; i++)
                if (s.Aff(Mengchang15[i].NpcId) >= 100) maxed++;

            bool wudangHelpedEv = s.HasMovieEvent(20710004) || s.HasMovieEvent(20710007);
            bool wudangNotHelped = !wudangHelpedEv && (s.HasFlag("10007002") || (s.HasFlag("10007001") && s.HasMovieEvent(20710003)));
            bool d1 = s.HasFlag("7920123"), d2 = s.HasFlag("7900129") || s.HasFlag("7900131"),
                 d3 = wudangHelpedEv || (s.HasFlag("10007001") && !s.HasMovieEvent(20710003)), d4 = s.HasFlag("4050001");
            int flagDone = (d1 ? 1 : 0) + (d2 ? 1 : 0) + (d3 ? 1 : 0) + (d4 ? 1 : 0);

            // ── 链 1：酒馆豪饮终章（傅剑寒×陆少临）完整 8 步倒推 ──
            ProgressCard c1 = new ProgressCard();
            c1.Id = "mc_chain_1";
            c1.Title = "硬条件 ① · 酒馆豪饮终章（傅剑寒×陆少临）";
            c1.Summary = "4年4~8月闲逛酒馆触发终章斗酒：需傅/杨/任/萧/燕/陆六人全结交+饮中四侠+萧遥三访+青城捉妖+不帮荆棘。";
            c1.AvatarQHead = "100092_01"; c1.AvatarChar = "酒";
            c1.StepsLabel = "倒推步骤";
            int drink3Ok = (s.Aff(100091) >= 100 ? 1 : 0) + (s.Aff(100092) >= 100 ? 1 : 0) + (s.Aff(100094) >= 100 ? 1 : 0);
            int gang3Ok = (s.Aff(100098) >= 100 ? 1 : 0) + (s.Aff(100299) >= 100 ? 1 : 0) + (s.Aff(100297) >= 100 ? 1 : 0);
            c1.Conds.Add(MakeCond("饮中三友好感(杨/傅/任=100)", drink3Ok + "/3 人满百", drink3Ok == 3 ? CondState.Done : CondState.InProgress, drink3Ok / 3f, ""));
            c1.Conds.Add(MakeCond("斗酒三友好感(萧/燕/陆=100)", gang3Ok + "/3 人满百", gang3Ok == 3 ? CondState.Done : CondState.InProgress, gang3Ok / 3f, ""));

            bool f8000000 = s.HasFlag("8000000");
            bool f9009101 = s.HasFlag("9009101");
            bool s1Done = d1 || s.HasFlag("7900003") || (f8000000 && (f9009101 || s.Aff(100091) >= 0));
            string s1Up = (!s1Done && !f8000000 && s.Round > 90) ? "湖畔初识傅剑寒已过3年2月底截止，酒馆无法引荐杨云" : "";
            AddStepAndTally(c1, BuildStepItem(s, 1, "8000000→9009101", "湖畔初识傅剑寒 & 酒馆引荐杨云", "湖畔/酒馆闲逛",
                30, 110, s1Done, "", "", s1Up, f8000000 || s.Round <= 90,
                "3年2月底(R90)前先闲逛湖畔初识傅剑寒(" + (f8000000 ? "✓" : "缺") + ")，再去酒馆引荐杨云(" + (f9009101 ? "✓" : "缺") + ")",
                "杨云(" + Math.Max(0, s.Aff(100091)) + ")/傅剑寒(" + Math.Max(0, s.Aff(100092)) + ") 皆为「饮中四侠」必经源头"));

            bool s2Done = d1 || s.HasFlag("9010005");
            // 原版 9010003/9010006 的 iSaveQuestID=0，无法从存档检测看热闹/战败分支
            string s2Conf = (!s2Done && s.Round > 120) ? "已过3年8月底截止窗口，未能结识陆少临" : "";
            AddStepAndTally(c1, BuildStepItem(s, 2, "9010005", "市集丐帮抢虚真·结识陆少临", "市集闲逛",
                73, 120, s2Done, "", s2Conf, "", true,
                "2年11月中旬~3年8月底(R73~120)闲逛市集，战丐帮救虚真并结识陆少临",
                "必选一「出手相助」并打赢；选二看热闹则错过陆少临结识"));

            bool f8004004 = s.HasFlag("8004004"), f8004012 = s.HasFlag("8004012");
            bool s3Done = d1 || s.HasFlag("8004041") || (f8004004 && f8004012);
            // 8004005/8004013/8004014 仅存在于 TalkManager 跳转、不在 DevelopQuestData 中，无法落盘检测
            string s3Conf = "";
            string s3Up = (!s3Done && !f8004004 && s.Round > 99) ? "未在3年4月下旬(R99)前市集施舍萧遥，首次上门已错过" : "";
            AddStepAndTally(c1, BuildStepItem(s, 3, "8004004→8004012", "市集赠饭萧遥 & 首次上门下厨", "市集→自动剧情",
                72, 99, s3Done, "", s3Conf, s3Up, f8004004 || s.Round <= 98,
                "3年4月下旬(R98)前市集遇萧遥选「施舍→欢迎常来」(" + (f8004004 ? "✓" : "缺") + ")；R99 自动上门下厨(" + (f8004012 ? "✓" : "待") + ")",
                "首次上门必选一「下厨做菜」；选干粮或赶走直接断链"));

            bool fCook = s.HasFlag("900192001"), f8004022 = s.HasFlag("8004022"), f8004041 = s.HasFlag("8004041");
            bool s4Done = d1 || f8004041;
            string s4Up = (!s4Done && s3Done == false && (!string.IsNullOrEmpty(s3Conf) || !string.IsNullOrEmpty(s3Up) || s.Round > 99))
                ? "上游「萧遥首访下厨」未达成，无法触发二/三访"
                : ((!s4Done && !fCook && s.Round > 101) ? "3年5月初(R101)成都厨艺大赛未夺冠，无法触发萧遥二访" : "");
            AddStepAndTally(c1, BuildStepItem(s, 4, "900192001→8004041", "成都厨艺夺冠 & 萧遥二/三访", "成都→自动剧情",
                101, 138, s4Done, "", "", s4Up, f8004012 && (fCook || s.Round <= 101),
                "3年5月初成都助芙蓉坊夺冠(" + (fCook ? "✓" : "缺") + ")→3年7月下自动二访(" + (f8004022 ? "✓" : "待") + ")→3年12月中自动三访(" + (f8004041 ? "✓" : "待") + ")",
                "成都务必帮年老集齐5食材夺冠（否则后续无法完成二访）"));

            bool f9009014 = s.HasFlag("9009014"), f7900003 = s.HasFlag("7900003");
            bool s5Done = d1 || f7900003;
            string s5Conf = (!s5Done && f9009014) ? "已触发指责傅剑寒违规参赛并好感暴跌，永久无法共饮杜康！" : "";
            string s5Up = (!s5Done && string.IsNullOrEmpty(s5Conf) && !s1Done && s.Round > 110) ? "未结识杨云/傅剑寒，无法凑齐饮中四侠好感100" : "";
            bool s5ReqOk = (drink3Ok == 3) && !f9009014;
            AddStepAndTally(c1, BuildStepItem(s, 5, "7900003", "酒馆·饮中四侠痛击恶丐", "酒馆闲逛",
                145, 167, s5Done, "", s5Conf, s5Up, s5ReqOk,
                "杨云(" + Math.Max(0, s.Aff(100091)) + "/100) · 傅剑寒(" + Math.Max(0, s.Aff(100092)) + "/100) · 任剑南(" + Math.Max(0, s.Aff(100094)) + "/100) 全满且胜战",
                "4年1月下旬(R144)自动剧情切莫指责傅剑寒违规参赛，否则直接断链"));

            bool fQing = s.HasFlag("M00180005");
            bool s6Done = d1 || fQing;
            string s6Conf = (!s6Done && s.HasQuest("M00180001")) ? "在青城派后山选择见死不救燕宇，无法搜出妖人" : "";
            AddStepAndTally(c1, BuildStepItem(s, 6, "M00180005", "青城派大典救燕宇·抓妖人", "自动·青城派",
                149, 149, s6Done, "", s6Conf, "", true,
                "4年2月下旬自动赴青城：后山选一「必须帮助燕兄！」再于午时前在派内揪出并击败摩呼罗迦",
                "青城派大地图为一次性剧情，错过找到妖人即锁死酒馆终章"));

            bool f10016002 = s.HasFlag("10016002");
            bool s7Done = !f10016002 && (d1 || s.HasFlag("10016001") || (s.Round > 168));
            string s7Conf = f10016002 ? "已在乐山大佛选帮荆棘，酒馆终章永久锁死！" : "";
            AddStepAndTally(c1, BuildStepItem(s, 7, "!10016002", "乐山佛剑魔刀避雷(切勿帮荆棘)", "自动·乐山",
                168, 168, s7Done, "✓ 安全避雷", s7Conf, "", true,
                "无需前期属性；若已于4年4月初~6月上旬提前完成酒馆终章则不再受此限制",
                "4年6月中旬乐山大佛遇荆棘强抢双刃，必选一「不该强取」；选二帮荆棘立刻锁死！"));

            bool s8AllPre = s5Done && s6Done && s4Done && s2Done && !f10016002 && (gang3Ok == 3);
            string s8Conf = f10016002 ? "已触发「佛剑魔刀帮荆棘」，本事件永久不开启" : "";
            string s8Up = "";
            if (!d1 && string.IsNullOrEmpty(s8Conf))
            {
                for (int si = 0; si < c1.HeroineSteps.Count; si++)
                {
                    if (c1.HeroineSteps[si].State == HeroineStepState.Missed || c1.HeroineSteps[si].State == HeroineStepState.Conflict)
                    { s8Up = "上游「" + c1.HeroineSteps[si].Title + "」已错过或断链"; break; }
                }
            }
            AddStepAndTally(c1, BuildStepItem(s, 8, "7920123", "终章·酒馆傅剑寒与陆少临斗酒", "酒馆闲逛",
                156, 176, d1, "", s8Conf, s8Up, s8AllPre,
                "饮中四侠(" + (f7900003 ? "✓" : "缺") + ") · 萧遥三访(" + (f8004041 ? "✓" : "缺") + ") · 陆少临(" + (s2Done ? "✓" : "缺") + ") · 青城(" + (fQing ? "✓" : "缺") + ") · 萧/燕/陆=" + gang3Ok + "/3",
                "4年4月初~8月初(R156~176)闲逛酒馆；建议赶在4年6月中旬乐山之前完成，押注任一方皆算达成"));
            FinalizeCustomTimeline(c1, d1, "✓ 终章已成", "待前置/时机");
            list.Add(c1);

            // ── 链 2：森林助唐冠南与商仲仁退敌 完整 3 步倒推 ──
            ProgressCard c2 = new ProgressCard();
            c2.Id = "mc_chain_2";
            c2.Title = "硬条件 ② · 森林助唐冠南与商仲仁退敌";
            c2.Summary = "4年1月底~8月底闲逛森林退敌：需成都未帮唐中慧且唐冠南、商仲仁好感双≥90。";
            c2.AvatarQHead = "100081_01"; c2.AvatarChar = "唐";
            c2.StepsLabel = "倒推步骤";
            c2.Conds.Add(AffCond(s, "唐冠南好感≥90", 100081, 90));
            c2.Conds.Add(AffCond(s, "商仲仁好感≥90", 100089, 90));

            bool f10019002 = s.HasFlag("10019002");
            bool c2s1Done = !f10019002 && (d2 || s.Round > 101);
            string c2s1Conf = f10019002 ? "成都毒尸案已选帮唐中慧，森林助唐冠南战永久锁死！" : "";
            AddStepAndTally(c2, BuildStepItem(s, 1, "!10019002", "成都毒尸案避雷(切勿帮唐中慧)", "大地图·成都",
                101, 101, c2s1Done, "✓ 安全通过", c2s1Conf, "", true,
                "3年5月初自动赴成都查毒尸案：遇唐冠南兄妹争执时，勿选一「绳之以法」",
                "唐门侧房若选帮唐中慧，将永久锁死森林退敌！请选二「当作没看见」或不进侧房"));

            bool c2AffOk = s.Aff(100081) >= 90 && s.Aff(100089) >= 90;
            AddStepAndTally(c2, BuildStepItem(s, 2, "好感≥90", "唐冠南 & 商仲仁好感双双 ≥ 90", "送礼/闲逛",
                30, 180, d2 || c2AffOk, "", "", c2s1Conf, c2AffOk,
                "唐冠南(" + Math.Max(0, s.Aff(100081)) + "/90) · 商仲仁(" + Math.Max(0, s.Aff(100089)) + "/90)，2年2月底洛阳后可随时驿站送礼",
                "唐冠南爱暗器/毒物/古玩，商仲仁爱字帖/刀剑；二人须在 4年8月底前均达到 90"));

            AddStepAndTally(c2, BuildStepItem(s, 3, "7900129/7900131", "终章·森林助唐冠南/商仲仁退敌", "森林闲逛",
                145, 180, d2, "", c2s1Conf, "", c2AffOk && !f10019002,
                "4年1月底~养成末(R145~180)闲逛森林胜战即可达成",
                "开战务必打赢，胜后可得暗器绝学《唐门大散手》与《暴雨梨花》（框架已自动补齐原版漏存的 7900127/7900129 标记）"));
            FinalizeCustomTimeline(c2, d2, "✓ 终章已成", "待好感≥90");
            list.Add(c2);

            // ── 链 3：武当寿宴力挺古实 完整 2 步倒推 ──
            ProgressCard c3 = new ProgressCard();
            c3.Id = "mc_chain_3";
            c3.Title = "硬条件 ③ · 武当寿宴力挺古实";
            c3.Summary = "4年3月底自动赴武当寿宴：面对方云华诬陷时力挺古实，获「武当帮古实」收集标记。";
            c3.AvatarQHead = "100036_01"; c3.AvatarChar = "古";
            c3.StepsLabel = "倒推步骤";
            c3.Conds.Add(d3
                ? MakeCond("武当帮古实(寿宴力挺)", "已达成", CondState.Done, -1f, "")
                : (wudangNotHelped || (s.Round > 155)
                    ? MakeCond("武当帮古实(寿宴力挺)", wudangNotHelped ? "已选不帮古实" : "已过4年3月底武当寿宴", CondState.Failed, -1f, "")
                    : MakeCond("武当帮古实(寿宴力挺)", "待4年3月底(R155)触发", CondState.InProgress, -1f, "")));

            bool c3s1Done = d3 || s.Round > 155;
            AddStepAndTally(c3, BuildStepItem(s, 1, "4063001", "4年3月底自动触发武当贺寿", "自动·大地图",
                155, 155, c3s1Done, "", "", "", true,
                "4年3月底(R155)师父自动派你赴武当山祝寿，无额外属性或好感前置门槛",
                "提前准备好战力与丹药；进武当山后为一整套连贯支线"));

            string c3Conf = (!d3 && wudangNotHelped) ? "武当寿宴选择「别贸然出手」，再世孟尝已锁死！" : "";
            AddStepAndTally(c3, BuildStepItem(s, 2, "10007001", "方云华诬陷时选择力挺古实", "大地图·武当",
                155, 155, d3, "", c3Conf, "", true,
                "遇方云华反咬古实时，必选二「在下相信古兄为人。」并帮古实搜证清白",
                "切勿选一「别贸然出手」；选二力挺古实即可（原版 1.0.3.1 脚本将 10007001/10007002 写反，框架已自动为力挺古实路线修正为 10007001）"));
            FinalizeCustomTimeline(c3, d3, "✓ 已力挺古实", "4年3月底触发");
            list.Add(c3);

            // ── 链 4：助巩光杰攻打毒龙教 完整 3 步倒推（含蓝婷/情圣互斥） ──
            ProgressCard c4 = new ProgressCard();
            c4.Id = "mc_chain_4";
            c4.Title = "硬条件 ④ · 助巩光杰攻打毒龙教（路线互斥）";
            c4.Summary = "4年4月上旬前巩光杰≥50 → R157选答应帮忙 → R159随攻毒龙教；本链与蓝婷/情圣互斥！";
            c4.AvatarQHead = "100096_02"; c4.AvatarChar = "巩";
            c4.StepsLabel = "倒推步骤";
            c4.Conds.Add(AffCond(s, "巩光杰好感≥50", 100096, 50));
            bool hasLanting = s.HasFlag("10015003") || s.HasFlag("9009899");
            c4.Conds.Add(hasLanting
                ? MakeCond("与蓝婷/情圣路线互斥", "已走护毒龙教/蓝婷线，本链已锁！", CondState.Failed, -1f, "codex://progress/heroine/100058")
                : MakeCond("与蓝婷/情圣路线互斥", "必弃蓝婷线（情圣10女主不可兼得）", d4 ? CondState.Done : CondState.InProgress, -1f, "codex://progress/heroine/100058"));

            bool gongAffOk = s.Aff(100096) >= 50;
            bool f9009896 = s.HasFlag("9009896");
            bool f9009897 = s.HasFlag("9009897") || s.HasFlag("9009899");
            bool c4s1Done = d4 || f9009896 || gongAffOk;
            AddStepAndTally(c4, BuildStepItem(s, 1, "好感≥50", "4年4月上旬前巩光杰好感 ≥ 50", "送礼/事件",
                30, 157, c4s1Done, "", "", "", gongAffOk,
                "当前巩光杰好感 " + Math.Max(0, s.Aff(100096)) + "/50；2年2月底洛阳后可送古董/药材，或走市集囤药/百草门之争拿大把好感",
                "4年4月上旬自动登门邀约的硬门槛为巩光杰 ≥ 50，未达 50 将根本不登门！"));

            string c4s2Conf = (!f9009896 && f9009897) ? "4年4月上旬已拒绝巩光杰，攻毒龙教线已断！" : "";
            string c4s2Up = (!f9009896 && !d4 && !gongAffOk && s.Round > 157) ? "4年4月上旬前巩光杰好感未达50，未触发登门邀约" : "";
            AddStepAndTally(c4, BuildStepItem(s, 2, "9009896", "4年4月上旬巩光杰登门·选帮助他", "自动剧情",
                157, 157, d4 || f9009896, "", c4s2Conf, c4s2Up, gongAffOk,
                "需巩光杰好感(" + Math.Max(0, s.Aff(100096)) + "/50)，登门剧情必选一「帮助巩光杰」",
                "若选二「拒绝巩光杰」，会在 4年4月下旬自动触发守毒龙教而断再世孟尝"));

            string c4s3Conf = (!d4 && f9009897) ? "已走向保护毒龙教，本档无法再达成再世孟尝！" : "";
            string c4s3Up = (!d4 && string.IsNullOrEmpty(c4s3Conf) && !f9009896 && s.Round > 157) ? "上游「选帮助巩光杰」未达成，无法进入助巩攻打分支" : "";
            AddStepAndTally(c4, BuildStepItem(s, 3, "4050001", "终章·4年4月下旬随巩攻毒龙教", "自动·毒龙教",
                159, 159, d4, "", c4s3Conf, c4s3Up, f9009896,
                "4年4月下旬(R159)自动触发并前往毒龙教协助百草门",
                "重要互斥：攻打毒龙教将永久断绝蓝婷线，因此「再世孟尝」与「情圣/蓝婷结局」冲突！"));
            FinalizeCustomTimeline(c4, d4, "✓ 已攻毒龙教", "4年4月触发");
            list.Add(c4);

            // 检查全局预警
            List<string> mcWarns = new List<string>();
            if (c1.OverallState == CondState.Failed) mcWarns.Add("链①酒馆终章已断/错过");
            if (c2.OverallState == CondState.Failed) mcWarns.Add("链②森林唐商战已锁死");
            if (c3.OverallState == CondState.Failed) mcWarns.Add("链③武当古实已失");
            if (c4.OverallState == CondState.Failed) mcWarns.Add("链④毒龙教助巩已锁");

            banner = new ProgressSummaryBanner();
            banner.Title = "再世孟尝";
            banner.Subtitle = "子结局 79 · 4 条硬性剧情链 " + flagDone + "/4 · 15 位男性好友生死之交 " + maxed + "/15 · 下方附全员结识方法与点击送礼";
            banner.CounterText = maxed + " / 15 满百";
            banner.Ratio = (maxed + flagDone) / 19f;
            banner.BannerImage = "Achi22010";
            banner.WarningText = mcWarns.Count > 0
                ? ("【断链预警】" + string.Join("；", mcWarns.ToArray()) + "！点下方对应卡片展开可看具体断链步骤。")
                : "提示：硬条件④助巩光杰攻毒龙教会与蓝婷告白/情圣线互斥，请在本周目提前规划路线！";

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
                c.MeetGuide = m.Meet;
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

            // 1. 凌波微步 (60013) — 11 项硬前置 + 终章共 12 步通俗全解
            ProgressCard lb = new ProgressCard();
            lb.Id = "60013"; lb.Title = "凌波微步";
            bool hasLb = s.NeigongLv(60013) > 0;
            lb.Summary = "闪避续航神功！须集齐「逍遥三艺 + 忘忧七贤全毕业 + 2年4月底忘忧谷喂猴醉生梦死」共11项前置，4年1~6月闲逛逍遥谷习得。";
            lb.AvatarQHead = "100017_01"; lb.AvatarChar = "凌"; lb.IconSpec = NeigongIconSpec(60013);
            lb.StepsLabel = "前置步骤";
            lb.ActionLabel = "查看内功详情 →"; lb.ActionUri = "codex://guide/ng/60013";

            bool lb1 = hasLb || s.HasFlag("2063004") || s.RoutineLv(70041) > 0; // 桃花扇
            bool lb2 = hasLb || s.HasFlag("M00310014") || s.RoutineLv(70047) > 0 || s.HasMartialBook(21103); // 分牠一口
            bool lb3 = hasLb || s.HasFlag("1010607") || s.NeigongLv(60010) > 0; // 小无相功
            bool lb4 = hasLb || s.HasFlag("7900013") || s.RoutineLv(70040) > 0; // 逍遥扇
            bool lb5 = hasLb || s.HasFlag("1010007") || s.RoutineLv(70003) > 0; // 天山六阳掌
            bool lb6 = hasLb || s.HasFlag("7100151") || s.RoutineLv(70025) > 0; // 满天流星
            bool lb7 = hasLb || s.HasFlag("7100171") || s.OwnsItem(920020) || s.RoutineLv(70026) > 0;     // 橘叟考核③·霹雳九天
            bool lb8 = hasLb || s.HasFlag("7000311") || s.RoutineLv(70029) > 0; // 悲欢离合曲
            bool lb9 = hasLb || s.HasFlag("7700401") || s.RoutineLv(70004) > 0; // 醉拳
            bool lb10 = hasLb || s.HasFlag("7920001") || s.RoutineLv(70059) > 0; // 药王神针
            bool lb11 = hasLb || s.HasFlag("7900008") || s.RoutineLv(70045) > 0; // 墨笔三绝
            bool lb12 = hasLb || s.HasFlag("7920111");                           // 终章·擂鼓山

            bool[] lbPreFlags = new bool[] { lb1, lb2, lb3, lb4, lb5, lb6, lb7, lb8, lb9, lb10, lb11 };
            int lbPreDone = 0;
            for (int pi = 0; pi < lbPreFlags.Length; pi++) if (lbPreFlags[pi]) lbPreDone++;

            lb.Conds.Add(MakeCond("《凌波微步》前置汇总", hasLb ? ("已习 Lv." + s.NeigongLv(60013)) : ("已完成 " + lbPreDone + "/11 项硬前置"),
                hasLb ? CondState.Done : CondState.InProgress, hasLb ? 1f : (lbPreDone / 11f), ""));

            // 早期 2 年 4~5 月三大高危防错过项汇总
            bool hasRy2 = s.NeigongLv(60002) > 0;
            List<string> earlyLost = new List<string>();
            if (!lb1 && s.Round > 39) earlyLost.Add("桃花扇(止R39)");
            if (!lb2 && s.Round > 40) earlyLost.Add("忘忧喂猴(R40)");
            if (!lb3 && (hasRy2 || s.Round > 42)) earlyLost.Add(hasRy2 ? "已转日月神功" : "小无相功(R42)");
            lb.Conds.Add(earlyLost.Count > 0
                ? MakeCond("2年4~5月三大防断链红线", "已断：" + string.Join("·", earlyLost.ToArray()), CondState.Failed, -1f, "")
                : MakeCond("2年4~5月三大防断链红线", (lb1 && lb2 && lb3) ? "三大早期前置全过 ✓" : "均仍在可保范围",
                    (lb1 && lb2 && lb3) ? CondState.Done : CondState.InProgress, -1f, ""));

            // 12 步通俗全解
            bool f1101001 = s.HasFlag("1101001");
            string lb1Up = (!lb1 && !f1101001 && s.Round > 30) ? "未在2年2月底(R30)前闲逛逍遥谷练字，湖畔不再遇书生" : "";
            // 原版 2063005 的 iSaveQuestID=0，无法从存档检测拒切磋分支
            string lb1Conf = "";
            AddStepAndTally(lb, BuildStepItem(s, 1, "2063004", "湖畔遇书生切磋·学《桃花扇》", "湖畔闲逛",
                21, 39, lb1, "", lb1Conf, lb1Up, f1101001,
                "先在2年2月底(R30)前闲逛逍遥谷触发师父谈练字(" + (f1101001 ? "✓" : "缺") + ")，再去湖畔遇书生选「答应」过招胜战",
                "仅2年1月初~4月下旬(R21~39)有效；选拒绝或错过练字前置均断链"));

            AddStepAndTally(lb, BuildStepItem(s, 2, "M00310014", "忘忧谷大地图·给小猴「分牠一口」", "自动·忘忧谷",
                40, 40, lb2, "", "", "", true,
                "2年4月底(R40)送茶赴忘忧谷：找醉仙连选干杯拼酒获【醉生梦死】（酒艺建议≥45）→ 再找花痴旁小猴对话必选一「分牠一口」",
                "一次性大地图剧情！切勿点错「赶走猴子」，错过2年4月底永久无法补救"));

            bool[] b5 = new bool[] { s.Prop(1, 0) >= 60, s.Prop(1, 1) >= 60, s.Prop(1, 2) >= 60, s.Prop(1, 3) >= 60, s.Prop(1, 4) >= 60 };
            bool b5All = b5[0] && b5[1] && b5[2] && b5[3] && b5[4];
            string lb3Conf = (!lb3 && hasRy2) ? "已转习《日月神功》，本档无法再习小无相功与凌波微步！" : "";
            AddStepAndTally(lb, BuildStepItem(s, 3, "1010607", "师父传功·习得《小无相功》", "自动剧情",
                42, 42, lb3, "", lb3Conf, "", b5All,
                "第42回合(2年5月上旬)眼" + s.Prop(1, 0) + "/耳" + s.Prop(1, 1) + "/软" + s.Prop(1, 2) + "/硬" + s.Prop(1, 3) + "/轻" + s.Prop(1, 4) + " 五项基本功须全≥60（不含内功）",
                "5项基本功任一项不足60会改传《日月神功》，直接锁死《凌波微步》"));

            AddStepAndTally(lb, BuildStepItem(s, 4, "7900013", "逍遥谷替师父磨墨·学《逍遥扇》", "逍遥谷闲逛",
                11, 71, lb4, "", "", "", s.Prop(2, 6) >= 20,
                "门槛：短柄 ≥ 20（当前 " + s.Prop(2, 6) + "/20），在1年11月初~2年11月初(R11~71)闲逛逍遥谷直接领悟",
                "注意截止回合为2年11月初(R71)，前期忘练短柄容易过期"));

            AddStepAndTally(lb, BuildStepItem(s, 5, "1010007", "师父考校「猫戏鼠」·学《天山六阳掌》", "逍遥谷闲逛",
                50, 149, lb5, "", "", "", s.Prop(2, 0) >= 30,
                "门槛：拳掌 ≥ 30（当前 " + s.Prop(2, 0) + "/30），2年6月底~4年2月下旬(R50~149)闲逛逍遥谷切磋获胜",
                "须打赢师父派出的切磋战；时间跨度长但不必留到最后"));

            bool f7100151 = lb6, f7100171 = lb7;
            AddStepAndTally(lb, BuildStepItem(s, 6, "7100151", "忘忧谷橘叟考核①·学《满天流星》", "忘忧谷·橘叟",
                41, 170, f7100151, "", "", "", s.Prop(4, 1) >= 40,
                "去忘忧谷点橘叟下棋：棋艺 ≥ 40（当前 " + s.Prop(4, 1) + "/40）触发考核，答对棋题习得《满天流星》",
                "注意是养成「忘忧谷」上课找橘叟（非闲逛），答对后才算完成考核①"));

            AddStepAndTally(lb, BuildStepItem(s, 7, "7100171", "忘忧谷橘叟考核③·得《霹雳九天》", "忘忧谷·橘叟",
                41, 170, f7100171, "", "", "", s.Prop(4, 1) >= 80,
                "去忘忧谷点橘叟下棋：棋艺 ≥ 80（当前 " + s.Prop(4, 1) + "/80）触发终极考核，答对拿秘籍与完成考核③",
                "需棋艺 80，可开启「问答答案高亮」Mod 辅助答对棋题"));

            bool f7000141 = s.HasFlag("7000141");
            bool badMood = s.Mood == 1;
            string moodName = s.Mood <= 1 ? "1档哭脸✓" : (s.Mood >= 5 ? "5档大好" : ("档位" + s.Mood));
            AddStepAndTally(lb, BuildStepItem(s, 8, "7000311", "忘忧谷仙音传《悲欢离合曲》", "忘忧·仙音/闲逛",
                41, 170, lb8, "", "", "", f7000141 && badMood,
                "先在忘忧谷找仙音学乐理至听曲出师(" + (f7000141 ? "✓" : "缺") + ")，再趁心情极差(1档哭脸，当前:" + moodName + ")闲逛忘忧谷！",
                "高危卡点！可连续打杂/练功不休息将心情压到最差 1 档哭脸，再去闲逛忘忧谷方可刷出"));

            bool f7700001 = s.HasFlag("7700001");
            int wineAff = s.Aff(100026);
            AddStepAndTally(lb, BuildStepItem(s, 9, "7700401", "忘忧谷醉仙满百传《醉拳》", "忘忧·醉仙/闲逛",
                41, 170, lb9, "", "", "", f7700001 && wineAff >= 100,
                "先去忘忧谷找醉仙划拳完成初课(" + (f7700001 ? "✓" : "缺") + ")且醉仙好感=100(" + Math.Max(0, wineAff) + "/100)，再闲逛忘忧谷触发",
                "醉仙不看酒艺数值，只看醉仙好感 100 + 完成初课；送各种名酒可快速拉满"));

            bool f7600024 = s.HasFlag("7600024");
            AddStepAndTally(lb, BuildStepItem(s, 10, "7920001", "忘忧谷神医百医传《药王神针》", "忘忧·神医/闲逛",
                73, 170, lb10, "", "", "", f7600024 && s.Prop(4, 3) >= 100,
                "门槛：医术=100(" + s.Prop(4, 3) + "/100) + 在忘忧谷找神医学完炼丹课至「九转还魂丹」出师(" + (f7600024 ? "✓" : "缺") + ")，2年11月中起闲逛忘忧谷",
                "原版表需练满所有神医炼丹课程直到九转还魂丹出师，否则闲逛刷不出此事件"));

            bool f7400092 = s.HasFlag("7400092"), f7300060 = s.HasFlag("7300060");
            bool calliPaintOk = s.Prop(4, 5) >= 100 && s.Prop(4, 4) >= 100 && f7400092 && f7300060;
            AddStepAndTally(lb, BuildStepItem(s, 11, "7900008", "忘忧谷书画双百学《墨笔三绝》", "忘忧·书画/闲逛",
                73, 170, lb11, "", "", "", calliPaintOk,
                "门槛：书法(" + s.Prop(4, 5) + "/100) · 绘画(" + s.Prop(4, 4) + "/100)双百 + 丹青拼完天龙图(" + (f7400092 ? "✓" : "缺") + ") + 书生完课(" + (f7300060 ? "✓" : "缺") + ")，闲逛忘忧谷切磋获胜",
                "须先完成书生、丹青各自全套忘忧谷日常课，再闲逛忘忧谷切磋双贤"));

            string lb12Up = "";
            if (!lb12)
            {
                for (int si = 0; si < lb.HeroineSteps.Count; si++)
                {
                    if (lb.HeroineSteps[si].State == HeroineStepState.Missed || lb.HeroineSteps[si].State == HeroineStepState.Conflict)
                    { lb12Up = "前置「" + lb.HeroineSteps[si].Title + "」已错过或断链"; break; }
                }
            }
            AddStepAndTally(lb, BuildStepItem(s, 12, "7920111", "终章·师父与七贤同赴擂鼓山习《凌波微步》", "逍遥谷闲逛",
                141, 170, lb12, "✓ 已悟凌波", "", lb12Up, lbPreDone == 11,
                "上述 1~11 项硬前置全部完成后（当前 " + lbPreDone + "/11），于4年1月初~6月底(R141~170)闲逛逍遥谷直接领悟！",
                "注意 4年6月底(R170) 为最终截止回合，务必预留足够回合跑完七贤上课与闲逛"));

            FinalizeCustomTimeline(lb, hasLb, "已习 Lv." + s.NeigongLv(60013), lbPreDone + "/11 前置");
            if (lb.OverallState == CondState.InProgress && !hasLb && lbPreDone == 11 && s.Round >= 141 && s.Round <= 170)
                lb.Badge = "可领悟《凌波微步》!";
            list.Add(lb);

            // 2. 辟邪剑法 (70052) — 求剑全前置链 + 13 项红颜零攻略红线 + 七夕练功自宫
            ProgressCard px = new ProgressCard();
            px.Id = "70052"; px.Title = "辟邪剑法";
            bool hasPx = s.RoutineLv(70052) > 0;
            bool has9403 = s.HasFlag("9009403");
            // 原版 9009402 的 iSaveQuestID=0，仅 9009407/9009401 会落盘
            bool fail9403Choice = !has9403 && (s.HasFlag("9009407") || s.HasFlag("9009401"));
            bool miss9403Time = !has9403 && !hasPx && s.Round > 72;
            bool qiujianPreBlocked = fail9403Choice || miss9403Time;

            bool has7920029 = s.HasFlag("7920029");
            bool hasRawSword = s.OwnsItem(600052);
            bool hasAwakenSword = s.OwnsItem(600053);
            bool doneQiujian = hasPx || has7920029 || hasRawSword || hasAwakenSword;
            bool failQiujianWrong = !doneQiujian && s.HasFlag("7920002");
            bool missQiujianTime = !doneQiujian && !hasPx && s.Round > 156;
            List<string> blockers = FindTriggeredHeroines(s, "");

            px.Summary = "连击连斩天花板！完整链：2年市集劝齐丽屈服 → 4年1~4月剑法≥70逍遥谷求剑选「斑驳的牢房」 → 4年7月初七夕零红颜自宫（独追仙音可兼容）。";
            px.AvatarQHead = "100094_01"; px.AvatarChar = "辟"; px.IconSpec = RoutineIconSpec(70052);
            px.ActionLabel = "查看武功详情 →"; px.ActionUri = "codex://guide/ma/70052";

            // 1) 求剑前置：2年市集劝齐丽父女屈服
            if (has9403 || doneQiujian)
                px.Conds.Add(MakeCond("① 求剑前置·市集劝齐丽", "已达成", CondState.Done, -1f, "codex://progress/heroine/100060"));
            else if (fail9403Choice)
                px.Conds.Add(MakeCond("① 求剑前置·市集劝齐丽", "已锁死(选帮齐丽)", CondState.Failed, -1f, "codex://progress/heroine/100060"));
            else if (miss9403Time)
                px.Conds.Add(MakeCond("① 求剑前置·市集劝齐丽", "已错过(止2年11月上旬)", CondState.Failed, -1f, "codex://progress/heroine/100060"));
            else if (s.Round >= 50)
                px.Conds.Add(MakeCond("① 求剑前置·市集劝齐丽", "可做·市集选劝屈服(剩" + (72 - s.Round + 1) + "回)", CondState.InProgress, -1f, "codex://progress/heroine/100060"));
            else
                px.Conds.Add(MakeCond("① 求剑前置·市集劝齐丽", "2年6月底~11月上旬市集", CondState.Locked, -1f, "codex://progress/heroine/100060"));

            // 2) 求剑硬门槛：剑法 ≥ 70
            if (doneQiujian && s.Prop(2, 3) < 70)
                px.Conds.Add(MakeCond("② 求剑硬门槛·剑法≥70", "已过求剑 (" + s.Prop(2, 3) + "/70)", CondState.Done, 1f, ""));
            else
                px.Conds.Add(PropCond(s, "② 求剑硬门槛·剑法≥70", 2, 3, 70, ""));

            // 3) 铸剑求剑选「斑驳的牢房」
            if (doneQiujian)
            {
                string qjMsg = hasPx ? "已完成求剑并习得剑法" :
                               (hasRawSword ? "已持铁剑《辟邪》" :
                               (hasAwakenSword ? "已觉醒连斩剑《辟邪》" : "已达成求剑"));
                px.Conds.Add(MakeCond("③ 铸剑求剑·斑驳牢房", qjMsg, CondState.Done, -1f, "codex://collect/eq/600052"));
            }
            else if (failQiujianWrong)
                px.Conds.Add(MakeCond("③ 铸剑求剑·斑驳牢房", "已锁死(未选牢房/战败)", CondState.Failed, -1f, "codex://collect/eq/600052"));
            else if (qiujianPreBlocked)
                px.Conds.Add(MakeCond("③ 铸剑求剑·斑驳牢房", "上游已断(未劝齐丽屈服)", CondState.Failed, -1f, "codex://collect/eq/600052"));
            else if (missQiujianTime)
                px.Conds.Add(MakeCond("③ 铸剑求剑·斑驳牢房", "已错过(止4年4月初)", CondState.Failed, -1f, "codex://collect/eq/600052"));
            else if (s.Round >= 141)
            {
                string wMsg = (has9403 && s.Prop(2, 3) >= 70)
                    ? ("可做·逍遥谷选三(剩" + (156 - s.Round + 1) + "回)")
                    : ("窗口内·缺前置/剑法(剩" + (156 - s.Round + 1) + "回)");
                px.Conds.Add(MakeCond("③ 铸剑求剑·斑驳牢房", wMsg, CondState.InProgress, -1f, "codex://collect/eq/600052"));
            }
            else
                px.Conds.Add(MakeCond("③ 铸剑求剑·斑驳牢房", "4年1月初~4月初逍遥谷", CondState.Locked, -1f, "codex://collect/eq/600052"));

            // 4) 求剑减难：花卉 ≥ 50 破曼陀罗幻觉
            if (doneQiujian)
                px.Conds.Add(MakeCond("④ 求剑减难·花卉≥50(破幻觉)", "已过考验 (" + s.Prop(4, 7) + "/50)", CondState.Done, 1f, ""));
            else
                px.Conds.Add(PropCond(s, "④ 求剑减难·花卉≥50(破幻觉)", 4, 7, 50, ""));

            // 5) 13 项红颜零攻略红线
            px.Conds.Add(blockers.Count > 0
                ? MakeCond("⑤ 13项红颜零攻略红线", "已锁死！冲突：" + string.Join("、", blockers.ToArray()), CondState.Failed, -1f, "codex://progress/heroine")
                : MakeCond("⑤ 13项红颜零攻略红线", "全未触发 · 满足自宫条件", CondState.Done, -1f, ""));

            // 6) 七夕选练功三连自宫
            if (hasPx)
                px.Conds.Add(MakeCond("⑥ 七夕自宫·选练功", "已习得 Lv." + s.RoutineLv(70052) + "/10", CondState.Done, -1f, ""));
            else if (s.HasFlag("3071008") || hasAwakenSword)
                px.Conds.Add(MakeCond("⑥ 七夕自宫·选练功", "已弃自宫(未选挥剑自宫)", CondState.Failed, -1f, ""));
            else if (s.Round > 172)
                px.Conds.Add(MakeCond("⑥ 七夕自宫·选练功", "已过4年7月七夕(未自宫)", CondState.Failed, -1f, ""));
            else if (failQiujianWrong || qiujianPreBlocked || missQiujianTime || blockers.Count > 0)
                px.Conds.Add(MakeCond("⑥ 七夕自宫·选练功", "前置已断，无法触发自宫", CondState.Failed, -1f, ""));
            else if (doneQiujian)
                px.Conds.Add(MakeCond("⑥ 七夕自宫·选练功", "就绪·4年7月初选二三连自宫", CondState.InProgress, -1f, ""));
            else
                px.Conds.Add(MakeCond("⑥ 七夕自宫·选练功", "待求剑且零红颜后4年7月触发", CondState.Locked, -1f, ""));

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
            lm.Summary = "指爪范围割草之王！3年8月底~4年4月中旬蓝婷邀约剑湖宫；若未全满，一阳指+内功100可保底学少商剑法。";
            lm.AvatarQHead = "100058_01"; lm.AvatarChar = "脉"; lm.IconSpec = RoutineIconSpec(70012);
            lm.ActionLabel = "查看武功详情 →"; lm.ActionUri = "codex://guide/ma/70012";
            lm.Conds.Add(AffCond(s, "蓝婷好感≥80", 100058, 80));
            lm.Conds.Add(FlagCond(s, "蓝婷剑湖宫前置(市集助蓝婷)", "1100022", hasLm ? 0 : 158, "codex://progress/heroine/100058"));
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
            xl.Summary = "R72起市集施舍萧遥→养成下厨三访(8004041)→4年5月初厨艺大赛习得（不要求杭州帮海鲨帮）。";
            xl.AvatarQHead = "100098_01"; xl.AvatarChar = "龙"; xl.IconSpec = RoutineIconSpec(70007);
            xl.ActionLabel = "查看武功详情 →"; xl.ActionUri = "codex://guide/ma/70007";
            xl.Conds.Add(FlagCond(s, "萧遥讨食链三访", "8004041", hasXl ? 0 : 160, ""));
            xl.Conds.Add(AffCond(s, "萧遥好感≥60", 100098, 60));
            xl.Conds.Add(PropCond(s, "厨艺≥80（稳拿，最低50抽菜）", 3, 8, 80, ""));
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
            qy.Conds.Add(FlagCond(s, "任清璇攻略线", "9101053", hasQy ? 0 : 172, "codex://progress/heroine/100054"));
            qy.Conds.Add(MakeCond("伤害加成·花卉(非解锁门槛)", s.Prop(4, 7) + "/100（系数50%）", CondState.Done, Math.Min(1f, s.Prop(4, 7) / 100f), ""));
            FinalizeCardRatio(qy);
            if (hasQy) { qy.OverallState = CondState.Done; qy.ProgressRatio = 1f; qy.RatioText = "已习得"; }
            list.Add(qy);

            // 7. 野球拳 (70002)
            ProgressCard yq = new ProgressCard();
            yq.Id = "70002"; yq.Title = "野球拳";
            bool hasYq = s.RoutineLv(70002) > 0;
            yq.Badge = hasYq ? ("已习 Lv." + s.RoutineLv(70002)) : "齐丽七夕赠谱";
            yq.Summary = "高爆发传承神掌！需先完成齐丽攻略线，再于 4 年 7 月七夕拜访齐丽获赠《野球拳谱》，满足实战≥150 研读习得。";
            yq.AvatarQHead = "100060_02"; yq.AvatarChar = "拳"; yq.IconSpec = RoutineIconSpec(70002);
            yq.ActionLabel = "查看武功详情 →"; yq.ActionUri = "codex://guide/ma/70002";
            yq.Conds.Add(MakeCond("《野球拳》状态", hasYq ? ("已习 Lv." + s.RoutineLv(70002)) : (s.OwnsItem(920015) ? "已持拳谱待研读" : "齐丽线4年7月七夕拜访赠谱"), hasYq ? CondState.Done : CondState.InProgress, -1f, "codex://progress/heroine/100060"));
            yq.Conds.Add(FlagCond(s, "齐丽攻略线", "8054072", hasYq ? 0 : 172, "codex://progress/heroine/100060"));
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
            b3.Summary = "大地图(不带纪玟)拿银雪狼皮→洛阳李三换雪狼大衣→天山交阿忠直习满级《九阳神功》；天王线少林还经拿《洗髓经》、回逍遥谷拿《北冥神功》！";
            b3.AvatarQHead = "100043_02"; b3.AvatarChar = "阳"; b3.IconSpec = NeigongIconSpec(60014);
            b3.ActionLabel = "看终局大地图攻略 →"; b3.ActionUri = "codex://guide/scene/end_mengzhu";
            b3.Conds.Add(MakeCond("《九阳神功》(雪狼大衣→天山阿忠)", s.NeigongLv(60014) > 0 ? ("已习 Lv." + s.NeigongLv(60014)) : (s.ItemCount(660022) > 0 ? "已备雪狼大衣，赴天山找阿忠" : "不带纪玟打狼→洛阳李三换雪狼大衣"), s.NeigongLv(60014) > 0 ? CondState.Done : CondState.InProgress, -1f, "codex://guide/scene/end_mengzhu"));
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
            banner.Subtitle = "传闻前置 → 对应技能满 100 且关联好友≥60 → 3年末~4年中（毒术R128~158/打猎R135~170/医术R100~170）夺宝战。";
            banner.CounterText = "已习 " + gotCount + " / " + all.Count;
            banner.Ratio = all.Count > 0 ? (float)gotCount / all.Count : 0f;
            if (s.HasFlag("7910001")) banner.WarningText = "【互斥警告】检测到已触发沈澜五毒宝典事件，毒天书「唯我毒尊」已互斥锁定！";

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
                    c.Conds.Add(MakeCond("原版 v1.0.3.1 数据表异常", "养成事件表中此天书误设为不触发(iType=0)，纯原版常规无法刷出", CondState.Locked, -1f, ""));
                if (conflict && !got)
                    c.Conds.Add(MakeCond("互斥检测：沈澜五毒宝典", "已触发沈澜线·本档不可拿唯我毒尊！", CondState.Failed, -1f, "codex://progress/heroine/100033"));
                if (t.PreludeId > 0)
                    c.Conds.Add(FlagCond(s, "传闻前置（" + t.Name + "）", t.PreludeId.ToString(), (got || isUnmounted) ? 0 : endLimit, ""));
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
                    c.Conds.Add(MakeCond("好友要求：" + t.NpcText,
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
            hj.Summary = "无瑕子、谷月轩、荆棘、老胡、王蓉好感度全部达到 100（且须完成天王归来线）。";
            hj.AvatarQHead = "100015_01"; hj.AvatarChar = "家"; hj.EndingImage = "Achi22007";
            hj.Conds.Add(AffCond(s, "无瑕子好感", 100017, 100));
            hj.Conds.Add(AffCond(s, "谷月轩好感", 100015, 100));
            hj.Conds.Add(AffCond(s, "荆棘好感", 100016, 100));
            hj.Conds.Add(AffCond(s, "老胡好感", 100019, 100));
            hj.Conds.Add(AffCond(s, "王蓉好感", 100021, 100));
            hj.Conds.Add(MakeCond("主线要求：天王归来线", inTw ? "已触发" : "须走天王线通关结算", inTw ? CondState.Done : CondState.InProgress, -1f, "codex://progress/ending/tianwang"));
            FinalizeCardRatio(hj); list.Add(hj);

            // 2. 共饮杜康 (CE 46 / CE 47)
            ProgressCard dk = new ProgressCard();
            dk.Id = "dukang_drink"; dk.Title = "共饮杜康"; dk.Badge = "酒剑三人 · 盟主/天王";
            dk.Summary = "杨云、傅剑寒、任剑南三人好感全满 100，完成「酒馆·饮中四侠痛击恶丐」并于盟主或天王线通关。";
            dk.AvatarQHead = "100092_01"; dk.AvatarChar = "酒"; dk.EndingImage = "Achi22006";
            dk.Conds.Add(FlagCond(s, "饮中四侠共饮杜康", "7900003", 175, ""));
            dk.Conds.Add(AffCond(s, "杨云好感", 100091, 100));
            dk.Conds.Add(AffCond(s, "傅剑寒好感", 100092, 100));
            dk.Conds.Add(AffCond(s, "任剑南好感", 100094, 100));
            dk.Conds.Add(MakeCond("主线要求：盟主或天王线", (inTw || inMz) ? "已进入兼容路线" : "须走盟主或天王线", (inTw || inMz) ? CondState.Done : CondState.InProgress, -1f, ""));
            FinalizeCardRatio(dk); list.Add(dk);

            // 3. 济世救人 (CE 71)
            ProgressCard js = new ProgressCard();
            js.Id = "jishi"; js.Title = "济世救人";
            js.Badge = "杏林双沈 · 天王线";
            js.Summary = "医术达到 100、沈湘芸与怪医沈澜好感均满 100、完成怪医试毒出师前置并走天王线通关。";
            js.AvatarQHead = "100035_01"; js.AvatarChar = "医"; js.EndingImage = "Achi22005";
            js.Conds.Add(PropCond(s, "医术修为", 4, 3, 100, ""));
            js.Conds.Add(AffCond(s, "沈湘芸好感", 100035, 100));
            js.Conds.Add(AffCond(s, "沈澜好感", 100033, 100));
            js.Conds.Add(FlagCond(s, "医道关键事件(怪医试毒阶段)", "2073007", 175, ""));
            js.Conds.Add(MakeCond("主线要求：天王归来线", inTw ? "已触发" : "须走天王线通关结算", inTw ? CondState.Done : CondState.InProgress, -1f, "codex://progress/ending/tianwang"));
            FinalizeCardRatio(js); list.Add(js);

            // 4. 东瀛浪客 (CE 73)
            ProgressCard dy = new ProgressCard();
            dy.Id = "dongying"; dy.Title = "东瀛浪客"; dy.Badge = "攻略王蓉 · 天王线";
            dy.Summary = "攻略王蓉(好感100+厨房临别定情)且完成荒山救蓉，于天王线通关触发。";
            dy.AvatarQHead = "100021_02"; dy.AvatarChar = "蓉"; dy.EndingImage = "Achi22004";
            dy.ActionLabel = "看王蓉进度 →"; dy.ActionUri = "codex://progress/heroine/100021";
            dy.Conds.Add(AffCond(s, "王蓉好感", 100021, 100));
            dy.Conds.Add(FlagCond(s, "荒山救蓉", "6002123", 150, ""));
            dy.Conds.Add(FlagCond(s, "小师妹厨房临别定情", "3032009", 170, ""));
            dy.Conds.Add(MakeCond("主线要求：天王归来线", inTw ? "已触发" : "须走天王线通关结算", inTw ? CondState.Done : CondState.InProgress, -1f, "codex://progress/ending/tianwang"));
            FinalizeCardRatio(dy); list.Add(dy);

            // 5. 欢喜冤家 (CE 72)
            ProgressCard hx = new ProgressCard();
            hx.Id = "huanxi"; hx.Title = "欢喜冤家"; hx.Badge = "小师妹普通 · 天王线";
            hx.Summary = "小师妹走普通结局分支（未进厨房临别定情）且走天王线通关触发。";
            hx.AvatarQHead = "100021_02"; hx.AvatarChar = "欢"; hx.EndingImage = "Achi22004";
            hx.ActionLabel = "看王蓉进度 →"; hx.ActionUri = "codex://progress/heroine/100021";
            hx.Conds.Add(FlagCond(s, "小师妹普通结局分支", "3032008", 170, ""));
            hx.Conds.Add(MakeCond("主线要求：天王归来线", inTw ? "已触发" : "须走天王线通关结算", inTw ? CondState.Done : CondState.InProgress, -1f, "codex://progress/ending/tianwang"));
            FinalizeCardRatio(hx); list.Add(hx);

            // 6. 剑侠情缘 (CE 48)
            ProgressCard jx = new ProgressCard();
            jx.Id = "jianxia"; jx.Title = "剑侠情缘"; jx.Badge = "傅剑寒 & 赵雅儿";
            jx.Summary = "源码实测唯一硬条件为森林护雅儿战败触发救援事件，由傅剑寒救场并成全二人（与赵雅儿正线互斥）。";
            jx.AvatarQHead = "100055_01"; jx.AvatarChar = "侠"; jx.EndingImage = "Achi22001";
            jx.ActionLabel = "看赵雅儿进度 →"; jx.ActionUri = "codex://progress/heroine/100055";
            jx.Conds.Add(FlagCond(s, "森林护雅儿战败事件", "9008507", 150, ""));
            jx.Conds.Add(s.HasFlag("9008518")
                ? MakeCond("与赵雅儿正线互斥", "已攻略赵雅儿，本分支关闭", CondState.Failed, -1f, "")
                : MakeCond("分支兼容性", "未进赵雅儿正线", CondState.Done, -1f, ""));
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
            AddMilestone(mile, r, 73, "杭州城之行（四艺≥40/鉴定≥30赎真簪/70开箱/3万钱/龙井村戌时封门）", "codex://guide/scene/hangzhou");
            AddMilestone(mile, r, 101, "成都城之行（备战唐门毒尸案/扫骨尺剑齐天棍）", "codex://guide/scene/chengdu");
            AddMilestone(mile, r, 132, "3年光棍节 · 残花宝鉴(50000钱！)", "codex://guide/ng/60004");
            AddMilestone(mile, r, 136, "3年12月初 · 少年英雄会资格选拔", "codex://guide/quiz");
            AddMilestone(mile, r, 140, "3年12月底 · 华山少年英雄会（文试+武试夺冠）", "codex://guide/quiz");
            AddMilestone(mile, r, 172, "4年7月上旬 · 七夕抉择（情意七剑/野球拳谱/辟邪剑法）", "codex://progress/art/70052");
            AddMilestone(mile, r, 180, "4年8月底 · 终局大地图六线分流", "codex://progress/ending/mengzhu");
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
                    if (s.HasFlag(w.Id) || (w.Id == 7900127 && s.HasFlag("7900131"))) continue;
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
