// MapCapture.cs - 一次性正交航拍底图烘焙器、1:1 世界↔UV 精确坐标映射与 NavMesh 可行走路网叠加。
//
// 性能与 32 位内存设计：
//   * 仅在切图完成时执行 1 帧正交渲染（~15~35ms），完毕立即销毁临时 Camera 与 RenderTexture；
//   * 之后小地图与完整地图共享同一张 Texture2D，零持续 3D 渲染开销；
//   * 切场景或 F9 停用时立即 Destroy 释放贴图内存（MemProbe 紧张时自动降采样至 768）。
using System;
using System.IO;
using UnityEngine;
using WuxiaMod;

namespace WuxiaMap
{
    public static class MapCapture
    {
        public static Texture2D MapTexture { get; private set; }
        public static string CapturedScene { get; private set; }
        public static int Resolution { get; private set; }
        public static double LastCaptureMs { get; private set; }

        public static Vector3 Center { get; private set; }
        public static float HalfSpan { get; private set; }
        public static float MapYawDeg { get; private set; }
        public static Vector3 BasisRight { get; private set; }
        public static Vector3 BasisUp { get; private set; }

        public static bool HasValidMap { get { return MapTexture != null && HalfSpan > 1f; } }

        // 全局导航目标点（小地图与完整地图共用，切场景自动清空）
        public static bool HasWaypoint;
        public static Vector3 WaypointWorld;
        public static string WaypointLabel = "";

        public static void ClearWaypoint()
        {
            HasWaypoint = false;
            WaypointLabel = "";
        }

        public static void SetWaypoint(Vector3 worldPos, string label)
        {
            HasWaypoint = true;
            WaypointWorld = worldPos;
            WaypointLabel = label ?? "";
        }

        public static void Release()
        {
            if (MapTexture != null)
            {
                UnityEngine.Object.Destroy(MapTexture);
                MapTexture = null;
            }
            CapturedScene = "";
            HalfSpan = 0f;
            ClearWaypoint();
        }

        static System.Reflection.MethodInfo miPerfCaptureBypass;
        static bool perfBypassChecked;

        static void SetPerfCaptureBypass(bool bypass)
        {
            try
            {
                if (!perfBypassChecked)
                {
                    perfBypassChecked = true;
                    Type sc = Util.Find("PerfBoost.SceneCuller");
                    if (sc != null)
                        miPerfCaptureBypass = sc.GetMethod("SetCaptureBypass",
                            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                }
                if (miPerfCaptureBypass != null)
                    miPerfCaptureBypass.Invoke(null, new object[] { bypass });
            }
            catch { }
        }

        public static bool CaptureCurrentScene(SceneScanResult scan)
        {
            if (scan == null) return false;
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();

            Release();

            // 1. 决定地图朝向（跟随主屏幕视角 或 固定上北下南）
            float yawDeg = 0f;
            if (Config.OrientScreen)
            {
                Camera mainCam = Camera.main;
                if (mainCam != null)
                {
                    Vector3 fwd = mainCam.transform.forward;
                    fwd.y = 0f;
                    if (fwd.sqrMagnitude > 0.0004f)
                    {
                        fwd.Normalize();
                        yawDeg = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                    }
                }
            }
            MapYawDeg = yawDeg;

            float rad = yawDeg * Mathf.Deg2Rad;
            Vector3 upDir = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
            Quaternion camRot = Quaternion.LookRotation(Vector3.down, upDir);

            // 使用临时相机精确计算旋转后的外接正方形中心与半跨度
            GameObject camGo = new GameObject("WuxiaMapOrthoCam");
            Camera cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.orthographic = true;
            cam.aspect = 1f;
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 1600f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.018f, 0.042f, 0.054f, 1f);
            cam.transform.rotation = camRot;

            Vector3 bRight = cam.transform.right;
            Vector3 bUp = cam.transform.up;
            bRight.y = 0f; bRight.Normalize();
            bUp.y = 0f; bUp.Normalize();
            BasisRight = bRight;
            BasisUp = bUp;

            // 将室外包围盒四角投影到相机 Right / Up 轴，确保斜视角旋转后四角零裁剪
            Vector3[] corners = new Vector3[]
            {
                new Vector3(scan.BoundsMin.x, 0f, scan.BoundsMin.z),
                new Vector3(scan.BoundsMax.x, 0f, scan.BoundsMin.z),
                new Vector3(scan.BoundsMin.x, 0f, scan.BoundsMax.z),
                new Vector3(scan.BoundsMax.x, 0f, scan.BoundsMax.z)
            };
            float minR = float.MaxValue, maxR = float.MinValue;
            float minU = float.MaxValue, maxU = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                float pr = Vector3.Dot(corners[i], bRight);
                float pu = Vector3.Dot(corners[i], bUp);
                if (pr < minR) minR = pr;
                if (pr > maxR) maxR = pr;
                if (pu < minU) minU = pu;
                if (pu > maxU) maxU = pu;
            }

            float midR = (minR + maxR) * 0.5f;
            float midU = (minU + maxU) * 0.5f;
            float midY = (scan.BoundsYMin + scan.BoundsYMax) * 0.5f;
            Vector3 center = bRight * midR + bUp * midU;
            center.y = midY;
            Center = center;

            float half = Mathf.Max((maxR - minR) * 0.5f, (maxU - minU) * 0.5f) * 1.04f;
            if (half < 42f) half = 42f;
            HalfSpan = half;

            cam.orthographicSize = half;
            cam.transform.position = new Vector3(center.x, scan.BoundsYMax + 340f, center.z);

            // 剔除 UI 图层
            int mask = ~0;
            Transform uiRoot = Util.UiRootTransform();
            if (uiRoot != null) mask &= ~(1 << uiRoot.gameObject.layer);
            int uiNamed = LayerMask.NameToLayer("UI");
            if (uiNamed >= 0) mask &= ~(1 << uiNamed);
            int nguiNamed = LayerMask.NameToLayer("NGUI");
            if (nguiNamed >= 0) mask &= ~(1 << nguiNamed);
            cam.cullingMask = mask;

            // 分辨率自适应 32 位内存余量
            MemHeadroom hr = MemProbe.Poll(false);
            int res = hr == MemHeadroom.Tight ? 768 : 1024;
            Resolution = res;

            // 临时隐藏天空球与雾效，保证俯拍清晰度与夜景可读性
            bool prevFog = RenderSettings.fog;
            Color prevAmb = RenderSettings.ambientLight;
            GameObject skyGo = FindSkyDome();
            bool prevSkyActive = skyGo != null && skyGo.activeSelf;

            RenderTexture prevRT = RenderTexture.active;
            RenderTexture rt = null;
            Texture2D tex = null;
            SetPerfCaptureBypass(true);
            try
            {
                RenderSettings.fog = false;
                float lum = prevAmb.r * 0.3f + prevAmb.g * 0.59f + prevAmb.b * 0.11f;
                if (lum < 0.42f)
                    RenderSettings.ambientLight = Color.Lerp(prevAmb, new Color(0.56f, 0.62f, 0.64f, 1f), 0.62f);
                if (skyGo != null && prevSkyActive) skyGo.SetActive(false);

                rt = RenderTexture.GetTemporary(res, res, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt;
                cam.Render();

                RenderTexture.active = rt;
                tex = new Texture2D(res, res, TextureFormat.RGB24, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.filterMode = FilterMode.Bilinear;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.ReadPixels(new Rect(0, 0, res, res), 0, 0, false);

                // 后处理：水墨青绿轻度调色 + 可选 NavMesh 可行走路网轮廓融合
                PostProcessMapPixels(tex, res, scan);
                tex.Apply(false, false);

                MapTexture = tex;
                CapturedScene = scan.SceneName;
                MapDriver.NotifyCaptured(scan.SceneName);
            }
            catch (Exception e)
            {
                Errors.Record("map.capture", e);
                if (tex != null) UnityEngine.Object.Destroy(tex);
                return false;
            }
            finally
            {
                SetPerfCaptureBypass(false);
                cam.targetTexture = null;
                RenderTexture.active = prevRT;
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
                RenderSettings.fog = prevFog;
                RenderSettings.ambientLight = prevAmb;
                if (skyGo != null && prevSkyActive) skyGo.SetActive(true);
                UnityEngine.Object.DestroyImmediate(camGo);
            }

            sw.Stop();
            LastCaptureMs = sw.Elapsed.TotalMilliseconds;
            if (Config.Verbose)
            {
                Log.Line("capture " + scan.SceneName + " " + res + "x" + res +
                    " yaw=" + yawDeg.ToString("F1") + " span=" + (half * 2f).ToString("F1") +
                    " ms=" + LastCaptureMs.ToString("F1"));
            }
            return true;
        }

        static GameObject FindSkyDome()
        {
            try
            {
                GameObject s = GameObject.Find("00Sky Dome");
                if (s != null) return s;
            }
            catch { }
            try
            {
                Type mt = Util.Find("Heluo.Wulin.MapData") ?? Util.Find("MapData");
                if (mt != null)
                {
                    object inst = Ngui.Get(mt, "m_instance");
                    if (inst == null)
                    {
                        System.Reflection.FieldInfo f = mt.GetField("m_instance",
                            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                        if (f != null) inst = f.GetValue(null);
                    }
                    if (inst != null) return Ngui.Get(inst, "go_Sky") as GameObject;
                }
            }
            catch { }
            return null;
        }

        static void PostProcessMapPixels(Texture2D tex, int res, SceneScanResult scan)
        {
            Color32[] px = tex.GetPixels32();
            byte[] roadMask = null;

            if (Config.ShowNavMesh && !scan.IsWorldMap)
                roadMask = RasterizeOutdoorNavMesh(res, scan);

            // 1. 水墨青绿古卷调色（提亮暗部街道、统一虚空黑底为深墨青底、与水墨青玉 UI 融为一体）
            for (int i = 0; i < px.Length; i++)
            {
                Color32 c = px[i];
                float r = c.r / 255f;
                float g = c.g / 255f;
                float b = c.b / 255f;

                float gray = r * 0.299f + g * 0.587f + b * 0.114f;
                // 将场景外围极黑虚空/暗圈平滑融为统一水墨青画布底色，消除圆形暗界缝
                if (gray < 0.055f)
                {
                    float t = Mathf.Clamp01(gray / 0.055f);
                    r = Mathf.Lerp(0.018f, r * 1.15f + 0.018f, t);
                    g = Mathf.Lerp(0.042f, g * 1.15f + 0.030f, t);
                    b = Mathf.Lerp(0.054f, b * 1.15f + 0.036f, t);
                }
                else
                {
                    // 轻微古卷去饱和 (20%) + 柔和亮部与对比度提振
                    r = Mathf.Lerp(r, gray * 0.96f, 0.20f);
                    g = Mathf.Lerp(g, gray * 1.03f, 0.20f);
                    b = Mathf.Lerp(b, gray * 1.01f, 0.20f);
                    r = Mathf.Clamp01(r * 1.14f + 0.022f);
                    g = Mathf.Clamp01(g * 1.15f + 0.032f);
                    b = Mathf.Clamp01(b * 1.13f + 0.034f);
                }

                px[i] = new Color32(
                    (byte)Mathf.RoundToInt(r * 255f),
                    (byte)Mathf.RoundToInt(g * 255f),
                    (byte)Mathf.RoundToInt(b * 255f),
                    255);
            }

            // 2. 叠加 NavMesh 可行走路网（微暖青玉高亮 + 清晰道路外轮廓线）
            if (roadMask != null)
            {
                for (int y = 1; y < res - 1; y++)
                {
                    int row = y * res;
                    for (int x = 1; x < res - 1; x++)
                    {
                        int idx = row + x;
                        if (roadMask[idx] == 0) continue;

                        bool isEdge = (roadMask[idx - 1] == 0 || roadMask[idx + 1] == 0 ||
                                       roadMask[idx - res] == 0 || roadMask[idx + res] == 0);
                        Color32 c = px[idx];
                        if (isEdge)
                        {
                            // 青金微亮道路边界线
                            px[idx] = new Color32(
                                (byte)Mathf.Min(255, (int)(c.r * 0.58f + 98f)),
                                (byte)Mathf.Min(255, (int)(c.g * 0.58f + 132f)),
                                (byte)Mathf.Min(255, (int)(c.b * 0.58f + 112f)),
                                255);
                        }
                        else
                        {
                            // 道路内部柔和宣纸微提亮（穿树荫也清晰辨识通路）
                            px[idx] = new Color32(
                                (byte)Mathf.Min(255, (int)(c.r * 0.88f + 26f)),
                                (byte)Mathf.Min(255, (int)(c.g * 0.88f + 31f)),
                                (byte)Mathf.Min(255, (int)(c.b * 0.88f + 22f)),
                                255);
                        }
                    }
                }
            }

            tex.SetPixels32(px);
        }

        static byte[] RasterizeOutdoorNavMesh(int res, SceneScanResult scan)
        {
            try
            {
                NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
                Vector3[] verts = tri.vertices;
                int[] inds = tri.indices;
                if (verts == null || inds == null || inds.Length < 3) return null;

                byte[] mask = new byte[res * res];
                float pad = 12f;
                float minX = scan.BoundsMin.x - pad, maxX = scan.BoundsMax.x + pad;
                float minZ = scan.BoundsMin.z - pad, maxZ = scan.BoundsMax.z + pad;

                for (int i = 0; i + 2 < inds.Length; i += 3)
                {
                    Vector3 a = verts[inds[i]];
                    Vector3 b = verts[inds[i + 1]];
                    Vector3 c = verts[inds[i + 2]];

                    // 严格剔除远距室内房 NavMesh 三角形
                    if (a.x < minX || a.x > maxX || a.z < minZ || a.z > maxZ) continue;
                    if (b.x < minX || b.x > maxX || b.z < minZ || b.z > maxZ) continue;
                    if (c.x < minX || c.x > maxX || c.z < minZ || c.z > maxZ) continue;

                    Vector2 ua = WorldToUv(a) * (res - 1);
                    Vector2 ub = WorldToUv(b) * (res - 1);
                    Vector2 uc = WorldToUv(c) * (res - 1);
                    FillTriangle(mask, res, ua.x, ua.y, ub.x, ub.y, uc.x, uc.y);
                }
                return mask;
            }
            catch { return null; }
        }

        static void FillTriangle(byte[] mask, int res, float ax, float ay, float bx, float by, float cx, float cy)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ax, Mathf.Min(bx, cx))));
            int x1 = Mathf.Min(res - 1, Mathf.CeilToInt(Mathf.Max(ax, Mathf.Max(bx, cx))));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ay, Mathf.Min(by, cy))));
            int y1 = Mathf.Min(res - 1, Mathf.CeilToInt(Mathf.Max(ay, Mathf.Max(by, cy))));
            if (x1 < x0 || y1 < y0) return;

            float denom = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy);
            if (Mathf.Abs(denom) < 0.001f) return;
            float invD = 1f / denom;

            for (int y = y0; y <= y1; y++)
            {
                int row = y * res;
                float py = y + 0.5f;
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f;
                    float w1 = ((by - cy) * (px - cx) + (cx - bx) * (py - cy)) * invD;
                    if (w1 < -0.001f) continue;
                    float w2 = ((cy - ay) * (px - cx) + (ax - cx) * (py - cy)) * invD;
                    if (w2 < -0.001f) continue;
                    float w3 = 1f - w1 - w2;
                    if (w3 >= -0.001f) mask[row + x] = 1;
                }
            }
        }

        // ---------------------------------------------------------------- 精确 1:1 坐标投影 API

        public static Vector2 WorldToUv(Vector3 worldPos)
        {
            if (HalfSpan <= 0.001f) return new Vector2(0.5f, 0.5f);
            Vector3 d = worldPos - Center;
            float invSpan = 1f / (2f * HalfSpan);
            float u = 0.5f + Vector3.Dot(d, BasisRight) * invSpan;
            float v = 0.5f + Vector3.Dot(d, BasisUp) * invSpan;
            return new Vector2(u, v);
        }

        public static Vector3 UvToWorld(float u, float v)
        {
            float rx = (u - 0.5f) * 2f * HalfSpan;
            float ry = (v - 0.5f) * 2f * HalfSpan;
            Vector3 p = Center + BasisRight * rx + BasisUp * ry;
            p.y = Center.y;
            return p;
        }

        // 将世界朝向角（deg）换算为 NGUI localEulerAngles.z（向上箭头基准）
        public static float WorldYawToUiAngleDeg(float worldYawDeg)
        {
            float rad = worldYawDeg * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
            float dx = Vector3.Dot(dir, BasisRight);
            float dy = Vector3.Dot(dir, BasisUp);
            return Mathf.Atan2(-dx, dy) * Mathf.Rad2Deg;
        }

        // REPL 导出航拍底图为 PNG 便于像素级实机验收
        public static bool ExportPng(string path)
        {
            if (MapTexture == null) return false;
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                byte[] bytes = MapTexture.EncodeToPNG();
                File.WriteAllBytes(path, bytes);
                return true;
            }
            catch (Exception e)
            {
                Log.Line("ExportPng failed: " + e.Message);
                return false;
            }
        }
    }
}
