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

            ModEntry.Run(@"H:\SteamLibrary\steamapps\common\Tale of Wuxia\Mods\WuxiaMap", new ModHooks
            {
                Configure = delegate
                {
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
        int lastGateFrame = -999;

        string activeScene = "";
        bool scenePendingInit;
        float sceneReadyAt;
        float npcWatchUntil;
        float nextNpcWatchCheck;
        int lastNpcChildCount = -1;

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
            instance.lastNpcChildCount = ProbeLiveNpcCount();
            instance.npcWatchUntil = Time.realtimeSinceStartup + 8.5f;
            instance.nextNpcWatchCheck = Time.realtimeSinceStartup + 0.85f;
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

        static int ProbeLiveNpcCount()
        {
            try
            {
                GameObject go = GameObject.Find("MapNpc");
                if (go != null) return go.transform.childCount;
            }
            catch { }
            try
            {
                Type nt = Util.Find("NpcCollider");
                if (nt != null)
                {
                    UnityEngine.Object[] all = UnityEngine.Object.FindObjectsOfType(nt);
                    return all != null ? all.Length : 0;
                }
            }
            catch { }
            return 0;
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
            if (HotkeyClient.IsUIOpen()) return false;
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
                if (!IsAllowed())
                {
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
                        npcWatchUntil = 0f;
                        lastNpcChildCount = -1;
                    }
                    else
                    {
                        scenePendingInit = false;
                        npcWatchUntil = 0f;
                    }
                    return;
                }

                // 2. 进入探索场景且读条完毕后一次性扫描 + 航拍烘焙
                if (scenePendingInit)
                {
                    if (MapData.IsGameLoading() || Time.realtimeSinceStartup < sceneReadyAt)
                        return;
                    scenePendingInit = false;
                    SceneScanResult scan = SceneScanner.ScanCurrentScene();
                    if (scan != null) MapCapture.CaptureCurrentScene(scan);
                    lastNpcChildCount = ProbeLiveNpcCount();
                    npcWatchUntil = Time.realtimeSinceStartup + 8.5f;
                    nextNpcWatchCheck = Time.realtimeSinceStartup + 0.85f;
                    return;
                }

                if (!MapData.IsExplorationScene(curScene)) return;

                // 2b. 城镇场景原版会通过 _StartDelayLoading 异步分批刷出 NPC：监测到数量增长时静默重扫标点（不重烘焙底图）
                float nowTs = Time.realtimeSinceStartup;
                if (npcWatchUntil > 0f && nowTs <= npcWatchUntil && nowTs >= nextNpcWatchCheck)
                {
                    nextNpcWatchCheck = nowTs + 0.85f;
                    int cnt = ProbeLiveNpcCount();
                    if (cnt != lastNpcChildCount && cnt > 0)
                    {
                        lastNpcChildCount = cnt;
                        SceneScanner.ScanCurrentScene();
                        if (FullMapUI.IsOpen) FullMapUI.OnConfigChanged(false);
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
    }
}
