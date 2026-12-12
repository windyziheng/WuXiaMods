// Ngui.cs - shared reflection NGUI widget factory (Common layer).
//
// NGUI lives in the game's Assembly-CSharp (encrypted on disk, decrypted in
// memory), so payloads cannot reference it at compile time. Every widget is
// created with GameObject.AddComponent(Type) and configured through fields /
// properties found by reflection. Visual style (atlas sprite, font, size,
// color, collider trigger mode) can be extracted from the game's LIVE buttons
// (ReadButtonStyle) so mod UI matches the game's art direction.
//
// Shared by all UI mods; see Common\docs\ui-build-playbook.md for the pitfalls
// this factory encodes (depth ordering, anchors/pivots, clipping, teardown).
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace WuxiaMod
{
    public sealed class WidgetStyle
    {
        public object Atlas;
        public string Sprite;
        public int Width = 370;
        public int Height = 60;
        public int Depth;
        public object Font;          // UIFont
        public int FontSize = 28;
        public Color FontColor = Color.white;
        public bool Trigger;         // existing button collider isTrigger
        public Vector3 ColliderSize = new Vector3(370, 60, 0);
    }

    public static class Ngui
    {
        // Added to every widget depth created through Sprite/Label/Texture.
        // The game renders ALL forms through ONE UIPanel on UI Root, ordered by
        // widget depth; manager widgets sit above every game widget by setting
        // this offset to (max game widget depth + margin). Entry-button widgets
        // live in game-depth space and set it back to 0.
        public static int DepthOffset;

        static readonly Dictionary<string, Type> cache = new Dictionary<string, Type>();

        public static Type T(string name)
        {
            Type t;
            if (cache.TryGetValue(name, out t)) return t;
            t = Util.Find(name);
            cache[name] = t;
            return t;
        }

        public static GameObject Node(string name, Transform parent, Vector3 pos)
        {
            GameObject go = new GameObject(name);
            if (parent != null) go.transform.parent = parent;
            go.transform.localPosition = pos;
            go.transform.localScale = Vector3.one;
            go.transform.localRotation = Quaternion.identity;
            return go;
        }

        public static object AddComp(GameObject go, string typeName)
        {
            Type t = T(typeName);
            if (t == null) { Log.Line("NGUI type missing: " + typeName); return null; }
            try { return go.AddComponent(t); }
            catch (Exception e) { Log.Line("AddComponent " + typeName + " failed: " + e.Message); return null; }
        }

        public static void Set(object o, string name, object value)
        {
            if (o == null) return;
            Type t = o.GetType();
            FieldInfo f = Util.FindField(t, name);
            if (f != null) { try { f.SetValue(o, value); } catch { } return; }
            PropertyInfo p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null && p.CanWrite) { try { p.SetValue(o, value, null); } catch { } }
        }

        public static object Get(object o, string name)
        {
            if (o == null) return null;
            Type t = o.GetType();
            FieldInfo f = Util.FindField(t, name);
            if (f != null) { try { return f.GetValue(o); } catch { return null; } }
            PropertyInfo p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null && p.CanRead) { try { return p.GetValue(o, null); } catch { return null; } }
            return null;
        }

        public static void MarkChanged(object widget)
        {
            if (widget == null) return;
            MethodInfo m = widget.GetType().GetMethod("MarkAsChanged",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (m != null) { try { m.Invoke(widget, null); } catch { } }
        }

        // ---------------------------------------------------------------- widgets

        public static object Panel(GameObject go, int depth)
        {
            object p = AddComp(go, "UIPanel");
            // MUST use the depth property: the setter re-sorts panels; writing the
            // private mDepth field alone leaves the panel at its default depth.
            PropertyInfo pi = p != null ? p.GetType().GetProperty("depth",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) : null;
            if (pi != null && pi.CanWrite) { try { pi.SetValue(p, depth, null); } catch { } }
            else Set(p, "mDepth", depth);
            return p;
        }

        public static object Sprite(GameObject go, object atlas, string spriteName, int w, int h, int depth)
        {
            object s = AddComp(go, "UISprite");
            if (s == null) return null;
            Set(s, "mAtlas", atlas);
            Set(s, "mSpriteName", spriteName);
            Set(s, "mWidth", w);
            Set(s, "mHeight", h);
            Set(s, "mDepth", depth + DepthOffset);
            // sliced when the sprite carries a 9-slice border, simple otherwise
            Type bt = T("UIBasicSprite");
            if (bt != null)
            {
                Type et = bt.GetNestedType("Type");
                object border = Get(s, "border");
                bool sliced = false;
                if (border is Vector4)
                {
                    Vector4 b = (Vector4)border;
                    sliced = b.x > 0 || b.y > 0 || b.z > 0 || b.w > 0;
                }
                if (et != null)
                {
                    try { Set(s, "mType", Enum.Parse(et, sliced ? "Sliced" : "Simple")); }
                    catch { }
                }
            }
            MarkChanged(s);
            return s;
        }

        public static object Texture(GameObject go, Texture2D tex, int w, int h, int depth)
        {
            object t = AddComp(go, "UITexture");
            if (t == null) return null;
            // A fresh UITexture has no shader resident (Shader.Find would return
            // null for the game's encrypted-in-memory shaders) and then renders
            // nothing. Borrow the shader of a live game UITexture.
            if (Get(t, "mShader") == null)
            {
                object sh = LiveTextureShader();
                if (sh != null) Set(t, "mShader", sh);
                else Log.Line("UITexture: no live shader found, texture may not render");
            }
            Set(t, "mTexture", tex);
            Set(t, "mWidth", w);
            Set(t, "mHeight", h);
            Set(t, "mDepth", depth + DepthOffset);
            MarkChanged(t);
            return t;
        }

        static object LiveTextureShader()
        {
            Type tt = T("UITexture");
            if (tt == null) return null;
            try
            {
                UnityEngine.Object[] all = Resources.FindObjectsOfTypeAll(tt);
                foreach (UnityEngine.Object o in all)
                {
                    Component c = o as Component;
                    if (c == null) continue;
                    object sh = Get(c, "mShader");
                    if (sh != null) return sh;
                    object mat = Get(c, "mMat");
                    if (mat != null)
                    {
                        object s2 = Get(mat, "shader");
                        if (s2 != null) return s2;
                    }
                }
            }
            catch { }
            return null;
        }

        // pivot/alignment are NGUI enum names ("Center","Left","Top",...).
        // multiline labels wrap at width and grow in height.
        public static object Label(GameObject go, object font, string text, int size, Color color,
                                   int depth, string pivot, string align, bool multiline, int width)
        {
            object l = AddComp(go, "UILabel");
            if (l == null) return null;
            Set(l, "mFont", font);
            Set(l, "mText", text ?? "");
            Set(l, "mFontSize", size);
            Set(l, "mColor", color);
            Set(l, "mDepth", depth + DepthOffset);
            Set(l, "mEncoding", true);
            Set(l, "mMultiline", multiline);
            if (multiline)
            {
                Set(l, "mWidth", width);
                Set(l, "mMaxLineWidth", width);
                Set(l, "mMaxLineCount", 0);
            }
            Type wt = T("UIWidget");
            if (wt != null)
            {
                Type pv = wt.GetNestedType("Pivot");
                if (pv != null) { try { Set(l, "mPivot", Enum.Parse(pv, pivot)); } catch { } }
            }
            Type lt = T("UILabel");
            if (lt != null)
            {
                Type al = lt.GetNestedType("Alignment");
                if (al != null) { try { Set(l, "mAlignment", Enum.Parse(al, align)); } catch { } }
                Type ov = lt.GetNestedType("Overflow");
                if (ov != null) { try { Set(l, "mOverflow", Enum.Parse(ov, multiline ? "ResizeHeight" : "ResizeFreely")); } catch { } }
            }
            MarkChanged(l);
            return l;
        }

        public static void SetText(object label, string text)
        {
            if (label == null) return;
            Set(label, "mText", text ?? "");
            MarkChanged(label);
        }

        public static void SetColor(object widget, Color c)
        {
            Set(widget, "mColor", c);
            MarkChanged(widget);
        }

        // Switch an existing UISprite's spriteName via property setter so NGUI clears
        // its cached UISpriteData (mSprite) and redraws immediately.
        public static void SetSprite(object sprite, string spriteName)
        {
            if (sprite == null) return;
            PropertyInfo p = sprite.GetType().GetProperty("spriteName",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null && p.CanWrite)
            {
                try { p.SetValue(sprite, spriteName, null); MarkChanged(sprite); return; }
                catch { }
            }
            Set(sprite, "mSprite", null);
            Set(sprite, "mSpriteName", spriteName);
            MarkChanged(sprite);
        }

        // Switch an existing UITexture's Texture via mainTexture property setter so
        // NGUI detaches from the old UIDrawCall (RemoveFromPanel) and re-batches with
        // the new texture instead of staying stuck on the old draw call.
        public static void SetTexture(object uiTexture, Texture tex)
        {
            if (uiTexture == null) return;
            if (object.ReferenceEquals(Get(uiTexture, "mTexture"), tex)) return;
            PropertyInfo p = uiTexture.GetType().GetProperty("mainTexture",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null && p.CanWrite)
            {
                try { p.SetValue(uiTexture, tex, null); MarkChanged(uiTexture); return; }
                catch { }
            }
            Set(uiTexture, "mTexture", tex);
            MarkChanged(uiTexture);
        }

        // ---------------------------------------------------------------- input

        public static void Box(GameObject go, float w, float h, bool trigger)
        {
            BoxCollider bc = go.GetComponent<BoxCollider>();
            if (bc == null) bc = go.AddComponent<BoxCollider>();
            bc.size = new Vector3(w, h, 0);
            bc.center = Vector3.zero;
            bc.isTrigger = trigger;
        }

        static readonly Dictionary<GameObject, Action<GameObject>> handlers =
            new Dictionary<GameObject, Action<GameObject>>();

        static void ClickThunk(GameObject go)
        {
            Action<GameObject> h;
            if (go != null && handlers.TryGetValue(go, out h) && h != null)
            {
                try { h(go); }
                catch (Exception e) { Errors.Record("ui click", e); Log.Line("ui click " + e.GetType().Name + ": " + e.Message); }
            }
        }

        // Wire UIEventListener.onClick to a managed handler (delegate created by
        // reflection over the nested VoidDelegate type).
        public static void Click(GameObject go, Action<GameObject> handler)
        {
            Type lt = T("UIEventListener");
            if (lt == null) return;
            try
            {
                MethodInfo get = lt.GetMethod("Get", BindingFlags.Public | BindingFlags.Static);
                object listener = get.Invoke(null, new object[] { go });
                Type vd = lt.GetNestedType("VoidDelegate");
                FieldInfo onc = lt.GetField("onClick");
                MethodInfo thunk = typeof(Ngui).GetMethod("ClickThunk", BindingFlags.NonPublic | BindingFlags.Static);
                onc.SetValue(listener, Delegate.CreateDelegate(vd, thunk));
                handlers[go] = handler;
            }
            catch (Exception e) { Log.Line("Click wire failed: " + e.Message); }
        }

        public static void Forget(GameObject go)
        {
            if (go != null) handlers.Remove(go);
        }

        static readonly Dictionary<GameObject, Action<GameObject, Vector2>> dragHandlers =
            new Dictionary<GameObject, Action<GameObject, Vector2>>();
        static readonly Dictionary<GameObject, Action<GameObject, float>> scrollHandlers =
            new Dictionary<GameObject, Action<GameObject, float>>();
        static readonly Dictionary<GameObject, Action<GameObject, bool>> hoverHandlers =
            new Dictionary<GameObject, Action<GameObject, bool>>();

        static void HoverThunk(GameObject go, bool over)
        {
            Action<GameObject, bool> h;
            if (go != null && hoverHandlers.TryGetValue(go, out h) && h != null)
            {
                try { h(go, over); }
                catch (Exception e) { Errors.Record("ui hover", e); }
            }
        }

        // REPL verification hook: fire a wired hover handler directly
        public static void HoverTest(GameObject go, bool over)
        {
            HoverThunk(go, over);
        }

        public static void HoverWire(GameObject go, Action<GameObject, bool> handler)
        {
            Type lt = T("UIEventListener");
            if (lt == null) return;
            try
            {
                object listener = lt.GetMethod("Get", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { go });
                FieldInfo f = lt.GetField("onHover");
                Type vd = lt.GetNestedType("BoolDelegate");
                MethodInfo thunk = typeof(Ngui).GetMethod("HoverThunk", BindingFlags.NonPublic | BindingFlags.Static);
                f.SetValue(listener, Delegate.CreateDelegate(vd, thunk));
                hoverHandlers[go] = handler;
            }
            catch (Exception e) { Log.Line("Hover wire failed: " + e.Message); }
        }

        static void DragThunk(GameObject go, Vector2 delta)
        {
            Action<GameObject, Vector2> h;
            if (go != null && dragHandlers.TryGetValue(go, out h) && h != null)
            {
                try { h(go, delta); }
                catch (Exception e) { Errors.Record("ui drag", e); }
            }
        }

        static void ScrollThunk(GameObject go, float delta)
        {
            Action<GameObject, float> h;
            if (go != null && scrollHandlers.TryGetValue(go, out h) && h != null)
            {
                try { h(go, delta); }
                catch (Exception e) { Errors.Record("ui scroll", e); }
            }
        }

        public static void Scroll(GameObject go, Action<GameObject, float> handler)
        {
            Type lt = T("UIEventListener");
            if (lt == null) return;
            try
            {
                object listener = lt.GetMethod("Get", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { go });
                FieldInfo f = lt.GetField("onScroll");
                Type vd = lt.GetNestedType("FloatDelegate");
                MethodInfo thunk = typeof(Ngui).GetMethod("ScrollThunk", BindingFlags.NonPublic | BindingFlags.Static);
                f.SetValue(listener, Delegate.CreateDelegate(vd, thunk));
                scrollHandlers[go] = handler;
            }
            catch (Exception e) { Log.Line("Scroll wire failed: " + e.Message); }
        }

        public static void DragWire(GameObject go, Action<GameObject, Vector2> handler)
        {
            Type lt = T("UIEventListener");
            if (lt == null) return;
            try
            {
                object listener = lt.GetMethod("Get", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { go });
                FieldInfo f = lt.GetField("onDrag");
                Type vd = lt.GetNestedType("VectorDelegate");
                MethodInfo thunk = typeof(Ngui).GetMethod("DragThunk", BindingFlags.NonPublic | BindingFlags.Static);
                f.SetValue(listener, Delegate.CreateDelegate(vd, thunk));
                dragHandlers[go] = handler;
            }
            catch (Exception e) { Log.Line("Drag wire failed: " + e.Message); }
        }

        // Fire a node's click handler exactly like UICamera would (verification
        // of the UI wiring without synthetic mouse input).
        public static void Press(GameObject go)
        {
            ClickThunk(go);
        }

        // Resolve "A/B/C" under a root transform.
        public static GameObject FindUnder(Transform root, string path)
        {
            if (root == null || string.IsNullOrEmpty(path)) return null;
            Transform t = root;
            string[] parts = path.Split('/');
            foreach (string p in parts)
            {
                if (p.Length == 0) continue;
                t = t.Find(p);
                if (t == null) return null;
            }
            return t.gameObject;
        }

        // Drop handler entries whose GameObject was destroyed (Unity fake-null).
        public static void CleanHandlers()
        {
            List<GameObject> dead = new List<GameObject>();
            foreach (KeyValuePair<GameObject, Action<GameObject>> kv in handlers)
                if (kv.Key == null) dead.Add(kv.Key);
            foreach (GameObject g in dead) handlers.Remove(g);
            dead.Clear();
            foreach (KeyValuePair<GameObject, Action<GameObject, Vector2>> kv in dragHandlers)
                if (kv.Key == null) dead.Add(kv.Key);
            foreach (GameObject g in dead) dragHandlers.Remove(g);
            dead.Clear();
            foreach (KeyValuePair<GameObject, Action<GameObject, float>> kv in scrollHandlers)
                if (kv.Key == null) dead.Add(kv.Key);
            foreach (GameObject g in dead) scrollHandlers.Remove(g);
            dead.Clear();
            foreach (KeyValuePair<GameObject, Action<GameObject, bool>> kv in hoverHandlers)
                if (kv.Key == null) dead.Add(kv.Key);
            foreach (GameObject g in dead) hoverHandlers.Remove(g);
        }

        // NGUI UIInput on a labeled, collider-bearing node; commits on deselect.
        public static object Input(GameObject go, object label, string validation, int charLimit)
        {
            object inp = AddComp(go, "UIInput");
            if (inp == null) return null;
            Set(inp, "label", label);
            Type it = T("UIInput");
            if (it != null)
            {
                Type vt = it.GetNestedType("Validation");
                if (vt != null) { try { Set(inp, "validation", Enum.Parse(vt, validation)); } catch { } }
            }
            Set(inp, "characterLimit", charLimit);
            Set(inp, "selectAllTextOnFocus", true);
            return inp;
        }

        // ---------------------------------------------------------------- assets

        public static object FindAtlas(string name)
        {
            return FindAsset(T("UIAtlas"), name);
        }

        public static object FindUIFont(string name)
        {
            return FindAsset(T("UIFont"), name);
        }

        static object FindAsset(Type t, string name)
        {
            if (t == null) return null;
            try
            {
                UnityEngine.Object[] all = Resources.FindObjectsOfTypeAll(t);
                foreach (UnityEngine.Object o in all)
                    if (o != null && string.Equals(o.name, name, StringComparison.OrdinalIgnoreCase)) return o;
            }
            catch { }
            return null;
        }

        public static Font FindTtf(string name)
        {
            try
            {
                UnityEngine.Object[] all = Resources.FindObjectsOfTypeAll(typeof(Font));
                foreach (UnityEngine.Object o in all)
                {
                    Font f = o as Font;
                    if (f != null && string.Equals(f.name, name, StringComparison.OrdinalIgnoreCase)) return f;
                }
            }
            catch { }
            return null;
        }

        // Extract the visual style of a live game button (sprite + label + collider).
        public static WidgetStyle ReadButtonStyle(GameObject btn)
        {
            WidgetStyle s = new WidgetStyle();
            if (btn == null) return s;
            try
            {
                Type sprType = T("UISprite");
                if (sprType != null)
                {
                    Component spr = btn.GetComponent(sprType);
                    if (spr != null)
                    {
                        s.Atlas = Get(spr, "mAtlas");
                        s.Sprite = Get(spr, "mSpriteName") as string;
                        object w = Get(spr, "mWidth"); if (w is int) s.Width = (int)w;
                        object h = Get(spr, "mHeight"); if (h is int) s.Height = (int)h;
                        object d = Get(spr, "mDepth"); if (d is int) s.Depth = (int)d;
                    }
                }
                BoxCollider bc = btn.GetComponent<BoxCollider>();
                if (bc != null) { s.Trigger = bc.isTrigger; s.ColliderSize = bc.size; }
                Type lblType = T("UILabel");
                if (lblType != null)
                {
                    Transform lbl = btn.transform.Find("SelectLbl");
                    if (lbl == null)
                    {
                        foreach (Transform c in btn.transform)
                            if (c.GetComponent(lblType) != null) { lbl = c; break; }
                    }
                    if (lbl != null)
                    {
                        Component l = lbl.GetComponent(lblType);
                        s.Font = Get(l, "mFont");
                        object fs = Get(l, "mFontSize"); if (fs is int) s.FontSize = (int)fs;
                        object col = Get(l, "mColor"); if (col is Color) s.FontColor = (Color)col;
                    }
                }
            }
            catch (Exception e) { Log.Line("ReadButtonStyle: " + e.Message); }
            return s;
        }

        // The settings screen background texture (GameSetting/BackGround UITexture),
        // found even while that panel is inactive.
        public static Texture2D FindSettingsTexture()
        {
            try
            {
                Type tt = T("UITexture");
                if (tt == null) return null;
                UnityEngine.Object[] all = Resources.FindObjectsOfTypeAll(tt);
                foreach (UnityEngine.Object o in all)
                {
                    Component c = o as Component;
                    if (c == null || c.gameObject.name != "BackGround") continue;
                    if (c.transform.parent == null || c.transform.parent.name != "GameSetting") continue;
                    Texture2D tex = Get(c, "mTexture") as Texture2D;
                    if (tex != null) return tex;
                }
            }
            catch { }
            return null;
        }

        // Highest UIPanel depth currently in the scene (manager panel sits above it).
        public static int MaxPanelDepth()
        {
            int max = 0;
            try
            {
                Type pt = T("UIPanel");
                if (pt == null) return 0;
                FieldInfo lf = pt.GetField("list", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                System.Collections.IEnumerable list = lf != null ? lf.GetValue(null) as System.Collections.IEnumerable : null;
                if (list == null) return 0;
                foreach (object p in list)
                {
                    object d = Get(p, "mDepth");
                    if (d is int && (int)d > max) max = (int)d;
                }
            }
            catch { }
            return max;
        }
    }
}