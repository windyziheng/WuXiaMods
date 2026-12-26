// VanillaBugFix.cs - 原版 1.0.3.1 养成/大地图剧情漏存与写反标记运行时自动修复。
//
// 已确认的两项原版 1.0.3.1 数据/电影脚本缺陷：
//   1) 唐门大散手（DevelopQuestData.txt 行 3806–3816）：
//      「7900127 林救唐中慧·唐门大散手」与二段事件「7900129」的 iSaveQuestID 错填为 0
//      （仅领奖收尾对话 7900131 的 iSaveQuestID=1 会写入 m_DevelopQuestList）。
//      检测到 m_DevelopQuestList 含 7900131 时，自动补齐 7900127（防重复刷出）与 7900129（再世孟尝结算）。
//   2) 武当寿宴（M0007 电影脚本 GROUP[7]/GROUP[23]）：
//      QuestDataManager.txt 定义 10007001=武當幫古實、10007002=武當不幫古實，ChildEndData #79 要求 (6,0,10007001)。
//      但原版 M0007 电影脚本将两处 SetCollection 写反：选一不帮(20710003)写了 10007001，
//      选二力挺古实(20710004/20710005/20710006/20710007 -> 29910003)却误写了 10007002。
//      检测到 m_EventList 含力挺古实分支事件（20710004/20710005/20710006/20710007）且 m_CollectionList 含
//      误写标记 10007002 时，自动移除 10007002 并补入 10007001；未走该分支（选一）则保持原状不破坏。
//
// 空闲帧采用 (ps 引用 + list.Count + colTail) O(1) 缓存快路径，零扫描、零分配。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace ModManager
{
    public static class VanillaBugFix
    {
        const int TangmenEntryId = 7900127;
        const int TangmenEndFlagId = 7900129;
        const int TangmenDoneId = 7900131;

        const string WudangHelpCol = "10007001";
        const string WudangNoHelpCol = "10007002";
        const int WudangChooseHelpEvent = 20710004;
        const int WudangWinEvent = 20710005;
        const int WudangLoseEvent = 20710006;
        const int WudangEscapeEvent = 20710007;

        static float nextCheckAt;
        static bool reflResolved;
        static FieldInfo fPsInst;
        static FieldInfo fDevQuests;
        static FieldInfo fCollections;
        static FieldInfo fEvents;

        static object lastPs;
        static int lastDevCount = -1;
        static int lastColCount = -1;
        static int lastEvCount = -1;
        static string lastColTail = "";
        static int repairedCount;

        static bool ResolveReflection()
        {
            if (reflResolved) return fPsInst != null && fDevQuests != null;
            reflResolved = true;
            try
            {
                Type tPs = Util.Find("PlayerStatus");
                if (tPs == null) return false;
                const BindingFlags BF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
                fPsInst = tPs.GetField("m_Instance", BF);
                fDevQuests = tPs.GetField("m_DevelopQuestList", BF);
                fCollections = tPs.GetField("m_CollectionList", BF);
                fEvents = tPs.GetField("m_EventList", BF);
            }
            catch { }
            return fPsInst != null && fDevQuests != null;
        }

        static string GetTailStr(IList list)
        {
            if (list == null || list.Count == 0) return "";
            object v = list[list.Count - 1];
            return v != null ? v.ToString() : "";
        }

        static bool ContainsInt(IList list, int target)
        {
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                object o = list[i];
                if (o is int && (int)o == target) return true;
            }
            return false;
        }

        static bool ContainsStr(IList list, string target)
        {
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                object o = list[i];
                if (o != null && string.Equals(o.ToString().Trim(), target, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        static int RemoveExactStr(IList list, string target)
        {
            if (list == null) return 0;
            int removed = 0;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                object o = list[i];
                if (o != null && string.Equals(o.ToString().Trim(), target, StringComparison.Ordinal))
                {
                    list.RemoveAt(i);
                    removed++;
                }
            }
            return removed;
        }

        static bool IsWudangHelped(IList evList)
        {
            return ContainsInt(evList, WudangChooseHelpEvent) ||
                   ContainsInt(evList, WudangWinEvent) ||
                   ContainsInt(evList, WudangLoseEvent) ||
                   ContainsInt(evList, WudangEscapeEvent);
        }

        public static void Tick()
        {
            if (Time.realtimeSinceStartup < nextCheckAt) return;
            nextCheckAt = Time.realtimeSinceStartup + 0.5f;
            if (!ResolveReflection()) return;

            try
            {
                object ps = fPsInst.GetValue(null);
                if (ps == null)
                {
                    lastPs = null;
                    lastDevCount = -1;
                    lastColCount = -1;
                    lastEvCount = -1;
                    lastColTail = "";
                    return;
                }
                IList devList = fDevQuests.GetValue(ps) as IList;
                IList colList = fCollections != null ? fCollections.GetValue(ps) as IList : null;
                IList evList = fEvents != null ? fEvents.GetValue(ps) as IList : null;

                int devC = devList != null ? devList.Count : -1;
                int colC = colList != null ? colList.Count : -1;
                int evC = evList != null ? evList.Count : -1;
                string colTail = GetTailStr(colList);

                if (object.ReferenceEquals(ps, lastPs) &&
                    devC == lastDevCount &&
                    colC == lastColCount &&
                    evC == lastEvCount &&
                    string.Equals(colTail, lastColTail, StringComparison.Ordinal))
                {
                    return;
                }

                ReconcileTangmen(devList);
                ReconcileWudangBanquet(colList, evList);

                lastPs = ps;
                lastDevCount = devList != null ? devList.Count : -1;
                lastColCount = colList != null ? colList.Count : -1;
                lastEvCount = evList != null ? evList.Count : -1;
                lastColTail = GetTailStr(colList);
            }
            catch (Exception e)
            {
                Errors.Record("vanillafix.tick", e);
            }
        }

        static List<string> ReconcileTangmen(IList list)
        {
            List<string> added = new List<string>();
            if (list == null || !list.Contains(TangmenDoneId)) return added;

            if (!list.Contains(TangmenEntryId))
            {
                list.Add(TangmenEntryId);
                added.Add(TangmenEntryId.ToString());
            }
            if (!list.Contains(TangmenEndFlagId))
            {
                list.Add(TangmenEndFlagId);
                added.Add(TangmenEndFlagId.ToString());
            }

            if (added.Count > 0)
            {
                repairedCount += added.Count;
                Log.Line("[VanillaFix] 检测到 7900131 已完成，自动补齐原版 1.0.3.1 漏存标记: " + string.Join(", ", added.ToArray()));
            }
            return added;
        }

        static bool ReconcileWudangBanquet(IList colList, IList evList)
        {
            if (colList == null || !IsWudangHelped(evList)) return false;
            if (!ContainsStr(colList, WudangNoHelpCol)) return false;

            int removed = RemoveExactStr(colList, WudangNoHelpCol);
            bool addedHelp = false;
            if (!ContainsStr(colList, WudangHelpCol))
            {
                colList.Add(WudangHelpCol);
                addedHelp = true;
            }
            if (removed > 0 || addedHelp)
            {
                repairedCount++;
                Log.Line("[VanillaFix] 检测到武当寿宴已力挺古实(20710004/20710007)，将原版写反标记 10007002 修正为 10007001");
                return true;
            }
            return false;
        }

        public static string StatusAndRepairNow()
        {
            if (!ResolveReflection()) return "vanillafix: PlayerStatus reflection unavailable";
            object ps = fPsInst.GetValue(null);
            if (ps == null) return "vanillafix: no active save loaded (repairedTotal=" + repairedCount + ")";
            IList devList = fDevQuests.GetValue(ps) as IList;
            IList colList = fCollections != null ? fCollections.GetValue(ps) as IList : null;
            IList evList = fEvents != null ? fEvents.GetValue(ps) as IList : null;
            if (devList == null) return "vanillafix: m_DevelopQuestList is null";

            List<string> added = ReconcileTangmen(devList);
            bool wdFixed = ReconcileWudangBanquet(colList, evList);

            lastPs = ps;
            lastDevCount = devList.Count;
            lastColCount = colList != null ? colList.Count : -1;
            lastEvCount = evList != null ? evList.Count : -1;
            lastColTail = GetTailStr(colList);

            bool has7900131 = devList.Contains(TangmenDoneId);
            bool has7900127 = devList.Contains(TangmenEntryId);
            bool has7900129 = devList.Contains(TangmenEndFlagId);
            bool wdHelped = IsWudangHelped(evList);
            bool has10007001 = ContainsStr(colList, WudangHelpCol);
            bool has10007002 = ContainsStr(colList, WudangNoHelpCol);

            return "vanillafix: 7900131=" + has7900131 + " 7900127=" + has7900127 + " 7900129=" + has7900129 +
                   " | wudangHelped=" + wdHelped + " 10007001=" + has10007001 + " 10007002=" + has10007002 +
                   " | addedNow=" + (added.Count > 0 ? string.Join(",", added.ToArray()) : "none") +
                   " wdFixedNow=" + wdFixed +
                   " repairedTotal=" + repairedCount;
        }
    }
}
