// EventCatalog.cs - 208 条闲逛事件目录加载、标签分级、Q 版头像运行时加载与未知事件兜底。
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace WanderPicker
{
    public enum TagKind
    {
        Route,        // 主线路线（朱红）
        Warning,      // 阻断/排斥警示（警示橙红）
        Heroine,      // 女主结局（梅粉）
        Combo,        // 组合/特殊结局（琥珀金）
        AffinityOnly  // 仅好感加成（淡青灰）
    }

    public sealed class EventEntry
    {
        public int Id;
        public string Title = "";
        public string[] Avatars = new string[0];
        public string[] Tags = new string[0];
        public string Note = "";
        public string PrimaryName = "";
        public bool IsFallback;

        public bool HasWarningTag()
        {
            for (int i = 0; i < Tags.Length; i++)
                if (EventCatalog.ClassifyTag(Tags[i]) == TagKind.Warning) return true;
            return false;
        }

        public bool IsHardEnding()
        {
            for (int i = 0; i < Tags.Length; i++)
            {
                TagKind k = EventCatalog.ClassifyTag(Tags[i]);
                if (k == TagKind.Route || k == TagKind.Heroine || k == TagKind.Combo || k == TagKind.Warning)
                    return true;
            }
            return false;
        }

        public bool IsAffinityOnly()
        {
            if (Tags.Length == 0) return false;
            for (int i = 0; i < Tags.Length; i++)
                if (EventCatalog.ClassifyTag(Tags[i]) != TagKind.AffinityOnly) return false;
            return true;
        }

        // 0 = 硬结局/路线/警示（最高优先），1 = 仅好感加成，2 = 普通事件
        public int SortTier()
        {
            if (IsHardEnding()) return 0;
            if (IsAffinityOnly()) return 1;
            return 2;
        }
    }

    public static class EventCatalog
    {
        static readonly Dictionary<int, EventEntry> entries = new Dictionary<int, EventEntry>();
        static readonly Dictionary<string, Texture2D> qheadCache = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        static DateTime lastWriteUtc = DateTime.MinValue;

        static readonly Dictionary<string, TagKind> tagKinds = new Dictionary<string, TagKind>(StringComparer.Ordinal);
        static bool tagKindsReady;

        public static int Count { get { return entries.Count; } }

        public static string CatalogPath
        {
            get { return Path.Combine(Mod.Root, "events.txt"); }
        }

        static void InitTagKinds()
        {
            if (tagKindsReady) return;
            tagKindsReady = true;

            string[] routes = new string[] { "天王线", "朝廷线", "盟主线", "邪线", "东厂线" };
            for (int i = 0; i < routes.Length; i++) tagKinds[routes[i]] = TagKind.Route;

            string[] combos = new string[] {
                "云舟侠侣", "再世孟尝", "西域使节", "东瀛浪客", "欢喜冤家",
                "剑侠情缘", "紫兮衣兮", "共饮杜康", "食神", "一代宗师", "武林霸主"
            };
            for (int i = 0; i < combos.Length; i++) tagKinds[combos[i]] = TagKind.Combo;

            tagKinds["仅好感加成"] = TagKind.AffinityOnly;
        }

        static bool ContainsOrdinal(string haystack, string needle)
        {
            if (string.IsNullOrEmpty(haystack) || string.IsNullOrEmpty(needle)) return false;
            int max = haystack.Length - needle.Length;
            for (int i = 0; i <= max; i++)
            {
                bool ok = true;
                for (int j = 0; j < needle.Length; j++)
                {
                    if (haystack[i + j] != needle[j]) { ok = false; break; }
                }
                if (ok) return true;
            }
            return false;
        }

        public static TagKind ClassifyTag(string tag)
        {
            InitTagKinds();
            if (string.IsNullOrEmpty(tag)) return TagKind.Heroine;
            if (tag[0] == '\u26A0' || ContainsOrdinal(tag, "阻断") || ContainsOrdinal(tag, "避开"))
                return TagKind.Warning;
            TagKind k;
            if (tagKinds.TryGetValue(tag, out k)) return k;
            return TagKind.Heroine;
        }

        public static void Load(bool force)
        {
            try
            {
                string path = CatalogPath;
                if (!File.Exists(path))
                {
                    Log.Line("events.txt missing: " + path);
                    return;
                }
                DateTime wt = File.GetLastWriteTimeUtc(path);
                if (!force && entries.Count > 0 && wt == lastWriteUtc) return;

                entries.Clear();
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string raw = lines[i];
                    if (raw == null) continue;
                    if (i == 0 && raw.Length > 0 && raw[0] == '\uFEFF') raw = raw.Substring(1);
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#') continue;

                    string[] cols = line.Split('|');
                    if (cols.Length < 2) continue;
                    int id;
                    if (!int.TryParse(cols[0].Trim(), out id)) continue;

                    EventEntry e = new EventEntry();
                    e.Id = id;
                    e.Title = cols[1].Trim();
                    e.Avatars = cols.Length > 2 ? SplitCsv(cols[2]) : new string[0];
                    e.Tags = cols.Length > 3 ? SplitCsv(cols[3]) : new string[0];
                    e.Note = cols.Length > 4 ? cols[4].Trim() : "";
                    e.PrimaryName = cols.Length > 5 ? cols[5].Trim() : "";
                    entries[id] = e;
                }
                lastWriteUtc = wt;
                Log.Line("catalog loaded: " + entries.Count + " events from events.txt");
            }
            catch (Exception ex)
            {
                Errors.Record("catalog.load", ex);
                Log.Line("catalog load failed: " + ex.Message);
            }
        }

        public static IEnumerable<EventEntry> AllEntries()
        {
            return entries.Values;
        }

        static string[] SplitCsv(string s)
        {
            if (string.IsNullOrEmpty(s)) return new string[0];
            string[] parts = s.Split(',');
            List<string> list = new List<string>();
            for (int i = 0; i < parts.Length; i++)
            {
                string t = parts[i].Trim();
                if (t.Length > 0) list.Add(t);
            }
            return list.ToArray();
        }

        public static EventEntry GetOrFallback(int eventId, object questNode)
        {
            EventEntry e;
            if (entries.TryGetValue(eventId, out e)) return e;
            return BuildFallback(eventId, questNode);
        }

        // 兜底：若玩家加载了新增自定义闲逛事件的数据 Mod，自动从 TalkManager 抓取首句与人物 Q 头像。
        static EventEntry BuildFallback(int eventId, object questNode)
        {
            EventEntry fb = new EventEntry();
            fb.Id = eventId;
            fb.Title = "闲逛事件 #" + eventId;
            fb.IsFallback = true;

            try
            {
                int talkId = eventId;
                if (questNode != null)
                {
                    object endVal = Ngui.Get(questNode, "m_strEndEventValue");
                    int parsed;
                    if (endVal is string && int.TryParse(((string)endVal).Trim(), out parsed) && parsed > 0)
                        talkId = parsed;
                }

                Type gameType = Util.Find("Game");
                if (gameType == null) return fb;
                PropertyInfo tdProp = gameType.GetProperty("TalkData", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                object talkMgr = tdProp != null ? tdProp.GetValue(null, null) : null;
                if (talkMgr == null) return fb;

                MethodInfo getTypeNode = talkMgr.GetType().GetMethod("GetTalkTypeNode",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new Type[] { typeof(int) }, null);
                if (getTypeNode == null) return fb;

                object typeNode = getTypeNode.Invoke(talkMgr, new object[] { talkId });
                if (typeNode == null) return fb;

                IList talkList = Ngui.Get(typeNode, "m_TalkNodeList") as IList;
                if (talkList == null || talkList.Count == 0) return fb;

                List<string> avs = new List<string>();
                List<string> seenBase = new List<string>();
                string firstText = "";

                int scanMax = Math.Min(talkList.Count, 24);
                for (int i = 0; i < scanMax; i++)
                {
                    object tn = talkList[i];
                    if (tn == null) continue;
                    if (firstText.Length == 0)
                    {
                        string msg = Ngui.Get(tn, "m_strManager") as string;
                        if (!string.IsNullOrEmpty(msg))
                        {
                            msg = msg.Replace("\r", "").Replace("\n", " ").Trim();
                            if (msg.Length > 0) firstText = msg;
                        }
                    }

                    IList qList = Ngui.Get(tn, "m_TalkNpcQHeadNodeList") as IList;
                    if (qList == null) continue;
                    for (int j = 0; j < qList.Count && avs.Count < 4; j++)
                    {
                        object qn = qList[j];
                        if (qn == null) continue;
                        string q = Ngui.Get(qn, "m_strNpcQName") as string;
                        if (string.IsNullOrEmpty(q) || q == "0") continue;
                        if (q.StartsWith("100014_")) continue; // 优先非主角人物
                        int us = q.IndexOf('_');
                        string b = us > 0 ? q.Substring(0, us) : q;
                        if (seenBase.Contains(b)) continue;
                        seenBase.Add(b);
                        avs.Add(q);
                    }
                }

                if (avs.Count == 0) avs.Add("100014_04");
                fb.Avatars = avs.ToArray();
                if (firstText.Length > 0)
                {
                    if (firstText.Length > 26) fb.Note = firstText.Substring(0, 26) + "…";
                    else fb.Note = firstText;
                }
            }
            catch (Exception ex)
            {
                if (Config.Verbose) Log.Line("fallback resolve #" + eventId + ": " + ex.Message);
            }
            return fb;
        }

        // 运行时直接从游戏内置 Game.g_DevelopQHead AssetBundle 加载 Q 版人物立绘（640x640 RGBA32）。
        static FieldInfo qheadBundleField;
        static MethodInfo bundleLoadMethod;
        static bool bundleResolved;

        static void ResolveQHeadBundle()
        {
            if (bundleResolved) return;
            bundleResolved = true;
            try
            {
                Type gameType = Util.Find("Game");
                if (gameType == null) return;
                qheadBundleField = gameType.GetField("g_DevelopQHead", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (qheadBundleField != null)
                {
                    Type bt = qheadBundleField.FieldType;
                    bundleLoadMethod = bt.GetMethod("Load", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                        null, new Type[] { typeof(string) }, null);
                }
            }
            catch (Exception ex)
            {
                Log.Line("resolve g_DevelopQHead failed: " + ex.Message);
            }
        }

        public static bool IsBundleReady()
        {
            ResolveQHeadBundle();
            if (qheadBundleField == null || bundleLoadMethod == null) return false;
            try { return qheadBundleField.GetValue(null) != null; }
            catch { return false; }
        }

        public static Texture2D LoadQHead(string qName)
        {
            if (string.IsNullOrEmpty(qName)) return null;
            Texture2D cached;
            if (qheadCache.TryGetValue(qName, out cached))
            {
                if (cached != null) return cached;
                qheadCache.Remove(qName);
            }

            ResolveQHeadBundle();
            if (qheadBundleField == null || bundleLoadMethod == null) return null;

            try
            {
                object bundle = qheadBundleField.GetValue(null);
                if (bundle == null) return null;
                object res = bundleLoadMethod.Invoke(bundle, new object[] { "2dtexture/gameui/develop/developqhead/" + qName });
                Texture2D tex = res as Texture2D;
                if (tex != null) qheadCache[qName] = tex;
                return tex;
            }
            catch (Exception ex)
            {
                if (Config.Verbose) Log.Line("LoadQHead(" + qName + ") failed: " + ex.Message);
                return null;
            }
        }

        public static void ClearTextureCache()
        {
            qheadCache.Clear();
        }
    }
}
