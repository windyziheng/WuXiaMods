// Bootstrap.cs - 《江湖舆图》(WuxiaMap) 入口与场景感知驱动。
// 仅在大地图（M0000）及各 3D 城镇/门派探索场景（M0001..M0039）按需激活，
// 标题/养成/战斗/电影/F9 停用时自动彻底释放纹理与 UI，零常驻开销。
using System;
using System.IO;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace WuxiaMap
{
    public static class Bootstrap
    {
        static bool prevOrient = true;
        static bool prevNavMesh = true;

        public static void Run()
        {
            ReplCore.Extension = Repl.ModCommand;
            ReplCore.ExtraHelp = Repl.ModHelp();

            ModEntry.Run("WuxiaMap", new ModHooks
            {
                Configure = delegate
                {
                    HotkeyClient.RegisterAction("wuxiamap.toggle", "打开/关闭完整地图",
                        "探索场景内打开或关闭全屏江湖舆图与自动寻路", "WuxiaMap", "M");
                    Config.Load();
                    bool needRebake = (prevOrient != Config.OrientScreen) || (prevNavMesh != Config.ShowNavMesh);
                    prevOrient = Config.OrientScreen;
                    prevNavMesh = Config.ShowNavMesh;

                    MapDriver.Ensure();
                    if (!Config.Enabled)
                    {
                        FullMapUI.Close();
                        MinimapHUD.Destroy();
                        MapCapture.Release();
                        SceneScanner.Clear();
                    }
                    else
                    {
                        if (needRebake && MapCapture.HasValidMap && SceneScanner.Current != null)
                            MapCapture.CaptureCurrentScene(SceneScanner.Current);
                        if (FullMapUI.IsOpen) FullMapUI.OnConfigChanged(false);
                    }
                    Log.Line("WuxiaMap ready (" + Config.Summary() + ")");
                },
                Tick = null,
                Command = Repl.Execute,
            });
        }
    }

    public sealed class MapDriver : MonoBehaviour
    {
        static MapDriver instance;
        static string modsDir;

        bool lastAllowed = true;
        bool busRegistered;
        int lastGateFrame = -999;

        string activeScene = "";
        bool scenePendingInit;
        float sceneReadyAt;
        bool wasBlocked;
        int lastNpcSig = int.MinValue;
        float nextNpcCheck;
        float pendingRescanAt;

        public static void Ensure()
        {
            if (instance != null) return;
            try
            {
                modsDir = Directory.GetParent(Mod.Root).FullName;
                GameObject go = new GameObject("WuxiaMapDriver");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<MapDriver>();
            }
            catch (Exception ex)
            {
                Log.Line("MapDriver.Ensure failed: " + ex.Message);
            }
        }

        public static void NotifyCaptured(string scene)
        {
            if (instance == null) return;
            instance.activeScene = scene ?? "";
            instance.scenePendingInit = false;
            instance.wasBlocked = false;
            instance.lastNpcSig = SceneScanner.ComputeNpcSignature();
            instance.nextNpcCheck = Time.realtimeSinceStartup + 1.2f;
            instance.pendingRescanAt = 0f;
        }

        public static void ForceRescanAndCapture()
        {
            string scene = "";
            try { scene = Application.loadedLevelName ?? ""; } catch { }
            if (!MapData.IsExplorationScene(scene)) return;
            SceneScanResult scan = SceneScanner.ScanCurrentScene();
            if (scan != null && MapCapture.CaptureCurrentScene(scan))
                NotifyCaptured(scene);
        }

        void RescanMarkersAndSync(float nowTs)
        {
            SceneScanResult rescan = (SceneScanner.Current != null && MapCapture.HasValidMap)
                ? SceneScanner.RefreshDynamicMarkersOnly()
                : SceneScanner.ScanCurrentScene();
            if (rescan != null && !MapCapture.HasValidMap)
                MapCapture.CaptureCurrentScene(rescan);
            lastNpcSig = SceneScanner.ComputeNpcSignature();
            nextNpcCheck = nowTs + 1.2f;
            pendingRescanAt = 0f;
            if (FullMapUI.IsOpen) FullMapUI.OnLiveDataChanged();
        }

        bool IsAllowed()
        {
            if (!Config.Enabled) return false;
            if (Time.frameCount - lastGateFrame >= 30 || lastGateFrame < 0)
            {
                lastGateFrame = Time.frameCount;
                try { lastAllowed = string.IsNullOrEmpty(modsDir) || ManagerState.IsEnabled(modsDir, Mod.Name); }
                catch { lastAllowed = true; }
            }
            return lastAllowed;
        }

        static bool IsSafeToToggleFullMap()
        {
            if (MapData.IsBlockedForMinimap()) return false;
            // 正在输入文字时不误触 M 键
            try
            {
                Type inpT = Ngui.T("UIInput");
                if (inpT != null)
                {
                    FieldInfo sel = inpT.GetField("selection", BindingFlags.Public | BindingFlags.Static);
                    if (sel != null && sel.GetValue(null) != null) return false;
                }
            }
            catch { }
            return true;
        }

        void Update()
        {
            try
            {
                bool allowed = IsAllowed();
                if (!allowed)
                {
                    if (busRegistered)
                    {
                        ModBus.UnregisterOverlay("WuxiaMap");
                        busRegistered = false;
                    }
                    if (FullMapUI.IsOpen) FullMapUI.Close();
                    if (MinimapHUD.IsVisible) MinimapHUD.Destroy();
                    if (MapCapture.HasValidMap)
                    {
                        MapCapture.Release();
                        SceneScanner.Clear();
                        activeScene = "";
                    }
                    return;
                }
                if (!busRegistered)
                {
                    ModBus.RegisterOverlay("WuxiaMap", false, delegate { return FullMapUI.IsOpen; }, FullMapUI.Close);
                    busRegistered = true;
                }

                // 1. 场景切换检测
                string curScene = "";
                try { curScene = Application.loadedLevelName ?? ""; } catch { }

                if (!string.Equals(curScene, activeScene, StringComparison.Ordinal))
                {
                    activeScene = curScene;
                    if (FullMapUI.IsOpen) FullMapUI.Close();
                    MinimapHUD.Destroy();
                    MapCapture.Release();
                    SceneScanner.Clear();

                    if (MapData.IsExplorationScene(curScene))
                    {
                        scenePendingInit = true;
                        sceneReadyAt = Time.realtimeSinceStartup + 0.55f;
                        wasBlocked = false;
                        lastNpcSig = int.MinValue;
                        nextNpcCheck = 0f;
                        pendingRescanAt = 0f;
                    }
                    else
                    {
                        scenePendingInit = false;
                        wasBlocked = false;
                        pendingRescanAt = 0f;
                    }
                    return;
                }

                // 2. 进入探索场景且过场/战斗/读条完毕、可自由行动后再首次扫描与航拍烘焙
                if (scenePendingInit)
                {
                    if (MapData.IsGameLoading() || MapData.GetGlobalBool("m_bMovie") ||
                        MapData.GetGlobalBool("m_bBattle") || Time.realtimeSinceStartup < sceneReadyAt)
                        return;
                    scenePendingInit = false;
                    SceneScanResult scan = SceneScanner.ScanCurrentScene();
                    if (scan != null) MapCapture.CaptureCurrentScene(scan);
                    wasBlocked = MapData.IsBlockedForMinimap();
                    lastNpcSig = SceneScanner.ComputeNpcSignature();
                    nextNpcCheck = Time.realtimeSinceStartup + 1.2f;
                    pendingRescanAt = 0f;
                    return;
                }

                if (!MapData.IsExplorationScene(curScene)) return;

                // 2b. 过场/战斗/对话结束瞬间，或城镇分帧刷出 NPC、任务旗标变更时，静默重扫标点（不重烘焙底图）
                float nowTs = Time.realtimeSinceStartup;
                bool blockedNow = MapData.IsBlockedForMinimap();
                if (wasBlocked && !blockedNow)
                {
                    pendingRescanAt = nowTs + 0.15f;
                    nextNpcCheck = nowTs + 1.0f;
                }
                wasBlocked = blockedNow;

                if (!blockedNow)
                {
                    if (pendingRescanAt > 0f && nowTs >= pendingRescanAt)
                        RescanMarkersAndSync(nowTs);
                    else if (nowTs >= nextNpcCheck)
                    {
                        nextNpcCheck = nowTs + 1.2f;
                        int sig = SceneScanner.ComputeNpcSignature();
                        if (sig != lastNpcSig)
                            RescanMarkersAndSync(nowTs);
                    }
                }

                // 3. 动态同步主角朝向、巡逻 NPC 与宝箱状态
                SceneScanner.TickDynamic();

                // 4. 统一快捷键开关完整地图（默认 M，支持多键组合）
                if (HotkeyClient.IsDown("wuxiamap.toggle"))
                {
                    if (FullMapUI.IsOpen)
                    {
                        FullMapUI.Close();
                        return;
                    }
                    if (IsSafeToToggleFullMap())
                    {
                        FullMapUI.Open();
                        return;
                    }
                }

                // 5. 驱动完整地图或常驻迷你小地图
                if (FullMapUI.IsOpen)
                    FullMapUI.Tick();
                else
                    MinimapHUD.Tick();
            }
            catch (Exception ex)
            {
                Errors.Record("map.tick", ex);
            }
        }

        void OnDestroy()
        {
            ModBus.UnregisterOverlay("WuxiaMap");
            busRegistered = false;
        }
    }
}
