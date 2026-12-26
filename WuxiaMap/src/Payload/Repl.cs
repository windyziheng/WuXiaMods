// Repl.cs - 《江湖舆图》(WuxiaMap) REPL 调试与自动化验收命令集。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace WuxiaMap
{
    public static class Repl
    {
        public static string Execute(string line)
        {
            return ReplCore.Execute(line);
        }

        public static string ModHelp()
        {
            return string.Join("\n", new string[] {
                "map status                    - 查看当前场景地图状态、包围盒、标注计数与内存",
                "map scan [kind]               - 立即重扫并打印场景 6 大类标点与世界坐标（支持按类别筛选）",
                "map capture [path]            - 立即重烘焙底图，可选导出 PNG 到指定路径",
                "map open / close              - 开关 M 键完整地图",
                "map mini <0|1>                - 显隐常驻迷你小地图",
                "map zoom <float>              - 调整完整地图（或小地图）缩放倍率",
                "map focus <idx|name>          - 完整地图居中高亮并锁定指定标点卡片",
                "map filter <kind> <0|1>       - 切换完整地图某类别显隐（quest/landmark/store/game/chest/shortcut/npc）",
                "map orient <screen|north>     - 切换地图朝向并重烘焙",
                "map nav <x> <z>               - 测试原生 NavMeshAgent 自动寻路至目标坐标",
                "map goto <scene> [x y z]      - 非破坏性切入指定场景验收（自动设置安全出生坐标）",
                "map offmesh                   - 诊断当前场景全部 OffMeshLink（起终点坐标/NavMesh连通/地面可点击/过滤原因）",
                "map selftest                  - 端到端全自动自检（数据/底图/投影精度/6类扫描/UI零错）"
            });
        }

        public static string ModCommand(string[] p)
        {
            if (p.Length == 0) return null;
            if (!string.Equals(p[0], "map", StringComparison.OrdinalIgnoreCase)) return null;
            if (p.Length < 2) return Status();

            string sub = p[1].ToLowerInvariant();
            switch (sub)
            {
                case "status": return Status();
                case "scan": return ScanDump(p.Length > 2 ? p[2] : "");
                case "capture": return CaptureCmd(p.Length > 2 ? p[2] : "");
                case "open":
                    FullMapUI.Open();
                    return "fullmap open=" + FullMapUI.IsOpen + " scene=" + (SceneScanner.Current != null ? SceneScanner.Current.SceneName : "");
                case "close":
                    FullMapUI.Close();
                    return "fullmap closed";
                case "mini":
                    if (p.Length < 3) return "usage: map mini <0|1>";
                    Config.SetKey("show_minimap", (p[2] == "1" || p[2].ToLowerInvariant() == "true") ? "1" : "0");
                    MinimapHUD.Tick();
                    return "show_minimap=" + (Config.ShowMinimap ? "1" : "0") + " visible=" + MinimapHUD.IsVisible;
                case "zoom":
                    if (p.Length < 3) return "usage: map zoom <float>";
                    float z;
                    if (!float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out z)) return "invalid float";
                    if (FullMapUI.IsOpen) { FullMapUI.SetZoom(z, false); return "fullmap zoom=" + FullMapUI.CurrentZoom.ToString("F2", CultureInfo.InvariantCulture); }
                    Config.SaveMinimapZoom(z);
                    return "minimap zoom=" + Config.MinimapZoom.ToString("F2", CultureInfo.InvariantCulture);
                case "focus":
                    if (p.Length < 3) return "usage: map focus <idx|name>";
                    if (!FullMapUI.IsOpen) FullMapUI.Open();
                    bool foc = FullMapUI.FocusMarkerByQuery(p[2]);
                    return "focus(" + p[2] + ")=" + foc + " id=" + FullMapUI.FocusedMarkerId;
                case "filter":
                    if (p.Length < 4) return "usage: map filter <quest|landmark|store|game|chest|shortcut|npc> <0|1>";
                    return FilterCmd(p[2], p[3]);
                case "orient":
                    if (p.Length < 3) return "usage: map orient <screen|north>";
                    bool sc = !string.Equals(p[2], "north", StringComparison.OrdinalIgnoreCase);
                    Config.SetKey("map_orient", sc ? "跟随屏幕视角" : "上北下南");
                    FullMapUI.OnConfigChanged(true);
                    return "orient=" + (Config.OrientScreen ? "screen" : "north") + " yaw=" + MapCapture.MapYawDeg.ToString("F1", CultureInfo.InvariantCulture);
                case "nav":
                    if (p.Length < 4) return "usage: map nav <x> <z>";
                    float nx, nz;
                    if (!float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out nx) ||
                        !float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out nz))
                        return "invalid coords";
                    float ny = SceneScanner.Current != null ? SceneScanner.Current.PlayerPos.y : 0f;
                    string nmsg;
                    bool nok = MapData.StartAutoWalk(new Vector3(nx, ny, nz), out nmsg);
                    return "nav ok=" + nok + " msg=" + nmsg;
                case "goto":
                    return GotoCmd(p);
                case "reloaddata":
                    MapData.ReloadTables();
                    MapDriver.ForceRescanAndCapture();
                    if (FullMapUI.IsOpen) FullMapUI.OnConfigChanged(false);
                    return "reloaded tables: landmarks=" + MapData.LandmarkMetaCount + " quests=" + MapData.QuestNpcMetaCount;
                case "offmesh":
                    return OffMeshDiag();
                case "selftest":
                    return SelfTest();
                default:
                    return "unknown map subcommand: " + sub;
            }
        }

        static string Status()
        {
            SceneScanResult s = SceneScanner.Current;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("WuxiaMap " + Config.Summary());
            sb.AppendLine("tables: scenes=" + MapData.SceneCount + " chests=" + MapData.ChestMetaCount +
                          " stores=" + MapData.StoreMetaCount + " quests=" + MapData.QuestNpcMetaCount +
                          " landmarks=" + MapData.LandmarkMetaCount);
            string blk = MapData.BlockedReason();
            sb.AppendLine("ui: minimap=" + MinimapHUD.IsVisible + " fullmap=" + FullMapUI.IsOpen +
                          " codexAvail=" + MapData.IsCodexAvailable() +
                          " blocked=" + (string.IsNullOrEmpty(blk) ? "none" : blk));
            if (s != null)
            {
                sb.AppendLine("scene: " + s.SceneName + " (" + s.MapTitle + ") inside=" + s.PlayerInside +
                              " player=(" + s.PlayerPos.x.ToString("F1") + "," + s.PlayerPos.y.ToString("F1") + "," + s.PlayerPos.z.ToString("F1") + ")" +
                              " yaw=" + s.PlayerYawDeg.ToString("F1"));
                sb.AppendLine("bounds: [" + s.BoundsMin.x.ToString("F1") + "," + s.BoundsMin.z.ToString("F1") +
                              "]..[" + s.BoundsMax.x.ToString("F1") + "," + s.BoundsMax.z.ToString("F1") +
                              "] portals=" + s.Portals.Count);
                sb.AppendLine("markers: total=" + s.Markers.Count +
                              " Q=" + s.CountQuest + " L=" + s.CountLandmark + " S=" + s.CountStore +
                              " G=" + s.CountSmallGame + " C=" + s.CountChestOpened + "/" + s.CountChestTotal +
                              " P=" + s.CountShortcut + " N=" + s.CountNormalNpc);
            }
            else
            {
                sb.AppendLine("scene: (not scanned / non-exploration scene: " + Application.loadedLevelName + ")");
            }
            sb.AppendLine("capture: valid=" + MapCapture.HasValidMap + " res=" + MapCapture.Resolution +
                          " span=" + (MapCapture.HalfSpan * 2f).ToString("F1") +
                          " yaw=" + MapCapture.MapYawDeg.ToString("F1") +
                          " ms=" + MapCapture.LastCaptureMs.ToString("F1") + " " + MemProbe.Summary());
            return sb.ToString().TrimEnd();
        }

        static string ScanDump(string kindFilter)
        {
            SceneScanResult s = SceneScanner.ScanCurrentScene();
            if (s == null) return "scan returned null";
            MapCapture.CaptureCurrentScene(s);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("SCAN " + s.SceneName + " (" + s.MapTitle + ") bounds=[" +
                s.BoundsMin.x.ToString("F1") + "," + s.BoundsMin.z.ToString("F1") + "]..[" +
                s.BoundsMax.x.ToString("F1") + "," + s.BoundsMax.z.ToString("F1") + "] " +
                "Q=" + s.CountQuest + " L=" + s.CountLandmark + " S=" + s.CountStore +
                " G=" + s.CountSmallGame + " C=" + s.CountChestOpened + "/" + s.CountChestTotal +
                " P=" + s.CountShortcut + " N=" + s.CountNormalNpc);

            string kf = (kindFilter ?? "").Trim().ToLowerInvariant();
            int shown = 0;
            for (int i = 0; i < s.Markers.Count; i++)
            {
                MapMarker m = s.Markers[i];
                if (kf.Length > 0 && m.Kind.ToString().ToLowerInvariant().IndexOf(kf) < 0 &&
                    m.SubKind.ToLowerInvariant().IndexOf(kf) < 0)
                    continue;
                if (kf.Length == 0 && m.Kind == MarkerKind.NormalNpc) continue;

                sb.Append("  [").Append(i).Append("] ").Append(m.Kind).Append("/").Append(m.SubKind)
                  .Append(" \"").Append(m.Title).Append("\" (")
                  .Append(m.WorldPos.x.ToString("F1", CultureInfo.InvariantCulture)).Append(", ")
                  .Append(m.WorldPos.z.ToString("F1", CultureInfo.InvariantCulture)).Append(")");
                if (m.HasDest)
                {
                    sb.Append(" -> (")
                      .Append(m.DestPos.x.ToString("F1", CultureInfo.InvariantCulture)).Append(", ")
                      .Append(m.DestPos.z.ToString("F1", CultureInfo.InvariantCulture)).Append(")");
                }
                if (m.IsIndoor) sb.Append(" [INDOOR]");
                if (m.Kind == MarkerKind.Chest) sb.Append(m.IsOpened ? " [OPEN]" : " [CLOSED]").Append(" id=").Append(m.BoxId);
                if (m.StoreId > 0) sb.Append(" store=").Append(m.StoreId);
                if (!string.IsNullOrEmpty(m.TargetScene)) sb.Append(" ->").Append(m.TargetScene);
                sb.AppendLine();
                shown++;
                if (shown >= 120) { sb.AppendLine("  ... (truncated at 120)"); break; }
            }
            return sb.ToString().TrimEnd();
        }

        static string OffMeshDiag()
        {
            OffMeshLink[] links = UnityEngine.Object.FindObjectsOfType(typeof(OffMeshLink)) as OffMeshLink[];
            if (links == null || links.Length == 0)
                return "OffMeshLinks in " + (Application.loadedLevelName ?? "") + ": 0";

            SceneScanResult cur = SceneScanner.Current;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("OffMeshLinks in " + (Application.loadedLevelName ?? "") + ": " + links.Length);
            for (int i = 0; i < links.Length; i++)
            {
                OffMeshLink lk = links[i];
                if (lk == null) { sb.AppendLine("  [" + i + "] null"); continue; }
                string goName = lk.gameObject != null ? lk.gameObject.name : "(null)";
                string sName = lk.startTransform != null ? lk.startTransform.name : "(null)";
                string eName = lk.endTransform != null ? lk.endTransform.name : "(null)";
                Vector3 a = lk.startTransform != null ? lk.startTransform.position : Vector3.zero;
                Vector3 b = lk.endTransform != null ? lk.endTransform.position : Vector3.zero;

                NavMeshHit hitA = new NavMeshHit(), hitB = new NavMeshHit();
                bool sampA = lk.startTransform != null && NavMesh.SamplePosition(a, out hitA, 2.5f, -1);
                bool sampB = lk.endTransform != null && NavMesh.SamplePosition(b, out hitB, 2.5f, -1);
                string pathStatus = "n/a";
                if (sampA && sampB)
                {
                    NavMeshPath path = new NavMeshPath();
                    bool calcOk = NavMesh.CalculatePath(hitA.position, hitB.position, -1, path);
                    pathStatus = calcOk + "/" + path.status;
                }
                bool gA = lk.startTransform != null && SceneScanner.HasClickableGroundCollider(sampA ? hitA.position : a);
                bool gB = lk.endTransform != null && SceneScanner.HasClickableGroundCollider(sampB ? hitB.position : b);

                Vector3 va, vb;
                string reason;
                bool valid = SceneScanner.ValidateOffMeshLink(lk, cur, out va, out vb, out reason);

                sb.AppendLine("  [" + i + "] go=" + goName +
                              " start=" + sName + a.ToString("F1") +
                              " end=" + eName + b.ToString("F1") +
                              " act=" + lk.activated +
                              " bi=" + lk.biDirectional +
                              " autoUpd=" + lk.autoUpdatePositions +
                              " sample=(" + sampA + "," + sampB + ")" +
                              " path=" + pathStatus +
                              " ground=(" + gA + "," + gB + ")" +
                              " valid=" + valid + (valid ? "" : " reject=" + reason));
            }
            return sb.ToString().TrimEnd();
        }

        static string CaptureCmd(string outPath)
        {
            SceneScanResult s = SceneScanner.Current ?? SceneScanner.ScanCurrentScene();
            if (s == null) return "no scene";
            bool ok = MapCapture.CaptureCurrentScene(s);
            if (!ok) return "capture failed";
            if (!string.IsNullOrEmpty(outPath))
            {
                bool saved = MapCapture.ExportPng(outPath);
                return "captured " + MapCapture.Resolution + "x" + MapCapture.Resolution +
                       " ms=" + MapCapture.LastCaptureMs.ToString("F1") + " saved=" + saved + " -> " + outPath;
            }
            return "captured " + MapCapture.Resolution + "x" + MapCapture.Resolution +
                   " ms=" + MapCapture.LastCaptureMs.ToString("F1");
        }

        static string FilterCmd(string kindStr, string valStr)
        {
            bool on = valStr == "1" || string.Equals(valStr, "true", StringComparison.OrdinalIgnoreCase);
            string k = kindStr.ToLowerInvariant();
            MarkerKind mk;
            if (k.StartsWith("q")) mk = MarkerKind.QuestNpc;
            else if (k.StartsWith("l")) mk = MarkerKind.Landmark;
            else if (k.StartsWith("st")) mk = MarkerKind.Store;
            else if (k.StartsWith("g") || k.StartsWith("sm")) mk = MarkerKind.SmallGame;
            else if (k.StartsWith("c")) mk = MarkerKind.Chest;
            else if (k.StartsWith("sh") || k.StartsWith("p")) mk = MarkerKind.Shortcut;
            else mk = MarkerKind.NormalNpc;
            FullMapUI.SetFilter(mk, on);
            return "filter " + mk + "=" + on;
        }

        static string GotoCmd(string[] p)
        {
            if (p.Length < 3) return "usage: map goto <M0005|M0001|M0013|M0019|M0000|M0031> [x y z]";
            string sc = p[2].Trim();
            Vector3 pos = Vector3.zero;
            bool hasPos = false;
            if (p.Length >= 6)
            {
                float x, y, z;
                if (float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out x) &&
                    float.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out y) &&
                    float.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out z))
                {
                    pos = new Vector3(x, y, z);
                    hasPos = true;
                }
            }
            else
            {
                // 内置 GoToMapData.txt 安全出生坐标（仅测试切场用）
                if (sc == "M0005") { pos = new Vector3(40f, 3f, 97f); hasPos = true; }
                else if (sc == "M0001") { pos = new Vector3(263.23f, 34.2f, 108.62f); hasPos = true; }
                else if (sc == "M0013") { pos = new Vector3(109.66f, 7.93f, 71.16f); hasPos = true; }
                else if (sc == "M0019") { pos = new Vector3(81.5f, 120.47f, 149.28f); hasPos = true; }
                else if (sc == "M0031") { pos = new Vector3(46f, 50f, 11f); hasPos = true; }
                else if (sc == "M0000") { pos = new Vector3(0f, 0f, 0f); hasPos = false; }
            }
            bool ok = MapData.GoToSceneForTest(sc, pos, hasPos);
            return "goto " + sc + " pos=" + pos + " ok=" + ok;
        }

        static string SelfTest()
        {
            List<string> checks = new List<string>();
            int pass = 0, fail = 0;

            Action<string, bool, string> chk = delegate(string name, bool ok, string info)
            {
                if (ok) pass++; else fail++;
                checks.Add((ok ? "PASS" : "FAIL") + " " + name + ": " + info);
            };

            MapData.EnsureLoaded();
            chk("datapack.scenes", MapData.SceneCount >= 30, "count=" + MapData.SceneCount);
            chk("datapack.chests", MapData.ChestMetaCount >= 100, "count=" + MapData.ChestMetaCount);
            chk("datapack.stores", MapData.StoreMetaCount >= 50, "count=" + MapData.StoreMetaCount);
            chk("datapack.quests", MapData.QuestNpcMetaCount >= 55, "count=" + MapData.QuestNpcMetaCount);
            QuestNpcMeta qM0003 = MapData.MatchQuestNpc("M0003", 100135, "徐子骐");
            QuestNpcMeta qM0025 = MapData.MatchQuestNpc("M0025", 310006, "采茶大婶");
            QuestNpcMeta qM0028 = MapData.MatchQuestNpc("M0028", 100100, "李浩");
            string uri25 = MapData.GetSceneGuideUri("M0025");
            string uri03 = MapData.GetSceneGuideUri("M0003");
            chk("datapack.subscenes", qM0003 != null && qM0025 != null && qM0028 != null &&
                uri25.IndexOf("filter=M0025", StringComparison.Ordinal) >= 0 &&
                uri03.IndexOf("filter=M0003", StringComparison.Ordinal) >= 0,
                "m03=" + (qM0003 != null) + " m25=" + (qM0025 != null) + " m28=" + (qM0028 != null));
            bool okAuditFix =
                MapData.MatchQuestNpc("M0005", 100294, "卖面小子") != null &&
                MapData.MatchQuestNpc("M0001", 100246, "华山门人") != null &&
                MapData.MatchQuestNpc("M0013", 100298, "无颠") != null &&
                MapData.MatchQuestNpc("M0025", 310002, "阿都") != null &&
                MapData.MatchQuestNpc("M0019", 360107, "饕客") != null &&
                MapData.MatchQuestNpc("M0010", 910004, "佬二") != null &&
                MapData.MatchQuestNpc("M0031", 360032, "小猴子") != null;
            bool okAuditClean =
                MapData.MatchQuestNpc("M0005", 100292, "卖面小子") == null &&
                MapData.MatchQuestNpc("M0001", 100048, "无戒") == null &&
                MapData.MatchQuestNpc("M0013", 100201, "李微之") == null &&
                MapData.MatchQuestNpc("M0025", 300001, "老杜") == null &&
                MapData.MatchQuestNpc("M0019", 100085, "夏侯非") == null;
            chk("datapack.audit", okAuditFix && okAuditClean, "fix=" + okAuditFix + " clean=" + okAuditClean);

            string curScene = Application.loadedLevelName ?? "";
            bool isExp = MapData.IsExplorationScene(curScene);
            chk("scene.exploration", isExp, "scene=" + curScene);

            if (isExp)
            {
                SceneScanResult s = SceneScanner.ScanCurrentScene();
                chk("scan.ok", s != null && s.Markers.Count > 0, "markers=" + (s != null ? s.Markers.Count : 0));

                bool capOk = MapCapture.CaptureCurrentScene(s);
                chk("capture.ok", capOk && MapCapture.HasValidMap,
                    "res=" + MapCapture.Resolution + " ms=" + MapCapture.LastCaptureMs.ToString("F1"));

                // 1:1 坐标双向往返误差检查（必须 < 0.01u）
                Vector3 probe = s.PlayerDisplayPos + new Vector3(17.5f, 0f, -23.2f);
                Vector2 uv = MapCapture.WorldToUv(probe);
                Vector3 back = MapCapture.UvToWorld(uv.x, uv.y);
                float err = Vector2.Distance(new Vector2(probe.x, probe.z), new Vector2(back.x, back.z));
                chk("proj.roundtrip", err < 0.01f, "err=" + err.ToString("F5"));

                // FullMap 开/缩/聚焦/关 零报错冒烟
                bool wasOpen = FullMapUI.IsOpen;
                FullMapUI.Open();
                bool openOk = FullMapUI.IsOpen;
                FullMapUI.SetZoom(2.1f, false);
                bool zoomOk = Mathf.Abs(FullMapUI.CurrentZoom - 2.1f) < 0.05f;
                bool focusOk = s.Markers.Count == 0 || FullMapUI.FocusMarker(s.Markers[0]);
                if (!wasOpen) FullMapUI.Close();
                chk("ui.lifecycle", openOk && zoomOk && focusOk,
                    "open=" + openOk + " zoom=" + zoomOk + " focus=" + focusOk);
            }

            return "SELFTEST pass=" + pass + " fail=" + fail + "\n" + string.Join("\n", checks.ToArray());
        }
    }
}
