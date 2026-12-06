// UiKit.cs - shared NGUI widget builders for UI mods (Common layer).
//
// Encodes the layout/interaction recipes proven by ModManager's in-game
// settings-style panel: solid quads, teal frames, red-check checkboxes,
// green confirm buttons, game-style label shadow/gradient, uvRect texture
// crops, and clipped drag/wheel scroll areas.
//
// Read Common\docs\ui-build-playbook.md BEFORE using: depth ordering, anchor /
// pivot copying, clip softness vs left padding, scroll sign/clamp and teardown
// rules are all load-bearing and were learned the hard way.
using System;
using System.Reflection;
using UnityEngine;

namespace WuxiaMod
{
    public static class UiKit
    {
        // Palette sampled from the game's GameSetting page (see ui-style.md §3).
        public static readonly Color Teal = new Color(0.027f, 0.373f, 0.427f, 1f);
        public static readonly Color Blue = new Color(0.396f, 0.557f, 0.906f, 1f);
        public static readonly Color Gold = new Color(0.85f, 0.75f, 0.45f, 1f);
        public static readonly Color Ink = new Color(0.04f, 0.07f, 0.09f, 1f);
        public static readonly Color GreenOuter = new Color(0.137f, 0.333f, 0.224f, 1f);
        public static readonly Color GreenInner = new Color(0.08f, 0.22f, 0.14f, 1f);

        // Opaque (or alpha-0) quad. Alpha-0 quads are useful as invisible raycast
        // surfaces between background and row colliders.
        public static object Solid(GameObject go, Color c, int w, int h, int depth)
        {
            Texture2D t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Color[] px = new Color[4];
            for (int i = 0; i < 4; i++) px[i] = c;
            t.SetPixels(px);
            t.Apply();
            return Ngui.Texture(go, t, w, h, depth);
        }

        public static GameObject Frame(Transform parent, string name, Vector3 pos, int size, int depth)
        {
            return FrameRect(parent, name, pos, size, size, depth);
        }

        // Rectangular teal outline (input strips / stepper frames).
        public static GameObject FrameRect(Transform parent, string name, Vector3 pos, int w, int h, int depth)
        {
            GameObject go = Ngui.Node(name, parent, pos);
            int t = 3;
            GameObject a = Ngui.Node("T", go.transform, new Vector3(0, h / 2f - t / 2f, 0));
            Solid(a, Teal, w, t, depth);
            GameObject b = Ngui.Node("B", go.transform, new Vector3(0, -h / 2f + t / 2f, 0));
            Solid(b, Teal, w, t, depth);
            GameObject c = Ngui.Node("L", go.transform, new Vector3(-w / 2f + t / 2f, 0, 0));
            Solid(c, Teal, t, h, depth);
            GameObject d = Ngui.Node("R", go.transform, new Vector3(w / 2f - t / 2f, 0, 0));
            Solid(d, Teal, t, h, depth);
            return go;
        }

        // Checkbox = teal frame + the game's red check (toggled active).
        // checkTex: extracted from the settings page (ModManager\assets\check.png).
        public static GameObject CheckBox(Transform parent, string name, Vector3 pos, bool on, int depth,
            Action<GameObject> click, WidgetStyle style, Texture2D checkTex)
        {
            GameObject go = Frame(parent, name, pos, 44, depth);
            if (checkTex != null)
            {
                GameObject ck = Ngui.Node("Check", go.transform, new Vector3(2, -2, 0));
                Ngui.Texture(ck, checkTex, 46, 34, depth + 1);
                ck.SetActive(on);
            }
            Ngui.Box(go, 48, 48, style != null && style.Trigger);
            Ngui.Click(go, click);
            return go;
        }

        public static void SetCheck(GameObject box, bool on)
        {
            if (box == null) return;
            Transform ck = box.transform.Find("Check");
            if (ck != null) ck.gameObject.SetActive(on);
        }

        // Game-style green confirm/action button (outer+inner quad, shadowed label).
        public static GameObject GreenButton(Transform parent, string name, Vector3 pos, int w, int h,
            string text, int fontSize, Action<GameObject> click, object font, WidgetStyle style)
        {
            GameObject go = Ngui.Node(name, parent, pos);
            Solid(go, GreenOuter, w, h, 4);
            GameObject inner = Ngui.Node("Inner", go.transform, Vector3.zero);
            Solid(inner, GreenInner, w - 8, h - 8, 4);
            GameObject lbl = Ngui.Node(name + "Lbl", go.transform, Vector3.zero);
            Ngui.Label(lbl, font, text, fontSize, Color.white, 5, "Center", "Center", false, 0);
            Shadow(lbl);
            Ngui.Box(go, w, h, style != null && style.Trigger);
            Ngui.Click(go, click);
            return go;
        }

        // The game's label treatment: black shadow (2,3) + white->parchment gradient.
        // Copy this onto any label that must look native (menu planks, titles).
        public static void Shadow(object label)
        {
            Type lt = Ngui.T("UILabel");
            if (lt == null) return;
            Type ef = lt.GetNestedType("Effect");
            if (ef != null) { try { Ngui.Set(label, "mEffectStyle", Enum.Parse(ef, "Shadow")); } catch { } }
            Ngui.Set(label, "mEffectColor", new Color(0, 0, 0, 1));
            Ngui.Set(label, "mEffectDistance", new Vector2(2, 3));
            Ngui.Set(label, "mApplyGradient", true);
            Ngui.Set(label, "mGradientTop", Color.white);
            Ngui.Set(label, "mGradientBottom", new Color(0.82f, 0.796f, 0.678f, 1f));
            Ngui.MarkChanged(label);
        }

        // Reuse a slice of a game texture (uvRect crop) instead of new art:
        // backgrounds, title bands, rule lines, wood frames.
        public static object Crop(Texture2D tex, GameObject go, Rect uv, int w, int h, int depth, Vector3 pos)
        {
            object t = Ngui.Texture(go, tex, w, h, depth);
            Ngui.Set(t, "mRect", uv);
            Ngui.MarkChanged(t);
            go.transform.localPosition = pos;
            return t;
        }

        // Clipped, drag/wheel-scrollable content area (own UIPanel so its draw
        // calls die with the root). Softness 12: keep text >= ~40 units inside the
        // clip edge or the first glyphs fade out (see playbook).
        public static GameObject ScrollArea(Transform parent, string name, float cx, float cy, float w, float h,
            int panelDepth, WidgetStyle style, out GameObject content)
        {
            GameObject area = Ngui.Node(name, parent, new Vector3(cx, cy, 0));
            object panel = Ngui.Panel(area, panelDepth);
            Type pt = Ngui.T("UIPanel");
            if (pt != null)
            {
                // Clipping enum lives on UIDrawCall in this NGUI build, NOT UIPanel:
                // resolve it from the field's own type.
                FieldInfo mf = pt.GetField("mClipping", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                Type cl = mf != null ? mf.FieldType : pt.GetNestedType("Clipping");
                if (cl != null)
                {
                    object soft = Enum.Parse(cl, "SoftClip");
                    PropertyInfo cp = pt.GetProperty("clipping", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (cp != null && cp.CanWrite) { try { cp.SetValue(panel, soft, null); } catch { } }
                    if (mf != null) mf.SetValue(panel, soft);
                }
            }
            Ngui.Set(panel, "mClipRange", new Vector4(0, 0, w, h));
            Ngui.Set(panel, "mClipSoftness", new Vector2(12, 12));
            content = Ngui.Node(name + "Content", area.transform, Vector3.zero);
            // invisible widget: raycast depth between background and rows
            Solid(area, new Color(0, 0, 0, 0), (int)w, (int)h, 1);
            Ngui.Box(area, w, h, style != null && style.Trigger);
            return area;
        }

        // Scroll offset s in [0, maxY]: POSITIVE = scrolled down (content moves up).
        // Getting this sign/clamp wrong is the classic "cannot scroll to bottom" bug.
        public static void ScrollBy(GameObject content, float ds, float maxY)
        {
            if (content == null) return;
            Vector3 p = content.transform.localPosition;
            p.y = Mathf.Clamp(p.y + ds, 0f, maxY);
            content.transform.localPosition = p;
        }

        // Forward drag/wheel from row colliders to their scroll area: UICamera
        // delivers drag/scroll to the collider under the pointer, so rows must
        // forward or scrolling "does nothing" when the pointer is over a control.
        public static void WireScroll(GameObject node, GameObject content, Func<float> maxY)
        {
            Ngui.DragWire(node, delegate(GameObject g, Vector2 d) { ScrollBy(content, d.y, maxY()); });
            Ngui.Scroll(node, delegate(GameObject g, float d) { ScrollBy(content, -d * 300f, maxY()); });
        }

        // Load a PNG asset (extracted game art) into a Texture2D.
        public static Texture2D LoadPng(string path)
        {
            try
            {
                if (!System.IO.File.Exists(path)) return null;
                Texture2D t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                t.LoadImage(System.IO.File.ReadAllBytes(path));
                t.name = "UiKit_" + System.IO.Path.GetFileName(path);
                return t;
            }
            catch { return null; }
        }
    }
}