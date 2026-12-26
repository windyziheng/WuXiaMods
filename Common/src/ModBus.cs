// ModBus.cs - 跨程序集零反射共享总线（纯 BCL / .NET 3.5 协议层）。
//
// 由于每个 Mod 编译时将 Common\src 打入各自独立的 DLL，静态字段不跨程序集共享。
// ModBus 通过 AppDomain.CurrentDomain.GetData/SetData("WuxiaMod.Bus.v1") 维护一张
// 仅存放 mscorlib/System.Core 标准 BCL 集合与委托的共享字典，使各 Mod 之间：
//   * 零反射、零硬编码彼此类名/UI 节点名、零加载顺序依赖
//   * 任意非核心 Mod 停用/卸载时注销自身槽位，杜绝停用后被拉起复活
//   * 单 Mod 回调异常全量隔离，绝不拖垮调用方或孤立运行时的安全退化
using System;
using System.Collections.Generic;

namespace WuxiaMod
{
    public static class ModBus
    {
        const string DomainKey = "WuxiaMod.Bus.v1";
        static readonly object LocalSync = new object();

        static Dictionary<string, object> Root()
        {
            object cur = AppDomain.CurrentDomain.GetData(DomainKey);
            Dictionary<string, object> map = cur as Dictionary<string, object>;
            if (map != null) return map;
            lock (LocalSync)
            {
                cur = AppDomain.CurrentDomain.GetData(DomainKey);
                map = cur as Dictionary<string, object>;
                if (map == null)
                {
                    map = new Dictionary<string, object>(StringComparer.Ordinal);
                    AppDomain.CurrentDomain.SetData(DomainKey, map);
                }
                return map;
            }
        }

        static Dictionary<string, TVal> Bucket<TVal>(string name)
        {
            Dictionary<string, object> root = Root();
            lock (root)
            {
                object obj;
                if (root.TryGetValue(name, out obj))
                {
                    Dictionary<string, TVal> typed = obj as Dictionary<string, TVal>;
                    if (typed != null) return typed;
                }
                Dictionary<string, TVal> created = new Dictionary<string, TVal>(StringComparer.OrdinalIgnoreCase);
                root[name] = created;
                return created;
            }
        }

        // ================================================================ 1. 全屏模态浮窗互斥

        public static void RegisterOverlay(string id, bool isCore, Func<bool> isOpen, Action closeFn)
        {
            if (string.IsNullOrEmpty(id) || isOpen == null || closeFn == null) return;
            try
            {
                Dictionary<string, object[]> map = Bucket<object[]>("overlays");
                lock (map)
                {
                    map[id] = new object[] { isCore, isOpen, closeFn };
                }
            }
            catch { }
        }

        public static void UnregisterOverlay(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            try
            {
                Dictionary<string, object[]> map = Bucket<object[]>("overlays");
                lock (map)
                {
                    map.Remove(id);
                }
            }
            catch { }
        }

        public static void CloseOtherOverlays(string exceptId)
        {
            List<Action> toClose = new List<Action>();
            try
            {
                Dictionary<string, object[]> map = Bucket<object[]>("overlays");
                List<KeyValuePair<string, object[]>> snap = new List<KeyValuePair<string, object[]>>();
                lock (map)
                {
                    foreach (KeyValuePair<string, object[]> kv in map)
                        snap.Add(kv);
                }
                for (int i = 0; i < snap.Count; i++)
                {
                    if (!string.IsNullOrEmpty(exceptId) &&
                        string.Equals(snap[i].Key, exceptId, StringComparison.OrdinalIgnoreCase))
                        continue;
                    object[] entry = snap[i].Value;
                    if (entry == null || entry.Length < 3) continue;
                    Func<bool> isOpen = entry[1] as Func<bool>;
                    Action closeFn = entry[2] as Action;
                    if (isOpen == null || closeFn == null) continue;
                    try
                    {
                        if (isOpen()) toClose.Add(closeFn);
                    }
                    catch { }
                }
            }
            catch { }

            for (int i = 0; i < toClose.Count; i++)
            {
                try { toClose[i](); }
                catch { }
            }
        }

        public static bool IsAnyOverlayOpen(string exceptId)
        {
            try
            {
                Dictionary<string, object[]> map = Bucket<object[]>("overlays");
                List<KeyValuePair<string, object[]>> snap = new List<KeyValuePair<string, object[]>>();
                lock (map)
                {
                    foreach (KeyValuePair<string, object[]> kv in map)
                        snap.Add(kv);
                }
                for (int i = 0; i < snap.Count; i++)
                {
                    if (!string.IsNullOrEmpty(exceptId) &&
                        string.Equals(snap[i].Key, exceptId, StringComparison.OrdinalIgnoreCase))
                        continue;
                    object[] entry = snap[i].Value;
                    if (entry == null || entry.Length < 2) continue;
                    Func<bool> isOpen = entry[1] as Func<bool>;
                    if (isOpen == null) continue;
                    try
                    {
                        if (isOpen()) return true;
                    }
                    catch { }
                }
            }
            catch { }
            return false;
        }

        public static bool IsCoreOverlayOpen()
        {
            try
            {
                Dictionary<string, object[]> map = Bucket<object[]>("overlays");
                List<object[]> snap = new List<object[]>();
                lock (map)
                {
                    foreach (object[] v in map.Values)
                        snap.Add(v);
                }
                for (int i = 0; i < snap.Count; i++)
                {
                    object[] entry = snap[i];
                    if (entry == null || entry.Length < 2) continue;
                    if (!(entry[0] is bool) || !(bool)entry[0]) continue;
                    Func<bool> isOpen = entry[1] as Func<bool>;
                    if (isOpen == null) continue;
                    try
                    {
                        if (isOpen()) return true;
                    }
                    catch { }
                }
            }
            catch { }
            return false;
        }

        // ================================================================ 2. 俯拍场景裁剪绕过

        public static void RegisterCaptureBypass(string providerId, Action<bool> handler)
        {
            if (string.IsNullOrEmpty(providerId) || handler == null) return;
            try
            {
                Dictionary<string, Action<bool>> map = Bucket<Action<bool>>("capture_bypass");
                lock (map)
                {
                    map[providerId] = handler;
                }
            }
            catch { }
        }

        public static void UnregisterCaptureBypass(string providerId)
        {
            if (string.IsNullOrEmpty(providerId)) return;
            try
            {
                Dictionary<string, Action<bool>> map = Bucket<Action<bool>>("capture_bypass");
                lock (map)
                {
                    map.Remove(providerId);
                }
            }
            catch { }
        }

        public static void SetCaptureBypass(bool bypass)
        {
            List<Action<bool>> handlers = new List<Action<bool>>();
            try
            {
                Dictionary<string, Action<bool>> map = Bucket<Action<bool>>("capture_bypass");
                lock (map)
                {
                    foreach (Action<bool> fn in map.Values)
                        if (fn != null) handlers.Add(fn);
                }
            }
            catch { }

            for (int i = 0; i < handlers.Count; i++)
            {
                try { handlers[i](bypass); }
                catch { }
            }
        }

        // ================================================================ 3. 角落 HUD 避让

        public static void SetHudReserve(string id, string corner, float heightPx)
        {
            if (string.IsNullOrEmpty(id)) return;
            try
            {
                Dictionary<string, object[]> map = Bucket<object[]>("hud_reserve");
                lock (map)
                {
                    if (heightPx <= 0f || string.IsNullOrEmpty(corner))
                        map.Remove(id);
                    else
                        map[id] = new object[] { corner, heightPx };
                }
            }
            catch { }
        }

        public static void ClearHudReserve(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            try
            {
                Dictionary<string, object[]> map = Bucket<object[]>("hud_reserve");
                lock (map)
                {
                    map.Remove(id);
                }
            }
            catch { }
        }

        public static float GetHudReserve(string corner, string excludeId)
        {
            if (string.IsNullOrEmpty(corner)) return 0f;
            float total = 0f;
            try
            {
                Dictionary<string, object[]> map = Bucket<object[]>("hud_reserve");
                lock (map)
                {
                    foreach (KeyValuePair<string, object[]> kv in map)
                    {
                        if (!string.IsNullOrEmpty(excludeId) &&
                            string.Equals(kv.Key, excludeId, StringComparison.OrdinalIgnoreCase))
                            continue;
                        object[] v = kv.Value;
                        if (v == null || v.Length < 2) continue;
                        string c = v[0] as string;
                        if (!string.Equals(c, corner, StringComparison.OrdinalIgnoreCase)) continue;
                        if (v[1] is float) total += (float)v[1];
                        else if (v[1] is int) total += (float)(int)v[1];
                    }
                }
            }
            catch { }
            return total;
        }

        // ================================================================ 4. URI 能力直达

        public static void RegisterUriHandler(string scheme, Func<string, bool> openFn)
        {
            if (string.IsNullOrEmpty(scheme) || openFn == null) return;
            try
            {
                Dictionary<string, Func<string, bool>> map = Bucket<Func<string, bool>>("uri_handlers");
                lock (map)
                {
                    map[scheme.Trim()] = openFn;
                }
            }
            catch { }
        }

        public static void UnregisterUriHandler(string scheme)
        {
            if (string.IsNullOrEmpty(scheme)) return;
            try
            {
                Dictionary<string, Func<string, bool>> map = Bucket<Func<string, bool>>("uri_handlers");
                lock (map)
                {
                    map.Remove(scheme.Trim());
                }
            }
            catch { }
        }

        public static bool HasUriHandler(string scheme)
        {
            if (string.IsNullOrEmpty(scheme)) return false;
            try
            {
                Dictionary<string, Func<string, bool>> map = Bucket<Func<string, bool>>("uri_handlers");
                lock (map)
                {
                    return map.ContainsKey(scheme.Trim());
                }
            }
            catch { return false; }
        }

        public static bool OpenUri(string uri)
        {
            if (string.IsNullOrEmpty(uri)) return false;
            int idx = uri.IndexOf("://", StringComparison.Ordinal);
            if (idx <= 0) return false;
            string scheme = uri.Substring(0, idx).Trim();
            Func<string, bool> fn = null;
            try
            {
                Dictionary<string, Func<string, bool>> map = Bucket<Func<string, bool>>("uri_handlers");
                lock (map)
                {
                    map.TryGetValue(scheme, out fn);
                }
            }
            catch { }
            if (fn == null) return false;
            try { return fn(uri); }
            catch { return false; }
        }

        // ================================================================ 5. 运行期通用诊断钩子

        public static void RegisterDiagnostic(string modId, Func<string> provider)
        {
            if (string.IsNullOrEmpty(modId) || provider == null) return;
            try
            {
                Dictionary<string, Func<string>> map = Bucket<Func<string>>("diagnostics");
                lock (map)
                {
                    map[modId.Trim()] = provider;
                }
            }
            catch { }
        }

        public static void UnregisterDiagnostic(string modId)
        {
            if (string.IsNullOrEmpty(modId)) return;
            try
            {
                Dictionary<string, Func<string>> map = Bucket<Func<string>>("diagnostics");
                lock (map)
                {
                    map.Remove(modId.Trim());
                }
            }
            catch { }
        }

        public static Dictionary<string, string> CollectDiagnostics(int maxCharsPerMod)
        {
            int cap = maxCharsPerMod > 256 ? maxCharsPerMod : 16384;
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            List<KeyValuePair<string, Func<string>>> snap = new List<KeyValuePair<string, Func<string>>>();
            try
            {
                Dictionary<string, Func<string>> map = Bucket<Func<string>>("diagnostics");
                lock (map)
                {
                    foreach (KeyValuePair<string, Func<string>> kv in map)
                        snap.Add(kv);
                }
            }
            catch { }

            for (int i = 0; i < snap.Count; i++)
            {
                string id = snap[i].Key;
                Func<string> fn = snap[i].Value;
                if (string.IsNullOrEmpty(id) || fn == null) continue;
                try
                {
                    string text = fn();
                    if (string.IsNullOrEmpty(text)) continue;
                    if (text.Length > cap)
                        text = text.Substring(0, cap) + "\r\n...[truncated]";
                    result[id] = text;
                }
                catch (Exception e)
                {
                    result[id] = "[diagnostic provider error: " + e.GetType().Name + ": " + e.Message + "]";
                }
            }
            return result;
        }

        public static void ResetForTest()
        {
            try
            {
                Dictionary<string, object> root = Root();
                lock (root)
                {
                    root.Clear();
                }
            }
            catch { }
        }
    }
}
