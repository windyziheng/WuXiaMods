// SceneCuller.cs - 远距点光源裁剪（含灯笼 OminLightSwitvh 防 2 秒齐发卡顿）与远距非剧情 NPC 离屏裁剪。
//
// 严格遵循零每帧全场景扫描原则：
//   * 仅在切图完成时建索引一次（MapNpc 延迟加载期间仅检查 childCount 增量追加）；
//   * 每 0.25s 用平方距离 + 迟滞带宽更新裁剪状态，无边界闪烁；
//   * 剧情过场（GameGlobal.m_bMovie == true）或 F9 停用时当帧全部精确还原；
//   * 绝不开关 NavMeshAgent.enabled（避免 Unity 打印大量 NavMesh 警告日志）。
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using UnityEngine;
using WuxiaMod;

namespace PerfBoost
{
    public static class SceneCuller
    {
        sealed class LightEntry
        {
            public Light Light;
            public Transform Tr;
            public bool OrigLightEnabled;
            public LightRenderMode OrigRenderMode;
            public List<Behaviour> Scripts;
            public List<bool> OrigScriptEnabled;
            public bool Culled;
            public bool VertexOffloaded;
        }

        sealed class NpcEntry
        {
            public Transform Tr;
            public Behaviour NpcCollider;
            public bool OrigColliderEnabled;
            public List<SkinnedMeshRenderer> Skins;
            public List<bool> OrigOffscreen;
            public List<Animation> Anims;
            public List<AnimationCullingType> OrigAnimCull;
            public List<Animator> Animators;
            public List<AnimatorCullingMode> OrigAnimatorCull;
            public bool OffscreenApplied;
            public bool Culled;
        }

        sealed class IndoorRoomEntry
        {
            public Behaviour Portal;
            public Transform AnchorTr;
            public Renderer[] Renderers;
            public bool[] OrigRenEnabled;
            public Light[] Lights;
            public bool[] OrigLightEnabled;
            public ParticleSystem[] Particles;
            public bool[] OrigPartPlay;
            public bool Culled;
        }

        sealed class ParticleEntry
        {
            public ParticleSystem Ps;
            public Renderer Ren;
            public Transform Tr;
            public Behaviour AtDay;
            public Behaviour AtNight;
            public Behaviour AtWeather;
            public bool OrigRenEnabled;
            public bool OrigDayEnabled;
            public bool OrigNightEnabled;
            public bool OrigWeatherEnabled;
            public bool WasPlaying;
            public bool Culled;
        }

        sealed class WaterScrollEntry
        {
            public Behaviour Comp;
            public Transform Tr;
            public bool OrigEnabled;
            public bool Culled;
        }

        sealed class WorldRenEntry
        {
            public Renderer Ren;
            public float Cx, Cy, Cz;
            public float Radius;
            public bool OrigEnabled;
            public bool OrigCastShadow;
            public bool CulledByDist;
            public bool ShadowCulled;
        }

        sealed class WorldAnimEntry
        {
            public Animation Anim;
            public Transform Tr;
            public AnimationCullingType OrigCull;
            public bool OrigEnabled;
            public bool Culled;
        }

        sealed class WorldBehavEntry
        {
            public Behaviour Comp;
            public Transform Tr;
            public bool OrigEnabled;
            public bool Culled;
        }

        sealed class RopeRbEntry
        {
            public Rigidbody Rb;
            public Transform Tr;
            public bool OrigKinematic;
            public bool Culled;
        }

        static bool reflReady;
        static Type tMapData, tNpcCollider, tOmin, tNoiseLight, tLightNight, tLightDay, tLightWeather;
        static Type tPortalEffect, tPartDay, tPartNight, tPartWeather, tUvWater;
        static Type tHighlightable, tTreasureBox, tStore, tMoveScene, tMovieCube, tDoorOpen, tTashWater, tTodSky, tRopeLink;
        static Type tUiDrawCall, tUiWidget, tUiPanel;
        static FieldInfo fGoNpc, fMovie, fBattle, fHouseInside, fNpcTalk, fOminTime;
        static FieldInfo fPeAllRoom, fPeOutToOut, fPeMouseHit, fPeInsidePos;

        static string indexedScene = "";
        static int indexedLoadGen = -1;
        static bool sceneExtrasIndexed;
        static float sceneIndexedAt;
        static int indexedNpcChildCount = -1;
        static float nextUpdate;
        static float nextWorldCheck;
        static float nextNpcCheck;
        static Transform cachedFocus;
        static float nextFocusLookup;

        static bool captureBypass;
        static bool lastWorldCamValid;
        static Vector3 lastWorldCamPos;
        static float lastWorldFar;
        static string lastWorldSig = "";

        sealed class WorldScanBuffer
        {
            public int Gen;
            public int Count;
            public float[] Cx, Cy, Cz, Rad;
            public bool[] OrigCastShadow;
        }

        static WorldScanBuffer scanBuf;
        static bool[] syncCulled = new bool[0];
        static bool[] syncShadow = new bool[0];
        static bool[] workerInCulled = new bool[0];
        static bool[] workerInShadow = new bool[0];
        static int[] outCullIdx = new int[0];
        static bool[] outCullVal = new bool[0];
        static int[] outShIdx = new int[0];
        static bool[] outShVal = new bool[0];
        static volatile int outCullCnt;
        static volatile int outShCnt;
        static volatile int outTotalCulled;
        static volatile int outTotalShadows;
        static volatile int worldJobGen;
        static volatile int bgJobState; // 0=Idle, 1=Running, 2=Ready
        static volatile int bgJobGen;
        static volatile int bgResultGen;
        static volatile bool bgStopRequested;
        static volatile bool bgWorkerAlive;
        static Thread bgWorkerThread;
        static AutoResetEvent bgWakeEvent;
        static WorldScanBuffer jobScanBuf;
        static float jobCamX, jobCamY, jobCamZ, jobFar, jobFarPad, jobSmallShadowCut, jobMicroRad, jobMicroOnSq, jobMicroOffSq;

        static readonly List<LightEntry> lightEntries = new List<LightEntry>();
        static readonly List<NpcEntry> npcEntries = new List<NpcEntry>();
        static readonly List<IndoorRoomEntry> indoorEntries = new List<IndoorRoomEntry>();
        static readonly List<ParticleEntry> particleEntries = new List<ParticleEntry>();
        static readonly List<WaterScrollEntry> waterScrollEntries = new List<WaterScrollEntry>();
        static readonly List<WorldRenEntry> worldRenEntries = new List<WorldRenEntry>();
        static readonly List<WorldAnimEntry> worldAnimEntries = new List<WorldAnimEntry>();
        static readonly List<WorldBehavEntry> worldBehavEntries = new List<WorldBehavEntry>();
        static readonly List<RopeRbEntry> ropeRbEntries = new List<RopeRbEntry>();
        static readonly HashSet<int> indexedNpcIds = new HashSet<int>();
        static readonly HashSet<int> indoorObjIds = new HashSet<int>();
        static readonly HashSet<int> protectedWorldIds = new HashSet<int>();

        public static int TotalPointLights { get { return lightEntries.Count; } }
        public static int CulledPointLights { get; private set; }
        public static int VertexOffloadedLights { get; private set; }
        public static int StaggeredLanterns { get; private set; }
        public static int TotalTrackedNpcs { get { return npcEntries.Count; } }
        public static int CulledNpcs { get; private set; }
        public static int TotalIndoorRenderers { get { return TotalIndoorRenderersVal; } }
        static int TotalIndoorRenderersVal;
        public static int CulledIndoorRenderers { get; private set; }
        public static int TotalParticles { get { return particleEntries.Count; } }
        public static int CulledParticles { get; private set; }
        public static int TotalWaterScrollers { get { return waterScrollEntries.Count; } }
        public static int CulledWaterScrollers { get; private set; }
        public static int TotalWorldRenderers { get { return worldRenEntries.Count; } }
        public static int CulledWorldRenderers { get; private set; }
        public static int CulledSmallShadows { get; private set; }
        public static int CulledWorldAnims { get; private set; }
        public static int CulledRopeBodies { get; private set; }
        public static int BgCullJobsCompleted { get; private set; }
        public static bool IsBgWorkerAlive { get { return bgWorkerAlive; } }
        public static bool IsCaptureBypassActive { get { return captureBypass; } }

        public static void InvalidateWorldCache()
        {
            lastWorldCamValid = false;
            worldJobGen++;
            bgJobState = 0;
        }

        public static void ShutdownWorker()
        {
            bgStopRequested = true;
            worldJobGen++;
            bgJobState = 0;
            if (bgWakeEvent != null)
            {
                try { bgWakeEvent.Set(); } catch { }
            }
            Thread t = bgWorkerThread;
            bgWorkerThread = null;
            if (t != null)
            {
                try { t.Join(300); } catch { }
            }
            bgWorkerAlive = false;
            if (bgWakeEvent != null)
            {
                try { bgWakeEvent.Close(); } catch { }
                bgWakeEvent = null;
            }
        }

        static void EnsureReflection()
        {
            if (reflReady) return;
            reflReady = true;

            tMapData = Util.Find("Heluo.Wulin.MapData");
            if (tMapData != null) fGoNpc = Util.FindField(tMapData, "go_Npc");

            Type tGg = Util.Find("GameGlobal") ?? Util.Find("Heluo.Wulin.GameGlobal");
            if (tGg != null)
            {
                fMovie = Util.FindField(tGg, "m_bMovie");
                fBattle = Util.FindField(tGg, "m_bBattle");
                fHouseInside = Util.FindField(tGg, "m_bHouseInside");
            }

            tNpcCollider = Util.Find("NpcCollider");
            if (tNpcCollider != null) fNpcTalk = Util.FindField(tNpcCollider, "m_bTalk");

            tOmin = Util.Find("OminLightSwitvh");
            if (tOmin != null) fOminTime = Util.FindField(tOmin, "time");
            tNoiseLight = Util.Find("NoiseLight");
            tLightNight = Util.Find("LightAtNight");
            tLightDay = Util.Find("LightAtDay");
            tLightWeather = Util.Find("LightAtWeather");

            tPortalEffect = Util.Find("PortalEffect");
            if (tPortalEffect != null)
            {
                fPeAllRoom = Util.FindField(tPortalEffect, "AllRoomThing");
                fPeOutToOut = Util.FindField(tPortalEffect, "OutToOutSide");
                fPeMouseHit = Util.FindField(tPortalEffect, "mousehit");
                fPeInsidePos = Util.FindField(tPortalEffect, "PortalInsidePosition");
            }
            tPartDay = Util.Find("ParticleAtDay");
            tPartNight = Util.Find("ParticleAtNight");
            tPartWeather = Util.Find("ParticleAtWeather");
            tUvWater = Util.Find("UVScroller_waterXY");
            tHighlightable = Util.Find("HighlightableObject");
            tTreasureBox = Util.Find("TreasureBox");
            tStore = Util.Find("Store");
            tMoveScene = Util.Find("MoveScene");
            tMovieCube = Util.Find("MovieEventCube");
            tDoorOpen = Util.Find("DoorOpen");
            tTashWater = Util.Find("TasharenWater");
            tTodSky = Util.Find("TOD_Sky");
            tRopeLink = Util.Find("UltimateRopeLink");
            tUiDrawCall = Ngui.T("UIDrawCall") ?? Util.Find("UIDrawCall");
            tUiWidget = Ngui.T("UIWidget") ?? Util.Find("UIWidget");
            tUiPanel = Ngui.T("UIPanel") ?? Util.Find("UIPanel");
        }

        // 供 WuxiaMap.MapCapture 在正交俯拍瞬间同步恢复被裁剪的室外建筑网格，确保地图 100% 完整
        public static void SetCaptureBypass(bool bypass)
        {
            captureBypass = bypass;
            worldJobGen++;
            bgJobState = 0;
            if (bypass)
            {
                RenderOptimizer.RestoreFrustumCulledWaters();
                for (int i = 0; i < worldRenEntries.Count; i++)
                {
                    WorldRenEntry wr = worldRenEntries[i];
                    if (wr.CulledByDist && wr.Ren != null)
                    {
                        wr.Ren.enabled = wr.OrigEnabled;
                        wr.CulledByDist = false;
                    }
                    if (i < syncCulled.Length) syncCulled[i] = false;
                }
                CulledWorldRenderers = 0;
                lastWorldCamValid = false;
            }
            else
            {
                lastWorldCamValid = false;
                if (PerfDriver.IsGateEnabled && sceneExtrasIndexed)
                {
                    try
                    {
                        Camera mc = Camera.main;
                        EffectiveSettings e = Config.Effective;
                        if (mc != null && e != null && e.CullFarLights && !IsMoviePlaying() && !IsInBattle())
                            UpdateWorldRenderers(true, mc, e);
                    }
                    catch { }
                }
            }
        }

        static bool IsMoviePlaying()
        {
            if (fMovie == null) return false;
            try { return (bool)fMovie.GetValue(null); } catch { return false; }
        }

        static bool IsInBattle()
        {
            if (fBattle == null) return false;
            try { return (bool)fBattle.GetValue(null); } catch { return false; }
        }

        static bool IsHouseInside()
        {
            if (fHouseInside == null) return true;
            try { return (bool)fHouseInside.GetValue(null); } catch { return true; }
        }

        static bool IsAnyPortalTransitioning()
        {
            if (fPeMouseHit == null) return false;
            for (int i = 0; i < indoorEntries.Count; i++)
            {
                Behaviour p = indoorEntries[i].Portal;
                if (p == null) continue;
                try { if ((bool)fPeMouseHit.GetValue(p)) return true; } catch { }
            }
            return false;
        }

        static Transform GetFocusTransform(float now)
        {
            if (cachedFocus != null && cachedFocus.gameObject != null && cachedFocus.gameObject.activeInHierarchy)
                return cachedFocus;
            if (now < nextFocusLookup) return null;
            nextFocusLookup = now + 1.5f;

            try
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) { cachedFocus = p.transform; return cachedFocus; }
            }
            catch { }
            try
            {
                Camera mc = Camera.main;
                if (mc != null) { cachedFocus = mc.transform; return cachedFocus; }
            }
            catch { }
            return null;
        }

        public static void Tick(bool enabled)
        {
            if (!enabled) return;

            string sc = "";
            try { sc = Application.loadedLevelName ?? ""; } catch { }
            int gen = LoadAccelerator.LoadGeneration;

            // 先检测切图或同场景重载（即使仍在加载期也要清空已销毁对象的旧索引）
            if (sc != indexedScene || gen != indexedLoadGen)
            {
                ResetIndex(sc, gen);
            }

            if (LoadAccelerator.IsActive) return;
            if (sc == "Loading" || sc == "GameStart" || sc == "Develop") return;

            EnsureReflection();
            ApplyCompletedBgWorldCull();

            float now = Time.realtimeSinceStartup;
            if (!sceneExtrasIndexed)
            {
                IndexSceneLights();
                IndexIndoorRooms();
                IndexParticlesAndWater();
                IndexWorldRenderersAndExtras();
                sceneExtrasIndexed = true;
                sceneIndexedAt = now;
            }
            if (now >= nextNpcCheck)
            {
                nextNpcCheck = now + 2.0f;
                IndexMapNpcsIncremental();
            }

            EffectiveSettings e = Config.Effective;
            bool suspendCull = IsMoviePlaying() || IsInBattle();
            bool keepIndoorAll = !e.CullFarLights || suspendCull || IsHouseInside() || IsAnyPortalTransitioning();
            if (keepIndoorAll && CulledIndoorRenderers > 0)
            {
                UpdateIndoors(false, Vector3.zero, false);
            }

            bool allowWorldWait = (now - sceneIndexedAt >= 1.0f);
            if (!captureBypass && allowWorldWait && (now >= nextWorldCheck || !lastWorldCamValid))
            {
                nextWorldCheck = now + 0.05f;
                Camera mcQuick = Camera.main;
                bool worldQuickActive = e.CullFarLights && !suspendCull && mcQuick != null;
                if (worldQuickActive || CulledWorldRenderers > 0 || CulledSmallShadows > 0 || lastWorldCamValid)
                    UpdateWorldRenderers(worldQuickActive, mcQuick, e);
            }

            if (now < nextUpdate) return;
            nextUpdate = now + 0.25f;

            Transform focus = GetFocusTransform(now);
            Vector3 focusPos = focus != null ? focus.position : Vector3.zero;
            bool hasFocus = focus != null;

            Camera cam = Camera.main;
            UpdateLights(e.CullFarLights && !suspendCull && hasFocus, e.LightCullDist, focusPos);
            UpdateIndoors(!keepIndoorAll, cam != null ? cam.transform.position : Vector3.zero, cam != null);
            UpdateParticlesAndWater(e.CullFarLights && !suspendCull && hasFocus, AdaptiveBalancer.AdjustParticleCullDist(e.LightCullDist + 10), focusPos);

            int effNpcDist = e.NpcCullDist;
            if (cam != null && cam.farClipPlane > 5f && cam.farClipPlane < 50f)
                effNpcDist = Math.Min(effNpcDist, (int)cam.farClipPlane + 6);
            UpdateNpcs(e.CullFarNpcs && !suspendCull && hasFocus, effNpcDist, focusPos);

            bool worldActive = !captureBypass && allowWorldWait && e.CullFarLights && !suspendCull && cam != null;
            if (!worldActive)
                UpdateWorldRenderers(false, cam, e);
            UpdateWorldAnimsAndRopes(worldActive, cam);
        }

        static void ResetIndex(string sc, int gen)
        {
            worldJobGen++;
            bgJobState = 0;
            scanBuf = null;
            syncCulled = new bool[0];
            syncShadow = new bool[0];
            lightEntries.Clear();
            npcEntries.Clear();
            indoorEntries.Clear();
            particleEntries.Clear();
            waterScrollEntries.Clear();
            worldRenEntries.Clear();
            worldAnimEntries.Clear();
            worldBehavEntries.Clear();
            ropeRbEntries.Clear();
            indexedNpcIds.Clear();
            indoorObjIds.Clear();
            protectedWorldIds.Clear();
            indexedScene = sc;
            indexedLoadGen = gen;
            sceneExtrasIndexed = false;
            sceneIndexedAt = 0f;
            indexedNpcChildCount = -1;
            nextWorldCheck = 0f;
            cachedFocus = null;
            captureBypass = false;
            lastWorldCamValid = false;
            CulledPointLights = 0;
            VertexOffloadedLights = 0;
            StaggeredLanterns = 0;
            CulledNpcs = 0;
            TotalIndoorRenderersVal = 0;
            CulledIndoorRenderers = 0;
            CulledParticles = 0;
            CulledWaterScrollers = 0;
            CulledWorldRenderers = 0;
            CulledSmallShadows = 0;
            CulledWorldAnims = 0;
            CulledRopeBodies = 0;
        }

        static void IndexSceneLights()
        {
            lightEntries.Clear();
            StaggeredLanterns = 0;
            Light[] all = UnityEngine.Object.FindObjectsOfType<Light>();
            int ominIdx = 0;

            for (int i = 0; i < all.Length; i++)
            {
                Light l = all[i];
                if (l == null) continue;
                if (l.type != LightType.Point && l.type != LightType.Spot) continue;

                LightEntry entry = new LightEntry();
                entry.Light = l;
                entry.Tr = l.transform;
                entry.OrigLightEnabled = l.enabled;
                entry.OrigRenderMode = l.renderMode;
                entry.Scripts = new List<Behaviour>(2);
                entry.OrigScriptEnabled = new List<bool>(2);

                GameObject go = l.gameObject;
                TryTrackScript(go, tOmin, entry, true, ref ominIdx);
                TryTrackScript(go, tNoiseLight, entry, false, ref ominIdx);
                TryTrackScript(go, tLightNight, entry, false, ref ominIdx);
                TryTrackScript(go, tLightDay, entry, false, ref ominIdx);
                TryTrackScript(go, tLightWeather, entry, false, ref ominIdx);

                lightEntries.Add(entry);
            }

            if (Config.Verbose && lightEntries.Count > 0)
                Log.Line("culler indexed " + lightEntries.Count + " point/spot lights (staggered " + StaggeredLanterns + " OminLightSwitvh)");
        }

        static void IndexIndoorRooms()
        {
            indoorEntries.Clear();
            indoorObjIds.Clear();
            TotalIndoorRenderersVal = 0;
            CulledIndoorRenderers = 0;
            if (tPortalEffect == null || fPeAllRoom == null) return;

            UnityEngine.Object[] all = UnityEngine.Object.FindObjectsOfType(tPortalEffect);
            HashSet<int> roomRootIds = new HashSet<int>();
            for (int i = 0; i < all.Length; i++)
            {
                Behaviour pe = all[i] as Behaviour;
                if (pe == null) continue;
                bool outToOut = false;
                if (fPeOutToOut != null) { try { outToOut = (bool)fPeOutToOut.GetValue(pe); } catch { } }
                if (outToOut) continue;

                Transform room = null;
                try { room = fPeAllRoom.GetValue(pe) as Transform; } catch { }
                if (room == null) continue;
                if (!roomRootIds.Add(room.GetInstanceID())) continue;

                Transform anchor = null;
                if (fPeInsidePos != null) { try { anchor = fPeInsidePos.GetValue(pe) as Transform; } catch { } }

                IndoorRoomEntry ie = new IndoorRoomEntry();
                ie.Portal = pe;
                ie.AnchorTr = anchor != null ? anchor : room;
                ie.Renderers = room.GetComponentsInChildren<Renderer>(true);
                ie.OrigRenEnabled = new bool[ie.Renderers.Length];
                for (int r = 0; r < ie.Renderers.Length; r++)
                {
                    if (ie.Renderers[r] != null) ie.OrigRenEnabled[r] = ie.Renderers[r].enabled;
                }
                ie.Lights = room.GetComponentsInChildren<Light>(true);
                ie.OrigLightEnabled = new bool[ie.Lights.Length];
                for (int l = 0; l < ie.Lights.Length; l++)
                {
                    if (ie.Lights[l] != null) ie.OrigLightEnabled[l] = ie.Lights[l].enabled;
                }
                ie.Particles = room.GetComponentsInChildren<ParticleSystem>(true);
                ie.OrigPartPlay = new bool[ie.Particles.Length];
                for (int p = 0; p < ie.Particles.Length; p++)
                {
                    if (ie.Particles[p] != null) ie.OrigPartPlay[p] = ie.Particles[p].isPlaying;
                }

                Transform[] allTr = room.GetComponentsInChildren<Transform>(true);
                for (int t = 0; t < allTr.Length; t++)
                    if (allTr[t] != null && allTr[t].gameObject != null)
                        indoorObjIds.Add(allTr[t].gameObject.GetInstanceID());

                TotalIndoorRenderersVal += ie.Renderers.Length;
                indoorEntries.Add(ie);
            }

            if (Config.Verbose && indoorEntries.Count > 0)
                Log.Line("culler indexed " + indoorEntries.Count + " indoor rooms (" + TotalIndoorRenderersVal + " renderers)");
        }

        static bool IsExcludedParticleHierarchy(Transform tr)
        {
            for (Transform cur = tr; cur != null; cur = cur.parent)
            {
                string n = cur.name ?? "";
                if (n == "00Sky Dome" || n == "UI Root" || n == "UI_NGUI" || n == "Player")
                    return true;
                try { if (cur.CompareTag("Player") || cur.CompareTag("MapNpc")) return true; } catch { }
            }
            return false;
        }

        static void IndexParticlesAndWater()
        {
            particleEntries.Clear();
            waterScrollEntries.Clear();

            ParticleSystem[] pss = UnityEngine.Object.FindObjectsOfType<ParticleSystem>();
            for (int i = 0; i < pss.Length; i++)
            {
                ParticleSystem ps = pss[i];
                if (ps == null || ps.transform == null || ps.gameObject == null) continue;
                if (indoorObjIds.Contains(ps.gameObject.GetInstanceID())) continue;
                if (IsExcludedParticleHierarchy(ps.transform)) continue;

                ParticleEntry pe = new ParticleEntry();
                pe.Ps = ps;
                pe.Tr = ps.transform;
                pe.Ren = ps.renderer;
                pe.OrigRenEnabled = pe.Ren != null && pe.Ren.enabled;
                pe.WasPlaying = ps.isPlaying;
                if (tPartDay != null)
                {
                    pe.AtDay = ps.gameObject.GetComponent(tPartDay) as Behaviour;
                    if (pe.AtDay != null) pe.OrigDayEnabled = pe.AtDay.enabled;
                }
                if (tPartNight != null)
                {
                    pe.AtNight = ps.gameObject.GetComponent(tPartNight) as Behaviour;
                    if (pe.AtNight != null) pe.OrigNightEnabled = pe.AtNight.enabled;
                }
                if (tPartWeather != null)
                {
                    pe.AtWeather = ps.gameObject.GetComponent(tPartWeather) as Behaviour;
                    if (pe.AtWeather != null) pe.OrigWeatherEnabled = pe.AtWeather.enabled;
                }
                particleEntries.Add(pe);
            }

            if (tUvWater != null)
            {
                UnityEngine.Object[] uvs = UnityEngine.Object.FindObjectsOfType(tUvWater);
                for (int i = 0; i < uvs.Length; i++)
                {
                    Behaviour b = uvs[i] as Behaviour;
                    if (b == null || b.transform == null) continue;
                    WaterScrollEntry we = new WaterScrollEntry();
                    we.Comp = b;
                    we.Tr = b.transform;
                    we.OrigEnabled = b.enabled;
                    waterScrollEntries.Add(we);
                }
            }
        }

        static void TryTrackScript(GameObject go, Type t, LightEntry entry, bool isOmin, ref int ominIdx)
        {
            if (go == null || t == null) return;
            Behaviour b = go.GetComponent(t) as Behaviour;
            if (b == null) return;
            entry.Scripts.Add(b);
            entry.OrigScriptEnabled.Add(b.enabled);

            // 错峰打散 OminLightSwitvh.time 到 [0, 2.0) 秒，根治杭州 200+ 灯笼每 2 秒同帧齐发卡顿
            if (isOmin && fOminTime != null)
            {
                try
                {
                    float offset = ((ominIdx * 0.0173f) % 1.95f);
                    fOminTime.SetValue(b, offset);
                    ominIdx++;
                    StaggeredLanterns++;
                }
                catch { }
            }
        }

        static void IndexMapNpcsIncremental()
        {
            if (tMapData == null || fGoNpc == null) return;
            object md = Util.GetSingleton(tMapData);
            if (md == null) return;
            GameObject mapNpc = null;
            try { mapNpc = fGoNpc.GetValue(md) as GameObject; } catch { }
            if (mapNpc == null) return;

            Transform root = mapNpc.transform;
            int cc = root.childCount;
            if (cc == indexedNpcChildCount) return;
            indexedNpcChildCount = cc;

            for (int i = 0; i < cc; i++)
            {
                Transform child = root.GetChild(i);
                if (child == null) continue;
                int id = child.gameObject.GetInstanceID();
                if (indexedNpcIds.Contains(id)) continue;
                indexedNpcIds.Add(id);

                NpcEntry ne = new NpcEntry();
                ne.Tr = child;
                if (tNpcCollider != null)
                {
                    ne.NpcCollider = child.GetComponent(tNpcCollider) as Behaviour;
                    if (ne.NpcCollider == null) ne.NpcCollider = child.GetComponentInChildren(tNpcCollider) as Behaviour;
                    if (ne.NpcCollider != null) ne.OrigColliderEnabled = ne.NpcCollider.enabled;
                }

                SkinnedMeshRenderer[] skins = child.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                ne.Skins = new List<SkinnedMeshRenderer>(skins.Length);
                ne.OrigOffscreen = new List<bool>(skins.Length);
                for (int s = 0; s < skins.Length; s++)
                {
                    if (skins[s] == null) continue;
                    ne.Skins.Add(skins[s]);
                    ne.OrigOffscreen.Add(skins[s].updateWhenOffscreen);
                }

                Animation[] anims = child.GetComponentsInChildren<Animation>(true);
                ne.Anims = new List<Animation>(anims.Length);
                ne.OrigAnimCull = new List<AnimationCullingType>(anims.Length);
                for (int a = 0; a < anims.Length; a++)
                {
                    if (anims[a] == null) continue;
                    ne.Anims.Add(anims[a]);
                    ne.OrigAnimCull.Add(anims[a].cullingType);
                }

                Animator[] animators = child.GetComponentsInChildren<Animator>(true);
                ne.Animators = new List<Animator>(animators.Length);
                ne.OrigAnimatorCull = new List<AnimatorCullingMode>(animators.Length);
                for (int a = 0; a < animators.Length; a++)
                {
                    if (animators[a] == null) continue;
                    ne.Animators.Add(animators[a]);
                    ne.OrigAnimatorCull.Add(animators[a].cullingMode);
                }

                npcEntries.Add(ne);
            }
        }

        static void UpdateLights(bool active, int dist, Vector3 focusPos)
        {
            float onSq = (float)dist * (float)dist;
            float offSq = (float)(dist + 4) * (float)(dist + 4);
            float pixR = AdaptiveBalancer.GetPointLightPixelRadius();
            bool offloadActive = active && pixR < 9000f;
            float pixOnSq = pixR * pixR;
            float pixOffSq = (pixR + 3f) * (pixR + 3f);

            int culled = 0;
            int vOff = 0;

            for (int i = 0; i < lightEntries.Count; i++)
            {
                LightEntry le = lightEntries[i];
                if (le.Light == null || le.Tr == null) continue;

                if (!active)
                {
                    if (le.Culled || le.VertexOffloaded) RestoreLightEntry(le);
                    continue;
                }

                Vector3 d = le.Tr.position - focusPos;
                float sq = d.x * d.x + d.z * d.z; // 俯视角用水平距离即可，避免高低坡误差
                if (!le.Culled && sq > offSq)
                {
                    // 保存当前真实状态（例如昼夜系统可能刚开关过该灯）
                    if (le.VertexOffloaded)
                    {
                        le.Light.renderMode = le.OrigRenderMode;
                        le.VertexOffloaded = false;
                    }
                    le.OrigLightEnabled = le.Light.enabled;
                    le.Light.enabled = false;
                    for (int s = 0; s < le.Scripts.Count; s++)
                    {
                        if (le.Scripts[s] != null)
                        {
                            le.OrigScriptEnabled[s] = le.Scripts[s].enabled;
                            le.Scripts[s].enabled = false;
                        }
                    }
                    le.Culled = true;
                }
                else if (le.Culled && sq < onSq)
                {
                    RestoreLightEntry(le);
                }

                if (le.Culled)
                {
                    culled++;
                }
                else if (offloadActive && le.OrigRenderMode != LightRenderMode.ForceVertex)
                {
                    if (!le.VertexOffloaded && sq > pixOffSq)
                    {
                        le.Light.renderMode = LightRenderMode.ForceVertex;
                        le.VertexOffloaded = true;
                    }
                    else if (le.VertexOffloaded && sq < pixOnSq)
                    {
                        le.Light.renderMode = le.OrigRenderMode;
                        le.VertexOffloaded = false;
                    }
                    if (le.VertexOffloaded) vOff++;
                }
                else if (le.VertexOffloaded)
                {
                    le.Light.renderMode = le.OrigRenderMode;
                    le.VertexOffloaded = false;
                }
            }
            CulledPointLights = culled;
            VertexOffloadedLights = vOff;
        }

        static void RestoreLightEntry(LightEntry le)
        {
            if (le.Light != null)
            {
                le.Light.enabled = le.OrigLightEnabled;
                if (le.VertexOffloaded) le.Light.renderMode = le.OrigRenderMode;
            }
            for (int s = 0; s < le.Scripts.Count; s++)
            {
                if (le.Scripts[s] != null) le.Scripts[s].enabled = le.OrigScriptEnabled[s];
            }
            le.Culled = false;
            le.VertexOffloaded = false;
        }

        static void UpdateNpcs(bool active, int dist, Vector3 focusPos)
        {
            float onSq = (float)dist * (float)dist;
            float offSq = (float)(dist + 5) * (float)(dist + 5);
            int culled = 0;

            for (int i = 0; i < npcEntries.Count; i++)
            {
                NpcEntry ne = npcEntries[i];
                if (ne.Tr == null) continue;

                if (!active)
                {
                    if (ne.Culled) RestoreNpcCollider(ne);
                    if (ne.OffscreenApplied) RestoreNpcOffscreen(ne);
                    continue;
                }

                // 1. 无损离屏蒙皮/动画裁剪（只要开启 NPC 优化就对所有 NPC 生效，屏幕内零画质差异）
                if (!ne.OffscreenApplied)
                {
                    for (int s = 0; s < ne.Skins.Count; s++)
                        if (ne.Skins[s] != null) ne.Skins[s].updateWhenOffscreen = false;
                    for (int a = 0; a < ne.Anims.Count; a++)
                        if (ne.Anims[a] != null) ne.Anims[a].cullingType = AnimationCullingType.BasedOnRenderers;
                    for (int a = 0; a < ne.Animators.Count; a++)
                        if (ne.Animators[a] != null) ne.Animators[a].cullingMode = AnimatorCullingMode.BasedOnRenderers;
                    ne.OffscreenApplied = true;
                }

                // 2. 视口外远距非对话 NPC：暂停 NpcCollider 每帧 SetOnTerrain 射线与重复 SetDestination
                if (ne.NpcCollider == null) continue;
                bool talking = false;
                if (fNpcTalk != null)
                {
                    try { talking = (bool)fNpcTalk.GetValue(ne.NpcCollider); } catch { }
                }
                if (talking)
                {
                    if (ne.Culled) RestoreNpcCollider(ne);
                    continue;
                }

                Vector3 d = ne.Tr.position - focusPos;
                float sq = d.x * d.x + d.z * d.z;
                if (!ne.Culled && sq > offSq)
                {
                    ne.OrigColliderEnabled = ne.NpcCollider.enabled;
                    ne.NpcCollider.enabled = false;
                    ne.Culled = true;
                }
                else if (ne.Culled && sq < onSq)
                {
                    RestoreNpcCollider(ne);
                }
                if (ne.Culled) culled++;
            }
            CulledNpcs = culled;
        }

        static void RestoreNpcCollider(NpcEntry ne)
        {
            if (ne.NpcCollider != null) ne.NpcCollider.enabled = ne.OrigColliderEnabled;
            ne.Culled = false;
        }

        static void RestoreNpcOffscreen(NpcEntry ne)
        {
            for (int s = 0; s < ne.Skins.Count; s++)
                if (ne.Skins[s] != null) ne.Skins[s].updateWhenOffscreen = ne.OrigOffscreen[s];
            for (int a = 0; a < ne.Anims.Count; a++)
                if (ne.Anims[a] != null) ne.Anims[a].cullingType = ne.OrigAnimCull[a];
            for (int a = 0; a < ne.Animators.Count; a++)
                if (ne.Animators[a] != null) ne.Animators[a].cullingMode = ne.OrigAnimatorCull[a];
            ne.OffscreenApplied = false;
        }

        static void UpdateIndoors(bool cullOutdoors, Vector3 camPos, bool hasCam)
        {
            const float KeepNearCamSq = 55f * 55f;
            int culled = 0;
            for (int i = 0; i < indoorEntries.Count; i++)
            {
                IndoorRoomEntry ie = indoorEntries[i];
                bool nearCam = false;
                if (cullOutdoors && hasCam && ie.AnchorTr != null)
                {
                    Vector3 d = ie.AnchorTr.position - camPos;
                    if (d.x * d.x + d.z * d.z < KeepNearCamSq)
                        nearCam = true;
                }
                bool shouldCull = cullOutdoors && !nearCam;
                if (shouldCull && !ie.Culled)
                {
                    for (int r = 0; r < ie.Renderers.Length; r++)
                    {
                        if (ie.Renderers[r] != null)
                        {
                            ie.OrigRenEnabled[r] = ie.Renderers[r].enabled;
                            ie.Renderers[r].enabled = false;
                        }
                    }
                    for (int l = 0; l < ie.Lights.Length; l++)
                    {
                        if (ie.Lights[l] != null)
                        {
                            ie.OrigLightEnabled[l] = ie.Lights[l].enabled;
                            ie.Lights[l].enabled = false;
                        }
                    }
                    for (int p = 0; p < ie.Particles.Length; p++)
                    {
                        if (ie.Particles[p] != null)
                        {
                            ie.OrigPartPlay[p] = ie.Particles[p].isPlaying;
                            if (ie.OrigPartPlay[p]) ie.Particles[p].Pause();
                        }
                    }
                    ie.Culled = true;
                }
                else if (!shouldCull && ie.Culled)
                {
                    RestoreIndoorEntry(ie);
                }
                if (ie.Culled) culled += ie.Renderers.Length;
            }
            CulledIndoorRenderers = culled;
        }

        static void RestoreIndoorEntry(IndoorRoomEntry ie)
        {
            for (int r = 0; r < ie.Renderers.Length; r++)
                if (ie.Renderers[r] != null) ie.Renderers[r].enabled = ie.OrigRenEnabled[r];
            for (int l = 0; l < ie.Lights.Length; l++)
                if (ie.Lights[l] != null) ie.Lights[l].enabled = ie.OrigLightEnabled[l];
            for (int p = 0; p < ie.Particles.Length; p++)
                if (ie.Particles[p] != null && ie.OrigPartPlay[p]) ie.Particles[p].Play();
            ie.Culled = false;
        }

        static void UpdateParticlesAndWater(bool active, int dist, Vector3 focusPos)
        {
            float onSq = (float)Math.Max(12, dist - 4) * (float)Math.Max(12, dist - 4);
            float offSq = (float)(dist + 2) * (float)(dist + 2);
            int pCulled = 0;
            for (int i = 0; i < particleEntries.Count; i++)
            {
                ParticleEntry pe = particleEntries[i];
                if (pe.Ps == null || pe.Tr == null) continue;
                if (!active)
                {
                    if (pe.Culled) RestoreParticleEntry(pe);
                    continue;
                }
                Vector3 d = pe.Tr.position - focusPos;
                float sq = d.x * d.x + d.z * d.z;
                if (!pe.Culled && sq > offSq)
                {
                    pe.WasPlaying = pe.Ps.isPlaying;
                    if (pe.Ren != null)
                    {
                        pe.OrigRenEnabled = pe.Ren.enabled;
                        pe.Ren.enabled = false;
                    }
                    if (pe.WasPlaying) pe.Ps.Pause();
                    if (pe.AtDay != null) { pe.OrigDayEnabled = pe.AtDay.enabled; pe.AtDay.enabled = false; }
                    if (pe.AtNight != null) { pe.OrigNightEnabled = pe.AtNight.enabled; pe.AtNight.enabled = false; }
                    if (pe.AtWeather != null) { pe.OrigWeatherEnabled = pe.AtWeather.enabled; pe.AtWeather.enabled = false; }
                    pe.Culled = true;
                }
                else if (pe.Culled && sq < onSq)
                {
                    RestoreParticleEntry(pe);
                }
                if (pe.Culled) pCulled++;
            }
            CulledParticles = pCulled;

            int wCulled = 0;
            for (int i = 0; i < waterScrollEntries.Count; i++)
            {
                WaterScrollEntry we = waterScrollEntries[i];
                if (we.Comp == null || we.Tr == null) continue;
                if (!active)
                {
                    if (we.Culled) { we.Comp.enabled = we.OrigEnabled; we.Culled = false; }
                    continue;
                }
                Vector3 d = we.Tr.position - focusPos;
                float sq = d.x * d.x + d.z * d.z;
                if (!we.Culled && sq > offSq)
                {
                    we.OrigEnabled = we.Comp.enabled;
                    we.Comp.enabled = false;
                    we.Culled = true;
                }
                else if (we.Culled && sq < onSq)
                {
                    we.Comp.enabled = we.OrigEnabled;
                    we.Culled = false;
                }
                if (we.Culled) wCulled++;
            }
            CulledWaterScrollers = wCulled;
        }

        static void RestoreParticleEntry(ParticleEntry pe)
        {
            if (pe.AtDay != null) pe.AtDay.enabled = pe.OrigDayEnabled;
            if (pe.AtNight != null) pe.AtNight.enabled = pe.OrigNightEnabled;
            if (pe.AtWeather != null) pe.AtWeather.enabled = pe.OrigWeatherEnabled;
            if (pe.Ren != null) pe.Ren.enabled = pe.OrigRenEnabled;
            if (pe.Ps != null && pe.WasPlaying) pe.Ps.Play();
            pe.Culled = false;
        }

        static void MarkProtectedSubtree(Type t)
        {
            if (t == null) return;
            UnityEngine.Object[] arr = UnityEngine.Object.FindObjectsOfType(t);
            for (int i = 0; i < arr.Length; i++)
            {
                Component c = arr[i] as Component;
                if (c == null || c.gameObject == null) continue;
                Transform[] trs = c.GetComponentsInChildren<Transform>(true);
                for (int k = 0; k < trs.Length; k++)
                    if (trs[k] != null && trs[k].gameObject != null)
                        protectedWorldIds.Add(trs[k].gameObject.GetInstanceID());
            }
        }

        static bool IsExcludedWorldHierarchy(Transform tr)
        {
            for (Transform cur = tr; cur != null; cur = cur.parent)
            {
                string n = cur.name ?? "";
                if (n == "00Sky Dome" || n == "UI Root" || n == "UI_NGUI" || n == "Player" || n == "MapNpc" || n == "00Daylight Water")
                    return true;
                try { if (cur.CompareTag("Player") || cur.CompareTag("MapNpc")) return true; } catch { }
            }
            return false;
        }

        static void IndexWorldRenderersAndExtras()
        {
            worldRenEntries.Clear();
            worldAnimEntries.Clear();
            worldBehavEntries.Clear();
            ropeRbEntries.Clear();
            protectedWorldIds.Clear();

            MarkProtectedSubtree(tHighlightable);
            MarkProtectedSubtree(tNpcCollider);
            MarkProtectedSubtree(tTreasureBox);
            MarkProtectedSubtree(tStore);
            MarkProtectedSubtree(tMoveScene);
            MarkProtectedSubtree(tMovieCube);
            MarkProtectedSubtree(tDoorOpen);
            MarkProtectedSubtree(tPortalEffect);
            MarkProtectedSubtree(tTashWater);
            MarkProtectedSubtree(tTodSky);
            MarkProtectedSubtree(tUiPanel);
            MarkProtectedSubtree(typeof(Animation));
            MarkProtectedSubtree(typeof(Animator));
            MarkProtectedSubtree(typeof(Rigidbody));

            Renderer[] rens = UnityEngine.Object.FindObjectsOfType<Renderer>();
            for (int i = 0; i < rens.Length; i++)
            {
                Renderer r = rens[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (r.gameObject.hideFlags != HideFlags.None) continue;
                if (r is SkinnedMeshRenderer || r is ParticleRenderer || r.GetType().Name == "ParticleSystemRenderer") continue;
                if (tUiDrawCall != null && r.GetComponent(tUiDrawCall) != null) continue;
                if (tUiWidget != null && r.GetComponent(tUiWidget) != null) continue;
                Material sm = r.sharedMaterial;
                if (sm != null && sm.name != null && sm.name.StartsWith("[NGUI]", StringComparison.Ordinal)) continue;
                int id = r.gameObject.GetInstanceID();
                if (indoorObjIds.Contains(id) || protectedWorldIds.Contains(id)) continue;
                int layer = r.gameObject.layer;
                if (layer == 4 || layer == 5 || layer == 8 || layer == 12 || layer == 13 || layer == 15 || layer == 29) continue;
                if (IsExcludedWorldHierarchy(r.transform)) continue;

                Bounds b = r.bounds;
                if (Mathf.Abs(b.center.y) > 800f) continue;
                float rad = b.extents.magnitude;
                if (rad > 22f) continue; // 大型城墙/地面/河渠桥面永不裁剪

                WorldRenEntry wr = new WorldRenEntry();
                wr.Ren = r;
                wr.Cx = b.center.x;
                wr.Cy = b.center.y;
                wr.Cz = b.center.z;
                wr.Radius = rad;
                wr.OrigEnabled = r.enabled;
                wr.OrigCastShadow = r.castShadows;
                worldRenEntries.Add(wr);
            }

            Animation[] anims = UnityEngine.Object.FindObjectsOfType<Animation>();
            for (int i = 0; i < anims.Length; i++)
            {
                Animation a = anims[i];
                if (a == null || !a.enabled || !a.gameObject.activeInHierarchy) continue;
                int id = a.gameObject.GetInstanceID();
                if (indoorObjIds.Contains(id) || protectedWorldIds.Contains(id)) continue;
                if (IsExcludedWorldHierarchy(a.transform)) continue;
                WorldAnimEntry wa = new WorldAnimEntry();
                wa.Anim = a;
                wa.Tr = a.transform;
                wa.OrigCull = a.cullingType;
                wa.OrigEnabled = a.enabled;
                a.cullingType = AnimationCullingType.BasedOnRenderers;
                worldAnimEntries.Add(wa);
            }

            MonoBehaviour[] mbs = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>();
            for (int i = 0; i < mbs.Length; i++)
            {
                MonoBehaviour mb = mbs[i];
                if (mb == null || !mb.enabled || !mb.gameObject.activeInHierarchy) continue;
                string tn = mb.GetType().Name;
                if (tn == "SchoolChild" || tn == "FlockChild" || tn == "HerdSimCore" || tn == "HerdSimController")
                {
                    WorldBehavEntry wb = new WorldBehavEntry();
                    wb.Comp = mb;
                    wb.Tr = mb.transform;
                    wb.OrigEnabled = mb.enabled;
                    worldBehavEntries.Add(wb);
                }
            }

            if (tRopeLink != null)
            {
                UnityEngine.Object[] links = UnityEngine.Object.FindObjectsOfType(tRopeLink);
                for (int i = 0; i < links.Length; i++)
                {
                    Component c = links[i] as Component;
                    if (c == null || c.gameObject == null || !c.gameObject.activeInHierarchy) continue;
                    Rigidbody rb = c.gameObject.rigidbody;
                    if (rb == null || rb.isKinematic) continue;
                    RopeRbEntry re = new RopeRbEntry();
                    re.Rb = rb;
                    re.Tr = c.transform;
                    re.OrigKinematic = false;
                    ropeRbEntries.Add(re);
                }
            }

            BuildWorldScanBuffer();

            if (Config.Verbose && worldRenEntries.Count > 0)
                Log.Line("culler world indexed: rens=" + worldRenEntries.Count +
                         " anims=" + worldAnimEntries.Count +
                         " ambient=" + worldBehavEntries.Count +
                         " ropeRB=" + ropeRbEntries.Count);
        }

        static void BuildWorldScanBuffer()
        {
            int n = worldRenEntries.Count;
            worldJobGen++;
            bgJobState = 0;
            if (n == 0)
            {
                scanBuf = null;
                syncCulled = new bool[0];
                syncShadow = new bool[0];
                return;
            }

            WorldScanBuffer wb = new WorldScanBuffer();
            wb.Gen = worldJobGen;
            wb.Count = n;
            wb.Cx = new float[n];
            wb.Cy = new float[n];
            wb.Cz = new float[n];
            wb.Rad = new float[n];
            wb.OrigCastShadow = new bool[n];
            for (int i = 0; i < n; i++)
            {
                WorldRenEntry wr = worldRenEntries[i];
                wb.Cx[i] = wr.Cx;
                wb.Cy[i] = wr.Cy;
                wb.Cz[i] = wr.Cz;
                wb.Rad[i] = wr.Radius;
                wb.OrigCastShadow[i] = wr.OrigCastShadow;
            }
            scanBuf = wb;
            syncCulled = new bool[n];
            syncShadow = new bool[n];
            if (workerInCulled.Length < n)
            {
                workerInCulled = new bool[n];
                workerInShadow = new bool[n];
                outCullIdx = new int[n];
                outCullVal = new bool[n];
                outShIdx = new int[n];
                outShVal = new bool[n];
            }
            EnsureBgWorker();
        }

        static void EnsureBgWorker()
        {
            if (bgWorkerAlive && bgWorkerThread != null) return;
            try
            {
                bgStopRequested = false;
                if (bgWakeEvent == null) bgWakeEvent = new AutoResetEvent(false);
                bgWorkerThread = new Thread(BgCullWorkerLoop);
                bgWorkerThread.IsBackground = true;
                bgWorkerThread.Priority = System.Threading.ThreadPriority.BelowNormal;
                bgWorkerThread.Name = "PerfBoost.BgCuller";
                bgWorkerThread.Start();
            }
            catch
            {
                bgWorkerAlive = false;
                bgWorkerThread = null;
            }
        }

        static void BgCullWorkerLoop()
        {
            bgWorkerAlive = true;
            try
            {
                while (!bgStopRequested)
                {
                    if (bgWakeEvent != null) bgWakeEvent.WaitOne(250);
                    else Thread.Sleep(100);
                    if (bgStopRequested) break;
                    if (bgJobState != 1) continue;

                    WorldScanBuffer wb = jobScanBuf;
                    int myGen = bgJobGen;
                    if (wb == null || myGen != worldJobGen)
                    {
                        bgJobState = 0;
                        continue;
                    }

                    float cx = jobCamX, cy = jobCamY, cz = jobCamZ;
                    float far = jobFar, farPad = jobFarPad, smallShadowCut = jobSmallShadowCut;
                    float microRad = jobMicroRad, microOnSq = jobMicroOnSq, microOffSq = jobMicroOffSq;
                    int n = wb.Count;
                    float[] wCx = wb.Cx, wCy = wb.Cy, wCz = wb.Cz, wRad = wb.Rad;
                    bool[] wOrigSh = wb.OrigCastShadow;

                    int cCnt = 0, sCnt = 0, totCull = 0, totSh = 0;
                    for (int i = 0; i < n; i++)
                    {
                        if (myGen != worldJobGen || bgStopRequested) break;
                        float dx = wCx[i] - cx;
                        float dy = wCy[i] - cy;
                        float dz = wCz[i] - cz;
                        float dSq = dx * dx + dy * dy + dz * dz;
                        float rad = wRad[i];

                        float farCut = far + rad + farPad;
                        float farOnSq = (farCut - 2f) * (farCut - 2f);
                        float farOffSq = (farCut + 2f) * (farCut + 2f);

                        bool curCulled = workerInCulled[i];
                        bool wantCull = curCulled ? (dSq > farOnSq) : (dSq > farOffSq);
                        if (!wantCull && microRad > 0f && rad < microRad)
                        {
                            wantCull = curCulled ? (dSq > microOnSq) : (dSq > microOffSq);
                        }

                        if (wantCull != curCulled)
                        {
                            outCullIdx[cCnt] = i;
                            outCullVal[cCnt] = wantCull;
                            cCnt++;
                        }

                        if (wantCull)
                        {
                            totCull++;
                        }
                        else
                        {
                            bool curSh = workerInShadow[i];
                            bool wantNoShadow = (smallShadowCut > 0f && rad < smallShadowCut && wOrigSh[i]);
                            if (wantNoShadow != curSh)
                            {
                                outShIdx[sCnt] = i;
                                outShVal[sCnt] = wantNoShadow;
                                sCnt++;
                            }
                            if (wantNoShadow) totSh++;
                        }
                    }

                    if (myGen != worldJobGen || bgStopRequested)
                    {
                        bgJobState = 0;
                        continue;
                    }
                    outCullCnt = cCnt;
                    outShCnt = sCnt;
                    outTotalCulled = totCull;
                    outTotalShadows = totSh;
                    bgResultGen = myGen;
                    Thread.MemoryBarrier();
                    bgJobState = 2;
                }
            }
            catch { }
            finally { bgWorkerAlive = false; }
        }

        static void ApplyCompletedBgWorldCull()
        {
            if (bgJobState != 2) return;
            Thread.MemoryBarrier();
            if (!captureBypass && sceneExtrasIndexed && bgResultGen == worldJobGen && lastWorldCamValid)
            {
                int cCnt = outCullCnt;
                int maxN = worldRenEntries.Count;
                for (int k = 0; k < cCnt; k++)
                {
                    int idx = outCullIdx[k];
                    if (idx < 0 || idx >= maxN) continue;
                    bool wantCull = outCullVal[k];
                    WorldRenEntry wr = worldRenEntries[idx];
                    if (wr.Ren == null) continue;
                    if (wantCull)
                    {
                        if (!wr.CulledByDist)
                        {
                            wr.OrigEnabled = wr.Ren.enabled;
                            wr.Ren.enabled = false;
                            wr.CulledByDist = true;
                        }
                    }
                    else if (wr.CulledByDist)
                    {
                        wr.Ren.enabled = wr.OrigEnabled;
                        wr.CulledByDist = false;
                    }
                    if (idx < syncCulled.Length) syncCulled[idx] = wantCull;
                }

                int sCnt = outShCnt;
                for (int k = 0; k < sCnt; k++)
                {
                    int idx = outShIdx[k];
                    if (idx < 0 || idx >= maxN) continue;
                    bool wantNoSh = outShVal[k];
                    WorldRenEntry wr = worldRenEntries[idx];
                    if (wr.Ren == null) continue;
                    if (wantNoSh)
                    {
                        if (!wr.ShadowCulled)
                        {
                            wr.Ren.castShadows = false;
                            wr.ShadowCulled = true;
                        }
                    }
                    else if (wr.ShadowCulled)
                    {
                        wr.Ren.castShadows = wr.OrigCastShadow;
                        wr.ShadowCulled = false;
                    }
                    if (idx < syncShadow.Length) syncShadow[idx] = wantNoSh;
                }
                CulledWorldRenderers = outTotalCulled;
                CulledSmallShadows = outTotalShadows;
                BgCullJobsCompleted++;
            }
            bgJobState = 0;
        }

        static void UpdateWorldRenderers(bool active, Camera cam, EffectiveSettings e)
        {
            if (worldRenEntries.Count == 0) return;

            if (!active || cam == null)
            {
                if (CulledWorldRenderers > 0 || CulledSmallShadows > 0 || lastWorldCamValid)
                {
                    worldJobGen++;
                    bgJobState = 0;
                    for (int i = 0; i < worldRenEntries.Count; i++)
                    {
                        WorldRenEntry wr = worldRenEntries[i];
                        if (wr.Ren == null) continue;
                        if (wr.CulledByDist) { wr.Ren.enabled = wr.OrigEnabled; wr.CulledByDist = false; }
                        if (wr.ShadowCulled) { wr.Ren.castShadows = wr.OrigCastShadow; wr.ShadowCulled = false; }
                        if (i < syncCulled.Length) syncCulled[i] = false;
                        if (i < syncShadow.Length) syncShadow[i] = false;
                    }
                    CulledWorldRenderers = 0;
                    CulledSmallShadows = 0;
                    lastWorldCamValid = false;
                }
                return;
            }

            string preset = Config.Preset;
            bool shadowsOn = (e.ShadowMode != "off");
            float far = cam.farClipPlane;
            if (far < 20f) far = 35f;

            string sig = preset + "|" + (shadowsOn ? "1" : "0") + "|" + e.CameraCull + "|" + AdaptiveBalancer.StateSignature();
            Vector3 cp = cam.transform.position;
            bool forceSync = !lastWorldCamValid;
            if (lastWorldCamValid && sig == lastWorldSig && Mathf.Abs(far - lastWorldFar) < 0.5f)
            {
                float mdx = cp.x - lastWorldCamPos.x;
                float mdy = cp.y - lastWorldCamPos.y;
                float mdz = cp.z - lastWorldCamPos.z;
                if (mdx * mdx + mdy * mdy + mdz * mdz < 2.25f) // 移动不足 1.5m 时 0.00ms 跳过
                    return;
            }

            bool isLossless = (preset == "lossless" || (preset == "custom" && e.ShadowMode == "vanilla" && e.WaterQuality == "vanilla"));
            float farPad = shadowsOn ? 12f : 8f;
            float baseShadowCut = (!isLossless && shadowsOn)
                ? ((preset == "max_fps" || preset == "low_spec") ? 2.2f : 1.5f)
                : 0f;
            float smallShadowCut = Math.Max(baseShadowCut, AdaptiveBalancer.GetSmallShadowCut(shadowsOn));

            float microRad = 0f;
            float microDist = 999f;
            if (!isLossless)
            {
                if (preset == "max_fps" || preset == "low_spec") { microRad = 0.70f; microDist = 24f; }
                else if (preset == "balanced") { microRad = 0.45f; microDist = 29f; }
                float gpuRad, gpuDist;
                if (AdaptiveBalancer.TryGetGpuMicroCull(out gpuRad, out gpuDist) && gpuRad > microRad)
                {
                    microRad = gpuRad;
                    microDist = gpuDist;
                }
            }
            float microOnSq = microDist * microDist;
            float microOffSq = (microDist + 4f) * (microDist + 4f);

            // 非首次大场景刷新（>=1024）交给后台工作线程计算，主线程仅应用脏翻转集
            if (!forceSync && worldRenEntries.Count >= 1024 && scanBuf != null && bgWorkerAlive)
            {
                if (bgJobState != 0) return;
                lastWorldCamPos = cp;
                lastWorldFar = far;
                lastWorldSig = sig;
                lastWorldCamValid = true;

                int n = scanBuf.Count;
                Buffer.BlockCopy(syncCulled, 0, workerInCulled, 0, n);
                Buffer.BlockCopy(syncShadow, 0, workerInShadow, 0, n);
                jobScanBuf = scanBuf;
                bgJobGen = worldJobGen;
                jobCamX = cp.x;
                jobCamY = cp.y;
                jobCamZ = cp.z;
                jobFar = far;
                jobFarPad = farPad;
                jobSmallShadowCut = smallShadowCut;
                jobMicroRad = microRad;
                jobMicroOnSq = microOnSq;
                jobMicroOffSq = microOffSq;
                Thread.MemoryBarrier();
                bgJobState = 1;
                if (bgWakeEvent != null) bgWakeEvent.Set();
                return;
            }

            lastWorldCamPos = cp;
            lastWorldFar = far;
            lastWorldSig = sig;
            lastWorldCamValid = true;
            worldJobGen++;
            bgJobState = 0;

            int culledCnt = 0;
            int shadowCnt = 0;
            float cx = cp.x, cy = cp.y, cz = cp.z;
            for (int i = 0; i < worldRenEntries.Count; i++)
            {
                WorldRenEntry wr = worldRenEntries[i];
                if (wr.Ren == null) continue;
                float dx = wr.Cx - cx;
                float dy = wr.Cy - cy;
                float dz = wr.Cz - cz;
                float dSq = dx * dx + dy * dy + dz * dz;

                float farCut = far + wr.Radius + farPad;
                float farOnSq = (farCut - 2f) * (farCut - 2f);
                float farOffSq = (farCut + 2f) * (farCut + 2f);

                bool wantCull = wr.CulledByDist ? (dSq > farOnSq) : (dSq > farOffSq);
                if (!wantCull && microRad > 0f && wr.Radius < microRad)
                {
                    wantCull = wr.CulledByDist ? (dSq > microOnSq) : (dSq > microOffSq);
                }

                if (wantCull)
                {
                    if (!wr.CulledByDist)
                    {
                        wr.OrigEnabled = wr.Ren.enabled;
                        wr.Ren.enabled = false;
                        wr.CulledByDist = true;
                    }
                    if (i < syncCulled.Length) syncCulled[i] = true;
                    culledCnt++;
                }
                else
                {
                    if (wr.CulledByDist)
                    {
                        wr.Ren.enabled = wr.OrigEnabled;
                        wr.CulledByDist = false;
                    }
                    if (i < syncCulled.Length) syncCulled[i] = false;
                    bool wantNoShadow = (smallShadowCut > 0f && wr.Radius < smallShadowCut && wr.OrigCastShadow);
                    if (wantNoShadow)
                    {
                        if (!wr.ShadowCulled)
                        {
                            wr.Ren.castShadows = false;
                            wr.ShadowCulled = true;
                        }
                        if (i < syncShadow.Length) syncShadow[i] = true;
                        shadowCnt++;
                    }
                    else
                    {
                        if (wr.ShadowCulled)
                        {
                            wr.Ren.castShadows = wr.OrigCastShadow;
                            wr.ShadowCulled = false;
                        }
                        if (i < syncShadow.Length) syncShadow[i] = false;
                    }
                }
            }
            CulledWorldRenderers = culledCnt;
            CulledSmallShadows = shadowCnt;
        }

        public static int CountIndexedUiDrawCalls()
        {
            EnsureReflection();
            if (worldRenEntries.Count == 0 || tUiDrawCall == null) return 0;
            HashSet<int> indexedIds = new HashSet<int>();
            for (int i = 0; i < worldRenEntries.Count; i++)
            {
                Renderer r = worldRenEntries[i].Ren;
                if (r != null) indexedIds.Add(r.GetInstanceID());
            }
            int hits = 0;
            UnityEngine.Object[] dcs = UnityEngine.Object.FindObjectsOfType(tUiDrawCall);
            for (int i = 0; i < dcs.Length; i++)
            {
                Component c = dcs[i] as Component;
                if (c == null) continue;
                Renderer r = c.GetComponent<Renderer>();
                if (r != null && indexedIds.Contains(r.GetInstanceID())) hits++;
            }
            return hits;
        }

        static void UpdateWorldAnimsAndRopes(bool active, Camera cam)
        {
            float far = (cam != null && cam.farClipPlane > 5f) ? cam.farClipPlane : 35f;
            float animOffSq = (far + 8f) * (far + 8f);
            float animOnSq = (far + 4f) * (far + 4f);
            float ropeOffSq = (far + 6f) * (far + 6f);
            float ropeOnSq = (far + 2f) * (far + 2f);
            Vector3 cp = cam != null ? cam.transform.position : Vector3.zero;

            int animCulled = 0;
            for (int i = 0; i < worldAnimEntries.Count; i++)
            {
                WorldAnimEntry wa = worldAnimEntries[i];
                if (wa.Anim == null || wa.Tr == null) continue;
                if (!active)
                {
                    if (wa.Culled) { wa.Anim.enabled = wa.OrigEnabled; wa.Culled = false; }
                    continue;
                }
                float sq = (wa.Tr.position - cp).sqrMagnitude;
                if (!wa.Culled && sq > animOffSq)
                {
                    wa.OrigEnabled = wa.Anim.enabled;
                    wa.Anim.enabled = false;
                    wa.Culled = true;
                }
                else if (wa.Culled && sq < animOnSq)
                {
                    wa.Anim.enabled = wa.OrigEnabled;
                    wa.Culled = false;
                }
                if (wa.Culled) animCulled++;
            }

            for (int i = 0; i < worldBehavEntries.Count; i++)
            {
                WorldBehavEntry wb = worldBehavEntries[i];
                if (wb.Comp == null || wb.Tr == null) continue;
                if (!active)
                {
                    if (wb.Culled) { wb.Comp.enabled = wb.OrigEnabled; wb.Culled = false; }
                    continue;
                }
                float sq = (wb.Tr.position - cp).sqrMagnitude;
                if (!wb.Culled && sq > animOffSq)
                {
                    wb.OrigEnabled = wb.Comp.enabled;
                    wb.Comp.enabled = false;
                    wb.Culled = true;
                }
                else if (wb.Culled && sq < animOnSq)
                {
                    wb.Comp.enabled = wb.OrigEnabled;
                    wb.Culled = false;
                }
                if (wb.Culled) animCulled++;
            }
            CulledWorldAnims = animCulled;

            int ropeCulled = 0;
            for (int i = 0; i < ropeRbEntries.Count; i++)
            {
                RopeRbEntry re = ropeRbEntries[i];
                if (re.Rb == null || re.Tr == null) continue;
                if (!active)
                {
                    if (re.Culled) { re.Rb.isKinematic = re.OrigKinematic; re.Culled = false; }
                    continue;
                }
                float sq = (re.Tr.position - cp).sqrMagnitude;
                if (!re.Culled && sq > ropeOffSq)
                {
                    re.OrigKinematic = re.Rb.isKinematic;
                    re.Rb.isKinematic = true;
                    re.Culled = true;
                }
                else if (re.Culled && sq < ropeOnSq)
                {
                    re.Rb.isKinematic = re.OrigKinematic;
                    re.Culled = false;
                }
                if (re.Culled) ropeCulled++;
            }
            CulledRopeBodies = ropeCulled;
        }

        public static void RestoreAll()
        {
            captureBypass = false;
            lastWorldCamValid = false;
            worldJobGen++;
            bgJobState = 0;
            for (int i = 0; i < worldRenEntries.Count; i++)
            {
                WorldRenEntry wr = worldRenEntries[i];
                if (wr.Ren == null) continue;
                if (wr.CulledByDist) { wr.Ren.enabled = wr.OrigEnabled; wr.CulledByDist = false; }
                if (wr.ShadowCulled) { wr.Ren.castShadows = wr.OrigCastShadow; wr.ShadowCulled = false; }
                if (i < syncCulled.Length) syncCulled[i] = false;
                if (i < syncShadow.Length) syncShadow[i] = false;
            }
            for (int i = 0; i < worldAnimEntries.Count; i++)
            {
                WorldAnimEntry wa = worldAnimEntries[i];
                if (wa.Anim != null)
                {
                    wa.Anim.cullingType = wa.OrigCull;
                    if (wa.Culled) { wa.Anim.enabled = wa.OrigEnabled; wa.Culled = false; }
                }
            }
            for (int i = 0; i < worldBehavEntries.Count; i++)
            {
                WorldBehavEntry wb = worldBehavEntries[i];
                if (wb.Culled && wb.Comp != null) { wb.Comp.enabled = wb.OrigEnabled; wb.Culled = false; }
            }
            for (int i = 0; i < ropeRbEntries.Count; i++)
            {
                RopeRbEntry re = ropeRbEntries[i];
                if (re.Culled && re.Rb != null) { re.Rb.isKinematic = re.OrigKinematic; re.Culled = false; }
            }
            for (int i = 0; i < lightEntries.Count; i++)
                if (lightEntries[i].Culled || lightEntries[i].VertexOffloaded) RestoreLightEntry(lightEntries[i]);
            for (int i = 0; i < indoorEntries.Count; i++)
                if (indoorEntries[i].Culled) RestoreIndoorEntry(indoorEntries[i]);
            for (int i = 0; i < particleEntries.Count; i++)
                if (particleEntries[i].Culled) RestoreParticleEntry(particleEntries[i]);
            for (int i = 0; i < waterScrollEntries.Count; i++)
                if (waterScrollEntries[i].Culled && waterScrollEntries[i].Comp != null)
                {
                    waterScrollEntries[i].Comp.enabled = waterScrollEntries[i].OrigEnabled;
                    waterScrollEntries[i].Culled = false;
                }
            for (int i = 0; i < npcEntries.Count; i++)
            {
                if (npcEntries[i].Culled) RestoreNpcCollider(npcEntries[i]);
                if (npcEntries[i].OffscreenApplied) RestoreNpcOffscreen(npcEntries[i]);
            }
            CulledPointLights = 0;
            VertexOffloadedLights = 0;
            CulledNpcs = 0;
            CulledIndoorRenderers = 0;
            CulledParticles = 0;
            CulledWaterScrollers = 0;
            CulledWorldRenderers = 0;
            CulledSmallShadows = 0;
            CulledWorldAnims = 0;
            CulledRopeBodies = 0;
        }
    }
}
