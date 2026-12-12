// ConfirmUI.cs - 战斗场景水墨圆角二次确认弹窗与可选角落快捷键提示。
//
// 挂载架构：
//   战斗中主世界 UI Root 处于非激活状态，本界面直接挂载至战斗专用根 UI_NGUI/Camera 下
//   （与战斗主 Panel 同级），同步战斗 UI 图层与最高 Panel 深度，并附带全屏遮罩碰撞体，
//   使 GameControlTB.IsCursorOnUI 恒为 true，彻底阻断下层六角格点击穿透。
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace QuickBattle
{
    public static class ConfirmUI
    {
        public static bool IsOpen { get; private set; }
        public static bool PendingWin { get; private set; }
        public static bool HasHint { get { return hintRoot != null; } }

        const int ModalW = 580;
        const int ModalH = 316;

        static GameObject root;
        static GameObject hintRoot;
        static string hintSig = "";
        static int openFrame;
        static bool pendingEscClose;
        static float Wd = 1920f, Hd = 1080f;
        static float builtW, builtH;
        static object uiFont;
        static WidgetStyle style;

        // 色板（统一水墨青玉金 / 朱红警示两套语义皮肤）
        static readonly Color ScrimCol = new Color(0.010f, 0.022f, 0.032f, 0.68f);
        static readonly Color ShadowHalo = new Color(0.0f, 0.0f, 0.0f, 0.50f);
        static readonly Color ModalBg = new Color(0.032f, 0.068f, 0.088f, 0.96f);
        static readonly Color InfoCardBg = new Color(0.020f, 0.048f, 0.064f, 0.84f);
        static readonly Color TealBright = UiKit.TealBright;
        static readonly Color Gold = UiKit.Gold;
        static readonly Color Ivory = new Color(0.96f, 0.97f, 0.96f, 1f);
        static readonly Color MistText = new Color(0.78f, 0.87f, 0.88f, 0.96f);

        // 战胜皮肤
        static readonly Color WinHeadBg = new Color(0.055f, 0.165f, 0.185f, 0.48f);
        static readonly Color WinOuterBd = new Color(0.18f, 0.68f, 0.72f, 0.96f);
        static readonly Color WinInnerBd = new Color(0.88f, 0.78f, 0.48f, 0.42f);
        static readonly Color WinSealBg = new Color(0.07f, 0.28f, 0.22f, 0.96f);
        static readonly Color WinSealBd = new Color(0.94f, 0.82f, 0.44f, 0.98f);

        // 战败皮肤
        static readonly Color LoseHeadBg = new Color(0.24f, 0.065f, 0.065f, 0.52f);
        static readonly Color LoseOuterBd = new Color(0.92f, 0.36f, 0.28f, 0.96f);
        static readonly Color LoseInnerBd = new Color(0.98f, 0.66f, 0.38f, 0.42f);
        static readonly Color LoseSealBg = new Color(0.46f, 0.09f, 0.09f, 0.96f);
        static readonly Color LoseSealBd = new Color(0.98f, 0.48f, 0.34f, 0.98f);
        static readonly Color LoseBtnBg = new Color(0.42f, 0.11f, 0.11f, 0.96f);
        static readonly Color LoseBtnHov = new Color(0.58f, 0.16f, 0.15f, 1.00f);
        static readonly Color LoseBtnBd = new Color(0.94f, 0.42f, 0.34f, 0.96f);
        static readonly Color LoseBtnBdHov = new Color(1.00f, 0.62f, 0.46f, 1.00f);

        // ---------------------------------------------------------------- 公开生命周期

        public static void Open(bool isWin, BattleSnapshot snap)
        {
            PendingWin = isWin;
            pendingEscClose = false;
            openFrame = Time.frameCount;
            IsOpen = true;
            BuildModal(isWin, snap ?? BattleEngine.Probe());
            if (Config.Verbose)
                Log.Line("confirm modal open: " + (isWin ? "WIN" : "LOSE") +
                         " (round=" + (snap != null ? snap.Round : 0) + ")");
        }

        public static void Close()
        {
            bool was = IsOpen;
            IsOpen = false;
            pendingEscClose = false;
            if (root != null) UnityEngine.Object.Destroy(root);
            root = null;
            if (was && Config.Verbose) Log.Line("confirm modal close");
        }

        public static void ConfirmNow()
        {
            if (!IsOpen) return;
            bool win = PendingWin;
            Close();
            BattleEngine.QueueOutcome(win);
        }

        public static void DestroyHint()
        {
            if (hintRoot != null) UnityEngine.Object.Destroy(hintRoot);
            hintRoot = null;
            hintSig = "";
        }

        public static void Tick()
        {
            if (!IsOpen) return;

            if (pendingEscClose)
            {
                pendingEscClose = false;
                Close();
                return;
            }

            // 自动关闭保护：离开战斗、已进入结算或打开 F9 管理器
            BattleSnapshot snap = BattleEngine.Probe();
            if (!snap.CanTrigger)
            {
                Close();
                return;
            }

            if (root == null) { Close(); return; }

            // 键盘确认 / 取消（避开打开同帧）
            if (Time.frameCount > openFrame)
            {
                try
                {
                    if (Input.GetKeyDown(KeyCode.Escape))
                    {
                        pendingEscClose = true;
                        return;
                    }
                    if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                    {
                        ConfirmNow();
                        return;
                    }
                    if (Input.GetMouseButtonUp(1))
                    {
                        Close();
                        return;
                    }
                }
                catch { }
            }

            // 分辨率/窗口缩放热变化时自动重建
            Transform mount; Camera cam; int layer;
            if (FindBattleMount(out mount, out cam, out layer))
            {
                MeasureDesignSpace(mount, cam);
                if (Mathf.Abs(Wd - builtW) > 1f || Mathf.Abs(Hd - builtH) > 1f)
                    BuildModal(PendingWin, snap);
            }
        }

        // 可选战斗角落快捷键提示（默认关闭，F9 开启 show_hint=1 时显示）
        public static void SyncHint()
        {
            if (!Config.ShowHint || IsOpen)
            {
                if (hintRoot != null) DestroyHint();
                return;
            }

            BattleSnapshot snap = BattleEngine.Probe();
            if (!snap.CanTrigger)
            {
                if (hintRoot != null) DestroyHint();
                return;
            }

            Transform mount; Camera cam; int layer;
            if (!FindBattleMount(out mount, out cam, out layer))
            {
                if (hintRoot != null) DestroyHint();
                return;
            }

            MeasureDesignSpace(mount, cam);
            string text = Config.KeyConflict
                ? "快速战斗：快捷键冲突"
                : ("「" + Config.KeyName(Config.WinKey) + "」战胜  ·  「" + Config.KeyName(Config.LoseKey) + "」战败");
            string sig = text + "|" + Mathf.RoundToInt(Wd) + "x" + Mathf.RoundToInt(Hd) + "|" + Config.Version;
            if (hintRoot != null && sig == hintSig) return;

            DestroyHint();
            object font = ResolveFont(mount);
            if (font == null) return;

            int depthBase = ComputeBattleDepthBase(mount) - 10;
            int prevOff = Ngui.DepthOffset;
            Ngui.DepthOffset = depthBase;
            try
            {
                hintRoot = Ngui.Node("QuickBattleHint", mount, Vector3.zero);
                Ngui.Panel(hintRoot, depthBase);

                float scale = Mathf.Clamp(Mathf.Min(Wd / 1920f, Hd / 1080f), 0.65f, 1.05f);
                int w = MakeEven(Mathf.Max(200, Mathf.RoundToInt(EstimateTextWidth(text, 16)) + 32));
                int h = 30;
                Vector3 pos = new Vector3(-Wd * 0.5f + (w * 0.5f + 22f) * scale, Hd * 0.5f - 28f * scale, 0f);

                GameObject box = Ngui.Node("Pill", hintRoot.transform, pos);
                box.transform.localScale = new Vector3(scale, scale, 1f);
                UiKit.RoundSolid(box.transform, "Bg", Vector3.zero, w, h, 12, new Color(0.025f, 0.055f, 0.072f, 0.78f), 1);
                UiKit.RoundFrame(box.transform, "Bd", Vector3.zero, w, h, 12, 1,
                    Config.KeyConflict ? LoseOuterBd : new Color(0.16f, 0.54f, 0.58f, 0.75f), 2);
                object lbl = Ngui.Label(Ngui.Node("Lbl", box.transform, Vector3.zero),
                    font, text, 16, Config.KeyConflict ? new Color(1f, 0.78f, 0.68f) : MistText, 3, "Center", "Center", false, 0);
                Ngui.Set(lbl, "mEncoding", false);
                ApplyCrispShadow(lbl);

                SetLayerRecursive(hintRoot, layer);
                hintSig = sig;
            }
            finally
            {
                Ngui.DepthOffset = prevOff;
            }
        }

        // ---------------------------------------------------------------- 构建确认浮窗

        static void BuildModal(bool isWin, BattleSnapshot snap)
        {
            if (root != null) UnityEngine.Object.Destroy(root);
            root = null;

            Transform mount; Camera cam; int layer;
            if (!FindBattleMount(out mount, out cam, out layer))
            {
                Log.Line("ConfirmUI: battle UI mount (UI_NGUI/Camera) not found");
                Close();
                return;
            }

            uiFont = ResolveFont(mount);
            if (uiFont == null)
            {
                Log.Line("ConfirmUI: UIFont not found");
                Close();
                return;
            }

            if (style == null)
            {
                style = new WidgetStyle();
                style.Trigger = DetectColliderTrigger(mount);
            }

            MeasureDesignSpace(mount, cam);
            builtW = Wd; builtH = Hd;

            int depthBase = ComputeBattleDepthBase(mount);
            int prevOff = Ngui.DepthOffset;
            Ngui.DepthOffset = depthBase;
            try
            {
                BuildTree(mount, depthBase, isWin, snap);
                SetLayerRecursive(root, layer);
            }
            finally
            {
                Ngui.DepthOffset = prevOff;
            }
        }

        static void BuildTree(Transform mount, int depthBase, bool isWin, BattleSnapshot snap)
        {
            root = Ngui.Node("cFormQuickBattleConfirm", mount, Vector3.zero);
            Ngui.Panel(root, depthBase);

            // 全屏暗墨遮罩（拦截底层六角格射线；点击空白即取消）
            GameObject scrim = Ngui.Node("Scrim", root.transform, Vector3.zero);
            UiKit.Solid(scrim, ScrimCol, (int)Wd + 60, (int)Hd + 60, 0);
            Ngui.Box(scrim, Wd + 60f, Hd + 60f, style != null && style.Trigger);
            Ngui.Click(scrim, delegate
            {
                if (Time.frameCount > openFrame) Close();
            });

            // 居中浮窗容器（等比缩放适配全部宽高比）
            float scale = Mathf.Clamp(Mathf.Min(Wd / 1920f, Hd / 1080f), 0.65f, 1.05f);
            GameObject modal = Ngui.Node("ModalBox", root.transform, Vector3.zero);
            modal.transform.localScale = new Vector3(scale, scale, 1f);

            // 外阴影 + 主体圆角底板 + 吞点击碰撞体
            UiKit.RoundSolid(modal.transform, "DropShadow", new Vector3(0f, -4f, 0f), ModalW + 18, ModalH + 18, 20, ShadowHalo, 1);
            RoundRef bodyRef = UiKit.RoundSolid(modal.transform, "Body", Vector3.zero, ModalW, ModalH, 16, ModalBg, 2);
            Ngui.Box(bodyRef.Root, ModalW, ModalH, style != null && style.Trigger);
            Ngui.Click(bodyRef.Root, delegate { });

            Color headBg = isWin ? WinHeadBg : LoseHeadBg;
            Color outerBd = isWin ? WinOuterBd : LoseOuterBd;
            Color innerBd = isWin ? WinInnerBd : LoseInnerBd;
            Color sealBg = isWin ? WinSealBg : LoseSealBg;
            Color sealBd = isWin ? WinSealBd : LoseSealBd;

            float topY = ModalH * 0.5f;
            float botY = -ModalH * 0.5f;

            // 顶栏色带 + 双层圆角边框 + 分隔细线
            UiKit.RoundSolid(modal.transform, "HeaderBand", new Vector3(0f, topY - 40f, 0f), ModalW - 10, 74, 12, headBg, 3);
            UiKit.RoundFrame(modal.transform, "OuterFrame", Vector3.zero, ModalW, ModalH, 16, 2, outerBd, 4);
            UiKit.RoundFrame(modal.transform, "InnerFrame", Vector3.zero, ModalW - 8, ModalH - 8, 12, 1, innerBd, 4);
            UiKit.Solid(Ngui.Node("HeaderLine", modal.transform, new Vector3(0f, topY - 78f, 0f)),
                new Color(outerBd.r, outerBd.g, outerBd.b, 0.42f), ModalW - 36, 2, 5);

            // 顶栏：左方圆角印章（「胜」/「败」）+ 28px 醒目标题 + 右方当前快捷键标牌
            float headY = topY - 39f;
            float leftX = -ModalW * 0.5f + 26f;
            float rightX = ModalW * 0.5f - 26f;

            UiKit.RoundSolid(modal.transform, "SealBg", new Vector3(leftX + 22f, headY, 0f), 44, 44, 12, sealBg, 5);
            UiKit.RoundFrame(modal.transform, "SealBd", new Vector3(leftX + 22f, headY, 0f), 44, 44, 12, 2, sealBd, 6);
            object sealLbl = Ngui.Label(Ngui.Node("SealLbl", modal.transform, new Vector3(leftX + 22f, headY, 0f)),
                uiFont, isWin ? "胜" : "败", 24, isWin ? Gold : new Color(1.0f, 0.88f, 0.78f), 7, "Center", "Center", false, 0);
            ApplyCrispShadow(sealLbl);

            string titleText = isWin ? "确认直接战胜？" : "确认直接战败？";
            Color titleCol = isWin ? Gold : new Color(1.0f, 0.84f, 0.76f, 1f);
            object titleLbl = Ngui.Label(Ngui.Node("Title", modal.transform, new Vector3(leftX + 58f, headY, 0f)),
                uiFont, titleText, 28, titleCol, 7, "Left", "Left", false, 0);
            ApplyTitleShadow(titleLbl, isWin);

            string keyTag = Config.KeyName(isWin ? Config.WinKey : Config.LoseKey);
            int keyW = MakeEven(Mathf.Max(56, Mathf.RoundToInt(EstimateTextWidth(keyTag, 16)) + 24));
            UiKit.RoundSolid(modal.transform, "KeyBg", new Vector3(rightX - keyW * 0.5f, headY, 0f), keyW, 28, 12,
                new Color(0.02f, 0.05f, 0.07f, 0.86f), 5);
            UiKit.RoundFrame(modal.transform, "KeyBd", new Vector3(rightX - keyW * 0.5f, headY, 0f), keyW, 28, 12, 1,
                new Color(outerBd.r, outerBd.g, outerBd.b, 0.76f), 6);
            Ngui.Label(Ngui.Node("KeyLbl", modal.transform, new Vector3(rightX - keyW * 0.5f, headY, 0f)),
                uiFont, keyTag, 16, MistText, 7, "Center", "Center", false, 0);

            // 中部状态卡片：回合数与双方存活人数
            float infoY = 38f;
            UiKit.RoundSolid(modal.transform, "InfoBg", new Vector3(0f, infoY, 0f), ModalW - 60, 46, 10, InfoCardBg, 4);
            UiKit.RoundFrame(modal.transform, "InfoBd", new Vector3(0f, infoY, 0f), ModalW - 60, 46, 10, 1,
                new Color(outerBd.r, outerBd.g, outerBd.b, 0.40f), 5);

            string infoText = "第 " + Math.Max(1, snap.Round) + " 回合    ·    我方存活 " + snap.AllyAlive + " 人    ·    敌方存活 " + snap.EnemyAlive + " 人";
            Ngui.Label(Ngui.Node("InfoLbl", modal.transform, new Vector3(0f, infoY, 0f)),
                uiFont, infoText, 19, Ivory, 6, "Center", "Center", false, 0);

            // 说明正文（清晰告知结算后果）
            string desc = isWin
                ? "将按原版胜利流程立即结束本场战斗，正常触发战后剧情、奖励与场景返回。"
                : "将按原版战败流程立即结束本场战斗（部分关键剧情战可能触发败北分支或结束游戏）。";
            Ngui.Label(Ngui.Node("DescLbl", modal.transform, new Vector3(0f, -24f, 0f)),
                uiFont, desc, 19, isWin ? MistText : new Color(1.0f, 0.84f, 0.78f, 0.96f), 6,
                "Center", "Center", true, ModalW - 84);

            // 底部操作按钮行
            float btnY = botY + 48f;
            UiKit.GhostButton(modal.transform, "BtnCancel", new Vector3(-118f, btnY, 0f), 192, 46,
                "取消  ESC", 20, TealBright, Ivory, delegate { Close(); }, uiFont, style);

            if (isWin)
            {
                UiKit.GreenButton(modal.transform, "BtnConfirm", new Vector3(110f, btnY, 0f), 220, 46,
                    "确认战胜  Enter", 20, delegate { ConfirmNow(); }, uiFont, style);
            }
            else
            {
                BuildDangerButton(modal.transform, "BtnConfirm", new Vector3(110f, btnY, 0f), 220, 46,
                    "确认战败  Enter", 20, delegate { ConfirmNow(); });
            }
        }

        static void BuildDangerButton(Transform parent, string name, Vector3 pos, int w, int h,
            string text, int fontSize, Action<GameObject> click)
        {
            GameObject go = Ngui.Node(name, parent, pos);
            RoundRef bgRef = UiKit.RoundSolid(go.transform, "Bg", Vector3.zero, w, h, 10, LoseBtnBg, 5);
            RoundRef bdRef = UiKit.RoundFrame(go.transform, "Frame", Vector3.zero, w, h, 10, 2, LoseBtnBd, 6);
            object lbl = Ngui.Label(Ngui.Node(name + "Lbl", go.transform, Vector3.zero),
                uiFont, text, fontSize, Color.white, 7, "Center", "Center", false, 0);
            ApplyCrispShadow(lbl);
            Ngui.Box(go, w, h, style != null && style.Trigger);
            Ngui.Click(go, click);
            UiKit.AddRoundHover(go, bgRef, LoseBtnBg, LoseBtnHov, bdRef, LoseBtnBd, LoseBtnBdHov);
        }

        // ---------------------------------------------------------------- 战斗 UI 挂载与度量辅助

        public static bool FindBattleMount(out Transform mount, out Camera cam, out int layer)
        {
            mount = null;
            cam = null;
            layer = 0;

            Component ui = BattleEngine.GetLiveUINGUI();
            if (ui == null || !ui.gameObject.activeInHierarchy) return false;

            cam = Ngui.Get(ui, "uiCam") as Camera;
            if (cam == null) cam = ui.GetComponentInChildren<Camera>();
            if (cam == null) return false;

            mount = cam.transform;
            Transform panel = cam.transform.Find("Panel");
            layer = panel != null ? panel.gameObject.layer : ui.gameObject.layer;
            return true;
        }

        static void MeasureDesignSpace(Transform mount, Camera cam)
        {
            Wd = 1920f; Hd = 1080f;
            try
            {
                if (cam != null && cam.orthographic && mount != null && mount.lossyScale.x > 1e-6f)
                {
                    float ppu = cam.pixelHeight / (2f * cam.orthographicSize);
                    float dpp = 1f / (ppu * mount.lossyScale.x);
                    Wd = cam.pixelWidth * dpp;
                    Hd = cam.pixelHeight * dpp;
                }
            }
            catch { }
            if (Wd < 800f) Wd = 800f;
            if (Hd < 600f) Hd = 600f;
        }

        static int ComputeBattleDepthBase(Transform mount)
        {
            int maxDepth = 120;
            try
            {
                Type pt = Ngui.T("UIPanel");
                if (pt != null && mount != null)
                {
                    Component[] panels = mount.GetComponentsInChildren(pt, true);
                    for (int i = 0; i < panels.Length; i++)
                    {
                        if (panels[i] == null) continue;
                        object d = Ngui.Get(panels[i], "mDepth");
                        if (d is int && (int)d > maxDepth) maxDepth = (int)d;
                    }
                }
            }
            catch { }
            return maxDepth + 30;
        }

        static object ResolveFont(Transform mount)
        {
            object f = Ngui.FindUIFont("ChnieseFont");
            if (f != null) return f;
            try
            {
                Type lt = Ngui.T("UILabel");
                if (lt != null && mount != null)
                {
                    Component[] labels = mount.GetComponentsInChildren(lt, true);
                    for (int i = 0; i < labels.Length; i++)
                    {
                        object mf = Ngui.Get(labels[i], "mFont");
                        if (mf != null) return mf;
                    }
                }
            }
            catch { }
            return null;
        }

        static bool DetectColliderTrigger(Transform mount)
        {
            try
            {
                BoxCollider[] cols = mount.GetComponentsInChildren<BoxCollider>(true);
                if (cols != null && cols.Length > 0) return cols[0].isTrigger;
            }
            catch { }
            return true;
        }

        static void ApplyTitleShadow(object lbl, bool isWin)
        {
            if (lbl == null) return;
            Type lt = Ngui.T("UILabel");
            if (lt != null)
            {
                Type ef = lt.GetNestedType("Effect");
                if (ef != null) { try { Ngui.Set(lbl, "mEffectStyle", Enum.Parse(ef, "Shadow")); } catch { } }
            }
            Ngui.Set(lbl, "mEffectColor", new Color(0f, 0f, 0f, 0.96f));
            Ngui.Set(lbl, "mEffectDistance", new Vector2(2f, 2f));
            Ngui.Set(lbl, "mApplyGradient", true);
            Ngui.Set(lbl, "mGradientTop", Color.white);
            Ngui.Set(lbl, "mGradientBottom", isWin
                ? new Color(0.92f, 0.82f, 0.52f, 1f)
                : new Color(0.98f, 0.72f, 0.62f, 1f));
            Ngui.MarkChanged(lbl);
        }

        static void ApplyCrispShadow(object lbl)
        {
            if (lbl == null) return;
            Type lt = Ngui.T("UILabel");
            if (lt != null)
            {
                Type ef = lt.GetNestedType("Effect");
                if (ef != null) { try { Ngui.Set(lbl, "mEffectStyle", Enum.Parse(ef, "Shadow")); } catch { } }
            }
            Ngui.Set(lbl, "mEffectColor", new Color(0f, 0f, 0f, 0.96f));
            Ngui.Set(lbl, "mEffectDistance", new Vector2(1.5f, 1.5f));
            Ngui.MarkChanged(lbl);
        }

        static void SetLayerRecursive(GameObject go, int layer)
        {
            if (go == null) return;
            go.layer = layer;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
                SetLayerRecursive(t.GetChild(i).gameObject, layer);
        }

        static float EstimateTextWidth(string s, int fontSize)
        {
            if (string.IsNullOrEmpty(s)) return 0f;
            float w = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch <= 0x7F) w += fontSize * 0.56f;
                else if (ch == '·' || ch == '（' || ch == '）') w += fontSize * 0.72f;
                else w += fontSize * 1.02f;
            }
            return w;
        }

        static int MakeEven(int v)
        {
            return (v & 1) != 0 ? v + 1 : v;
        }
    }
}
