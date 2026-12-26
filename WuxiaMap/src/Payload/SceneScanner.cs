// SceneScanner.cs - 全场景 6 大类实体实时扫描器、室外主簇定界算法（过滤远离的室内房间）与低频动态刷新。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace WuxiaMap
{
    public enum MarkerKind
    {
        QuestNpc = 0,
        Landmark = 1,
        Store = 2,
        SmallGame = 3,
        Chest = 4,
        Shortcut = 5,
        NormalNpc = 6
    }

    public sealed class MapMarker
    {
        public string Id;
        public MarkerKind Kind;
        public string SubKind = "";     // exit / warp / door / jump / Mining / Hunt / Fish / Herbs / chest_*
        public string Title = "";
        public string Subtitle = "";
        public string Detail = "";
        public Vector3 WorldPos;        // 实际显示在室外大地图上的坐标（室内宝箱/NPC自动锚定外门）
        public Vector3 RawPos;          // 原始 3D 坐标
        public bool HasDest;
        public Vector3 DestPos;         // 同场景快捷传送/画舫终点
        public bool IsIndoor;
        public int Priority = 2;        // 1=核心高优, 2=重要, 3=常规
        public int Tier = 1;            // 地点名称层级：1=主区名, 2=细部建筑
        public bool IsOpened;           // 宝箱已开
        public bool IsDone;             // 任务旗标已完成
        public bool IsHighValue;        // 神装/秘籍高价宝箱
        public bool MoralWarn;          // 扣道德预警
        public bool ToolReady = true;   // 小游戏工具齐全
        public int NpcId;
        public int StoreId;
        public string BoxId = "";
        public string LockDesc = "宝箱";
        public string TargetScene = "";
        public string DoneFlag = "";
        public string CodexUri = "";
        public Transform LiveTransform; // 巡逻/移动 NPC 实时跟随
        public Component LiveComp;      // TreasureBox 实时刷新 m_bOpen
    }

    public sealed class PortalLink
    {
        public string Name;
        public string RawName = "";
        public Vector3 OutsidePos;
        public Vector3 InsidePos;
        public bool HasInside;
        public bool OutToOutSide;
        public Transform RoomRoot;
    }

    public sealed class SceneScanResult
    {
        public string SceneName = "";
        public string MapTitle = "";
        public bool IsWorldMap;
        public Vector3 BoundsMin;
        public Vector3 BoundsMax;
        public float BoundsYMin;
        public float BoundsYMax;
        public Vector3 PlayerPos;
        public float PlayerYawDeg;
        public bool PlayerInside;
        public Vector3 PlayerDisplayPos;
        public string PlayerInsideLabel = "";

        public readonly List<MapMarker> Markers = new List<MapMarker>();
        public readonly List<PortalLink> Portals = new List<PortalLink>();

        public int CountQuest;
        public int CountLandmark;
        public int CountStore;
        public int CountSmallGame;
        public int CountChestTotal;
        public int CountChestOpened;
        public int CountShortcut;
        public int CountNormalNpc;

        public void Recount()
        {
            CountQuest = CountLandmark = CountStore = CountSmallGame = 0;
            CountChestTotal = CountChestOpened = CountShortcut = CountNormalNpc = 0;
            for (int i = 0; i < Markers.Count; i++)
            {
                MapMarker m = Markers[i];
                switch (m.Kind)
                {
                    case MarkerKind.QuestNpc: CountQuest++; break;
                    case MarkerKind.Landmark: CountLandmark++; break;
                    case MarkerKind.Store: CountStore++; break;
                    case MarkerKind.SmallGame: CountSmallGame++; break;
                    case MarkerKind.Chest:
                        CountChestTotal++;
                        if (m.IsOpened) CountChestOpened++;
                        break;
                    case MarkerKind.Shortcut: CountShortcut++; break;
                    case MarkerKind.NormalNpc: CountNormalNpc++; break;
                }
            }
        }
    }

    public static class SceneScanner
    {
        public static SceneScanResult Current { get; private set; }

        static Transform cachedPlayerTr;
        static float nextDynamicRefresh;

        // Per-scene NPC & Store component caches (avoid repeated 63k FindObjectsOfType spikes)
        static readonly List<Component> cachedNpcColliders = new List<Component>();
        static readonly HashSet<int> cachedNpcIds = new HashSet<int>();
        static readonly List<Component> cachedStandaloneStores = new List<Component>();
        static Type tHeluoMapData;
        static FieldInfo fHeluoGoNpc;
        static int lastGoNpcChildCount = -1;

        public static void Clear()
        {
            Current = null;
            cachedPlayerTr = null;
            cachedNpcColliders.Clear();
            cachedNpcIds.Clear();
            cachedStandaloneStores.Clear();
            lastGoNpcChildCount = -1;
        }

        public static SceneScanResult ScanCurrentScene()
        {
            MapData.EnsureLoaded();
            string scene = "";
            try { scene = Application.loadedLevelName ?? ""; } catch { }

            SceneScanResult res = new SceneScanResult();
            res.SceneName = scene;
            res.MapTitle = MapData.GetMapName(scene);
            res.IsWorldMap = string.Equals(scene, "M0000", StringComparison.OrdinalIgnoreCase);

            cachedPlayerTr = FindPlayerTransform();
            if (cachedPlayerTr != null)
            {
                res.PlayerPos = cachedPlayerTr.position;
                res.PlayerDisplayPos = res.PlayerPos;
                res.PlayerYawDeg = cachedPlayerTr.eulerAngles.y;
            }

            // 1. 先扫描 PortalEffect，确定室内/室外对应门户，便于后续隔离室内远端坐标
            ScanPortals(res);

            // 2. 扫描室外锚点与 NavMesh 顶点，聚类计算主室外包围盒（剔除远离的室内房与极远装饰山）
            ComputeOutdoorBounds(res);

            // 3. 扫描全部 6 大类实体
            ScanMoveScenes(res);
            ScanMovieEventCubes(res);
            ScanOffMeshLinks(res);
            ScanSmallGames(res);
            ScanTreasureBoxes(res);
            HashSet<int> shopIdsSeen = new HashSet<int>();
            ScanNpcs(res, shopIdsSeen);
            ScanStandaloneStores(res, shopIdsSeen);
            // 门户标注放在 NPC/商店之后，便于按室内角色自动推断建筑中文名（怡春院/衙门/当铺/茶馆等）
            ScanPortalDoorMarkers(res);
            ScanLandmarks(res);

            // 4. 更新主角室内状态与计数
            UpdatePlayerPose(res);
            res.Recount();

            Current = res;
            nextDynamicRefresh = Time.realtimeSinceStartup + 0.25f;

            if (Config.Verbose)
            {
                Log.Line("scan " + scene + " (" + res.MapTitle + ") bounds=[" +
                    res.BoundsMin.x.ToString("F1") + "," + res.BoundsMin.z.ToString("F1") + "]..[" +
                    res.BoundsMax.x.ToString("F1") + "," + res.BoundsMax.z.ToString("F1") + "] " +
                    "Q=" + res.CountQuest + " L=" + res.CountLandmark + " S=" + res.CountStore +
                    " G=" + res.CountSmallGame + " C=" + res.CountChestOpened + "/" + res.CountChestTotal +
                    " P=" + res.CountShortcut + " N=" + res.CountNormalNpc);
            }
            return res;
        }

        // 低频增量同步（20Hz 主角朝向，4Hz 动态 NPC 与宝箱开关），零 FindObjectsOfType
        public static void TickDynamic()
        {
            if (Current == null) return;
            UpdatePlayerPose(Current);

            float now = Time.realtimeSinceStartup;
            if (now < nextDynamicRefresh) return;
            nextDynamicRefresh = now + 0.25f;

            if (RefreshChestsNow() && FullMapUI.IsOpen)
                FullMapUI.OnLiveDataChanged();

            for (int i = 0; i < Current.Markers.Count; i++)
            {
                MapMarker m = Current.Markers[i];
                if (m.LiveTransform != null)
                {
                    Vector3 p = m.LiveTransform.position;
                    if ((p - m.RawPos).sqrMagnitude > 0.04f)
                    {
                        m.RawPos = p;
                        bool indoor;
                        string inLbl;
                        m.WorldPos = MapOutdoorPosition(Current, p, out indoor, out inLbl);
                        m.IsIndoor = indoor;
                    }
                }
                if (m.Kind == MarkerKind.SmallGame)
                {
                    bool ready; string st;
                    MapData.CheckSmallGameTools(m.SubKind, out ready, out st);
                    m.ToolReady = ready;
                    m.Subtitle = st;
                }
            }
        }

        // 统一刷新宝箱开启态、副标题描述、门户摘要与数量统计（支持现场开箱与读回旧档）
        static void ApplyChestState(MapMarker m, bool opened)
        {
            if (m == null) return;
            m.IsOpened = opened;
            m.SubKind = opened ? "chest_open" : (m.MoralWarn ? "chest_warn" : (m.IsHighValue ? "chest_high" : "chest"));
            string ld = string.IsNullOrEmpty(m.LockDesc) ? "宝箱" : m.LockDesc;
            m.Subtitle = (opened ? "已开启 · " : "未开启 · ") + ld + (m.MoralWarn ? " · ⚠扣道德" : "");
        }

        public static bool RefreshChestsNow()
        {
            if (Current == null) return false;
            bool changed = false;
            for (int i = 0; i < Current.Markers.Count; i++)
            {
                MapMarker m = Current.Markers[i];
                if (m.Kind != MarkerKind.Chest) continue;
                bool openedNow = false;
                if (m.LiveComp != null)
                {
                    object b = Ngui.Get(m.LiveComp, "m_bOpen");
                    if (b is bool && (bool)b) openedNow = true;
                }
                if (!openedNow && !string.IsNullOrEmpty(m.BoxId))
                    openedNow = MapData.IsChestOpenedInSave(m.BoxId);

                bool subtitleMismatch = string.IsNullOrEmpty(m.Subtitle) ||
                    (openedNow && m.Subtitle.StartsWith("未开启", StringComparison.Ordinal)) ||
                    (!openedNow && m.Subtitle.StartsWith("已开启", StringComparison.Ordinal));
                if (openedNow != m.IsOpened || subtitleMismatch)
                {
                    ApplyChestState(m, openedNow);
                    changed = true;
                }
            }
            if (changed)
            {
                Current.Recount();
                RefreshDoorDetails(Current);
            }
            return changed;
        }

        static void RefreshDoorDetails(SceneScanResult res)
        {
            if (res == null) return;
            for (int i = 0; i < res.Markers.Count; i++)
            {
                MapMarker m = res.Markers[i];
                if (m.Kind != MarkerKind.Shortcut || m.SubKind != "door" || string.IsNullOrEmpty(m.Id)) continue;
                if (!m.Id.StartsWith("door_", StringComparison.Ordinal)) continue;
                int pIdx;
                if (int.TryParse(m.Id.Substring(5), out pIdx) && pIdx >= 0 && pIdx < res.Portals.Count)
                    m.Detail = BuildDoorDetail(res, res.Portals[pIdx], m.Title);
            }
        }

        static Transform FindPlayerTransform()
        {
            try
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) return p.transform;
            }
            catch { }
            try
            {
                Type pcT = Util.Find("PlayerController");
                if (pcT != null)
                {
                    FieldInfo fi = pcT.GetField("m_Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    Component c = fi != null ? fi.GetValue(null) as Component : null;
                    if (c != null) return c.transform;
                }
            }
            catch { }
            return null;
        }

        static void UpdatePlayerPose(SceneScanResult res)
        {
            if (cachedPlayerTr == null) cachedPlayerTr = FindPlayerTransform();
            if (cachedPlayerTr == null) return;
            res.PlayerPos = cachedPlayerTr.position;
            res.PlayerYawDeg = cachedPlayerTr.eulerAngles.y;

            bool inside = MapData.IsHouseInsideFlag() || !IsWithinOutdoor(res, res.PlayerPos, 28f);
            res.PlayerInside = inside;
            if (inside)
            {
                PortalLink pl = FindNearestInsidePortal(res, res.PlayerPos);
                if (pl != null)
                {
                    res.PlayerDisplayPos = pl.OutsidePos;
                    res.PlayerInsideLabel = string.IsNullOrEmpty(pl.Name) ? "室内" : pl.Name;
                }
                else
                {
                    // 兜底钳制在室外包围盒内
                    res.PlayerDisplayPos = new Vector3(
                        Mathf.Clamp(res.PlayerPos.x, res.BoundsMin.x, res.BoundsMax.x),
                        res.PlayerPos.y,
                        Mathf.Clamp(res.PlayerPos.z, res.BoundsMin.z, res.BoundsMax.z));
                    res.PlayerInsideLabel = "室内";
                }
            }
            else
            {
                res.PlayerDisplayPos = res.PlayerPos;
                res.PlayerInsideLabel = "";
            }
        }

        static bool IsWithinOutdoor(SceneScanResult res, Vector3 p, float margin)
        {
            return p.x >= res.BoundsMin.x - margin && p.x <= res.BoundsMax.x + margin &&
                   p.z >= res.BoundsMin.z - margin && p.z <= res.BoundsMax.z + margin;
        }

        static PortalLink FindNearestInsidePortal(SceneScanResult res, Vector3 pos)
        {
            PortalLink best = null;
            float bestD2 = float.MaxValue;
            for (int i = 0; i < res.Portals.Count; i++)
            {
                PortalLink pl = res.Portals[i];
                if (!pl.HasInside) continue;
                float dx = pos.x - pl.InsidePos.x;
                float dz = pos.z - pl.InsidePos.z;
                float d2 = dx * dx + dz * dz;
                if (d2 < bestD2) { bestD2 = d2; best = pl; }
            }
            return best;
        }

        static Vector3 MapOutdoorPosition(SceneScanResult res, Vector3 raw, out bool isIndoor, out string indoorLabel)
        {
            isIndoor = false;
            indoorLabel = "";
            if (IsWithinOutdoor(res, raw, 25f)) return raw;
            isIndoor = true;
            PortalLink pl = FindNearestInsidePortal(res, raw);
            if (pl != null)
            {
                indoorLabel = string.IsNullOrEmpty(pl.Name) ? "室内" : pl.Name;
                return pl.OutsidePos;
            }
            return raw;
        }

        // ---------------------------------------------------------------- 1. PortalEffect 扫描

        static void ScanPortals(SceneScanResult res)
        {
            Type pt = Util.Find("PortalEffect");
            if (pt == null) return;
            try
            {
                UnityEngine.Object[] all = UnityEngine.Object.FindObjectsOfType(pt);
                for (int i = 0; i < all.Length; i++)
                {
                    Component c = all[i] as Component;
                    if (c == null) continue;
                    Collider outCol = Ngui.Get(c, "OutSideHitcollider") as Collider;
                    Transform outTr = Ngui.Get(c, "GoingToOutSide") as Transform;
                    Transform inTr = Ngui.Get(c, "PortalInsidePosition") as Transform;
                    Transform roomTr = Ngui.Get(c, "AllRoomThing") as Transform;
                    object otoObj = Ngui.Get(c, "OutToOutSide");
                    bool outToOut = otoObj is bool && (bool)otoObj;

                    // 优先使用室外碰撞体中心 OutSideHitcollider（最准确的室外门坐标）
                    Vector3 outPos = outCol != null ? outCol.bounds.center
                        : (outTr != null ? outTr.position : c.transform.position);
                    if (outCol != null && outPos.sqrMagnitude < 0.01f)
                        outPos = outCol.transform.position;

                    PortalLink pl = new PortalLink();
                    pl.RawName = c.gameObject.name + (roomTr != null ? ("/" + roomTr.name) : "");
                    pl.Name = InferPortalLabel(c.gameObject.name, roomTr != null ? roomTr.name : "");
                    pl.OutsidePos = outPos;
                    pl.OutToOutSide = outToOut;
                    pl.RoomRoot = roomTr;
                    if (inTr != null)
                    {
                        pl.HasInside = true;
                        pl.InsidePos = inTr.position;
                    }
                    res.Portals.Add(pl);
                }
            }
            catch (Exception e) { Errors.Record("map.scanPortals", e); }
        }

        // 扫描原版跨场景传送触发器 MoveScenes（城镇大门/出城口/龙井村/灵隐寺/大地图等）
        static void ScanMoveScenes(SceneScanResult res)
        {
            Type mt = Util.Find("MoveScenes");
            if (mt == null) return;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                UnityEngine.Object[] all = UnityEngine.Object.FindObjectsOfType(mt);
                for (int i = 0; i < all.Length; i++)
                {
                    Component c = all[i] as Component;
                    if (c == null || !c.gameObject.activeInHierarchy) continue;
                    string target = (Ngui.Get(c, "m_strScenesName") as string ?? "").Trim();
                    if (string.IsNullOrEmpty(target)) continue;

                    Vector3 rawPos = c.transform.position;
                    BoxCollider bc = c.GetComponent<BoxCollider>();
                    if (bc != null) rawPos = bc.bounds.center;

                    bool indoor; string inLbl;
                    Vector3 disp = MapOutdoorPosition(res, rawPos, out indoor, out inLbl);
                    if (!IsWithinOutdoor(res, disp, 55f)) continue;

                    string dedup = target + "@" + Mathf.RoundToInt(disp.x / 10f) + "," + Mathf.RoundToInt(disp.z / 10f);
                    if (seen.Contains(dedup)) continue;
                    seen.Add(dedup);

                    string destName = MapData.GetMapName(target);
                    MapMarker m = new MapMarker();
                    m.Id = "ms_exit_" + target + "_" + i;
                    m.Kind = MarkerKind.Shortcut;
                    m.SubKind = "exit";
                    m.Title = res.IsWorldMap ? destName : ("前往 " + destName);
                    m.Subtitle = res.IsWorldMap ? ("大地图入口 (" + target + ")") : ("场景出入口 → " + destName);
                    m.Detail = res.IsWorldMap
                        ? ("走近此处可进入「" + destName + "」探索场景。")
                        : ("从此城门/通路可离开当前区域，前往「" + destName + "」。");
                    m.WorldPos = disp;
                    m.RawPos = rawPos;
                    m.IsIndoor = indoor;
                    m.TargetScene = target;
                    m.Priority = 1;
                    SceneMeta sm = MapData.GetSceneMeta(target);
                    if (sm != null && !string.IsNullOrEmpty(sm.GuideUri)) m.CodexUri = sm.GuideUri;
                    res.Markers.Add(m);
                }
            }
            catch (Exception e) { Errors.Record("map.scanMoveScenes", e); }
        }

        static string InferPortalLabel(string goName, string roomName)
        {
            string s = ((goName ?? "") + " " + (roomName ?? "")).ToLowerInvariant();
            if (s.Contains("inn") || s.Contains("tavern") || s.Contains("wine") || s.Contains("jiuguan") || s.Contains("taibai")) return "酒馆";
            if (s.Contains("tea") || s.Contains("chaguan")) return "茶馆";
            if (s.Contains("pawn") || s.Contains("dangpu")) return "当铺";
            if (s.Contains("antique") || s.Contains("guwan")) return "古玩店";
            if (s.Contains("smith") || s.Contains("tiejiang") || s.Contains("forge")) return "铁匠铺";
            if (s.Contains("drug") || s.Contains("med") || s.Contains("yaopu") || s.Contains("herb")) return "药铺";
            if (s.Contains("brothel") || s.Contains("yichun")) return "怡春院";
            if (s.Contains("yamen") || s.Contains("gov") || s.Contains("office")) return "衙门";
            if (s.Contains("temple") || s.Contains("baima") || s.Contains("lingyin")) return "寺庙大殿";
            if (s.Contains("house") || s.Contains("room") || s.Contains("indoor")) return "民宅/内室";
            return "建筑门户";
        }

        // ---------------------------------------------------------------- 2. 室外主簇定界（剔除室内独立远端坐标）

        static void ComputeOutdoorBounds(SceneScanResult res)
        {
            List<Vector3> anchors = new List<Vector3>();

            // A. 已知地标与室外门户
            List<LandmarkMeta> lms = MapData.GetLandmarks(res.SceneName);
            for (int i = 0; i < lms.Count; i++)
                anchors.Add(new Vector3(lms[i].X, res.PlayerPos.y, lms[i].Z));

            for (int i = 0; i < res.Portals.Count; i++)
                anchors.Add(res.Portals[i].OutsidePos);

            // B. 大地图场景使用 WordName_M00* 与场景入口作为锚点
            if (res.IsWorldMap)
            {
                GameObject[] allGos = UnityEngine.Object.FindObjectsOfType(typeof(GameObject)) as GameObject[];
                if (allGos != null)
                {
                    for (int i = 0; i < allGos.Length; i++)
                    {
                        string n = allGos[i].name;
                        if (string.IsNullOrEmpty(n)) continue;
                        if (n.StartsWith("WordName_M00", StringComparison.OrdinalIgnoreCase) ||
                            (n.Length == 5 && n.StartsWith("M00", StringComparison.OrdinalIgnoreCase)))
                        {
                            anchors.Add(allGos[i].transform.position);
                        }
                    }
                }
            }

                    // 也优先将同场景的 MoveScenes 坐标纳入室外定界锚点
            AddComponentPositions(anchors, Util.Find("MoveScenes"), res.Portals);
            AddComponentPositions(anchors, Util.Find("Heluo.Wulin.UI.SmallGame") ?? Util.Find("SmallGame"), res.Portals);
            AddComponentPositions(anchors, Util.Find("MovieEventCube"), res.Portals);

            // D. NavMesh 顶点（最重要：精确覆盖全部可行走室外街道！）
            List<Vector3> navVerts = new List<Vector3>();
            try
            {
                NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
                if (tri.vertices != null && tri.vertices.Length > 0)
                {
                    for (int i = 0; i < tri.vertices.Length; i++)
                        navVerts.Add(tri.vertices[i]);
                }
            }
            catch { }

            // 合并候选点并做 2D 网格连通簇聚类，只保留最大室外连通主簇（彻底消灭 x=2000 室内房拉爆视野！）
            List<Vector3> allPts = new List<Vector3>(navVerts.Count + anchors.Count + 4);
            for (int i = 0; i < navVerts.Count; i++)
            {
                if (!IsNearAnyInsidePortal(res.Portals, navVerts[i], 65f))
                    allPts.Add(navVerts[i]);
            }
            for (int i = 0; i < anchors.Count; i++) allPts.Add(anchors[i]);
            if (cachedPlayerTr != null && !MapData.IsHouseInsideFlag() && !IsNearAnyInsidePortal(res.Portals, res.PlayerPos, 45f))
                allPts.Add(res.PlayerPos);

            if (allPts.Count == 0)
            {
                Vector3 c = cachedPlayerTr != null ? res.PlayerPos : Vector3.zero;
                res.BoundsMin = new Vector3(c.x - 80f, c.y - 10f, c.z - 80f);
                res.BoundsMax = new Vector3(c.x + 80f, c.y + 30f, c.z + 80f);
                res.BoundsYMin = c.y - 10f;
                res.BoundsYMax = c.y + 30f;
                return;
            }

            // 网格单元聚类（城镇 55u，大地图 120u）
            float cell = res.IsWorldMap ? 120f : 55f;
            Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>();
            for (int i = 0; i < allPts.Count; i++)
            {
                int gx = Mathf.FloorToInt(allPts[i].x / cell);
                int gz = Mathf.FloorToInt(allPts[i].z / cell);
                long k = PackCell(gx, gz);
                List<int> bucket;
                if (!grid.TryGetValue(k, out bucket)) { bucket = new List<int>(); grid[k] = bucket; }
                bucket.Add(i);
            }

            // BFS 找包含最多点数（且加权室外锚点）的连通簇
            HashSet<long> visited = new HashSet<long>();
            List<int> bestCluster = null;
            int bestScore = -1;
            int anchorStartIdx = navVerts.Count;

            foreach (KeyValuePair<long, List<int>> kv in grid)
            {
                if (visited.Contains(kv.Key)) continue;
                Queue<long> q = new Queue<long>();
                List<int> cluster = new List<int>();
                int score = 0;
                q.Enqueue(kv.Key);
                visited.Add(kv.Key);

                while (q.Count > 0)
                {
                    long cur = q.Dequeue();
                    List<int> b;
                    if (grid.TryGetValue(cur, out b))
                    {
                        for (int j = 0; j < b.Count; j++)
                        {
                            int idx = b[j];
                            cluster.Add(idx);
                            score += (idx >= anchorStartIdx ? 8 : 1);
                        }
                    }
                    int cx, cz;
                    UnpackCell(cur, out cx, out cz);
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            if (dx == 0 && dz == 0) continue;
                            long nk = PackCell(cx + dx, cz + dz);
                            if (!visited.Contains(nk) && grid.ContainsKey(nk))
                            {
                                visited.Add(nk);
                                q.Enqueue(nk);
                            }
                        }
                    }
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    bestCluster = cluster;
                }
            }

            float minX = float.MaxValue, maxX = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;

            if (bestCluster != null && bestCluster.Count > 0)
            {
                for (int i = 0; i < bestCluster.Count; i++)
                {
                    Vector3 p = allPts[bestCluster[i]];
                    if (p.x < minX) minX = p.x;
                    if (p.x > maxX) maxX = p.x;
                    if (p.z < minZ) minZ = p.z;
                    if (p.z > maxZ) maxZ = p.z;
                    if (p.y < minY) minY = p.y;
                    if (p.y > maxY) maxY = p.y;
                }
            }

            // 适度外扩留白，让边界城门/海岸完整入画
            float pad = res.IsWorldMap ? 18f : 14f;
            res.BoundsMin = new Vector3(minX - pad, minY, minZ - pad);
            res.BoundsMax = new Vector3(maxX + pad, maxY, maxZ + pad);
            res.BoundsYMin = minY;
            res.BoundsYMax = maxY;
        }

        static long PackCell(int gx, int gz)
        {
            return ((long)(gx + 32768) << 20) | (uint)(gz + 32768);
        }

        static void UnpackCell(long k, out int gx, out int gz)
        {
            gx = (int)(k >> 20) - 32768;
            gz = (int)(k & 0xFFFFF) - 32768;
        }

        static bool IsNearAnyInsidePortal(List<PortalLink> portals, Vector3 p, float radius)
        {
            float r2 = radius * radius;
            for (int i = 0; i < portals.Count; i++)
            {
                PortalLink pl = portals[i];
                if (!pl.HasInside) continue;
                // 若内室坐标离外门超过 120u，说明是独立远端室内房
                float sepX = pl.InsidePos.x - pl.OutsidePos.x;
                float sepZ = pl.InsidePos.z - pl.OutsidePos.z;
                if (sepX * sepX + sepZ * sepZ < 120f * 120f) continue;

                float dx = p.x - pl.InsidePos.x;
                float dz = p.z - pl.InsidePos.z;
                if (dx * dx + dz * dz < r2) return true;
            }
            return false;
        }

        static void AddComponentPositions(List<Vector3> dst, Type t, List<PortalLink> portals)
        {
            if (t == null) return;
            try
            {
                UnityEngine.Object[] all = UnityEngine.Object.FindObjectsOfType(t);
                for (int i = 0; i < all.Length; i++)
                {
                    Component c = all[i] as Component;
                    if (c == null || !c.gameObject.activeInHierarchy) continue;
                    Vector3 p = c.transform.position;
                    // 剔除位于世界原点 (0,0,0) 的占位空体，防止拉偏室外包围盒
                    if (p.x * p.x + p.z * p.z < 0.04f) continue;
                    if (!IsNearAnyInsidePortal(portals, p, 65f)) dst.Add(p);
                }
            }
            catch { }
        }

        // ---------------------------------------------------------------- 3. 快捷路径与出入口

        static void ScanMovieEventCubes(SceneScanResult res)
        {
            Type mt = Util.Find("MovieEventCube");
            if (mt == null) return;
            HashSet<string> seenTransfer = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                UnityEngine.Object[] all = UnityEngine.Object.FindObjectsOfType(mt);
                for (int i = 0; i < all.Length; i++)
                {
                    Component c = all[i] as Component;
                    if (c == null || !c.gameObject.activeInHierarchy) continue;

                    object modeObj = Ngui.Get(c, "eventMode");
                    string modeStr = modeObj != null ? modeObj.ToString() : "";
                    Vector3 rawPos = c.transform.position;
                    if (rawPos.x * rawPos.x + rawPos.z * rawPos.z < 0.04f) continue;

                    if (string.Equals(modeStr, "Transfer", StringComparison.OrdinalIgnoreCase))
                    {
                        string target = (Ngui.Get(c, "strTransferSceneName") as string ?? "").Trim();
                        if (string.IsNullOrEmpty(target)) continue;
                        bool indoor; string inLbl;
                        Vector3 disp = MapOutdoorPosition(res, rawPos, out indoor, out inLbl);
                        if (!IsWithinOutdoor(res, disp, 45f)) continue;

                        string dedup = target + "@" + Mathf.RoundToInt(disp.x / 10f) + "," + Mathf.RoundToInt(disp.z / 10f);
                        if (seenTransfer.Contains(dedup)) continue;
                        seenTransfer.Add(dedup);

                        string destName = MapData.GetMapName(target);
                        MapMarker m = new MapMarker();
                        m.Id = "exit_" + target + "_" + i;
                        m.Kind = MarkerKind.Shortcut;
                        m.SubKind = "exit";
                        m.Title = res.IsWorldMap ? destName : ("前往 " + destName);
                        m.Subtitle = res.IsWorldMap ? ("大地图入口 (" + target + ")") : ("场景出入口 → " + destName);
                        m.Detail = res.IsWorldMap
                            ? ("走近此处可进入「" + destName + "」探索场景。")
                            : ("从此出入口可离开当前区域，直接前往「" + destName + "」。");
                        m.WorldPos = disp;
                        m.RawPos = rawPos;
                        m.IsIndoor = indoor;
                        m.TargetScene = target;
                        m.Priority = 1;
                        SceneMeta sm = MapData.GetSceneMeta(target);
                        if (sm != null && !string.IsNullOrEmpty(sm.GuideUri)) m.CodexUri = sm.GuideUri;
                        res.Markers.Add(m);
                    }
                    else if (string.Equals(modeStr, "SetTransform", StringComparison.OrdinalIgnoreCase))
                    {
                        object vpObj = Ngui.Get(c, "vPos");
                        if (!(vpObj is Vector3)) continue;
                        Vector3 dest = (Vector3)vpObj;
                        if (dest.x * dest.x + dest.z * dest.z < 0.04f) continue;

                        // 仅展示同室外区域的有意义捷径（距离 > 12u，排除室内外门切换）
                        if (!IsWithinOutdoor(res, rawPos, 30f) || !IsWithinOutdoor(res, dest, 30f)) continue;
                        float dist = Vector3.Distance(rawPos, dest);
                        if (dist < 12f) continue;

                        string goName = (c.gameObject.name ?? "").ToLowerInvariant();
                        string label = goName.Contains("ship") || goName.Contains("boat") ? "画舫渡口" : "快捷通道";
                        MapMarker m = new MapMarker();
                        m.Id = "warp_" + i;
                        m.Kind = MarkerKind.Shortcut;
                        m.SubKind = "warp";
                        m.Title = label;
                        m.Subtitle = "同场景快速传送（跨距 " + Mathf.RoundToInt(dist) + " 步）";
                        m.Detail = "触发后直接传至连线另一端位置，可大幅节省跑图时间。";
                        m.WorldPos = rawPos;
                        m.RawPos = rawPos;
                        m.HasDest = true;
                        m.DestPos = dest;
                        m.Priority = 1;
                        res.Markers.Add(m);
                    }
                }
            }
            catch (Exception e) { Errors.Record("map.scanMovieCubes", e); }
        }

        static void ScanPortalDoorMarkers(SceneScanResult res)
        {
            if (res.IsWorldMap) return;
            for (int i = 0; i < res.Portals.Count; i++)
            {
                PortalLink pl = res.Portals[i];
                if (!IsWithinOutdoor(res, pl.OutsidePos, 35f)) continue;

                // 室外↔室外快捷传送（如杭州画舫/密道 OutToOutSide=true）
                if (pl.OutToOutSide && pl.HasInside && IsWithinOutdoor(res, pl.InsidePos, 35f))
                {
                    float dist = Vector3.Distance(pl.OutsidePos, pl.InsidePos);
                    if (dist >= 10f)
                    {
                        string wn = (pl.RawName ?? "").ToLowerInvariant().Contains("ship") ? "画舫渡口" : "快捷传送";
                        MapMarker wm = new MapMarker();
                        wm.Id = "pwarp_" + i;
                        wm.Kind = MarkerKind.Shortcut;
                        wm.SubKind = "warp";
                        wm.Title = wn;
                        wm.Subtitle = "同场景快速传送（跨距 " + Mathf.RoundToInt(dist) + " 步）";
                        wm.Detail = "触发后直接传至连线另一端，可大幅缩短跑图距离。";
                        wm.WorldPos = pl.OutsidePos;
                        wm.RawPos = pl.OutsidePos;
                        wm.HasDest = true;
                        wm.DestPos = pl.InsidePos;
                        wm.Priority = 1;
                        res.Markers.Add(wm);
                        continue;
                    }
                }

                // 自动结合室内人物/商店优化建筑中文名称，并同步回填室内宝箱/NPC 标签
                string doorName = RefinePortalNameFromInside(res, pl);
                pl.Name = doorName;
                if (pl.HasInside && !string.IsNullOrEmpty(doorName) && doorName != "建筑门户" && doorName != "民宅/内室")
                {
                    for (int k = 0; k < res.Markers.Count; k++)
                    {
                        MapMarker mk = res.Markers[k];
                        if (!mk.IsIndoor) continue;
                        float dx = mk.RawPos.x - pl.InsidePos.x;
                        float dz = mk.RawPos.z - pl.InsidePos.z;
                        if (dx * dx + dz * dz <= 45f * 45f)
                        {
                            string baseT = StripIndoorTag(mk.Title);
                            if (string.Equals(baseT, doorName, StringComparison.Ordinal) ||
                                baseT.IndexOf(doorName, StringComparison.Ordinal) >= 0)
                                mk.Title = baseT;
                            else
                                mk.Title = baseT + "[" + doorName + "]";
                        }
                    }
                }

                MapMarker m = new MapMarker();
                m.Id = "door_" + i;
                m.Kind = MarkerKind.Shortcut;
                m.SubKind = "door";
                m.Title = doorName;
                m.Subtitle = "建筑室内入口";
                m.Detail = BuildDoorDetail(res, pl, doorName);
                m.WorldPos = pl.OutsidePos;
                m.RawPos = pl.OutsidePos;
                m.Priority = 2;
                res.Markers.Add(m);
            }
        }

        static string RefinePortalNameFromInside(SceneScanResult res, PortalLink pl)
        {
            if (!string.IsNullOrEmpty(pl.Name) && pl.Name != "建筑门户" && pl.Name != "民宅/内室")
                return pl.Name;
            if (!pl.HasInside) return pl.Name;

            // 查找落在该室内房间（距 InsidePos < 45u）的关键人物或商铺
            string shopHit = "";
            string questHit = "";
            int insideChests = 0;
            for (int i = 0; i < res.Markers.Count; i++)
            {
                MapMarker mk = res.Markers[i];
                if (!mk.IsIndoor) continue;
                float dx = mk.RawPos.x - pl.InsidePos.x;
                float dz = mk.RawPos.z - pl.InsidePos.z;
                if (dx * dx + dz * dz > 45f * 45f) continue;

                if (mk.Kind == MarkerKind.Chest) insideChests++;
                if (mk.Kind == MarkerKind.QuestNpc)
                {
                    if (mk.Title.IndexOf("香儿", StringComparison.Ordinal) >= 0) return "怡春院";
                    if (mk.Title.IndexOf("史刚", StringComparison.Ordinal) >= 0) return "衙门";
                    if (mk.Title.IndexOf("徐子易", StringComparison.Ordinal) >= 0) return "茶馆";
                    if (mk.Title.IndexOf("江天雄", StringComparison.Ordinal) >= 0 || mk.Title.IndexOf("无因", StringComparison.Ordinal) >= 0) return "江府";
                    if (mk.Title.IndexOf("关长虹", StringComparison.Ordinal) >= 0) return "长虹镖局";
                    if (mk.Title.IndexOf("当铺", StringComparison.Ordinal) >= 0) return "当铺";
                    if (mk.Title.IndexOf("古玩", StringComparison.Ordinal) >= 0) return "古玩店";
                    if (mk.Title.IndexOf("年芙蓉", StringComparison.Ordinal) >= 0) return "芙蓉坊";
                    if (mk.Title.IndexOf("唐冠南", StringComparison.Ordinal) >= 0) return "唐门";
                    if (mk.Title.IndexOf("夏侯", StringComparison.Ordinal) >= 0) return "绝刀门";
                    if (mk.Title.IndexOf("巩光杰", StringComparison.Ordinal) >= 0) return "百草门";
                    if (string.IsNullOrEmpty(questHit)) questHit = StripIndoorTag(mk.Title);
                }
                else if (mk.Kind == MarkerKind.Store && string.IsNullOrEmpty(shopHit))
                {
                    shopHit = StripIndoorTag(mk.Title);
                }
            }
            if (!string.IsNullOrEmpty(shopHit)) return shopHit;
            if (!string.IsNullOrEmpty(questHit)) return questHit + "所在处";
            if (insideChests > 0) return "内室(含宝箱)";
            return pl.Name;
        }

        static string BuildDoorDetail(SceneScanResult res, PortalLink pl, string doorName)
        {
            if (!pl.HasInside) return "点击或走近此门可进入「" + doorName + "」室内。";
            List<string> notes = new List<string>();
            int chests = 0;
            int unopened = 0;
            for (int i = 0; i < res.Markers.Count; i++)
            {
                MapMarker mk = res.Markers[i];
                if (!mk.IsIndoor) continue;
                float dx = mk.RawPos.x - pl.InsidePos.x;
                float dz = mk.RawPos.z - pl.InsidePos.z;
                if (dx * dx + dz * dz > 45f * 45f) continue;
                if (mk.Kind == MarkerKind.Chest)
                {
                    chests++;
                    if (!mk.IsOpened) unopened++;
                }
                else if (mk.Kind == MarkerKind.QuestNpc && notes.Count < 3) notes.Add(StripIndoorTag(mk.Title));
                else if (mk.Kind == MarkerKind.Store && notes.Count < 3) notes.Add(StripIndoorTag(mk.Title));
            }
            string s = "点击此门可进入「" + doorName + "」室内。";
            if (notes.Count > 0) s += "\n内有人物/商铺：" + string.Join("、", notes.ToArray());
            if (chests > 0)
            {
                if (unopened > 0) s += "\n内含宝箱：共 " + chests + " 处（未开 " + unopened + " 处）";
                else s += "\n内含宝箱：共 " + chests + " 处（已全部开启）";
            }
            return s;
        }

        static string StripIndoorTag(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int idx = s.IndexOf('[');
            return idx > 0 ? s.Substring(0, idx).Trim() : s.Trim();
        }

        static bool IsPrimitivePlaceholderName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string n = name.Trim();
            return string.Equals(n, "Cube", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(n, "Sphere", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(n, "Plane", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(n, "Cylinder", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(n, "Capsule", StringComparison.OrdinalIgnoreCase);
        }

        // 原版 PlayerController.ClickToMove 射线仅命中层掩码 11264 (1<<10 | 1<<11 | 1<<13) 且 tag=="Ground" 的地面碰撞体
        internal static bool HasClickableGroundCollider(Vector3 pos)
        {
            try
            {
                RaycastHit[] hits = Physics.RaycastAll(pos + Vector3.up * 2.5f, Vector3.down, 6.0f, 11264);
                if (hits == null) return false;
                for (int i = 0; i < hits.Length; i++)
                {
                    Collider col = hits[i].collider;
                    if (col != null && col.CompareTag("Ground")) return true;
                }
            }
            catch { }
            return false;
        }

        internal static bool ValidateOffMeshLink(OffMeshLink lk, SceneScanResult res,
            out Vector3 startPos, out Vector3 endPos, out string rejectReason)
        {
            startPos = Vector3.zero;
            endPos = Vector3.zero;
            rejectReason = "";

            if (lk == null || !lk.activated || lk.gameObject == null || !lk.gameObject.activeInHierarchy ||
                lk.startTransform == null || lk.endTransform == null)
            {
                rejectReason = "inactive/null";
                return false;
            }

            startPos = lk.startTransform.position;
            endPos = lk.endTransform.position;

            if (res != null && (!IsWithinOutdoor(res, startPos, 25f) || !IsWithinOutdoor(res, endPos, 25f)))
            {
                rejectReason = "outside_bounds";
                return false;
            }

            float dist = Vector3.Distance(startPos, endPos);
            if (dist < 2.5f || dist > 45f)
            {
                rejectReason = "dist_out_of_range";
                return false;
            }

            if (IsPrimitivePlaceholderName(lk.startTransform.name) && IsPrimitivePlaceholderName(lk.endTransform.name))
            {
                rejectReason = "dev_primitive_placeholder";
                return false;
            }

            NavMeshHit hitA, hitB;
            if (!NavMesh.SamplePosition(startPos, out hitA, 2.5f, -1) ||
                !NavMesh.SamplePosition(endPos, out hitB, 2.5f, -1))
            {
                rejectReason = "endpoint_off_navmesh";
                return false;
            }

            NavMeshPath path = new NavMeshPath();
            if (!NavMesh.CalculatePath(hitA.position, hitB.position, -1, path) ||
                path.status != NavMeshPathStatus.PathComplete)
            {
                rejectReason = "navmesh_path_incomplete";
                return false;
            }

            if (!HasClickableGroundCollider(hitB.position) ||
                (lk.biDirectional && !HasClickableGroundCollider(hitA.position)))
            {
                rejectReason = "no_clickable_ground";
                return false;
            }

            startPos = hitA.position;
            endPos = hitB.position;
            return true;
        }

        static void ScanOffMeshLinks(SceneScanResult res)
        {
            if (res.IsWorldMap) return;
            try
            {
                OffMeshLink[] links = UnityEngine.Object.FindObjectsOfType(typeof(OffMeshLink)) as OffMeshLink[];
                if (links == null) return;
                for (int i = 0; i < links.Length; i++)
                {
                    OffMeshLink lk = links[i];
                    Vector3 a, b;
                    string reason;
                    if (!ValidateOffMeshLink(lk, res, out a, out b, out reason)) continue;

                    MapMarker m = new MapMarker();
                    m.Id = "jump_" + i;
                    m.Kind = MarkerKind.Shortcut;
                    m.SubKind = "jump";
                    m.Title = "轻功捷径";
                    m.Subtitle = lk.biDirectional ? "双向轻功跃点" : "单向轻功跃点";
                    m.Detail = "点击对岸落脚地面可运轻功飞跃至连线另一端。";
                    m.WorldPos = a;
                    m.RawPos = a;
                    m.HasDest = true;
                    m.DestPos = b;
                    m.Priority = 2;
                    res.Markers.Add(m);
                }
            }
            catch { }
        }

        // ---------------------------------------------------------------- 4. 小游戏触发点

        static void ScanSmallGames(SceneScanResult res)
        {
            Type st = Util.Find("Heluo.Wulin.UI.SmallGame") ?? Util.Find("SmallGame");
            if (st == null) return;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                UnityEngine.Object[] all = UnityEngine.Object.FindObjectsOfType(st);
                for (int i = 0; i < all.Length; i++)
                {
                    Component c = all[i] as Component;
                    if (c == null || !c.gameObject.activeInHierarchy) continue;
                    string gname = (Ngui.Get(c, "m_strGameName") as string ?? "").Trim();
                    if (string.IsNullOrEmpty(gname)) continue;

                    Vector3 rawPos = c.transform.position;
                    if (rawPos.x * rawPos.x + rawPos.z * rawPos.z < 0.04f) continue;

                    bool indoor; string inLbl;
                    Vector3 disp = MapOutdoorPosition(res, rawPos, out indoor, out inLbl);
                    if (!IsWithinOutdoor(res, disp, 45f)) continue;

                    string dk = gname + "@" + Mathf.RoundToInt(disp.x / 4f) + "," + Mathf.RoundToInt(disp.z / 4f);
                    if (seen.Contains(dk)) continue;
                    seen.Add(dk);

                    bool ready; string toolStatus;
                    MapData.CheckSmallGameTools(gname, out ready, out toolStatus);

                    MapMarker m = new MapMarker();
                    m.Id = "game_" + gname + "_" + i;
                    m.Kind = MarkerKind.SmallGame;
                    m.SubKind = gname;
                    m.Title = SmallGameCn(gname) + (indoor ? ("[" + inLbl + "]") : "");
                    m.Subtitle = toolStatus;
                    m.Detail = SmallGameHint(gname) + "；" + toolStatus + "。";
                    m.WorldPos = disp;
                    m.RawPos = rawPos;
                    m.IsIndoor = indoor;
                    m.ToolReady = ready;
                    m.Priority = 1;
                    res.Markers.Add(m);
                }
            }
            catch (Exception e) { Errors.Record("map.scanSmallGames", e); }
        }

        static string SmallGameCn(string key)
        {
            if (string.Equals(key, "Mining", StringComparison.OrdinalIgnoreCase)) return "挖矿点";
            if (string.Equals(key, "Herbs", StringComparison.OrdinalIgnoreCase)) return "采药点";
            if (string.Equals(key, "Hunt", StringComparison.OrdinalIgnoreCase)) return "打猎点";
            if (string.Equals(key, "Fish", StringComparison.OrdinalIgnoreCase)) return "钓鱼点";
            if (string.Equals(key, "Cooking", StringComparison.OrdinalIgnoreCase)) return "厨艺灶台";
            if (string.Equals(key, "Blacksmith", StringComparison.OrdinalIgnoreCase)) return "打铁炉";
            if (string.Equals(key, "Alchemy", StringComparison.OrdinalIgnoreCase)) return "炼丹炉";
            if (string.Equals(key, "Flower", StringComparison.OrdinalIgnoreCase)) return "花圃";
            return "小游戏(" + key + ")";
        }

        static string SmallGameHint(string key)
        {
            if (string.Equals(key, "Mining", StringComparison.OrdinalIgnoreCase)) return "可产出矿石、鉴定宝箱及眼功经验";
            if (string.Equals(key, "Herbs", StringComparison.OrdinalIgnoreCase)) return "可采集珍稀草药与医术/采药经验";
            if (string.Equals(key, "Hunt", StringComparison.OrdinalIgnoreCase)) return "可获取虎鞭/熊掌/貂皮等关键任务食材与轻功经验";
            if (string.Equals(key, "Fish", StringComparison.OrdinalIgnoreCase)) return "可钓得虹鲤/神鱼等任务鱼与软功经验";
            if (string.Equals(key, "Cooking", StringComparison.OrdinalIgnoreCase)) return "可烹饪菜肴并提升厨艺经验";
            if (string.Equals(key, "Blacksmith", StringComparison.OrdinalIgnoreCase)) return "可锻造兵甲并提升打铁经验";
            if (string.Equals(key, "Alchemy", StringComparison.OrdinalIgnoreCase)) return "可炼制丹药并提升炼丹经验";
            return "生产小游戏触发点";
        }

        // ---------------------------------------------------------------- 5. 宝箱位置

        static void ScanTreasureBoxes(SceneScanResult res)
        {
            Type bt = Util.Find("TreasureBox");
            if (bt == null) return;
            try
            {
                UnityEngine.Object[] all = UnityEngine.Object.FindObjectsOfType(bt);
                for (int i = 0; i < all.Length; i++)
                {
                    Component c = all[i] as Component;
                    if (c == null) continue;
                    string boxId = (Ngui.Get(c, "m_strBoxID") as string ?? "").Trim();
                    object bOpen = Ngui.Get(c, "m_bOpen");
                    bool opened = (bOpen is bool && (bool)bOpen) || MapData.IsChestOpenedInSave(boxId);

                    bool indoor; string inLbl;
                    Vector3 disp = MapOutdoorPosition(res, c.transform.position, out indoor, out inLbl);
                    if (!IsWithinOutdoor(res, disp, 45f)) continue;

                    ChestMeta meta = MapData.GetChestMeta(boxId);
                    string lockDesc = meta != null ? meta.LockDesc : "宝箱";
                    bool isHigh = meta != null && meta.IsHigh;
                    bool warn = meta != null && meta.MoralWarn;
                    string rewards = meta != null ? meta.Rewards : "探索宝箱物资";

                    MapMarker m = new MapMarker();
                    m.Id = "chest_" + (string.IsNullOrEmpty(boxId) ? i.ToString() : boxId);
                    m.Kind = MarkerKind.Chest;
                    m.BoxId = boxId;
                    m.LockDesc = lockDesc;
                    m.Title = (isHigh ? "珍品宝箱" : "宝箱") + (indoor ? ("[" + inLbl + "]") : "");
                    m.Detail = rewards;
                    m.WorldPos = disp;
                    m.RawPos = c.transform.position;
                    m.IsIndoor = indoor;
                    m.IsHighValue = isHigh;
                    m.MoralWarn = warn;
                    m.Priority = isHigh ? 1 : 2;
                    m.LiveComp = c;
                    m.CodexUri = "codex://collect/chest/" + res.SceneName;
                    ApplyChestState(m, opened);
                    res.Markers.Add(m);
                }
            }
            catch (Exception e) { Errors.Record("map.scanChests", e); }
        }

        // ---------------------------------------------------------------- 6. 关键任务人物 & 商店 NPC

        static void SyncIncrementalMapNpcs()
        {
            if (tHeluoMapData == null)
            {
                tHeluoMapData = Util.Find("Heluo.Wulin.MapData");
                if (tHeluoMapData != null) fHeluoGoNpc = Util.FindField(tHeluoMapData, "go_Npc");
            }
            if (tHeluoMapData == null || fHeluoGoNpc == null) return;
            object md = Util.GetSingleton(tHeluoMapData);
            if (md == null) return;
            GameObject goNpc = null;
            try { goNpc = fHeluoGoNpc.GetValue(md) as GameObject; } catch { }
            if (goNpc == null) return;

            Transform root = goNpc.transform;
            int cc = root.childCount;
            if (cc == lastGoNpcChildCount) return;
            lastGoNpcChildCount = cc;

            Type nt = Util.Find("NpcCollider");
            if (nt == null) return;
            for (int i = 0; i < cc; i++)
            {
                Transform ch = root.GetChild(i);
                if (ch == null) continue;
                Component nc = ch.GetComponent(nt);
                if (nc == null) nc = ch.GetComponentInChildren(nt);
                if (nc != null && cachedNpcIds.Add(nc.GetInstanceID()))
                    cachedNpcColliders.Add(nc);
            }
        }

        static void ScanNpcs(SceneScanResult res, HashSet<int> shopIdsSeen)
        {
            cachedNpcColliders.Clear();
            cachedNpcIds.Clear();
            lastGoNpcChildCount = -1;
            Type nt = Util.Find("NpcCollider");
            if (nt == null) return;
            try
            {
                UnityEngine.Object[] all = UnityEngine.Object.FindObjectsOfType(nt);
                for (int i = 0; i < all.Length; i++)
                {
                    Component c = all[i] as Component;
                    if (c == null) continue;
                    if (cachedNpcIds.Add(c.GetInstanceID()))
                        cachedNpcColliders.Add(c);
                }
                SyncIncrementalMapNpcs();
                BuildNpcMarkersFromList(res, cachedNpcColliders, shopIdsSeen);
            }
            catch (Exception e) { Errors.Record("map.scanNpcs", e); }
        }

        static void BuildNpcMarkersFromList(SceneScanResult res, List<Component> npcs, HashSet<int> shopIdsSeen)
        {
            for (int i = 0; i < npcs.Count; i++)
            {
                Component c = npcs[i];
                if (c == null || !c.gameObject.activeInHierarchy) continue;

                string strId = (Ngui.Get(c, "m_strNpcID") as string ?? "").Trim();
                if (string.IsNullOrEmpty(strId)) strId = (c.gameObject.name ?? "").Trim();
                int rawNpcId = 0;
                int.TryParse(strId, out rawNpcId);
                int npcId = MapData.NormalizeNpcId(rawNpcId);
                string npcName = MapData.GetNpcName(rawNpcId);
                if (string.IsNullOrEmpty(npcName)) npcName = CleanFallbackName(c.gameObject.name);

                bool questOpen = false;
                object qObj = Ngui.Get(c, "m_bQuestOpen");
                if (qObj is bool) questOpen = (bool)qObj;

                int storeId = 0;
                int movieEventId = 0;
                int specialTalkCount = 0;
                object mapNode = Ngui.Get(c, "m_MapNpcDataNode");
                if (mapNode != null)
                {
                    object sid = Ngui.Get(mapNode, "m_iStoreID");
                    if (sid is int) storeId = (int)sid;
                    object mid = Ngui.Get(mapNode, "m_iMovieEventID");
                    if (mid is int) movieEventId = (int)mid;
                    IList stl = Ngui.Get(mapNode, "m_SpecialTalkNodeList") as IList;
                    if (stl != null) specialTalkCount = stl.Count;
                }

                bool isShopTag = false;
                try { isShopTag = string.Equals(c.gameObject.tag, "Npc_Shop", StringComparison.OrdinalIgnoreCase); } catch { }

                bool indoor; string inLbl;
                Vector3 disp = MapOutdoorPosition(res, c.transform.position, out indoor, out inLbl);
                if (!IsWithinOutdoor(res, disp, 45f)) continue;

                QuestNpcMeta qMeta = MapData.MatchQuestNpc(res.SceneName, npcId, npcName);
                bool isShop = isShopTag || storeId > 0;

                if (isShop)
                {
                    if (storeId > 0) shopIdsSeen.Add(storeId);
                    StoreMeta sm = storeId > 0 ? MapData.GetStoreMeta(storeId) : null;
                    MapMarker smk = new MapMarker();
                    smk.Id = "shop_npc_" + npcId + "_" + i;
                    smk.Kind = MarkerKind.Store;
                    smk.SubKind = "store";
                    smk.NpcId = npcId;
                    smk.StoreId = storeId;
                    smk.Title = BuildShopTitle(npcName, sm) + (indoor ? ("[" + inLbl + "]") : "");
                    smk.Subtitle = "商铺摊位" + (storeId > 0 ? (" · #" + storeId) : "");
                    smk.Detail = (sm != null && !string.IsNullOrEmpty(sm.FeaturedItems))
                        ? ("精选货品：" + sm.FeaturedItems)
                        : ("与「" + npcName + "」对话可打开商铺交易。");
                    smk.WorldPos = disp;
                    smk.RawPos = c.transform.position;
                    smk.IsIndoor = indoor;
                    smk.Priority = 1;
                    smk.LiveTransform = c.transform;
                    res.Markers.Add(smk);
                }

                bool isKeyQuest = (qMeta != null) || questOpen || movieEventId > 0;
                if (isKeyQuest)
                {
                    MapMarker qmk = new MapMarker();
                    qmk.Id = "qnpc_" + npcId + "_" + i;
                    qmk.Kind = MarkerKind.QuestNpc;
                    qmk.SubKind = (qMeta != null && qMeta.Priority == 1) ? "quest_hi" : "quest";
                    qmk.NpcId = npcId;
                    qmk.Title = npcName + (indoor ? ("[" + inLbl + "]") : "");
                    if (qMeta != null)
                    {
                        qmk.Priority = qMeta.Priority;
                        qmk.DoneFlag = qMeta.DoneFlag;
                        qmk.IsDone = !string.IsNullOrEmpty(qMeta.DoneFlag) && MapData.HasAnyQuestFlag(qMeta.DoneFlag);
                        qmk.Subtitle = (qmk.IsDone ? "已完成 · " : (qMeta.Priority == 1 ? "关键必做 · " : "可选支线 · ")) + qMeta.QuestTitle;
                        qmk.Detail = qMeta.Summary + "\n收益：" + qMeta.Reward;
                        qmk.CodexUri = !string.IsNullOrEmpty(qMeta.CodexUri) ? qMeta.CodexUri : MapData.GetSceneGuideUri(res.SceneName);
                    }
                    else
                    {
                        qmk.Priority = questOpen ? 1 : 2;
                        qmk.Subtitle = questOpen ? "关键 · 当前可接/可交任务" : "可选 · 剧情事件人物";
                        qmk.Detail = "与「" + npcName + "」对话可触发支线剧情或事件" +
                            (specialTalkCount > 0 ? ("（含 " + specialTalkCount + " 段特殊对白）") : "") + "。";
                        qmk.CodexUri = MapData.GetSceneGuideUri(res.SceneName);
                    }
                    // 若同处既有商店又有任务，微偏 1.8u 防完全重合
                    qmk.WorldPos = isShop ? (disp + new Vector3(1.8f, 0f, 1.8f)) : disp;
                    qmk.RawPos = c.transform.position;
                    qmk.IsIndoor = indoor;
                    qmk.LiveTransform = c.transform;
                    res.Markers.Add(qmk);
                }
                else if (!isShop)
                {
                    MapMarker nmk = new MapMarker();
                    nmk.Id = "npc_" + npcId + "_" + i;
                    nmk.Kind = MarkerKind.NormalNpc;
                    nmk.SubKind = "npc_normal";
                    nmk.NpcId = npcId;
                    nmk.Title = npcName + (indoor ? ("[" + inLbl + "]") : "");
                    nmk.Subtitle = specialTalkCount > 0 ? "城中人物（有传闻/对话）" : "城中人物";
                    nmk.Detail = "可与其攀谈打听江湖传闻或城中近况。";
                    nmk.WorldPos = disp;
                    nmk.RawPos = c.transform.position;
                    nmk.IsIndoor = indoor;
                    nmk.Priority = 3;
                    nmk.LiveTransform = c.transform;
                    res.Markers.Add(nmk);
                }
            }
        }

        public static SceneScanResult RefreshDynamicMarkersOnly()
        {
            if (Current == null) return ScanCurrentScene();
            try
            {
                SyncIncrementalMapNpcs();
                for (int i = Current.Markers.Count - 1; i >= 0; i--)
                {
                    MarkerKind k = Current.Markers[i].Kind;
                    if (k == MarkerKind.QuestNpc || k == MarkerKind.NormalNpc || k == MarkerKind.Store)
                        Current.Markers.RemoveAt(i);
                }
                HashSet<int> shopIdsSeen = new HashSet<int>();
                BuildNpcMarkersFromList(Current, cachedNpcColliders, shopIdsSeen);
                BuildStandaloneStoreMarkersFromList(Current, cachedStandaloneStores, shopIdsSeen);
                RefreshChestsNow();
                RefreshDoorDetails(Current);
                UpdatePlayerPose(Current);
                Current.Recount();
                nextDynamicRefresh = Time.realtimeSinceStartup + 0.25f;
            }
            catch (Exception e) { Errors.Record("map.refreshDynamic", e); }
            return Current;
        }

        public static int ComputeNpcSignature()
        {
            int activeCount = 0, readyNodeCount = 0, questOpenCount = 0, storeCount = 0;
            try
            {
                if (Current != null)
                {
                    SyncIncrementalMapNpcs();
                    for (int i = 0; i < cachedNpcColliders.Count; i++)
                    {
                        Component c = cachedNpcColliders[i];
                        if (c == null || !c.gameObject.activeInHierarchy) continue;
                        activeCount++;
                        object qObj = Ngui.Get(c, "m_bQuestOpen");
                        if (qObj is bool && (bool)qObj) questOpenCount++;
                        object mapNode = Ngui.Get(c, "m_MapNpcDataNode");
                        bool hasShop = false;
                        if (mapNode != null)
                        {
                            readyNodeCount++;
                            object sid = Ngui.Get(mapNode, "m_iStoreID");
                            if (sid is int && (int)sid > 0) hasShop = true;
                        }
                        if (!hasShop)
                        {
                            try { hasShop = string.Equals(c.gameObject.tag, "Npc_Shop", StringComparison.OrdinalIgnoreCase); } catch { }
                        }
                        if (hasShop) storeCount++;
                    }
                }
                else
                {
                    Type nt = Util.Find("NpcCollider");
                    if (nt != null)
                    {
                        UnityEngine.Object[] all = UnityEngine.Object.FindObjectsOfType(nt);
                        for (int i = 0; i < all.Length; i++)
                        {
                            Component c = all[i] as Component;
                            if (c == null || !c.gameObject.activeInHierarchy) continue;
                            activeCount++;
                            object qObj = Ngui.Get(c, "m_bQuestOpen");
                            if (qObj is bool && (bool)qObj) questOpenCount++;
                            object mapNode = Ngui.Get(c, "m_MapNpcDataNode");
                            bool hasShop = false;
                            if (mapNode != null)
                            {
                                readyNodeCount++;
                                object sid = Ngui.Get(mapNode, "m_iStoreID");
                                if (sid is int && (int)sid > 0) hasShop = true;
                            }
                            if (!hasShop)
                            {
                                try { hasShop = string.Equals(c.gameObject.tag, "Npc_Shop", StringComparison.OrdinalIgnoreCase); } catch { }
                            }
                            if (hasShop) storeCount++;
                        }
                    }
                }
            }
            catch { }
            int fre = MapData.GetMapPhaseFre();
            int ev = MapData.GetEventCount();
            unchecked
            {
                int h = 17;
                h = h * 31 + activeCount;
                h = h * 31 + readyNodeCount;
                h = h * 31 + questOpenCount;
                h = h * 31 + storeCount;
                h = h * 31 + fre;
                h = h * 31 + ev;
                return h;
            }
        }

        static void ScanStandaloneStores(SceneScanResult res, HashSet<int> shopIdsSeen)
        {
            cachedStandaloneStores.Clear();
            Type st = Util.Find("Heluo.Wulin.UI.Store") ?? Util.Find("Store");
            if (st == null) return;
            try
            {
                UnityEngine.Object[] all = UnityEngine.Object.FindObjectsOfType(st);
                for (int i = 0; i < all.Length; i++)
                {
                    Component c = all[i] as Component;
                    if (c != null) cachedStandaloneStores.Add(c);
                }
                BuildStandaloneStoreMarkersFromList(res, cachedStandaloneStores, shopIdsSeen);
            }
            catch (Exception e) { Errors.Record("map.scanStores", e); }
        }

        static void BuildStandaloneStoreMarkersFromList(SceneScanResult res, List<Component> stores, HashSet<int> shopIdsSeen)
        {
            for (int i = 0; i < stores.Count; i++)
            {
                Component c = stores[i];
                if (c == null || !c.gameObject.activeInHierarchy) continue;
                object sidObj = Ngui.Get(c, "m_iStoreID");
                int storeId = sidObj is int ? (int)sidObj : 0;
                if (storeId > 0 && shopIdsSeen.Contains(storeId)) continue;
                if (storeId > 0) shopIdsSeen.Add(storeId);

                Vector3 rawPos = c.transform.position;
                if (rawPos.x * rawPos.x + rawPos.z * rawPos.z < 0.04f) continue;

                bool indoor; string inLbl;
                Vector3 disp = MapOutdoorPosition(res, rawPos, out indoor, out inLbl);
                if (!IsWithinOutdoor(res, disp, 45f)) continue;

                StoreMeta sm = storeId > 0 ? MapData.GetStoreMeta(storeId) : null;
                string sTitle = BuildShopTitle("", sm);
                MapMarker m = new MapMarker();
                m.Id = "store_" + storeId + "_" + i;
                m.Kind = MarkerKind.Store;
                m.SubKind = "store";
                m.StoreId = storeId;
                m.Title = sTitle + (indoor ? ("[" + inLbl + "]") : "");
                m.Subtitle = "商铺" + (storeId > 0 ? (" · #" + storeId) : "");
                m.Detail = (sm != null && !string.IsNullOrEmpty(sm.FeaturedItems))
                    ? ("精选货品：" + sm.FeaturedItems)
                    : "点击摊位/招牌可开启交易。";
                m.WorldPos = disp;
                m.RawPos = rawPos;
                m.IsIndoor = indoor;
                m.Priority = 1;
                res.Markers.Add(m);
            }
        }

        static string BuildShopTitle(string npcName, StoreMeta sm)
        {
            string n = (npcName ?? "").Trim();
            if (n.Length > 0)
            {
                if (n == "当铺老板") return "当铺";
                if (n == "古玩老板" || n == "古玩店老板" || n == "金老板") return "古玩店";
                if (n == "药店老板" || n == "药铺老板") return "药铺";
                if (n == "肉店老板" || n == "肉铺老板" || n == "老王") return "肉铺";
                if (n == "鱼店老板" || n == "许媛") return "鱼铺";
                if (n == "伞店老板") return "伞铺";
                if (n == "菜店老板" || n == "卖菜大婶") return "菜摊";
                if (n == "布店老板") return "布店";
                if (n == "茶博士") return "茶馆";
                if (n == "酒店老板" || n == "刁玉娘" || n == "皮掌柜") return "酒馆";
                if (n == "客栈老板" || n == "客栈掌柜") return "客栈";
                if (n == "铁匠老板" || n == "徐铁匠") return "铁匠铺";
                if (n == "杂货老板") return "杂货铺";
                if (n == "老板娘") return "香烛店";
                if (n == "蜜饯老板") return "蜜饯铺";
                if (n == "面摊老板") return "面摊";
                if (n == "豆浆小白") return "小白豆浆摊";
                if (n == "药膳老板") return "药膳铺";
                if (n == "李郎中") return "郎中草堂";
                if (n == "黑市商人") return "黑市商人";
                if (n == "店小二") return "酒馆伙计";
                if (n == "猎人") return "猎户摊位";
                if (n == "阿维") return "兵甲铺";
                return n + "铺";
            }
            if (sm != null && !string.IsNullOrEmpty(sm.Label))
            {
                string lb = sm.Label.Replace("大地图商店(", "").Replace("0/", "").Replace(")", "").Trim();
                if (!string.IsNullOrEmpty(lb) && !lb.StartsWith("商店#", StringComparison.Ordinal))
                    return lb;
            }
            return "商铺";
        }

        static string CleanFallbackName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "江湖人士";
            string s = raw.Replace("(Clone)", "").Trim();
            return s.Length > 0 ? s : "江湖人士";
        }

        // ---------------------------------------------------------------- 7. 地点名称（WordName_M00* + landmarks.tsv）

        static void ScanLandmarks(SceneScanResult res)
        {
            HashSet<string> addedNames = new HashSet<string>(StringComparer.Ordinal);

            // A. 精选校准地标表 landmarks.tsv
            List<LandmarkMeta> lms = MapData.GetLandmarks(res.SceneName);
            for (int i = 0; i < lms.Count; i++)
            {
                LandmarkMeta lm = lms[i];
                if (addedNames.Contains(lm.Name)) continue;
                addedNames.Add(lm.Name);

                MapMarker m = new MapMarker();
                m.Id = "lm_" + i;
                m.Kind = MarkerKind.Landmark;
                m.SubKind = lm.Tier <= 1 ? "lm_major" : "lm_sub";
                m.Title = lm.Name;
                m.Subtitle = lm.Tier <= 1 ? "主要区域地标" : "城中建筑/景点";
                m.Detail = string.IsNullOrEmpty(lm.Hint) ? ("位于「" + res.MapTitle + "」的标志性地标。") : lm.Hint;
                m.WorldPos = new Vector3(lm.X, res.PlayerPos.y, lm.Z);
                m.RawPos = m.WorldPos;
                m.Tier = lm.Tier;
                m.Priority = lm.Tier <= 1 ? 1 : 2;
                res.Markers.Add(m);
            }

            // B. 大地图 M0000 原生 WordName_M00* 地标节点
            if (res.IsWorldMap)
            {
                try
                {
                    GameObject[] allGos = UnityEngine.Object.FindObjectsOfType(typeof(GameObject)) as GameObject[];
                    if (allGos != null)
                    {
                        for (int i = 0; i < allGos.Length; i++)
                        {
                            string n = allGos[i].name;
                            if (string.IsNullOrEmpty(n) || !n.StartsWith("WordName_M00", StringComparison.OrdinalIgnoreCase))
                                continue;
                            string code = n.Substring(9); // "M0001"
                            if (code.Length > 5) code = code.Substring(0, 5);
                            string label = MapData.GetMapName(code);
                            if (string.IsNullOrEmpty(label) || addedNames.Contains(label)) continue;
                            addedNames.Add(label);

                            Vector3 pos = allGos[i].transform.position;
                            MapMarker m = new MapMarker();
                            m.Id = "wm_" + code;
                            m.Kind = MarkerKind.Landmark;
                            m.SubKind = "lm_major";
                            m.Title = label;
                            m.Subtitle = "江湖重镇 / 门派 (" + code + ")";
                            SceneMeta sm = MapData.GetSceneMeta(code);
                            m.Detail = sm != null && sm.ChestCount > 0
                                ? ("内含 " + sm.ChestCount + " 处宝箱，前往此处即可入内探索。")
                                : ("大地图场景地标，走近入口可进入「" + label + "」。");
                            m.WorldPos = pos;
                            m.RawPos = pos;
                            m.TargetScene = code;
                            m.Tier = 1;
                            m.Priority = 1;
                            if (sm != null && !string.IsNullOrEmpty(sm.GuideUri)) m.CodexUri = sm.GuideUri;
                            res.Markers.Add(m);
                        }
                    }
                }
                catch (Exception e) { Errors.Record("map.scanWorldNames", e); }
            }
        }
    }
}
