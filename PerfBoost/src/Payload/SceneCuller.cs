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
            public List<Behaviour> Scripts;
            public List<bool> OrigScriptEnabled;
            public bool Culled;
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
            public bool OffscreenApplied;
            public bool Culled;
        }

        static bool reflReady;
        static Type tMapData, tNpcCollider, tOmin, tNoiseLight, tLightNight, tLightDay;
        static FieldInfo fGoNpc, fMovie, fNpcTalk, fOminTime;

        static string indexedScene = "";
        static int indexedLoadGen = -1;
        static bool lightsIndexed;
        static int indexedNpcChildCount = -1;
        static float nextUpdate;
        static float nextNpcCheck;
        static Transform cachedFocus;
        static float nextFocusLookup;

        static readonly List<LightEntry> lightEntries = new List<LightEntry>();
        static readonly List<NpcEntry> npcEntries = new List<NpcEntry>();
        static readonly HashSet<int> indexedNpcIds = new HashSet<int>();

        public static int TotalPointLights { get { return lightEntries.Count; } }
        public static int CulledPointLights { get; private set; }
        public static int StaggeredLanterns { get; private set; }
        public static int TotalTrackedNpcs { get { return npcEntries.Count; } }
        public static int CulledNpcs { get; private set; }

        static void EnsureReflection()
        {
            if (reflReady) return;
            reflReady = true;

            tMapData = Util.Find("Heluo.Wulin.MapData");
            if (tMapData != null) fGoNpc = Util.FindField(tMapData, "go_Npc");

            Type tGg = Util.Find("Heluo.Wulin.GameGlobal");
            if (tGg != null) fMovie = Util.FindField(tGg, "m_bMovie");

            tNpcCollider = Util.Find("NpcCollider");
            if (tNpcCollider != null) fNpcTalk = Util.FindField(tNpcCollider, "m_bTalk");

            tOmin = Util.Find("OminLightSwitvh");
            if (tOmin != null) fOminTime = Util.FindField(tOmin, "time");
            tNoiseLight = Util.Find("NoiseLight");
            tLightNight = Util.Find("LightAtNight");
            tLightDay = Util.Find("LightAtDay");
        }

        static bool IsMoviePlaying()
        {
            if (fMovie == null) return false;
            try { return (bool)fMovie.GetValue(null); } catch { return false; }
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

            float now = Time.realtimeSinceStartup;
            if (!lightsIndexed)
            {
                IndexSceneLights();
                lightsIndexed = true;
            }
            if (now >= nextNpcCheck)
            {
                nextNpcCheck = now + 2.0f;
                IndexMapNpcsIncremental();
            }

            if (now < nextUpdate) return;
            nextUpdate = now + 0.25f;

            bool movie = IsMoviePlaying();
            Transform focus = GetFocusTransform(now);
            Vector3 focusPos = focus != null ? focus.position : Vector3.zero;
            bool hasFocus = focus != null;

            EffectiveSettings e = Config.Effective;
            UpdateLights(e.CullFarLights && !movie && hasFocus, e.LightCullDist, focusPos);
            UpdateNpcs(e.CullFarNpcs && !movie && hasFocus, e.NpcCullDist, focusPos);
        }

        static void ResetIndex(string sc, int gen)
        {
            lightEntries.Clear();
            npcEntries.Clear();
            indexedNpcIds.Clear();
            indexedScene = sc;
            indexedLoadGen = gen;
            lightsIndexed = false;
            indexedNpcChildCount = -1;
            cachedFocus = null;
            CulledPointLights = 0;
            StaggeredLanterns = 0;
            CulledNpcs = 0;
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
                entry.Scripts = new List<Behaviour>(2);
                entry.OrigScriptEnabled = new List<bool>(2);

                GameObject go = l.gameObject;
                TryTrackScript(go, tOmin, entry, true, ref ominIdx);
                TryTrackScript(go, tNoiseLight, entry, false, ref ominIdx);
                TryTrackScript(go, tLightNight, entry, false, ref ominIdx);
                TryTrackScript(go, tLightDay, entry, false, ref ominIdx);

                lightEntries.Add(entry);
            }

            if (Config.Verbose && lightEntries.Count > 0)
                Log.Line("culler indexed " + lightEntries.Count + " point/spot lights (staggered " + StaggeredLanterns + " OminLightSwitvh)");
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

                npcEntries.Add(ne);
            }
        }

        static void UpdateLights(bool active, int dist, Vector3 focusPos)
        {
            float onSq = (float)dist * (float)dist;
            float offSq = (float)(dist + 4) * (float)(dist + 4);
            int culled = 0;

            for (int i = 0; i < lightEntries.Count; i++)
            {
                LightEntry le = lightEntries[i];
                if (le.Light == null || le.Tr == null) continue;

                if (!active)
                {
                    if (le.Culled) RestoreLightEntry(le);
                    continue;
                }

                Vector3 d = le.Tr.position - focusPos;
                float sq = d.x * d.x + d.z * d.z; // 俯视角用水平距离即可，避免高低坡误差
                if (!le.Culled && sq > offSq)
                {
                    // 保存当前真实状态（例如昼夜系统可能刚开关过该灯）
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
                if (le.Culled) culled++;
            }
            CulledPointLights = culled;
        }

        static void RestoreLightEntry(LightEntry le)
        {
            if (le.Light != null) le.Light.enabled = le.OrigLightEnabled;
            for (int s = 0; s < le.Scripts.Count; s++)
            {
                if (le.Scripts[s] != null) le.Scripts[s].enabled = le.OrigScriptEnabled[s];
            }
            le.Culled = false;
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
            ne.OffscreenApplied = false;
        }

        public static void RestoreAll()
        {
            for (int i = 0; i < lightEntries.Count; i++)
                if (lightEntries[i].Culled) RestoreLightEntry(lightEntries[i]);
            for (int i = 0; i < npcEntries.Count; i++)
            {
                if (npcEntries[i].Culled) RestoreNpcCollider(npcEntries[i]);
                if (npcEntries[i].OffscreenApplied) RestoreNpcOffscreen(npcEntries[i]);
            }
            CulledPointLights = 0;
            CulledNpcs = 0;
        }
    }
}
