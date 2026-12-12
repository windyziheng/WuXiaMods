// AffinityCalc.cs - 精确复刻原版送礼好感首匹配规则与性别系天赋缩放。
//
// 依据原版 IL（UIRelay.BtnGiftsOnClick + NpcDataManager.SetNpcFriendly）：
//   1. 遍历 ItemDataNode.m_strNpcLikeList，命中首个 m_iNpcID == npcId 即跳出，取 m_iValue
//   2. 未命中则无好感变化（HasEntry = false, RawValue = 0）
//   3. 天赋乘数：mult = 1f + PlayerStatus.m_Instance.GetTalentPercentValue(26 + GetNpcGender(npcId))
//   4. 实际结算值：Mathf.RoundToInt(mult * rawVal)（与 Unity/Mono 银行家舍入完全一致）
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace GiftAffinity
{
    public sealed class GiftDelta
    {
        public bool HasEntry;
        public int RawValue;
        public float TalentMult = 1f;
        public int ActualValue;
        public int DisplayValue;
        public int CurrentFriendly;
        public string NpcName = "";

        public bool HasChange
        {
            get { return HasEntry && DisplayValue != 0; }
        }

        public bool HasTalentEffect
        {
            get { return Config.ApplyTalent && Mathf.Abs(TalentMult - 1f) > 0.005f; }
        }
    }

    public static class AffinityCalc
    {
        static bool resolved;
        static Type tUIRelay;
        static Type tGame;
        static Type tPlayerStatus;
        static Type tLabelData;
        static Type tBtnData;

        static PropertyInfo pNpcData;
        static FieldInfo fPsInstance;
        static MethodInfo mGetGender;
        static MethodInfo mGetFriendly;
        static MethodInfo mGetNpcName;
        static MethodInfo mGetTalentPct;

        public static Type UIRelayType { get { string s; ResolveTypes(out s); return tUIRelay; } }
        public static Type LabelDataType { get { string s; ResolveTypes(out s); return tLabelData; } }
        public static Type BtnDataType { get { string s; ResolveTypes(out s); return tBtnData; } }

        public static bool ResolveTypes(out string note)
        {
            if (!resolved)
            {
                resolved = true;
                tUIRelay = Util.Find("Heluo.Wulin.UI.UIRelay");
                tGame = Util.Find("Game");
                tPlayerStatus = Util.Find("PlayerStatus");
                tLabelData = Util.Find("LabelData");
                tBtnData = Util.Find("BtnData");

                if (tGame != null)
                    pNpcData = tGame.GetProperty("NpcData", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

                if (tPlayerStatus != null)
                {
                    fPsInstance = tPlayerStatus.GetField("m_Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    mGetTalentPct = tPlayerStatus.GetMethod("GetTalentPercentValue",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                        null, new Type[] { typeof(int) }, null);
                }

                Type tNpcMgr = Util.Find("NpcDataManager");
                if (tNpcMgr == null && pNpcData != null) tNpcMgr = pNpcData.PropertyType;
                if (tNpcMgr != null)
                {
                    mGetGender = tNpcMgr.GetMethod("GetNpcGender",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                        null, new Type[] { typeof(int) }, null);
                    mGetFriendly = tNpcMgr.GetMethod("GetNpcFriendly",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                        null, new Type[] { typeof(int) }, null);
                    mGetNpcName = tNpcMgr.GetMethod("GetNpcName",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                        null, new Type[] { typeof(int) }, null);
                }
            }

            List<string> missing = new List<string>();
            if (tUIRelay == null) missing.Add("UIRelay");
            if (pNpcData == null) missing.Add("Game.NpcData");
            if (fPsInstance == null) missing.Add("PlayerStatus.m_Instance");
            if (mGetGender == null) missing.Add("NpcDataManager.GetNpcGender");
            if (mGetFriendly == null) missing.Add("NpcDataManager.GetNpcFriendly");
            if (mGetNpcName == null) missing.Add("NpcDataManager.GetNpcName");
            if (mGetTalentPct == null) missing.Add("PlayerStatus.GetTalentPercentValue");
            if (tLabelData == null) missing.Add("LabelData");
            if (tBtnData == null) missing.Add("BtnData");

            if (missing.Count == 0)
            {
                note = "UIRelay + NpcDataManager + PlayerStatus.GetTalentPercentValue + LabelData/BtnData";
                return true;
            }
            note = "missing: " + string.Join(", ", missing.ToArray());
            return false;
        }

        static object GetNpcDataMgr()
        {
            string s;
            ResolveTypes(out s);
            if (pNpcData == null) return null;
            try { return pNpcData.GetValue(null, null); }
            catch { return null; }
        }

        public static int GetNpcGender(int npcId)
        {
            object mgr = GetNpcDataMgr();
            if (mgr == null || mGetGender == null) return 0;
            try
            {
                object v = mGetGender.Invoke(mgr, new object[] { npcId });
                return v is int ? (int)v : 0;
            }
            catch { return 0; }
        }

        public static int GetNpcFriendly(int npcId)
        {
            object mgr = GetNpcDataMgr();
            if (mgr == null || mGetFriendly == null) return 0;
            try
            {
                object v = mGetFriendly.Invoke(mgr, new object[] { npcId });
                return v is int ? (int)v : 0;
            }
            catch { return 0; }
        }

        public static string GetNpcName(int npcId)
        {
            object mgr = GetNpcDataMgr();
            if (mgr == null || mGetNpcName == null) return "";
            try
            {
                object v = mGetNpcName.Invoke(mgr, new object[] { npcId });
                return v as string ?? "";
            }
            catch { return ""; }
        }

        public static float GetTalentMultiplier(int npcId)
        {
            string s;
            ResolveTypes(out s);
            if (fPsInstance == null || mGetTalentPct == null) return 1f;
            try
            {
                object ps = fPsInstance.GetValue(null);
                if (ps == null) return 1f;
                int gender = GetNpcGender(npcId);
                object pctObj = mGetTalentPct.Invoke(ps, new object[] { 26 + gender });
                float pct = pctObj is float ? (float)pctObj : 0f;
                return 1f + pct;
            }
            catch { return 1f; }
        }

        public static int ApplyScale(int rawValue, float mult)
        {
            return Mathf.RoundToInt(mult * rawValue);
        }

        // 严格复刻原版首匹配规则：取 m_strNpcLikeList 中第一个 m_iNpcID == npcId 的节点
        public static int GetRawValue(object itemDataNode, int npcId, out bool found)
        {
            found = false;
            if (itemDataNode == null || npcId <= 0) return 0;
            try
            {
                IList list = Ngui.Get(itemDataNode, "m_strNpcLikeList") as IList;
                if (list == null) return 0;
                for (int i = 0; i < list.Count; i++)
                {
                    object node = list[i];
                    if (node == null) continue;
                    object idObj = Ngui.Get(node, "m_iNpcID");
                    if (idObj is int && (int)idObj == npcId)
                    {
                        found = true;
                        object valObj = Ngui.Get(node, "m_iValue");
                        return valObj is int ? (int)valObj : 0;
                    }
                }
            }
            catch { }
            return 0;
        }

        public static GiftDelta Compute(object itemDataNode, int npcId)
        {
            GiftDelta d = new GiftDelta();
            if (itemDataNode == null || npcId <= 0) return d;

            bool found;
            int raw = GetRawValue(itemDataNode, npcId, out found);
            d.HasEntry = found;
            d.RawValue = raw;
            d.TalentMult = GetTalentMultiplier(npcId);
            d.ActualValue = found ? ApplyScale(raw, d.TalentMult) : 0;
            d.DisplayValue = Config.ApplyTalent ? d.ActualValue : d.RawValue;
            d.CurrentFriendly = GetNpcFriendly(npcId);
            d.NpcName = GetNpcName(npcId);
            return d;
        }

        public static string FormatSigned(int v)
        {
            return v > 0 ? ("+" + v.ToString()) : v.ToString();
        }
    }
}
