// Commands.cs - ModManager REPL commands (mgr ...) + in-game selftest.
// Mirrors every UI operation so the manager is fully drivable headlessly.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace ModManager
{
    public static class Commands
    {
        public static string Execute(string line)
        {
            return ReplCore.Execute(line);
        }

        public static string ModCommand(string[] p)
        {
            string cmd = p[0].ToLowerInvariant();
            if (cmd != "mgr" && cmd != "manager") return null;
            string sub = p.Length > 1 ? p[1].ToLowerInvariant() : "list";
            switch (sub)
            {
                case "list": return ModOps.Summary();
                case "open": ManagerUI.Open(); return "panel open";
                case "close": ManagerUI.Close(); return "panel closed";
                case "toggle": ManagerUI.Toggle(); return "panel toggled";
                case "flush": ManagerUI.FlushPendingBuild(); return "flushed (" + ManagerUI.CacheStatus() + ")";
                case "cache": return ManagerUI.CacheStatus();
                case "cacheclear": ManagerUI.ClearPageCache(); return "page cache cleared (" + ManagerUI.CacheStatus() + ")";
                case "banner":
                    {
                        string act = p.Length > 2 ? p[2].ToLowerInvariant() : "status";
                        if (act == "show") return StartupBannerUI.Preview(false);
                        if (act == "testfail") return StartupBannerUI.Preview(true);
                        if (act == "hide" || act == "close") { StartupBannerUI.Dismiss(); return "banner dismissed"; }
                        if (act == "click")
                        {
                            if (p.Length < 4) return "usage: mgr banner click <Card/BtnOpenMgr|Card/BtnFeedback|Card/BtnDismiss|Card/BtnCloseX>";
                            GameObject br = GameObject.Find("cFormModManagerStartupBanner");
                            GameObject tgt = br != null ? Ngui.FindUnder(br.transform, p[3]) : null;
                            if (tgt == null) return "no banner node: " + p[3];
                            Ngui.Press(tgt);
                            return "banner clicked " + p[3];
                        }
                        return StartupBannerUI.StatusText();
                    }
                case "feedback": return FeedbackCommand(p);
                case "update": return UpdateCommand(p);
                case "compat": return CompatCommand(p);
                case "loadingdemo":
                    if (p.Length < 3) return "usage: mgr loadingdemo on|off [text]";
                    if (p[2].Equals("on", StringComparison.OrdinalIgnoreCase))
                    {
                        StringBuilder t = new StringBuilder();
                        for (int i = 3; i < p.Length; i++) { if (t.Length > 0) t.Append(' '); t.Append(p[i]); }
                        ManagerUI.DemoLoadingState(true, t.Length > 0 ? t.ToString() : "正在加载「性能优化」配置…");
                        return "loading demo ON";
                    }
                    ManagerUI.DemoLoadingState(false, null);
                    return "loading demo OFF";
                case "enable": return p.Length > 2 ? ModOps.SetEnabled(p[2], true, p.Length > 3 && p[3].Equals("force", StringComparison.OrdinalIgnoreCase)) : "usage: mgr enable <folder> [force]";
                case "disable": return p.Length > 2 ? ModOps.SetEnabled(p[2], false) : "usage: mgr disable <folder>";
                case "load": return p.Length > 2 ? ModOps.LiveLoad(p[2]) : "usage: mgr load <folder>";
                case "reload": return p.Length > 2 ? ModOps.ReloadConfig(p[2]) : "usage: mgr reload <folder>";
                case "priority":
                    if (p.Length > 3)
                    {
                        int n;
                        if (!int.TryParse(p[3], out n)) return "priority must be an integer";
                        return ModOps.SetPriority(p[2], n);
                    }
                    return "usage: mgr priority <folder> <n>";
                case "move": return p.Length > 3 ? ModOps.Move(p[2], p[3]) : "usage: mgr move <folder> up|down|top|bottom";
                case "sort": return ModOps.SortByPriority();
                case "add": return p.Length > 2 ? ModOps.AddToManifest(p[2]) : "usage: mgr add <folder>";
                case "remove": return p.Length > 2 ? ModOps.RemoveFromManifest(p[2]) : "usage: mgr remove <folder>";
                case "import":
                    {
                        if (p.Length < 3) return "usage: mgr import <包路径或压缩包> [enable]";
                        bool enAfter = p.Length > 3 && (p[3].Equals("enable", StringComparison.OrdinalIgnoreCase) || p[3] == "1" || p[3].Equals("true", StringComparison.OrdinalIgnoreCase));
                        return ModOps.ModImport(p[2], enAfter);
                    }
                case "uninstall": return p.Length > 2 ? ModOps.ModUninstall(p[2]) : "usage: mgr uninstall <id>";
                case "set":
                    if (p.Length > 4)
                    {
                        StringBuilder v = new StringBuilder();
                        for (int i = 4; i < p.Length; i++) { if (v.Length > 0) v.Append(' '); v.Append(p[i]); }
                        return ModOps.SetConfig(p[2], p[3], v.ToString());
                    }
                    return "usage: mgr set <folder> <key> <value>";
                case "reset": return p.Length > 3 ? ModOps.ResetConfig(p[2], p[3]) : "usage: mgr reset <folder> <key>";
                case "get":
                    {
                        if (p.Length < 4) return "usage: mgr get <folder> <key>";
                        ModRecord r = ModRegistry.Find(p[2]);
                        if (r == null) return "no such mod: " + p[2];
                        Dictionary<string, string> kv = new Dictionary<string, string>();
                        string cp = Path.Combine(r.Root, "config.txt");
                        if (File.Exists(cp)) kv = ConfigFile.Read(cp);
                        string val;
                        return kv.TryGetValue(p[3].ToLowerInvariant(), out val) ? p[3] + "=" + val : "(unset)";
                    }
                case "info":
                    {
                        if (p.Length < 3) return "usage: mgr info <folder>";
                        ModRecord r = ModRegistry.Find(p[2]);
                        if (r == null) return "no such mod: " + p[2];
                        StringBuilder sb = new StringBuilder();
                        sb.AppendLine("folder=" + r.Folder + "  name=" + r.Name + "  version=" + r.Version + "  origin=" + r.Origin);
                        sb.AppendLine("author=" + r.Author + (string.IsNullOrEmpty(r.Contributors) ? "" : "  contributors=" + r.Contributors));
                        sb.AppendLine("min_api=" + (r.HasMinApi ? r.MinApi.ToString() : "(unset)") + "  sdk=" + r.SdkVersion + "  game=" + r.GameVersionDecl + "  update_repo=" + r.UpdateRepo);
                        sb.AppendLine("description=" + r.Description);
                        sb.AppendLine("status=" + r.Status + "  enabled=" + r.Enabled + "  priority=" + r.Priority +
                                      (r.Compat != null ? "  compat=" + r.Compat.Worst + "(" + r.Compat.SummaryLine() + ")" : ""));
                        sb.AppendLine("manifest=" + (r.InManifest ? ("order " + (r.Order + 1)) : "absent") +
                                      "  payload=" + (r.HasPayload ? r.Dll : "MISSING") + "  loaded=" + r.Loaded);
                        List<ConfigField> schema = ConfigSchema.Read(r.Root);
                        sb.AppendLine("schema fields=" + schema.Count);
                        foreach (ConfigField f in schema)
                            sb.AppendLine("  " + f.Key + " (" + f.Type + ") " + f.Label + " default=" + f.Default + " extra=" + f.Extra);
                        return sb.ToString();
                    }
                case "log":
                    {
                        if (p.Length < 3) return "usage: mgr log <folder> [lines]";
                        int n = p.Length > 3 ? int.Parse(p[3]) : ManagerConfig.LogLines;
                        return ModOps.LogTail(p[2], n);
                    }
                case "datamod":
                    {
                        string act = p.Length > 2 ? p[2].ToLowerInvariant() : "list";
                        switch (act)
                        {
                            case "import":
                                if (p.Length < 4) return "usage: mgr datamod import <源包路径> [id] [name] [author] [desc]（路径含空格用引号）";
                                return ModOps.DataImport(p[3],
                                    p.Length > 4 ? p[4] : null,
                                    p.Length > 5 ? p[5] : null,
                                    p.Length > 6 ? p[6] : null,
                                    p.Length > 7 ? p[7] : null);
                            case "enable": return p.Length > 3 ? ModOps.SetEnabled(p[3], true) : "usage: mgr datamod enable <id>";
                            case "disable": return p.Length > 3 ? ModOps.SetEnabled(p[3], false) : "usage: mgr datamod disable <id>";
                            case "remove": return p.Length > 3 ? ModOps.DataRemove(p[3]) : "usage: mgr datamod remove <id>";
                            case "rebuild": return ModOps.DataRebuild();
                            case "merge":
                                {
                                    if (p.Length < 4) return "usage: mgr datamod merge <id>";
                                    string gv = ModRegistry.GameVersion();
                                    int[] mi = DataMod.MergeInfo(ModRegistry.ModsDir, p[3], gv);
                                    return p[3] + " 裁决：胜出 " + mi[0] + " 文件 / 被覆盖 " + mi[1] +
                                           "（优先级 " + ManagerState.Get(ModRegistry.ModsDir, p[3]).Priority + "）";
                                }
                            case "version":
                                {
                                    string gv = ModRegistry.GameVersion();
                                    return "GameGlobal.m_strVersion = " + (gv ?? "(反射未取到)");
                                }
                            case "list":
                                {
                                    StringBuilder sb = new StringBuilder();
                                    string gv = ModRegistry.GameVersion();
                                    sb.AppendLine("data mods (game version=" + (gv ?? "?") + ")");
                                    foreach (DataModRecord d in DataMod.ListRecords(ModRegistry.ModsDir))
                                        sb.AppendLine(d.Id + " | " + d.Name + " | " + DataMod.Status(ModRegistry.ModsDir, d.Id, gv) +
                                                      " | en=" + ManagerState.IsEnabled(ModRegistry.ModsDir, d.Id) + " | " + d.Source);
                                    return sb.ToString();
                                }
                            default: return "usage: mgr datamod import|enable|disable|remove|rebuild|merge|list|version";
                        }
                    }
                case "selftest": return SelfTest();
                case "vanillafix": return VanillaBugFix.StatusAndRepairNow();
                case "res":
                    {
                        if (p.Length < 4) return "usage: mgr res <w> <h>";
                        int w, h;
                        if (!int.TryParse(p[2], out w) || !int.TryParse(p[3], out h)) return "bad numbers";
                        Screen.SetResolution(w, h, false);
                        return "resolution set to " + w + "x" + h;
                    }
                case "uiinfo": return ManagerUI.UiInfo();
                case "world": return ManagerUI.WorldInfo();
                case "dlgpath":
                    {
                        if (p.Length < 3) return "usage: mgr dlgpath <text>";
                        StringBuilder pv = new StringBuilder();
                        for (int i = 2; i < p.Length; i++) { if (pv.Length > 0) pv.Append(' '); pv.Append(p[i]); }
                        return ManagerUI.SetImportPath(pv.ToString());
                    }
                case "dcdump":
                    {
                        Type dct = Ngui.T("UIDrawCall");
                        if (dct == null) return "no UIDrawCall type";
                        UnityEngine.Object[] all = Resources.FindObjectsOfTypeAll(dct);
                        StringBuilder sb = new StringBuilder();
                        int n = 0;
                        foreach (UnityEngine.Object o in all)
                        {
                            Component dc = o as Component;
                            if (dc == null) continue;
                            string chain = "";
                            Transform t = dc.transform;
                            for (int i = 0; i < 4 && t != null; i++) { chain = t.name + "/" + chain; t = t.parent; }
                            object rq = Ngui.Get(dc, "renderQueue");
                            MeshFilter mf = dc.GetComponent<MeshFilter>();
                            int verts = mf != null && mf.sharedMesh != null ? mf.sharedMesh.vertexCount : 0;
                            sb.AppendLine("dc#" + (n++) + " active=" + dc.gameObject.activeInHierarchy +
                                          " rq=" + rq + " verts=" + verts + " chain=" + chain);
                        }
                        return sb.ToString();
                    }
                case "scroll":
                    {
                        if (p.Length < 4) return "usage: mgr scroll left|right <dy>";
                        float dy;
                        if (!float.TryParse(p[3], out dy)) return "dy must be numeric";
                        ManagerUI.ScrollTest(p[2] == "left", dy);
                        return "scrolled " + p[2] + " by " + dy;
                    }
                case "hover":
                    {
                        if (p.Length < 4) return "usage: mgr hover entry|game<N> 0|1";
                        bool over = p[3] == "1";
                        if (p[2] == "entry")
                        {
                            Ngui.HoverTest(GameObject.Find("ModManagerEntry"), over);
                            return "hover entry " + over;
                        }
                        if (p[2].StartsWith("game"))
                        {
                            int idx;
                            if (!int.TryParse(p[2].Substring(4), out idx)) return "bad index";
                            GameObject sys = GameObject.Find("cFormSystem");
                            if (sys == null) return "no cFormSystem";
                            Transform grp = sys.transform.Find("Group");
                            Type sbt = Ngui.T("SelectBtn");
                            GameObject target = null;
                            foreach (Transform c in grp)
                            {
                                if (c.name != "BtnSystemBase") continue;
                                Component sb = sbt != null ? c.GetComponent(sbt) : null;
                                object iv = sb != null ? Ngui.Get(sb, "m_iIndex") : null;
                                if (iv is int && (int)iv == idx) { target = c.gameObject; break; }
                            }
                            if (target == null) return "no button with index " + idx;
                            object layer = Util.GetLayer(Util.Find("Heluo.Wulin.UI.UISystem"));
                            MethodInfo m = layer != null ? layer.GetType().GetMethod("BtnSystemBaseOnHover",
                                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) : null;
                            if (m == null) return "no BtnSystemBaseOnHover";
                            m.Invoke(layer, new object[] { target, over });
                            return "hover game" + idx + " " + over;
                        }
                        return "unknown hover target";
                    }
                case "uidbg":
                    {
                        if (p.Length < 3) return "usage: mgr uidbg <GameObjectName>[#index] [depth]";
                        int depth = p.Length > 3 ? int.Parse(p[3]) : 2;
                        string want = p[2];
                        int occ = 0;
                        int hash = want.IndexOf('#');
                        if (hash >= 0) { occ = int.Parse(want.Substring(hash + 1)); want = want.Substring(0, hash); }
                        UnityEngine.Object[] all = Resources.FindObjectsOfTypeAll(typeof(GameObject));
                        GameObject target = null;
                        int seen = 0;
                        foreach (UnityEngine.Object o in all)
                        {
                            GameObject g = o as GameObject;
                            if (g != null && g.name == want) { if (seen == occ) { target = g; break; } seen++; }
                        }
                        if (target == null) return "no GameObject named " + p[2];
                        StringBuilder sb = new StringBuilder();
                        sb.AppendLine("GO " + target.name + " active=" + target.activeInHierarchy +
                                      " local=" + target.transform.localPosition + " world=" + target.transform.position);
                        foreach (Component c in target.GetComponents(typeof(Component)))
                        {
                            if (c == null) continue;
                            sb.AppendLine("-- " + c.GetType().FullName);
                            sb.Append(Util.DescribeFields(c, depth));
                        }
                        foreach (Transform ch in target.transform)
                            sb.AppendLine("child: " + ch.name + " local=" + ch.localPosition);
                        return sb.ToString();
                    }
                case "entrydbg":
                    {
                        StringBuilder sb = new StringBuilder();
                        GameObject sys = GameObject.Find("cFormSystem");
                        if (sys == null) return "no active cFormSystem";
                        Transform grp = sys.transform.Find("Group");
                        if (grp == null) return "no Group";
                        sb.AppendLine("cFormSystem world=" + sys.transform.position + " scale=" + sys.transform.localScale);
                        sb.AppendLine("group world=" + grp.position + " localPos=" + grp.localPosition + " scale=" + grp.localScale);
                        // ALL BtnSystemBase in memory (active or not), with parent chain
                        Type gt = typeof(GameObject);
                        UnityEngine.Object[] all = Resources.FindObjectsOfTypeAll(gt);
                        int n = 0;
                        foreach (UnityEngine.Object o in all)
                        {
                            GameObject g = o as GameObject;
                            if (g == null || g.name != "BtnSystemBase") continue;
                            StringBuilder chain = new StringBuilder();
                            Transform t = g.transform;
                            while (t != null) { chain.Insert(0, t.name + "/"); t = t.parent; }
                            sb.AppendLine("btn world=" + g.transform.position + " local=" + g.transform.localPosition +
                                          " active=" + g.activeInHierarchy + " chain=" + chain);
                            n++;
                        }
                        sb.AppendLine("total BtnSystemBase=" + n);
                        GameObject en = GameObject.Find("ModManagerEntry");
                        if (en != null)
                        {
                            StringBuilder chain = new StringBuilder();
                            Transform t = en.transform;
                            while (t != null) { chain.Insert(0, t.name + "/"); t = t.parent; }
                            sb.AppendLine("entry world=" + en.transform.position + " local=" + en.transform.localPosition + " chain=" + chain);
                        }
                        else sb.AppendLine("entry=null");
                        Type pt = Ngui.T("UIPanel");
                        if (pt != null)
                        {
                            System.Reflection.FieldInfo lf = pt.GetField("list", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                            System.Collections.IEnumerable list = lf != null ? lf.GetValue(null) as System.Collections.IEnumerable : null;
                            if (list != null)
                                foreach (object pan in list)
                                {
                                    Component pc = pan as Component;
                                    sb.AppendLine("panel " + (pc != null ? pc.name : "?") + " depth=" + Ngui.Get(pan, "mDepth") +
                                                  " rq=" + Ngui.Get(pan, "renderQueue") + " srq=" + Ngui.Get(pan, "startingRenderQueue"));
                                }
                            if (ManagerUI.PanelRoot != null)
                            {
                                Component mp = ManagerUI.PanelRoot.GetComponent(pt);
                                sb.AppendLine("MY panel depth=" + Ngui.Get(mp, "mDepth") + " rq=" + Ngui.Get(mp, "renderQueue") + " srq=" + Ngui.Get(mp, "startingRenderQueue"));
                            }
                        }
                        return sb.ToString();
                    }
                case "uiclick":
                    {
                        if (p.Length < 3) return "usage: mgr uiclick <Node/Path> (under the panel) | entry";
                        GameObject go = p[2] == "entry"
                            ? GameObject.Find("ModManagerEntry")
                            : Ngui.FindUnder(ManagerUI.PanelRoot != null ? ManagerUI.PanelRoot.transform : null, p[2]);
                        if (go == null && p[2].StartsWith("CfgScroll/CfgScrollContent/", StringComparison.Ordinal))
                        {
                            string tail = p[2].Substring("CfgScroll/CfgScrollContent/".Length);
                            go = ManagerUI.FindInActiveDetail(tail);
                        }
                        if (go == null) return "no node: " + p[2];
                        Ngui.Press(go);
                        return "clicked " + p[2];
                    }
                default: return "unknown mgr subcommand: " + sub + " (try: mgr list)";
            }
        }

        public static string ModHelp()
        {
            return string.Join("\n", new string[] {
                "-- ModManager --",
                "mgr list                  - all mods: status/enabled/priority/order",
                "mgr open|close|toggle     - the in-game panel (hotkey " + ManagerConfig.HotkeyDisplay + ")",
                "mgr cache|cacheclear|flush - 页缓存/内存余量状态、清缓存或同步完成分帧构建",
                "mgr banner [status|show|testfail|hide|click <node>] - 主菜单启动提示弹窗状态与实机预览",
                "mgr feedback [open|close|status|saves|preview|pack] - Bug 反馈入口与本地脱敏诊断打包",
                "mgr update [status|check|open|close|apply [zip]|cancel|mock <ver> <api> <minApi>] - GitHub 检查更新与一键升级",
                "mgr compat [mod|all]      - 查看三方/内置 Mod 7 维兼容性诊断",
                "mgr enable|disable <mod> [force] - live gate (manager.txt; 严重不兼容三方 Mod 需加 force 强启)",
                "mgr load <mod>            - live-load an unloaded payload",
                "mgr reload <mod>          - hot-reload its config.txt",
                "mgr set <mod> <key> <val> - edit config (schema-validated) + reload",
                "mgr get <mod> <key>       - read one config value",
                "mgr priority <mod> <n>    - set priority (数据 Mod=重合裁决权, 即时重建)",
                "mgr move <mod> up|down|top|bottom - load order (next restart)",
                "mgr sort                  - reorder manifest by priority desc",
                "mgr add|remove <mod>      - manifest membership (next restart)",
                "mgr info <mod>            - metadata + schema",
                "mgr log <mod> [lines]     - tail its mod.log",
                "mgr import <path> [enable]- 统一导入三方 Mod（代码/混合/数据包；文件夹或 zip/wuxiamod/rar/7z）",
                "mgr uninstall <id>        - 彻底卸载已导入的三方 Mod（保护核心与内置 Mod）",
                "mgr datamod import <path> [id] [name] [author] [desc] - 导入外部数据 Mod",
                "mgr datamod enable|disable|remove <id> - 数据 Mod 启停/移除（合并视图）",
                "mgr datamod rebuild|merge <id> - 重建合并视图 / 查看重合裁决",
                "mgr datamod list|version  - 数据 Mod 一览 / 游戏版本",
                "mgr selftest              - manager verification suite",
                "mgr vanillafix            - 检测并补齐原版 1.0.3.1 漏存/写反任务标记（7900127/7900129 与武当寿宴 10007001）",
                "mgr uiclick <Node/Path>   - fire a panel button handler (entry = settings plank)",
            });
        }

        // ---------------------------------------------------------------- selftest

        static string SelfTest()
        {
            StringBuilder sb = new StringBuilder();
            int pass = 0, warn = 0, fail = 0;
            sb.AppendLine("mgr selftest " + DateTime.Now.ToString("HH:mm:ss"));

            // 1. manifest parses and lists the known mods
            List<ManifestEntry> manifest = ModManifest.Read(ModRegistry.ModsDir);
            Check(sb, ref pass, ref warn, ref fail, "manifest parses", manifest.Count >= 2, "entries=" + manifest.Count, false);

            // 2. registry discovers mods with payload + loaded state
            List<ModRecord> all = ModRegistry.Scan();
            int loaded = 0;
            foreach (ModRecord r in all) if (r.Loaded) loaded++;
            Check(sb, ref pass, ref warn, ref fail, "registry scan", all.Count >= 2, "mods=" + all.Count + " loaded=" + loaded, false);

            // 3. manager.txt roundtrip on a scratch entry (cleaned up afterwards)
            bool roundtrip = false;
            try
            {
                string scratch = "__mgr_selftest__";
                ManagerState.Set(ModRegistry.ModsDir, scratch, false, 42);
                ModState s = ManagerState.Get(ModRegistry.ModsDir, scratch);
                roundtrip = !s.Enabled && s.Priority == 42;
                ManagerState.Remove(ModRegistry.ModsDir, scratch);
                ModState gone = ManagerState.Get(ModRegistry.ModsDir, scratch);
                roundtrip = roundtrip && gone.Enabled && gone.Priority == 0;
            }
            catch { }
            Check(sb, ref pass, ref warn, ref fail, "manager.txt roundtrip", roundtrip, "set/get/remove", false);

            // 4. schemas present for the gameplay mods
            int schemas = 0;
            foreach (ModRecord r in all)
                if (ConfigSchema.Read(r.Root).Count > 0) schemas++;
            Check(sb, ref pass, ref warn, ref fail, "config schemas", schemas >= 2, "mods with schema=" + schemas, true);

            // 5. schema validation behaves
            ConfigField fi = new ConfigField();
            fi.Type = "int";
            fi.HasRange = true;
            fi.Min = 0;
            fi.Max = 10;
            bool normOk = ConfigSchema.Normalize(fi, "99") == "10" &&
                          ConfigSchema.Normalize(fi, "abc") == null &&
                          ConfigSchema.Normalize(fi, "3") == "3";
            ConfigField fb = new ConfigField();
            fb.Type = "bool";
            normOk = normOk && ConfigSchema.Normalize(fb, "on") == "1" && ConfigSchema.Normalize(fb, "x") == null;
            ConfigField fc = new ConfigField();
            fc.Type = "color";
            normOk = normOk && ConfigSchema.Normalize(fc, "[00ff00]") == "00FF00" && ConfigSchema.Normalize(fc, "zzzzzz") == null;
            Check(sb, ref pass, ref warn, ref fail, "schema normalize", normOk, "clamp/bool/color", false);

            // 6. every loaded payload exposes the hot-reload hook (cross-assembly)
            int hooks = 0, hookMissing = 0;
            foreach (ModRecord r in all)
            {
                if (!r.Loaded) continue;
                Type entry = r.Asm.GetType("WuxiaMod.ModEntry", false);
                System.Reflection.FieldInfo hf = entry != null
                    ? entry.GetField("Hooks", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                    : null;
                if (hf != null && hf.GetValue(null) != null) hooks++;
                else hookMissing++;
            }
            Check(sb, ref pass, ref warn, ref fail, "hot-reload hooks reachable", hookMissing == 0 && hooks > 0,
                  "hooks=" + hooks + " missing=" + hookMissing, hookMissing > 0);

            // 7. gate visible to other payloads (their Runner type exists)
            int gates = 0;
            foreach (ModRecord r in all)
            {
                if (!r.Loaded) continue;
                if (r.Asm.GetType("WuxiaMod.Runner", false) != null) gates++;
            }
            Check(sb, ref pass, ref warn, ref fail, "gate runners present", gates == loaded, "runners=" + gates + "/" + loaded, false);

            // 8. UI: entry button + panel state
            GameObject entryGo = GameObject.Find("ModManagerEntry");
            Check(sb, ref pass, ref warn, ref fail, "settings entry button", entryGo != null,
                  entryGo != null ? "injected" : "not yet (open settings once)", true);
            Check(sb, ref pass, ref warn, ref fail, "panel built when open", !ManagerUI.IsOpen || GameObject.Find("cFormModManager") != null,
                  "open=" + ManagerUI.IsOpen, false);

            // 9. self-protection (disable / priority / order all locked for core mods: ModManager & HotkeyManager)
            string refuseDis = ModOps.SetEnabled(Mod.Name, false);
            Check(sb, ref pass, ref warn, ref fail, "self-disable refused", refuseDis.StartsWith("refused"), refuseDis, false);
            string refusePrio = ModOps.SetPriority(Mod.Name, 0);
            Check(sb, ref pass, ref warn, ref fail, "self-priority refused", refusePrio.StartsWith("refused"), refusePrio, false);
            string refuseMove = ModOps.Move(Mod.Name, "down");
            Check(sb, ref pass, ref warn, ref fail, "self-order refused", refuseMove.StartsWith("refused"), refuseMove, false);
            string refuseHkDis = ModOps.SetEnabled("HotkeyManager", false);
            string refuseHkPrio = ModOps.SetPriority("HotkeyManager", 10);
            string refuseHkMove = ModOps.Move("HotkeyManager", "down");
            Check(sb, ref pass, ref warn, ref fail, "HotkeyManager core locked",
                  refuseHkDis.StartsWith("refused") && refuseHkPrio.StartsWith("refused") && refuseHkMove.StartsWith("refused"),
                  "dis/prio/order all refused", false);

            // 10. 数据 Mod：版本反射 + 记录/链接一致性
            string gv = ModRegistry.GameVersion();
            Check(sb, ref pass, ref warn, ref fail, "game version reflected", gv != null && gv.Length > 0, "m_strVersion=" + (gv ?? "null"), true);
            int dataMods = 0, dataBad = 0;
            foreach (DataModRecord d in DataMod.ListRecords(ModRegistry.ModsDir))
            {
                dataMods++;
                string st = DataMod.Status(ModRegistry.ModsDir, d.Id, gv);
                bool en = ManagerState.IsEnabled(ModRegistry.ModsDir, d.Id);
                if (en && st != "linked") dataBad++;
                if (!en && st == "linked") dataBad++;
            }
            Check(sb, ref pass, ref warn, ref fail, "data mod link consistency", dataBad == 0,
                  "dataMods=" + dataMods + " inconsistent=" + dataBad, dataMods == 0);

            // 11. 启动提示配置归一化 + 启动健康报告采集
            int s1, s2, s3, s4;
            bool tipNormOk =
                ManagerConfig.NormStartupTip("完全静默", out s1) == "完全静默" && s1 == -2 &&
                ManagerConfig.NormStartupTip("不显示", out s2) == "不显示（仅报错5秒）" && s2 == 0 &&
                ManagerConfig.NormStartupTip("10秒", out s3) == "10秒" && s3 == 10 &&
                ManagerConfig.NormStartupTip("常驻", out s4) == "常驻" && s4 == -1;
            StartupReport sr = StartupReport.Collect();
            Check(sb, ref pass, ref warn, ref fail, "startup banner config & probe",
                  tipNormOk && sr != null && sr.LoadedOk > 0,
                  sr != null ? sr.ShortLogSummary() : "null", false);

            // 12. 兼容引擎、SemVer 与 GitHub 更新安全核心
            SemVer sv1, sv2;
            bool svOk = SemVer.TryParse("1.0.0", out sv1) && SemVer.TryParse("1.2.0", out sv2) &&
                        sv2.CompareTo(sv1) > 0 && SemVer.Satisfies(sv2, ">=1.0.0");
            FrameworkEnv fenv = CompatChecker.ReadFrameworkEnv(ModRegistry.ModsDir, gv);
            bool safeUrlOk = UpdateCore.IsSafeDownloadUrl("https://github.com/windyziheng/WuXiaMods/releases/download/v1.0.0/WuXiaMods-v1.0.0-Release.zip", "") &&
                             !UpdateCore.IsSafeDownloadUrl("http://github.com/windyziheng/WuXiaMods/a.zip", "") &&
                             !UpdateCore.IsSafeDownloadUrl("https://evil.example.com/a.zip", "");
            string um1, um2, um3;
            bool updCfgOk = ManagerConfig.NormUpdateCheck("每日一次", out um1) == "每日一次" && um1 == "daily" &&
                            ManagerConfig.NormUpdateCheck("每次启动", out um2) == "每次启动" && um2 == "always" &&
                            ManagerConfig.NormUpdateCheck("关闭", out um3) == "关闭(仅手动)" && um3 == "off";
            Check(sb, ref pass, ref warn, ref fail, "compat & update core",
                  svOk && fenv != null && fenv.ApiVersion >= 1 && safeUrlOk && updCfgOk,
                  "fw=v" + (fenv != null ? fenv.FrameworkVersion : "?") + " api=" + (fenv != null ? fenv.ApiVersion : 0), false);

            sb.AppendLine("summary: " + pass + " pass, " + warn + " warn, " + fail + " fail");
            return sb.ToString();
        }

        static string lastHeadlessPackStatus = "(none)";

        static string FeedbackCommand(string[] p)
        {
            string act = p.Length > 2 ? p[2].ToLowerInvariant() : "status";
            switch (act)
            {
                case "open":
                    {
                        string target = p.Length > 3 ? p[3] : null;
                        ManagerUI.OpenFeedback(target);
                        return "feedback open target=" + (target ?? "(current)");
                    }
                case "close":
                    FeedbackUI.Close();
                    return "feedback closed";
                case "status":
                    return "open=" + FeedbackUI.IsOpen + " preview=" + FeedbackUI.IsPreviewOpen +
                           " captureBusy=" + FeedbackCaptureHost.IsBusy + " lastPack=" + lastHeadlessPackStatus;
                case "saves":
                    {
                        string reason;
                        List<SaveSlotEntry> list = FeedbackCollector.ListAvailableSaves(out reason);
                        StringBuilder sb = new StringBuilder();
                        sb.AppendLine("liveSnapshot=" + (reason == null ? "OK" : "UNAVAILABLE (" + reason + ")"));
                        sb.AppendLine("slots=" + list.Count);
                        for (int i = 0; i < list.Count; i++)
                        {
                            SaveSlotEntry s = list[i];
                            sb.AppendLine("  [" + i + "] id=" + s.Id + " size=" + s.EstimatedBytes + " src=" + s.Source + " | " + s.DisplayLabel);
                        }
                        return sb.ToString();
                    }
                case "preview":
                case "pack":
                    {
                        BugReportInput inp = new BugReportInput();
                        inp.Authorized = true;
                        inp.IncludeEnv = true;
                        inp.IncludeConfigs = true;
                        inp.IncludeLogs = true;
                        inp.IncludeStateSummary = true;
                        inp.IncludeScreenshot = false;
                        inp.IncludeRawSave = false;
                        inp.RedactPrivacy = true;
                        inp.Title = "CLI/REPL 诊断打包";
                        inp.Description = "通过 mgr feedback 命令触发的本地诊断打包";

                        for (int i = 3; i < p.Length; i++)
                        {
                            string tok = p[i];
                            if (tok.StartsWith("withsave=", StringComparison.OrdinalIgnoreCase))
                                inp.IncludeRawSave = tok.EndsWith("1", StringComparison.Ordinal);
                            else if (tok.StartsWith("withshot=", StringComparison.OrdinalIgnoreCase))
                                inp.IncludeScreenshot = tok.EndsWith("1", StringComparison.Ordinal);
                            else if (tok.StartsWith("redact=", StringComparison.OrdinalIgnoreCase))
                                inp.RedactPrivacy = !tok.EndsWith("0", StringComparison.Ordinal);
                            else if (tok.StartsWith("title=", StringComparison.OrdinalIgnoreCase))
                                inp.Title = tok.Substring(6);
                            else if (i == 3 && tok.IndexOf('=') < 0)
                                inp.ModFolder = tok;
                        }

                        ModRecord mr = !string.IsNullOrEmpty(inp.ModFolder) && inp.ModFolder != "__ALL__"
                            ? ModRegistry.Find(inp.ModFolder) : null;
                        if (mr != null)
                        {
                            inp.ModFolder = mr.Folder;
                            inp.ModDisplayName = mr.Name + " (" + mr.Folder + ")";
                            inp.ModOrigin = mr.Origin ?? "builtin";
                            inp.ModAuthor = mr.Author ?? "";
                            inp.ModHomepage = mr.Homepage ?? "";
                        }

                        if (inp.IncludeRawSave)
                        {
                            string rsn;
                            List<SaveSlotEntry> slots = FeedbackCollector.ListAvailableSaves(out rsn);
                            if (slots.Count > 0)
                            {
                                inp.SelectedSaveId = slots[0].Id;
                                inp.SelectedSaveLabel = slots[0].DisplayLabel;
                            }
                        }

                        if (act == "preview")
                        {
                            List<BugFileSpec> prev = FeedbackCollector.BuildPreview(inp);
                            long sum = 0;
                            StringBuilder sb = new StringBuilder();
                            sb.AppendLine("preview files=" + prev.Count);
                            for (int i = 0; i < prev.Count; i++)
                            {
                                sum += prev[i].EstimatedBytes;
                                sb.AppendLine("  " + prev[i].ZipPath + " | " + prev[i].CategoryCn + " | " + prev[i].EstimatedBytes + "B" +
                                    (string.IsNullOrEmpty(prev[i].TruncatedNote) ? "" : " | " + prev[i].TruncatedNote));
                            }
                            sb.AppendLine("totalEstimated=" + sum + " bytes (" + BugReportCore.FormatSize(sum) + ")");
                            return sb.ToString();
                        }

                        if (inp.IncludeScreenshot)
                        {
                            bool wasOpen = ManagerUI.IsOpen;
                            bool started = FeedbackCaptureHost.StartCapture(
                                delegate { if (wasOpen) ManagerUI.SetVisibleForScreenshot(false); },
                                delegate { if (wasOpen) ManagerUI.SetVisibleForScreenshot(true); },
                                delegate(byte[] png, string capErr)
                                {
                                    BugPackResult r = FeedbackCollector.ExecutePack(inp, png);
                                    if (r.Ok)
                                    {
                                        FeedbackHelper.SetClipboardText(r.IssueMarkdown ?? "");
                                        lastHeadlessPackStatus = "OK: " + r.ZipPath + " (" + r.FileCount + " files, " + r.ZipBytes + " bytes" +
                                            (string.IsNullOrEmpty(capErr) ? "" : ", capWarn=" + capErr) + ")";
                                    }
                                    else
                                    {
                                        lastHeadlessPackStatus = "FAIL: " + (r.Error ?? "unknown");
                                    }
                                    Log.Line("mgr feedback pack (withshot=1): " + lastHeadlessPackStatus);
                                });
                            return started ? "PENDING screenshot+pack (query `mgr feedback status`)" : "BUSY capture in progress";
                        }
                        else
                        {
                            BugPackResult r = FeedbackCollector.ExecutePack(inp, null);
                            if (r.Ok)
                            {
                                FeedbackHelper.SetClipboardText(r.IssueMarkdown ?? "");
                                lastHeadlessPackStatus = "OK: " + r.ZipPath + " (" + r.FileCount + " files, " + r.ZipBytes + " bytes)";
                                return lastHeadlessPackStatus;
                            }
                            lastHeadlessPackStatus = "FAIL: " + (r.Error ?? "unknown");
                            return lastHeadlessPackStatus;
                        }
                    }
                default:
                    return "usage: mgr feedback open|close|status|saves|preview|pack";
            }
        }

        static string UpdateCommand(string[] p)
        {
            string act = p.Length > 2 ? p[2].ToLowerInvariant() : "status";
            switch (act)
            {
                case "open":
                    ManagerUI.OpenUpdate();
                    return "update modal open";
                case "close":
                    UpdateUI.Close();
                    return "update modal closed";
                case "check":
                    return UpdateUI.TriggerCheck(false);
                case "cancel":
                    UpdateHelper.CancelCheck();
                    UpdateApplyStatus cs = UpdateHelper.CancelApply();
                    return cs.Message;
                case "apply":
                    {
                        string zipOverride = p.Length > 3 ? p[3] : null;
                        return UpdateUI.TriggerApply(zipOverride);
                    }
                case "mock":
                    {
                        string ver = p.Length > 3 ? p[3] : "1.1.0";
                        int api = 2, minApi = 2;
                        if (p.Length > 4) int.TryParse(p[4], out api);
                        if (p.Length > 5) int.TryParse(p[5], out minApi);
                        return UpdateUI.InjectMockResult(ver, api, minApi);
                    }
                case "status":
                default:
                    {
                        string pv;
                        bool pr = UpdateCore.IsPendingRestart(ModRegistry.ModsDir, out pv);
                        FrameworkEnv env = CompatChecker.ReadFrameworkEnv(ModRegistry.ModsDir, ModRegistry.GameVersion());
                        UpdateCheckResult lr = UpdateUI.LastCheckResult;
                        UpdateApplyStatus ap = UpdateUI.LastApplyStatus;
                        return "local=v" + env.FrameworkVersion + "(api=" + env.ApiVersion + ") open=" + UpdateUI.IsOpen +
                               " checkBusy=" + UpdateHelper.CheckPending + " applyBusy=" + UpdateHelper.ApplyPending +
                               " pendingRestart=" + pr + (pr ? "(v" + pv + ")" : "") +
                               " lastCheck=" + (lr == null ? "none" : (lr.Ok ? ("v" + lr.RemoteFrameworkVersion + " hasUpdate=" + lr.HasUpdate) : ("ERR:" + lr.ErrorCode + ":" + lr.ErrorMessage))) +
                               " applyStage=" + ap.Stage + (ap.Percent > 0 ? ("(" + ap.Percent + "%)") : "");
                    }
            }
        }

        static string CompatCommand(string[] p)
        {
            string target = p.Length > 2 ? p[2] : "all";
            List<ModRecord> all = ModRegistry.Scan();
            StringBuilder sb = new StringBuilder();
            FrameworkEnv env = CompatChecker.ReadFrameworkEnv(ModRegistry.ModsDir, ModRegistry.GameVersion());
            sb.AppendLine("framework=v" + env.FrameworkVersion + " api=" + env.ApiVersion + " minSupported=" + env.MinSupportedApi + " game=" + env.GameVersion);
            int hits = 0;
            for (int i = 0; i < all.Count; i++)
            {
                ModRecord r = all[i];
                if (!string.Equals(target, "all", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(r.Folder, target, StringComparison.OrdinalIgnoreCase)) continue;
                hits++;
                CompatReport cr = r.Compat;
                string worst = cr != null ? cr.Worst.ToString() : "Ok";
                string gh = r.IsGithubManaged ? "github" : "non-github";
                sb.AppendLine("[" + worst + "] " + r.Folder + " (" + r.Origin + ", " + gh + ", v" + r.Version + ", by " + r.Author +
                    (string.IsNullOrEmpty(r.Contributors) ? "" : "+" + r.Contributors) + ")");
                if (cr != null)
                {
                    for (int j = 0; j < cr.Findings.Count; j++)
                        sb.AppendLine("   - " + cr.Findings[j].Severity + " " + cr.Findings[j].Code + ": " + cr.Findings[j].Summary + " | " + cr.Findings[j].Detail);
                }
            }
            if (hits == 0) return "no such mod: " + target;
            return sb.ToString();
        }

        static void Check(StringBuilder sb, ref int pass, ref int warn, ref int fail,
                          string name, bool ok, string detail, bool warnOnly)
        {
            if (ok) { pass++; sb.AppendLine("[PASS] " + name + "  (" + detail + ")"); }
            else if (warnOnly) { warn++; sb.AppendLine("[WARN] " + name + "  (" + detail + ")"); }
            else { fail++; sb.AppendLine("[FAIL] " + name + "  (" + detail + ")"); }
        }
    }
}