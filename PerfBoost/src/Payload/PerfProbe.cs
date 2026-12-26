// PerfProbe.cs - 实机场景 CPU 普查与可控 A/B 分区归因探针（仅用于诊断，可 100% 还原）。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace PerfBoost
{
    public static class PerfProbe
    {
        // Snapshot fields for A/B attribution
        static Camera abCam;
        static bool origCamEnabled;
        static bool savedCamEnabled;
        static readonly List<Camera> offCams = new List<Camera>();

        static GameObject disabledUiRoot;
        static Behaviour savedUiCamera;
        static LayerMask origUiEventMask;
        static bool savedUiMask;

        static float origFixedDelta;
        static bool savedFixedDelta;
        static readonly List<Rigidbody> kinRigidbodies = new List<Rigidbody>();

        static float origShadowDist;
        static int origShadowCascades;
        static bool savedShadows;
        static readonly List<Light> offLights = new List<Light>();
        static readonly List<LightShadows> offLightShadows = new List<LightShadows>();

        static readonly List<Behaviour> disabledBehaviours = new List<Behaviour>();
        static readonly List<Renderer> culledRenderers = new List<Renderer>();
        static readonly List<Renderer> noShadowRenderers = new List<Renderer>();
        static readonly List<SkinnedMeshRenderer> offscreenSkins = new List<SkinnedMeshRenderer>();
        static readonly List<bool> origSkinOffscreen = new List<bool>();
        static readonly List<Animation> stoppedAnims = new List<Animation>();
        static readonly List<Animator> disabledAnimators = new List<Animator>();
        static readonly List<AudioSource> pausedAudio = new List<AudioSource>();
        static readonly List<GameObject> inactiveGos = new List<GameObject>();

        public static string Census()
        {
            StringBuilder sb = new StringBuilder();
            string sc = "";
            try { sc = Application.loadedLevelName ?? ""; } catch { }
            Camera cam = Camera.main;
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
            float far = cam != null ? cam.farClipPlane : 35f;

            GameObject[] allGos = UnityEngine.Object.FindObjectsOfType<GameObject>();
            int activeGo = 0;
            for (int i = 0; i < allGos.Length; i++)
                if (allGos[i] != null && allGos[i].activeInHierarchy) activeGo++;

            Renderer[] rens = UnityEngine.Object.FindObjectsOfType<Renderer>();
            int renActive = 0, renStaticBatch = 0, renCastShadow = 0;
            int bTiny = 0, bSmall = 0, bMed = 0, bLarge = 0;
            int inFar = 0, outFar = 0;
            float nearCut = far + 8f;
            for (int i = 0; i < rens.Length; i++)
            {
                Renderer r = rens[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                renActive++;
                if (r.isPartOfStaticBatch) renStaticBatch++;
                if (r.castShadows) renCastShadow++;
                Bounds b = r.bounds;
                float rad = b.extents.magnitude;
                if (rad < 0.8f) bTiny++;
                else if (rad < 2.2f) bSmall++;
                else if (rad <= 22f) bMed++;
                else bLarge++;
                float d = Vector3.Distance(camPos, b.center);
                if (d <= nearCut + rad) inFar++; else outFar++;
            }

            Animation[] anims = UnityEngine.Object.FindObjectsOfType<Animation>();
            int animPlay = 0;
            for (int i = 0; i < anims.Length; i++)
                if (anims[i] != null && anims[i].enabled && anims[i].gameObject.activeInHierarchy && anims[i].isPlaying) animPlay++;

            Animator[] animators = UnityEngine.Object.FindObjectsOfType<Animator>();
            int animtrActive = 0;
            for (int i = 0; i < animators.Length; i++)
                if (animators[i] != null && animators[i].enabled && animators[i].gameObject.activeInHierarchy) animtrActive++;

            NavMeshAgent[] agents = UnityEngine.Object.FindObjectsOfType<NavMeshAgent>();
            int agentActive = 0;
            for (int i = 0; i < agents.Length; i++)
                if (agents[i] != null && agents[i].enabled && agents[i].gameObject.activeInHierarchy) agentActive++;

            Collider[] cols = UnityEngine.Object.FindObjectsOfType<Collider>();
            int colActive = 0;
            for (int i = 0; i < cols.Length; i++)
                if (cols[i] != null && cols[i].enabled && cols[i].gameObject.activeInHierarchy) colActive++;

            Rigidbody[] rbs = UnityEngine.Object.FindObjectsOfType<Rigidbody>();
            int rbDyn = 0;
            for (int i = 0; i < rbs.Length; i++)
                if (rbs[i] != null && rbs[i].gameObject.activeInHierarchy && !rbs[i].isKinematic) rbDyn++;

            ParticleSystem[] pss = UnityEngine.Object.FindObjectsOfType<ParticleSystem>();
            int psPlay = 0;
            for (int i = 0; i < pss.Length; i++)
                if (pss[i] != null && pss[i].gameObject.activeInHierarchy && pss[i].isPlaying) psPlay++;

            AudioSource[] aus = UnityEngine.Object.FindObjectsOfType<AudioSource>();
            int auPlay = 0;
            for (int i = 0; i < aus.Length; i++)
                if (aus[i] != null && aus[i].gameObject.activeInHierarchy && aus[i].isPlaying) auPlay++;

            MonoBehaviour[] mbs = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>();
            Dictionary<string, int> mbCounts = new Dictionary<string, int>(128);
            int activeMb = 0;
            for (int i = 0; i < mbs.Length; i++)
            {
                MonoBehaviour mb = mbs[i];
                if (mb == null || !mb.enabled || !mb.gameObject.activeInHierarchy) continue;
                activeMb++;
                string tn = mb.GetType().FullName ?? mb.GetType().Name;
                int c;
                mbCounts.TryGetValue(tn, out c);
                mbCounts[tn] = c + 1;
            }
            List<KeyValuePair<string, int>> sorted = new List<KeyValuePair<string, int>>(mbCounts);
            sorted.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b)
            {
                return b.Value.CompareTo(a.Value);
            });

            sb.AppendLine("=== PerfBoost Census (" + sc + ", far=" + far.ToString("F0", CultureInfo.InvariantCulture) + ") ===");
            sb.AppendLine("GameObjects : active=" + activeGo + "/" + allGos.Length);
            sb.AppendLine("Renderers   : active=" + renActive + "/" + rens.Length +
                          " staticBatch=" + renStaticBatch + " castShadow=" + renCastShadow +
                          " inFar(" + nearCut.ToString("F0", CultureInfo.InvariantCulture) + "m)=" + inFar +
                          " outFar=" + outFar);
            sb.AppendLine("RenRadius   : <0.8m=" + bTiny + " | 0.8-2.2m=" + bSmall + " | 2.2-22m=" + bMed + " | >22m=" + bLarge);
            sb.AppendLine("Components  : Anim=" + animPlay + "/" + anims.Length +
                          " Animator=" + animtrActive + "/" + animators.Length +
                          " NavAgent=" + agentActive + "/" + agents.Length +
                          " Collider=" + colActive + "/" + cols.Length +
                          " DynRB=" + rbDyn + "/" + rbs.Length +
                          " PS=" + psPlay + "/" + pss.Length +
                          " Audio=" + auPlay + "/" + aus.Length +
                          " ActiveMB=" + activeMb + "/" + mbs.Length);
            sb.AppendLine("Top 25 Active MonoBehaviours:");
            int lim = Math.Min(25, sorted.Count);
            for (int i = 0; i < lim; i++)
                sb.AppendLine("  [" + (i + 1) + "] " + sorted[i].Key + " = " + sorted[i].Value);
            return sb.ToString();
        }

        public static string Ab(string testCase)
        {
            string c = (testCase ?? "reset").Trim().ToLowerInvariant();
            Reset();
            if (c == "reset" || c == "off" || c == "none")
                return "ab reset done (all restored)";

            Camera cam = FindWorldCam();
            if (cam == null) return "ab ERROR: no ShiauYauGuCamera / Camera.main";

            if (c == "cam_off")
            {
                abCam = cam;
                origCamEnabled = cam.enabled;
                savedCamEnabled = true;
                cam.enabled = false;
                return "ab cam_off: disabled " + cam.name;
            }
            if (c == "all_cams_off")
            {
                Camera[] cams = Camera.allCameras;
                for (int i = 0; i < cams.Length; i++)
                {
                    Camera x = cams[i];
                    if (x == null || !x.enabled) continue;
                    string rname = x.transform.root != null ? x.transform.root.name : "";
                    if (rname == "UI Root" || rname == "UI_NGUI" || x.name == "WindowScaleBlack") continue;
                    offCams.Add(x);
                    x.enabled = false;
                }
                return "ab all_cams_off: disabled " + offCams.Count + " world cameras";
            }
            if (c == "shadows_off")
            {
                origShadowDist = QualitySettings.shadowDistance;
                origShadowCascades = QualitySettings.shadowCascades;
                savedShadows = true;
                QualitySettings.shadowCascades = 0;
                QualitySettings.shadowDistance = 0f;
                Light[] ls = UnityEngine.Object.FindObjectsOfType<Light>();
                for (int i = 0; i < ls.Length; i++)
                {
                    if (ls[i] != null && ls[i].type == LightType.Directional && ls[i].shadows != LightShadows.None)
                    {
                        offLights.Add(ls[i]);
                        offLightShadows.Add(ls[i].shadows);
                        ls[i].shadows = LightShadows.None;
                    }
                }
                return "ab shadows_off: dirLights=" + offLights.Count + " shadowDist=0";
            }
            if (c == "postfx_off")
            {
                string[] names = new string[] {
                    "Bloom", "AntialiasingAsPostEffect", "HighlightingEffect",
                    "AmplifyColorEffect", "ColorCorrectionCurves", "NsRenderManager",
                    "SSAOEffectDepthCutoff", "DepthOfFieldScatter"
                };
                int n = DisableCamComponents(cam, names);
                return "ab postfx_off: disabled " + n + " components on " + cam.name;
            }
            if (c == "highlight_off")
            {
                int n = DisableCamComponents(cam, new string[] { "HighlightingEffect" });
                return "ab highlight_off: disabled " + n + " HighlightingEffect";
            }
            if (c == "cull_far") return DoCullRenderers(cam, false);
            if (c == "cull_micro") return DoCullRenderers(cam, true);
            if (c == "combo_cam")
            {
                string r1 = DoCullRenderers(cam, true);
                int n = DisableCamComponents(cam, new string[] { "HighlightingEffect" });
                return "ab combo_cam: " + r1 + " | highlightOff=" + n;
            }
            if (c == "ui_off") return DoUiOff();
            if (c == "uicamera_mask") return DoUiCameraMask();
            if (c == "anims_all_off") return DoAnimsAllOff();
            if (c == "physics_slow") return DoPhysicsSlow();
            if (c == "mb_world_off") return DoMbWorldOff();
            if (c == "go_far_off") return DoGoFarOff(cam);
            if (c == "scripts_far_off") return DoScriptsFarOff(cam);
            if (c == "kitchen_sink")
            {
                string s1 = DoCullRenderers(cam, true);
                int hl = DisableCamComponents(cam, new string[] { "HighlightingEffect" });
                string s2 = DoAnimsAllOff();
                string s3 = DoPhysicsSlow();
                string s4 = DoMbWorldOff();
                string s5 = DoUiOff();
                return "ab kitchen_sink: [" + s1 + " | hl=" + hl + "] [" + s2 + "] [" + s3 + "] [" + s4 + "] [" + s5 + "]";
            }

            return "unknown ab case: " + c;
        }

        static string DoCullRenderers(Camera cam, bool micro)
        {
            Vector3 camPos = cam.transform.position;
            float far = cam.farClipPlane;
            Renderer[] rens = UnityEngine.Object.FindObjectsOfType<Renderer>();
            int farCnt = 0, microCnt = 0, shOffCnt = 0;
            for (int i = 0; i < rens.Length; i++)
            {
                Renderer r = rens[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (IsExcludedRenderer(r)) continue;
                Bounds b = r.bounds;
                float rad = b.extents.magnitude;
                if (rad > 22f) continue;
                float d = Vector3.Distance(camPos, b.center);
                if (d > far + rad + 6f)
                {
                    culledRenderers.Add(r);
                    r.enabled = false;
                    farCnt++;
                }
                else if (micro && rad < 0.75f && d > 22f)
                {
                    culledRenderers.Add(r);
                    r.enabled = false;
                    microCnt++;
                }
                else if (micro && rad < 1.5f && r.castShadows)
                {
                    noShadowRenderers.Add(r);
                    r.castShadows = false;
                    shOffCnt++;
                }
            }
            return "culledFar=" + farCnt + " culledMicro=" + microCnt + " noShadowSmall=" + shOffCnt;
        }

        static string DoUiOff()
        {
            Transform tr = Util.UiRootTransform();
            if (tr == null || tr.gameObject == null) return "ui_off: UI Root not found";
            disabledUiRoot = tr.gameObject;
            disabledUiRoot.SetActive(false);
            return "ui_off: disabled " + disabledUiRoot.name;
        }

        static string DoUiCameraMask()
        {
            Transform tr = Util.UiRootTransform();
            Type tUc = Ngui.T("UICamera");
            if (tr == null || tUc == null) return "uicamera_mask: missing UI Root/UICamera";
            Camera ucCam = tr.GetComponentInChildren<Camera>();
            Behaviour uc = ucCam != null ? ucCam.GetComponent(tUc) as Behaviour : null;
            if (uc == null) return "uicamera_mask: UICamera comp not found";
            FieldInfo fMask = Util.FindField(tUc, "eventReceiverMask");
            if (fMask == null) return "uicamera_mask: eventReceiverMask field not found";
            origUiEventMask = (LayerMask)fMask.GetValue(uc);
            savedUiCamera = uc;
            savedUiMask = true;
            LayerMask desired = (LayerMask)(1 << tr.gameObject.layer);
            fMask.SetValue(uc, desired);
            return "uicamera_mask: " + origUiEventMask.value + " -> " + desired.value;
        }

        static string DoAnimsAllOff()
        {
            Animation[] anims = UnityEngine.Object.FindObjectsOfType<Animation>();
            for (int i = 0; i < anims.Length; i++)
            {
                Animation a = anims[i];
                if (a == null || !a.enabled || !a.gameObject.activeInHierarchy) continue;
                if (IsExcludedAnimHierarchy(a.transform)) continue;
                stoppedAnims.Add(a);
                a.enabled = false;
            }
            Animator[] antrs = UnityEngine.Object.FindObjectsOfType<Animator>();
            for (int i = 0; i < antrs.Length; i++)
            {
                Animator a = antrs[i];
                if (a == null || !a.enabled || !a.gameObject.activeInHierarchy) continue;
                if (IsExcludedAnimHierarchy(a.transform)) continue;
                disabledAnimators.Add(a);
                a.enabled = false;
            }
            SkinnedMeshRenderer[] skins = UnityEngine.Object.FindObjectsOfType<SkinnedMeshRenderer>();
            for (int i = 0; i < skins.Length; i++)
            {
                SkinnedMeshRenderer s = skins[i];
                if (s == null || !s.enabled || !s.gameObject.activeInHierarchy) continue;
                if (IsExcludedAnimHierarchy(s.transform)) continue;
                if (s.updateWhenOffscreen)
                {
                    offscreenSkins.Add(s);
                    origSkinOffscreen.Add(true);
                    s.updateWhenOffscreen = false;
                }
            }
            return "anims=" + stoppedAnims.Count + " animators=" + disabledAnimators.Count + " skinsOff=" + offscreenSkins.Count;
        }

        static string DoPhysicsSlow()
        {
            origFixedDelta = Time.fixedDeltaTime;
            savedFixedDelta = true;
            Time.fixedDeltaTime = 0.20f;
            Rigidbody[] rbs = UnityEngine.Object.FindObjectsOfType<Rigidbody>();
            for (int i = 0; i < rbs.Length; i++)
            {
                Rigidbody rb = rbs[i];
                if (rb == null || !rb.gameObject.activeInHierarchy || rb.isKinematic) continue;
                if (IsExcludedAnimHierarchy(rb.transform)) continue;
                kinRigidbodies.Add(rb);
                rb.isKinematic = true;
            }
            return "fixedDt=" + origFixedDelta.ToString("F3", CultureInfo.InvariantCulture) + "->0.200 kinRB=" + kinRigidbodies.Count;
        }

        static string DoMbWorldOff()
        {
            MonoBehaviour[] mbs = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>();
            for (int i = 0; i < mbs.Length; i++)
            {
                MonoBehaviour mb = mbs[i];
                if (mb == null || !mb.enabled || !mb.gameObject.activeInHierarchy) continue;
                Transform root = mb.transform.root;
                string rname = root != null ? (root.name ?? "") : "";
                if (rname == "UI Root" || rname == "UI_NGUI" || rname.EndsWith("Driver", StringComparison.Ordinal) ||
                    rname.EndsWith("Mod", StringComparison.Ordinal))
                    continue;
                Type t = mb.GetType();
                string ns = t.Namespace ?? "";
                if (ns.StartsWith("WuxiaMod", StringComparison.Ordinal) || IsModAssembly(t.Assembly))
                    continue;
                string tn = t.Name;
                if (tn == "OrbitCam" || tn == "PlayerController" || tn == "TOD_Sky" || tn == "TOD_Time")
                    continue;
                disabledBehaviours.Add(mb);
                mb.enabled = false;
            }
            return "disabledWorldMB=" + disabledBehaviours.Count;
        }

        static string DoGoFarOff(Camera cam)
        {
            Vector3 camPos = cam.transform.position;
            Renderer[] rens = UnityEngine.Object.FindObjectsOfType<Renderer>();
            for (int i = 0; i < rens.Length; i++)
            {
                Renderer r = rens[i];
                if (r == null || !(r is MeshRenderer) || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                GameObject go = r.gameObject;
                if (go.transform.childCount != 0) continue;
                if (IsExcludedRenderer(r)) continue;
                if ((r.bounds.center - camPos).sqrMagnitude < 55f * 55f) continue;
                Component[] comps = go.GetComponents<Component>();
                bool pureMesh = true;
                for (int k = 0; k < comps.Length; k++)
                {
                    Component cp = comps[k];
                    if (cp == null) continue;
                    if (cp is Transform || cp is MeshFilter || cp is MeshRenderer) continue;
                    pureMesh = false;
                    break;
                }
                if (!pureMesh) continue;
                inactiveGos.Add(go);
                go.SetActive(false);
            }
            return "goFarOff=" + inactiveGos.Count;
        }

        static string DoScriptsFarOff(Camera cam)
        {
            Vector3 camPos = cam.transform.position;
            const float cutSq = 45f * 45f;
            Animation[] anims = UnityEngine.Object.FindObjectsOfType<Animation>();
            for (int i = 0; i < anims.Length; i++)
            {
                Animation a = anims[i];
                if (a == null || !a.enabled || !a.gameObject.activeInHierarchy) continue;
                if (IsExcludedHierarchy(a.transform)) continue;
                if ((a.transform.position - camPos).sqrMagnitude > cutSq)
                {
                    stoppedAnims.Add(a);
                    a.enabled = false;
                }
            }
            Animator[] antrs = UnityEngine.Object.FindObjectsOfType<Animator>();
            for (int i = 0; i < antrs.Length; i++)
            {
                Animator a = antrs[i];
                if (a == null || !a.enabled || !a.gameObject.activeInHierarchy) continue;
                if (IsExcludedHierarchy(a.transform)) continue;
                if ((a.transform.position - camPos).sqrMagnitude > cutSq)
                {
                    disabledAnimators.Add(a);
                    a.enabled = false;
                }
            }
            AudioSource[] aus = UnityEngine.Object.FindObjectsOfType<AudioSource>();
            for (int i = 0; i < aus.Length; i++)
            {
                AudioSource a = aus[i];
                if (a == null || !a.gameObject.activeInHierarchy || !a.isPlaying) continue;
                if ((a.transform.position - camPos).sqrMagnitude > cutSq)
                {
                    pausedAudio.Add(a);
                    a.Pause();
                }
            }
            MonoBehaviour[] mbs = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>();
            for (int i = 0; i < mbs.Length; i++)
            {
                MonoBehaviour mb = mbs[i];
                if (mb == null || !mb.enabled || !mb.gameObject.activeInHierarchy) continue;
                string tn = mb.GetType().Name;
                if (tn.StartsWith("HerdSim", StringComparison.Ordinal) || tn == "AmbientSound" || tn == "Rotate")
                {
                    if ((mb.transform.position - camPos).sqrMagnitude > cutSq)
                    {
                        disabledBehaviours.Add(mb);
                        mb.enabled = false;
                    }
                }
            }
            return "anims=" + stoppedAnims.Count +
                   " animators=" + disabledAnimators.Count +
                   " audio=" + pausedAudio.Count +
                   " mb=" + disabledBehaviours.Count;
        }

        public static void Reset()
        {
            if (disabledUiRoot != null)
            {
                disabledUiRoot.SetActive(true);
                disabledUiRoot = null;
            }
            if (savedUiMask && savedUiCamera != null)
            {
                try
                {
                    FieldInfo fMask = Util.FindField(savedUiCamera.GetType(), "eventReceiverMask");
                    if (fMask != null) fMask.SetValue(savedUiCamera, origUiEventMask);
                }
                catch { }
                savedUiMask = false;
                savedUiCamera = null;
            }
            if (savedFixedDelta)
            {
                Time.fixedDeltaTime = origFixedDelta;
                savedFixedDelta = false;
            }
            for (int i = 0; i < kinRigidbodies.Count; i++)
                if (kinRigidbodies[i] != null) kinRigidbodies[i].isKinematic = false;
            kinRigidbodies.Clear();

            if (abCam != null)
            {
                if (savedCamEnabled) abCam.enabled = origCamEnabled;
                abCam = null;
            }
            savedCamEnabled = false;
            for (int i = 0; i < offCams.Count; i++)
                if (offCams[i] != null) offCams[i].enabled = true;
            offCams.Clear();

            if (savedShadows)
            {
                QualitySettings.shadowCascades = origShadowCascades;
                QualitySettings.shadowDistance = origShadowDist;
                for (int i = 0; i < offLights.Count; i++)
                    if (offLights[i] != null) offLights[i].shadows = offLightShadows[i];
                offLights.Clear();
                offLightShadows.Clear();
                savedShadows = false;
            }
            for (int i = 0; i < disabledBehaviours.Count; i++)
                if (disabledBehaviours[i] != null) disabledBehaviours[i].enabled = true;
            disabledBehaviours.Clear();

            for (int i = 0; i < inactiveGos.Count; i++)
                if (inactiveGos[i] != null) inactiveGos[i].SetActive(true);
            inactiveGos.Clear();

            for (int i = 0; i < culledRenderers.Count; i++)
                if (culledRenderers[i] != null) culledRenderers[i].enabled = true;
            culledRenderers.Clear();

            for (int i = 0; i < noShadowRenderers.Count; i++)
                if (noShadowRenderers[i] != null) noShadowRenderers[i].castShadows = true;
            noShadowRenderers.Clear();

            for (int i = 0; i < offscreenSkins.Count; i++)
                if (offscreenSkins[i] != null) offscreenSkins[i].updateWhenOffscreen = origSkinOffscreen[i];
            offscreenSkins.Clear();
            origSkinOffscreen.Clear();

            for (int i = 0; i < stoppedAnims.Count; i++)
                if (stoppedAnims[i] != null) stoppedAnims[i].enabled = true;
            stoppedAnims.Clear();

            for (int i = 0; i < disabledAnimators.Count; i++)
                if (disabledAnimators[i] != null) disabledAnimators[i].enabled = true;
            disabledAnimators.Clear();

            for (int i = 0; i < pausedAudio.Count; i++)
                if (pausedAudio[i] != null) pausedAudio[i].Play();
            pausedAudio.Clear();
        }

        static Camera FindWorldCam()
        {
            GameObject go = GameObject.Find("ShiauYauGuCamera");
            if (go != null && go.camera != null) return go.camera;
            return Camera.main;
        }

        static int DisableCamComponents(Camera cam, string[] typeNames)
        {
            int cnt = 0;
            MonoBehaviour[] mbs = cam.GetComponents<MonoBehaviour>();
            for (int i = 0; i < mbs.Length; i++)
            {
                MonoBehaviour mb = mbs[i];
                if (mb == null || !mb.enabled) continue;
                string fn = mb.GetType().Name;
                for (int k = 0; k < typeNames.Length; k++)
                {
                    if (string.Equals(fn, typeNames[k], StringComparison.Ordinal))
                    {
                        disabledBehaviours.Add(mb);
                        mb.enabled = false;
                        cnt++;
                        break;
                    }
                }
            }
            return cnt;
        }

        static bool IsExcludedAnimHierarchy(Transform tr)
        {
            for (Transform cur = tr; cur != null; cur = cur.parent)
            {
                string n = cur.name ?? "";
                if (n == "00Sky Dome" || n == "UI Root" || n == "UI_NGUI" || n == "Player")
                    return true;
                try { if (cur.CompareTag("Player")) return true; } catch { }
            }
            return false;
        }

        static bool IsExcludedHierarchy(Transform tr)
        {
            for (Transform cur = tr; cur != null; cur = cur.parent)
            {
                string n = cur.name ?? "";
                if (n == "00Sky Dome" || n == "UI Root" || n == "UI_NGUI" || n == "Player" || n == "MapNpc")
                    return true;
                try { if (cur.CompareTag("Player") || cur.CompareTag("MapNpc")) return true; } catch { }
            }
            return false;
        }

        static Type tUiDrawCallProbe;
        static bool uiDrawCallLookedUp;

        static bool IsExcludedRenderer(Renderer r)
        {
            if (r.gameObject.hideFlags != HideFlags.None) return true;
            if (r is ParticleRenderer || r is SkinnedMeshRenderer) return true;
            if (!uiDrawCallLookedUp)
            {
                uiDrawCallLookedUp = true;
                tUiDrawCallProbe = Ngui.T("UIDrawCall") ?? Util.Find("UIDrawCall");
            }
            if (tUiDrawCallProbe != null && r.GetComponent(tUiDrawCallProbe) != null) return true;
            if (Mathf.Abs(r.bounds.center.y) > 800f) return true;
            int layer = r.gameObject.layer;
            if (layer == 4 || layer == 5 || layer == 8 || layer == 12 || layer == 13 || layer == 15 || layer == 29)
                return true;
            return IsExcludedHierarchy(r.transform);
        }

        static Dictionary<System.Reflection.Assembly, bool> modAsmCache;
        static int lastModAsmCount = -1;

        static bool IsModAssembly(System.Reflection.Assembly asm)
        {
            if (asm == null) return false;
            try
            {
                System.Reflection.Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
                if (modAsmCache == null || all.Length != lastModAsmCount)
                {
                    modAsmCache = new Dictionary<System.Reflection.Assembly, bool>();
                    lastModAsmCount = all.Length;
                    for (int i = 0; i < all.Length; i++)
                    {
                        bool isMod = false;
                        try { isMod = all[i].GetType("WuxiaMod.ModEntry", false) != null; } catch { }
                        modAsmCache[all[i]] = isMod;
                    }
                }
                bool res;
                return modAsmCache.TryGetValue(asm, out res) && res;
            }
            catch { return false; }
        }
    }
}
