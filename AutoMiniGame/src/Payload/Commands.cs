// Commands.cs - AutoMiniGame-specific REPL commands (auto switches + test mocks).
//
// The common reflection/IL/scene/UI command set and all reflection helpers live
// in the common layer (WuxiaMod.ReplCore / WuxiaMod.Util, Mods\Common\src).
// This table is registered as ReplCore.Extension and only handles what is
// specific to the mini-game drivers.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace Payload
{
    public static class Commands
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic |
                                 BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;

        public static string Execute(string line)
        {
            return ReplCore.Execute(line);
        }

        // Mod command table; returning null falls through to the common commands.
        public static string ModCommand(string[] p)
        {
            switch (p[0].ToLowerInvariant())
            {
                case "auto": return AutoCommand(p);
                case "speed": return SpeedCommand(p);
                case "bag": return BagCommand(p.Length > 1 ? int.Parse(p[1]) : 30);
                case "books": return BooksCommand(p.Length > 1 ? int.Parse(p[1]) : 40, p.Length > 2 ? p[2] : "");
                case "mock": return MockCommand(p);
                default: return null;   // not ours: try the common command set
            }
        }

        public static string ModHelp()
        {
            return string.Join("\n", new string[] {
                "-- AutoMiniGame --",
                "auto mining|herbs|hunt|fish|treasure|alchemy|cooking|flower|acupuncture|puzzle|all on|off|status",
                "speed [status|on|off|reset|mining <on|off|原版|20|10|5>|hunt <on|off|原版|20|10|5>|herbs <on|off|原版|20|10|5|一键全挖>]",
                "acupuncture (针灸) is a VISUAL-ONLY hint: recolors the correct point green, never clicks",
                "mock hunt|flower|alchemy [index]|cooking|herbs|mining - test only: simulate the player's prerequisite choice",
                "bag [limit]               - dump the player's backpack",
                "books [limit] [filter]    - list ability books (recipe categories)",
            });
        }

        // ---------------------------------------------------------------- auto switches

        static string AutoCommand(string[] p)
        {
            string mode = p.Length > 1 ? p[1].ToLowerInvariant() : "status";
            string arg = p.Length > 2 ? p[2].ToLowerInvariant() : "";

            if (mode == "mining")
            {
                if (arg == "on") AutoMining.Enabled = true;
                else if (arg == "off") AutoMining.Enabled = false;
                else if (arg == "diag") return AutoMining.Diagnose();
                return AutoMining.Status();
            }
            if (mode == "herbs")
            {
                if (arg == "on") AutoHerbs.Enabled = true;
                else if (arg == "off") AutoHerbs.Enabled = false;
                return AutoHerbs.Status();
            }
            if (mode == "hunt")
            {
                if (arg == "on") AutoHunt.Enabled = true;
                else if (arg == "off") AutoHunt.Enabled = false;
                return AutoHunt.Status();
            }
            if (mode == "fish")
            {
                if (arg == "on") AutoFish.Enabled = true;
                else if (arg == "off") AutoFish.Enabled = false;
                return AutoFish.Status();
            }
            if (mode == "treasure")
            {
                if (arg == "on") AutoTreasure.Enabled = true;
                else if (arg == "off") AutoTreasure.Enabled = false;
                return AutoTreasure.Status();
            }
            if (mode == "alchemy")
            {
                if (arg == "on") AutoAlchemy.Enabled = true;
                else if (arg == "off") AutoAlchemy.Enabled = false;
                return AutoAlchemy.Status();
            }
            if (mode == "cooking")
            {
                if (arg == "on") AutoCooking.Enabled = true;
                else if (arg == "off") AutoCooking.Enabled = false;
                return AutoCooking.Status();
            }
            if (mode == "flower")
            {
                if (arg == "on") AutoFlower.Enabled = true;
                else if (arg == "off") AutoFlower.Enabled = false;
                return AutoFlower.Status();
            }
            if (mode == "acupuncture")
            {
                if (arg == "on") AcupunctureHint.Enabled = true;
                else if (arg == "off") AcupunctureHint.Enabled = false;
                return AcupunctureHint.Status();
            }
            if (mode == "puzzle")
            {
                if (arg == "on") AutoPuzzle.Enabled = true;
                else if (arg == "off") AutoPuzzle.Enabled = false;
                return AutoPuzzle.Status();
            }
            if (mode == "all")
            {
                bool on = arg != "off";
                AutoMining.Enabled = on; AutoHerbs.Enabled = on;
                AutoHunt.Enabled = on; AutoFish.Enabled = on; AutoTreasure.Enabled = on;
                AutoAlchemy.Enabled = on; AutoCooking.Enabled = on; AutoFlower.Enabled = on;
                AcupunctureHint.Enabled = on; AutoPuzzle.Enabled = on;
                return AutoMining.Status() + "\n" + AutoHerbs.Status() + "\n" +
                       AutoHunt.Status() + "\n" + AutoFish.Status() + "\n" + AutoTreasure.Status() + "\n" +
                       AutoAlchemy.Status() + "\n" + AutoCooking.Status() + "\n" + AutoFlower.Status() + "\n" +
                       AcupunctureHint.Status() + "\n" + AutoPuzzle.Status();
            }
            return "usage: auto mining|herbs|hunt|fish|treasure|alchemy|cooking|flower|acupuncture|puzzle|all on|off|status";
        }

        // ---------------------------------------------------------------- speedup control

        static string SpeedCommand(string[] p)
        {
            string sub = p.Length > 1 ? p[1].ToLowerInvariant() : "status";
            if (sub == "status") return SpeedControl.Status();
            if (sub == "on")
            {
                SpeedControl.MiningSpeedEnabled = true;
                SpeedControl.HuntSpeedEnabled = true;
                SpeedControl.HerbsSpeedEnabled = true;
                SpeedControl.OnConfigChanged();
                return SpeedControl.Status();
            }
            if (sub == "off")
            {
                SpeedControl.MiningSpeedEnabled = false;
                SpeedControl.HuntSpeedEnabled = false;
                SpeedControl.HerbsSpeedEnabled = false;
                SpeedControl.OnConfigChanged();
                return SpeedControl.Status();
            }
            if (sub == "reset")
            {
                SpeedControl.Restore("repl reset");
                return SpeedControl.Status();
            }
            if (sub == "mining" && p.Length > 2)
            {
                string val = p[2].ToLowerInvariant();
                if (val == "on") SpeedControl.MiningSpeedEnabled = true;
                else if (val == "off") SpeedControl.MiningSpeedEnabled = false;
                else SpeedControl.MiningTargetSeconds = SpeedControl.ParseDuration(p[2]);
                SpeedControl.OnConfigChanged();
                return SpeedControl.Status();
            }
            if (sub == "hunt" && p.Length > 2)
            {
                string val = p[2].ToLowerInvariant();
                if (val == "on") SpeedControl.HuntSpeedEnabled = true;
                else if (val == "off") SpeedControl.HuntSpeedEnabled = false;
                else SpeedControl.HuntTargetSeconds = SpeedControl.ParseDuration(p[2]);
                SpeedControl.OnConfigChanged();
                return SpeedControl.Status();
            }
            if (sub == "herbs" && p.Length > 2)
            {
                string val = p[2].ToLowerInvariant();
                if (val == "on") SpeedControl.HerbsSpeedEnabled = true;
                else if (val == "off") SpeedControl.HerbsSpeedEnabled = false;
                else SpeedControl.HerbsTargetSeconds = SpeedControl.ParseHerbsDuration(p[2]);
                SpeedControl.OnConfigChanged();
                return SpeedControl.Status();
            }
            return "usage: speed [status|on|off|reset|mining <on|off|原版|20|10|5>|hunt <on|off|原版|20|10|5>|herbs <on|off|原版|20|10|5|一键全挖>]";
        }

        // ---------------------------------------------------------------- game data dumps

        // list ability books (id / ability type / name) so recipe categories can be found
        static string BooksCommand(int limit, string filter)
        {
            Type mgrType = Util.Find("Heluo.Wulin.AbilityBookDataManager");
            Type bookType = Util.Find("Heluo.Wulin.BookNode");
            if (mgrType == null || bookType == null) return "book types not found";

            object mgr = Util.GetSingleton("Heluo.Wulin.AbilityBookDataManager");
            if (mgr == null) return "AbilityBookDataManager singleton not found";

            FieldInfo listField = mgrType.GetField("m_AbilityBookNodeList", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            IList list = listField != null ? listField.GetValue(mgr) as IList : null;
            if (list == null) return "m_AbilityBookNodeList is null";

            FieldInfo idF = bookType.GetField("m_iID", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo typeF = bookType.GetField("m_iAbilityType", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo abF = bookType.GetField("m_strAbilityID", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("ability books = " + list.Count);
            int shown = 0;
            for (int i = 0; i < list.Count && shown < limit; i++)
            {
                object node = list[i];
                if (node == null) continue;
                string id = idF != null ? idF.GetValue(node).ToString() : "?";
                string at = typeF != null ? typeF.GetValue(node).ToString() : "?";
                string ab = abF != null ? abF.GetValue(node) as string : "";
                string line = "  id=" + id + " abilityType=" + at + " ability=" + ab;
                if (filter.Length > 0 && line.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                sb.AppendLine(line);
                shown++;
            }
            return sb.ToString();
        }

        // dump the player's backpack (for diagnosing item-type based lookups)
        static string BagCommand(int limit)
        {
            object status = Util.GetSingleton("Heluo.Wulin.PlayerStatus");
            if (status == null) return "PlayerStatus singleton not found";
            FieldInfo bagField = null;
            for (Type c2 = status.GetType(); c2 != null && bagField == null; c2 = c2.BaseType)
                bagField = c2.GetField("m_BackpackList", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
            if (bagField == null) return "m_BackpackList not found";
            IList bag = bagField.GetValue(status) as IList;
            if (bag == null) return "backpack is null";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("backpack items = " + bag.Count);
            int shown = 0;
            for (int i = 0; i < bag.Count && shown < limit; i++)
            {
                object node = bag[i];
                if (node == null) continue;
                FieldInfo itemField = node.GetType().GetField("_ItemDataNode", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                object item = itemField != null ? itemField.GetValue(node) : null;
                if (item == null) { sb.AppendLine("  [" + i + "] " + node.GetType().Name + " (no _ItemDataNode)"); continue; }
                Type it = item.GetType();
                FieldInfo idF = it.GetField("m_iItemID", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo typeF = it.GetField("m_iItemType", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo nameF = it.GetField("m_strItemName", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                sb.AppendLine("  [" + i + "] id=" + (idF != null ? idF.GetValue(item).ToString() : "?") +
                              " type=" + (typeF != null ? typeF.GetValue(item).ToString() : "?") +
                              " name=" + (nameF != null ? nameF.GetValue(item) as string : "?"));
                shown++;
            }
            return sb.ToString();
        }

        // ---------------------------------------------------------------- test mocks

        // ---- mock: simulate the player's prerequisite choice so the driver can be
        //      tested at the title screen (verification only; normal play still waits
        //      for the real player). Each mock sets up the "after choice" state.
        static string MockCommand(string[] p)
        {
            string game = p.Length > 1 ? p[1].ToLowerInvariant() : "";
            try
            {
                switch (game)
                {
                    case "hunt": return MockHunt();
                    case "flower": return MockFlower();
                    case "alchemy": return MockAlchemy(p.Length > 2 ? int.Parse(p[2]) : 0);
                    case "cooking": return MockCooking();
                    case "herbs": return MockHerbs();
                    case "mining": return MockMining();
                    default: return "usage: mock hunt|flower|alchemy|cooking|herbs|mining";
                }
            }
            catch (Exception e)
            {
                Exception inner = e.InnerException ?? e;
                return "mock " + game + " failed: " + inner.GetType().Name + ": " + inner.Message;
            }
        }

        static FieldInfo MF(Type t, string n) { return t != null ? t.GetField(n, All) : null; }

        static string MockHunt()
        {
            Type ps = Util.Find("Heluo.Wulin.PlayerStatus");
            object status = Util.GetSingleton("Heluo.Wulin.PlayerStatus");
            if (status == null) return "no PlayerStatus";
            MethodInfo addItem = Util.MethodByArity(ps, "AddItem", 2);
            addItem.Invoke(status, new object[] { 100055, 1 });   // bow
            addItem.Invoke(status, new object[] { 100051, 30 });  // arrows
            AutoHunt.DebugAutoStart = true;
            AutoHunt.Enabled = true;
            return "mock hunt: bow+30 arrows added, DebugAutoStart on (driver equips & starts)";
        }

        static string MockFlower()
        {
            Type t = Util.Find("Heluo.Wulin.UI.UIFlower");
            object layer = Util.GetLayer(t);
            if (layer == null) return "open Flower first (call Game LoadScene Flower)";
            // SetFlowerImage loads the flower-image bundle, which may not be resident at the
            // title screen; if a flower node is already set, reuse it and skip that call.
            int id = -1;
            if (MF(t, "m_FlowerDataNode").GetValue(layer) == null)
            {
                Type fm = Util.Find("Heluo.Wulin.FlowerDataManager");
                object fmgr = Util.GetSingleton("Heluo.Wulin.FlowerDataManager");
                IList list = Util.MethodByArity(fm, "GetFlowerList", 0).Invoke(fmgr, null) as IList;
                if (list == null || list.Count == 0) return "no flower data";
                id = (int)MF(list[0].GetType(), "m_iID").GetValue(list[0]);
                try { Util.MethodByArity(t, "SetFlowerImage", 1).Invoke(layer, new object[] { id }); }
                catch (Exception e) { return "SetFlowerImage failed: " + (e.InnerException ?? e).Message; }
            }
            // mirror BtnFlowerOnClick (the real card pick): raise the care screen, lower the
            // card picker. The driver now keys off m_GameGroup active, so the mock must set it.
            SetGo(MF(t, "m_GameGroup").GetValue(layer), true);
            SetGo(MF(t, "m_StartGroup").GetValue(layer), false);
            SetGo(MF(t, "m_PlayerImage").GetValue(layer), true);
            FieldInfo wat = MF(t, "m_iWatering"); if (wat != null) wat.SetValue(layer, 2);
            FieldInfo bd = MF(t, "m_bBtnDown"); if (bd != null) bd.SetValue(layer, false);
            ActivateRoot(layer);
            AutoFlower.Enabled = true;
            return "mock flower: node ready (id=" + id + "), care screen on, watering=2 (driver answers & settles once)";
        }

        static string MockAlchemy(int index)
        {
            Type t = Util.Find("Heluo.Wulin.UI.UIAlchemy");
            object layer = Util.GetLayer(t);
            if (layer == null) return "open Alchemy first (call Game LoadScene Alchemy)";
            Type am = Util.Find("Heluo.Wulin.AlchemyManager");
            object amgr = Util.GetSingleton("Heluo.Wulin.AlchemyManager");
            IList pl = MF(am, "m_AlchemyProduceNodeList").GetValue(amgr) as IList;
            if (pl == null || pl.Count == 0) return "no alchemy produce data";
            if (index < 0 || index >= pl.Count) return "recipe index out of range (0.." + (pl.Count - 1) + ")";
            object prod = pl[index];
            int bookId = (int)MF(prod.GetType(), "m_iAbilityBookID").GetValue(prod);
            object scene = Util.MethodByArity(am, "GetAlchemyScene", 2).Invoke(amgr, new object[] { bookId, 100 });
            MF(t, "m_AlchemyNode").SetValue(layer, prod);
            MF(t, "m_AlchemyScene").SetValue(layer, scene);
            // initialise the merge board the way BtnCastingOnClick -> SetData does
            Type ctrlType = Util.Find("AlchemyGameControl");
            object ctrl = UnityEngine.Object.FindObjectOfType(ctrlType);
            if (ctrl != null) Util.MethodByArity(ctrlType, "SetData", 1).Invoke(ctrl, new object[] { scene });
            SetGo(MF(t, "m_Group").GetValue(layer), true);
            SetGo(MF(t, "m_StartGroup").GetValue(layer), false);
            SetGo(MF(t, "m_AlchemyBowl").GetValue(layer), true);
            // BtnCloseOnClick -> PrefabSmallGameEnd deactivates the whole cForm root;
            // reactivate the full ancestor chain so the bowl is truly visible.
            ActivateRoot(layer);
            AutoAlchemy.Enabled = true;
            return "mock alchemy[" + index + "]: recipe bookId=" + bookId + ", board SetData, bowl on (driver merges & settles)";
        }

        static string MockCooking()
        {
            Type t = Util.Find("Heluo.Wulin.UI.UICooking");
            object layer = Util.GetLayer(t);
            if (layer == null) return "open Cooking first (call Game LoadScene Cooking)";
            // SetQuestData needs the ability-book texture bundle and removes books as it
            // picks them, which is unreliable at the title screen. Instead build the
            // "after the player started" state directly: four dishes with target seasoning
            // amounts; the driver fills each to its max and lets CookingCompleteCheck judge.
            Type nodeType = Util.Find("Heluo.Wulin.UI.UICooking+CookingNode");
            if (nodeType == null) return "CookingNode type not found";
            Type listType = typeof(List<>).MakeGenericType(nodeType);
            IList nodes = (IList)Activator.CreateInstance(listType);
            int[] items = new int[] { 100257, 100278, 100260, 100279 };
            for (int i = 0; i < 4; i++)
            {
                object n = Activator.CreateInstance(nodeType);
                MF(nodeType, "m_iIndex").SetValue(n, i);
                MF(nodeType, "m_iItemID").SetValue(n, items[i]);
                MF(nodeType, "m_iMaxSalt").SetValue(n, 3);
                MF(nodeType, "m_iMaxMSG").SetValue(n, 2);
                MF(nodeType, "m_iMaxChili").SetValue(n, 1);
                MF(nodeType, "m_iNowSalt").SetValue(n, 0);
                MF(nodeType, "m_iNowMSG").SetValue(n, 0);
                MF(nodeType, "m_iNowChili").SetValue(n, 0);
                MF(nodeType, "m_bComplete").SetValue(n, false);
                nodes.Add(n);
            }
            MF(t, "m_CookingNodeList").SetValue(layer, nodes);
            MF(t, "m_bStart").SetValue(layer, true);
            MF(t, "m_iGet").SetValue(layer, 0);
            ActivateRoot(layer);
            AutoCooking.Enabled = true;
            return "mock cooking: 4 dishes built (targets salt3/msg2/chili1), started (driver fills & settles)";
        }

        // reproduce the develop-mode (养成模式) entry: the board is open but the start screen
        // (GameExplanation/BtnStart) is hidden and the round has not begun. The driver must
        // start the round itself instead of waiting for a start button that is not shown.
        static string MockDevelop(Type t, string label)
        {
            object layer = Util.GetLayer(t);
            if (layer == null) return "open " + label + " first (call Game LoadScene " + label + ")";
            FieldInfo fg = MF(t, "m_Group"); if (fg != null) SetGo(fg.GetValue(layer), true);
            FieldInfo ge = MF(t, "m_GameExplanation"); if (ge != null) SetGo(ge.GetValue(layer), false);
            FieldInfo bs = MF(t, "m_BtnStart"); if (bs != null) SetGo(bs.GetValue(layer), false);
            FieldInfo st = MF(t, "m_bStart"); if (st != null) st.SetValue(layer, false);
            FieldInfo en = MF(t, "m_bEnd"); if (en != null) en.SetValue(layer, false);
            ActivateRoot(layer);
            return "mock " + label.ToLowerInvariant() + ": develop-mode state (board open, start hidden, not started)";
        }

        static string MockHerbs()
        {
            Type t = Util.Find("Heluo.Wulin.UI.UIHerbs");
            string r = MockDevelop(t, "Herbs");
            if (r.StartsWith("open")) return r;
            AutoHerbs.Enabled = true;
            return r + "; driver should auto-start & play";
        }

        static string MockMining()
        {
            Type t = Util.Find("Heluo.Wulin.UI.UIMining");
            string r = MockDevelop(t, "Mining");
            if (r.StartsWith("open")) return r;
            AutoMining.Enabled = true;
            return r + "; driver should auto-start & play";
        }

        static void SetGo(object control, bool on)
        {
            GameObject go = Util.ControlGo(control);
            if (go != null) go.SetActive(on);
        }

        // closing a mini-game deactivates its cForm root; reactivate the whole ancestor
        // chain so a mocked round is truly on screen (activeInHierarchy, not just self).
        static void ActivateRoot(object layer)
        {
            Component lc = layer as Component;
            if (lc == null) return;
            Transform tr = lc.transform;
            while (tr != null) { tr.gameObject.SetActive(true); tr = tr.parent; }
        }
    }
}
