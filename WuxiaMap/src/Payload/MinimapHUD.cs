// MinimapHUD.cs - 常驻左上角（可配）圆润水墨青玉迷你小地图 HUD。
//
// 特性：
//   * 自动避让右上角原版玉雕时辰表（UITime）与左上角 PerfBoost F10 性能角标；
//   * 实时跟随主角 + 朝向金箭头 + 6 大类标点池零 GC 刷新 + 超界目标边缘方向提示；
//   * 悬停滚轮或点 −/+ 按钮独立缩放（1.0x~3.5x），左键单击主体即刻展开 M 键完整地图；
//   * 剧情电影/对话/小游戏/战斗/读条/模态界面打开时自动隐身，停用当帧零残留。
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using WuxiaMod;

namespace WuxiaMap
{
    public static class MinimapHUD
    {
        public static bool IsVisible { get { return root != null && root.activeInHierarchy; } }

        const int PanelDepth = 420;
        const int ViewportDepth = 422;
        const int HeaderH = 30;
        const int FooterH = 30;
        const int FramePad = 8;
        const int MarkerPoolSize = 76;

        static GameObject root;
        static Transform mountedParent;
        static GameObject frameNode;
        static object titleLbl;
        static object orientLbl;
        static object zoomLbl;
        static object hintLbl;
        static int lastHotkeyRev = -1;
        static object mapTexWidget;
        static GameObject playerArrowGo;
        static GameObject waypointGo;
        static GameObject edgeArrowGo;

        static readonly List<GameObject> poolNodes = new List<GameObject>();
        static readonly List<object> poolTex = new List<object>();
        static readonly List<Texture> poolLastTex = new List<Texture>();
        static readonly List<int> poolLastSize = new List<int>();
        static readonly List<bool> poolLastOpen = new List<bool>();

        static object uiFont;
        static WidgetStyle style;
        static float Wd = 1920f, Hd = 1080f;
        static float builtW, builtH;
        static string builtPos = "";
        static int builtSize;
        static bool builtPerfAvoid;
        static float nextUpdate;
        static int uiLayer;

        // Throttled layout & dirty-check caches (avoid 20Hz NGUI panel geometry rebuilds)
        static int lastScreenW, lastScreenH;
        static float nextLayoutCheck;
        static bool cachedPerfActive;
        static string lastTitleStr = "", lastOrientStr = "", lastZoomStr = "";
        static Rect lastUvRect = new Rect(-1f, -1f, -1f, -1f);
        static Texture lastMapTexRef;
        static readonly Vector3[] poolLastPos = new Vector3[MarkerPoolSize];
        static Vector3 lastArrowPos = new Vector3(1e6f, 1e6f, 0f);
        static float lastArrowRotZ = -9999f;
        static Vector3 lastWpPos = new Vector3(1e6f, 1e6f, 0f);
        static Vector3 lastEdgePos = new Vector3(1e6f, 1e6f, 0f);
        static float lastEdgeRotZ = -9999f;

        // 水墨青玉金配色（与 ModManager / WuxiaCodex 一脉相承）
        static readonly Color FrameBg = new Color(0.018f, 0.044f, 0.058f, 0.88f);
        static readonly Color FrameBd = new Color(0.18f, 0.64f, 0.68f, 0.86f);
        static readonly Color InnerBd = new Color(0.88f, 0.78f, 0.48f, 0.48f);
        static readonly Color BarBg = new Color(0.014f, 0.034f, 0.046f, 0.92f);
        static readonly Color ColIvory = new Color(0.96f, 0.97f, 0.95f, 1f);
        static readonly Color ColGold = new Color(0.94f, 0.82f, 0.46f, 1f);
        static readonly Color ColMist = new Color(0.76f, 0.88f, 0.90f, 0.96f);

        public static void Tick()
        {
            SceneScanResult scan = SceneScanner.Current;
            bool shouldShow = Config.Enabled && Config.ShowMinimap && !FullMapUI.IsOpen &&
                              scan != null && MapCapture.HasValidMap &&
                              MapData.IsExplorationScene(scan.SceneName) &&
                              !MapData.IsBlockedForMinimap();

            if (!shouldShow)
            {
                if (root != null) Destroy();
                return;
            }

            Transform ur = Util.UiRootTransform();
            if (ur == null || !ur.gameObject.activeInHierarchy)
            {
                if (root != null) Destroy();
                return;
            }

            float now = Time.realtimeSinceStartup;
            if (root == null || Screen.width != lastScreenW || Screen.height != lastScreenH || now >= nextLayoutCheck)
            {
                lastScreenW = Screen.width;
                lastScreenH = Screen.height;
                nextLayoutCheck = now + 0.25f;
                MeasureDesignSpace(ur.gameObject);
                cachedPerfActive = IsPerfHudActive();
            }
            bool perfActive = cachedPerfActive;

            if (root == null || mountedParent != ur ||
                Mathf.Abs(Wd - builtW) > 2f || Mathf.Abs(Hd - builtH) > 2f ||
                builtPos != Config.MinimapPos || builtSize != Config.MinimapSize ||
                builtPerfAvoid != perfActive)
            {
                Build(ur, perfActive);
                if (root == null) return;
                RefreshVisuals(scan);
                return;
            }

            // 同步纹理切换（如改朝向或切图后重烘焙）
            if (mapTexWidget != null && MapCapture.MapTexture != null && !object.ReferenceEquals(lastMapTexRef, MapCapture.MapTexture))
            {
                lastMapTexRef = MapCapture.MapTexture;
                Ngui.SetTexture(mapTexWidget, MapCapture.MapTexture);
            }

            if (now < nextUpdate) return;
            nextUpdate = now + 0.033f; // 30Hz 顺滑跟随 + 脏检查零静态重构
            RefreshVisuals(scan);
        }

        static bool IsPerfHudActive()
        {
            GameObject p = Util.FindUiChild("PerfBoostHud");
            return p != null && p.activeInHierarchy;
        }

        static void MeasureDesignSpace(GameObject uiRoot)
        {
            Wd = 1920f; Hd = 1080f;
            try
            {
                Camera cam = uiRoot.GetComponentInChildren<Camera>();
                if (cam != null && cam.orthographic)
                {
                    float ppu = cam.pixelHeight / (2f * cam.orthographicSize);
                    float dpp = 1f / (ppu * uiRoot.transform.lossyScale.x);
                    Wd = cam.pixelWidth * dpp;
                    Hd = cam.pixelHeight * dpp;
                }
            }
            catch { }
            if (Wd < 1024f) Wd = 1024f;
            if (Hd < 640f) Hd = 640f;
        }

        static void EnsureFont(GameObject uiRoot)
        {
            uiLayer = uiRoot.layer;
            if (uiFont == null)
            {
                uiFont = Ngui.FindUIFont("Font_Default");
                if (uiFont == null) uiFont = Ngui.FindUIFont("ChnieseFont");
                if (uiFont == null)
                {
                    Type lt = Ngui.T("UILabel");
                    if (lt != null)
                    {
                        UnityEngine.Object[] all = Resources.FindObjectsOfTypeAll(lt);
                        for (int i = 0; i < all.Length; i++)
                        {
                            object f = Ngui.Get(all[i], "mFont");
                            if (f != null) { uiFont = f; break; }
                        }
                    }
                }
            }
            if (style == null)
            {
                style = new WidgetStyle();
                style.Font = uiFont;
                style.Trigger = true;
            }
        }

        static void Build(Transform host, bool perfAvoid)
        {
            Destroy();
            EnsureFont(host.root.gameObject);
            if (uiFont == null) return;

            mountedParent = host;
            builtW = Wd; builtH = Hd;
            builtPos = Config.MinimapPos;
            builtSize = Config.MinimapSize & ~1;
            if (builtSize < 200) builtSize = 200;
            builtPerfAvoid = perfAvoid;

            int viewS = builtSize;
            int outerW = (viewS + FramePad * 2) & ~1;
            int outerH = (viewS + HeaderH + FooterH + FramePad * 2) & ~1;

            float marginX = 16f;
            float marginTop = (builtPos == "左上" && perfAvoid) ? 62f : 16f;
            float marginBot = 16f;

            float cx, cy;
            if (builtPos == "右下")
            {
                cx = Wd * 0.5f - marginX - outerW * 0.5f;
                cy = -Hd * 0.5f + marginBot + outerH * 0.5f;
            }
            else if (builtPos == "左下")
            {
                cx = -Wd * 0.5f + marginX + outerW * 0.5f;
                cy = -Hd * 0.5f + marginBot + outerH * 0.5f;
            }
            else
            {
                cx = -Wd * 0.5f + marginX + outerW * 0.5f;
                cy = Hd * 0.5f - marginTop - outerH * 0.5f;
            }

            int prevOff = Ngui.DepthOffset;
            Ngui.DepthOffset = 0;
            try
            {
                // P1 / FpsOverlay 规范：UIPanel 根固定原点，子容器负责角标定位
                root = Ngui.Node("WuxiaMinimapHud", host, Vector3.zero);
                Ngui.Panel(root, PanelDepth);

                frameNode = Ngui.Node("Frame", root.transform, new Vector3(cx, cy, 0f));
                UiKit.RoundSolid(frameNode.transform, "Bg", Vector3.zero, outerW, outerH, 12, FrameBg, 2);
                UiKit.RoundFrame(frameNode.transform, "Bd", Vector3.zero, outerW, outerH, 12, 2, FrameBd, 4);

                // 顶栏（场景名 + 朝向微标）
                float topY = outerH * 0.5f - FramePad - HeaderH * 0.5f;
                UiKit.RoundSolid(frameNode.transform, "TopBg", new Vector3(0f, topY, 0f), viewS, HeaderH - 2, 6, BarBg, 5);

                GameObject titleGo = Ngui.Node("Title", frameNode.transform, new Vector3(-viewS * 0.5f + 8f, topY, 0f));
                titleLbl = Ngui.Label(titleGo, uiFont, "江湖舆图", 16, ColIvory, 8, "Left", "Left", false, 0);
                SetupCrispLabel(titleLbl);

                GameObject oriGo = Ngui.Node("Orient", frameNode.transform, new Vector3(viewS * 0.5f - 8f, topY, 0f));
                orientLbl = Ngui.Label(oriGo, uiFont, Config.OrientScreen ? "屏" : "北", 16, ColGold, 8, "Right", "Right", false, 0);
                SetupCrispLabel(orientLbl);

                // 地图视口（独立裁剪子 UIPanel，绝不溢框）
                float viewCy = (FooterH - HeaderH) * 0.5f;
                GameObject vp = Ngui.Node("Viewport", frameNode.transform, new Vector3(0f, viewCy, 0f));
                object vpPanel = Ngui.Panel(vp, ViewportDepth);
                ApplyClipPanel(vpPanel, viewS, viewS);

                // 底图 UITexture
                GameObject mapGo = Ngui.Node("BaseMap", vp.transform, Vector3.zero);
                mapTexWidget = Ngui.Texture(mapGo, MapCapture.MapTexture, viewS, viewS, 2);
                Ngui.Box(vp, viewS, viewS, true);
                Ngui.Click(vp, delegate { FullMapUI.Open(); });
                Ngui.Scroll(vp, delegate(GameObject g, float d)
                {
                    StepZoom(d > 0f ? 0.25f : -0.25f);
                });

                // 预分配标点对象池（零 GC 刷新）
                poolNodes.Clear();
                poolTex.Clear();
                poolLastTex.Clear();
                poolLastSize.Clear();
                poolLastOpen.Clear();
                Texture2D defTex = MapData.GetIcon("quest");
                for (int i = 0; i < MarkerPoolSize; i++)
                {
                    GameObject mk = Ngui.Node("M" + i, vp.transform, Vector3.zero);
                    object tw = Ngui.Texture(mk, defTex, 18, 18, 6);
                    mk.SetActive(false);
                    poolNodes.Add(mk);
                    poolTex.Add(tw);
                    poolLastTex.Add(defTex);
                    poolLastSize.Add(18);
                    poolLastOpen.Add(false);
                }
                lastTitleStr = "";
                lastOrientStr = "";
                lastZoomStr = "";
                lastUvRect = new Rect(-1f, -1f, -1f, -1f);
                lastMapTexRef = MapCapture.MapTexture;
                lastArrowPos = new Vector3(1e6f, 1e6f, 0f);
                lastArrowRotZ = -9999f;
                lastWpPos = new Vector3(1e6f, 1e6f, 0f);
                lastEdgePos = new Vector3(1e6f, 1e6f, 0f);
                lastEdgeRotZ = -9999f;
                for (int i = 0; i < MarkerPoolSize; i++) poolLastPos[i] = new Vector3(1e6f, 1e6f, 0f);

                // 导航目标点菱形标
                waypointGo = Ngui.Node("Waypoint", vp.transform, Vector3.zero);
                Ngui.Texture(waypointGo, MapData.GetIcon("waypoint"), 22, 22, 10);
                waypointGo.SetActive(false);

                // 超界导航目标边缘指向箭头
                edgeArrowGo = Ngui.Node("EdgeArrow", vp.transform, Vector3.zero);
                Ngui.Texture(edgeArrowGo, MapData.GetIcon("player"), 18, 18, 11);
                edgeArrowGo.SetActive(false);

                // 主角方向金箭头（置顶层）
                playerArrowGo = Ngui.Node("PlayerArrow", vp.transform, Vector3.zero);
                Ngui.Texture(playerArrowGo, MapData.GetIcon("player"), 24, 24, 14);

                // 视口金细内框（挂在父帧上，不随内容裁剪）
                UiKit.RoundFrame(frameNode.transform, "InnerBd", new Vector3(0f, viewCy, 0f), viewS + 2, viewS + 2, 6, 1, InnerBd, 20);

                // 底栏（M全图提示 + − 缩放倍率 +）
                float botY = -outerH * 0.5f + FramePad + FooterH * 0.5f;
                UiKit.RoundSolid(frameNode.transform, "BotBg", new Vector3(0f, botY, 0f), viewS, FooterH - 2, 6, BarBg, 5);

                GameObject hintGo = Ngui.Node("Hint", frameNode.transform, new Vector3(-viewS * 0.5f + 8f, botY, 0f));
                string keyStr = HotkeyClient.IsBound("wuxiamap.toggle") ? HotkeyClient.GetDisplay("wuxiamap.toggle") : "点图";
                hintLbl = Ngui.Label(hintGo, uiFont, keyStr + " 全图", 16, ColGold, 8, "Left", "Left", false, 0);
                SetupCrispLabel(hintLbl);
                lastHotkeyRev = HotkeyClient.GetRevision();

                float rightX = viewS * 0.5f;
                BuildMiniBtn(frameNode.transform, "BtnPlus", new Vector3(rightX - 16f, botY, 0f), "+", delegate { StepZoom(0.25f); });
                GameObject zGo = Ngui.Node("ZoomVal", frameNode.transform, new Vector3(rightX - 54f, botY, 0f));
                zoomLbl = Ngui.Label(zGo, uiFont, "1.6x", 16, ColMist, 8, "Center", "Center", false, 0);
                SetupCrispLabel(zoomLbl);
                BuildMiniBtn(frameNode.transform, "BtnMinus", new Vector3(rightX - 92f, botY, 0f), "−", delegate { StepZoom(-0.25f); });

                SetLayerRecursive(root, uiLayer);
            }
            finally
            {
                Ngui.DepthOffset = prevOff;
            }
        }

        static void BuildMiniBtn(Transform parent, string name, Vector3 pos, string txt, Action onClick)
        {
            GameObject go = Ngui.Node(name, parent, pos);
            Color nBg = new Color(0.06f, 0.16f, 0.20f, 0.88f);
            Color hBg = new Color(0.14f, 0.36f, 0.42f, 0.96f);
            Color nBd = new Color(0.18f, 0.62f, 0.66f, 0.80f);
            Color hBd = new Color(0.88f, 0.78f, 0.48f, 1.00f);
            RoundRef bg = UiKit.RoundSolid(go.transform, "Bg", Vector3.zero, 26, 24, 6, nBg, 7);
            RoundRef bd = UiKit.RoundFrame(go.transform, "Bd", Vector3.zero, 26, 24, 6, 1, nBd, 8);
            GameObject lg = Ngui.Node("Lbl", go.transform, Vector3.zero);
            object l = Ngui.Label(lg, uiFont, txt, 16, ColIvory, 9, "Center", "Center", false, 0);
            SetupCrispLabel(l);
            Ngui.Box(go, 28, 26, true);
            Ngui.Click(go, delegate { if (onClick != null) onClick(); });
            UiKit.AddRoundHover(go, bg, nBg, hBg, bd, nBd, hBd);
        }

        static void ApplyClipPanel(object panel, int w, int h)
        {
            if (panel == null) return;
            Type pt = Ngui.T("UIPanel");
            if (pt != null)
            {
                System.Reflection.FieldInfo mf = pt.GetField("mClipping",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                Type cl = mf != null ? mf.FieldType : pt.GetNestedType("Clipping");
                if (cl != null)
                {
                    object soft = Enum.Parse(cl, "SoftClip");
                    System.Reflection.PropertyInfo cp = pt.GetProperty("clipping",
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    if (cp != null && cp.CanWrite) { try { cp.SetValue(panel, soft, null); } catch { } }
                    if (mf != null) mf.SetValue(panel, soft);
                }
            }
            Ngui.Set(panel, "mClipRange", new Vector4(0f, 0f, w, h));
            Ngui.Set(panel, "mClipSoftness", new Vector2(4f, 4f));
        }

        static void SetupCrispLabel(object lbl)
        {
            if (lbl == null) return;
            Ngui.Set(lbl, "mEncoding", false);
            Type lt = Ngui.T("UILabel");
            if (lt != null)
            {
                Type ef = lt.GetNestedType("Effect");
                if (ef != null) { try { Ngui.Set(lbl, "mEffectStyle", Enum.Parse(ef, "Shadow")); } catch { } }
            }
            Ngui.Set(lbl, "mEffectColor", new Color(0f, 0f, 0f, 0.92f));
            Ngui.Set(lbl, "mEffectDistance", new Vector2(1.5f, 1.5f));
            Ngui.MarkChanged(lbl);
        }

        public static void StepZoom(float delta)
        {
            Config.SaveMinimapZoom(Config.MinimapZoom + delta);
            if (SceneScanner.Current != null && IsVisible)
                RefreshVisuals(SceneScanner.Current);
        }

        static void RefreshVisuals(SceneScanResult scan)
        {
            if (root == null || mapTexWidget == null || !MapCapture.HasValidMap) return;

            string title = scan.MapTitle;
            if (scan.PlayerInside) title += " [室内]";
            if (titleLbl != null && !string.Equals(title, lastTitleStr, StringComparison.Ordinal))
            {
                lastTitleStr = title;
                Ngui.SetText(titleLbl, title);
            }
            string oriStr = Config.OrientScreen ? "屏" : "北";
            if (orientLbl != null && !string.Equals(oriStr, lastOrientStr, StringComparison.Ordinal))
            {
                lastOrientStr = oriStr;
                Ngui.SetText(orientLbl, oriStr);
            }
            string zStr = Config.MinimapZoom.ToString("F1", CultureInfo.InvariantCulture) + "x";
            if (zoomLbl != null && !string.Equals(zStr, lastZoomStr, StringComparison.Ordinal))
            {
                lastZoomStr = zStr;
                Ngui.SetText(zoomLbl, zStr);
            }
            int hkRev = HotkeyClient.GetRevision();
            if (hintLbl != null && hkRev != lastHotkeyRev)
            {
                lastHotkeyRev = hkRev;
                string ks = HotkeyClient.IsBound("wuxiamap.toggle") ? HotkeyClient.GetDisplay("wuxiamap.toggle") : "点图";
                Ngui.SetText(hintLbl, ks + " 全图");
            }

            // 计算主角 UV 与当前视口 UV 窗口（边界钳制，确保小地图永远满画幅无黑边）
            Vector2 pUv = MapCapture.WorldToUv(scan.PlayerDisplayPos);
            float zoom = Mathf.Clamp(Config.MinimapZoom, 1.0f, 3.5f);
            float span = 1f / zoom;
            float u0 = Mathf.Clamp(pUv.x - span * 0.5f, 0f, Mathf.Max(0f, 1f - span));
            float v0 = Mathf.Clamp(pUv.y - span * 0.5f, 0f, Mathf.Max(0f, 1f - span));

            if (Mathf.Abs(u0 - lastUvRect.x) > 1e-4f || Mathf.Abs(v0 - lastUvRect.y) > 1e-4f || Mathf.Abs(span - lastUvRect.width) > 1e-4f)
            {
                lastUvRect = new Rect(u0, v0, span, span);
                Ngui.Set(mapTexWidget, "mRect", lastUvRect);
                Ngui.MarkChanged(mapTexWidget);
            }

            float viewS = builtSize;
            float halfV = viewS * 0.5f;

            // 更新主角箭头位置与朝向（仅超阈值才写 Transform，避免静止时触发 NGUI UIPanel 每帧重构 DrawCall）
            if (playerArrowGo != null)
            {
                float px = Mathf.Clamp(((pUv.x - u0) / span - 0.5f) * viewS, -halfV + 10f, halfV - 10f);
                float py = Mathf.Clamp(((pUv.y - v0) / span - 0.5f) * viewS, -halfV + 10f, halfV - 10f);
                Vector3 ap = new Vector3(px, py, 0f);
                if ((ap - lastArrowPos).sqrMagnitude > 0.04f)
                {
                    lastArrowPos = ap;
                    playerArrowGo.transform.localPosition = ap;
                }
                float rotZ = MapCapture.WorldYawToUiAngleDeg(scan.PlayerYawDeg);
                if (Mathf.Abs(Mathf.DeltaAngle(lastArrowRotZ, rotZ)) > 0.35f)
                {
                    lastArrowRotZ = rotZ;
                    playerArrowGo.transform.localEulerAngles = new Vector3(0f, 0f, rotZ);
                }
            }

            // 更新标点池（优先显示：任务 NPC、未开宝箱、小游戏、商店、场景出口与传送）
            int used = 0;
            for (int i = 0; i < scan.Markers.Count && used < poolNodes.Count; i++)
            {
                MapMarker m = scan.Markers[i];
                if (!ShouldShowOnMinimap(m)) continue;

                Vector2 uv = MapCapture.WorldToUv(m.WorldPos);
                if (uv.x < u0 - 0.04f || uv.x > u0 + span + 0.04f ||
                    uv.y < v0 - 0.04f || uv.y > v0 + span + 0.04f)
                    continue;

                float mx = ((uv.x - u0) / span - 0.5f) * viewS;
                float my = ((uv.y - v0) / span - 0.5f) * viewS;

                int slot = used;
                GameObject go = poolNodes[slot];
                object tw = poolTex[slot];
                used++;

                string ikey = IconKeyFor(m);
                Texture2D itex = MapData.GetIcon(ikey);
                int sz = IconSizeOnMinimap(m);
                if (!object.ReferenceEquals(itex, poolLastTex[slot]) || sz != poolLastSize[slot] || m.IsOpened != poolLastOpen[slot])
                {
                    Ngui.SetTexture(tw, itex);
                    Ngui.Set(tw, "mWidth", sz);
                    Ngui.Set(tw, "mHeight", sz);
                    Ngui.SetColor(tw, m.IsOpened ? new Color(1f, 1f, 1f, 0.55f) : Color.white);
                    Ngui.MarkChanged(tw);
                    poolLastTex[slot] = itex;
                    poolLastSize[slot] = sz;
                    poolLastOpen[slot] = m.IsOpened;
                }

                Vector3 mp = new Vector3(mx, my, 0f);
                if ((mp - poolLastPos[slot]).sqrMagnitude > 0.09f)
                {
                    poolLastPos[slot] = mp;
                    go.transform.localPosition = mp;
                }
                if (!go.activeSelf) go.SetActive(true);
            }
            for (int i = used; i < poolNodes.Count; i++)
                if (poolNodes[i].activeSelf) poolNodes[i].SetActive(false);

            // 更新导航点 / 超界边缘指南针箭头
            if (MapCapture.HasWaypoint)
            {
                Vector2 wUv = MapCapture.WorldToUv(MapCapture.WaypointWorld);
                float wx = ((wUv.x - u0) / span - 0.5f) * viewS;
                float wy = ((wUv.y - v0) / span - 0.5f) * viewS;
                bool inFrame = Mathf.Abs(wx) <= halfV - 8f && Mathf.Abs(wy) <= halfV - 8f;

                if (waypointGo != null)
                {
                    if (waypointGo.activeSelf != inFrame) waypointGo.SetActive(inFrame);
                    if (inFrame)
                    {
                        Vector3 wp = new Vector3(wx, wy, 0f);
                        if ((wp - lastWpPos).sqrMagnitude > 0.04f)
                        {
                            lastWpPos = wp;
                            waypointGo.transform.localPosition = wp;
                        }
                    }
                }
                if (edgeArrowGo != null)
                {
                    if (edgeArrowGo.activeSelf != (!inFrame)) edgeArrowGo.SetActive(!inFrame);
                    if (!inFrame)
                    {
                        float maxAbs = Mathf.Max(Mathf.Abs(wx), Mathf.Abs(wy));
                        float scale = maxAbs > 0.01f ? ((halfV - 11f) / maxAbs) : 1f;
                        Vector3 ep = new Vector3(wx * scale, wy * scale, 0f);
                        if ((ep - lastEdgePos).sqrMagnitude > 0.04f)
                        {
                            lastEdgePos = ep;
                            edgeArrowGo.transform.localPosition = ep;
                        }
                        float ang = Mathf.Atan2(-wx, wy) * Mathf.Rad2Deg;
                        if (Mathf.Abs(Mathf.DeltaAngle(lastEdgeRotZ, ang)) > 0.35f)
                        {
                            lastEdgeRotZ = ang;
                            edgeArrowGo.transform.localEulerAngles = new Vector3(0f, 0f, ang);
                        }
                    }
                }
            }
            else
            {
                if (waypointGo != null && waypointGo.activeSelf) waypointGo.SetActive(false);
                if (edgeArrowGo != null && edgeArrowGo.activeSelf) edgeArrowGo.SetActive(false);
            }
        }

        static bool ShouldShowOnMinimap(MapMarker m)
        {
            if (m.Kind == MarkerKind.NormalNpc || m.Kind == MarkerKind.Landmark) return false;
            if (m.Kind == MarkerKind.Chest && m.IsOpened) return false;
            if (m.Kind == MarkerKind.Shortcut && m.SubKind == "door") return false;
            return true;
        }

        static string IconKeyFor(MapMarker m)
        {
            switch (m.Kind)
            {
                case MarkerKind.QuestNpc: return m.Priority == 1 ? "quest_hi" : "quest";
                case MarkerKind.Store: return "store";
                case MarkerKind.SmallGame: return "game_" + m.SubKind;
                case MarkerKind.Chest:
                    if (m.IsOpened) return "chest_open";
                    if (m.MoralWarn) return "chest_warn";
                    return m.IsHighValue ? "chest_high" : "chest";
                case MarkerKind.Shortcut:
                    if (m.SubKind == "warp" || m.SubKind == "door" || m.SubKind == "jump") return m.SubKind;
                    return "exit";
                default: return "npc_normal";
            }
        }

        static int IconSizeOnMinimap(MapMarker m)
        {
            if (m.Kind == MarkerKind.Shortcut && m.SubKind == "exit") return 20;
            if (m.Kind == MarkerKind.QuestNpc && m.Priority == 1) return 20;
            if (m.Kind == MarkerKind.Chest && m.IsHighValue) return 18;
            return 16;
        }

        static void SetLayerRecursive(GameObject go, int layer)
        {
            if (go == null) return;
            go.layer = layer;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++) SetLayerRecursive(t.GetChild(i).gameObject, layer);
        }

        public static void Destroy()
        {
            if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); }
            root = null;
            mountedParent = null;
            frameNode = null;
            titleLbl = null;
            orientLbl = null;
            zoomLbl = null;
            mapTexWidget = null;
            playerArrowGo = null;
            waypointGo = null;
            edgeArrowGo = null;
            poolNodes.Clear();
            poolTex.Clear();
            poolLastTex.Clear();
            poolLastSize.Clear();
            poolLastOpen.Clear();
            lastMapTexRef = null;
            lastTitleStr = "";
            lastOrientStr = "";
            lastZoomStr = "";
            lastUvRect = new Rect(-1f, -1f, -1f, -1f);
            Ngui.CleanHandlers();
        }
    }
}
