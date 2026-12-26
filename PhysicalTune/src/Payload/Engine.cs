// Engine.cs - PhysicalTune 核心：动态调整养成模式各行动的体力消耗。
//
// 机制（IL 实证，见 docs/design.md）：
//   养成界面 UIDevelop 的每个行动按钮点击时走
//     Game.DevelopBtnData.GetDevelopBtnDataNode(btnID) → DevelopBtnDataNode
//     PhysicalCheck(node.m_iPhy)      —— 体力够不够（门槛）
//     SetBtnEventValue()              —— m_iPhyType==0 时 m_iPhysical -= node.m_iPhy（实际扣减）
//   门槛与扣减读的是同一个数据表节点字段 m_iPhy（TextFiles\DevelopBtnData.txt 的 iPhy 列）。
//   生产类在小游戏结束回到养成时经 SetInitialState → m_iSmallGameBtnID 查同一节点再扣减，同样覆盖。
//   因此按用户配置（cost.<分类>，固定 0..10，大类统一）改写该类节点的 m_iPhy 即可一致调整消耗，
//   无需 IL hook；未设置/重置/停用时按缓存原值还原，游戏数据零残留。商店 80009 永不触碰。
//
// 分类（节点 m_iBtnType + m_iBtnID，对照 DevelopBtnData 表）：
//   btnType 1=生产(40001-40009) 2=忘忧谷技艺(50001-50008) 3=武艺(70001-70009/70014) 4=内功(60001-60014)
//   btnType 0：10001-10006=打杂 20001-20006=基本功 30001-30009=闲逛 80007=驿站 80009=商店
//   数据 Mod（如 neigongkexiulian）新增的内功行（btnType=4）自动归入内功类统一调整。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace PhysicalTune
{
    public static class Engine
    {
        public sealed class NodeState
        {
            public int Original;      // 首次见到（或外部改动后重新基线）的 m_iPhy
            public int LastApplied;   // 本 Mod 最近一次写入值（用于识别外部改动）
        }

        // 节点实例 → 状态。数据表热重载会换新实例：新实例重新基线，旧实例随 Prune 清除。
        static readonly Dictionary<object, NodeState> states = new Dictionary<object, NodeState>();

        static object manager;          // DevelopBtnDataManager 实例
        static IList nodeList;          // 管理器内的节点列表（List 形态）
        static IDictionary nodeDict;    // 或 Dictionary 形态（值=节点）
        static FieldInfo fPhy;          // DevelopBtnDataNode.m_iPhy（必需）
        static FieldInfo fId;           // m_iBtnID（必需）
        static FieldInfo fType;         // m_iBtnType（可选，分类用）
        static FieldInfo fMovie;        // m_strMovie（可选，无 btnType 时打杂兜底分类）
        static bool resolved;
        static string resolveNote = "";

        public static bool IsApplied { get; private set; }
        public static int LastChanged { get; private set; }
        public static string ResolveNote { get { return resolveNote; } }

        static readonly HashSet<string> DazaMovies = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "Clean", "Water", "Firewood", "Clothes", "Tea", "Surusumi" };

        // ── 反射解析（游戏程序集已在内存解密，Util.Find 直读活体类型） ──
        public static bool Resolve()
        {
            if (resolved && manager != null && (nodeList != null || nodeDict != null)) return true;
            resolved = false;
            resolveNote = "";
            try
            {
                Type game = Util.Find("Heluo.Wulin.Game");
                if (game != null)
                {
                    PropertyInfo p = game.GetProperty("DevelopBtnData",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    if (p != null) manager = p.GetValue(null, null);
                }
                if (manager == null) manager = Util.GetSingleton("Heluo.Wulin.DevelopBtnDataManager");
                if (manager == null) { resolveNote = "DevelopBtnDataManager 实例未找到（游戏未加载数据？）"; return false; }

                // 节点容器：优先元素类型为 DevelopBtnDataNode 的泛型 IList/IDictionary，
                // 其次任意泛型 IList/IDictionary（与 ModOps.ReloadDataManagers 同思路）。
                IList fallbackList = null;
                IDictionary fallbackDict = null;
                foreach (FieldInfo fi in manager.GetType().GetFields(Util.All))
                {
                    if (fi.IsStatic) continue;
                    bool isList = typeof(IList).IsAssignableFrom(fi.FieldType);
                    bool isDict = typeof(IDictionary).IsAssignableFrom(fi.FieldType);
                    if (!isList && !isDict) continue;
                    object val = fi.GetValue(manager);
                    if (val == null) continue;
                    bool exact = fi.FieldType.IsGenericType &&
                        fi.FieldType.GetGenericArguments()[fi.FieldType.GetGenericArguments().Length - 1].Name == "DevelopBtnDataNode";
                    if (isList)
                    {
                        IList list = (IList)val;
                        if (exact) { nodeList = list; nodeDict = null; break; }
                        if (fallbackList == null && fi.FieldType.IsGenericType) fallbackList = list;
                    }
                    else
                    {
                        IDictionary dict = (IDictionary)val;
                        if (exact) { nodeDict = dict; nodeList = null; break; }
                        if (fallbackDict == null && fi.FieldType.IsGenericType) fallbackDict = dict;
                    }
                }
                if (nodeList == null && nodeDict == null)
                {
                    nodeList = fallbackList;
                    nodeDict = nodeList == null ? fallbackDict : null;
                }
                int count = NodeCount;
                if (count == 0) { resolveNote = "管理器内未找到非空节点容器"; return false; }

                Type nt = null;
                foreach (object node in EachNode()) { nt = node.GetType(); break; }
                fPhy = Util.FindField(nt, "m_iPhy");
                fId = Util.FindField(nt, "m_iBtnID");
                fType = Util.FindField(nt, "m_iBtnType");
                fMovie = Util.FindField(nt, "m_strMovie");
                if (fPhy == null || fId == null)
                { resolveNote = "节点字段缺失: m_iPhy=" + (fPhy != null) + " m_iBtnID=" + (fId != null); return false; }

                resolved = true;
                resolveNote = "nodes=" + count + " container=" + (nodeList != null ? "list" : "dict") +
                              " nodeType=" + nt.FullName +
                              " btnTypeField=" + (fType != null ? "yes" : "NO(按ID兜底分类)");
                return true;
            }
            catch (Exception e)
            {
                resolveNote = e.GetType().Name + ": " + e.Message;
                Errors.Record("resolve", e);
                return false;
            }
        }

        // 统一节点枚举（List/Dictionary 两种容器形态）。
        static IEnumerable<object> EachNode()
        {
            if (nodeList != null)
            {
                foreach (object node in nodeList) if (node != null) yield return node;
            }
            else if (nodeDict != null)
            {
                foreach (object node in nodeDict.Values) if (node != null) yield return node;
            }
        }

        public static int NodeCount
        {
            get
            {
                if (nodeList != null) return nodeList.Count;
                if (nodeDict != null) return nodeDict.Count;
                return 0;
            }
        }

        // 自检/诊断用节点枚举（解析失败时为空）。
        public static IEnumerable<object> Nodes()
        {
            if (!Resolve()) yield break;
            foreach (object node in EachNode()) yield return node;
        }

        public static int IdOf(object node)
        {
            try { return (int)fId.GetValue(node); } catch { return -1; }
        }

        public static int TypeOf(object node)
        {
            if (fType == null) return -1;
            try { return (int)fType.GetValue(node); } catch { return -1; }
        }

        public static int PhyOf(object node)
        {
            try { return (int)fPhy.GetValue(node); } catch { return 0; }
        }

        public static string Category(object node)
        {
            int id = IdOf(node), t = TypeOf(node);
            if (t == 1) return "output";
            if (t == 2) return "art";
            if (t == 3) return "routine";
            if (t == 4) return "neigong";
            if (t == 0 || t == -1)
            {
                if (id >= 10001 && id <= 10006)
                {
                    if (t == 0) return "daza";
                    // 无 btnType 字段时用动画名区分打杂与内功扩展（重号 ID）
                    string movie = fMovie != null ? fMovie.GetValue(node) as string : null;
                    if (movie != null && DazaMovies.Contains(movie.Split('|')[0])) return "daza";
                    return "neigong";
                }
                if (id >= 20001 && id <= 20006) return "basic";
                if (id >= 30001 && id <= 30009) return "wander";
                if (id == 80007) return "relay";
                if (id == 80009) return "store";
                if (t == -1 && id >= 10001) return "neigong";
            }
            return "other";
        }

        // 可调整判定：商店 80009 固定 0 消耗永不触碰；80001-80006/80008 是纯菜单按钮
        // （点击只展开子菜单，无体力门槛/扣减），也不参与。其余行动节点（含数据 Mod 新增）可调。
        public static bool IsAdjustable(object node)
        {
            int id = IdOf(node);
            if (id == Config.StoreId) return false;
            if (id >= 80001 && id <= 80008 && id != 80007) return false;
            return true;
        }

        public static int TargetFor(object node, int original)
        {
            if (!IsAdjustable(node)) return original;
            int cost;
            if (Config.TryCatCost(Category(node), out cost)) return Config.ClampCost(cost);
            return original;   // 无覆盖 = 数据表当前值（原版或数据 Mod 改后的值）
        }

        // 应用一轮：新节点基线化；外部改动（如数据 Mod 热重载原位改值）重新基线；
        // 目标值与当前值不同才写。返回本轮写入数。
        public static int ApplyAll()
        {
            if (!Resolve()) return 0;
            int changed = 0, total = 0;
            HashSet<object> live = new HashSet<object>();
            foreach (object node in EachNode())
            {
                if (!IsAdjustable(node)) continue;
                total++;
                live.Add(node);
                int cur = PhyOf(node);
                NodeState st;
                if (!states.TryGetValue(node, out st))
                {
                    st = new NodeState { Original = cur, LastApplied = cur };
                    states[node] = st;
                }
                else if (cur != st.LastApplied)
                {
                    // 外部改动了该节点（数据表重载等）：以新值为原值重新基线
                    st.Original = cur;
                    st.LastApplied = cur;
                }
                int target = TargetFor(node, st.Original);
                if (cur != target)
                {
                    fPhy.SetValue(node, target);
                    st.LastApplied = target;
                    changed++;
                }
                else st.LastApplied = cur;
            }
            // 清除已不在表内的旧实例（数据表整体重载后的遗留）
            if (states.Count > live.Count)
            {
                List<object> dead = new List<object>();
                foreach (object k in states.Keys) if (!live.Contains(k)) dead.Add(k);
                foreach (object k in dead) states.Remove(k);
            }
            LastChanged = changed;
            IsApplied = true;
            if (changed > 0 && Config.Verbose)
                Log.Line("apply: " + changed + "/" + total + " nodes changed");
            return changed;
        }

        // 还原全部缓存节点的原值（停用/移除时调用）。
        public static int RestoreAll()
        {
            int changed = 0;
            foreach (KeyValuePair<object, NodeState> e in states)
            {
                try
                {
                    int cur = PhyOf(e.Key);
                    if (cur != e.Value.Original)
                    {
                        fPhy.SetValue(e.Key, e.Value.Original);
                        changed++;
                    }
                }
                catch { }
            }
            states.Clear();
            IsApplied = false;
            if (changed > 0) Log.Line("restore: " + changed + " nodes back to original");
            return changed;
        }

        // ── 诊断输出 ──
        public static string Status()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("PhysicalTune status " + DateTime.Now.ToString("HH:mm:ss"));
            sb.AppendLine("resolve: " + (resolved ? "OK" : "FAIL") + "  " + resolveNote);
            sb.AppendLine("applied=" + IsApplied + " tracked=" + states.Count + " lastChanged=" + LastChanged);
            sb.AppendLine("config: 固定范围 " + Config.CostMin + ".." + Config.CostMax + "  catCosts=" + Config.CatCosts.Count);
            foreach (KeyValuePair<string, int> e in Config.CatCosts)
                sb.AppendLine("  cost." + e.Key + "=" + e.Value);
            return sb.ToString();
        }

        // list [分类|ID|名称子串]：id  type  分类  名称  原值  当前  目标
        public static string List(string filter)
        {
            if (!Resolve()) return "resolve FAIL: " + resolveNote;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("id      type  cat      name          orig  cur  target");
            int shown = 0;
            foreach (object node in EachNode())
            {
                int id = IdOf(node);
                string cat = Category(node);
                string name = Names.Display(id);
                if (!string.IsNullOrEmpty(filter) &&
                    cat.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    id.ToString(CultureInfo.InvariantCulture).IndexOf(filter, StringComparison.Ordinal) < 0)
                    continue;
                NodeState st;
                int orig = states.TryGetValue(node, out st) ? st.Original : PhyOf(node);
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "{0,-7} {1,4}  {2,-8} {3,-13} {4,4} {5,4} {6,6}",
                    id, TypeOf(node), cat, name, orig, PhyOf(node), TargetFor(node, orig)));
                shown++;
            }
            sb.AppendLine("(" + shown + " nodes)");
            return sb.ToString();
        }

        // 养成界面实时体力（验证扣减用）
        public static string DevPhysical()
        {
            StringBuilder sb = new StringBuilder();
            object dev = Util.GetLayer(Util.Find("Heluo.Wulin.UI.UIDevelop"));
            if (dev != null)
            {
                FieldInfo f = Util.FindField(dev.GetType(), "m_iPhysical");
                FieldInfo fNo = Util.FindField(dev.GetType(), "m_bNoEnoughPhysical");
                FieldInfo fMood = Util.FindField(dev.GetType(), "m_iMood");
                sb.AppendLine("UIDevelop: physical=" + (f != null ? Util.Format(f.GetValue(dev)) : "?") +
                              " noEnough=" + (fNo != null ? Util.Format(fNo.GetValue(dev)) : "?") +
                              " mood=" + (fMood != null ? Util.Format(fMood.GetValue(dev)) : "?"));
            }
            else sb.AppendLine("UIDevelop 未激活（不在养成模式）");
            object ps = Util.GetSingleton("Heluo.Wulin.PlayerStatus");
            if (ps != null)
            {
                FieldInfo f = Util.FindField(ps.GetType(), "m_iPhysical");
                sb.AppendLine("PlayerStatus.m_iPhysical = " + (f != null ? Util.Format(f.GetValue(ps)) : "?"));
            }
            return sb.ToString();
        }

        // 字段可写性往返测试（不动配置）：取首个节点 +1 再还原。
        public static bool FieldRoundTrip(out string detail)
        {
            detail = "";
            if (!Resolve() || NodeCount == 0) { detail = "no nodes"; return false; }
            object node = null;
            foreach (object n in EachNode()) { node = n; break; }
            if (node == null) { detail = "no nodes"; return false; }
            int cur = PhyOf(node);
            try
            {
                fPhy.SetValue(node, cur + 1);
                bool ok = PhyOf(node) == cur + 1;
                fPhy.SetValue(node, cur);
                detail = "node id=" + IdOf(node) + " write " + cur + "->" + (cur + 1) + "->" + cur + (ok ? " OK" : " MISMATCH");
                return ok && PhyOf(node) == cur;
            }
            catch (Exception e) { detail = e.GetType().Name + ": " + e.Message; return false; }
        }

        // ── 驿站结算补偿 ────────────────────────────────────────────────────────────
        // UIRelay.BtnLetterOnClick/BtnGiftsOnClick：先关 m_Group，再仅养成模式（m_iOpenType==0）
        // 调 UIDevelop.RelayEnd（硬编码 -4）。故驿站项表示"实际消耗"（默认 4）：ApplyAll 把门槛
        // 节点 80007 设为 X，本监视器在结算帧（驿站面板关闭 + 体力恰 -4）补偿 +(4-X)，
        // 使实际消耗恒等于 X；未设置时不补偿（保留原版门槛 3/消耗 4）。
        static object relayLayer, devLayer;
        static FieldInfo fRelayGroup, fRelayOpenType, fDevPhys;
        static MethodInfo mSetPhysical;
        static bool watchInit, prevRelayActive;
        static int prevPhys;

        public static void ResetRelayWatch() { watchInit = false; }

        static bool RelayActive()
        {
            GameObject go = Util.ControlGo(fRelayGroup.GetValue(relayLayer));
            return go != null && go.activeSelf;
        }

        static Type tRelayLayer, tDevelopLayer, tGameGlobal;
        static FieldInfo fGlobalDevelop;
        static float nextWatchLookup;

        static bool IsDevelopSceneOrUi()
        {
            try
            {
                if (string.Equals(Application.loadedLevelName, "Develop", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            catch { }
            if (fGlobalDevelop != null)
            {
                try { return (bool)fGlobalDevelop.GetValue(null); } catch { }
            }
            return false;
        }

        // 每帧调用（Driver）：跟踪驿站面板开关与体力差值，结算帧补偿。
        public static void TickRelayWatch(bool enabled)
        {
            if (!enabled) return;
            try
            {
                if (tGameGlobal == null)
                {
                    tGameGlobal = Util.Find("GameGlobal") ?? Util.Find("Heluo.Wulin.GameGlobal");
                    if (tGameGlobal != null) fGlobalDevelop = Util.FindField(tGameGlobal, "m_bUIDevelop");
                }
                if (!watchInit && !IsDevelopSceneOrUi()) return;
                if (devLayer is UnityEngine.Object && (UnityEngine.Object)devLayer == null) watchInit = false;
                if (relayLayer is UnityEngine.Object && (UnityEngine.Object)relayLayer == null) watchInit = false;
                if (!watchInit)
                {
                    float now = Time.realtimeSinceStartup;
                    if (now < nextWatchLookup) return;
                    nextWatchLookup = now + 0.5f;
                    if (tRelayLayer == null) tRelayLayer = Util.Find("Heluo.Wulin.UI.UIRelay");
                    if (tDevelopLayer == null) tDevelopLayer = Util.Find("Heluo.Wulin.UI.UIDevelop");
                    relayLayer = Util.GetLayer(tRelayLayer);
                    devLayer = Util.GetLayer(tDevelopLayer);
                    if (relayLayer == null || devLayer == null) return;
                    fRelayGroup = Util.FindField(relayLayer.GetType(), "m_Group");
                    fRelayOpenType = Util.FindField(relayLayer.GetType(), "m_iOpenType");
                    fDevPhys = Util.FindField(devLayer.GetType(), "m_iPhysical");
                    mSetPhysical = Util.MethodByArity(devLayer.GetType(), "SetPhysical", 0);
                    if (fRelayGroup == null || fDevPhys == null) return;
                    watchInit = true;
                    prevRelayActive = RelayActive();
                    prevPhys = (int)fDevPhys.GetValue(devLayer);
                    return;
                }
                bool curActive = RelayActive();
                int curPhys = (int)fDevPhys.GetValue(devLayer);
                if (enabled && prevRelayActive && !curActive && prevPhys - curPhys == 4)
                {
                    int openType = fRelayOpenType != null ? (int)fRelayOpenType.GetValue(relayLayer) : 0;
                    int x;
                    if (openType == 0 && Config.TryCatCost("relay", out x))
                    {
                        int comp = 4 - x;
                        if (comp != 0)
                        {
                            fDevPhys.SetValue(devLayer, curPhys + comp);
                            if (mSetPhysical != null) mSetPhysical.Invoke(devLayer, null);
                            Log.Line("relay settle: vanilla -4 compensated " + (comp > 0 ? "+" : "") + comp +
                                     " -> effective " + x);
                            curPhys += comp;
                        }
                    }
                }
                prevRelayActive = curActive;
                prevPhys = curPhys;
            }
            catch (Exception e) { Errors.Record("relaywatch", e); }
        }
    }
}
