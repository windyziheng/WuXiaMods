// RelayOverlay.cs - 驿站送礼界面（cFormRelay / UIRelay）好感度数值叠加标注引擎。
//
// 职责：
//   1. 挑选礼物页（BackpackGroup，12 条竖排竹简）：
//      仅在当前受礼侠客有好感度变化的礼物竹简下方挂出圆角数值签牌（无变化不标注）：
//        * 极喜（≥+50）：鎏金印签
//        * 喜爱（+1~+49）：青玉墨签
//        * 厌恶（<0）：朱红警示签
//      全部控件无 BoxCollider，完全不拦截悬停与点击。
//   2. 悬停明细（Config.ShowDetail）：在说明纸页内展示受礼侠客名、实际增减值、天赋倍率明细与当前好感。
//   3. 主界面已选礼物同步（Config.ShowSelected）：在已选礼物名称下方同步显示好感变化，切人即时刷新。
//   4. 严格排除战斗选道具（m_bBattle）与寄信模式（m_iRelayType != 0）；停用时 Teardown 彻底销毁零残留。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace GiftAffinity
{
    public static class RelayOverlay
    {
        const int MaxSlots = 12;

        sealed class SlotBadge
        {
            public GameObject Root;
            public RoundRef BgRef;
            public RoundRef BdRef;
            public object Label;
        }

        sealed class PillWidget
        {
            public GameObject Root;
            public RoundRef BgRef;
            public RoundRef BdRef;
            public object Label;
            public int BuiltWidth;
        }

        static GameObject bagRoot;
        static GameObject mainRoot;
        static Component boundRelay;
        static object uiFont;
        static bool globalChecked;
        static FieldInfo fGlobalCFormOpen, fGlobalDevelop;

        static readonly SlotBadge[] slotBadges = new SlotBadge[MaxSlots];
        static PillWidget detailPill;
        static PillWidget noNpcPill;
        static PillWidget mainPill;

        static string lastSignature = "";
        static bool forceDirty = true;

        // 诊断统计（供 gift status 读取）
        public static int LastNpcId = -1;
        public static string LastNpcName = "";
        public static int LastNpcFriendly;
        public static float LastTalentMult = 1f;
        public static int LastVisibleBadges;
        public static int LastHoveredSlot = -1;
        public static bool LastBagActive;
        public static bool LastMainActive;

        public static bool HasOverlayObjects
        {
            get { return bagRoot != null || mainRoot != null; }
        }

        // 三档分级配色（贴合水墨竹简宣纸质感，高对比易扫读）
        static readonly Color HighBg = new Color(0.36f, 0.22f, 0.03f, 0.96f);
        static readonly Color HighBd = new Color(0.98f, 0.84f, 0.36f, 1.00f);
        static readonly Color HighTx = new Color(1.00f, 0.96f, 0.72f, 1.00f);

        static readonly Color PosBg = new Color(0.05f, 0.29f, 0.20f, 0.96f);
        static readonly Color PosBd = new Color(0.30f, 0.86f, 0.58f, 1.00f);
        static readonly Color PosTx = new Color(0.93f, 1.00f, 0.95f, 1.00f);

        static readonly Color NegBg = new Color(0.46f, 0.08f, 0.08f, 0.96f);
        static readonly Color NegBd = new Color(0.98f, 0.36f, 0.30f, 1.00f);
        static readonly Color NegTx = new Color(1.00f, 0.90f, 0.88f, 1.00f);

        static readonly Color HintBg = new Color(0.10f, 0.16f, 0.18f, 0.90f);
        static readonly Color HintBd = new Color(0.42f, 0.64f, 0.66f, 0.82f);
        static readonly Color HintTx = new Color(0.88f, 0.94f, 0.92f, 1.00f);

        public static void MarkDirty()
        {
            forceDirty = true;
            lastSignature = "";
        }

        public static void Teardown()
        {
            if (bagRoot != null) UnityEngine.Object.Destroy(bagRoot);
            if (mainRoot != null) UnityEngine.Object.Destroy(mainRoot);
            bagRoot = null;
            mainRoot = null;
            boundRelay = null;
            detailPill = null;
            noNpcPill = null;
            mainPill = null;
            for (int i = 0; i < MaxSlots; i++) slotBadges[i] = null;
            lastSignature = "";
            forceDirty = true;
            LastVisibleBadges = 0;
            LastBagActive = false;
            LastMainActive = false;
        }

        public static Component FindUIRelay()
        {
            Type rt = AffinityCalc.UIRelayType;
            if (rt == null) return null;
            object layer = Util.GetLayer(rt);
            Component c = layer as Component;
            if (c != null && c.gameObject != null && c.gameObject.activeInHierarchy) return c;
            GameObject go = Util.FindUiChild("cFormRelay");
            if (go == null) return null;
            return go.GetComponent(rt);
        }

        static bool IsRelayIdleContext()
        {
            if (!globalChecked)
            {
                globalChecked = true;
                Type gg = Util.Find("GameGlobal");
                if (gg != null)
                {
                    fGlobalCFormOpen = Util.FindField(gg, "m_bCFormOpen");
                    fGlobalDevelop = Util.FindField(gg, "m_bUIDevelop");
                }
            }
            if (fGlobalCFormOpen == null || fGlobalDevelop == null) return false;
            try
            {
                if (fGlobalCFormOpen.GetValue(null) is bool && (bool)fGlobalCFormOpen.GetValue(null)) return false;
                if (fGlobalDevelop.GetValue(null) is bool && (bool)fGlobalDevelop.GetValue(null)) return false;
                return true;
            }
            catch { return false; }
        }

        public static void Tick()
        {
            if (!HasOverlayObjects && IsRelayIdleContext())
                return;

            Component relay = FindUIRelay();
            if (relay == null)
            {
                if (HasOverlayObjects) Teardown();
                return;
            }

            if (boundRelay != null && !object.ReferenceEquals(boundRelay, relay))
                Teardown();

            bool isBattle = BoolField(relay, "m_bBattle");
            int relayType = IntField(relay, "m_iRelayType");

            GameObject bagGo = ControlToGo(Ngui.Get(relay, "m_BackpackGroup"));
            GameObject grpGo = ControlToGo(Ngui.Get(relay, "m_Group"));
            bool bagActive = bagGo != null && bagGo.activeInHierarchy;
            bool grpActive = grpGo != null && grpGo.activeInHierarchy;

            LastBagActive = bagActive && !isBattle && relayType == 0;
            LastMainActive = grpActive && !bagActive && !isBattle && relayType == 0;

            // 战斗内选道具、寄信模式或驿站完全隐藏时，立即隐藏全部叠加标注
            if (isBattle || relayType != 0 || (!bagActive && !grpActive))
            {
                SetAllVisible(false);
                LastVisibleBadges = 0;
                LastHoveredSlot = -1;
                lastSignature = "off";
                return;
            }

            int npcId = GetSelectedNpcId(relay);
            int nowPage = IntField(relay, "m_iNowPage");
            int onePage = IntField(relay, "m_iOnePageItem");
            if (onePage <= 0) onePage = MaxSlots;

            IList storeList = Ngui.Get(relay, "m_StoreItemList") as IList;
            int storeCount = storeList != null ? storeList.Count : 0;

            object selectedItem = Ngui.Get(relay, "m_ItemDataNode");
            int selectedItemId = selectedItem != null ? IntField(selectedItem, "m_iItemID") : 0;

            GameObject giftIconGo = ControlToGo(Ngui.Get(relay, "m_GiftsItemIcon"));
            bool giftIconActive = giftIconGo != null && giftIconGo.activeInHierarchy;

            int hoveredSlot = bagActive ? FindHoveredSlot(relay) : -1;
            int curFriendly = npcId > 0 ? AffinityCalc.GetNpcFriendly(npcId) : -1;
            float mult = npcId > 0 ? AffinityCalc.GetTalentMultiplier(npcId) : 1f;

            LastNpcId = npcId;
            LastNpcName = npcId > 0 ? AffinityCalc.GetNpcName(npcId) : "";
            LastNpcFriendly = curFriendly;
            LastTalentMult = mult;
            LastHoveredSlot = hoveredSlot;

            string sig = (bagActive ? "1" : "0") + "|" + (grpActive ? "1" : "0") + "|" +
                         (giftIconActive ? "1" : "0") + "|" + npcId + "|" + nowPage + "|" +
                         storeCount + "|" + hoveredSlot + "|" + selectedItemId + "|" +
                         curFriendly + "|" + Mathf.RoundToInt(mult * 100f) + "|" + Config.Version;

            if (!forceDirty && sig == lastSignature && HasOverlayObjects) return;
            forceDirty = false;
            lastSignature = sig;

            if (uiFont == null) uiFont = Ngui.FindUIFont("ChnieseFont");
            if (uiFont == null) return;

            boundRelay = relay;

            int prevOff = Ngui.DepthOffset;
            Ngui.DepthOffset = 0;
            try
            {
                if (bagActive)
                    UpdateBackpackBadges(relay, bagGo, npcId, nowPage, onePage, storeList, hoveredSlot);
                else if (bagRoot != null && bagRoot.activeSelf)
                    bagRoot.SetActive(false);

                if (grpActive && !bagActive && Config.ShowSelected && giftIconActive && selectedItem != null && npcId > 0)
                    UpdateMainSelectedBadge(relay, grpGo, selectedItem, npcId);
                else if (mainRoot != null && mainRoot.activeSelf)
                    mainRoot.SetActive(false);
            }
            finally
            {
                Ngui.DepthOffset = prevOff;
            }
        }

        // ---------------------------------------------------------------- 12 条竹简叠加签牌 + 悬停明细

        static void UpdateBackpackBadges(Component relay, GameObject bagGo, int npcId,
            int nowPage, int onePage, IList storeList, int hoveredSlot)
        {
            if (bagRoot == null)
            {
                bagRoot = Ngui.Node("GiftAffinity_BagRoot", bagGo.transform, Vector3.zero);
                bagRoot.layer = bagGo.layer;
            }
            if (!bagRoot.activeSelf) bagRoot.SetActive(true);

            // 读取 12 个 LblAmount 控件（精确映射 slot 0..11 的屏幕位置与深度）
            // 原版 slot 0 的 LblAmount 比其余 11 格低 4px（84 vs 88），取众数/最大 Y 统一为一条水平基线
            Dictionary<int, GameObject> amtBySlot = MapControlsByLabelIndex(Ngui.Get(relay, "m_LblAmountList") as IList);
            int baseDepth = ReadWidgetDepth(FirstValue(amtBySlot), 20) + 12;
            float baseAmtY = float.MinValue;
            foreach (KeyValuePair<int, GameObject> kv in amtBySlot)
            {
                if (kv.Value == null) continue;
                float y = kv.Value.transform.localPosition.y;
                if (y > baseAmtY) baseAmtY = y;
            }
            if (baseAmtY < -10000f) baseAmtY = 88f;
            float badgeY = baseAmtY - 44f;

            int visibleCount = 0;
            for (int s = 0; s < MaxSlots; s++)
            {
                GameObject amtGo;
                amtBySlot.TryGetValue(s, out amtGo);

                bool show = false;
                GiftDelta delta = null;

                if (npcId > 0 && amtGo != null && amtGo.activeSelf && storeList != null)
                {
                    int storeIdx = (nowPage - 1) * onePage + s;
                    if (storeIdx >= 0 && storeIdx < storeList.Count)
                    {
                        object bpNode = storeList[storeIdx];
                        object itemNode = bpNode != null ? Ngui.Get(bpNode, "_ItemDataNode") : null;
                        if (itemNode != null)
                        {
                            delta = AffinityCalc.Compute(itemNode, npcId);
                            if (delta.HasChange) show = true;
                        }
                    }
                }

                if (!show)
                {
                    if (slotBadges[s] != null && slotBadges[s].Root != null && slotBadges[s].Root.activeSelf)
                        slotBadges[s].Root.SetActive(false);
                    continue;
                }

                // 统一水平基线挂在竹简下沿与宣纸上缘空廊内
                Vector3 pos = new Vector3(amtGo.transform.localPosition.x, badgeY, 0f);
                EnsureAndSetSlotBadge(s, pos, delta.DisplayValue, baseDepth, bagGo.layer);
                visibleCount++;
            }
            LastVisibleBadges = visibleCount;

            // 未选择受礼侠客时的温和提示（置于说明宣纸卡片底端居中空区）
            GameObject bigNameGo = ControlToGo(Ngui.Get(relay, "m_BigItemName"));
            int detailDepth = ReadWidgetDepth(bigNameGo, 20) + 12;
            Vector3 bottomCenterPos = new Vector3(-8f, -396f, 0f);

            if (npcId <= 0)
            {
                HidePill(detailPill);
                noNpcPill = ShowPill(noNpcPill, bagRoot.transform, "NoNpcHint", bottomCenterPos,
                    "请先在左侧选择受礼侠客，即可显示送礼好感数值", 20, HintBg, HintBd, HintTx, detailDepth, bagGo.layer);
                return;
            }
            HidePill(noNpcPill);

            // 悬停礼物的详细好感提示（置于宣纸底端居中空区，彻底避开多行物品说明与大图标）
            bool showDetail = false;
            if (Config.ShowDetail && hoveredSlot >= 0 && storeList != null && bigNameGo != null && bigNameGo.activeSelf)
            {
                int hIdx = (nowPage - 1) * onePage + hoveredSlot;
                if (hIdx >= 0 && hIdx < storeList.Count)
                {
                    object bp = storeList[hIdx];
                    object itemNode = bp != null ? Ngui.Get(bp, "_ItemDataNode") : null;
                    if (itemNode != null)
                    {
                        GiftDelta hd = AffinityCalc.Compute(itemNode, npcId);
                        if (hd.HasChange)
                        {
                            showDetail = true;
                            string text = BuildDetailText(hd);
                            Color bg, bd, tx;
                            PickTierColors(hd.DisplayValue, out bg, out bd, out tx);
                            detailPill = ShowPill(detailPill, bagRoot.transform, "HoverDetailPill", bottomCenterPos,
                                text, 22, bg, bd, tx, detailDepth, bagGo.layer);
                        }
                    }
                }
            }
            if (!showDetail) HidePill(detailPill);
        }

        // ---------------------------------------------------------------- 主界面已选礼物同步标注

        static void UpdateMainSelectedBadge(Component relay, GameObject grpGo, object selectedItem, int npcId)
        {
            GiftDelta delta = AffinityCalc.Compute(selectedItem, npcId);
            if (!delta.HasChange)
            {
                if (mainRoot != null && mainRoot.activeSelf) mainRoot.SetActive(false);
                return;
            }

            if (mainRoot == null)
            {
                mainRoot = Ngui.Node("GiftAffinity_MainRoot", grpGo.transform, Vector3.zero);
                mainRoot.layer = grpGo.layer;
            }
            if (!mainRoot.activeSelf) mainRoot.SetActive(true);

            GameObject iconGo = ControlToGo(Ngui.Get(relay, "m_GiftsItemIcon"));
            GameObject btnChangeGo = ControlToGo(Ngui.Get(relay, "m_BtnChange"));
            GameObject btnGiftsGo = ControlToGo(Ngui.Get(relay, "m_BtnGifts"));
            Vector3 pillPos = new Vector3(452f, -188f, 0f);
            int depth = ReadWidgetDepth(iconGo, 25) + 12;
            if (btnChangeGo != null && btnGiftsGo != null)
            {
                Vector3 cp = btnChangeGo.transform.localPosition;
                Vector3 gp = btnGiftsGo.transform.localPosition;
                pillPos = new Vector3(gp.x, (cp.y + gp.y) * 0.5f, 0f);
            }
            else if (iconGo != null)
            {
                pillPos = iconGo.transform.localPosition + new Vector3(48f, -310f, 0f);
            }

            string text = "好感 " + AffinityCalc.FormatSigned(delta.DisplayValue);
            if (delta.HasTalentEffect)
                text += " (天赋×" + delta.TalentMult.ToString("0.##") + ")";
            else if (delta.CurrentFriendly >= 100 && delta.DisplayValue > 0)
                text += " (已满)";

            Color bg, bd, tx;
            PickTierColors(delta.DisplayValue, out bg, out bd, out tx);
            mainPill = ShowPill(mainPill, mainRoot.transform, "SelectedGiftPill", pillPos,
                text, 22, bg, bd, tx, depth, grpGo.layer);
        }

        // ---------------------------------------------------------------- 控件构建与更新

        static void EnsureAndSetSlotBadge(int slot, Vector3 pos, int value, int depth, int layer)
        {
            const int w = 68;
            const int h = 28;
            const int r = 10;

            Color bg, bd, tx;
            PickTierColors(value, out bg, out bd, out tx);
            string text = AffinityCalc.FormatSigned(value);

            SlotBadge b = slotBadges[slot];
            if (b == null || b.Root == null)
            {
                b = new SlotBadge();
                b.Root = Ngui.Node("SlotBadge_" + slot, bagRoot.transform, pos);
                b.BgRef = UiKit.RoundSolid(b.Root.transform, "Bg", Vector3.zero, w, h, r, bg, depth);
                b.BdRef = UiKit.RoundFrame(b.Root.transform, "Bd", Vector3.zero, w, h, r, 2, bd, depth + 1);
                GameObject lblGo = Ngui.Node("Lbl", b.Root.transform, Vector3.zero);
                b.Label = Ngui.Label(lblGo, uiFont, text, 20, tx, depth + 2, "Center", "Center", false, 0);
                FitSingleLine(b.Label, w - 8, h - 4);
                ApplyCrispShadow(b.Label);
                SetLayerRecursive(b.Root, layer);
                slotBadges[slot] = b;
            }
            else
            {
                b.Root.transform.localPosition = pos;
                b.BgRef.SetColor(bg);
                b.BdRef.SetColor(bd);
                Ngui.SetText(b.Label, text);
                Ngui.SetColor(b.Label, tx);
            }
            if (!b.Root.activeSelf) b.Root.SetActive(true);
        }

        static PillWidget ShowPill(PillWidget p, Transform parent, string name, Vector3 pos,
            string text, int fontSize, Color bg, Color bd, Color tx, int depth, int layer)
        {
            int w = MakeEven(Mathf.Max(124, Mathf.RoundToInt(EstimateTextWidth(text, fontSize)) + 36));
            int h = MakeEven(fontSize + 16);
            int r = Math.Min(12, (h / 2) & ~1);
            if (r < 6) r = 6;

            if (p != null && p.Root != null && Math.Abs(p.BuiltWidth - w) > 8)
            {
                UnityEngine.Object.Destroy(p.Root);
                p = null;
            }

            if (p == null || p.Root == null)
            {
                p = new PillWidget();
                p.BuiltWidth = w;
                p.Root = Ngui.Node(name, parent, pos);
                p.BgRef = UiKit.RoundSolid(p.Root.transform, "Bg", Vector3.zero, w, h, r, bg, depth);
                p.BdRef = UiKit.RoundFrame(p.Root.transform, "Bd", Vector3.zero, w, h, r, 2, bd, depth + 1);
                GameObject lblGo = Ngui.Node("Lbl", p.Root.transform, Vector3.zero);
                p.Label = Ngui.Label(lblGo, uiFont, text, fontSize, tx, depth + 2, "Center", "Center", false, 0);
                ApplyCrispShadow(p.Label);
                SetLayerRecursive(p.Root, layer);
            }
            else
            {
                p.Root.transform.localPosition = pos;
                p.BgRef.SetColor(bg);
                p.BdRef.SetColor(bd);
                Ngui.SetText(p.Label, text);
                Ngui.SetColor(p.Label, tx);
            }
            if (!p.Root.activeSelf) p.Root.SetActive(true);
            return p;
        }

        static void HidePill(PillWidget p)
        {
            if (p != null && p.Root != null && p.Root.activeSelf)
                p.Root.SetActive(false);
        }

        static void SetAllVisible(bool on)
        {
            if (bagRoot != null && bagRoot.activeSelf != on) bagRoot.SetActive(on);
            if (mainRoot != null && mainRoot.activeSelf != on) mainRoot.SetActive(on);
        }

        static string BuildDetailText(GiftDelta d)
        {
            string who = string.IsNullOrEmpty(d.NpcName) ? "目标侠客" : d.NpcName;
            string s = "对 " + who + " 好感 " + AffinityCalc.FormatSigned(d.DisplayValue);
            if (d.HasTalentEffect)
            {
                s += "  (基础" + AffinityCalc.FormatSigned(d.RawValue) + " · 天赋×" + d.TalentMult.ToString("0.##") + ")";
            }
            if (d.CurrentFriendly >= 0)
            {
                s += "   当前 " + d.CurrentFriendly + "/100";
                if (d.CurrentFriendly >= 100 && d.DisplayValue > 0) s += " 已满";
            }
            return s;
        }

        static void PickTierColors(int val, out Color bg, out Color bd, out Color tx)
        {
            if (val < 0)
            {
                bg = NegBg; bd = NegBd; tx = NegTx;
            }
            else if (val >= 50)
            {
                bg = HighBg; bd = HighBd; tx = HighTx;
            }
            else
            {
                bg = PosBg; bd = PosBd; tx = PosTx;
            }
        }

        // ---------------------------------------------------------------- UIRelay 反射辅助与诊断

        public static int GetSelectedNpcId(Component relay)
        {
            if (relay == null) return -1;
            int idx = IntField(relay, "m_iIndex");
            if (idx < 0) return -1;
            IList friends = Ngui.Get(relay, "m_FriendList") as IList;
            if (friends == null || idx >= friends.Count) return -1;
            object node = friends[idx];
            return node != null ? IntField(node, "m_iNpcID") : -1;
        }

        static int FindHoveredSlot(Component relay)
        {
            IList onItems = Ngui.Get(relay, "m_OnItemList") as IList;
            Type bdType = AffinityCalc.BtnDataType;
            if (onItems == null || bdType == null) return -1;
            for (int i = 0; i < onItems.Count; i++)
            {
                GameObject go = ControlToGo(onItems[i]);
                if (go == null || !go.activeSelf) continue;
                Component bd = go.GetComponent(bdType);
                if (bd != null) return IntField(bd, "m_iBtnID");
            }
            return -1;
        }

        static Dictionary<int, GameObject> MapControlsByLabelIndex(IList list)
        {
            Dictionary<int, GameObject> map = new Dictionary<int, GameObject>();
            Type ldType = AffinityCalc.LabelDataType;
            if (list == null || ldType == null) return map;
            for (int i = 0; i < list.Count; i++)
            {
                GameObject go = ControlToGo(list[i]);
                if (go == null) continue;
                Component ld = go.GetComponent(ldType);
                if (ld == null) continue;
                int idx = IntField(ld, "m_iIndex");
                map[idx] = go;
            }
            return map;
        }

        public static string DumpLayout()
        {
            Component relay = FindUIRelay();
            if (relay == null) return "cFormRelay not found";
            StringBuilder sb = new StringBuilder();
            Dictionary<int, GameObject> amts = MapControlsByLabelIndex(Ngui.Get(relay, "m_LblAmountList") as IList);
            sb.AppendLine("LblAmount slots (" + amts.Count + "):");
            for (int s = 0; s < MaxSlots; s++)
            {
                GameObject g;
                if (amts.TryGetValue(s, out g) && g != null)
                {
                    Vector3 p = g.transform.localPosition;
                    sb.AppendLine("  slot " + s + ": pos=(" + p.x.ToString("0.#") + "," + p.y.ToString("0.#") +
                                  ") active=" + g.activeSelf + " depth=" + ReadWidgetDepth(g, -1));
                }
            }
            GameObject big = ControlToGo(Ngui.Get(relay, "m_BigItemName"));
            GameObject exp = ControlToGo(Ngui.Get(relay, "m_LabelExplain"));
            GameObject ico = ControlToGo(Ngui.Get(relay, "m_ItemBigIcon"));
            GameObject gico = ControlToGo(Ngui.Get(relay, "m_GiftsItemIcon"));
            GameObject glbl = ControlToGo(Ngui.Get(relay, "m_LabelItemName"));
            if (big != null) sb.AppendLine("BigItemName: pos=" + FmtV(big.transform.localPosition) + " depth=" + ReadWidgetDepth(big, -1));
            if (exp != null) sb.AppendLine("LabelExplain: pos=" + FmtV(exp.transform.localPosition) + " depth=" + ReadWidgetDepth(exp, -1));
            if (ico != null) sb.AppendLine("ItemBigIcon: pos=" + FmtV(ico.transform.localPosition) + " depth=" + ReadWidgetDepth(ico, -1));
            if (gico != null) sb.AppendLine("GiftsItemIcon: pos=" + FmtV(gico.transform.localPosition) + " depth=" + ReadWidgetDepth(gico, -1));
            if (glbl != null) sb.AppendLine("LabelItemName: pos=" + FmtV(glbl.transform.localPosition) + " parent=" + (glbl.transform.parent != null ? glbl.transform.parent.name : "null") + " depth=" + ReadWidgetDepth(glbl, -1));
            return sb.ToString().TrimEnd();
        }

        static string FmtV(Vector3 v)
        {
            return "(" + v.x.ToString("0.#") + "," + v.y.ToString("0.#") + ")";
        }

        static GameObject FirstValue(Dictionary<int, GameObject> dict)
        {
            foreach (KeyValuePair<int, GameObject> kv in dict)
                if (kv.Value != null) return kv.Value;
            return null;
        }

        static int ReadWidgetDepth(GameObject go, int fallback)
        {
            if (go == null) return fallback;
            try
            {
                Type wt = Ngui.T("UIWidget");
                if (wt == null) return fallback;
                Component w = go.GetComponent(wt);
                if (w == null) return fallback;
                object d = Ngui.Get(w, "mDepth");
                return d is int ? (int)d : fallback;
            }
            catch { return fallback; }
        }

        static GameObject ControlToGo(object ctrl)
        {
            if (ctrl == null) return null;
            object g = Ngui.Get(ctrl, "GameObject");
            if (g is GameObject) return (GameObject)g;
            return Ngui.Get(ctrl, "gameObject") as GameObject;
        }

        static int IntField(object o, string name)
        {
            object v = Ngui.Get(o, name);
            return v is int ? (int)v : 0;
        }

        static bool BoolField(object o, string name)
        {
            object v = Ngui.Get(o, name);
            return v is bool && (bool)v;
        }

        static void FitSingleLine(object lbl, int maxW, int maxH)
        {
            if (lbl == null) return;
            Ngui.Set(lbl, "mWidth", maxW);
            Ngui.Set(lbl, "mHeight", maxH);
            Ngui.Set(lbl, "mMaxLineCount", 1);
            Type lt = Ngui.T("UILabel");
            if (lt != null)
            {
                Type ov = lt.GetNestedType("Overflow");
                if (ov != null) { try { Ngui.Set(lbl, "mOverflow", Enum.Parse(ov, "ShrinkContent")); } catch { } }
            }
            Ngui.MarkChanged(lbl);
        }

        static void ApplyCrispShadow(object lbl)
        {
            if (lbl == null) return;
            Type lt = Ngui.T("UILabel");
            if (lt != null)
            {
                Type ef = lt.GetNestedType("Effect");
                if (ef != null) { try { Ngui.Set(lbl, "mEffectStyle", Enum.Parse(ef, "Shadow")); } catch { } }
            }
            Ngui.Set(lbl, "mEffectColor", new Color(0f, 0f, 0f, 0.96f));
            Ngui.Set(lbl, "mEffectDistance", new Vector2(1.5f, 1.5f));
            Ngui.MarkChanged(lbl);
        }

        static void SetLayerRecursive(GameObject go, int layer)
        {
            if (go == null) return;
            go.layer = layer;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
                SetLayerRecursive(t.GetChild(i).gameObject, layer);
        }

        static float EstimateTextWidth(string s, int fontSize)
        {
            if (string.IsNullOrEmpty(s)) return 0f;
            float w = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch <= 0x7F) w += fontSize * 0.56f;
                else if (ch == '·' || ch == '（' || ch == '）') w += fontSize * 0.72f;
                else w += fontSize * 1.02f;
            }
            return w;
        }

        static int MakeEven(int v)
        {
            return (v & 1) != 0 ? v + 1 : v;
        }
    }
}
