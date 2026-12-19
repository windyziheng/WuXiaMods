// CodexRenderSkillBooks.cs - 第一部分「武林通鉴 · 百工技艺典」（原版人物状态页全 373 卷技艺书）。
//
// 全新专属布局：「古籍双栏 · 线装阅览阁」（Split Master-Detail Woodblock Folio Reader）
//   * 顶栏：双排「营生百工(9门) / 雅艺风流(9门)」典籍分类书签架 + 右侧实时「全部 / 已解锁 / 未解锁」筛选
//   * 左栏：独立可滚动「典籍卷目签」（2列木牌缩略签，带原版彩色插图缩略、实时解锁印记、熟练度进度条）
//   * 右栏：固定式「宣纸线装 · 典籍展卷台」（线装书脊装帧、188×188 大幅原版插画等比展框、
//           醒目当前存档解锁状态印章、实时熟练度与背包持有数、无截断 18px 原典全文、翻卷按钮与神兵/天书直跳）
//   * 所有字号严格 >= 16px，切卷时仅增量刷新右侧展卷台（< 2ms，左侧目录绝不跳回顶部）。
using System;
using System.Collections.Generic;
using UnityEngine;
using WuxiaMod;

namespace WuxiaCodex
{
    public static class CodexRenderSkillBooks
    {
        struct CatDef
        {
            public int Id;
            public string Name;
            public string Group;
            public int PropGroup;
            public int PropIdx;
            public CatDef(int id, string name, string grp, int pg, int pi)
            {
                Id = id; Name = name; Group = grp; PropGroup = pg; PropIdx = pi;
            }
        }

        static readonly CatDef[] CraftCats = new CatDef[] {
            new CatDef(1,  "挖矿", "营生百工", 3, 0),
            new CatDef(2,  "打猎", "营生百工", 3, 1),
            new CatDef(3,  "钓鱼", "营生百工", 3, 2),
            new CatDef(4,  "采药", "营生百工", 3, 3),
            new CatDef(5,  "炼丹", "营生百工", 3, 4),
            new CatDef(6,  "打铁", "营生百工", 3, 5),
            new CatDef(7,  "鉴定", "营生百工", 3, 6),
            new CatDef(8,  "厨艺", "营生百工", 3, 8),
            new CatDef(28, "策略", "营生百工", 3, 7)
        };

        static readonly CatDef[] ArtCats = new CatDef[] {
            new CatDef(9,  "乐理", "雅艺风流", 4, 0),
            new CatDef(10, "棋艺", "雅艺风流", 4, 1),
            new CatDef(11, "毒术", "雅艺风流", 4, 2),
            new CatDef(12, "医术", "雅艺风流", 4, 3),
            new CatDef(13, "绘画", "雅艺风流", 4, 4),
            new CatDef(14, "书法", "雅艺风流", 4, 5),
            new CatDef(15, "酒艺", "雅艺风流", 4, 6),
            new CatDef(16, "花卉", "雅艺风流", 4, 7),
            new CatDef(17, "茶道", "雅艺风流", 4, 8)
        };

        sealed class SlipVisual
        {
            public int Index;
            public bool Unlocked;
            public float CenterY;
            public RoundRef Bg;
            public RoundRef Bd;
            public GameObject Spine;
            public object NameLbl;
        }

        // 当前活跃阅览会话状态（随 CustomWorkspace 销毁而自动重建）
        static List<AbilityBookInfo> curShown = new List<AbilityBookInfo>();
        static List<SlipVisual> curSlips = new List<SlipVisual>();
        static Dictionary<int, int> curCatTotal = new Dictionary<int, int>();
        static Dictionary<int, int> curCatGot = new Dictionary<int, int>();
        static SaveSnapshot curSnap;
        static int curSelectedIdx;
        static GameObject rightFolioContainer;
        static int rightFolioW;
        static int rightFolioH;
        static GameObject leftScrollContent;
        static ScrollBarRef leftScrollBar;
        static float leftMaxScrollY;
        static float leftViewportH;
        static int renderGeneration;

        public static void SyncScrollBar()
        {
            if (leftScrollBar != null && leftScrollContent != null)
                leftScrollBar.Sync(leftScrollContent.transform.localPosition.y, leftMaxScrollY);
        }

        public static bool ScrollBy(float dy)
        {
            if (leftScrollContent == null || leftMaxScrollY <= 0f) return false;
            UiKit.ScrollBy(leftScrollContent, dy, leftMaxScrollY);
            SyncScrollBar();
            return true;
        }

        public static void ClearScrollRefs()
        {
            leftScrollContent = null;
            leftScrollBar = null;
            leftMaxScrollY = 0f;
            curSlips.Clear();
            rightFolioContainer = null;
            curSnap = null;
        }

        static void WireLeftScroll(GameObject node)
        {
            if (node == null) return;
            Ngui.DragWire(node, delegate(GameObject g, Vector2 d)
            {
                if (leftScrollContent == null) return;
                UiKit.ScrollBy(leftScrollContent, d.y, leftMaxScrollY);
                SyncScrollBar();
            });
            Ngui.Scroll(node, delegate(GameObject g, float d)
            {
                if (leftScrollContent == null) return;
                UiKit.ScrollBy(leftScrollContent, -d * 300f, leftMaxScrollY);
                SyncScrollBar();
            });
        }

        static void ParseFilter(string flt, out int catId, out string unlockMode)
        {
            catId = 0;
            unlockMode = "all";
            if (string.IsNullOrEmpty(flt)) return;
            string[] parts = flt.Split(':');
            if (parts.Length >= 1 && parts[0].StartsWith("c"))
                int.TryParse(parts[0].Substring(1), out catId);
            if (parts.Length >= 2 && (parts[1] == "got" || parts[1] == "miss" || parts[1] == "all"))
                unlockMode = parts[1];
        }

        static string BuildFilter(int catId, string unlockMode)
        {
            return "c" + catId + ":" + (string.IsNullOrEmpty(unlockMode) ? "all" : unlockMode);
        }

        static CatDef FindCatDef(int catId)
        {
            for (int i = 0; i < CraftCats.Length; i++) if (CraftCats[i].Id == catId) return CraftCats[i];
            for (int i = 0; i < ArtCats.Length; i++) if (ArtCats[i].Id == catId) return ArtCats[i];
            return new CatDef(0, "全部", "百工雅艺", -1, -1);
        }

        public static void Render(NavRoute route, SaveSnapshot snap)
        {
            if (snap == null) snap = SnapshotEngine.Get(false);
            renderGeneration++;
            int myGen = renderGeneration;
            curSnap = snap;
            curSlips.Clear();
            rightFolioContainer = null;
            leftScrollContent = null;
            leftScrollBar = null;
            leftMaxScrollY = 0f;

            Transform customRoot = CodexUI.AcquireCustomWorkspace();
            if (customRoot == null) return;

            List<AbilityBookInfo> all = CodexData.AbilityBooks();
            bool hasSave = snap.HasSave;

            int catId;
            string unlockMode;
            ParseFilter(route.Filter, out catId, out unlockMode);

            // 若通过全局搜索/Deep-Link 指定了具体卷号，直接定位至其所属技艺门类，速度更快且上下文更聚焦
            int focusBookId = 0;
            if (!string.IsNullOrEmpty(route.FocusId))
                int.TryParse(route.FocusId, out focusBookId);
            if (focusBookId > 0)
            {
                AbilityBookInfo fb = CodexData.FindAbilityBook(focusBookId);
                if (fb != null)
                {
                    catId = fb.CatId;
                    unlockMode = "all";
                }
            }

            // 统计全局及各分类解锁数
            int totalUnlocked = 0;
            curCatTotal = new Dictionary<int, int>();
            curCatGot = new Dictionary<int, int>();
            Dictionary<int, int> catTotal = curCatTotal;
            Dictionary<int, int> catUnlocked = curCatGot;
            for (int i = 0; i < all.Count; i++)
            {
                AbilityBookInfo b = all[i];
                int ct; catTotal.TryGetValue(b.CatId, out ct); catTotal[b.CatId] = ct + 1;
                if (hasSave && snap.HasAbility(b.Id))
                {
                    totalUnlocked++;
                    int cu; catUnlocked.TryGetValue(b.CatId, out cu); catUnlocked[b.CatId] = cu + 1;
                }
            }

            // 当前分类下的已解锁/未解锁计数（供右侧三态开关显示）
            int scopeTotal = 0, scopeGot = 0;
            curShown = new List<AbilityBookInfo>();
            int focusIdx = -1;
            for (int i = 0; i < all.Count; i++)
            {
                AbilityBookInfo b = all[i];
                if (catId != 0 && b.CatId != catId) continue;
                scopeTotal++;
                bool got = hasSave && snap.HasAbility(b.Id);
                if (got) scopeGot++;
                if (unlockMode == "got" && !got) continue;
                if (unlockMode == "miss" && got) continue;
                if (focusBookId > 0 && b.Id == focusBookId) focusIdx = curShown.Count;
                curShown.Add(b);
            }

            curSelectedIdx = focusIdx >= 0 ? focusIdx : 0;

            int W = CodexUI.WorkW;
            int H = CodexUI.MakeEven(Mathf.RoundToInt(CodexUI.ContentHeight));
            int pad = 6;
            int usableW = W - pad * 2;
            bool compactShelf = usableW < 1180;
            int shelfH = compactShelf ? 130 : 98;
            float shelfCy = H * 0.5f - shelfH * 0.5f - 2f;

            // ── 1. 顶部多排「营生百工 / 雅艺风流」典籍书签架 ───────────────────────────
            BuildCategoryShelf(customRoot, usableW, shelfH, shelfCy, compactShelf, catId, unlockMode,
                all.Count, totalUnlocked, scopeTotal, scopeGot, hasSave, catTotal, catUnlocked);

            // ── 2. 下部双栏「古籍阅览台」：左 45.5% 卷目签 + 右 53.5% 线装展卷台 ────────
            int deskH = CodexUI.MakeEven(H - shelfH - 14);
            float deskCy = -H * 0.5f + deskH * 0.5f + 4f;
            int leftW = CodexUI.MakeEven(Mathf.RoundToInt(usableW * 0.455f));
            int gap = 14;
            int rightW = CodexUI.MakeEven(usableW - leftW - gap);
            float leftCx = -usableW * 0.5f + leftW * 0.5f;
            float rightCx = usableW * 0.5f - rightW * 0.5f;

            BuildLeftCatalogPane(customRoot, leftCx, deskCy, leftW, deskH, catId, scopeTotal, scopeGot, hasSave, myGen);
            BuildRightFolioShell(customRoot, rightCx, deskCy, rightW, deskH);
            RebuildRightFolioContent();

            CodexUI.ApplyLayer(customRoot.gameObject);
        }

        // ---------------------------------------------------------------- 顶部双排书签架

        static void BuildCategoryShelf(Transform parent, int w, int h, float cy, bool compactShelf,
            int activeCat, string unlockMode, int allTotal, int allGot, int scopeTotal, int scopeGot, bool hasSave,
            Dictionary<int, int> catTotal, Dictionary<int, int> catUnlocked)
        {
            GameObject shelf = Ngui.Node("SkillShelf", parent, new Vector3(0f, cy, 0f));
            UiKit.RoundSolid(shelf.transform, "Bg", Vector3.zero, w, h, 11, new Color(0.022f, 0.064f, 0.082f, 0.92f), 2);
            UiKit.RoundFrame(shelf.transform, "Bd", Vector3.zero, w, h, 11, 1, new Color(0.16f, 0.52f, 0.56f, 0.72f), 3);

            // Row 1: 营生百工（全部 + 9门）
            float row1Y = compactShelf ? 38f : 22f;
            float x1 = -w * 0.5f + 16f;
            object grp1 = Ngui.Label(Ngui.Node("Grp1", shelf.transform, new Vector3(x1, row1Y, 0f)),
                CodexUI.UiFont, "营生百工", 16, CodexUI.Gold, 5, "Left", "Left", false, 0);
            Ngui.Set(grp1, "mEncoding", false);
            x1 += 78f;

            x1 = AddCatChip(shelf.transform, x1, row1Y, "全部(" + allTotal + ")", 0, activeCat == 0,
                hasSave && allGot > 0, hasSave && allGot == allTotal, unlockMode);
            for (int i = 0; i < CraftCats.Length; i++)
            {
                CatDef cd = CraftCats[i];
                int t, u; catTotal.TryGetValue(cd.Id, out t); catUnlocked.TryGetValue(cd.Id, out u);
                x1 = AddCatChip(shelf.transform, x1, row1Y, cd.Name, cd.Id, activeCat == cd.Id,
                    hasSave && u > 0, hasSave && t > 0 && u >= t, unlockMode);
            }

            // Row 2: 雅艺风流（9门）
            float row2Y = compactShelf ? 0f : -22f;
            float x2 = -w * 0.5f + 16f;
            object grp2 = Ngui.Label(Ngui.Node("Grp2", shelf.transform, new Vector3(x2, row2Y, 0f)),
                CodexUI.UiFont, "雅艺风流", 16, CodexUI.Gold, 5, "Left", "Left", false, 0);
            Ngui.Set(grp2, "mEncoding", false);
            x2 += 78f;

            for (int i = 0; i < ArtCats.Length; i++)
            {
                CatDef cd = ArtCats[i];
                int t, u; catTotal.TryGetValue(cd.Id, out t); catUnlocked.TryGetValue(cd.Id, out u);
                x2 = AddCatChip(shelf.transform, x2, row2Y, cd.Name, cd.Id, activeCat == cd.Id,
                    hasSave && u > 0, hasSave && t > 0 && u >= t, unlockMode);
            }

            // 右上/第三排：全典收录总览徽章 + 解锁筛选开关（窄屏自动独立第三排零碰撞）
            float rx = w * 0.5f - 16f;
            float sumY = compactShelf ? -38f : row1Y;
            float filterY = compactShelf ? -38f : row2Y;
            if (compactShelf)
            {
                object grp3 = Ngui.Label(Ngui.Node("Grp3", shelf.transform, new Vector3(-w * 0.5f + 16f, filterY, 0f)),
                    CodexUI.UiFont, "解锁筛选", 16, CodexUI.Gold, 5, "Left", "Left", false, 0);
                Ngui.Set(grp3, "mEncoding", false);
            }
            string sumTxt = hasSave ? ("全典已录 " + allGot + " / " + allTotal) : ("共收录 " + allTotal + " 卷技艺书");
            int sumW = CodexUI.MakeEven(Mathf.Max(148, Mathf.RoundToInt(CodexUI.EstimateTextWidth(sumTxt, 16)) + 26));
            CodexUI.DrawPill(shelf.transform, rx - sumW * 0.5f, sumY, sumW, 30, sumTxt,
                hasSave ? CodexUI.DoneBg : CodexUI.LockBg,
                hasSave ? CodexUI.DoneBd : CodexUI.TealBright,
                hasSave ? CodexUI.DoneTx : CodexUI.Ivory, 6);

            // 解锁三态筛选（全部 / 已解锁 / 未解锁）
            string[] uLbls = new string[] {
                "全部(" + scopeTotal + ")",
                "已解锁" + (hasSave ? "(" + scopeGot + ")" : ""),
                "未解锁" + (hasSave ? "(" + (scopeTotal - scopeGot) + ")" : "")
            };
            string[] uVals = new string[] { "all", "got", "miss" };
            float ux = compactShelf ? (rx - sumW - 14f) : rx;
            for (int i = uVals.Length - 1; i >= 0; i--)
            {
                string lbl = uLbls[i];
                string val = uVals[i];
                bool act = string.Equals(unlockMode, val, StringComparison.OrdinalIgnoreCase);
                int cw = CodexUI.MakeEven(Mathf.Max(82, Mathf.RoundToInt(CodexUI.EstimateTextWidth(lbl, 16)) + 22));
                GameObject btn = Ngui.Node("UChip_" + val, shelf.transform, new Vector3(ux - cw * 0.5f, filterY, 0f));
                Color bgN = act ? (val == "got" ? CodexUI.DoneBg : new Color(0.11f, 0.34f, 0.38f, 0.96f))
                                : new Color(0.03f, 0.08f, 0.11f, 0.84f);
                Color bgH = act ? bgN : new Color(0.07f, 0.21f, 0.25f, 0.92f);
                Color bdN = act ? (val == "got" ? CodexUI.DoneBd : CodexUI.Gold) : new Color(0.14f, 0.44f, 0.50f, 0.62f);
                Color txC = act ? (val == "got" ? CodexUI.DoneTx : CodexUI.Gold) : CodexUI.MistText;
                RoundRef bgR = UiKit.RoundSolid(btn.transform, "Bg", Vector3.zero, cw, 32, 15, bgN, 4);
                RoundRef bdR = UiKit.RoundFrame(btn.transform, "Bd", Vector3.zero, cw, 32, 15, 1, bdN, 5);
                object uLbl = Ngui.Label(Ngui.Node("Lbl", btn.transform, Vector3.zero),
                    CodexUI.UiFont, lbl, 16, txC, 6, "Center", "Center", false, 0);
                Ngui.Set(uLbl, "mEncoding", false);
                Ngui.Box(btn, cw, 32, CodexUI.Style.Trigger);
                UiKit.AddRoundHover(btn, bgR, bgN, bgH, bdR, bdN, CodexUI.Gold);
                int capCat = activeCat;
                string capVal = val;
                Ngui.Click(btn, delegate
                {
                    NavRoute nr = CodexUI.ParseUri("codex://tongjian/skills");
                    nr.Filter = BuildFilter(capCat, capVal);
                    CodexUI.NavigateRoute(nr, false);
                });
                ux -= (cw + 8f);
            }
        }

        static float AddCatChip(Transform parent, float x, float y, string label, int catId, bool active,
            bool hasAnyUnlocked, bool allUnlocked, string unlockMode)
        {
            int cw = CodexUI.MakeEven(Mathf.Max(58, Mathf.RoundToInt(CodexUI.EstimateTextWidth(label, 16)) + (hasAnyUnlocked ? 24 : 18)));
            GameObject chip = Ngui.Node("Cat_" + catId, parent, new Vector3(x + cw * 0.5f, y, 0f));
            Color bgN = active ? new Color(0.12f, 0.35f, 0.38f, 0.96f) : new Color(0.03f, 0.08f, 0.11f, 0.78f);
            Color bgH = active ? bgN : new Color(0.07f, 0.21f, 0.25f, 0.92f);
            Color bdN = active ? CodexUI.Gold : new Color(0.14f, 0.44f, 0.50f, 0.58f);
            RoundRef bgR = UiKit.RoundSolid(chip.transform, "Bg", Vector3.zero, cw, 32, 15, bgN, 4);
            RoundRef bdR = UiKit.RoundFrame(chip.transform, "Bd", Vector3.zero, cw, 32, 15, active ? 2 : 1, bdN, 5);

            if (hasAnyUnlocked)
            {
                UiKit.Circle(Ngui.Node("Dot", chip.transform, new Vector3(-cw * 0.5f + 10f, 0f, 0f)),
                    allUnlocked ? CodexUI.Gold : CodexUI.DoneBd, 7, 6);
                object cl = Ngui.Label(Ngui.Node("Lbl", chip.transform, new Vector3(5f, 0f, 0f)),
                    CodexUI.UiFont, label, 16, active ? CodexUI.Gold : CodexUI.Ivory, 6, "Center", "Center", false, 0);
                Ngui.Set(cl, "mEncoding", false);
            }
            else
            {
                object cl = Ngui.Label(Ngui.Node("Lbl", chip.transform, Vector3.zero),
                    CodexUI.UiFont, label, 16, active ? CodexUI.Gold : CodexUI.MistText, 6, "Center", "Center", false, 0);
                Ngui.Set(cl, "mEncoding", false);
            }

            Ngui.Box(chip, cw, 32, CodexUI.Style.Trigger);
            UiKit.AddRoundHover(chip, bgR, bgN, bgH, bdR, bdN, CodexUI.Gold);
            int capCat = catId;
            string capU = unlockMode;
            Ngui.Click(chip, delegate
            {
                NavRoute nr = CodexUI.ParseUri("codex://tongjian/skills");
                nr.Filter = BuildFilter(capCat, capU);
                CodexUI.NavigateRoute(nr, false);
            });
            return x + cw + 5f;
        }

        // ---------------------------------------------------------------- 左栏：独立滚动「典籍卷目签」

        static void BuildLeftCatalogPane(Transform parent, float cx, float cy, int w, int h,
            int activeCat, int scopeTotal, int scopeGot, bool hasSave, int myGen)
        {
            GameObject pane = Ngui.Node("LeftCatalog", parent, new Vector3(cx, cy, 0f));
            UiKit.RoundSolid(pane.transform, "Bg", Vector3.zero, w, h, 12, new Color(0.020f, 0.056f, 0.072f, 0.92f), 2);
            UiKit.RoundFrame(pane.transform, "Bd", Vector3.zero, w, h, 12, 1, new Color(0.15f, 0.48f, 0.54f, 0.72f), 3);

            // 左栏顶部统计头（门类 + 实时熟练度 + 解锁进度条）
            int hdrH = 74;
            float hdrTop = h * 0.5f - 18f;
            CatDef cd = FindCatDef(activeCat);
            string title = activeCat == 0 ? "百工技艺 · 全卷目签" : (cd.Name + " · 典籍卷目");
            object tl = Ngui.Label(Ngui.Node("HdrTitle", pane.transform, new Vector3(-w * 0.5f + 18f, hdrTop - 6f, 0f)),
                CodexUI.UiFont, title, 20, CodexUI.Gold, 5, "Left", "Left", false, 0);
            UiKit.Shadow(tl);

            float rx = w * 0.5f - 16f;
            if (hasSave && activeCat > 0 && cd.PropGroup >= 0 && cd.PropIdx >= 0 && activeCat != 28)
            {
                int val = curSnap.Prop(cd.PropGroup, cd.PropIdx);
                string pvTxt = cd.Name + " " + val;
                int pw = CodexUI.MakeEven(Mathf.Max(92, Mathf.RoundToInt(CodexUI.EstimateTextWidth(pvTxt, 16)) + 22));
                CodexUI.DrawPill(pane.transform, rx - pw * 0.5f, hdrTop - 6f, pw, 26, pvTxt,
                    CodexUI.ProgBg, CodexUI.Gold, CodexUI.Gold, 5);
                rx -= (pw + 8f);
            }
            string progTxt = hasSave ? ("已解锁 " + scopeGot + "/" + scopeTotal) : ("共 " + scopeTotal + " 卷");
            int progW = CodexUI.MakeEven(Mathf.Max(96, Mathf.RoundToInt(CodexUI.EstimateTextWidth(progTxt, 16)) + 22));
            CodexUI.DrawPill(pane.transform, rx - progW * 0.5f, hdrTop - 6f, progW, 26, progTxt,
                hasSave ? CodexUI.DoneBg : CodexUI.LockBg,
                hasSave ? CodexUI.DoneBd : CodexUI.TealBright,
                hasSave ? CodexUI.DoneTx : CodexUI.MistText, 5);

            string hintTxt = curShown.Count > 0
                ? ("当前显示 " + curShown.Count + " 卷 · 点击左侧任一卷签即可展卷阅览")
                : "当前筛选条件下暂无技艺卷目";
            object hl = Ngui.Label(Ngui.Node("HdrHint", pane.transform, new Vector3(-w * 0.5f + 18f, hdrTop - 32f, 0f)),
                CodexUI.UiFont, hintTxt, 16, CodexUI.MistText, 5, "Left", "Left", false, 0);
            CodexUI.FitSingleLine(hl, w - 36, 22);

            float ratio = (hasSave && scopeTotal > 0) ? ((float)scopeGot / scopeTotal) : 0f;
            CodexUI.DrawProgressBar(pane.transform, -w * 0.5f + 18f, hdrTop - 52f, w - 36, 7, ratio,
                ratio >= 0.999f ? CodexUI.Gold : CodexUI.DoneBd, 5);

            // 独立滚动卷目签区（2列紧凑木牌缩略签）
            int scrollH = CodexUI.MakeEven(h - hdrH - 12);
            float scrollCy = -h * 0.5f + scrollH * 0.5f + 6f;
            leftViewportH = scrollH;

            GameObject area = UiKit.ScrollArea(pane.transform, "SkillListScroll", 0f, scrollCy, w - 8, scrollH,
                CodexUI.DepthBase + 5, CodexUI.Style, out leftScrollContent);
            leftScrollBar = UiKit.AttachScrollBar(area, leftScrollContent, w - 8, scrollH, CodexUI.Style, delegate { return leftMaxScrollY; });
            WireLeftScroll(area);

            if (curShown.Count == 0)
            {
                Ngui.Label(Ngui.Node("Empty", leftScrollContent.transform, new Vector3(0f, 20f, 0f)),
                    CodexUI.UiFont, "当前筛选无条目，可切换「全部」浏览全卷", 17, CodexUI.MutedText, 6, "Center", "Center", false, 0);
                leftMaxScrollY = 0f;
                return;
            }

            int slipW = CodexUI.MakeEven((w - 42) / 2);
            const int slipH = 62;
            const int rowStep = 70;
            int rows = (curShown.Count + 1) / 2;
            float totalH = rows * rowStep + 18f;
            leftMaxScrollY = Mathf.Max(0f, totalH - scrollH);
            if (leftScrollBar != null) leftScrollBar.Sync(0f, leftMaxScrollY);

            // 分批构建（每批 6 卷），首帧渲染 84 卷极速响应，373 卷全览顺滑无卡顿
            const int batchSize = 6;
            for (int start = 0; start < curShown.Count; start += batchSize)
            {
                int bStart = start;
                int bEnd = Math.Min(curShown.Count, start + batchSize);
                CodexUI.EnqueueRender(delegate
                {
                    if (myGen != renderGeneration || leftScrollContent == null) return;
                    for (int idx = bStart; idx < bEnd; idx++)
                    {
                        AbilityBookInfo b = curShown[idx];
                        int row = idx / 2;
                        int col = idx % 2;
                        float sx = (col == 0) ? (-slipW * 0.5f - 10f) : (slipW * 0.5f + 2f);
                        float sy = scrollH * 0.5f - 12f - slipH * 0.5f - row * rowStep;
                        CreateCatalogSlip(idx, b, sx, sy, slipW, slipH, hasSave);
                    }
                    CodexUI.ApplyLayer(leftScrollContent);
                    if (curSelectedIdx >= bStart && curSelectedIdx < bEnd && curSelectedIdx > 8)
                        EnsureSlipVisible(curSelectedIdx);
                });
            }
            if (curSelectedIdx >= 16) CodexUI.RequestImmediateFocusFlush();
        }

        static void CreateCatalogSlip(int idx, AbilityBookInfo b, float cx, float cy, int w, int h, bool hasSave)
        {
            bool unlocked = hasSave && curSnap != null && curSnap.HasAbility(b.Id);
            bool selected = (idx == curSelectedIdx);

            GameObject slip = Ngui.Node("Slip_" + b.Id, leftScrollContent.transform, new Vector3(cx, cy, 0f));
            Color bgC = SlipBgColor(selected, unlocked);
            Color bdC = SlipBdColor(selected, unlocked);

            RoundRef bgR = UiKit.RoundSolid(slip.transform, "Bg", Vector3.zero, w, h, 9, bgC, 2);
            RoundRef bdR = UiKit.RoundFrame(slip.transform, "Bd", Vector3.zero, w, h, 9, selected ? 2 : 1, bdC, 3);
            GameObject spine = Ngui.Node("Spine", slip.transform, new Vector3(-w * 0.5f + 4f, 0f, 0f));
            UiKit.RoundSolid(spine.transform, "Bar", Vector3.zero, 4, h - 16, 2, CodexUI.Gold, 4);
            spine.SetActive(selected);

            // 左侧原版缩略插画（42×42）
            Color iconRim = unlocked ? CodexUI.DoneBd : new Color(0.28f, 0.36f, 0.42f, 0.72f);
            CodexUI.DrawTypedIcon(slip.transform, -w * 0.5f + 32f, 0f, 42, b.Icon, b.CatName, iconRim, 4);

            // 中间卷名 + 门类/解锁小字（均为 >= 16px）
            float tx = -w * 0.5f + 62f;
            object nl = Ngui.Label(Ngui.Node("Nm", slip.transform, new Vector3(tx, 11f, 0f)),
                CodexUI.UiFont, b.Name, 17, selected ? CodexUI.Gold : (unlocked ? CodexUI.DoneTx : CodexUI.Ivory),
                5, "Left", "Left", false, 0);
            Ngui.Set(nl, "mEncoding", false);
            CodexUI.FitSingleLine(nl, w - 146, 24);

            string subTxt = b.CatName + " · #" + b.Id;
            object sl = Ngui.Label(Ngui.Node("Sub", slip.transform, new Vector3(tx, -13f, 0f)),
                CodexUI.UiFont, subTxt, 16, CodexUI.MistText, 5, "Left", "Left", false, 0);
            Ngui.Set(sl, "mEncoding", false);
            CodexUI.FitSingleLine(sl, w - 146, 22);

            // 右侧简洁状态印记（已解锁 / 未解锁）
            string stTxt = hasSave ? (unlocked ? "已解锁" : "未解锁") : "技艺卷";
            Color stBg = hasSave ? (unlocked ? CodexUI.DoneBg : new Color(0.05f, 0.08f, 0.11f, 0.85f)) : CodexUI.LockBg;
            Color stBd = hasSave ? (unlocked ? CodexUI.DoneBd : new Color(0.32f, 0.40f, 0.46f, 0.65f)) : CodexUI.LockBd;
            Color stTx = hasSave ? (unlocked ? CodexUI.DoneTx : CodexUI.MutedText) : CodexUI.MistText;
            CodexUI.DrawPill(slip.transform, w * 0.5f - 42f, 0f, 68, 26, stTxt, stBg, stBd, stTx, 5);

            SlipVisual vis = new SlipVisual();
            vis.Index = idx;
            vis.Unlocked = unlocked;
            vis.CenterY = cy;
            vis.Bg = bgR;
            vis.Bd = bdR;
            vis.Spine = spine;
            vis.NameLbl = nl;
            curSlips.Add(vis);

            Ngui.Box(slip, w, h, CodexUI.Style.Trigger);
            WireLeftScroll(slip);
            int capIdx = idx;
            Ngui.Click(slip, delegate { SelectBookIndex(capIdx, false); });
        }

        static Color SlipBgColor(bool selected, bool unlocked)
        {
            if (selected) return new Color(0.105f, 0.275f, 0.295f, 0.96f);
            if (unlocked) return new Color(0.042f, 0.132f, 0.114f, 0.92f);
            return new Color(0.032f, 0.068f, 0.088f, 0.86f);
        }

        static Color SlipBdColor(bool selected, bool unlocked)
        {
            if (selected) return CodexUI.Gold;
            if (unlocked) return CodexUI.DoneBd;
            return new Color(0.16f, 0.34f, 0.40f, 0.58f);
        }

        static void SelectBookIndex(int newIdx, bool scrollIntoView)
        {
            if (curShown == null || curShown.Count == 0) return;
            if (newIdx < 0) newIdx = 0;
            if (newIdx >= curShown.Count) newIdx = curShown.Count - 1;
            int prevIdx = curSelectedIdx;
            curSelectedIdx = newIdx;

            for (int i = 0; i < curSlips.Count; i++)
            {
                SlipVisual sv = curSlips[i];
                if (sv.Index == prevIdx || sv.Index == newIdx)
                {
                    bool sel = (sv.Index == newIdx);
                    if (sv.Bg != null) sv.Bg.SetColor(SlipBgColor(sel, sv.Unlocked));
                    if (sv.Bd != null) sv.Bd.SetColor(SlipBdColor(sel, sv.Unlocked));
                    if (sv.Spine != null) sv.Spine.SetActive(sel);
                    if (sv.NameLbl != null)
                    {
                        Ngui.Set(sv.NameLbl, "color", sel ? CodexUI.Gold : (sv.Unlocked ? CodexUI.DoneTx : CodexUI.Ivory));
                        Ngui.MarkChanged(sv.NameLbl);
                    }
                }
            }

            if (scrollIntoView) EnsureSlipVisible(newIdx);
            RebuildRightFolioContent();
        }

        static void EnsureSlipVisible(int idx)
        {
            if (leftScrollContent == null || leftMaxScrollY <= 1f) return;
            int row = idx / 2;
            float itemTop = row * 70f;
            float curY = leftScrollContent.transform.localPosition.y;
            if (itemTop < curY + 10f || itemTop > curY + leftViewportH - 90f)
            {
                float target = Mathf.Clamp(itemTop - leftViewportH * 0.35f, 0f, leftMaxScrollY);
                UiKit.SetScroll(leftScrollContent, target, leftMaxScrollY);
                if (leftScrollBar != null) leftScrollBar.Sync(target, leftMaxScrollY);
            }
        }

        // ---------------------------------------------------------------- 右栏：固定式「宣纸线装 · 典籍展卷台」

        static void BuildRightFolioShell(Transform parent, float cx, float cy, int w, int h)
        {
            rightFolioW = w;
            rightFolioH = h;
            GameObject shell = Ngui.Node("RightFolioShell", parent, new Vector3(cx, cy, 0f));

            // 线装古籍双框底板 + 左侧四道仿古金丝装订线
            UiKit.RoundSolid(shell.transform, "Bg", Vector3.zero, w, h, 14, new Color(0.028f, 0.072f, 0.088f, 0.95f), 2);
            UiKit.RoundFrame(shell.transform, "OuterBd", Vector3.zero, w, h, 14, 2, new Color(0.76f, 0.62f, 0.32f, 0.82f), 3);
            UiKit.RoundFrame(shell.transform, "InnerBd", Vector3.zero, w - 12, h - 12, 11, 1, new Color(0.18f, 0.50f, 0.54f, 0.45f), 3);

            // 左侧线装书脊压折线 + 4 道古典包角订线
            float spineX = -w * 0.5f + 26f;
            UiKit.Solid(Ngui.Node("SpineFold", shell.transform, new Vector3(spineX, 0f, 0f)),
                new Color(0.76f, 0.62f, 0.32f, 0.32f), 2, h - 28, 4);
            float[] stitchFracs = new float[] { 0.32f, 0.11f, -0.11f, -0.32f };
            for (int i = 0; i < stitchFracs.Length; i++)
            {
                float sy = h * stitchFracs[i];
                UiKit.RoundSolid(shell.transform, "Stitch_" + i, new Vector3(-w * 0.5f + 14f, sy, 0f),
                    16, 4, 2, new Color(0.84f, 0.70f, 0.38f, 0.78f), 5);
                UiKit.Circle(Ngui.Node("Knot_" + i, shell.transform, new Vector3(spineX, sy, 0f)),
                    new Color(0.92f, 0.78f, 0.44f, 0.90f), 6, 6);
            }

            rightFolioContainer = Ngui.Node("FolioContent", shell.transform, new Vector3(12f, 0f, 0f));
        }

        static void RebuildRightFolioContent()
        {
            if (rightFolioContainer == null) return;
            Transform ft = rightFolioContainer.transform;
            for (int i = ft.childCount - 1; i >= 0; i--)
            {
                GameObject ch = ft.GetChild(i).gameObject;
                ch.SetActive(false);
                UnityEngine.Object.Destroy(ch);
            }

            int fw = rightFolioW - 56;
            int fh = rightFolioH - 28;

            if (curShown == null || curShown.Count == 0)
            {
                Ngui.Label(Ngui.Node("NoBook", ft, new Vector3(0f, 20f, 0f)),
                    CodexUI.UiFont, "当前筛选无技艺书卷", 22, CodexUI.Gold, 6, "Center", "Center", false, 0);
                Ngui.Label(Ngui.Node("NoBookSub", ft, new Vector3(0f, -18f, 0f)),
                    CodexUI.UiFont, "请点击顶部「全部」或其他技艺门类继续翻阅典籍。", 16, CodexUI.MistText, 5, "Center", "Center", false, 0);
                CodexUI.ApplyLayer(rightFolioContainer);
                return;
            }

            if (curSelectedIdx < 0 || curSelectedIdx >= curShown.Count) curSelectedIdx = 0;
            AbilityBookInfo b = curShown[curSelectedIdx];
            bool hasSave = curSnap != null && curSnap.HasSave;
            bool unlocked = hasSave && curSnap.HasAbility(b.Id);

            float topY = fh * 0.5f - 28f;
            float leftEdge = -fw * 0.5f + 10f;
            float rightEdge = fw * 0.5f - 10f;

            // ── 顶部印章条：门类印 + 实时熟练度 + 醒目存档解锁大印 ────────────────────
            string catPillTxt = b.Group + " · " + b.CatName;
            int catW = CodexUI.MakeEven(Mathf.Max(120, Mathf.RoundToInt(CodexUI.EstimateTextWidth(catPillTxt, 16)) + 24));
            CodexUI.DrawPill(ft, leftEdge + catW * 0.5f, topY, catW, 30, catPillTxt,
                CodexUI.LockBg, CodexUI.TealBright, CodexUI.Ivory, 6);

            if (hasSave && b.PropGroup >= 0 && b.PropIdx >= 0 && b.CatId != 28)
            {
                int lv = curSnap.Prop(b.PropGroup, b.PropIdx);
                string skTxt = "当前" + b.CatName + "熟练度：" + lv;
                int skW = CodexUI.MakeEven(Mathf.Max(148, Mathf.RoundToInt(CodexUI.EstimateTextWidth(skTxt, 16)) + 24));
                CodexUI.DrawPill(ft, leftEdge + catW + 10f + skW * 0.5f, topY, skW, 30, skTxt,
                    CodexUI.ProgBg, CodexUI.Gold, CodexUI.Gold, 6);
            }

            // 右上醒目存档解锁印章
            string sealTxt = hasSave ? (unlocked ? "✓ 当前存档已解锁" : "未解锁 · 尚待收录") : "离线预览 · 读档可验";
            Color sBg = hasSave ? (unlocked ? CodexUI.DoneBg : new Color(0.18f, 0.11f, 0.08f, 0.92f)) : CodexUI.LockBg;
            Color sBd = hasSave ? (unlocked ? CodexUI.DoneBd : new Color(0.76f, 0.50f, 0.32f, 0.88f)) : CodexUI.LockBd;
            Color sTx = hasSave ? (unlocked ? CodexUI.DoneTx : CodexUI.ProgTx) : CodexUI.MistText;
            int sealW = CodexUI.MakeEven(Mathf.Max(168, Mathf.RoundToInt(CodexUI.EstimateTextWidth(sealTxt, 17)) + 28));
            CodexUI.DrawPill(ft, rightEdge - sealW * 0.5f, topY, sealW, 34, sealTxt, sBg, sBd, sTx, 7);

            // 细金分隔线
            UiKit.Solid(Ngui.Node("TopSep", ft, new Vector3(0f, topY - 26f, 0f)),
                new Color(0.76f, 0.62f, 0.32f, 0.35f), fw - 20, 1, 4);

            // ── 中上部：大幅原版插画展框 (188×188) + 标题与实时档情 ──────────────────
            int illuSize = Math.Min(188, Math.Max(144, fh / 4));
            float heroCy = topY - 40f - illuSize * 0.5f;
            Color illuRim = unlocked ? CodexUI.DoneBd : CodexUI.Gold;
            CodexUI.DrawBookIllustration(ft, leftEdge + illuSize * 0.5f, heroCy, illuSize, illuSize,
                b.Icon, b.CatName, illuRim, 6, hasSave && !unlocked);

            float metaX = leftEdge + illuSize + 24f;
            int metaW = Math.Max(220, fw - illuSize - 44);
            float my = heroCy + illuSize * 0.5f - 18f;

            object titleL = Ngui.Label(Ngui.Node("BookTitle", ft, new Vector3(metaX, my, 0f)),
                CodexUI.UiFont, b.Name, 26, unlocked ? CodexUI.DoneTx : CodexUI.Gold, 7, "Left", "Left", false, 0);
            Ngui.Set(titleL, "mEncoding", false);
            UiKit.Shadow(titleL);
            CodexUI.FitSingleLine(titleL, metaW, 34);

            my -= 36f;
            object metaL = Ngui.Label(Ngui.Node("BookMeta", ft, new Vector3(metaX, my, 0f)),
                CodexUI.UiFont, "技艺卷号 #" + b.Id + "  ·  当前筛选第 " + (curSelectedIdx + 1) + " / " + curShown.Count + " 卷",
                16, CodexUI.MistText, 6, "Left", "Left", false, 0);
            Ngui.Set(metaL, "mEncoding", false);

            my -= 30f;
            string statusLine = !hasSave
                ? "● 未加载存档，读档后自动同步人物状态页技艺书解锁记录"
                : (unlocked
                    ? "● 已收录于当前存档人物状态页「技艺书」"
                    : "○ 当前存档尚未解锁（游戏内研习对应技艺或触发事件即可收录）");
            object stL = Ngui.Label(Ngui.Node("StatusDesc", ft, new Vector3(metaX, my, 0f)),
                CodexUI.UiFont, statusLine, 16,
                !hasSave ? CodexUI.MistText : (unlocked ? CodexUI.DoneTx : CodexUI.ProgTx),
                6, "TopLeft", "Left", true, metaW);
            Ngui.Set(stL, "mEncoding", false);
            my -= (CodexUI.EstimateWrappedLines(statusLine, metaW, 16) * 23 + 12);

            if (hasSave && b.ItemId > 0)
            {
                int cnt = curSnap.ItemCount(b.ItemId);
                bool eq = curSnap.IsEquipped(b.ItemId);
                string bagTxt = eq ? "● 当前已穿戴在身" : (cnt > 0 ? ("● 当前背包持有：×" + cnt) : "○ 当前背包持有：0");
                object bagL = Ngui.Label(Ngui.Node("BagInfo", ft, new Vector3(metaX, my, 0f)),
                    CodexUI.UiFont, bagTxt, 16, (eq || cnt > 0) ? CodexUI.Gold : CodexUI.MutedText, 6, "Left", "Left", false, 0);
                Ngui.Set(bagL, "mEncoding", false);
                my -= 28f;
            }

            float actionBottomY = my + 4f;
            if (!string.IsNullOrEmpty(b.LinkUri))
            {
                string linkLbl = b.CatId == 28 ? "查看天书前置追踪 →" : "查看对应神兵详情 →";
                int lw = CodexUI.MakeEven(Mathf.Max(148, Mathf.RoundToInt(CodexUI.EstimateTextWidth(linkLbl, 16)) + 28));
                CodexUI.DrawActionLink(ft, metaX + lw, my - 6f, linkLbl, b.LinkUri, 7);
                actionBottomY = my - 22f;
            }

            // ── 中下部：暖古籍宣纸感「原典释义」全文阅读匣（完整无截断） ──────────────
            float scrollTopY = Math.Min(heroCy - illuSize * 0.5f - 18f, actionBottomY - 12f);
            float footY = -fh * 0.5f + 28f;
            int readBoxH = CodexUI.MakeEven(Mathf.Max(140, Mathf.RoundToInt(scrollTopY - (footY + 34f))));
            float readBoxCy = scrollTopY - readBoxH * 0.5f;
            int readBoxW = fw - 20;

            UiKit.RoundSolid(ft, "ReadBg", new Vector3(0f, readBoxCy, 0f), readBoxW, readBoxH, 10,
                new Color(0.056f, 0.074f, 0.078f, 0.92f), 4);
            UiKit.RoundFrame(ft, "ReadBd", new Vector3(0f, readBoxCy, 0f), readBoxW, readBoxH, 10, 1,
                new Color(0.76f, 0.62f, 0.32f, 0.45f), 5);

            Ngui.Label(Ngui.Node("ReadHdr", ft, new Vector3(0f, scrollTopY - 22f, 0f)),
                CodexUI.UiFont, "──  原 典 释 义  ──", 16, CodexUI.Gold, 6, "Center", "Center", false, 0);

            string body = string.IsNullOrEmpty(b.Desc) ? "（原典暂无更多释义文字）" : b.Desc;
            int bodyFont = body.Length > 210 ? 16 : 18;
            int bodyW = readBoxW - 44;
            object bodyL = Ngui.Label(Ngui.Node("ReadBody", ft, new Vector3(-bodyW * 0.5f, scrollTopY - 46f, 0f)),
                CodexUI.UiFont, body, bodyFont, new Color(0.96f, 0.92f, 0.82f, 1f), 6, "TopLeft", "Left", true, bodyW);
            Ngui.Set(bodyL, "mEncoding", false);
            Ngui.Set(bodyL, "mSpacingY", 8);
            Ngui.MarkChanged(bodyL);

            // 阅读匣底部：所属门类收录进度小条（让短释义卷面亦丰润平衡）
            int cTot = 0, cGot = 0;
            curCatTotal.TryGetValue(b.CatId, out cTot);
            curCatGot.TryGetValue(b.CatId, out cGot);
            if (cTot > 0 && readBoxH >= 190)
            {
                float boxBot = readBoxCy - readBoxH * 0.5f;
                UiKit.Solid(Ngui.Node("CatSep", ft, new Vector3(0f, boxBot + 48f, 0f)),
                    new Color(0.76f, 0.62f, 0.32f, 0.22f), readBoxW - 36, 1, 5);
                string cStat = hasSave
                    ? ("「" + b.CatName + "」门类收录进度：" + cGot + " / " + cTot + " 卷（" + (cGot * 100 / Math.Max(1, cTot)) + "%）")
                    : ("「" + b.CatName + "」门类共收录 " + cTot + " 卷原典（读档后自动标示解锁状态）");
                Ngui.Label(Ngui.Node("CatStat", ft, new Vector3(-bodyW * 0.5f, boxBot + 31f, 0f)),
                    CodexUI.UiFont, cStat, 16, hasSave ? CodexUI.DoneTx : CodexUI.MistText, 6, "Left", "Left", false, 0);
                float cRatio = hasSave ? ((float)cGot / cTot) : 0f;
                CodexUI.DrawProgressBar(ft, -bodyW * 0.5f, boxBot + 14f, bodyW, 7, cRatio,
                    cRatio >= 0.999f ? CodexUI.Gold : CodexUI.DoneBd, 6);
            }

            // ── 底部翻卷条：[‹ 上一卷]   第 X / N 卷   [下一卷 ›] ─────────────────────
            bool hasPrev = curSelectedIdx > 0;
            bool hasNext = curSelectedIdx + 1 < curShown.Count;
            UiKit.GhostButton(ft, "BtnPrevBook", new Vector3(-130f, footY, 0f), 116, 36,
                "‹ 上一卷", 17, hasPrev ? CodexUI.TealBright : CodexUI.MutedText, hasPrev ? CodexUI.Ivory : CodexUI.MutedText,
                delegate { if (hasPrev) SelectBookIndex(curSelectedIdx - 1, true); }, CodexUI.UiFont, CodexUI.Style);

            Ngui.Label(Ngui.Node("FolioPage", ft, new Vector3(0f, footY, 0f)),
                CodexUI.UiFont, "第 " + (curSelectedIdx + 1) + " / " + curShown.Count + " 卷", 17, CodexUI.Gold, 6, "Center", "Center", false, 0);

            UiKit.GhostButton(ft, "BtnNextBook", new Vector3(130f, footY, 0f), 116, 36,
                "下一卷 ›", 17, hasNext ? CodexUI.TealBright : CodexUI.MutedText, hasNext ? CodexUI.Ivory : CodexUI.MutedText,
                delegate { if (hasNext) SelectBookIndex(curSelectedIdx + 1, true); }, CodexUI.UiFont, CodexUI.Style);

            CodexUI.ApplyLayer(rightFolioContainer);
        }
    }
}
