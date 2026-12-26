// VanillaBugFix.cs - 原版 1.0.3.1 养成事件漏存标记运行时自动修复。
//
// 已知原版数据表缺陷：
//   DevelopQuestData.txt 中「7900127 林救唐中慧·唐门大散手」与「7900129 森林救人二段」
//   两行的 iSaveQuestID 错填为 0（仅领奖收尾对话 7900131 的 iSaveQuestID=1 会写入 m_DevelopQuestList）。
//   导致玩家赢下森林两连战并拿到《唐门大散手》《暴雨梨花》后：
//     1) 7900127 不在 m_DevelopQuestList 中，森林闲逛会重复刷出该事件；
//     2) 7900129 不在 m_DevelopQuestList 中，原版 ChildEndDataManager.CheckEnd() 判定
//        结局 #79「再世孟尝」条件 (6,0,7900129) 时永远不通过。
//
// 修复策略：
//   当检测到当前存档 PlayerStatus.m_DevelopQuestList 已包含 7900131（说明已战胜并领取奖励，
//   若战败则写入 7900132 而不会出现 7900131），自动补齐 7900127 与 7900129。
//   空闲帧采用 (ps 引用 + list.Count) O(1) 缓存快路径，零扫描、零分配。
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

        static float nextCheckAt;
        static bool reflResolved;
        static FieldInfo fPsInst;
        static FieldInfo fDevQuests;
        static object lastPs;
        static int lastCount = -1;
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
            }
            catch { }
            return fPsInst != null && fDevQuests != null;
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
                    lastCount = -1;
                    return;
                }
                IList list = fDevQuests.GetValue(ps) as IList;
                if (list == null) return;
                int count = list.Count;
                if (object.ReferenceEquals(ps, lastPs) && count == lastCount) return;

                Reconcile(list);
                lastPs = ps;
                lastCount = list.Count;
            }
            catch (Exception e)
            {
                Errors.Record("vanillafix.tick", e);
            }
        }

        static List<string> Reconcile(IList list)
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

        public static string StatusAndRepairNow()
        {
            if (!ResolveReflection()) return "vanillafix: PlayerStatus reflection unavailable";
            object ps = fPsInst.GetValue(null);
            if (ps == null) return "vanillafix: no active save loaded (repairedTotal=" + repairedCount + ")";
            IList list = fDevQuests.GetValue(ps) as IList;
            if (list == null) return "vanillafix: m_DevelopQuestList is null";

            List<string> added = Reconcile(list);
            lastPs = ps;
            lastCount = list.Count;
            bool has7900131 = list.Contains(TangmenDoneId);
            bool has7900127 = list.Contains(TangmenEntryId);
            bool has7900129 = list.Contains(TangmenEndFlagId);
            return "vanillafix: 7900131=" + has7900131 + " 7900127=" + has7900127 + " 7900129=" + has7900129 +
                   " addedNow=" + (added.Count > 0 ? string.Join(",", added.ToArray()) : "none") +
                   " repairedTotal=" + repairedCount;
        }
    }
}
