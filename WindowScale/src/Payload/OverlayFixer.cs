// OverlayFixer.cs - fixes world-to-NGUI overlay projection under WindowScale letterbox.
//
// Root cause in Assembly-CSharp (verified via live IL):
//   Battle HP bars (UINGUIOverlay.Update), battle damage/crit/effect popups
//   (UINGUIOverlay+<DamageOverlayRoutine>), battle hover box (OnHoverTileEnter),
//   and overworld NPC speech/talk bubbles (UIStringOverlay.Update/SetTalkImage/SetTalkForm)
//   all project world coordinates via:
//     localPos = worldCam.WorldToScreenPoint(worldPos) * uiRoot.pixelSizeAdjustment [+ offset]
//   Under WindowScale letterboxing (Camera.rect != (0,0,1,1)):
//     1) WorldToScreenPoint includes the black-bar origin offset (pixelRect.x, pixelRect.y).
//     2) UIRoot.pixelSizeAdjustment divides activeHeight by Screen.height instead of the
//        letterboxed camera's pixelHeight.
//
// Fix: in Driver.LateUpdate (after all game Update/Coroutine writes for the frame),
// remap those overlay localPositions into the letterboxed UI viewport's design space.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace WindowScale
{
    public static class OverlayFixer
    {
        static bool typesLookedUp;

        static Type tGameGlobal;
        static FieldInfo fGlobalBattle;
        static string stringSearchedScene = "";
        static bool stringMissingInScene;

        static Type tUiRoot;
        static PropertyInfo pRootActiveHeight;
        static PropertyInfo pRootPsa;

        static Type tUiNgOverlay;
        static FieldInfo fShowUnitOverlay;
        static FieldInfo fUnitOverlays;
        static FieldInfo fUoOffset;
        static FieldInfo fDmgOverlayObj;
        static FieldInfo fHoverObject;

        static Type tUnitOverlay;
        static FieldInfo fUoUnit;
        static FieldInfo fUoRootT;

        static Type tUnitTb;
        static FieldInfo fUnitThisT;

        static Type tCamControl;
        static MethodInfo mGetActiveCamera;

        static Type tUiStringOverlay;
        static FieldInfo fOverlayList;
        static FieldInfo fGoBaseOverlay;
        static FieldInfo fGoOneLineOverlay;
        static FieldInfo fGoTalkOverlay;

        static Type tGameObjPlusOverlay;
        static FieldInfo fGoActor;
        static FieldInfo fGoOverlay;

        static Type tUiCursor;
        static FieldInfo fCursorInstance;
        static FieldInfo fCursorCam;
        static FieldInfo fCursorTrans;

        static Component cachedBattleOverlay;
        static float nextBattleScan;
        static Component cachedStringOverlay;
        static float nextStringScan;

        static readonly Dictionary<Transform, Vector3> correctedCache = new Dictionary<Transform, Vector3>();
        static readonly List<Transform> deadKeys = new List<Transform>();
        static readonly HashSet<GameObject> activeListOverlays = new HashSet<GameObject>();
        static int pruneCounter;

        // Diagnostics for ws overlays / ws status
        public static int LastHpBarsFixed;
        public static int LastBattleEffectsFixed;
        public static int LastHoverFixed;
        public static int LastStringListFixed;
        public static int LastTalkClonesFixed;
        static bool errBattleLogged;
        static bool errStringLogged;
        static bool errCursorLogged;

        static void EnsureTypes()
        {
            if (typesLookedUp) return;
            typesLookedUp = true;

            tGameGlobal = Util.Find("GameGlobal") ?? Util.Find("Heluo.Wulin.GameGlobal");
            if (tGameGlobal != null)
                fGlobalBattle = Util.FindField(tGameGlobal, "m_bBattle");

            tUiRoot = Ngui.T("UIRoot");
            if (tUiRoot != null)
            {
                pRootActiveHeight = tUiRoot.GetProperty("activeHeight", Util.All);
                pRootPsa = tUiRoot.GetProperty("pixelSizeAdjustment", Util.All);
            }

            tUiNgOverlay = Util.Find("UINGUIOverlay");
            if (tUiNgOverlay != null)
            {
                fShowUnitOverlay = Util.FindField(tUiNgOverlay, "showUnitOverlay");
                fUnitOverlays = Util.FindField(tUiNgOverlay, "unitOverlays");
                fUoOffset = Util.FindField(tUiNgOverlay, "uoOffset");
                fDmgOverlayObj = Util.FindField(tUiNgOverlay, "dmgOverlayObject");
                fHoverObject = Util.FindField(tUiNgOverlay, "hoverObject");
            }

            tUnitOverlay = Util.Find("UnitOverlay");
            if (tUnitOverlay != null)
            {
                fUoUnit = Util.FindField(tUnitOverlay, "unit");
                fUoRootT = Util.FindField(tUnitOverlay, "rootT");
            }

            tUnitTb = Util.Find("UnitTB");
            if (tUnitTb != null)
                fUnitThisT = Util.FindField(tUnitTb, "thisT");

            tCamControl = Util.Find("CameraControl");
            if (tCamControl != null)
                mGetActiveCamera = tCamControl.GetMethod("GetActiveCamera", Util.All);

            tUiStringOverlay = Util.Find("UIStringOverlay");
            if (tUiStringOverlay != null)
            {
                fOverlayList = Util.FindField(tUiStringOverlay, "overlayList");
                fGoBaseOverlay = Util.FindField(tUiStringOverlay, "goBaseOverlay");
                fGoOneLineOverlay = Util.FindField(tUiStringOverlay, "goOneLineOverlay");
                fGoTalkOverlay = Util.FindField(tUiStringOverlay, "goTalkOverlay");
            }

            tGameObjPlusOverlay = Util.Find("GameObjPlusOverlay");
            if (tGameObjPlusOverlay != null)
            {
                fGoActor = Util.FindField(tGameObjPlusOverlay, "goActor");
                fGoOverlay = Util.FindField(tGameObjPlusOverlay, "goOverlay");
            }

            tUiCursor = Ngui.T("UICursor");
            if (tUiCursor != null)
            {
                fCursorInstance = Util.FindField(tUiCursor, "instance");
                fCursorCam = Util.FindField(tUiCursor, "uiCamera");
                fCursorTrans = Util.FindField(tUiCursor, "mTrans");
            }
        }

        public static void ClearCache()
        {
            correctedCache.Clear();
            activeListOverlays.Clear();
            cachedBattleOverlay = null;
            cachedStringOverlay = null;
            stringSearchedScene = "";
            stringMissingInScene = false;
            LastHpBarsFixed = 0;
            LastBattleEffectsFixed = 0;
            LastHoverFixed = 0;
            LastStringListFixed = 0;
            LastTalkClonesFixed = 0;
        }

        public static void LateUpdateFix()
        {
            if (!Engine.IsApplied) return;
            Rect r = Engine.LastRect;
            if (Mathf.Abs(r.x) < 1e-4f && Mathf.Abs(r.y) < 1e-4f &&
                Mathf.Abs(r.width - 1f) < 1e-4f && Mathf.Abs(r.height - 1f) < 1e-4f)
            {
                LastHpBarsFixed = 0;
                LastBattleEffectsFixed = 0;
                LastHoverFixed = 0;
                LastStringListFixed = 0;
                LastTalkClonesFixed = 0;
                return;
            }

            EnsureTypes();

            pruneCounter++;
            if (pruneCounter >= 60 || correctedCache.Count > 48)
            {
                pruneCounter = 0;
                PruneDeadEntries();
            }

            FixBattleOverlays();
            FixStringOverlays();
            FixCursor();
        }

        static void PruneDeadEntries()
        {
            if (correctedCache.Count == 0) return;
            deadKeys.Clear();
            foreach (KeyValuePair<Transform, Vector3> kv in correctedCache)
            {
                if (kv.Key == null) deadKeys.Add(kv.Key);
            }
            for (int i = 0; i < deadKeys.Count; i++)
                correctedCache.Remove(deadKeys[i]);
            deadKeys.Clear();
        }

        static Component FindCachedComponent(ref Component cached, ref float nextScan, Type t, float interval)
        {
            if (cached != null) return cached;
            if (t == null) return null;
            float now = Time.realtimeSinceStartup;
            if (now < nextScan) return null;
            nextScan = now + interval;
            try { cached = UnityEngine.Object.FindObjectOfType(t) as Component; }
            catch { cached = null; }
            return cached;
        }

        static Camera FindCameraForTransform(Transform t)
        {
            for (Transform p = t; p != null; p = p.parent)
            {
                Camera c = p.GetComponent<Camera>();
                if (c != null) return c;
            }
            if (t != null && t.root != null)
                return t.root.GetComponentInChildren<Camera>();
            return null;
        }

        static int GetActiveHeight(Component uiRoot)
        {
            if (uiRoot != null && pRootActiveHeight != null)
            {
                try
                {
                    object v = pRootActiveHeight.GetValue(uiRoot, null);
                    if (v is int && (int)v > 0) return (int)v;
                }
                catch { }
            }
            return 1080;
        }

        static float GetPixelSizeAdjustment(Component uiRoot)
        {
            if (uiRoot != null && pRootPsa != null)
            {
                try
                {
                    object v = pRootPsa.GetValue(uiRoot, null);
                    if (v is float && (float)v > 1e-6f) return (float)v;
                }
                catch { }
            }
            return Screen.height > 0 ? (1080f / Screen.height) : 1f;
        }

        static void GetViewportDesignSize(Camera uiCam, Component uiRoot, out float designW, out float designH)
        {
            int ah = GetActiveHeight(uiRoot);
            float ortho = (uiCam != null && uiCam.orthographic && uiCam.orthographicSize > 1e-4f) ? uiCam.orthographicSize : 1f;
            designH = ah * ortho;
            float aspect = (uiCam != null && uiCam.pixelHeight > 1f) ? (uiCam.pixelWidth / uiCam.pixelHeight) : Engine.Aspect;
            designW = designH * aspect;
        }

        static Vector3 CorrectRawPos(Vector3 raw, Vector3 offset, float psaWrong, Rect worldPr, float designW, float designH)
        {
            if (psaWrong <= 1e-6f || worldPr.width <= 1f || worldPr.height <= 1f) return raw;
            float spX = (raw.x - offset.x) / psaWrong;
            float spY = (raw.y - offset.y) / psaWrong;
            float vpX = (spX - worldPr.x) / worldPr.width;
            float vpY = (spY - worldPr.y) / worldPr.height;
            return new Vector3(vpX * designW + offset.x, vpY * designH + offset.y, raw.z);
        }

        static bool ApplyIdempotent(Transform t, Vector3 offset, float psaWrong, Rect worldPr, float designW, float designH)
        {
            if (t == null) return false;
            Vector3 cur = t.localPosition;
            Vector3 prev;
            if (correctedCache.TryGetValue(t, out prev) && (cur - prev).sqrMagnitude < 1e-4f)
                return true;

            Vector3 fixedPos = CorrectRawPos(cur, offset, psaWrong, worldPr, designW, designH);
            t.localPosition = fixedPos;
            correctedCache[t] = fixedPos;
            return true;
        }

        static Camera GetBattleActiveCamera()
        {
            if (mGetActiveCamera == null) return null;
            try { return mGetActiveCamera.Invoke(null, null) as Camera; }
            catch { return null; }
        }

        static void FixBattleOverlays()
        {
            LastHpBarsFixed = 0;
            LastBattleEffectsFixed = 0;
            LastHoverFixed = 0;

            bool inBattle = false;
            if (fGlobalBattle != null)
            {
                try { inBattle = (bool)fGlobalBattle.GetValue(null); } catch { }
            }
            if (!inBattle)
            {
                if ((object)cachedBattleOverlay != null) cachedBattleOverlay = null;
                return;
            }

            Component ov = FindCachedComponent(ref cachedBattleOverlay, ref nextBattleScan, tUiNgOverlay, 0.35f);
            if (ov == null || !ov.gameObject.activeInHierarchy) return;

            try
            {
                Camera worldCam = GetBattleActiveCamera();
                if (worldCam == null) return;

                Transform ovRootTr = ov.transform.root;
                Component uiRoot = (ovRootTr != null && tUiRoot != null) ? ovRootTr.GetComponent(tUiRoot) : null;
                Camera mainUiCam = FindCameraForTransform(ov.transform);
                float designW, designH;
                GetViewportDesignSize(mainUiCam, uiRoot, out designW, out designH);
                float psaWrong = GetPixelSizeAdjustment(uiRoot);
                Rect worldPr = worldCam.pixelRect;

                // 1a. Battle unit HP bars (UINGUIOverlay.Update)
                bool showHp = fShowUnitOverlay != null && (bool)fShowUnitOverlay.GetValue(ov);
                if (showHp && fUnitOverlays != null && fUoUnit != null && fUoRootT != null && fUnitThisT != null)
                {
                    IList list = fUnitOverlays.GetValue(ov) as IList;
                    if (list != null)
                    {
                        Vector3 offset = fUoOffset != null ? (Vector3)fUoOffset.GetValue(ov) : Vector3.zero;
                        for (int i = 0; i < list.Count; i++)
                        {
                            object item = list[i];
                            if (item == null) continue;
                            UnityEngine.Object unitObj = fUoUnit.GetValue(item) as UnityEngine.Object;
                            if (unitObj == null) continue;
                            Transform unitT = fUnitThisT.GetValue(unitObj) as Transform;
                            Transform barT = fUoRootT.GetValue(item) as Transform;
                            if (unitT == null || barT == null) continue;

                            Vector3 vp = worldCam.WorldToViewportPoint(unitT.position);
                            Vector3 cur = barT.localPosition;
                            barT.localPosition = new Vector3(vp.x * designW + offset.x, vp.y * designH + offset.y, cur.z);
                            LastHpBarsFixed++;
                        }
                    }
                }

                // 1b. Floating battle numbers/labels (DamageOverlayRoutine: damage/heal/poison/miss/crit/counter/combo/stun)
                GameObject dmgTpl = fDmgOverlayObj != null ? fDmgOverlayObj.GetValue(ov) as GameObject : null;
                Transform effAnchor = dmgTpl != null ? dmgTpl.transform.parent : null;
                if (effAnchor != null)
                {
                    Camera effCam = FindCameraForTransform(effAnchor);
                    float effW, effH;
                    GetViewportDesignSize(effCam != null ? effCam : mainUiCam, uiRoot, out effW, out effH);

                    int count = effAnchor.childCount;
                    for (int i = 0; i < count; i++)
                    {
                        Transform child = effAnchor.GetChild(i);
                        if (child == null) continue;
                        GameObject go = child.gameObject;
                        if (go == null || !go.activeSelf || go == dmgTpl) continue;
                        if (ApplyIdempotent(child, Vector3.zero, psaWrong, worldPr, effW, effH))
                            LastBattleEffectsFixed++;
                    }
                }

                // 1c. Walkable tile hover AP box (UINGUIOverlay.OnHoverTileEnter; offset = (-40, 40, 0))
                GameObject hoverObj = fHoverObject != null ? fHoverObject.GetValue(ov) as GameObject : null;
                if (hoverObj != null && hoverObj.activeInHierarchy)
                {
                    if (ApplyIdempotent(hoverObj.transform, new Vector3(-40f, 40f, 0f), psaWrong, worldPr, designW, designH))
                        LastHoverFixed = 1;
                }
            }
            catch (Exception e)
            {
                if (!errBattleLogged)
                {
                    errBattleLogged = true;
                    Errors.Record("overlay.battle", e);
                    Log.Line("OverlayFixer battle ERR: " + e.GetType().Name + ": " + e.Message);
                }
            }
        }

        static void FixStringOverlays()
        {
            LastStringListFixed = 0;
            LastTalkClonesFixed = 0;

            if (cachedStringOverlay == null && tUiStringOverlay != null)
            {
                string sc = "";
                try { sc = Application.loadedLevelName ?? ""; } catch { }
                if (stringMissingInScene && string.Equals(sc, stringSearchedScene, StringComparison.Ordinal))
                    return;

                Transform ur = Util.UiRootTransform();
                if (ur != null)
                {
                    int n = ur.childCount;
                    for (int i = 0; i < n; i++)
                    {
                        Component c = ur.GetChild(i).GetComponent(tUiStringOverlay);
                        if (c != null) { cachedStringOverlay = c; break; }
                    }
                    if (cachedStringOverlay == null)
                        cachedStringOverlay = ur.GetComponentInChildren(tUiStringOverlay);
                    if (cachedStringOverlay == null)
                    {
                        stringSearchedScene = sc;
                        stringMissingInScene = true;
                        return;
                    }
                    stringMissingInScene = false;
                }
            }

            Component so = FindCachedComponent(ref cachedStringOverlay, ref nextStringScan, tUiStringOverlay, 0.5f);
            if (so == null || !so.gameObject.activeInHierarchy) return;

            Camera mainCam = Camera.main;
            if (mainCam == null || !mainCam.gameObject.activeSelf) return;

            try
            {
                Transform soRootTr = so.transform.root;
                Component uiRoot = (soRootTr != null && tUiRoot != null) ? soRootTr.GetComponent(tUiRoot) : null;
                Camera uiCam = FindCameraForTransform(so.transform);
                float designW, designH;
                GetViewportDesignSize(uiCam, uiRoot, out designW, out designH);
                float psaWrong = GetPixelSizeAdjustment(uiRoot);
                Rect worldPr = mainCam.pixelRect;

                activeListOverlays.Clear();

                // 2a. Continuous per-frame NPC overhead chatter (UIStringOverlay.Update)
                IList list = fOverlayList != null ? fOverlayList.GetValue(so) as IList : null;
                if (list != null && fGoActor != null && fGoOverlay != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        object item = list[i];
                        if (item == null) continue;
                        GameObject actor = fGoActor.GetValue(item) as GameObject;
                        GameObject overlay = fGoOverlay.GetValue(item) as GameObject;
                        if (actor == null || overlay == null) continue;

                        activeListOverlays.Add(overlay);
                        Vector3 wp = actor.transform.position;
                        wp.y += 2f;
                        Vector3 vp = mainCam.WorldToViewportPoint(wp);
                        Transform ot = overlay.transform;
                        Vector3 cur = ot.localPosition;
                        ot.localPosition = new Vector3(vp.x * designW, vp.y * designH, cur.z);
                        LastStringListFixed++;
                    }
                }

                // 2b. One-shot cutscene / talk overhead icons & forms (SetTalkImage / SetTalkForm)
                GameObject baseTpl = fGoBaseOverlay != null ? fGoBaseOverlay.GetValue(so) as GameObject : null;
                GameObject oneLineTpl = fGoOneLineOverlay != null ? fGoOneLineOverlay.GetValue(so) as GameObject : null;
                GameObject talkTpl = fGoTalkOverlay != null ? fGoTalkOverlay.GetValue(so) as GameObject : null;
                Transform anchorParent = baseTpl != null ? baseTpl.transform.parent : null;
                if (anchorParent != null)
                {
                    int count = anchorParent.childCount;
                    for (int i = 0; i < count; i++)
                    {
                        Transform child = anchorParent.GetChild(i);
                        if (child == null) continue;
                        GameObject go = child.gameObject;
                        if (go == null || !go.activeSelf) continue;
                        if (go == baseTpl || go == oneLineTpl || go == talkTpl) continue;
                        if (activeListOverlays.Contains(go)) continue;

                        if (ApplyIdempotent(child, Vector3.zero, psaWrong, worldPr, designW, designH))
                            LastTalkClonesFixed++;
                    }
                }
            }
            catch (Exception e)
            {
                if (!errStringLogged)
                {
                    errStringLogged = true;
                    Errors.Record("overlay.string", e);
                    Log.Line("OverlayFixer string ERR: " + e.GetType().Name + ": " + e.Message);
                }
            }
        }

        static void FixCursor()
        {
            if (fCursorInstance == null || fCursorCam == null || fCursorTrans == null) return;
            try
            {
                UnityEngine.Object inst = fCursorInstance.GetValue(null) as UnityEngine.Object;
                if (inst == null) return;
                Component comp = inst as Component;
                if (comp == null || !comp.gameObject.activeInHierarchy) return;
                Camera uiCam = fCursorCam.GetValue(inst) as Camera;
                Transform mTrans = fCursorTrans.GetValue(inst) as Transform;
                if (uiCam == null || mTrans == null) return;

                Vector3 vp = uiCam.ScreenToViewportPoint(Input.mousePosition);
                vp.x = Mathf.Clamp01(vp.x);
                vp.y = Mathf.Clamp01(vp.y);
                vp.z = 0f;
                mTrans.position = uiCam.ViewportToWorldPoint(vp);
                if (uiCam.orthographic)
                {
                    Vector3 lp = mTrans.localPosition;
                    mTrans.localPosition = new Vector3(Mathf.Round(lp.x), Mathf.Round(lp.y), lp.z);
                }
            }
            catch (Exception e)
            {
                if (!errCursorLogged)
                {
                    errCursorLogged = true;
                    Errors.Record("overlay.cursor", e);
                }
            }
        }

        public static string Status()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("OverlayFixer active=" + Engine.IsApplied +
                          " battle=" + (cachedBattleOverlay != null && cachedBattleOverlay.gameObject.activeInHierarchy ? "yes" : "no") +
                          " string=" + (cachedStringOverlay != null && cachedStringOverlay.gameObject.activeInHierarchy ? "yes" : "no"));
            sb.AppendLine("lastFixed: hpBars=" + LastHpBarsFixed +
                          " battleEffects=" + LastBattleEffectsFixed +
                          " hoverBox=" + LastHoverFixed +
                          " stringList=" + LastStringListFixed +
                          " talkClones=" + LastTalkClonesFixed +
                          " cachedTransforms=" + correctedCache.Count);
            return sb.ToString().TrimEnd();
        }
    }
}
