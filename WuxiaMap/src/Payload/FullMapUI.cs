// FullMapUI.cs - 快捷键 M / 点击小地图唤出的满屏水墨「江湖舆图」完整场景地图。
//
// 严格遵循 Mods\Common\docs\ui-build-playbook.md：
//   * 满屏响应式水墨青玉布局（~73% 主舆图交互画布 + ~27% 可折叠图例筛选与场景索引边栏）；
//   * 全部文本字号严格 >= 16px，全部圆角尺寸偶数对齐，全部动态 UILabel 关闭 mEncoding；
//   * P17 世界暂停与 ESC 延迟一帧不穿透契约（cFormWuxiaMap + GameGlobal.m_bCFormOpen）；
//   * 以指针为中心滚轮无级缩放（0.8x~4.0x）、左键拖拽平移、左键设导航点、右键/按钮原生 NavMesh 自动寻路；
//   * 悬停与点击标点浮现水墨详情卡（含写实头像/任务攻略/宝箱奖励剧透可控/商店精选/小游戏工具实时检测）；
//   * 标点节点只建一次、缩放拖拽零重建零 GC；支持零硬依赖软跳转 WuxiaCodex 武林通鉴。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using WuxiaMod;

namespace WuxiaMap
{
    public static class FullMapUI
    {
        public static bool IsOpen { get; private set; }
        public static float CurrentZoom { get { return zoom; } }
        public static string FocusedMarkerId { get { return pinnedMarker != null ? pinnedMarker.Id : ""; } }

        const string FormName = "cFormWuxiaMap";
        const float MinZoom = 0.80f;
        const float MaxZoom = 4.00f;

        // 统一水墨青玉金调色板
        static readonly Color InkWash = new Color(0.015f, 0.036f, 0.048f, 0.62f);
        static readonly Color RibbonBg = new Color(0.022f, 0.062f, 0.082f, 0.88f);
        static readonly Color SideBg = new Color(0.016f, 0.044f, 0.060f, 0.82f);
        static readonly Color CanvasBg = new Color(0.018f, 0.042f, 0.054f, 1.00f);
        static readonly Color CardBg = new Color(0.028f, 0.072f, 0.096f, 0.90f);
        static readonly Color CardHover = new Color(0.068f, 0.180f, 0.220f, 0.96f);
        static readonly Color CardBd = new Color(0.14f, 0.50f, 0.56f, 0.78f);
        static readonly Color FilterOffBg = new Color(0.022f, 0.046f, 0.058f, 0.60f);
        static readonly Color FilterOffBd = new Color(0.16f, 0.28f, 0.32f, 0.55f);
        static readonly Color FilterOnBg = new Color(0.052f, 0.168f, 0.198f, 0.92f);
        static readonly Color FilterOnBd = new Color(0.24f, 0.76f, 0.78f, 0.95f);
        static readonly Color PillBg = new Color(0.014f, 0.036f, 0.048f, 0.84f);
        static readonly Color TooltipBg = new Color(0.018f, 0.050f, 0.068f, 0.96f);
        static readonly Color TooltipBd = new Color(0.88f, 0.78f, 0.48f, 0.95f);

        static readonly Color ColIvory = new Color(0.96f, 0.97f, 0.95f, 1f);
        static readonly Color ColGold = new Color(0.94f, 0.82f, 0.46f, 1f);
        static readonly Color ColCyan = new Color(0.46f, 0.92f, 0.90f, 1f);
        static readonly Color ColGreen = new Color(0.42f, 0.92f, 0.64f, 1f);
        static readonly Color ColRed = new Color(0.98f, 0.42f, 0.38f, 1f);
        static readonly Color ColMist = new Color(0.78f, 0.88f, 0.90f, 0.96f);
        static readonly Color ColMuted = new Color(0.56f, 0.68f, 0.72f, 0.90f);

        // 图层过滤状态（会话级记忆）
        static readonly bool[] showKind = new bool[] { true, true, true, true, true, true, false };
        static bool sidebarCollapsed;
        static int indexTab; // 0=全部, 1=任务, 2=宝箱, 3=商店, 4=小游戏, 5=通路, 6=地标

        // 画布缩放与平移状态
        static float zoom = 1.0f;
        static float panX, panY;
        static float baseSide = 680f;
        static float canvasW = 1280f, canvasH = 760f;
        static float canvasCenterX, canvasCenterY;
        static float dragAccum;
        static bool isDraggingCanvas;

        // 视口与重建缓存
        static float Wd = 1920f, Hd = 1080f;
        static float builtW, builtH;
        static int builtScreenW, builtScreenH;
        static int uiLayer;
        static int depthBase = 620;
        static object uiFont;
        static WidgetStyle style;

        // 根节点与动态引用
        static GameObject root;
        static GameObject canvasNode;
        static GameObject mapTexNode;
        static object mapTexWidget;
        static GameObject playerNode;
        static GameObject waypointNode;
        static GameObject focusPulseNode;
        static object zoomReadoutLbl;
        static object footerLeftLbl;

        // 标点可视化实例（只建一次，缩放拖拽原地更新）
        sealed class MarkerVis
        {
            public MapMarker Data;
            public GameObject Root;
            public GameObject LabelWrap;
            public GameObject LineGo;
            public object LineWidget;
        }
        static readonly List<MarkerVis> visList = new List<MarkerVis>();

        // 右侧目录滚动区
        static GameObject sideScrollArea;
        static GameObject sideScrollContent;
        static ScrollBarRef sideScrollBar;
        static float sideMaxScrollY;
        static GameObject sidebarHost;

        // 浮现详情卡（悬停 / 锁定）
        static GameObject tooltipRoot;
        static MapMarker hoveredMarker;
        static MapMarker pinnedMarker;
        static string toastText = "";
        static float toastExpire;

        // P17 状态
        static bool pendingEscClose;
        static float pulsePhase;

        // ---------------------------------------------------------------- 生命周期

        public static void Open()
        {
            SceneScanResult scan = SceneScanner.ScanCurrentScene();
            if (scan == null || !MapData.IsExplorationScene(scan.SceneName)) return;
            SceneScanner.RefreshChestsNow();
            if (!MapCapture.HasValidMap)
                MapCapture.CaptureCurrentScene(scan);
            if (!MapCapture.HasValidMap) return;

            // 先隐藏小地图，防止叠层
            MinimapHUD.Destroy();

            pendingEscClose = false;
            IsOpen = true;
            hoveredMarker = null;
            pinnedMarker = null;
            zoom = 1.0f;
            panX = 0f;
            panY = 0f;
            toastText = "";

            RebuildAll();
            RegisterForm(true);
            MapData.SetGlobalBool("m_bCFormOpen", true);
        }

        public static void Close()
        {
            bool was = IsOpen;
            IsOpen = false;
            pendingEscClose = false;
            hoveredMarker = null;
            pinnedMarker = null;

            DestroyUiOnly();

            RegisterForm(false);
            IList names = MapData.GetOpenFormNames();
            MapData.SetGlobalBool("m_bCFormOpen", names != null && names.Count > 0);
            if (was && Config.Verbose) Log.Line("fullmap close");
        }

        public static void OnConfigChanged(bool needRebake)
        {
            if (needRebake && SceneScanner.Current != null)
                MapCapture.CaptureCurrentScene(SceneScanner.Current);
            if (IsOpen) RebuildAll();
        }

        public static void OnLiveDataChanged()
        {
            if (IsOpen) RebuildAll();
        }

        static void DestroyUiOnly()
        {
            if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); }
            root = null;
            canvasNode = null;
            mapTexNode = null;
            mapTexWidget = null;
            playerNode = null;
            waypointNode = null;
            focusPulseNode = null;
            zoomReadoutLbl = null;
            footerLeftLbl = null;
            sideScrollArea = null;
            sideScrollContent = null;
            sideScrollBar = null;
            sidebarHost = null;
            tooltipRoot = null;
            visList.Clear();
            Ngui.CleanHandlers();
        }

        static void RegisterForm(bool add)
        {
            IList names = MapData.GetOpenFormNames();
            if (names == null) return;
            if (add) { if (!names.Contains(FormName)) names.Add(FormName); }
            else names.Remove(FormName);
        }

        // ---------------------------------------------------------------- 每帧驱动

        public static void Tick()
        {
            if (!IsOpen) return;

            if (pendingEscClose)
            {
                pendingEscClose = false;
                Close();
                return;
            }

            // F9 / F11 / 武林通鉴打开时让位关闭
            GameObject mgr = Util.FindUiChild("cFormModManager");
            if (mgr != null && mgr.activeInHierarchy) { Close(); return; }
            GameObject cdx = Util.FindUiChild("cFormWuxiaCodex");
            if (cdx != null && cdx.activeInHierarchy) { Close(); return; }
            if (HotkeyClient.IsUIOpen()) { Close(); return; }

            if (HotkeyClient.RawKeyDown(KeyCode.Escape))
            {
                if (pinnedMarker != null)
                {
                    pinnedMarker = null;
                    RebuildTooltip();
                }
                else
                {
                    pendingEscClose = true;
                }
                return;
            }

            // P17 自愈世界暂停与注册表
            if (!MapData.GetGlobalBool("m_bCFormOpen")) MapData.SetGlobalBool("m_bCFormOpen", true);
            IList names = MapData.GetOpenFormNames();
            if (names != null && !names.Contains(FormName)) names.Add(FormName);

            // 分辨率热适应
            Transform ur = Util.UiRootTransform();
            if (ur == null) { Close(); return; }
            MeasureDesignSpace(ur.gameObject);
            if (Mathf.Abs(Wd - builtW) > 1f || Mathf.Abs(Hd - builtH) > 1f ||
                Screen.width != builtScreenW || Screen.height != builtScreenH)
            {
                RebuildAll();
                return;
            }

            if (root == null) { Close(); return; }

            // 防纹理重烘竞态：若后台重烘焙了底图，实时同步 UITexture 引用（内含 ReferenceEquals 零开销早退）
            if (mapTexWidget != null && MapCapture.MapTexture != null)
                Ngui.SetTexture(mapTexWidget, MapCapture.MapTexture);

            // 右键快速自动寻路（鼠标位于地图画布内时生效）
            if (Config.ClickAutoWalk && Input.GetMouseButtonDown(1))
                TryRightClickAutoWalk();

            // 焦点脉冲环柔和呼吸动效
            pulsePhase += Time.unscaledDeltaTime * 3.6f;
            if (focusPulseNode != null && focusPulseNode.activeSelf)
            {
                float sc = 1.0f + 0.22f * Mathf.Sin(pulsePhase);
                focusPulseNode.transform.localScale = new Vector3(sc, sc, 1f);
            }

            // 同步滚动条与页脚提示
            if (sideScrollBar != null && sideScrollContent != null)
                sideScrollBar.Sync(sideScrollContent.transform.localPosition.y, sideMaxScrollY);

            if (toastText.Length > 0 && Time.realtimeSinceStartup > toastExpire)
            {
                toastText = "";
                UpdateFooterText();
            }
        }

        // ---------------------------------------------------------------- 公开交互控制（供按钮与 REPL 调用）

        public static void SetZoom(float targetZoom, bool anchorToMouse)
        {
            float nextZ = Mathf.Clamp(targetZoom, MinZoom, MaxZoom);
            if (Mathf.Abs(nextZ - zoom) < 0.001f) return;

            Vector2 mouseLocal;
            if (anchorToMouse && TryGetCanvasMouseLocal(out mouseLocal))
            {
                float oldSide = baseSide * zoom;
                float u = 0.5f + (mouseLocal.x - panX) / oldSide;
                float v = 0.5f + (mouseLocal.y - panY) / oldSide;
                zoom = nextZ;
                float newSide = baseSide * zoom;
                panX = mouseLocal.x - (u - 0.5f) * newSide;
                panY = mouseLocal.y - (v - 0.5f) * newSide;
            }
            else
            {
                float ratio = nextZ / zoom;
                zoom = nextZ;
                panX *= ratio;
                panY *= ratio;
            }

            ClampPan();
            UpdateCanvasTransforms();
            UpdateFooterText();
        }

        public static void FitAll()
        {
            zoom = 1.0f;
            panX = 0f;
            panY = 0f;
            UpdateCanvasTransforms();
            UpdateFooterText();
        }

        public static void CenterOnWorld(Vector3 worldPos, float minZoom)
        {
            if (zoom < minZoom) zoom = Mathf.Clamp(minZoom, MinZoom, MaxZoom);
            Vector2 uv = MapCapture.WorldToUv(worldPos);
            float side = baseSide * zoom;
            panX = -(uv.x - 0.5f) * side;
            panY = -(uv.y - 0.5f) * side;
            ClampPan();
            UpdateCanvasTransforms();
            UpdateFooterText();
        }

        public static bool FocusMarker(MapMarker m)
        {
            if (m == null || !IsOpen) return false;
            // 若该类别正被隐藏，自动开启以免聚焦到不可见标点
            int ki = (int)m.Kind;
            if (ki >= 0 && ki < showKind.Length && !showKind[ki])
            {
                showKind[ki] = true;
                RebuildSidebar();
            }
            if (m.Kind == MarkerKind.Chest && m.IsOpened && Config.HideOpenedChest)
            {
                Config.HideOpenedChest = false;
                RebuildSidebar();
            }

            pinnedMarker = m;
            hoveredMarker = null;
            CenterOnWorld(m.WorldPos, Mathf.Max(zoom, 1.85f));
            RebuildTooltip();
            return true;
        }

        public static bool FocusMarkerByQuery(string query)
        {
            SceneScanResult scan = SceneScanner.Current;
            if (scan == null || string.IsNullOrEmpty(query)) return false;
            int idx;
            if (int.TryParse(query, out idx) && idx >= 0 && idx < scan.Markers.Count)
                return FocusMarker(scan.Markers[idx]);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < scan.Markers.Count; i++)
                {
                    MapMarker m = scan.Markers[i];
                    if (pass == 0 && m.Kind == MarkerKind.NormalNpc) continue;
                    if (string.Equals(m.Id, query, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(m.BoxId, query, StringComparison.OrdinalIgnoreCase) ||
                        (m.Title != null && m.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0))
                        return FocusMarker(m);
                }
            }
            return false;
        }

        public static void SetFilter(MarkerKind kind, bool on)
        {
            int ki = (int)kind;
            if (ki < 0 || ki >= showKind.Length) return;
            showKind[ki] = on;
            if (IsOpen)
            {
                UpdateCanvasTransforms();
                RebuildSidebar();
            }
        }

        static void ShowToast(string msg)
        {
            toastText = msg ?? "";
            toastExpire = Time.realtimeSinceStartup + 3.5f;
            UpdateFooterText();
        }

        static void ClampPan()
        {
            float side = baseSide * zoom;
            float maxX = Mathf.Max(40f, side * 0.5f - canvasW * 0.25f);
            float maxY = Mathf.Max(40f, side * 0.5f - canvasH * 0.25f);
            panX = Mathf.Clamp(panX, -maxX, maxX);
            panY = Mathf.Clamp(panY, -maxY, maxY);
        }

        static bool TryGetCanvasMouseLocal(out Vector2 local)
        {
            local = Vector2.zero;
            if (canvasNode == null) return false;
            Transform ur = Util.UiRootTransform();
            Camera cam = ur != null ? ur.GetComponentInChildren<Camera>() : null;
            if (cam == null) return false;
            Vector3 wp = cam.ScreenToWorldPoint(Input.mousePosition);
            Vector3 lp = canvasNode.transform.InverseTransformPoint(wp);
            local = new Vector2(lp.x, lp.y);
            return Mathf.Abs(lp.x) <= canvasW * 0.5f && Mathf.Abs(lp.y) <= canvasH * 0.5f;
        }

        static void TryRightClickAutoWalk()
        {
            Vector2 local;
            if (!TryGetCanvasMouseLocal(out local)) return;
            float side = baseSide * zoom;
            float u = 0.5f + (local.x - panX) / side;
            float v = 0.5f + (local.y - panY) / side;
            if (u < 0f || u > 1f || v < 0f || v > 1f) return;

            HotkeyClient.ConsumeRightClickEsc();
            Vector3 world = MapCapture.UvToWorld(u, v);
            TriggerAutoWalk(world, "地图目标点");
        }

        static void TriggerAutoWalk(Vector3 targetWorld, string label)
        {
            MapCapture.SetWaypoint(targetWorld, label);
            string msg;
            if (MapData.StartAutoWalk(targetWorld, out msg))
            {
                Close();
            }
            else
            {
                ShowToast("寻路提示：" + msg);
                UpdateCanvasTransforms();
            }
        }

        // ---------------------------------------------------------------- 全屏水墨骨架构建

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

        static void ResolveFontAndStyle(GameObject uiRoot)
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

        static int MakeEven(int v) { return v & ~1; }

        static void RebuildAll()
        {
            DestroyUiOnly();
            SceneScanResult scan = SceneScanner.Current;
            if (scan == null || !MapCapture.HasValidMap) { Close(); return; }

            Transform ur = Util.UiRootTransform();
            if (ur == null) { Close(); return; }
            MeasureDesignSpace(ur.gameObject);
            ResolveFontAndStyle(ur.gameObject);
            if (uiFont == null) { Close(); return; }

            builtW = Wd; builtH = Hd;
            builtScreenW = Screen.width; builtScreenH = Screen.height;
            depthBase = Math.Max(620, Ngui.MaxPanelDepth() + 20);

            float topBandH = 64f;
            float ribbonH = 50f;
            float footH = 54f;
            float padX = 20f;
            float gap = 14f;

            int sideW = sidebarCollapsed ? 0 : MakeEven(Mathf.Clamp(Mathf.RoundToInt(Wd * 0.255f), 360, 480));
            int cW = MakeEven(Mathf.Max(560, Mathf.RoundToInt(Wd - padX * 2f - sideW - (sideW > 0 ? gap : 0f))));
            int cH = MakeEven(Mathf.Max(400, Mathf.RoundToInt(Hd - topBandH - ribbonH - footH - 22f)));

            canvasW = cW;
            canvasH = cH;
            baseSide = Mathf.Min(canvasW - 18f, canvasH - 18f);

            float bodyTopY = Hd * 0.5f - topBandH - ribbonH - 10f;
            canvasCenterY = bodyTopY - cH * 0.5f;
            canvasCenterX = -Wd * 0.5f + padX + cW * 0.5f;

            int prevOff = Ngui.DepthOffset;
            Ngui.DepthOffset = 0;
            try
            {
                root = Ngui.Node(FormName, ur, Vector3.zero);
                Ngui.Panel(root, depthBase);

                // 1. 全屏水墨背景 + 截断点击透传碰撞体
                BuildBackdrop(scan, topBandH, ribbonH, footH);

                // 2. 顶部工具条（统计摘要 + 缩放/定位/朝向/目录/武林通鉴按钮）
                float ribbonY = Hd * 0.5f - topBandH - ribbonH * 0.5f - 4f;
                BuildRibbon(scan, ribbonY, ribbonH, padX);

                // 3. 左侧主舆图交互画布
                BuildMapCanvas(scan, cW, cH);

                // 4. 右侧图例筛选与场景索引边栏
                if (!sidebarCollapsed && sideW > 0)
                {
                    float sideCx = -Wd * 0.5f + padX + cW + gap + sideW * 0.5f;
                    sidebarHost = Ngui.Node("SidebarHost", root.transform, new Vector3(sideCx, canvasCenterY, 0f));
                    BuildSidebarContents(scan, sideW, cH);
                }

                // 5. 底部状态与关闭栏
                BuildFooter(footH, padX);

                // 6. 刷新标点坐标与浮现详情卡
                ClampPan();
                UpdateCanvasTransforms();
                RebuildTooltip();
                UpdateFooterText();

                SetLayerRecursive(root, uiLayer);
            }
            finally
            {
                Ngui.DepthOffset = prevOff;
            }
        }

        static void BuildBackdrop(SceneScanResult scan, float topBandH, float ribbonH, float footH)
        {
            GameObject bg = Ngui.Node("Backdrop", root.transform, Vector3.zero);
            int iW = MakeEven(Mathf.CeilToInt(Wd) + 4);
            int iH = MakeEven(Mathf.CeilToInt(Hd) + 4);
            UiKit.Solid(bg, UiKit.Ink, iW, iH, 0);
            Ngui.Box(bg, iW, iH, true);

            Texture2D setTex = Ngui.FindSettingsTexture();
            float titleY = Hd * 0.5f - 36f;
            if (setTex != null)
            {
                GameObject body = Ngui.Node("BgTexture", bg.transform, Vector3.zero);
                UiKit.Crop(setTex, body, new Rect(0f, 0.1204f, 1f, 0.5463f), iW, iH, 1, Vector3.zero);

                // 墨青柔暗罩提升清晰度
                GameObject wash = Ngui.Node("InkWash", bg.transform, Vector3.zero);
                UiKit.Solid(wash, InkWash, iW, iH, 2);

                // 与 ModManager / WuxiaCodex 严格同源的四段标题带裁剪（UV 精确避开 [0.448..0.552] 烘焙字）
                UiKit.Crop(setTex, Ngui.Node("WoodTop", bg.transform, Vector3.zero), new Rect(0f, 0.9907f, 1f, 0.0093f), iW, 10, 3, new Vector3(0f, Hd * 0.5f - 5f, 0f));
                UiKit.Crop(setTex, Ngui.Node("WoodBot", bg.transform, Vector3.zero), new Rect(0f, 0f, 1f, 0.0093f), iW, 10, 3, new Vector3(0f, -Hd * 0.5f + 5f, 0f));
                UiKit.Crop(setTex, Ngui.Node("BandL", bg.transform, Vector3.zero), new Rect(0f, 0.9352f, 0.3125f, 0.0556f), MakeEven((int)(0.3125f * Wd) + 2), 60, 3, new Vector3(-0.34375f * Wd, titleY, 0f));
                UiKit.Crop(setTex, Ngui.Node("BandC1", bg.transform, Vector3.zero), new Rect(0.3125f, 0.9352f, 0.1354f, 0.0556f), MakeEven((int)(0.1875f * Wd) + 2), 60, 3, new Vector3(-0.09375f * Wd, titleY, 0f));
                UiKit.Crop(setTex, Ngui.Node("BandC2", bg.transform, Vector3.zero), new Rect(0.5521f, 0.9352f, 0.1354f, 0.0556f), MakeEven((int)(0.1875f * Wd) + 2), 60, 3, new Vector3(0.09375f * Wd, titleY, 0f));
                UiKit.Crop(setTex, Ngui.Node("BandR", bg.transform, Vector3.zero), new Rect(0.6875f, 0.9352f, 0.3125f, 0.0556f), MakeEven((int)(0.3125f * Wd) + 2), 60, 3, new Vector3(0.34375f * Wd, titleY, 0f));
                Rect lineUv = new Rect(0f, 0.9278f, 1f, 0.0037f);
                UiKit.Crop(setTex, Ngui.Node("LineTop", bg.transform, Vector3.zero), lineUv, iW, 4, 4, new Vector3(0f, Hd * 0.5f - 66f, 0f));
                UiKit.Crop(setTex, Ngui.Node("LineBot", bg.transform, Vector3.zero), lineUv, iW, 4, 4, new Vector3(0f, -Hd * 0.5f + footH, 0f));
            }
            else
            {
                GameObject wash = Ngui.Node("InkWash", bg.transform, Vector3.zero);
                UiKit.Solid(wash, InkWash, iW, iH, 2);
            }

            // 居中主标题（与 ModManager / 武林通鉴同级青玉鎏金字）
            string title = "江湖舆图 · " + scan.MapTitle + (scan.PlayerInside ? " [室内]" : "");
            GameObject tGo = Ngui.Node("MainTitle", bg.transform, new Vector3(0f, titleY, 0f));
            object tLbl = Ngui.Label(tGo, uiFont, title, 34, ColGold, 10, "Center", "Center", false, 0);
            Ngui.Set(tLbl, "mEncoding", false);
            UiKit.Shadow(tLbl);
        }

        static void BuildRibbon(SceneScanResult scan, float cy, float h, float padX)
        {
            int rw = MakeEven(Mathf.RoundToInt(Wd - padX * 2f));
            int rh = MakeEven(Mathf.RoundToInt(h));
            GameObject rib = Ngui.Node("Ribbon", root.transform, new Vector3(0f, cy, 0f));
            UiKit.RoundSolid(rib.transform, "Bg", Vector3.zero, rw, rh, 10, RibbonBg, 6);
            UiKit.RoundFrame(rib.transform, "Bd", Vector3.zero, rw, rh, 10, 1, CardBd, 7);

            // 左侧：本场景实时要素汇总胶囊
            int unopened = Mathf.Max(0, scan.CountChestTotal - scan.CountChestOpened);
            string stat = "宝箱 未开 " + unopened + "/" + scan.CountChestTotal +
                          "   ·   任务 " + scan.CountQuest +
                          "   ·   商店 " + scan.CountStore +
                          "   ·   小游戏 " + scan.CountSmallGame +
                          "   ·   通路 " + scan.CountShortcut +
                          "   ·   地标 " + scan.CountLandmark;
            GameObject stGo = Ngui.Node("StatText", rib.transform, new Vector3(-rw * 0.5f + 16f, 0f, 0f));
            object stLbl = Ngui.Label(stGo, uiFont, stat, 17, ColMist, 10, "Left", "Left", false, 0);
            SetupCrispLabel(stLbl);

            // 右侧工具按钮条（从右往左排布）
            float rx = rw * 0.5f - 12f;

            // 可选武林通鉴软联动按钮
            SceneMeta sm = MapData.GetSceneMeta(scan.SceneName);
            if (MapData.IsCodexAvailable() && sm != null && !string.IsNullOrEmpty(sm.GuideUri))
            {
                string guideUri = sm.GuideUri;
                rx -= 56f;
                BuildTopBtn(rib.transform, "BtnCodex", new Vector3(rx, 0f, 0f), 112, 34, "城市攻略", ColGold,
                    delegate { Close(); MapData.TryOpenCodex(guideUri); });
                rx -= 64f;
            }

            // 折叠/展开右侧边栏
            rx -= 52f;
            BuildTopBtn(rib.transform, "BtnSide", new Vector3(rx, 0f, 0f), 104, 34,
                sidebarCollapsed ? "展开目录" : "收起目录", ColMist,
                delegate { sidebarCollapsed = !sidebarCollapsed; RebuildAll(); });
            rx -= 60f;

            // 朝向切换（跟随屏幕视角 / 上北下南）
            rx -= 56f;
            BuildTopBtn(rib.transform, "BtnOrient", new Vector3(rx, 0f, 0f), 112, 34,
                Config.OrientScreen ? "视角:屏幕" : "视角:上北", ColCyan,
                delegate
                {
                    Config.SetKey("map_orient", Config.OrientScreen ? "上北下南" : "跟随屏幕视角");
                    OnConfigChanged(true);
                });
            rx -= 64f;

            // 定位主角
            rx -= 50f;
            BuildTopBtn(rib.transform, "BtnMe", new Vector3(rx, 0f, 0f), 100, 34, "定位主角", ColGold,
                delegate
                {
                    if (SceneScanner.Current != null)
                        CenterOnWorld(SceneScanner.Current.PlayerDisplayPos, Mathf.Max(zoom, 1.6f));
                });
            rx -= 58f;

            // 适配全图
            rx -= 50f;
            BuildTopBtn(rib.transform, "BtnFit", new Vector3(rx, 0f, 0f), 100, 34, "适配全图", ColIvory,
                delegate { FitAll(); });
            rx -= 60f;

            // 缩放控件（− 100% +）
            rx -= 18f;
            BuildTopBtn(rib.transform, "BtnZoomIn", new Vector3(rx, 0f, 0f), 36, 34, "+", ColIvory,
                delegate { SetZoom(zoom * 1.25f, false); });
            rx -= 54f;
            GameObject zGo = Ngui.Node("ZoomReadout", rib.transform, new Vector3(rx, 0f, 0f));
            zoomReadoutLbl = Ngui.Label(zGo, uiFont, "100%", 17, ColGold, 10, "Center", "Center", false, 0);
            SetupCrispLabel(zoomReadoutLbl);
            rx -= 54f;
            BuildTopBtn(rib.transform, "BtnZoomOut", new Vector3(rx, 0f, 0f), 36, 34, "−", ColIvory,
                delegate { SetZoom(zoom / 1.25f, false); });
        }

        static void BuildTopBtn(Transform parent, string name, Vector3 pos, int w, int h, string text, Color textCol, Action onClick)
        {
            w = MakeEven(w); h = MakeEven(h);
            GameObject go = Ngui.Node(name, parent, pos);
            Color bgN = new Color(0.036f, 0.105f, 0.132f, 0.88f);
            Color bgH = new Color(0.095f, 0.280f, 0.330f, 0.96f);
            Color bdN = new Color(0.16f, 0.56f, 0.62f, 0.85f);
            Color bdH = ColGold;
            RoundRef bg = UiKit.RoundSolid(go.transform, "Bg", Vector3.zero, w, h, 8, bgN, 9);
            RoundRef bd = UiKit.RoundFrame(go.transform, "Bd", Vector3.zero, w, h, 8, 1, bdN, 10);
            GameObject lg = Ngui.Node("Lbl", go.transform, Vector3.zero);
            object l = Ngui.Label(lg, uiFont, text, 16, textCol, 11, "Center", "Center", false, 0);
            SetupCrispLabel(l);
            Ngui.Box(go, w, h, true);
            Ngui.Click(go, delegate { if (onClick != null) onClick(); });
            UiKit.AddRoundHover(go, bg, bgN, bgH, bd, bdN, bdH);
        }

        // ---------------------------------------------------------------- 主舆图交互画布

        static void BuildMapCanvas(SceneScanResult scan, int cW, int cH)
        {
            // 外框装饰（挂在主 panel 上，不被子画布裁剪）
            GameObject frame = Ngui.Node("CanvasFrame", root.transform, new Vector3(canvasCenterX, canvasCenterY, 0f));
            UiKit.RoundSolid(frame.transform, "Bg", Vector3.zero, cW, cH, 12, CanvasBg, 8);
            UiKit.RoundFrame(frame.transform, "Bd", Vector3.zero, cW, cH, 12, 2, UiKit.TealBright, 12);

            // 裁剪子 UIPanel：盛放缩放底图与全部标点
            canvasNode = Ngui.Node("MapCanvas", root.transform, new Vector3(canvasCenterX, canvasCenterY, 0f));
            object panel = Ngui.Panel(canvasNode, depthBase + 4);
            ApplySoftClip(panel, cW - 4, cH - 4, 4f);

            // 全画布拖拽/滚轮/点击空地底层接收器
            GameObject hitBg = Ngui.Node("CanvasHit", canvasNode.transform, Vector3.zero);
            UiKit.Solid(hitBg, new Color(0f, 0f, 0f, 0f), cW, cH, 1);
            Ngui.Box(hitBg, cW, cH, true);
            WireCanvasInteraction(hitBg, true);

            // 航拍融合底图 UITexture
            mapTexNode = Ngui.Node("BakedMap", canvasNode.transform, Vector3.zero);
            int initSide = MakeEven(Mathf.RoundToInt(baseSide));
            mapTexWidget = Ngui.Texture(mapTexNode, MapCapture.MapTexture, initSide, initSide, 2);

            // 1. 先建连线（同场景渡船/快捷传送、轻功跳点）
            visList.Clear();
            for (int i = 0; i < scan.Markers.Count; i++)
            {
                MapMarker m = scan.Markers[i];
                MarkerVis v = BuildMarkerNode(m, i);
                if (v != null) visList.Add(v);
            }

            // 2. 导航点菱形标
            waypointNode = Ngui.Node("WaypointPin", canvasNode.transform, Vector3.zero);
            Ngui.Texture(waypointNode, MapData.GetIcon("waypoint"), 32, 32, 42);
            waypointNode.SetActive(false);

            // 3. 焦点脉冲光环
            focusPulseNode = Ngui.Node("FocusPulse", canvasNode.transform, Vector3.zero);
            Ngui.Texture(focusPulseNode, MapData.GetIcon("pulse"), 48, 48, 43);
            focusPulseNode.SetActive(false);

            // 4. 主角金白方向箭头（最高层）
            playerNode = Ngui.Node("PlayerMarker", canvasNode.transform, Vector3.zero);
            Ngui.Texture(playerNode, MapData.GetIcon("player"), 34, 34, 48);

            // 画布左上角小罗盘角标（标识当前朝向）
            GameObject comp = Ngui.Node("CompassTag", frame.transform, new Vector3(-cW * 0.5f + 16f, cH * 0.5f - 22f, 0f));
            UiKit.RoundSolid(comp.transform, "Bg", new Vector3(68f, 0f, 0f), 144, 30, 8, PillBg, 14);
            UiKit.RoundFrame(comp.transform, "Bd", new Vector3(68f, 0f, 0f), 144, 30, 8, 1, CardBd, 15);
            GameObject clg = Ngui.Node("Lbl", comp.transform, new Vector3(68f, 0f, 0f));
            object cl = Ngui.Label(clg, uiFont, Config.OrientScreen ? "↑ 屏幕前方" : "↑ 上北下南", 16, ColGold, 16, "Center", "Center", false, 0);
            SetupCrispLabel(cl);
        }

        static MarkerVis BuildMarkerNode(MapMarker m, int idx)
        {
            MarkerVis v = new MarkerVis();
            v.Data = m;

            // 同场景传送/轻功连线
            if (m.HasDest)
            {
                v.LineGo = Ngui.Node("Link_" + idx, canvasNode.transform, Vector3.zero);
                Color lineCol = m.SubKind == "warp"
                    ? new Color(0.28f, 0.80f, 1.00f, 0.72f)
                    : new Color(0.46f, 0.94f, 0.64f, 0.68f);
                v.LineWidget = UiKit.Solid(v.LineGo, lineCol, 20, 4, 8);
            }

            v.Root = Ngui.Node("Mk_" + idx, canvasNode.transform, Vector3.zero);

            if (m.Kind == MarkerKind.Landmark)
            {
                // 地点名称：水墨宣纸铭牌（半透明深墨底 + 暖金细框 + 清晰 >=16px 文字）
                int estW = MakeEven(Mathf.Clamp(m.Title.Length * 18 + 22, 76, 220));
                int h = 28;
                Color bgCol = m.Tier <= 1 ? new Color(0.022f, 0.064f, 0.082f, 0.86f) : new Color(0.018f, 0.048f, 0.064f, 0.76f);
                Color bdCol = m.Tier <= 1 ? new Color(0.88f, 0.78f, 0.48f, 0.78f) : new Color(0.20f, 0.62f, 0.66f, 0.64f);
                Color txCol = m.Tier <= 1 ? ColGold : ColIvory;

                UiKit.RoundSolid(v.Root.transform, "Bg", Vector3.zero, estW, h, 8, bgCol, 12);
                UiKit.RoundFrame(v.Root.transform, "Bd", Vector3.zero, estW, h, 8, 1, bdCol, 13);
                GameObject lg = Ngui.Node("Lbl", v.Root.transform, Vector3.zero);
                object l = Ngui.Label(lg, uiFont, m.Title, 16, txCol, 14, "Center", "Center", false, 0);
                SetupCrispLabel(l);

                Ngui.Box(v.Root, estW, h, true);
                WireMarkerEvents(v.Root, m);
                return v;
            }

            // 图标类标点
            int iconSz = IconSizeOnFullMap(m);
            int iconDepth = IconDepthOnFullMap(m);
            object texW = Ngui.Texture(v.Root, MapData.GetIcon(IconKeyFor(m)), iconSz, iconSz, iconDepth);
            if (m.IsOpened) Ngui.SetColor(texW, new Color(1f, 1f, 1f, 0.58f));

            // 悬浮文字铭牌（缩放分级显隐，绝不遮挡图标）
            string shortLbl = ShortMarkerLabel(m);
            if (!string.IsNullOrEmpty(shortLbl))
            {
                v.LabelWrap = Ngui.Node("Tag", v.Root.transform, new Vector3(0f, -(iconSz * 0.5f + 13f), 0f));
                int tw = MakeEven(Mathf.Clamp(shortLbl.Length * 17 + 16, 56, 176));
                UiKit.RoundSolid(v.LabelWrap.transform, "TBg", Vector3.zero, tw, 24, 6, PillBg, iconDepth + 1);
                GameObject tlg = Ngui.Node("TLbl", v.LabelWrap.transform, Vector3.zero);
                Color tc = LabelColorFor(m);
                object tl = Ngui.Label(tlg, uiFont, shortLbl, 16, tc, iconDepth + 2, "Center", "Center", false, 0);
                SetupCrispLabel(tl);
            }

            int hitSz = Mathf.Max(26, iconSz + 6);
            Ngui.Box(v.Root, hitSz, hitSz, true);
            WireMarkerEvents(v.Root, m);
            return v;
        }

        static void WireMarkerEvents(GameObject node, MapMarker m)
        {
            Ngui.HoverWire(node, delegate(GameObject g, bool over)
            {
                if (over) hoveredMarker = m;
                else if (hoveredMarker == m) hoveredMarker = null;
                RebuildTooltip();
            });
            Ngui.Click(node, delegate
            {
                if (isDraggingCanvas) { isDraggingCanvas = false; return; }
                pinnedMarker = (pinnedMarker == m) ? null : m;
                UpdateCanvasTransforms();
                RebuildTooltip();
            });
            // 转发拖拽与滚轮，确保指针停在标点上也能丝滑平移缩放（Playbook P8）
            WireCanvasInteraction(node, false);
        }

        static void WireCanvasInteraction(GameObject node, bool handleEmptyClick)
        {
            Ngui.Scroll(node, delegate(GameObject g, float d)
            {
                SetZoom(zoom * (d > 0f ? 1.18f : (1f / 1.18f)), true);
            });
            Ngui.DragWire(node, delegate(GameObject g, Vector2 d)
            {
                dragAccum += d.magnitude;
                if (dragAccum > 4f) isDraggingCanvas = true;
                panX += d.x;
                panY += d.y;
                ClampPan();
                UpdateCanvasTransforms();
            });
            if (handleEmptyClick)
            {
                Ngui.Click(node, delegate
                {
                    bool wasDrag = isDraggingCanvas || dragAccum > 6f;
                    isDraggingCanvas = false;
                    dragAccum = 0f;
                    if (wasDrag) return;

                    if (pinnedMarker != null)
                    {
                        pinnedMarker = null;
                        UpdateCanvasTransforms();
                        RebuildTooltip();
                        return;
                    }

                    Vector2 local;
                    if (!TryGetCanvasMouseLocal(out local)) return;
                    float side = baseSide * zoom;
                    float u = 0.5f + (local.x - panX) / side;
                    float v = 0.5f + (local.y - panY) / side;
                    if (u < 0f || u > 1f || v < 0f || v > 1f) return;

                    Vector3 world = MapCapture.UvToWorld(u, v);
                    if (MapCapture.HasWaypoint && Vector3.Distance(MapCapture.WaypointWorld, world) < 8f)
                    {
                        MapCapture.ClearWaypoint();
                        ShowToast("已清除导航目标点");
                    }
                    else
                    {
                        MapCapture.SetWaypoint(world, "自设导航点");
                        ShowToast("已设导航点 (" + world.x.ToString("F0") + ", " + world.z.ToString("F0") + ") · 右键可直接自动寻路");
                    }
                    UpdateCanvasTransforms();
                });
            }
        }

        // 原地更新底图与全部标点位置、分级显隐（零 Destroy、零 GC）
        static void UpdateCanvasTransforms()
        {
            if (canvasNode == null || mapTexNode == null || mapTexWidget == null) return;
            SceneScanResult scan = SceneScanner.Current;
            if (scan == null) return;

            // 重置拖拽累计（仅在松开鼠标后）
            if (!Input.GetMouseButton(0)) { dragAccum = 0f; isDraggingCanvas = false; }

            float side = baseSide * zoom;
            int iSide = MakeEven(Mathf.RoundToInt(side));
            mapTexNode.transform.localPosition = new Vector3(panX, panY, 0f);
            Ngui.Set(mapTexWidget, "mWidth", iSide);
            Ngui.Set(mapTexWidget, "mHeight", iSide);
            Ngui.MarkChanged(mapTexWidget);

            if (zoomReadoutLbl != null)
                Ngui.SetText(zoomReadoutLbl, Mathf.RoundToInt(zoom * 100f).ToString(CultureInfo.InvariantCulture) + "%");

            // 主角箭头
            if (playerNode != null)
            {
                Vector2 pUv = MapCapture.WorldToUv(scan.PlayerDisplayPos);
                playerNode.transform.localPosition = UvToCanvasPos(pUv, side);
                float rotZ = MapCapture.WorldYawToUiAngleDeg(scan.PlayerYawDeg);
                playerNode.transform.localEulerAngles = new Vector3(0f, 0f, rotZ);
            }

            // 导航目标点
            if (waypointNode != null)
            {
                waypointNode.SetActive(MapCapture.HasWaypoint);
                if (MapCapture.HasWaypoint)
                    waypointNode.transform.localPosition = UvToCanvasPos(MapCapture.WorldToUv(MapCapture.WaypointWorld), side);
            }

            // 焦点脉冲环
            if (focusPulseNode != null)
            {
                bool hasFocus = pinnedMarker != null;
                focusPulseNode.SetActive(hasFocus);
                if (hasFocus)
                    focusPulseNode.transform.localPosition = UvToCanvasPos(MapCapture.WorldToUv(pinnedMarker.WorldPos), side);
            }

            // 全部标点与传送连线
            for (int i = 0; i < visList.Count; i++)
            {
                MarkerVis v = visList[i];
                MapMarker m = v.Data;
                bool visible = IsMarkerVisible(m);

                if (v.Root != null)
                {
                    if (v.Root.activeSelf != visible) v.Root.SetActive(visible);
                    if (visible)
                    {
                        Vector3 pos = UvToCanvasPos(MapCapture.WorldToUv(m.WorldPos), side);
                        // 地点名称铭牌整体上移 24px（城镇与大地图均适用），避免图标遮挡城门/门派铭牌文字
                        if (m.Kind == MarkerKind.Landmark)
                            pos.y += 24f;
                        v.Root.transform.localPosition = pos;
                        if (v.LabelWrap != null)
                        {
                            bool showLbl = ShouldShowMarkerLabel(m);
                            if (v.LabelWrap.activeSelf != showLbl) v.LabelWrap.SetActive(showLbl);
                        }
                    }
                }

                if (v.LineGo != null && v.LineWidget != null)
                {
                    if (v.LineGo.activeSelf != visible) v.LineGo.SetActive(visible);
                    if (visible && m.HasDest)
                    {
                        Vector3 a = UvToCanvasPos(MapCapture.WorldToUv(m.WorldPos), side);
                        Vector3 b = UvToCanvasPos(MapCapture.WorldToUv(m.DestPos), side);
                        Vector3 mid = (a + b) * 0.5f;
                        Vector3 diff = b - a;
                        float len = Mathf.Max(8f, diff.magnitude);
                        float ang = Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg;
                        v.LineGo.transform.localPosition = mid;
                        v.LineGo.transform.localEulerAngles = new Vector3(0f, 0f, ang);
                        Ngui.Set(v.LineWidget, "mWidth", MakeEven(Mathf.RoundToInt(len)));
                        Ngui.MarkChanged(v.LineWidget);
                    }
                }
            }
        }

        static Vector3 UvToCanvasPos(Vector2 uv, float side)
        {
            return new Vector3(panX + (uv.x - 0.5f) * side, panY + (uv.y - 0.5f) * side, 0f);
        }

        static bool IsMarkerVisible(MapMarker m)
        {
            int ki = (int)m.Kind;
            if (ki < 0 || ki >= showKind.Length || !showKind[ki]) return false;
            if (m.Kind == MarkerKind.Chest && m.IsOpened && Config.HideOpenedChest) return false;
            if (m.Kind == MarkerKind.Landmark && m.Tier >= 2 && zoom < 1.25f && pinnedMarker != m) return false;
            return true;
        }

        static bool ShouldShowMarkerLabel(MapMarker m)
        {
            if (m == pinnedMarker || m == hoveredMarker) return true;
            switch (m.Kind)
            {
                case MarkerKind.QuestNpc: return m.Priority == 1 || zoom >= 1.15f;
                case MarkerKind.Store: return zoom >= 1.15f;
                case MarkerKind.SmallGame: return true;
                case MarkerKind.Shortcut:
                    if (SceneScanner.Current != null && SceneScanner.Current.IsWorldMap && m.SubKind == "exit" && showKind[(int)MarkerKind.Landmark])
                        return false;
                    if (m.SubKind == "exit" || m.SubKind == "warp") return true;
                    return zoom >= 1.40f;
                case MarkerKind.Chest: return zoom >= 2.20f;
                case MarkerKind.NormalNpc: return zoom >= 1.90f;
                default: return true;
            }
        }

        static string ShortMarkerLabel(MapMarker m)
        {
            string s = m.Title ?? "";
            if (s.Length > 9) s = s.Substring(0, 8) + "…";
            return s;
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

        static int IconSizeOnFullMap(MapMarker m)
        {
            if (m.Kind == MarkerKind.QuestNpc) return m.Priority == 1 ? 28 : 24;
            if (m.Kind == MarkerKind.Shortcut) return m.SubKind == "door" ? 20 : 28;
            if (m.Kind == MarkerKind.SmallGame) return 26;
            if (m.Kind == MarkerKind.Store) return 24;
            if (m.Kind == MarkerKind.Chest) return m.IsHighValue ? 24 : 22;
            return 16;
        }

        static int IconDepthOnFullMap(MapMarker m)
        {
            switch (m.Kind)
            {
                case MarkerKind.NormalNpc: return 14;
                case MarkerKind.Shortcut: return m.SubKind == "door" ? 16 : 22;
                case MarkerKind.Chest: return m.IsOpened ? 18 : 24;
                case MarkerKind.Store: return 26;
                case MarkerKind.SmallGame: return 28;
                case MarkerKind.QuestNpc: return m.Priority == 1 ? 34 : 30;
                default: return 20;
            }
        }

        static Color LabelColorFor(MapMarker m)
        {
            switch (m.Kind)
            {
                case MarkerKind.QuestNpc: return m.Priority == 1 ? ColGold : ColIvory;
                case MarkerKind.Store: return ColGreen;
                case MarkerKind.SmallGame: return m.ToolReady ? ColIvory : ColRed;
                case MarkerKind.Shortcut: return ColCyan;
                case MarkerKind.Chest: return m.IsOpened ? ColMuted : (m.MoralWarn ? ColRed : ColGold);
                default: return ColMist;
            }
        }

        // ---------------------------------------------------------------- 悬停/锁定详情卡（含写实头像与自动寻路按钮）

        static void RebuildTooltip()
        {
            if (tooltipRoot != null)
            {
                tooltipRoot.SetActive(false);
                UnityEngine.Object.Destroy(tooltipRoot);
                tooltipRoot = null;
            }
            MapMarker m = hoveredMarker ?? pinnedMarker;
            if (m == null || root == null) return;

            bool isPinned = (pinnedMarker == m && hoveredMarker == null) || (pinnedMarker == m);

            int prevOff = Ngui.DepthOffset;
            Ngui.DepthOffset = 0;
            try
            {
                tooltipRoot = Ngui.Node("MapTooltip", root.transform, Vector3.zero);
                Ngui.Panel(tooltipRoot, depthBase + 16);

                int cardW = 432;
                Texture2D portrait = m.NpcId > 0 ? MapData.LoadNpcPortrait(m.NpcId) : null;
                bool hasPortrait = portrait != null;
                int textW = hasPortrait ? (cardW - 114) : (cardW - 34);

                string detailText = BuildDetailText(m);
                string subText = m.Subtitle ?? "";
                if (m.Kind == MarkerKind.Chest && m.IsOpened && subText.StartsWith("未开启", StringComparison.Ordinal))
                    subText = "已开启" + subText.Substring(3);
                int subLines = EstimateTooltipLines(subText, textW, 16);
                int detLines = EstimateTooltipLines(detailText, textW, 16);
                int textBlockH = subLines * 22 + 8 + detLines * 22 + 12;
                int bodyH = Mathf.Max(hasPortrait ? 86 : 48, textBlockH);
                int actionH = isPinned ? 48 : 28;
                int maxAllowedH = MakeEven(Mathf.Max(220, Mathf.RoundToInt(canvasH - 28f)));
                int cardH = Math.Min(maxAllowedH, MakeEven(46 + bodyH + actionH + 14));

                // 智能计算详情卡停靠位置（贴近标点且永不越出主画布）
                float side = baseSide * zoom;
                Vector3 mkInCanvas = UvToCanvasPos(MapCapture.WorldToUv(m.WorldPos), side);
                float mkScreenX = canvasCenterX + mkInCanvas.x;
                float mkScreenY = canvasCenterY + mkInCanvas.y;

                float minX = canvasCenterX - canvasW * 0.5f + cardW * 0.5f + 12f;
                float maxX = canvasCenterX + canvasW * 0.5f - cardW * 0.5f - 12f;
                float minY = canvasCenterY - canvasH * 0.5f + cardH * 0.5f + 12f;
                float maxY = canvasCenterY + canvasH * 0.5f - cardH * 0.5f - 12f;

                float tx = (mkScreenX + 26f + cardW * 0.5f <= maxX) ? (mkScreenX + 26f + cardW * 0.5f) : (mkScreenX - 26f - cardW * 0.5f);
                float ty = mkScreenY + 10f;
                tx = Mathf.Clamp(tx, minX, maxX);
                ty = Mathf.Clamp(ty, minY, maxY);

                GameObject card = Ngui.Node("Card", tooltipRoot.transform, new Vector3(tx, ty, 0f));
                UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, cardW, cardH, 12, TooltipBg, 2);
                UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, cardW, cardH, 12, 2, TooltipBd, 4);
                Ngui.Box(card, cardW, cardH, true);

                float top = cardH * 0.5f;
                float left = -cardW * 0.5f + 16f;

                // 类别徽章 + 标题
                string cat = KindShortCn(m.Kind);
                GameObject tGo = Ngui.Node("Title", card.transform, new Vector3(left, top - 22f, 0f));
                object tl = Ngui.Label(tGo, uiFont, "【" + cat + "】" + m.Title, 19, ColGold, 8, "Left", "Left", false, 0);
                SetupCrispLabel(tl);

                float contentTop = top - 44f;
                float textLeft = left;

                if (hasPortrait)
                {
                    GameObject pWrap = Ngui.Node("Portrait", card.transform, new Vector3(left + 34f, contentTop - 42f, 0f));
                    UiKit.RoundFrame(pWrap.transform, "PBd", Vector3.zero, 70, 82, 6, 1, ColGold, 7);
                    Ngui.Texture(pWrap, portrait, 66, 78, 6);
                    textLeft = left + 80f;
                }

                // 副标题（状态标签）：已开启/已完成统一使用淡灰，且兜底校验宝箱状态文案绝不滞后
                Color subCol = (m.IsOpened || m.IsDone) ? ColMuted
                    : (((m.Kind == MarkerKind.SmallGame && !m.ToolReady) || m.MoralWarn) ? ColRed
                    : ((m.Kind == MarkerKind.QuestNpc && m.Priority == 1) ? ColGold : ColCyan));
                GameObject subGo = Ngui.Node("Sub", card.transform, new Vector3(textLeft, contentTop - 4f, 0f));
                object sl = Ngui.Label(subGo, uiFont, subText, 16, subCol, 8, "TopLeft", "Left", true, textW);
                Ngui.Set(sl, "mMaxLineCount", 0);
                SetupCrispLabel(sl);

                // 正文详情（完整展示选项与收益，不截断）
                float detY = contentTop - 4f - subLines * 22f - 8f;
                GameObject detGo = Ngui.Node("Detail", card.transform, new Vector3(textLeft, detY, 0f));
                object dl = Ngui.Label(detGo, uiFont, detailText, 16, ColIvory, 8, "TopLeft", "Left", true, textW);
                Ngui.Set(dl, "mMaxLineCount", 0);
                SetupCrispLabel(dl);

                // 底部操作区
                float footY = -cardH * 0.5f + (isPinned ? 26f : 16f);
                if (isPinned)
                {
                    float bx = left + 52f;
                    if (Config.ClickAutoWalk)
                    {
                        MapMarker targetMk = m;
                        UiKit.GreenButton(card.transform, "BtnGo", new Vector3(bx, footY, 0f), 104, 34, "自动前往", 16,
                            delegate { TriggerAutoWalk(targetMk.WorldPos, targetMk.Title); }, uiFont, style);
                        bx += 114f;
                    }
                    MapMarker wpMk = m;
                    BuildTopBtn(card.transform, "BtnPin", new Vector3(bx, footY, 0f), 96, 34, "设导航点", ColGold,
                        delegate
                        {
                            MapCapture.SetWaypoint(wpMk.WorldPos, wpMk.Title);
                            ShowToast("已设导航点：" + wpMk.Title);
                            UpdateCanvasTransforms();
                        });
                    bx += 104f;
                    if (MapData.IsCodexAvailable() && !string.IsNullOrEmpty(m.CodexUri))
                    {
                        string uri = m.CodexUri;
                        string btnLbl = (m.Kind == MarkerKind.QuestNpc) ? "查攻略" : "查图鉴";
                        BuildTopBtn(card.transform, "BtnCdx", new Vector3(bx, footY, 0f), 84, 34, btnLbl, ColCyan,
                            delegate { Close(); MapData.TryOpenCodex(uri); });
                    }
                }
                else
                {
                    GameObject hGo = Ngui.Node("TipHint", card.transform, new Vector3(left, footY, 0f));
                    object hl = Ngui.Label(hGo, uiFont, "单击此标点可固定卡片并自动前往", 16, ColMuted, 8, "Left", "Left", false, 0);
                    SetupCrispLabel(hl);
                }

                SetLayerRecursive(tooltipRoot, uiLayer);
            }
            finally
            {
                Ngui.DepthOffset = prevOff;
            }
        }

        static string BuildDetailText(MapMarker m)
        {
            if (m.Kind == MarkerKind.Chest)
            {
                string prefix = string.IsNullOrEmpty(m.BoxId) ? "" : ("编号：" + m.BoxId + "\n");
                if (!Config.ShowChestSpoiler)
                    return prefix + "（已在 F9 配置中隐藏宝箱剧透，可开启以查看内含奖励）";
                return prefix + "内含：" + m.Detail;
            }
            return m.Detail ?? "";
        }

        static int EstimateTooltipLines(string s, int maxWidth, int fontSize)
        {
            if (string.IsNullOrEmpty(s) || maxWidth <= 20) return 1;
            float effW = Mathf.Max(20f, maxWidth * 0.88f);
            int total = 0;
            int segStart = 0;
            for (int i = 0; i <= s.Length; i++)
            {
                if (i == s.Length || s[i] == '\n')
                {
                    if (i == segStart)
                    {
                        if (i < s.Length) total += 1;
                    }
                    else
                    {
                        float w = 0f;
                        for (int k = segStart; k < i; k++)
                            w += (s[k] <= 0x7F) ? fontSize * 0.56f : fontSize * 1.02f;
                        total += Mathf.Max(1, Mathf.CeilToInt(w / effW));
                    }
                    segStart = i + 1;
                }
            }
            return Mathf.Max(1, total);
        }

        // ---------------------------------------------------------------- 右侧边栏（图例筛选 + 可滚动场景目录）

        static void RebuildSidebar()
        {
            if (sidebarHost == null || sidebarCollapsed) return;
            SceneScanResult scan = SceneScanner.Current;
            if (scan == null) return;
            int sideW = MakeEven(Mathf.Clamp(Mathf.RoundToInt(Wd * 0.255f), 360, 480));
            int cH = MakeEven(Mathf.RoundToInt(canvasH));

            List<GameObject> kids = new List<GameObject>();
            foreach (Transform t in sidebarHost.transform) kids.Add(t.gameObject);
            for (int i = 0; i < kids.Count; i++) { kids[i].SetActive(false); UnityEngine.Object.Destroy(kids[i]); }
            sideScrollArea = null;
            sideScrollContent = null;
            sideScrollBar = null;

            int prevOff = Ngui.DepthOffset;
            Ngui.DepthOffset = 0;
            try
            {
                BuildSidebarContents(scan, sideW, cH);
                SetLayerRecursive(sidebarHost, uiLayer);
            }
            finally
            {
                Ngui.DepthOffset = prevOff;
            }
        }

        static void BuildSidebarContents(SceneScanResult scan, int sideW, int cH)
        {
            UiKit.RoundSolid(sidebarHost.transform, "SideBg", Vector3.zero, sideW, cH, 12, SideBg, 6);
            UiKit.RoundFrame(sidebarHost.transform, "SideBd", Vector3.zero, sideW, cH, 12, 1, CardBd, 7);

            float top = cH * 0.5f;
            float left = -sideW * 0.5f + 14f;
            int innerW = MakeEven(sideW - 28);

            // 1. 图例筛选标题
            GameObject fTitleGo = Ngui.Node("FTitle", sidebarHost.transform, new Vector3(left, top - 22f, 0f));
            object ftl = Ngui.Label(fTitleGo, uiFont, "图例与图层筛选", 18, ColGold, 10, "Left", "Left", false, 0);
            SetupCrispLabel(ftl);

            // 快捷全选/清选小钮
            BuildSideMiniPill(sidebarHost.transform, "AllOn", new Vector3(sideW * 0.5f - 44f, top - 22f, 0f), 60, "全显",
                delegate
                {
                    for (int k = 0; k < 6; k++) showKind[k] = true;
                    UpdateCanvasTransforms();
                    RebuildSidebar();
                });

            // 6 大类 2×3 筛选芯片
            int chipW = MakeEven((innerW - 10) / 2);
            int chipH = 34;
            MarkerKind[] kinds = new MarkerKind[]
            {
                MarkerKind.QuestNpc, MarkerKind.Landmark,
                MarkerKind.Store, MarkerKind.SmallGame,
                MarkerKind.Chest, MarkerKind.Shortcut
            };
            string[] names = new string[]
            {
                "任务(" + scan.CountQuest + ")",
                "地标(" + scan.CountLandmark + ")",
                "商店(" + scan.CountStore + ")",
                "小游戏(" + scan.CountSmallGame + ")",
                "宝箱(余" + (scan.CountChestTotal - scan.CountChestOpened) + "/" + scan.CountChestTotal + ")",
                "通路(" + scan.CountShortcut + ")"
            };
            string[] iconKeys = new string[] { "quest_hi", "waypoint", "store", "game_Mining", "chest_high", "exit" };

            for (int i = 0; i < 6; i++)
            {
                int col = i % 2;
                int row = i / 2;
                float cx = left + chipW * 0.5f + col * (chipW + 10);
                float cy = top - 62f - row * (chipH + 8);
                MarkerKind k = kinds[i];
                bool on = showKind[(int)k];
                BuildFilterChip(sidebarHost.transform, "FChip_" + i, new Vector3(cx, cy, 0f), chipW, chipH,
                    iconKeys[i], names[i], on,
                    delegate
                    {
                        showKind[(int)k] = !showKind[(int)k];
                        UpdateCanvasTransforms();
                        RebuildSidebar();
                    });
            }

            // 3 个辅助开关（隐藏已开 / 普通NPC / 行走路网）
            float auxY = top - 62f - 3 * (chipH + 8) - 4f;
            int auxW = MakeEven((innerW - 12) / 3);
            BuildToggleChip(sidebarHost.transform, "AuxHide", new Vector3(left + auxW * 0.5f, auxY, 0f), auxW, 32,
                "藏已开", Config.HideOpenedChest,
                delegate
                {
                    Config.SetKey("hide_opened_chest", Config.HideOpenedChest ? "0" : "1");
                    UpdateCanvasTransforms();
                    RebuildSidebar();
                });
            BuildToggleChip(sidebarHost.transform, "AuxNpc", new Vector3(left + auxW * 1.5f + 6, auxY, 0f), auxW, 32,
                "普通NPC", showKind[(int)MarkerKind.NormalNpc],
                delegate
                {
                    showKind[(int)MarkerKind.NormalNpc] = !showKind[(int)MarkerKind.NormalNpc];
                    UpdateCanvasTransforms();
                    RebuildSidebar();
                });
            BuildToggleChip(sidebarHost.transform, "AuxNav", new Vector3(left + auxW * 2.5f + 12, auxY, 0f), auxW, 32,
                "路网线", Config.ShowNavMesh,
                delegate
                {
                    Config.SetKey("show_navmesh", Config.ShowNavMesh ? "0" : "1");
                    OnConfigChanged(true);
                });

            // 分隔细线
            float sepY = auxY - 26f;
            GameObject sep = Ngui.Node("Sep", sidebarHost.transform, new Vector3(0f, sepY, 0f));
            UiKit.Solid(sep, CardBd, innerW, 1, 9);

            // 2. 本场景目录索引标题 + 分类 Tab
            float idxHeadY = sepY - 22f;
            GameObject iTitleGo = Ngui.Node("ITitle", sidebarHost.transform, new Vector3(left, idxHeadY, 0f));
            object itl = Ngui.Label(iTitleGo, uiFont, "本场景要素目录（点击定位）", 17, ColGold, 10, "Left", "Left", false, 0);
            SetupCrispLabel(itl);

            float tabY = idxHeadY - 32f;
            string[] tabLabels = new string[] { "全部", "任务", "宝箱", "商店", "游戏", "通路" };
            int tabW = MakeEven((innerW - 5 * 4) / 6);
            for (int t = 0; t < tabLabels.Length; t++)
            {
                int ti = t;
                float tx = left + tabW * 0.5f + t * (tabW + 4);
                BuildToggleChip(sidebarHost.transform, "Tab_" + t, new Vector3(tx, tabY, 0f), tabW, 28,
                    tabLabels[t], indexTab == ti,
                    delegate { indexTab = ti; RebuildSidebar(); });
            }

            // 3. 可滚动目录列表区
            float listTop = tabY - 22f;
            float listBot = -cH * 0.5f + 12f;
            int listH = MakeEven(Mathf.Max(120, Mathf.RoundToInt(listTop - listBot)));
            float listCy = (listTop + listBot) * 0.5f;

            sideScrollArea = UiKit.ScrollArea(sidebarHost.transform, "IndexScroll", 0f, listCy, sideW - 12, listH,
                depthBase + 6, style, out sideScrollContent);
            sideScrollBar = UiKit.AttachScrollBar(sideScrollArea, sideScrollContent, sideW - 12, listH, style,
                delegate { return sideMaxScrollY; });
            UiKit.WireScroll(sideScrollArea, sideScrollContent, delegate { return sideMaxScrollY; });

            List<MapMarker> items = CollectIndexItems(scan);
            int rowH = 48;
            int rowGap = 6;
            int rowW = MakeEven(sideW - 44);
            float yCursor = listH * 0.5f - 10f - rowH * 0.5f;

            if (items.Count == 0)
            {
                GameObject empGo = Ngui.Node("Empty", sideScrollContent.transform, new Vector3(0f, 0f, 0f));
                object el = Ngui.Label(empGo, uiFont, "当前筛选下无条目", 16, ColMuted, 8, "Center", "Center", false, 0);
                SetupCrispLabel(el);
                sideMaxScrollY = 0f;
            }
            else
            {
                for (int i = 0; i < items.Count; i++)
                {
                    MapMarker m = items[i];
                    BuildIndexRow(sideScrollContent.transform, m, i, rowW, rowH, yCursor);
                    yCursor -= (rowH + rowGap);
                }
                float totalH = items.Count * (rowH + rowGap) + 16f;
                sideMaxScrollY = Mathf.Max(0f, totalH - listH);
            }
            if (sideScrollBar != null) sideScrollBar.Sync(0f, sideMaxScrollY);
        }

        static List<MapMarker> CollectIndexItems(SceneScanResult scan)
        {
            List<MapMarker> list = new List<MapMarker>();
            for (int i = 0; i < scan.Markers.Count; i++)
            {
                MapMarker m = scan.Markers[i];
                if (m.Kind == MarkerKind.NormalNpc && !showKind[(int)MarkerKind.NormalNpc]) continue;
                if (m.Kind == MarkerKind.Chest && m.IsOpened && Config.HideOpenedChest) continue;

                if (indexTab == 1 && m.Kind != MarkerKind.QuestNpc) continue;
                if (indexTab == 2 && m.Kind != MarkerKind.Chest) continue;
                if (indexTab == 3 && m.Kind != MarkerKind.Store) continue;
                if (indexTab == 4 && m.Kind != MarkerKind.SmallGame) continue;
                if (indexTab == 5 && m.Kind != MarkerKind.Shortcut) continue;
                if (indexTab == 0 && m.Kind == MarkerKind.Landmark && m.Tier >= 2) continue;
                if (indexTab == 0 && m.Kind == MarkerKind.Shortcut && m.SubKind == "door") continue;
                list.Add(m);
            }
            list.Sort(delegate(MapMarker a, MapMarker b)
            {
                int wa = IndexSortWeight(a);
                int wb = IndexSortWeight(b);
                if (wa != wb) return wa.CompareTo(wb);
                return string.Compare(a.Title, b.Title, StringComparison.Ordinal);
            });
            return list;
        }

        static int IndexSortWeight(MapMarker m)
        {
            if (m.Kind == MarkerKind.QuestNpc) return m.IsDone ? 60 : (m.Priority == 1 ? 10 : 18);
            if (m.Kind == MarkerKind.Chest) return m.IsOpened ? 80 : (m.IsHighValue ? 20 : 25);
            if (m.Kind == MarkerKind.SmallGame) return 30;
            if (m.Kind == MarkerKind.Store) return 35;
            if (m.Kind == MarkerKind.Shortcut) return m.SubKind == "exit" ? 40 : (m.SubKind == "warp" ? 42 : 55);
            if (m.Kind == MarkerKind.Landmark) return 50;
            return 90;
        }

        static void BuildIndexRow(Transform parent, MapMarker m, int idx, int w, int h, float cy)
        {
            bool selected = (pinnedMarker == m);
            GameObject row = Ngui.Node("Row_" + idx, parent, new Vector3(-6f, cy, 0f));
            Color bgN = selected ? FilterOnBg : CardBg;
            Color bdN = selected ? ColGold : CardBd;
            RoundRef bg = UiKit.RoundSolid(row.transform, "Bg", Vector3.zero, w, h, 8, bgN, 4);
            RoundRef bd = UiKit.RoundFrame(row.transform, "Bd", Vector3.zero, w, h, 8, 1, bdN, 5);

            // 左侧图标
            GameObject ic = Ngui.Node("Ic", row.transform, new Vector3(-w * 0.5f + 22f, 0f, 0f));
            string ik = m.Kind == MarkerKind.Landmark ? "waypoint" : IconKeyFor(m);
            Ngui.Texture(ic, MapData.GetIcon(ik), 24, 24, 7);

            // 主标题
            string tStr = m.Title ?? "";
            if (tStr.Length > 12) tStr = tStr.Substring(0, 11) + "…";
            GameObject tg = Ngui.Node("Title", row.transform, new Vector3(-w * 0.5f + 42f, 9f, 0f));
            object tl = Ngui.Label(tg, uiFont, tStr, 16, m.IsOpened ? ColMuted : ColIvory, 8, "Left", "Left", false, 0);
            SetupCrispLabel(tl);

            // 副标题简讯
            string sub = m.Subtitle ?? "";
            if (m.Kind == MarkerKind.Chest && m.IsOpened && sub.StartsWith("未开启", StringComparison.Ordinal))
                sub = "已开启" + sub.Substring(3);
            if (sub.Length > 15) sub = sub.Substring(0, 14) + "…";
            GameObject sg = Ngui.Node("Sub", row.transform, new Vector3(-w * 0.5f + 42f, -11f, 0f));
            Color sc = m.IsOpened ? ColMuted : (((m.Kind == MarkerKind.SmallGame && !m.ToolReady) || m.MoralWarn) ? ColRed : ColMist);
            object sl = Ngui.Label(sg, uiFont, sub, 16, sc, 8, "Left", "Left", false, 0);
            SetupCrispLabel(sl);

            // 右侧状态徽章
            string badge = RowBadge(m);
            if (!string.IsNullOrEmpty(badge))
            {
                GameObject bgLbl = Ngui.Node("Badge", row.transform, new Vector3(w * 0.5f - 10f, 9f, 0f));
                Color bc = (badge == "关键" || badge == "必做" || badge == "珍品" || badge == "未开") ? ColGold
                    : (badge == "缺工具" || badge == "扣道德" ? ColRed : ColCyan);
                object bl = Ngui.Label(bgLbl, uiFont, badge, 16, bc, 8, "Right", "Right", false, 0);
                SetupCrispLabel(bl);
            }

            Ngui.Box(row, w, h, true);
            MapMarker cap = m;
            Ngui.Click(row, delegate { FocusMarker(cap); RebuildSidebar(); });
            UiKit.AddRoundHover(row, bg, bgN, CardHover, bd, bdN, ColGold);
            UiKit.WireScroll(row, sideScrollContent, delegate { return sideMaxScrollY; });
        }

        static string RowBadge(MapMarker m)
        {
            if (m.Kind == MarkerKind.QuestNpc) return m.IsDone ? "已完" : (m.Priority == 1 ? "关键" : "可选");
            if (m.Kind == MarkerKind.Chest) return m.IsOpened ? "已开" : (m.MoralWarn ? "扣道德" : (m.IsHighValue ? "珍品" : "未开"));
            if (m.Kind == MarkerKind.SmallGame) return m.ToolReady ? "可玩" : "缺工具";
            if (m.Kind == MarkerKind.Store) return "商铺";
            if (m.Kind == MarkerKind.Shortcut) return m.SubKind == "exit" ? "出口" : (m.SubKind == "warp" ? "捷径" : "门户");
            return "";
        }

        static void BuildFilterChip(Transform parent, string name, Vector3 pos, int w, int h,
            string iconKey, string text, bool on, Action onClick)
        {
            GameObject go = Ngui.Node(name, parent, pos);
            Color bgN = on ? FilterOnBg : FilterOffBg;
            Color bdN = on ? FilterOnBd : FilterOffBd;
            RoundRef bg = UiKit.RoundSolid(go.transform, "Bg", Vector3.zero, w, h, 8, bgN, 8);
            RoundRef bd = UiKit.RoundFrame(go.transform, "Bd", Vector3.zero, w, h, 8, 1, bdN, 9);

            GameObject ic = Ngui.Node("Ic", go.transform, new Vector3(-w * 0.5f + 16f, 0f, 0f));
            object itw = Ngui.Texture(ic, MapData.GetIcon(iconKey), 18, 18, 10);
            if (!on) Ngui.SetColor(itw, new Color(1f, 1f, 1f, 0.35f));

            GameObject lg = Ngui.Node("Lbl", go.transform, new Vector3(-w * 0.5f + 30f, 0f, 0f));
            object l = Ngui.Label(lg, uiFont, text, 16, on ? ColIvory : ColMuted, 10, "Left", "Left", false, 0);
            SetupCrispLabel(l);

            Ngui.Box(go, w, h, true);
            Ngui.Click(go, delegate { if (onClick != null) onClick(); });
            UiKit.AddRoundHover(go, bg, bgN, CardHover, bd, bdN, ColGold);
        }

        static void BuildToggleChip(Transform parent, string name, Vector3 pos, int w, int h,
            string text, bool on, Action onClick)
        {
            GameObject go = Ngui.Node(name, parent, pos);
            Color bgN = on ? FilterOnBg : FilterOffBg;
            Color bdN = on ? ColGold : FilterOffBd;
            RoundRef bg = UiKit.RoundSolid(go.transform, "Bg", Vector3.zero, w, h, 8, bgN, 8);
            RoundRef bd = UiKit.RoundFrame(go.transform, "Bd", Vector3.zero, w, h, 8, 1, bdN, 9);
            GameObject lg = Ngui.Node("Lbl", go.transform, Vector3.zero);
            object l = Ngui.Label(lg, uiFont, text, 16, on ? ColGold : ColMuted, 10, "Center", "Center", false, 0);
            SetupCrispLabel(l);

            Ngui.Box(go, w, h, true);
            Ngui.Click(go, delegate { if (onClick != null) onClick(); });
            UiKit.AddRoundHover(go, bg, bgN, CardHover, bd, bdN, ColGold);
        }

        static void BuildSideMiniPill(Transform parent, string name, Vector3 pos, int w, string text, Action onClick)
        {
            GameObject go = Ngui.Node(name, parent, pos);
            Color bgN = new Color(0.04f, 0.12f, 0.15f, 0.85f);
            RoundRef bg = UiKit.RoundSolid(go.transform, "Bg", Vector3.zero, w, 26, 6, bgN, 9);
            RoundRef bd = UiKit.RoundFrame(go.transform, "Bd", Vector3.zero, w, 26, 6, 1, CardBd, 10);
            GameObject lg = Ngui.Node("Lbl", go.transform, Vector3.zero);
            object l = Ngui.Label(lg, uiFont, text, 16, ColMist, 11, "Center", "Center", false, 0);
            SetupCrispLabel(l);
            Ngui.Box(go, w, 26, true);
            Ngui.Click(go, delegate { if (onClick != null) onClick(); });
            UiKit.AddRoundHover(go, bg, bgN, CardHover, bd, CardBd, ColGold);
        }

        // ---------------------------------------------------------------- 底栏与工具方法

        static void BuildFooter(float footH, float padX)
        {
            float fy = -Hd * 0.5f + footH * 0.5f + 2f;
            int fw = MakeEven(Mathf.RoundToInt(Wd - padX * 2f));
            GameObject foot = Ngui.Node("Footer", root.transform, new Vector3(0f, fy, 0f));

            GameObject leftGo = Ngui.Node("FootLeft", foot.transform, new Vector3(-fw * 0.5f + 8f, 0f, 0f));
            footerLeftLbl = Ngui.Label(leftGo, uiFont, "", 16, ColMist, 10, "Left", "Left", false, 0);
            SetupCrispLabel(footerLeftLbl);

            UiKit.GreenButton(foot.transform, "BtnClose", new Vector3(fw * 0.5f - 66f, 0f, 0f), 124, 38, "关 闭", 18,
                delegate { Close(); }, uiFont, style);
        }

        static void UpdateFooterText()
        {
            if (footerLeftLbl == null) return;
            if (!string.IsNullOrEmpty(toastText))
            {
                Ngui.SetText(footerLeftLbl, "● " + toastText);
                Ngui.SetColor(footerLeftLbl, ColGold);
                return;
            }
            SceneScanResult scan = SceneScanner.Current;
            string posStr = scan != null
                ? (scan.MapTitle + " (" + scan.PlayerPos.x.ToString("F0") + ", " + scan.PlayerPos.z.ToString("F0") + ")")
                : "";
            string keyStr = HotkeyClient.GetDisplay("wuxiamap.toggle");
            string walkHint = Config.ClickAutoWalk ? " · 右键自动寻路" : "";
            string msg = "坐标：" + posStr + "   |   缩放 " + Mathf.RoundToInt(zoom * 100f) + "%" +
                         "   |   滚轮缩放 · 左键拖拽/设导航点" + walkHint + " · " + keyStr + "/ESC 关闭";
            Ngui.SetText(footerLeftLbl, msg);
            Ngui.SetColor(footerLeftLbl, ColMist);
        }

        static string KindShortCn(MarkerKind k)
        {
            switch (k)
            {
                case MarkerKind.QuestNpc: return "任务人物";
                case MarkerKind.Landmark: return "地点名称";
                case MarkerKind.Store: return "商铺位置";
                case MarkerKind.SmallGame: return "小游戏";
                case MarkerKind.Chest: return "宝箱位置";
                case MarkerKind.Shortcut: return "快捷路径";
                default: return "城中人物";
            }
        }

        static void ApplySoftClip(object panel, int w, int h, float soft)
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
                    object sc = Enum.Parse(cl, "SoftClip");
                    System.Reflection.PropertyInfo cp = pt.GetProperty("clipping",
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    if (cp != null && cp.CanWrite) { try { cp.SetValue(panel, sc, null); } catch { } }
                    if (mf != null) mf.SetValue(panel, sc);
                }
            }
            Ngui.Set(panel, "mClipRange", new Vector4(0f, 0f, w, h));
            Ngui.Set(panel, "mClipSoftness", new Vector2(soft, soft));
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
            Ngui.Set(lbl, "mEffectColor", new Color(0f, 0f, 0f, 0.90f));
            Ngui.Set(lbl, "mEffectDistance", new Vector2(1.5f, 1.5f));
            Ngui.MarkChanged(lbl);
        }

        static void SetLayerRecursive(GameObject go, int layer)
        {
            if (go == null) return;
            go.layer = layer;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++) SetLayerRecursive(t.GetChild(i).gameObject, layer);
        }
    }
}
