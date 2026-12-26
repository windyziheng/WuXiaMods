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

        // ================================================================
        // 只读子场景审计探针（AuditSubScenes / EnterPortal / ExitPortal）
        // ================================================================

        struct DriftSample
        {
            public string Name;
            public string RootName;
            public bool StaticBatch;
            public int Layer;
            public Vector3 TrPos;
            public Vector3 WrPos;
            public float WrRad;
            public float Drift;
            public bool Culled;
        }

        struct ClusterCell
        {
            public int X;
            public int Z;
        }

        static bool IsNonUiWorldRenderer(Renderer r, Type tUiDrawCall, Type tUiWidget)
        {
            if (r == null || r.gameObject == null) return false;
            if (r.gameObject.hideFlags != HideFlags.None) return false;
            if (r is SkinnedMeshRenderer || r is ParticleRenderer || r.GetType().Name == "ParticleSystemRenderer") return false;
            int layer = r.gameObject.layer;
            if (layer == 5 || layer == 31) return false;
            if (tUiDrawCall != null && r.GetComponent(tUiDrawCall) != null) return false;
            if (tUiWidget != null && r.GetComponent(tUiWidget) != null) return false;
            Material sm = r.sharedMaterial;
            if (sm != null && sm.name != null && sm.name.StartsWith("[NGUI]", StringComparison.Ordinal)) return false;
            for (Transform cur = r.transform; cur != null; cur = cur.parent)
            {
                string n = cur.name ?? "";
                if (n == "UI Root" || n == "UI_NGUI") return false;
            }
            return true;
        }

        static string GetMeshName(Renderer r)
        {
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null && !string.IsNullOrEmpty(mf.sharedMesh.name))
                return mf.sharedMesh.name;
            return "-";
        }

        static string FormatVec3(Vector3 v)
        {
            return "(" + v.x.ToString("F1", CultureInfo.InvariantCulture) + "," +
                   v.y.ToString("F1", CultureInfo.InvariantCulture) + "," +
                   v.z.ToString("F1", CultureInfo.InvariantCulture) + ")";
        }

        static float XzDist(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        static void AddRootCount(Dictionary<string, int> counts, Transform tr)
        {
            string rn = (tr != null && tr.root != null && !string.IsNullOrEmpty(tr.root.name)) ? tr.root.name : "(null)";
            int c;
            counts.TryGetValue(rn, out c);
            counts[rn] = c + 1;
        }

        static string FormatTopRoots(Dictionary<string, int> counts, int maxCount)
        {
            List<KeyValuePair<string, int>> list = new List<KeyValuePair<string, int>>(counts);
            list.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return b.Value.CompareTo(a.Value); });
            StringBuilder sb = new StringBuilder();
            int n = Math.Min(maxCount, list.Count);
            for (int i = 0; i < n; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(list[i].Key).Append("(").Append(list[i].Value).Append(")");
            }
            return sb.ToString();
        }

        static string FormatRendererLine(Renderer r)
        {
            Bounds b = r.bounds;
            Vector3 trPos = r.transform.position;
            float bRad = b.extents.magnitude;
            float drift = Vector3.Distance(b.center, trPos);
            bool inIndoor = SceneCuller.IsIndoorObject(r.gameObject.GetInstanceID());
            bool wrCulled, wrOrig;
            Vector3 wrPos;
            float wrRad;
            bool inWr = SceneCuller.TryGetWorldRenInfo(r.GetInstanceID(), out wrCulled, out wrPos, out wrRad, out wrOrig);
            return r.gameObject.name +
                   " | en=" + r.enabled +
                   " act=" + r.gameObject.activeInHierarchy +
                   " layer=" + r.gameObject.layer +
                   " sb=" + r.isPartOfStaticBatch +
                   " mesh=" + GetMeshName(r) +
                   " trPos=" + FormatVec3(trPos) +
                   " bCtr=" + FormatVec3(b.center) +
                   " bRad=" + bRad.ToString("F2", CultureInfo.InvariantCulture) +
                   " drift=" + drift.ToString("F2", CultureInfo.InvariantCulture) +
                   " indoor=" + inIndoor +
                   " wr=" + inWr +
                   " wrCull=" + wrCulled +
                   " wrPos=" + FormatVec3(wrPos) +
                   " wrRad=" + wrRad.ToString("F2", CultureInfo.InvariantCulture) +
                   " wrOrig=" + wrOrig;
        }

        public static string AuditSubScenes(string filter)
        {
            Type tUiDrawCall = Ngui.T("UIDrawCall") ?? Util.Find("UIDrawCall");
            Type tUiWidget = Ngui.T("UIWidget") ?? Util.Find("UIWidget");

            if (!string.IsNullOrEmpty(filter))
            {
                return AuditTargetFilter(filter, tUiDrawCall, tUiWidget);
            }

            HardwareProfile.PollMemory(true);
            StringBuilder sb = new StringBuilder();
            string sc = "";
            try { sc = Application.loadedLevelName ?? ""; } catch { }

            bool houseInside = false, movie = false, battle = false;
            Type tGg = Util.Find("GameGlobal") ?? Util.Find("Heluo.Wulin.GameGlobal");
            if (tGg != null)
            {
                FieldInfo fH = Util.FindField(tGg, "m_bHouseInside");
                FieldInfo fM = Util.FindField(tGg, "m_bMovie");
                FieldInfo fB = Util.FindField(tGg, "m_bBattle");
                try { if (fH != null) houseInside = (bool)fH.GetValue(null); } catch { }
                try { if (fM != null) movie = (bool)fM.GetValue(null); } catch { }
                try { if (fB != null) battle = (bool)fB.GetValue(null); } catch { }
            }

            sb.AppendLine("=== PerfBoost SubScene Audit (" + sc + ") ===");
            sb.AppendLine("State   : VAS=" + HardwareProfile.UsedVasMB + "/" + HardwareProfile.TotalVasMB + "MB" +
                          " houseInside=" + houseInside + " movie=" + movie + " battle=" + battle);

            Camera mc = Camera.main;
            if (mc != null)
            {
                StringBuilder lcStr = new StringBuilder();
                float[] lc = mc.layerCullDistances;
                if (lc != null)
                {
                    for (int i = 0; i < lc.Length; i++)
                        if (lc[i] > 0.01f) lcStr.Append(i).Append(":").Append(lc[i].ToString("F0", CultureInfo.InvariantCulture)).Append(" ");
                }
                sb.AppendLine("MainCam : name=" + mc.name +
                              " pos=" + FormatVec3(mc.transform.position) +
                              " far=" + mc.farClipPlane.ToString("F1", CultureInfo.InvariantCulture) +
                              " path=" + mc.actualRenderingPath +
                              " mask=" + mc.cullingMask +
                              " clear=" + mc.clearFlags +
                              " layerCull=[" + lcStr.ToString().TrimEnd() + "]");
            }
            else
            {
                sb.AppendLine("MainCam : null");
            }

            Type tSky = Util.Find("TOD_Sky");
            Component skyComp = tSky != null ? UnityEngine.Object.FindObjectOfType(tSky) as Component : null;
            Type tWater = Util.Find("TasharenWater");
            int waterCount = tWater != null ? UnityEngine.Object.FindObjectsOfType(tWater).Length : 0;
            sb.AppendLine("Env     : TOD_Sky=" + (skyComp != null ? (skyComp.gameObject.name + "/L" + skyComp.gameObject.layer) : "none") +
                          " TasharenWater=" + waterCount);
            sb.AppendLine("Culler  : lights=" + SceneCuller.CulledPointLights + "/" + SceneCuller.TotalPointLights +
                          " indoorRooms=" + SceneCuller.IndexedIndoorRoomCount +
                          " indoorRen=" + SceneCuller.CulledIndoorRenderers + "/" + SceneCuller.TotalIndoorRenderers +
                          " worldRen=" + SceneCuller.CulledWorldRenderers + "/" + SceneCuller.TotalWorldRenderers +
                          " particles=" + SceneCuller.CulledParticles + "/" + SceneCuller.TotalParticles +
                          " pass2=" + SceneCuller.Pass2RecoveredRenderers +
                          " dedup=" + SceneCuller.DuplicateIndoorSkipped +
                          " zeroSkip=" + SceneCuller.SkippedZeroBoundWorldRens +
                          " overlap=" + SceneCuller.CountIndoorWorldOverlaps());

            // 预采集场景内全部非 UI/蒙皮/粒子 Renderer
            Renderer[] rawRens = UnityEngine.Object.FindObjectsOfType<Renderer>();
            List<Renderer> worldRens = new List<Renderer>(rawRens.Length);
            for (int i = 0; i < rawRens.Length; i++)
            {
                if (IsNonUiWorldRenderer(rawRens[i], tUiDrawCall, tUiWidget))
                    worldRens.Add(rawRens[i]);
            }

            // Section A: PortalEffect Audit
            sb.AppendLine("--- Section A: PortalEffect Audit ---");
            Type tPortal = Util.Find("PortalEffect");
            if (tPortal == null)
            {
                sb.AppendLine("  PortalEffect type not found");
            }
            else
            {
                FieldInfo fOutToOut = Util.FindField(tPortal, "OutToOutSide");
                FieldInfo fAllRoom = Util.FindField(tPortal, "AllRoomThing");
                FieldInfo fOutCol = Util.FindField(tPortal, "OutSideHitcollider");
                FieldInfo fGoOut = Util.FindField(tPortal, "GoingToOutSide");
                FieldInfo fInPos = Util.FindField(tPortal, "PortalInsidePosition");
                UnityEngine.Object[] pes = UnityEngine.Object.FindObjectsOfType(tPortal);
                sb.AppendLine("  PortalEffect count=" + pes.Length);

                for (int i = 0; i < pes.Length; i++)
                {
                    Component pe = pes[i] as Component;
                    if (pe == null) continue;
                    bool outToOut = false;
                    Transform allRoom = null, goOut = null, inPosTr = null;
                    Collider outCol = null;
                    if (fOutToOut != null) { try { outToOut = (bool)fOutToOut.GetValue(pe); } catch { } }
                    if (fAllRoom != null) { try { allRoom = fAllRoom.GetValue(pe) as Transform; } catch { } }
                    if (fOutCol != null) { try { outCol = fOutCol.GetValue(pe) as Collider; } catch { } }
                    if (fGoOut != null) { try { goOut = fGoOut.GetValue(pe) as Transform; } catch { } }
                    if (fInPos != null) { try { inPosTr = fInPos.GetValue(pe) as Transform; } catch { } }

                    bool has2F = false;
                    try
                    {
                        Transform[] peTrs = pe.GetComponentsInChildren<Transform>(true);
                        for (int k = 0; k < peTrs.Length; k++)
                            if (peTrs[k] != null && peTrs[k].CompareTag("Room_2F")) { has2F = true; break; }
                        if (!has2F && goOut != null)
                        {
                            Transform[] goTrs = goOut.GetComponentsInChildren<Transform>(true);
                            for (int k = 0; k < goTrs.Length; k++)
                                if (goTrs[k] != null && goTrs[k].CompareTag("Room_2F")) { has2F = true; break; }
                        }
                    }
                    catch { }

                    Vector3 outPos = pe.transform.position;
                    if (outCol != null)
                    {
                        outPos = outCol.bounds.center;
                        if (outPos.sqrMagnitude < 0.01f) outPos = outCol.transform.position;
                    }
                    else if (goOut != null)
                    {
                        outPos = goOut.position;
                    }

                    bool hasIn = (inPosTr != null);
                    Vector3 inPos = hasIn ? inPosTr.position : Vector3.zero;
                    float xzDist = hasIn ? XzDist(outPos, inPos) : 0f;

                    int nearTotal = 0, enabledNow = 0, inIndoor = 0, inWr = 0, wrCulled = 0;
                    int unindexedDis = 0, sbCnt = 0, zeroBnd = 0, bDrift = 0;
                    Dictionary<string, int> nearRoots = new Dictionary<string, int>(StringComparer.Ordinal);
                    List<Renderer> anomalySamples = new List<Renderer>(5);

                    if (hasIn)
                    {
                        for (int rIdx = 0; rIdx < worldRens.Count; rIdx++)
                        {
                            Renderer r = worldRens[rIdx];
                            Vector3 tp = r.transform.position;
                            Bounds b = r.bounds;
                            float dTp = XzDist(tp, inPos);
                            float dBc = XzDist(b.center, inPos);
                            if (dTp > 65f && dBc > 65f) continue;
                            if (xzDist > 80f && XzDist(tp, outPos) <= 40f && dBc > 65f) continue;

                            nearTotal++;
                            if (r.enabled) enabledNow++;
                            bool isIn = SceneCuller.IsIndoorObject(r.gameObject.GetInstanceID());
                            if (isIn) inIndoor++;
                            bool isWc, wOrig;
                            Vector3 wPos;
                            float wRad;
                            bool isWr = SceneCuller.TryGetWorldRenInfo(r.GetInstanceID(), out isWc, out wPos, out wRad, out wOrig);
                            if (isWr) inWr++;
                            if (isWc) wrCulled++;
                            if (!r.enabled && !isIn && !isWc) unindexedDis++;
                            if (r.isPartOfStaticBatch) sbCnt++;
                            float bRad = b.extents.magnitude;
                            if (bRad < 0.01f) zeroBnd++;
                            bool drifted = Vector3.Distance(b.center, tp) > bRad + 6f;
                            if (drifted) bDrift++;
                            AddRootCount(nearRoots, r.transform);

                            if (anomalySamples.Count < 5 && (isWr || drifted || !r.enabled))
                                anomalySamples.Add(r);
                        }
                    }

                    bool isAnomaly = (!outToOut && allRoom == null) ||
                                     (inWr > 0 && xzDist > 40f) ||
                                     bDrift > 0 ||
                                     unindexedDis > 5;

                    sb.AppendLine("  [" + i + "]" + (isAnomaly ? " [ANOMALY]" : "") +
                                  " go=" + pe.gameObject.name +
                                  " outToOut=" + outToOut +
                                  " allRoom=" + (allRoom != null ? allRoom.name : "null") +
                                  " has2F=" + has2F +
                                  " out=" + FormatVec3(outPos) +
                                  " in=" + (hasIn ? FormatVec3(inPos) : "null") +
                                  " xzDist=" + xzDist.ToString("F1", CultureInfo.InvariantCulture) +
                                  " near=" + nearTotal + "(en=" + enabledNow + ",in=" + inIndoor + ",wr=" + inWr +
                                  ",wrCull=" + wrCulled + ",unidxDis=" + unindexedDis + ",sb=" + sbCnt +
                                  ",zero=" + zeroBnd + ",drift=" + bDrift + ")" +
                                  " roots=[" + FormatTopRoots(nearRoots, 3) + "]");

                    if (isAnomaly)
                    {
                        for (int sIdx = 0; sIdx < anomalySamples.Count; sIdx++)
                            sb.AppendLine("    sample: " + FormatRendererLine(anomalySamples[sIdx]));
                    }
                }
            }

            // Section B: MovieEventCube (SetTransform) & MoveScenes Audit
            sb.AppendLine("--- Section B: MovieEventCube(SetTransform) & MoveScenes ---");
            Type tMovieCube = Util.Find("MovieEventCube");
            if (tMovieCube != null)
            {
                FieldInfo fEType = Util.FindField(tMovieCube, "eType");
                FieldInfo fVPos = Util.FindField(tMovieCube, "vPos");
                UnityEngine.Object[] cubes = UnityEngine.Object.FindObjectsOfType(tMovieCube);
                int setTransCnt = 0;
                for (int i = 0; i < cubes.Length; i++)
                {
                    Component c = cubes[i] as Component;
                    if (c == null) continue;
                    string modeStr = "";
                    try { object ev = fEType != null ? fEType.GetValue(c) : null; if (ev != null) modeStr = ev.ToString(); } catch { }
                    if (!string.Equals(modeStr, "SetTransform", StringComparison.OrdinalIgnoreCase)) continue;
                    setTransCnt++;

                    Vector3 trigPos = c.transform.position;
                    Vector3 vPos = Vector3.zero;
                    if (fVPos != null) { try { object vp = fVPos.GetValue(c); if (vp is Vector3) vPos = (Vector3)vp; } catch { } }
                    float dist = XzDist(trigPos, vPos);

                    int nearTotal = 0, inIndoor = 0, inWr = 0, bDrift = 0;
                    for (int rIdx = 0; rIdx < worldRens.Count; rIdx++)
                    {
                        Renderer r = worldRens[rIdx];
                        Vector3 tp = r.transform.position;
                        Bounds b = r.bounds;
                        if (XzDist(tp, vPos) > 65f && XzDist(b.center, vPos) > 65f) continue;
                        if (dist > 80f && XzDist(tp, trigPos) <= 40f && XzDist(b.center, vPos) > 65f) continue;
                        nearTotal++;
                        if (SceneCuller.IsIndoorObject(r.gameObject.GetInstanceID())) inIndoor++;
                        bool isWc, wOrig; Vector3 wPos; float wRad;
                        if (SceneCuller.TryGetWorldRenInfo(r.GetInstanceID(), out isWc, out wPos, out wRad, out wOrig)) inWr++;
                        if (Vector3.Distance(b.center, tp) > b.extents.magnitude + 6f) bDrift++;
                    }
                    sb.AppendLine("  SetTransform go=" + c.gameObject.name +
                                  " trig=" + FormatVec3(trigPos) +
                                  " vPos=" + FormatVec3(vPos) +
                                  " xzDist=" + dist.ToString("F1", CultureInfo.InvariantCulture) +
                                  " near=" + nearTotal + "(in=" + inIndoor + ",wr=" + inWr + ",drift=" + bDrift + ")");
                }
                if (setTransCnt == 0) sb.AppendLine("  SetTransform count=0");
            }
            Type tMoveScenes = Util.Find("MoveScenes");
            if (tMoveScenes != null)
            {
                FieldInfo fTarget = Util.FindField(tMoveScenes, "m_strScenesName");
                UnityEngine.Object[] ms = UnityEngine.Object.FindObjectsOfType(tMoveScenes);
                List<string> targets = new List<string>();
                for (int i = 0; i < ms.Length; i++)
                {
                    Component c = ms[i] as Component;
                    if (c == null) continue;
                    string tgt = "";
                    try { tgt = (fTarget != null ? fTarget.GetValue(c) as string : "") ?? ""; } catch { }
                    tgt = tgt.Trim();
                    if (tgt.Length > 0 && !targets.Contains(tgt)) targets.Add(tgt);
                }
                sb.AppendLine("  MoveScenes count=" + ms.Length + " targets=[" + string.Join(", ", targets.ToArray()) + "]");
            }

            // Section C: Whole-Scene Renderer.bounds Drift & StaticBatch Audit
            sb.AppendLine("--- Section C: Bounds Drift & StaticBatch Audit ---");
            int totRen = worldRens.Count, enRen = 0, sbRen = 0, zeroRen = 0, wrCnt = 0, wrDriftCnt = 0, wrZeroCnt = 0;
            float maxDrift = 0f;
            List<DriftSample> driftSamples = new List<DriftSample>();
            for (int i = 0; i < worldRens.Count; i++)
            {
                Renderer r = worldRens[i];
                if (r.enabled) enRen++;
                if (r.isPartOfStaticBatch) sbRen++;
                Bounds b = r.bounds;
                float bRad = b.extents.magnitude;
                if (bRad < 0.01f) zeroRen++;
                bool wCulled, wOrig;
                Vector3 wPos;
                float wRad;
                if (SceneCuller.TryGetWorldRenInfo(r.GetInstanceID(), out wCulled, out wPos, out wRad, out wOrig))
                {
                    wrCnt++;
                    if (wRad < 0.01f) wrZeroCnt++;
                    float drift = Vector3.Distance(wPos, r.transform.position);
                    if (drift > maxDrift) maxDrift = drift;
                    if (drift > wRad + 6f)
                    {
                        wrDriftCnt++;
                        DriftSample ds;
                        ds.Name = r.gameObject.name;
                        ds.RootName = (r.transform.root != null ? r.transform.root.name : "-");
                        ds.StaticBatch = r.isPartOfStaticBatch;
                        ds.Layer = r.gameObject.layer;
                        ds.TrPos = r.transform.position;
                        ds.WrPos = wPos;
                        ds.WrRad = wRad;
                        ds.Drift = drift;
                        ds.Culled = wCulled;
                        driftSamples.Add(ds);
                    }
                }
            }
            sb.AppendLine("  Summary: total=" + totRen + " enabled=" + enRen + " staticBatch=" + sbRen +
                          " zeroBounds=" + zeroRen + " inWorldRen=" + wrCnt +
                          " worldDrift=" + wrDriftCnt + " worldZeroBounds=" + wrZeroCnt +
                          " maxDrift=" + maxDrift.ToString("F2", CultureInfo.InvariantCulture));
            if (driftSamples.Count > 0)
            {
                driftSamples.Sort(delegate(DriftSample a, DriftSample b) { return b.Drift.CompareTo(a.Drift); });
                int showN = Math.Min(8, driftSamples.Count);
                for (int i = 0; i < showN; i++)
                {
                    DriftSample ds = driftSamples[i];
                    sb.AppendLine("  drift[" + i + "]: " + ds.Name +
                                  " root=" + ds.RootName +
                                  " sb=" + ds.StaticBatch +
                                  " L" + ds.Layer +
                                  " trPos=" + FormatVec3(ds.TrPos) +
                                  " wrPos=" + FormatVec3(ds.WrPos) +
                                  " wrRad=" + ds.WrRad.ToString("F2", CultureInfo.InvariantCulture) +
                                  " drift=" + ds.Drift.ToString("F2", CultureInfo.InvariantCulture) +
                                  " culled=" + ds.Culled);
                }
            }

            // Section D: Disconnected Spatial Cluster Scan (100m XZ Grid)
            sb.AppendLine("--- Section D: Disconnected Spatial Cluster Scan (100m Grid) ---");
            Dictionary<long, List<Renderer>> gridBuckets = new Dictionary<long, List<Renderer>>();
            List<ClusterCell> allCells = new List<ClusterCell>();
            for (int i = 0; i < worldRens.Count; i++)
            {
                Renderer r = worldRens[i];
                if (!(r is MeshRenderer)) continue;
                Vector3 tp = r.transform.position;
                int gx = Mathf.FloorToInt(tp.x / 100f);
                int gz = Mathf.FloorToInt(tp.z / 100f);
                long key = (((long)gx) << 32) ^ (uint)gz;
                List<Renderer> list;
                if (!gridBuckets.TryGetValue(key, out list))
                {
                    list = new List<Renderer>();
                    gridBuckets[key] = list;
                    ClusterCell cc;
                    cc.X = gx;
                    cc.Z = gz;
                    allCells.Add(cc);
                }
                list.Add(r);
            }

            HashSet<long> visitedCells = new HashSet<long>();
            List<List<Renderer>> components = new List<List<Renderer>>();
            for (int i = 0; i < allCells.Count; i++)
            {
                ClusterCell start = allCells[i];
                long startKey = (((long)start.X) << 32) ^ (uint)start.Z;
                if (visitedCells.Contains(startKey)) continue;

                visitedCells.Add(startKey);
                Queue<ClusterCell> q = new Queue<ClusterCell>();
                q.Enqueue(start);
                List<Renderer> comp = new List<Renderer>();

                while (q.Count > 0)
                {
                    ClusterCell cur = q.Dequeue();
                    long cKey = (((long)cur.X) << 32) ^ (uint)cur.Z;
                    List<Renderer> bucket;
                    if (gridBuckets.TryGetValue(cKey, out bucket))
                        comp.AddRange(bucket);

                    for (int dx = -1; dx <= 1; dx++)
                    {
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            if (dx == 0 && dz == 0) continue;
                            ClusterCell nb;
                            nb.X = cur.X + dx;
                            nb.Z = cur.Z + dz;
                            long nbKey = (((long)nb.X) << 32) ^ (uint)nb.Z;
                            if (!visitedCells.Contains(nbKey) && gridBuckets.ContainsKey(nbKey))
                            {
                                visitedCells.Add(nbKey);
                                q.Enqueue(nb);
                            }
                        }
                    }
                }
                components.Add(comp);
            }

            components.Sort(delegate(List<Renderer> a, List<Renderer> b) { return b.Count.CompareTo(a.Count); });
            if (components.Count > 0)
            {
                int mainTotal = components[0].Count;
                Vector3 mMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                Vector3 mMax = new Vector3(float.MinValue, float.MinValue, float.MinValue);
                for (int k = 0; k < components[0].Count; k++)
                {
                    Vector3 tp = components[0][k].transform.position;
                    mMin = Vector3.Min(mMin, tp);
                    mMax = Vector3.Max(mMax, tp);
                }
                sb.AppendLine("  MainCluster: count=" + mainTotal + " bbox=" + FormatVec3(mMin) + ".." + FormatVec3(mMax));

                int secondaryShown = 0;
                for (int cIdx = 1; cIdx < components.Count; cIdx++)
                {
                    List<Renderer> comp = components[cIdx];
                    if (comp.Count < 5) continue;
                    secondaryShown++;

                    Vector3 cMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                    Vector3 cMax = new Vector3(float.MinValue, float.MinValue, float.MinValue);
                    int inIndoor = 0, inWr = 0, wrCulled = 0, bDrift = 0;
                    Dictionary<string, int> roots = new Dictionary<string, int>(StringComparer.Ordinal);
                    for (int k = 0; k < comp.Count; k++)
                    {
                        Renderer r = comp[k];
                        Vector3 tp = r.transform.position;
                        cMin = Vector3.Min(cMin, tp);
                        cMax = Vector3.Max(cMax, tp);
                        if (SceneCuller.IsIndoorObject(r.gameObject.GetInstanceID())) inIndoor++;
                        bool isWc, wOrig; Vector3 wPos; float wRad;
                        if (SceneCuller.TryGetWorldRenInfo(r.GetInstanceID(), out isWc, out wPos, out wRad, out wOrig)) inWr++;
                        if (isWc) wrCulled++;
                        Bounds b = r.bounds;
                        if (Vector3.Distance(b.center, tp) > b.extents.magnitude + 6f) bDrift++;
                        AddRootCount(roots, r.transform);
                    }
                    bool uncovered = inIndoor < (comp.Count / 2);
                    sb.AppendLine("  Cluster[" + cIdx + "]" + (uncovered ? " [UNCOVERED_CLUSTER]" : "") +
                                  " count=" + comp.Count +
                                  " bbox=" + FormatVec3(cMin) + ".." + FormatVec3(cMax) +
                                  " in=" + inIndoor + " wr=" + inWr + " wrCull=" + wrCulled + " drift=" + bDrift +
                                  " roots=[" + FormatTopRoots(roots, 3) + "]");
                }
                if (secondaryShown == 0) sb.AppendLine("  SecondaryClusters(>=5): 0");
            }
            else
            {
                sb.AppendLine("  No MeshRenderers found");
            }

            return sb.ToString();
        }

        static string AuditTargetFilter(string filter, Type tUiDrawCall, Type tUiWidget)
        {
            UnityEngine.Object[] allGos = Resources.FindObjectsOfTypeAll(typeof(GameObject));
            List<GameObject> exact = new List<GameObject>();
            List<GameObject> partial = new List<GameObject>();
            for (int i = 0; i < allGos.Length; i++)
            {
                GameObject go = allGos[i] as GameObject;
                if (go == null || go.hideFlags != HideFlags.None) continue;
                string n = go.name ?? "";
                if (string.Equals(n, filter, StringComparison.OrdinalIgnoreCase)) exact.Add(go);
                else if (n.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0) partial.Add(go);
            }
            List<GameObject> matches = exact.Count > 0 ? exact : partial;
            matches.Sort(delegate(GameObject a, GameObject b)
            {
                int actCmp = b.activeInHierarchy.CompareTo(a.activeInHierarchy);
                if (actCmp != 0) return actCmp;
                return b.GetComponentsInChildren<Renderer>(true).Length.CompareTo(a.GetComponentsInChildren<Renderer>(true).Length);
            });

            if (matches.Count == 0) return "audit filter '" + filter + "': no matching GameObject";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== PerfBoost Target Audit ('" + filter + "', matched=" + matches.Count + ") ===");
            int lim = Math.Min(4, matches.Count);
            for (int m = 0; m < lim; m++)
            {
                GameObject root = matches[m];
                Renderer[] rens = root.GetComponentsInChildren<Renderer>(true);
                int total = rens.Length, en = 0, act = 0, sbCnt = 0, zeroB = 0, driftCnt = 0;
                int inIndoor = 0, inWr = 0, wrCulled = 0, unidxDis = 0;
                for (int i = 0; i < rens.Length; i++)
                {
                    Renderer r = rens[i];
                    if (r == null) continue;
                    if (r.enabled) en++;
                    if (r.gameObject.activeInHierarchy) act++;
                    if (r.isPartOfStaticBatch) sbCnt++;
                    Bounds b = r.bounds;
                    float bRad = b.extents.magnitude;
                    if (bRad < 0.01f) zeroB++;
                    if (Vector3.Distance(b.center, r.transform.position) > bRad + 6f) driftCnt++;
                    bool isIn = SceneCuller.IsIndoorObject(r.gameObject.GetInstanceID());
                    if (isIn) inIndoor++;
                    bool isWc, wOrig; Vector3 wPos; float wRad;
                    bool isWr = SceneCuller.TryGetWorldRenInfo(r.GetInstanceID(), out isWc, out wPos, out wRad, out wOrig);
                    if (isWr) inWr++;
                    if (isWc) wrCulled++;
                    if (!r.enabled && !isIn && !isWc) unidxDis++;
                }

                sb.AppendLine("Root[" + m + "]: " + root.name +
                              " active=" + root.activeSelf + "/" + root.activeInHierarchy +
                              " total=" + total + " en=" + en + " act=" + act +
                              " sb=" + sbCnt + " zeroBounds=" + zeroB + " drift=" + driftCnt +
                              " inIndoor=" + inIndoor + " inWorldRen=" + inWr +
                              " worldCulled=" + wrCulled + " unindexedDisabled=" + unidxDis);

                int showR = Math.Min(35, rens.Length);
                for (int i = 0; i < showR; i++)
                {
                    if (rens[i] != null)
                        sb.AppendLine("  [" + i + "] " + FormatRendererLine(rens[i]));
                }
            }
            return sb.ToString();
        }

        static Component ResolvePortalEffect(string query, out int matchedIdx, out Transform allRoomTr)
        {
            matchedIdx = -1;
            allRoomTr = null;
            Type tPortal = Util.Find("PortalEffect");
            if (tPortal == null) return null;
            FieldInfo fAllRoom = Util.FindField(tPortal, "AllRoomThing");
            UnityEngine.Object[] all = UnityEngine.Object.FindObjectsOfType(tPortal);
            if (all == null || all.Length == 0) return null;

            int idxParsed;
            if (int.TryParse((query ?? "").Trim(), out idxParsed))
            {
                if (idxParsed >= 0 && idxParsed < all.Length)
                {
                    Component c = all[idxParsed] as Component;
                    if (c != null)
                    {
                        matchedIdx = idxParsed;
                        if (fAllRoom != null) { try { allRoomTr = fAllRoom.GetValue(c) as Transform; } catch { } }
                        return c;
                    }
                }
                return null;
            }

            string q = (query ?? "").Trim();
            for (int i = 0; i < all.Length; i++)
            {
                Component c = all[i] as Component;
                if (c == null) continue;
                Transform ar = null;
                if (fAllRoom != null) { try { ar = fAllRoom.GetValue(c) as Transform; } catch { } }
                if (string.Equals(c.gameObject.name, q, StringComparison.OrdinalIgnoreCase) ||
                    (ar != null && string.Equals(ar.name, q, StringComparison.OrdinalIgnoreCase)))
                {
                    matchedIdx = i;
                    allRoomTr = ar;
                    return c;
                }
            }
            for (int i = 0; i < all.Length; i++)
            {
                Component c = all[i] as Component;
                if (c == null) continue;
                Transform ar = null;
                if (fAllRoom != null) { try { ar = fAllRoom.GetValue(c) as Transform; } catch { } }
                if ((c.gameObject.name ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (ar != null && (ar.name ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    matchedIdx = i;
                    allRoomTr = ar;
                    return c;
                }
            }
            return null;
        }

        public static string EnterPortal(string query)
        {
            Type tPortal = Util.Find("PortalEffect");
            if (tPortal == null) return "PortalEffect type not found";
            int idx;
            Transform allRoom;
            Component pe = ResolvePortalEffect(query, out idx, out allRoom);
            if (pe == null) return "no PortalEffect matching '" + query + "'";
            MethodInfo mi = Util.MethodByArity(tPortal, "GoIntoHouse", 0);
            if (mi == null) return "GoIntoHouse() method not found";
            mi.Invoke(pe, null);

            Vector3 pPos = Vector3.zero;
            try
            {
                GameObject player = GameObject.FindGameObjectWithTag("Player");
                if (player != null) pPos = player.transform.position;
            }
            catch { }
            bool houseInside = false;
            Type tGg = Util.Find("GameGlobal") ?? Util.Find("Heluo.Wulin.GameGlobal");
            if (tGg != null)
            {
                FieldInfo fH = Util.FindField(tGg, "m_bHouseInside");
                try { if (fH != null) houseInside = (bool)fH.GetValue(null); } catch { }
            }
            return "entered [" + idx + "] " + pe.gameObject.name +
                   " (allRoom=" + (allRoom != null ? allRoom.name : "null") + ")" +
                   " player=" + FormatVec3(pPos) + " houseInside=" + houseInside;
        }

        public static string ExitPortal(string query)
        {
            Type tPortal = Util.Find("PortalEffect");
            if (tPortal == null) return "PortalEffect type not found";
            int idx;
            Transform allRoom;
            Component pe = ResolvePortalEffect(query, out idx, out allRoom);
            if (pe == null) return "no PortalEffect matching '" + query + "'";
            MethodInfo mi = Util.MethodByArity(tPortal, "GoOutSideNull", 0);
            if (mi == null) return "GoOutSideNull() method not found";
            mi.Invoke(pe, null);

            Vector3 pPos = Vector3.zero;
            try
            {
                GameObject player = GameObject.FindGameObjectWithTag("Player");
                if (player != null) pPos = player.transform.position;
            }
            catch { }
            bool houseInside = false;
            Type tGg = Util.Find("GameGlobal") ?? Util.Find("Heluo.Wulin.GameGlobal");
            if (tGg != null)
            {
                FieldInfo fH = Util.FindField(tGg, "m_bHouseInside");
                try { if (fH != null) houseInside = (bool)fH.GetValue(null); } catch { }
            }
            return "exited [" + idx + "] " + pe.gameObject.name +
                   " (allRoom=" + (allRoom != null ? allRoom.name : "null") + ")" +
                   " player=" + FormatVec3(pPos) + " houseInside=" + houseInside;
        }
    }
}
