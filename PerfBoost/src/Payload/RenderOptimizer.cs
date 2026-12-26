// RenderOptimizer.cs - 全局画质与单场景渲染优化引擎（快照留存 + 100% 即时可逆还原）。
//
// 关键工程设计：
//   1. 不调用 QualitySettings.SetQualityLevel(0) 避免重置其他画质项与触发着色器卡顿；
//      关闭阴影改为精准关闭主方向光 Light.shadows = None + shadowDistance = 0，原版状态 100% 可还原。
//   2. 修复原版 SSAOEffectDepthCutoff.OnDisable() 遗忘清除 Camera.depthTextureMode 的 Bug：
//      在 LateUpdate 中精准清除冗余的 DepthNormals（以及无需深度时的 Depth），释放一整遍前向几何体 CPU 提交。
//   3. 相机分层远裁剪（layerCullDistances）显式跳过天空盒 00Sky Dome 所在层，绝不截断天空/云层。
//   4. 32 位 VAS 警戒守卫（>3.2GB / 2GB 的 80%）：自动降级高内存 RenderTexture（关 Bloom HDR / SSAO 半分 / 描边降采样）。
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace PerfBoost
{
    public static class RenderOptimizer
    {
        sealed class CamSnap
        {
            public Camera Cam;
            public DepthTextureMode DepthMode;
            public float[] LayerCull;
            public bool LayerCullSpherical;
            public int CullingMask;
        }

        sealed class LightSnap
        {
            public Light Light;
            public LightShadows Shadows;
        }

        sealed class WaterSnap
        {
            public Behaviour Comp;
            public Renderer Ren;
            public bool OrigCompEnabled;
            public bool FrustumCulled;
            public object Quality;
            public object HighReflMask;
            public object MedReflMask;
        }

        sealed class SsaoSnap
        {
            public Behaviour Comp;
            public bool Enabled;
            public int Downsampling;
            public int Blur;
        }

        sealed class BloomSnap
        {
            public Behaviour Comp;
            public bool Enabled;
            public object Quality;
            public object Hdr;
            public bool DoHdr;
            public int Iterations;
        }

        sealed class HighlightSnap
        {
            public Behaviour Comp;
            public bool Enabled;
            public int Downsample;
            public int Iterations;
        }

        sealed class BoolCompSnap
        {
            public Behaviour Comp;
            public bool Enabled;
        }

        sealed class SkyNodeSnap
        {
            public GameObject Go;
            public int OrigLayer;
        }

        sealed class TerrainSnap
        {
            public Terrain Ter;
            public bool CastShadows;
            public float PixelError;
            public float DetailDist;
            public float TreeDist;
            public float BillboardDist;
            public float BasemapDist;
        }

        // 全局基线快照（首次生效前采集一次）
        static bool globalSaved;
        static int origShadowCascades;
        static float origShadowDistance;
        static int origPixelLightCount;
        static BlendWeights origBlendWeights;
        static float origLodBias;
        static int origMasterTextureLimit;
        static int origAntiAliasing;
        static AnisotropicFiltering origAniso;
        static int origVSyncCount;
        static int origTargetFrameRate;
        static float origMaxDeltaTime;
        static float nextWaterFrustumAt;

        static bool globalsDirty = true;
        static bool sceneDirty = true;
        static bool sceneScanned = false;
        static float delayedRescanAt = 0f;
        static int lastCamCount = -1;
        static int cachedSkyLayer = -1;
        static int dedicatedSkyLayer = -1;
        static bool skyIsolatedNow;
        static bool lastMovieState;
        static bool lastBattleState;
        static bool lastHouseInside;
        static int hlLastNpcChildCount = -1;
        static string lastScene = "";
        static int lastLoadGen = -1;
        static bool vasTrimLogged;

        // 反射句柄（全部一次解析并缓存）
        static bool reflReady;
        static Type tWater, tWaterQuality, tSsao, tBloom, tBloomQual, tBloomHdr, tHighlight, tHighlightable, tTodSky, tDof, tPostAa, tGameGlobal, tMapData, tOrbitCam;
        static FieldInfo fWaterQuality, fWaterHighRefl, fWaterMedRefl;
        static FieldInfo fSsaoDown, fSsaoBlur;
        static FieldInfo fBloomQual, fBloomHdr, fBloomDoHdr, fBloomIter;
        static FieldInfo fHlDown, fHlIter, fHlStencilBuffer;
        static FieldInfo fHoOnce, fHoFlash, fHoConst, fHoTrans;
        static FieldInfo fGlobalMovie, fGlobalBattle, fGlobalHouseInside, fGoNpc;
        static FieldInfo fOrbitHighligh, fOrbitGoHide, fOrbitGoAlpha;
        static MonoBehaviour orbitCamComp;

        // 当前场景原版快照（切图自动清空）
        static readonly Dictionary<int, CamSnap> camSnaps = new Dictionary<int, CamSnap>();
        static readonly Dictionary<int, LightSnap> dirLightSnaps = new Dictionary<int, LightSnap>();
        static readonly Dictionary<int, WaterSnap> waterSnaps = new Dictionary<int, WaterSnap>();
        static readonly Dictionary<int, SsaoSnap> ssaoSnaps = new Dictionary<int, SsaoSnap>();
        static readonly Dictionary<int, BloomSnap> bloomSnaps = new Dictionary<int, BloomSnap>();
        static readonly Dictionary<int, HighlightSnap> hlSnaps = new Dictionary<int, HighlightSnap>();
        static readonly Dictionary<int, BoolCompSnap> postAaSnaps = new Dictionary<int, BoolCompSnap>();
        static readonly Dictionary<int, TerrainSnap> terSnaps = new Dictionary<int, TerrainSnap>();
        static readonly List<SkyNodeSnap> skyNodeSnaps = new List<SkyNodeSnap>();
        static readonly List<Behaviour> sceneHighlightables = new List<Behaviour>();

        public static int ActiveWaterCount { get { return waterSnaps.Count; } }
        public static int ActiveSsaoCount { get { return ssaoSnaps.Count; } }
        public static int ActiveTerrainCount { get { return terSnaps.Count; } }
        public static bool DepthLeakClearedLastFrame { get; private set; }
        public static bool VasPressureTrimActive { get; private set; }
        public static bool SkyLayerIsolated { get { return skyIsolatedNow; } }
        public static bool HighlightIdleCulledLastFrame { get; private set; }
        public static int FrustumCulledWaters { get; private set; }

        public static void MarkAllDirty()
        {
            globalsDirty = true;
            sceneDirty = true;
        }

        public static void MarkGlobalsDirty()
        {
            globalsDirty = true;
        }

        static void EnsureReflection()
        {
            if (reflReady) return;
            reflReady = true;

            tWater = Util.Find("TasharenWater");
            if (tWater != null)
            {
                fWaterQuality = Util.FindField(tWater, "quality");
                fWaterHighRefl = Util.FindField(tWater, "highReflectionMask");
                fWaterMedRefl = Util.FindField(tWater, "mediumReflectionMask");
                if (fWaterQuality != null) tWaterQuality = fWaterQuality.FieldType;
            }
            tSsao = Util.Find("SSAOEffectDepthCutoff");
            if (tSsao != null)
            {
                fSsaoDown = Util.FindField(tSsao, "m_Downsampling");
                fSsaoBlur = Util.FindField(tSsao, "m_Blur");
            }
            tBloom = Util.Find("Bloom");
            if (tBloom != null)
            {
                fBloomQual = Util.FindField(tBloom, "quality");
                if (fBloomQual != null) tBloomQual = fBloomQual.FieldType;
                fBloomHdr = Util.FindField(tBloom, "hdr");
                if (fBloomHdr != null) tBloomHdr = fBloomHdr.FieldType;
                fBloomDoHdr = Util.FindField(tBloom, "doHdr");
                fBloomIter = Util.FindField(tBloom, "bloomBlurIterations");
            }
            tHighlight = Util.Find("HighlightingEffect");
            if (tHighlight != null)
            {
                fHlDown = Util.FindField(tHighlight, "_downsampleFactor");
                fHlIter = Util.FindField(tHighlight, "iterations");
                fHlStencilBuffer = Util.FindField(tHighlight, "stencilBuffer");
            }
            tHighlightable = Util.Find("HighlightableObject");
            if (tHighlightable != null)
            {
                fHoOnce = Util.FindField(tHighlightable, "once");
                fHoFlash = Util.FindField(tHighlightable, "flashing");
                fHoConst = Util.FindField(tHighlightable, "constantly");
                fHoTrans = Util.FindField(tHighlightable, "transitionActive");
            }
            tTodSky = Util.Find("TOD_Sky");
            tDof = Util.Find("DepthOfFieldScatter");
            tPostAa = Util.Find("AntialiasingAsPostEffect");
            tOrbitCam = Util.Find("OrbitCam");
            if (tOrbitCam != null)
            {
                fOrbitHighligh = Util.FindField(tOrbitCam, "highligh");
                fOrbitGoHide = Util.FindField(tOrbitCam, "GoHide");
                fOrbitGoAlpha = Util.FindField(tOrbitCam, "GoAlpha");
            }
            tGameGlobal = Util.Find("GameGlobal") ?? Util.Find("Heluo.Wulin.GameGlobal");
            if (tGameGlobal != null)
            {
                fGlobalMovie = Util.FindField(tGameGlobal, "m_bMovie");
                fGlobalBattle = Util.FindField(tGameGlobal, "m_bBattle");
                fGlobalHouseInside = Util.FindField(tGameGlobal, "m_bHouseInside");
            }
            tMapData = Util.Find("Heluo.Wulin.MapData");
            if (tMapData != null) fGoNpc = Util.FindField(tMapData, "go_Npc");
        }

        static void EnsureGlobalSnapshot()
        {
            if (globalSaved) return;
            origShadowCascades = QualitySettings.shadowCascades;
            origShadowDistance = QualitySettings.shadowDistance;
            origPixelLightCount = QualitySettings.pixelLightCount;
            origBlendWeights = QualitySettings.blendWeights;
            origLodBias = QualitySettings.lodBias;
            origMasterTextureLimit = QualitySettings.masterTextureLimit;
            origAntiAliasing = QualitySettings.antiAliasing;
            origAniso = QualitySettings.anisotropicFiltering;
            origVSyncCount = QualitySettings.vSyncCount;
            origTargetFrameRate = Application.targetFrameRate;
            origMaxDeltaTime = Time.maximumDeltaTime;
            globalSaved = true;
        }

        public static void Tick(bool enabled)
        {
            if (!enabled) return;

            string sc = "";
            try { sc = Application.loadedLevelName ?? ""; } catch { }
            int gen = LoadAccelerator.LoadGeneration;

            // 先检查切图或同场景重载（即使仍在加载期内，也立即清掉已销毁的旧场景快照）
            if (sc != lastScene || gen != lastLoadGen)
            {
                ClearSceneSnapshots();
                lastScene = sc;
                lastLoadGen = gen;
                sceneScanned = false;
                delayedRescanAt = 0f;
                lastCamCount = -1;
                cachedSkyLayer = -1;
                skyIsolatedNow = false;
                lastMovieState = false;
                lastBattleState = false;
                lastHouseInside = false;
                hlLastNpcChildCount = -1;
                sceneDirty = true;
                globalsDirty = true;
                vasTrimLogged = false;
            }

            if (LoadAccelerator.IsActive || sc == "Loading") return;

            EnsureReflection();
            EnsureGlobalSnapshot();

            bool movieNow = IsMoviePlaying();
            bool battleNow = IsInBattle();
            bool insideNow = IsHouseInside();
            if (movieNow != lastMovieState || battleNow != lastBattleState || insideNow != lastHouseInside)
            {
                lastMovieState = movieNow;
                lastBattleState = battleNow;
                lastHouseInside = insideNow;
                sceneDirty = true;
            }

            // 分辨率热变化（如 WindowScale 拖拽缩放或切全屏）：在智能适配档自动重算填充率维度
            if (HardwareProfile.RefreshPixels() && Config.Preset == "auto")
            {
                Config.RecomputeEffective();
                MarkAllDirty();
                if (Config.Verbose) Log.Line("resolution changed -> recomputed auto profile: " + Config.Summary());
            }

            // 32 位 VAS 实时监测
            HardwareProfile.PollMemory(false);
            bool wantVasTrim = Config.Effective.VasGuard && HardwareProfile.VasWarning;
            if (wantVasTrim != VasPressureTrimActive)
            {
                VasPressureTrimActive = wantVasTrim;
                sceneDirty = true;
                if (wantVasTrim && !vasTrimLogged)
                {
                    vasTrimLogged = true;
                    Log.Line("WARN 32-bit VAS high (" + HardwareProfile.UsedVasMB + "/" + HardwareProfile.TotalVasMB +
                             " MB): trimming RenderTexture memory (Bloom HDR off, SSAO/Highlight downsampled)");
                }
            }

            if (globalsDirty)
            {
                ApplyGlobals();
                globalsDirty = false;
            }

            // 场景对象仅在切图后扫描一次（+ 1.5s 延迟补扫一次兜底晚生成组件），绝不在游玩期周期性全场景 FindObjectsOfType！
            float now = Time.realtimeSinceStartup;
            if (!sceneScanned)
            {
                ScanSceneObjects();
                sceneScanned = true;
                delayedRescanAt = now + 1.5f;
                sceneDirty = true;
            }
            else if (delayedRescanAt > 0f && now >= delayedRescanAt)
            {
                delayedRescanAt = 0f;
                if (Camera.allCamerasCount != lastCamCount || camSnaps.Count == 0)
                {
                    ScanSceneObjects();
                    sceneDirty = true;
                }
            }

            if (sceneDirty)
            {
                ApplySceneSnapshots();
                sceneDirty = false;
            }
        }

        // 每帧 LateUpdate：根治 SSAO DepthNormals 泄漏 + 动态按需启闭 HighlightingEffect（零描边损失）
        public static void LateTick(bool enabled)
        {
            DepthLeakClearedLastFrame = false;
            HighlightIdleCulledLastFrame = false;
            if (!enabled) return;
            if (LoadAccelerator.IsActive) return;

            if (Config.Effective.FixDepthLeak)
            {
                foreach (KeyValuePair<int, CamSnap> kv in camSnaps)
                {
                    Camera cam = kv.Value.Cam;
                    if (cam == null || !cam.enabled) continue;
                    DepthTextureMode cur = cam.depthTextureMode;
                    if (cur == DepthTextureMode.None) continue;

                    bool needDepthNormals = false;
                    if (tSsao != null)
                    {
                        Behaviour ssao = cam.GetComponent(tSsao) as Behaviour;
                        if (ssao != null && ssao.enabled) needDepthNormals = true;
                    }

                    bool needDepth = needDepthNormals;
                    if (!needDepth && tDof != null)
                    {
                        Behaviour dof = cam.GetComponent(tDof) as Behaviour;
                        if (dof != null && dof.enabled) needDepth = true;
                    }
                    if (!needDepth && waterSnaps.Count > 0)
                    {
                        foreach (KeyValuePair<int, WaterSnap> wk in waterSnaps)
                        {
                            if (wk.Value.Comp == null || !wk.Value.Comp.enabled) continue;
                            if (fWaterQuality != null)
                            {
                                try
                                {
                                    int q = Convert.ToInt32(fWaterQuality.GetValue(wk.Value.Comp));
                                    if (q > 0) { needDepth = true; break; }
                                }
                                catch { needDepth = true; break; }
                            }
                            else { needDepth = true; break; }
                        }
                    }

                    DepthTextureMode desired = cur;
                    if (!needDepthNormals) desired = desired & (~DepthTextureMode.DepthNormals);
                    if (!needDepth) desired = desired & (~DepthTextureMode.Depth);

                    if (desired != cur)
                    {
                        cam.depthTextureMode = desired;
                        DepthLeakClearedLastFrame = true;
                    }
                }
            }

            UpdateHighlightingDynamicGate();
            UpdateWaterFrustumGate();
        }

        public static void RestoreFrustumCulledWaters()
        {
            int n = 0;
            foreach (KeyValuePair<int, WaterSnap> kv in waterSnaps)
            {
                WaterSnap ws = kv.Value;
                if (ws.FrustumCulled)
                {
                    if (ws.Comp != null) ws.Comp.enabled = ws.OrigCompEnabled;
                    ws.FrustumCulled = false;
                }
                if (ws.FrustumCulled) n++;
            }
            FrustumCulledWaters = n;
        }

        static void UpdateWaterFrustumGate()
        {
            if (waterSnaps.Count == 0) { FrustumCulledWaters = 0; return; }
            EffectiveSettings e = Config.Effective;
            if (lastMovieState || lastBattleState || SceneCuller.IsCaptureBypassActive || e == null ||
                (e.BalanceMode != "auto" && !e.CullFarLights))
            {
                if (FrustumCulledWaters > 0) RestoreFrustumCulledWaters();
                return;
            }

            float now = Time.realtimeSinceStartup;
            if (now < nextWaterFrustumAt) return;
            nextWaterFrustumAt = now + 0.10f;

            Camera cam = Camera.main;
            if (cam == null || !cam.enabled)
            {
                foreach (KeyValuePair<int, CamSnap> kv in camSnaps)
                {
                    if (kv.Value.Cam != null && kv.Value.Cam.enabled) { cam = kv.Value.Cam; break; }
                }
            }
            if (cam == null || !cam.enabled)
            {
                if (FrustumCulledWaters > 0) RestoreFrustumCulledWaters();
                return;
            }

            Plane[] planes = GeometryUtility.CalculateFrustumPlanes(cam);
            int culled = 0;
            foreach (KeyValuePair<int, WaterSnap> kv in waterSnaps)
            {
                WaterSnap ws = kv.Value;
                if (ws.Comp == null || ws.Ren == null || !ws.OrigCompEnabled || !ws.Comp.gameObject.activeInHierarchy)
                    continue;
                if (!ws.FrustumCulled && !ws.Comp.enabled) continue;

                Bounds wb = ws.Ren.bounds;
                wb.Expand(4f);
                bool visible = GeometryUtility.TestPlanesAABB(planes, wb);
                if (!visible)
                {
                    if (!ws.FrustumCulled && ws.Comp.enabled)
                    {
                        ws.Comp.enabled = false;
                        ws.FrustumCulled = true;
                    }
                    if (ws.FrustumCulled) culled++;
                }
                else if (ws.FrustumCulled)
                {
                    ws.Comp.enabled = ws.OrigCompEnabled;
                    ws.FrustumCulled = false;
                }
            }
            FrustumCulledWaters = culled;
        }

        static bool IsMoviePlaying()
        {
            if (fGlobalMovie == null) return false;
            try { return (bool)fGlobalMovie.GetValue(null); } catch { return false; }
        }

        static bool IsInBattle()
        {
            if (fGlobalBattle == null) return false;
            try { return (bool)fGlobalBattle.GetValue(null); } catch { return false; }
        }

        static bool IsHouseInside()
        {
            if (fGlobalHouseInside == null) return false;
            try { return (bool)fGlobalHouseInside.GetValue(null); } catch { return false; }
        }

        static void SyncLateHighlightables()
        {
            if (tMapData == null || fGoNpc == null || tHighlightable == null) return;
            object md = Util.GetSingleton(tMapData);
            if (md == null) return;
            GameObject goNpc = null;
            try { goNpc = fGoNpc.GetValue(md) as GameObject; } catch { }
            if (goNpc == null) return;
            int cc = goNpc.transform.childCount;
            if (cc == hlLastNpcChildCount) return;
            hlLastNpcChildCount = cc;

            UnityEngine.Object[] hs = UnityEngine.Object.FindObjectsOfType(tHighlightable);
            sceneHighlightables.Clear();
            for (int i = 0; i < hs.Length; i++)
            {
                Behaviour b = hs[i] as Behaviour;
                if (b != null) sceneHighlightables.Add(b);
            }
        }

        static void UpdateHighlightingDynamicGate()
        {
            if (hlSnaps.Count == 0) return;
            EffectiveSettings e = Config.Effective;
            if (e.HighlightMode != "fast") return;

            if (lastBattleState)
            {
                foreach (KeyValuePair<int, HighlightSnap> kv in hlSnaps)
                {
                    HighlightSnap snap = kv.Value;
                    if (snap.Comp != null && snap.Comp.enabled != snap.Enabled)
                        snap.Comp.enabled = snap.Enabled;
                }
                HighlightIdleCulledLastFrame = false;
                return;
            }

            SyncLateHighlightables();

            Behaviour playerHo = null;
            bool playerOccluded = false;
            if (orbitCamComp != null)
            {
                try
                {
                    if (fOrbitHighligh != null) playerHo = fOrbitHighligh.GetValue(orbitCamComp) as Behaviour;
                    if (fOrbitGoHide != null && (bool)fOrbitGoHide.GetValue(orbitCamComp)) playerOccluded = true;
                    if (!playerOccluded && fOrbitGoAlpha != null && (bool)fOrbitGoAlpha.GetValue(orbitCamComp)) playerOccluded = true;
                }
                catch { playerOccluded = true; }
            }

            bool anyLit = false;
            if (tHighlightable == null || fHoOnce == null || fHoFlash == null || fHoConst == null || fHoTrans == null)
            {
                anyLit = true;
            }
            else
            {
                for (int i = 0; i < sceneHighlightables.Count; i++)
                {
                    Behaviour ho = sceneHighlightables[i];
                    if (ho == null || !ho.enabled || !ho.gameObject.activeInHierarchy) continue;
                    // 主角未被屋檐/墙体遮挡（GoHide/GoAlpha 为 false）且无任何 NPC/物品高亮时，跳过全屏描边空跑（省 ~13ms/f）；
                    // 一旦走进房檐遮挡或鼠标悬停任一可交互物，当帧 LateUpdate 立即唤醒 HighlightingEffect，零视觉损失。
                    if (ho == playerHo && !playerOccluded) continue;
                    try
                    {
                        if ((bool)fHoOnce.GetValue(ho) || (bool)fHoFlash.GetValue(ho) ||
                            (bool)fHoConst.GetValue(ho) || (bool)fHoTrans.GetValue(ho))
                        {
                            anyLit = true;
                            break;
                        }
                    }
                    catch { anyLit = true; break; }
                }
            }

            foreach (KeyValuePair<int, HighlightSnap> kv in hlSnaps)
            {
                HighlightSnap snap = kv.Value;
                if (snap.Comp == null) continue;
                bool want = anyLit && snap.Enabled;
                if (snap.Comp.enabled != want)
                {
                    snap.Comp.enabled = want;
                    if (!want && fHlStencilBuffer != null)
                    {
                        try
                        {
                            RenderTexture sb = fHlStencilBuffer.GetValue(snap.Comp) as RenderTexture;
                            if (sb != null)
                            {
                                RenderTexture.ReleaseTemporary(sb);
                                fHlStencilBuffer.SetValue(snap.Comp, null);
                            }
                        }
                        catch { }
                    }
                }
            }
            HighlightIdleCulledLastFrame = !anyLit;
        }

        static void ApplyGlobals()
        {
            EffectiveSettings e = Config.Effective;

            // 1. 阴影级联与距离
            if (e.ShadowMode == "off")
            {
                QualitySettings.shadowCascades = 0;
                QualitySettings.shadowDistance = 0f;
            }
            else
            {
                if (e.ShadowMode == "2_cascades") QualitySettings.shadowCascades = 2;
                else if (e.ShadowMode == "1_cascade") QualitySettings.shadowCascades = 0;
                else QualitySettings.shadowCascades = origShadowCascades;

                int effShadowDist = AdaptiveBalancer.AdjustShadowDistance(e.ShadowDistance);
                if (effShadowDist > 0) QualitySettings.shadowDistance = (float)effShadowDist;
                else QualitySettings.shadowDistance = origShadowDistance;
            }

            // 2. 像素光源上限 / 蒙皮骨骼 / LOD / 贴图 / 抗锯齿 / 各向异性过滤
            int basePix = e.PixelLights >= 0 ? e.PixelLights : origPixelLightCount;
            QualitySettings.pixelLightCount = AdaptiveBalancer.AdjustPixelLights(basePix);

            if (e.SkinWeights == 1) QualitySettings.blendWeights = BlendWeights.OneBone;
            else if (e.SkinWeights == 2) QualitySettings.blendWeights = BlendWeights.TwoBones;
            else if (e.SkinWeights == 4) QualitySettings.blendWeights = BlendWeights.FourBones;
            else QualitySettings.blendWeights = origBlendWeights;

            QualitySettings.lodBias = e.LodBias > 0.05f ? e.LodBias : origLodBias;
            int baseTex = e.TextureLimit >= 0 ? e.TextureLimit : origMasterTextureLimit;
            QualitySettings.masterTextureLimit = AdaptiveBalancer.AdjustTextureLimit(baseTex);

            if (AdaptiveBalancer.WantDisableAniso) QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
            else if (AdaptiveBalancer.WantForceAniso) QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            else QualitySettings.anisotropicFiltering = origAniso;

            if (e.AaMode == "off" || e.AaMode == "fxaa_only") QualitySettings.antiAliasing = 0;
            else if (e.AaMode == "on") QualitySettings.antiAliasing = origAntiAliasing > 0 ? origAntiAliasing : 2;
            else QualitySettings.antiAliasing = origAntiAliasing;

            // 3. 垂直同步与帧率上限（读条阶段由 LoadAccelerator 接管）
            if (!LoadAccelerator.IsActive)
            {
                if (e.VsyncMode == "off") QualitySettings.vSyncCount = 0;
                else if (e.VsyncMode == "on") QualitySettings.vSyncCount = 1;
                else QualitySettings.vSyncCount = origVSyncCount;

                if (e.FpsCap == 0) Application.targetFrameRate = -1;
                else if (e.FpsCap > 0) Application.targetFrameRate = e.FpsCap;
                else Application.targetFrameRate = origTargetFrameRate;
            }

            // 4. 弱 CPU 物理步长防雪崩保护（原版 0.333s 钳位至 0.06s，最多 3 步 FixedUpdate）
            Time.maximumDeltaTime = e.PhysicsGuard ? Math.Min(origMaxDeltaTime, 0.06f) : origMaxDeltaTime;
        }

        static int EnsureDedicatedSkyLayer()
        {
            if (dedicatedSkyLayer >= 0) return dedicatedSkyLayer;
            for (int l = 29; l >= 20; l--)
            {
                if (string.IsNullOrEmpty(LayerMask.LayerToName(l)))
                {
                    dedicatedSkyLayer = l;
                    return dedicatedSkyLayer;
                }
            }
            dedicatedSkyLayer = 29;
            return dedicatedSkyLayer;
        }

        // 一次性采集当前场景的相机/方向光/水面/后处理/地形快照（仅切图时执行，运行时 O(1)）
        static void ScanSceneObjects()
        {
            lastCamCount = Camera.allCamerasCount;

            // 检测并记录 00Sky Dome 子树所在层（原版多位于 Default 0 层，隔离至空闲层后方能放心对 Layer 0 启用远距裁剪）
            if (tTodSky != null && skyNodeSnaps.Count == 0)
            {
                UnityEngine.Object skyObj = UnityEngine.Object.FindObjectOfType(tTodSky);
                Component skyComp = skyObj as Component;
                if (skyComp != null && skyComp.gameObject != null)
                {
                    cachedSkyLayer = skyComp.gameObject.layer;
                    Transform[] trs = skyComp.GetComponentsInChildren<Transform>(true);
                    for (int i = 0; i < trs.Length; i++)
                    {
                        if (trs[i] == null || trs[i].gameObject == null) continue;
                        SkyNodeSnap ss = new SkyNodeSnap();
                        ss.Go = trs[i].gameObject;
                        ss.OrigLayer = ss.Go.layer;
                        skyNodeSnaps.Add(ss);
                    }
                }
            }

            // 1. 世界主相机
            Camera[] cams = Camera.allCameras;
            for (int i = 0; i < cams.Length; i++)
            {
                Camera cam = cams[i];
                if (cam == null || !IsMainWorldCamera(cam)) continue;
                int id = cam.GetInstanceID();
                if (!camSnaps.ContainsKey(id))
                {
                    CamSnap snap = new CamSnap();
                    snap.Cam = cam;
                    snap.DepthMode = cam.depthTextureMode;
                    float[] lcd = cam.layerCullDistances;
                    snap.LayerCull = lcd != null ? (float[])lcd.Clone() : new float[32];
                    snap.LayerCullSpherical = cam.layerCullSpherical;
                    snap.CullingMask = cam.cullingMask;
                    camSnaps[id] = snap;
                    if (orbitCamComp == null && tOrbitCam != null && (cam.name == "ShiauYauGuCamera" || cam == Camera.main))
                        orbitCamComp = cam.GetComponent(tOrbitCam) as MonoBehaviour;
                }
            }

            // 2. 方向光
            Light[] lights = UnityEngine.Object.FindObjectsOfType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                Light l = lights[i];
                if (l == null || l.type != LightType.Directional) continue;
                int id = l.GetInstanceID();
                if (!dirLightSnaps.ContainsKey(id))
                {
                    LightSnap snap = new LightSnap();
                    snap.Light = l;
                    snap.Shadows = l.shadows;
                    dirLightSnaps[id] = snap;
                }
            }

            // 3. TasharenWater
            if (tWater != null && fWaterQuality != null && tWaterQuality != null)
            {
                UnityEngine.Object[] ws = UnityEngine.Object.FindObjectsOfType(tWater);
                for (int i = 0; i < ws.Length; i++)
                {
                    Behaviour b = ws[i] as Behaviour;
                    if (b == null) continue;
                    int id = b.GetInstanceID();
                    if (!waterSnaps.ContainsKey(id))
                    {
                        WaterSnap snap = new WaterSnap();
                        snap.Comp = b;
                        snap.Ren = b.renderer;
                        snap.OrigCompEnabled = b.enabled;
                        try { snap.Quality = fWaterQuality.GetValue(b); } catch { }
                        try { if (fWaterHighRefl != null) snap.HighReflMask = fWaterHighRefl.GetValue(b); } catch { }
                        try { if (fWaterMedRefl != null) snap.MedReflMask = fWaterMedRefl.GetValue(b); } catch { }
                        waterSnaps[id] = snap;
                    }
                }
            }

            // 4. SSAOEffectDepthCutoff
            if (tSsao != null)
            {
                UnityEngine.Object[] ss = UnityEngine.Object.FindObjectsOfType(tSsao);
                for (int i = 0; i < ss.Length; i++)
                {
                    Behaviour b = ss[i] as Behaviour;
                    if (b == null) continue;
                    int id = b.GetInstanceID();
                    if (!ssaoSnaps.ContainsKey(id))
                    {
                        SsaoSnap snap = new SsaoSnap();
                        snap.Comp = b;
                        snap.Enabled = b.enabled;
                        snap.Downsampling = fSsaoDown != null ? (int)fSsaoDown.GetValue(b) : 1;
                        snap.Blur = fSsaoBlur != null ? (int)fSsaoBlur.GetValue(b) : 2;
                        ssaoSnaps[id] = snap;
                    }
                }
            }

            // 5. Bloom
            if (tBloom != null)
            {
                UnityEngine.Object[] bs = UnityEngine.Object.FindObjectsOfType(tBloom);
                for (int i = 0; i < bs.Length; i++)
                {
                    Behaviour b = bs[i] as Behaviour;
                    if (b == null) continue;
                    int id = b.GetInstanceID();
                    if (!bloomSnaps.ContainsKey(id))
                    {
                        BloomSnap snap = new BloomSnap();
                        snap.Comp = b;
                        snap.Enabled = b.enabled;
                        if (fBloomQual != null) snap.Quality = fBloomQual.GetValue(b);
                        if (fBloomHdr != null) snap.Hdr = fBloomHdr.GetValue(b);
                        if (fBloomDoHdr != null) snap.DoHdr = (bool)fBloomDoHdr.GetValue(b);
                        if (fBloomIter != null) snap.Iterations = (int)fBloomIter.GetValue(b);
                        bloomSnaps[id] = snap;
                    }
                }
            }

            // 6. HighlightingEffect + HighlightableObject 列表
            if (tHighlight != null)
            {
                UnityEngine.Object[] hs = UnityEngine.Object.FindObjectsOfType(tHighlight);
                for (int i = 0; i < hs.Length; i++)
                {
                    Behaviour b = hs[i] as Behaviour;
                    if (b == null) continue;
                    int id = b.GetInstanceID();
                    if (!hlSnaps.ContainsKey(id))
                    {
                        HighlightSnap snap = new HighlightSnap();
                        snap.Comp = b;
                        snap.Enabled = b.enabled;
                        snap.Downsample = fHlDown != null ? (int)fHlDown.GetValue(b) : 2;
                        snap.Iterations = fHlIter != null ? (int)fHlIter.GetValue(b) : 3;
                        hlSnaps[id] = snap;
                    }
                }
            }
            if (tHighlightable != null)
            {
                UnityEngine.Object[] hoList = UnityEngine.Object.FindObjectsOfType(tHighlightable);
                sceneHighlightables.Clear();
                for (int i = 0; i < hoList.Length; i++)
                {
                    Behaviour b = hoList[i] as Behaviour;
                    if (b != null) sceneHighlightables.Add(b);
                }
            }

            // 6b. AntialiasingAsPostEffect（FXAA 后处理）
            if (tPostAa != null)
            {
                UnityEngine.Object[] aas = UnityEngine.Object.FindObjectsOfType(tPostAa);
                for (int i = 0; i < aas.Length; i++)
                {
                    Behaviour b = aas[i] as Behaviour;
                    if (b == null) continue;
                    int id = b.GetInstanceID();
                    if (!postAaSnaps.ContainsKey(id))
                    {
                        BoolCompSnap snap = new BoolCompSnap();
                        snap.Comp = b;
                        snap.Enabled = b.enabled;
                        postAaSnaps[id] = snap;
                    }
                }
            }

            // 7. Terrain（大地图 M0000）
            Terrain[] ters = UnityEngine.Object.FindObjectsOfType<Terrain>();
            for (int i = 0; i < ters.Length; i++)
            {
                Terrain t = ters[i];
                if (t == null) continue;
                int id = t.GetInstanceID();
                if (!terSnaps.ContainsKey(id))
                {
                    TerrainSnap snap = new TerrainSnap();
                    snap.Ter = t;
                    snap.CastShadows = t.castShadows;
                    snap.PixelError = t.heightmapPixelError;
                    snap.DetailDist = t.detailObjectDistance;
                    snap.TreeDist = t.treeDistance;
                    snap.BillboardDist = t.treeBillboardDistance;
                    snap.BasemapDist = t.basemapDistance;
                    terSnaps[id] = snap;
                }
            }
        }

        // O(1) 将当前配置应用到已缓存的场景快照（零 FindObjectsOfType 开销）
        static void ApplySceneSnapshots()
        {
            EffectiveSettings e = Config.Effective;

            int targetSkyLayer = EnsureDedicatedSkyLayer();
            bool suspendPerf = lastMovieState || lastBattleState || lastHouseInside;
            bool isolateSky = (e.CameraCull != "vanilla" && !suspendPerf && skyNodeSnaps.Count > 0 && cachedSkyLayer >= 0 && cachedSkyLayer != targetSkyLayer);
            int skyLayerArg = cachedSkyLayer;
            if (isolateSky)
            {
                for (int i = 0; i < skyNodeSnaps.Count; i++)
                    if (skyNodeSnaps[i].Go != null) skyNodeSnaps[i].Go.layer = targetSkyLayer;
                skyIsolatedNow = true;
                skyLayerArg = targetSkyLayer;
            }
            else
            {
                for (int i = 0; i < skyNodeSnaps.Count; i++)
                    if (skyNodeSnaps[i].Go != null) skyNodeSnaps[i].Go.layer = skyNodeSnaps[i].OrigLayer;
                skyIsolatedNow = false;
            }

            foreach (KeyValuePair<int, CamSnap> kv in camSnaps)
            {
                if (kv.Value.Cam != null) ApplyCameraCull(kv.Value.Cam, kv.Value, e.CameraCull, skyLayerArg);
            }

            foreach (KeyValuePair<int, LightSnap> kv in dirLightSnaps)
            {
                if (kv.Value.Light != null)
                    kv.Value.Light.shadows = (e.ShadowMode == "off") ? LightShadows.None : kv.Value.Shadows;
            }

            if (fWaterQuality != null && tWaterQuality != null)
            {
                int origSkyBit = (cachedSkyLayer >= 0 && cachedSkyLayer < 32) ? (1 << cachedSkyLayer) : 0;
                foreach (KeyValuePair<int, WaterSnap> kv in waterSnaps)
                {
                    Behaviour b = kv.Value.Comp;
                    if (b == null) continue;
                    try
                    {
                        if (e.WaterQuality == "vanilla")
                        {
                            if (kv.Value.Quality != null) fWaterQuality.SetValue(b, kv.Value.Quality);
                        }
                        else
                        {
                            int qVal = MapWaterQuality(e.WaterQuality);
                            if (qVal >= 0) fWaterQuality.SetValue(b, Enum.ToObject(tWaterQuality, qVal));
                        }
                        if (skyIsolatedNow && dedicatedSkyLayer >= 0)
                        {
                            if (fWaterHighRefl != null && kv.Value.HighReflMask is LayerMask)
                            {
                                int v = ((LayerMask)kv.Value.HighReflMask).value;
                                if ((v & 1) != 0 || (origSkyBit != 0 && (v & origSkyBit) != 0))
                                    fWaterHighRefl.SetValue(b, (LayerMask)(v | (1 << dedicatedSkyLayer)));
                            }
                            if (fWaterMedRefl != null && kv.Value.MedReflMask is LayerMask)
                            {
                                int v = ((LayerMask)kv.Value.MedReflMask).value;
                                if ((v & 1) != 0 || (origSkyBit != 0 && (v & origSkyBit) != 0))
                                    fWaterMedRefl.SetValue(b, (LayerMask)(v | (1 << dedicatedSkyLayer)));
                            }
                        }
                        else
                        {
                            if (fWaterHighRefl != null && kv.Value.HighReflMask != null) fWaterHighRefl.SetValue(b, kv.Value.HighReflMask);
                            if (fWaterMedRefl != null && kv.Value.MedReflMask != null) fWaterMedRefl.SetValue(b, kv.Value.MedReflMask);
                        }
                    }
                    catch { }
                }
            }

            foreach (KeyValuePair<int, BoolCompSnap> kv in postAaSnaps)
            {
                Behaviour b = kv.Value.Comp;
                if (b == null) continue;
                b.enabled = (e.AaMode == "off") ? false : kv.Value.Enabled;
            }

            foreach (KeyValuePair<int, SsaoSnap> kv in ssaoSnaps)
            {
                SsaoSnap snap = kv.Value;
                Behaviour b = snap.Comp;
                if (b == null) continue;
                string mode = e.SsaoMode;
                if (VasPressureTrimActive && mode == "vanilla") mode = "half_res";

                if (mode == "off")
                {
                    b.enabled = false;
                }
                else if (mode == "half_res")
                {
                    b.enabled = snap.Enabled;
                    if (fSsaoDown != null) fSsaoDown.SetValue(b, Math.Max(snap.Downsampling, 2));
                    if (fSsaoBlur != null) fSsaoBlur.SetValue(b, Math.Min(snap.Blur, 1));
                }
                else
                {
                    b.enabled = snap.Enabled;
                    if (fSsaoDown != null) fSsaoDown.SetValue(b, snap.Downsampling);
                    if (fSsaoBlur != null) fSsaoBlur.SetValue(b, snap.Blur);
                }
            }

            foreach (KeyValuePair<int, BloomSnap> kv in bloomSnaps)
            {
                BloomSnap snap = kv.Value;
                Behaviour b = snap.Comp;
                if (b == null) continue;
                string mode = AdaptiveBalancer.AdjustBloomMode(e.BloomMode);
                if (VasPressureTrimActive && mode == "vanilla") mode = "no_hdr";

                try
                {
                    if (mode == "off")
                    {
                        b.enabled = false;
                    }
                    else if (mode == "cheap")
                    {
                        b.enabled = snap.Enabled;
                        if (fBloomQual != null && tBloomQual != null) fBloomQual.SetValue(b, Enum.ToObject(tBloomQual, 0));
                        if (fBloomHdr != null && tBloomHdr != null) fBloomHdr.SetValue(b, Enum.ToObject(tBloomHdr, 2));
                        if (fBloomDoHdr != null) fBloomDoHdr.SetValue(b, false);
                        if (fBloomIter != null) fBloomIter.SetValue(b, Math.Min(snap.Iterations, 2));
                    }
                    else if (mode == "no_hdr")
                    {
                        b.enabled = snap.Enabled;
                        if (fBloomQual != null && snap.Quality != null) fBloomQual.SetValue(b, snap.Quality);
                        if (fBloomHdr != null && tBloomHdr != null) fBloomHdr.SetValue(b, Enum.ToObject(tBloomHdr, 2));
                        if (fBloomDoHdr != null) fBloomDoHdr.SetValue(b, false);
                        if (fBloomIter != null) fBloomIter.SetValue(b, Math.Min(snap.Iterations, 2));
                    }
                    else
                    {
                        b.enabled = snap.Enabled;
                        if (fBloomQual != null && snap.Quality != null) fBloomQual.SetValue(b, snap.Quality);
                        if (fBloomHdr != null && snap.Hdr != null) fBloomHdr.SetValue(b, snap.Hdr);
                        if (fBloomDoHdr != null) fBloomDoHdr.SetValue(b, snap.DoHdr);
                        if (fBloomIter != null) fBloomIter.SetValue(b, snap.Iterations);
                    }
                }
                catch { }
            }

            foreach (KeyValuePair<int, HighlightSnap> kv in hlSnaps)
            {
                HighlightSnap snap = kv.Value;
                Behaviour b = snap.Comp;
                if (b == null) continue;
                string mode = e.HighlightMode;
                if (VasPressureTrimActive && mode == "vanilla") mode = "fast";

                if (mode == "off")
                {
                    b.enabled = false;
                }
                else if (mode == "fast")
                {
                    b.enabled = snap.Enabled;
                    int baseDs = (HardwareProfile.Pixels == PixelTier.HiDpi || VasPressureTrimActive) ? 4 : Math.Max(snap.Downsample, 2);
                    int ds = AdaptiveBalancer.AdjustHighlightDownsample(baseDs);
                    if (fHlDown != null) fHlDown.SetValue(b, ds);
                    if (fHlIter != null) fHlIter.SetValue(b, Math.Min(snap.Iterations, 1));
                }
                else
                {
                    b.enabled = snap.Enabled;
                    if (fHlDown != null) fHlDown.SetValue(b, snap.Downsample);
                    if (fHlIter != null) fHlIter.SetValue(b, snap.Iterations);
                }
            }

            foreach (KeyValuePair<int, TerrainSnap> kv in terSnaps)
            {
                TerrainSnap snap = kv.Value;
                Terrain t = snap.Ter;
                if (t == null) continue;
                if (e.TerrainLod == "fast")
                {
                    t.castShadows = false;
                    t.heightmapPixelError = Math.Max(snap.PixelError, 16f);
                    t.detailObjectDistance = Math.Min(snap.DetailDist, 45f);
                    t.treeDistance = Math.Min(snap.TreeDist, 260f);
                    t.treeBillboardDistance = Math.Min(snap.BillboardDist, 30f);
                    t.basemapDistance = Math.Min(snap.BasemapDist, 250f);
                }
                else if (e.TerrainLod == "balanced")
                {
                    t.castShadows = false;
                    t.heightmapPixelError = Math.Max(snap.PixelError, 10f);
                    t.detailObjectDistance = Math.Min(snap.DetailDist, 60f);
                    t.treeDistance = Math.Min(snap.TreeDist, 450f);
                    t.treeBillboardDistance = Math.Min(snap.BillboardDist, 40f);
                    t.basemapDistance = Math.Min(snap.BasemapDist, 450f);
                }
                else
                {
                    t.castShadows = snap.CastShadows;
                    t.heightmapPixelError = snap.PixelError;
                    t.detailObjectDistance = snap.DetailDist;
                    t.treeDistance = snap.TreeDist;
                    t.treeBillboardDistance = snap.BillboardDist;
                    t.basemapDistance = snap.BasemapDist;
                }
            }
        }

        static bool IsMainWorldCamera(Camera c)
        {
            if (c == null) return false;
            if (c.orthographic) return false;
            if (c.targetTexture != null) return false;
            string n = c.name ?? "";
            if (n == "WindowScaleBlack" || n == "HighlightingCamera" || n.StartsWith("Mirror Refl Camera")) return false;
            Transform root = c.transform != null ? c.transform.root : null;
            if (root != null && (root.name == "UI Root" || root.name == "UI_NGUI")) return false;
            return true;
        }

        static void ApplyCameraCull(Camera cam, CamSnap snap, string mode, int skyLayer)
        {
            // 仅对城镇/地图主相机（ShiauYauGuCamera）启用分层远裁剪，且绝不裁剪天空盒/地形/水面所在层，室内恢复原版裁剪
            if (mode == "vanilla" || lastMovieState || lastBattleState || lastHouseInside || (cam.name != "ShiauYauGuCamera" && cam != Camera.main))
            {
                cam.layerCullDistances = (float[])snap.LayerCull.Clone();
                cam.layerCullSpherical = snap.LayerCullSpherical;
                cam.cullingMask = snap.CullingMask;
                return;
            }

            if (skyIsolatedNow && dedicatedSkyLayer >= 0)
                cam.cullingMask = snap.CullingMask | (1 << dedicatedSkyLayer);
            else
                cam.cullingMask = snap.CullingMask;

            // 大地图 M0000 视距本身更广，阈值加宽避免山峰提前消失
            bool isBigMap = (lastScene == "M0000");
            float dist = mode == "aggressive"
                ? (isBigMap ? 180f : 68f)
                : (isBigMap ? 260f : 96f);

            // 若相机本身的 farClipPlane 已小于等于目标裁剪距（例如杭州远裁面已为 35m），保持原版线性近/远裁，
            // 不启用 layerCullDistances/layerCullSpherical 以免对全城几万网格额外做球形距离计算。
            if (dist >= cam.farClipPlane - 0.5f)
            {
                cam.layerCullDistances = (float[])snap.LayerCull.Clone();
                cam.layerCullSpherical = snap.LayerCullSpherical;
                return;
            }

            float[] arr = (float[])snap.LayerCull.Clone();
            for (int l = 0; l < 32; l++)
            {
                // 跳过 Water(4)、UI(5)、Layer 31 以及隔离后的天空盒层（当 00Sky Dome 隔离后不再跳过 Layer 0/8！）
                if (l == 4 || l == 5 || l == 31 || l == skyLayer) continue;
                string ln = LayerMask.LayerToName(l);
                if (!string.IsNullOrEmpty(ln))
                {
                    string u = ln.ToUpperInvariant();
                    if (u.IndexOf("SKY") >= 0 || u.IndexOf("WATER") >= 0 || u.IndexOf("UI") >= 0 || u.IndexOf("TERRAIN") >= 0)
                        continue;
                }
                if (arr[l] <= 0.01f || arr[l] > dist) arr[l] = dist;
            }
            if (skyIsolatedNow && skyLayer >= 0 && skyLayer < 32)
                arr[skyLayer] = 0f;
            cam.layerCullDistances = arr;
            cam.layerCullSpherical = true;
        }

        static int MapWaterQuality(string q)
        {
            // TasharenWater.Quality: Fastest=0, Low=1, Medium=2, High=3, Uber=4
            switch (q)
            {
                case "fastest": return 0;
                case "low": return 1;
                case "medium": return 2;
                case "high": return 3;
                default: return -1;
            }
        }

        static void ClearSceneSnapshots()
        {
            camSnaps.Clear();
            dirLightSnaps.Clear();
            waterSnaps.Clear();
            ssaoSnaps.Clear();
            bloomSnaps.Clear();
            hlSnaps.Clear();
            postAaSnaps.Clear();
            terSnaps.Clear();
            skyNodeSnaps.Clear();
            sceneHighlightables.Clear();
            orbitCamComp = null;
            skyIsolatedNow = false;
            FrustumCulledWaters = 0;
            nextWaterFrustumAt = 0f;
        }

        public static void RestoreAll()
        {
            // 还原全局设置
            if (globalSaved)
            {
                QualitySettings.shadowCascades = origShadowCascades;
                QualitySettings.shadowDistance = origShadowDistance;
                QualitySettings.pixelLightCount = origPixelLightCount;
                QualitySettings.blendWeights = origBlendWeights;
                QualitySettings.lodBias = origLodBias;
                QualitySettings.masterTextureLimit = origMasterTextureLimit;
                QualitySettings.antiAliasing = origAntiAliasing;
                QualitySettings.anisotropicFiltering = origAniso;
                QualitySettings.vSyncCount = origVSyncCount;
                Application.targetFrameRate = origTargetFrameRate;
                Time.maximumDeltaTime = origMaxDeltaTime;
            }

            RestoreFrustumCulledWaters();

            // 还原天空层与相机掩码
            for (int i = 0; i < skyNodeSnaps.Count; i++)
                if (skyNodeSnaps[i].Go != null) skyNodeSnaps[i].Go.layer = skyNodeSnaps[i].OrigLayer;
            skyIsolatedNow = false;

            // 还原场景组件
            foreach (KeyValuePair<int, CamSnap> kv in camSnaps)
            {
                if (kv.Value.Cam == null) continue;
                kv.Value.Cam.depthTextureMode = kv.Value.DepthMode;
                kv.Value.Cam.layerCullDistances = (float[])kv.Value.LayerCull.Clone();
                kv.Value.Cam.layerCullSpherical = kv.Value.LayerCullSpherical;
                kv.Value.Cam.cullingMask = kv.Value.CullingMask;
            }
            foreach (KeyValuePair<int, LightSnap> kv in dirLightSnaps)
                if (kv.Value.Light != null) kv.Value.Light.shadows = kv.Value.Shadows;

            foreach (KeyValuePair<int, WaterSnap> kv in waterSnaps)
            {
                if (kv.Value.Comp == null) continue;
                try
                {
                    if (fWaterQuality != null && kv.Value.Quality != null) fWaterQuality.SetValue(kv.Value.Comp, kv.Value.Quality);
                    if (fWaterHighRefl != null && kv.Value.HighReflMask != null) fWaterHighRefl.SetValue(kv.Value.Comp, kv.Value.HighReflMask);
                    if (fWaterMedRefl != null && kv.Value.MedReflMask != null) fWaterMedRefl.SetValue(kv.Value.Comp, kv.Value.MedReflMask);
                }
                catch { }
            }
            foreach (KeyValuePair<int, BoolCompSnap> kv in postAaSnaps)
            {
                if (kv.Value.Comp != null) kv.Value.Comp.enabled = kv.Value.Enabled;
            }
            foreach (KeyValuePair<int, SsaoSnap> kv in ssaoSnaps)
            {
                if (kv.Value.Comp == null) continue;
                kv.Value.Comp.enabled = kv.Value.Enabled;
                if (fSsaoDown != null) fSsaoDown.SetValue(kv.Value.Comp, kv.Value.Downsampling);
                if (fSsaoBlur != null) fSsaoBlur.SetValue(kv.Value.Comp, kv.Value.Blur);
            }
            foreach (KeyValuePair<int, BloomSnap> kv in bloomSnaps)
            {
                if (kv.Value.Comp == null) continue;
                kv.Value.Comp.enabled = kv.Value.Enabled;
                try
                {
                    if (fBloomQual != null && kv.Value.Quality != null) fBloomQual.SetValue(kv.Value.Comp, kv.Value.Quality);
                    if (fBloomHdr != null && kv.Value.Hdr != null) fBloomHdr.SetValue(kv.Value.Comp, kv.Value.Hdr);
                    if (fBloomDoHdr != null) fBloomDoHdr.SetValue(kv.Value.Comp, kv.Value.DoHdr);
                    if (fBloomIter != null) fBloomIter.SetValue(kv.Value.Comp, kv.Value.Iterations);
                }
                catch { }
            }
            foreach (KeyValuePair<int, HighlightSnap> kv in hlSnaps)
            {
                if (kv.Value.Comp == null) continue;
                kv.Value.Comp.enabled = kv.Value.Enabled;
                if (fHlDown != null) fHlDown.SetValue(kv.Value.Comp, kv.Value.Downsample);
                if (fHlIter != null) fHlIter.SetValue(kv.Value.Comp, kv.Value.Iterations);
            }
            foreach (KeyValuePair<int, TerrainSnap> kv in terSnaps)
            {
                if (kv.Value.Ter == null) continue;
                kv.Value.Ter.castShadows = kv.Value.CastShadows;
                kv.Value.Ter.heightmapPixelError = kv.Value.PixelError;
                kv.Value.Ter.detailObjectDistance = kv.Value.DetailDist;
                kv.Value.Ter.treeDistance = kv.Value.TreeDist;
                kv.Value.Ter.treeBillboardDistance = kv.Value.BillboardDist;
                kv.Value.Ter.basemapDistance = kv.Value.BasemapDist;
            }

            VasPressureTrimActive = false;
            MarkAllDirty();
        }
    }
}
