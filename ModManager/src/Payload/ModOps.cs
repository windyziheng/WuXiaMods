// ModOps.cs - every manager operation, shared by the UI and the REPL.
//
// Enable/disable writes Mods\manager.txt (every mod's Runner gates on it within
// 0.5s). Enabling an unloaded mod live-loads its payload inside the game's Mono
// domain (Assembly.LoadFrom + <ns>.Bootstrap.Run). Config edits write config.txt
// preserving comments, then hot-reload via the target payload's own
// WuxiaMod.ModEntry.Hooks.Configure delegate (cross-assembly reflection).
// Load order / priority-sort rewrite Mods\mods.txt (effective next restart).
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using WuxiaMod;

namespace ModManager
{
    public static class ModOps
    {
        public static string SetEnabled(string folder, bool on)
        {
            return SetEnabled(folder, on, false);
        }

        public static string SetEnabled(string folder, bool on, bool forceIncompatible)
        {
            ModRecord r = ModRegistry.Find(folder);
            if (r == null) return "no such mod: " + folder;
            if (!on && ManagerState.IsCoreMod(r.Folder))
                return "refused: " + r.Folder + " 为核心模块，不可停用";
            if (on && !forceIncompatible && r.Compat != null && r.Compat.Worst == CompatSeverity.Error)
                return "refused-compat: 「" + r.Name + "」存在严重兼容性问题：" + r.Compat.SummaryLine();
            if (r.Kind == "data")
            {
                // 数据 Mod：启停=合并视图重建（DataMod 内部同步 manager.txt），无 Runner 门控。
                // 撤除旧视图前 DataMod 会强制 GC 释放游戏未 Dispose 的表读句柄。
                string result = on
                    ? DataMod.Enable(ModRegistry.ModsDir, r.Folder, ModRegistry.GameVersion())
                    : DataMod.Disable(ModRegistry.ModsDir, r.Folder, ModRegistry.GameVersion());
                ModRegistry.Invalidate();
                Log.Line("manager: data " + r.Folder + " -> " + (on ? "enable" : "disable") + " | " + result);
                if (result.StartsWith("OK", StringComparison.Ordinal))
                    result += " | " + ReloadDataManagers();
                return result;
            }
            ManagerState.Set(ModRegistry.ModsDir, r.Folder, on, r.Priority);
            ModRegistry.Invalidate();
            string note = "";
            if (on && !r.Loaded && r.HasPayload) note = " | " + LiveLoad(r.Folder);
            if (r.Kind == "hybrid" || r.HasHybridData)
            {
                string gv = ModRegistry.GameVersion();
                string dr = on
                    ? DataMod.Enable(ModRegistry.ModsDir, r.Folder, gv)
                    : DataMod.Disable(ModRegistry.ModsDir, r.Folder, gv);
                if (dr.StartsWith("OK", StringComparison.Ordinal))
                    note += " | " + dr + " | " + ReloadDataManagers();
                else if (!dr.StartsWith("FAIL: 未导入", StringComparison.Ordinal))
                    note += " | " + dr;
                ModRegistry.Invalidate();
            }
            Log.Line("manager: " + r.Folder + " -> " + (on ? "enabled" : "disabled") + note);
            return r.Folder + (on ? " 已启用" : " 已停用（Tick 挂起，即时生效）") + note;
        }

        // ── 统一三方 Mod 导入与卸载（支持代码/数据/混合） ─────────
        public static string ModImport(string source, bool enableAfterImport)
        {
            if (string.IsNullOrEmpty(source)) return "usage: mgr import <包目录或压缩包路径> [enable]";
            string result = ModPackage.Import(ModRegistry.ModsDir, source, null, ModRegistry.GameVersion(), enableAfterImport);
            ModRegistry.Invalidate();
            if (result.StartsWith("OK", StringComparison.Ordinal) && enableAfterImport &&
                (result.IndexOf("混合 Mod", StringComparison.Ordinal) >= 0 || result.IndexOf("已启用", StringComparison.Ordinal) >= 0))
            {
                result += " | " + ReloadDataManagers();
            }
            Log.Line("manager: mod import " + source + " | " + result);
            return result;
        }

        public static string ModUninstall(string folder)
        {
            ModRecord r = ModRegistry.Find(folder);
            if (r == null) return "no such mod: " + folder;
            string result = ModPackage.Uninstall(ModRegistry.ModsDir, r.Folder, ModRegistry.GameVersion());
            ModRegistry.Invalidate();
            if (result.StartsWith("OK", StringComparison.Ordinal) &&
                (result.IndexOf("数据视图已清理", StringComparison.Ordinal) >= 0 || result.IndexOf("已移除", StringComparison.Ordinal) >= 0))
            {
                result += " | " + ReloadDataManagers();
            }
            Log.Line("manager: mod uninstall " + r.Folder + " | " + result);
            return result;
        }

        // ── 外部数据 Mod 专属操作 ────────────────────────────────
        public static string DataImport(string source, string id, string name, string author, string description)
        {
            if (string.IsNullOrEmpty(source)) return "usage: mgr datamod import <源包路径> [id] [name] [author] [desc]";
            string result = DataMod.Import(ModRegistry.ModsDir, source, id, ModRegistry.GameVersion(), name, author, description);
            ModRegistry.Invalidate();
            Log.Line("manager: data import " + source + " | " + result);
            return result;
        }

        public static string DataRemove(string folder)
        {
            ModRecord r = ModRegistry.Find(folder);
            if (r == null) return "no such mod: " + folder;
            if (r.Kind != "data") return folder + " 不是数据 Mod（代码 Mod 请用移出清单）";
            string result = DataMod.Remove(ModRegistry.ModsDir, r.Folder);
            ModRegistry.Invalidate();
            Log.Line("manager: data remove " + r.Folder + " | " + result);
            if (result.StartsWith("OK", StringComparison.Ordinal))
            {
                result += " | " + ReloadDataManagers();
            }
            return result;
        }

        // 手动重建合并视图（优先级/启停变更后的兜底与诊断）。
        public static string DataRebuild()
        {
            string rb = DataMod.Rebuild(ModRegistry.ModsDir, ModRegistry.GameVersion());
            ModRegistry.Invalidate();
            Log.Line("manager: data merge rebuild | " + rb);
            return rb;
        }

        static string DataGuard(ModRecord r, string op)
        {
            if (r != null && r.Kind == "data")
                return r.Folder + " 是数据 Mod（官方通道联接），无" + op + "概念；启停即建/撤链接";
            return null;
        }

        // 数据 Mod 启停后热重载全部数据管理器（ReLoadFile 重走 ExtractTextFile，
        // 实证：联接建撤后调用即可让表格数据即时切换，无需重启）。逐个守卫，互不影响。
        static string ReloadDataManagers()
        {
            int ok = 0, skip = 0, fail = 0;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try { types = asm.GetTypes(); }
                catch { continue; }
                foreach (Type t in types)
                {
                    if (t.FullName == null ||
                        !t.FullName.StartsWith("Heluo.Wulin.", StringComparison.Ordinal) ||
                        !t.FullName.EndsWith("Manager", StringComparison.Ordinal)) continue;
                    // 注：表管理器命名不统一（NeigongUpValueManager/RoutineExpManager 不以
                    // DataManager 结尾），故按 *Manager 全收；无重载方法者自然 skip。
                    try
                    {
                        MethodInfo rl = t.GetMethod("ReLoadFile",
                            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                            null, Type.EmptyTypes, null);
                        // 部分管理器（如 NeigongUpValueManager）只有 LoadFile(String)：
                        // 其内部走 ExtractTextFile（architecture §2），传 null 重读合并视图。
                        bool viaLoadFile = false;
                        if (rl == null)
                        {
                            rl = t.GetMethod("LoadFile",
                                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                                null, new Type[] { typeof(string) }, null);
                            viaLoadFile = rl != null;
                        }
                        if (rl == null) { skip++; continue; }
                        object inst = null;
                        PropertyInfo sp = t.GetProperty("Singleton", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                        if (sp != null) inst = sp.GetValue(null, null);
                        if (inst == null)
                        {
                            FieldInfo inf = t.GetField("instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                            if (inf != null) inst = inf.GetValue(null);
                        }
                        if (inst == null) { skip++; continue; }
                        if (viaLoadFile)
                        {
                            // LoadFile(表名) 语义（IL 实证：arg 直传 ExtractTextFile；且 Append 不清表）。
                            // 表名候选：类型名去 Manager 后缀 / 类型名本身；优先当前合并视图有散档者。
                            string n1 = t.Name.EndsWith("Manager", StringComparison.Ordinal)
                                ? t.Name.Substring(0, t.Name.Length - 7) : t.Name;
                            string n2 = t.Name;
                            string view = Path.Combine(ModRegistry.ModsDir, ModRegistry.GameVersion() ?? "");
                            string name = File.Exists(Path.Combine(view, "Config\\TextFiles\\" + n1 + ".txt")) ? n1
                                : (File.Exists(Path.Combine(view, "Config\\TextFiles\\" + n2 + ".txt")) ? n2 : n1);
                            // 快照→清表→重读→空则回滚，避免错名/no-op 留下空表
                            FieldInfo lf = null;
                            foreach (FieldInfo fi in t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                                if (typeof(System.Collections.IList).IsAssignableFrom(fi.FieldType) && fi.FieldType.IsGenericType)
                                { lf = fi; break; }
                            System.Collections.IList list = lf != null ? lf.GetValue(inst) as System.Collections.IList : null;
                            object[] snap = null;
                            if (list != null)
                            {
                                snap = new object[list.Count];
                                list.CopyTo(snap, 0);
                                list.Clear();
                            }
                            rl.Invoke(inst, new object[] { name });
                            if (list != null && list.Count == 0 && snap != null)
                                foreach (object o in snap) list.Add(o);
                        }
                        else rl.Invoke(inst, null);
                        ok++;
                    }
                    catch { fail++; }
                }
            }
            Log.Line("manager: data managers reloaded ok=" + ok + " skip=" + skip + " fail=" + fail);
            return "数据表已热重载（" + ok + " 个管理器" + (fail > 0 ? "，" + fail + " 失败" : "") + "）";
        }

        public static string LiveLoad(string folder)
        {
            ModRecord r = ModRegistry.Find(folder);
            if (r == null) return "no such mod: " + folder;
            string g = DataGuard(r, "启动加载"); if (g != null) return g;
            if (r.Loaded) return r.Folder + " already loaded";
            if (!r.HasPayload) return r.Folder + " payload missing";
            try
            {
                string dll = Path.Combine(ModRegistry.ModsDir, r.Dll);
                Assembly asm = Assembly.LoadFrom(dll);
                Type boot = asm.GetType(r.Ns + ".Bootstrap", false);
                if (boot == null) return "Bootstrap type not found in " + r.Dll;
                MethodInfo run = boot.GetMethod("Run", Type.EmptyTypes);
                if (run == null) return "Bootstrap.Run not found in " + r.Dll;
                run.Invoke(null, null);
                ModRegistry.InvalidateAssemblies();
                Log.Line("manager: live-loaded " + r.Folder);
                return r.Folder + " 已即时加载";
            }
            catch (Exception e)
            {
                Exception inner = e.InnerException ?? e;
                Errors.Record("liveload " + folder, inner);
                return "live load failed: " + inner.GetType().Name + ": " + inner.Message;
            }
        }

        public static string ReloadConfig(string folder)
        {
            ModRecord r = ModRegistry.Find(folder);
            if (r == null) return "no such mod: " + folder;
            return ReloadConfigRecord(r);
        }

        static string ReloadConfigRecord(ModRecord r)
        {
            string g = DataGuard(r, "动态配置"); if (g != null) return g;
            if (!r.Loaded) return r.Folder + " 未加载（先启动加载或重启游戏）";
            try
            {
                Type entry = r.Asm.GetType("WuxiaMod.ModEntry", false);
                if (entry != null)
                {
                    FieldInfo hf = entry.GetField("Hooks", BindingFlags.Public | BindingFlags.Static);
                    object hooks = hf != null ? hf.GetValue(null) : null;
                    if (hooks != null)
                    {
                        FieldInfo cf = hooks.GetType().GetField("Configure");
                        Delegate d = cf != null ? cf.GetValue(hooks) as Delegate : null;
                        if (d != null)
                        {
                            d.DynamicInvoke(null);
                            Log.Line("manager: hot-reloaded config of " + r.Folder);
                            return r.Folder + " 配置已热重载";
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Exception inner = e.InnerException ?? e;
                Errors.Record("reload " + r.Folder, inner);
                return "reload failed: " + inner.GetType().Name + ": " + inner.Message;
            }
            // fallback: the target's REPL channel (old payloads without Hooks)
            try
            {
                File.WriteAllText(Path.Combine(r.Root, "cmd.txt"), "reload\n", Encoding.UTF8);
                return r.Folder + " reload sent via cmd.txt";
            }
            catch (Exception e) { return "reload fallback failed: " + e.Message; }
        }

        public static string SetConfig(string folder, string key, string value)
        {
            ModRecord r = ModRegistry.Find(folder);
            if (r == null) return "no such mod: " + folder;
            string g = DataGuard(r, "动态配置"); if (g != null) return g;
            key = (key ?? "").Trim().ToLowerInvariant();
            if (key.Length == 0) return "empty key";
            List<ConfigField> schema = ConfigSchema.Read(r.Root);
            ConfigField f = ConfigSchema.Find(schema, key);
            if (f != null && f.Type == "hotkey")
            {
                string hkMsg = HotkeyClient.SetBinding(f.Default, value);
                Log.Line("manager: hotkey " + f.Default + " -> " + value + " | " + hkMsg);
                return hkMsg;
            }
            string norm = ConfigSchema.Normalize(f, value);
            if (norm == null)
                return "invalid value for " + key + " (" + (f != null ? f.Type : "string") + "): " + value;
            Dictionary<string, string> upd = new Dictionary<string, string>();
            upd[key] = norm;
            ConfigFile.Update(Path.Combine(r.Root, "config.txt"), upd);
            string reload = r.Loaded ? ReloadConfigRecord(r) : "已保存，启用或重启后生效";
            Log.Line("manager: config " + r.Folder + " " + key + "=" + norm);
            return r.Folder + " " + key + "=" + norm + " | " + reload;
        }

        // 单项重置：删除 config.txt 中该键（保留注释），回到 schema 默认/隐式默认，
        // 随后热重载目标 Mod 配置。与 SetConfig 同样跨程序集走 Hooks.Configure。
        public static string ResetConfig(string folder, string key)
        {
            ModRecord r = ModRegistry.Find(folder);
            if (r == null) return "no such mod: " + folder;
            string g = DataGuard(r, "动态配置"); if (g != null) return g;
            key = (key ?? "").Trim().ToLowerInvariant();
            if (key.Length == 0) return "empty key";
            ConfigField f = ConfigSchema.Find(ConfigSchema.Read(r.Root), key);
            if (f != null && f.Type == "hotkey")
            {
                string hkMsg = HotkeyClient.ResetBinding(f.Default);
                Log.Line("manager: hotkey reset " + f.Default + " | " + hkMsg);
                return hkMsg;
            }
            bool removed = ConfigFile.Remove(Path.Combine(r.Root, "config.txt"), key);
            string reload = r.Loaded ? ReloadConfigRecord(r) : "已保存，启用或重启后生效";
            Log.Line("manager: config reset " + r.Folder + " " + key + (removed ? " (removed)" : " (absent)"));
            return r.Folder + " " + key + " 已重置为默认" + (removed ? "" : "（本就未设置）") + " | " + reload;
        }

        public static string SetPriority(string folder, int n)
        {
            ModRecord r = ModRegistry.Find(folder);
            if (r == null) return "no such mod: " + folder;
            if (ManagerState.IsCoreMod(r.Folder))
                return "refused: " + r.Folder + " 为核心模块，优先级锁定不可修改";
            ManagerState.Set(ModRegistry.ModsDir, r.Folder, r.Enabled, n);
            ModRegistry.Invalidate();
            Log.Line("manager: priority " + r.Folder + "=" + n);
            if (r.Kind == "data" || r.Kind == "hybrid" || r.HasHybridData)
            {
                // 数据/混合 Mod 优先级=重合裁决权：改后立即重建合并视图 + 热重载表格
                string rb = DataMod.Rebuild(ModRegistry.ModsDir, ModRegistry.GameVersion());
                ModRegistry.Invalidate();
                if (rb.StartsWith("OK", StringComparison.Ordinal)) rb += " | " + ReloadDataManagers();
                return r.Folder + " priority=" + n + " | " + rb;
            }
            return r.Folder + " priority=" + n;
        }

        public static string Move(string folder, string how)
        {
            ModRecord rr = ModRegistry.Find(folder);
            string g = DataGuard(rr, "加载顺序"); if (g != null) return g;
            if (ManagerState.IsCoreMod(folder))
                return "refused: " + folder + " 固定在核心区，不可调整顺序";
            List<ManifestEntry> order = ModManifest.Read(ModRegistry.ModsDir);
            int idx = -1;
            for (int i = 0; i < order.Count; i++)
                if (string.Equals(order[i].Folder, folder, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
            if (idx < 0) return folder + " not in manifest (加入清单 first)";
            int minIdx = 0;
            while (minIdx < order.Count && ManagerState.IsCoreMod(order[minIdx].Folder)) minIdx++;
            int to = idx;
            switch ((how ?? "").ToLowerInvariant())
            {
                case "up": to = idx - 1; break;
                case "down": to = idx + 1; break;
                case "top": to = minIdx; break;
                case "bottom": to = order.Count - 1; break;
                default: return "usage: move <folder> up|down|top|bottom";
            }
            if (to < minIdx) to = minIdx;
            if (to >= order.Count || to == idx) return idx == minIdx ? "已位于核心模块之后首位" : "no move";
            ManifestEntry e = order[idx];
            order.RemoveAt(idx);
            order.Insert(to, e);
            ModManifest.WriteOrder(ModRegistry.ModsDir, order);
            ModRegistry.Invalidate();
            Log.Line("manager: order " + folder + " " + (idx + 1) + " -> " + (to + 1));
            return folder + " -> 第 " + (to + 1) + " 位（下次重启生效）";
        }

        public static string SortByPriority()
        {
            List<ModRecord> all = ModRegistry.Scan();
            List<ManifestEntry> order = ModManifest.Read(ModRegistry.ModsDir);
            // 核心模块（ModManager/HotkeyManager）始终按核心优先级锁定在最前，其余 Mod 按优先级稳定降序排列
            List<ManifestEntry> cores = new List<ManifestEntry>();
            List<ManifestEntry> rest = new List<ManifestEntry>();
            for (int i = 0; i < order.Count; i++)
            {
                if (ManagerState.IsCoreMod(order[i].Folder))
                    cores.Add(order[i]);
                else
                    rest.Add(order[i]);
            }
            for (int i = 1; i < cores.Count; i++)
            {
                ManifestEntry cur = cores[i];
                int pi = ManagerState.CorePriority(cur.Folder);
                int j = i - 1;
                while (j >= 0 && ManagerState.CorePriority(cores[j].Folder) < pi)
                {
                    cores[j + 1] = cores[j];
                    j--;
                }
                cores[j + 1] = cur;
            }
            for (int i = 1; i < rest.Count; i++)
            {
                ManifestEntry cur = rest[i];
                int pi = PriorityOf(all, cur.Folder);
                int j = i - 1;
                while (j >= 0 && PriorityOf(all, rest[j].Folder) < pi)
                {
                    rest[j + 1] = rest[j];
                    j--;
                }
                rest[j + 1] = cur;
            }
            List<ManifestEntry> sorted = new List<ManifestEntry>();
            sorted.AddRange(cores);
            sorted.AddRange(rest);
            ModManifest.WriteOrder(ModRegistry.ModsDir, sorted);
            ModRegistry.Invalidate();
            Log.Line("manager: manifest sorted by priority (core mods pinned first)");
            return "已按优先级降序重排加载顺序（核心模块保持首位，下次重启生效）";
        }

        static int PriorityOf(List<ModRecord> all, string folder)
        {
            foreach (ModRecord r in all)
                if (string.Equals(r.Folder, folder, StringComparison.OrdinalIgnoreCase)) return r.Priority;
            return 0;
        }

        public static string AddToManifest(string folder)
        {
            ModRecord r = ModRegistry.Find(folder);
            if (r == null) return "no such mod: " + folder;
            string g = DataGuard(r, "清单"); if (g != null) return g;
            if (r.InManifest) return folder + " already in manifest";
            if (!r.HasPayload) return folder + " has no payload dll";
            ManifestEntry e = new ManifestEntry();
            e.Folder = r.Folder;
            e.Dll = r.Dll;
            e.Namespace = r.Ns;
            ModManifest.Add(ModRegistry.ModsDir, e);
            ModRegistry.Invalidate();
            Log.Line("manager: manifest += " + folder);
            return folder + " 已加入清单（下次重启自动加载；现在可点启动加载）";
        }

        public static string RemoveFromManifest(string folder)
        {
            ModRecord r = ModRegistry.Find(folder);
            if (r == null) return "no such mod: " + folder;
            if (ManagerState.IsCoreMod(r.Folder))
                return "refused: " + r.Folder + " 为核心模块，不可移出清单";
            if (!r.InManifest) return folder + " not in manifest";
            ModManifest.Remove(ModRegistry.ModsDir, r.Folder);
            ModRegistry.Invalidate();
            Log.Line("manager: manifest -= " + folder);
            return folder + " 已移出清单（下次重启不再加载）";
        }

        public static string LogTail(string folder, int n)
        {
            ModRecord r = ModRegistry.Find(folder);
            if (r == null) return "no such mod: " + folder;
            if (n <= 0) n = 14;
            if (r.Kind == "data")
            {
                // 数据 Mod 无独立日志：从管理器日志里过滤它的操作记录
                string mine = Path.Combine(Mod.Root, "logs\\mod.log");
                if (!File.Exists(mine)) return "no log: " + mine;
                List<string> hits = new List<string>();
                foreach (string line in File.ReadAllLines(mine))
                    if (line.IndexOf("data " + r.Folder, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        line.IndexOf(r.Folder, StringComparison.OrdinalIgnoreCase) >= 0)
                        hits.Add(line);
                StringBuilder sb2 = new StringBuilder();
                sb2.AppendLine("（数据 Mod 操作记录，来自管理器日志）");
                int start2 = Math.Max(0, hits.Count - n);
                for (int i = start2; i < hits.Count; i++) sb2.AppendLine(hits[i]);
                if (hits.Count == 0) sb2.AppendLine("（暂无记录）");
                return sb2.ToString();
            }
            string path = Path.Combine(r.Root, "logs\\mod.log");
            if (!File.Exists(path)) return "no log: " + path;
            string[] all = File.ReadAllLines(path);
            int start = Math.Max(0, all.Length - n);
            StringBuilder sb = new StringBuilder();
            for (int i = start; i < all.Length; i++) sb.AppendLine(all[i]);
            return sb.ToString();
        }

        public static string Summary()
        {
            List<ModRecord> all = ModRegistry.Scan();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("mods = " + all.Count + "  (manager.txt + mods.txt + datamod.txt)");
            sb.AppendLine("folder            kind  status    en  prio  order  name");
            foreach (ModRecord r in all)
            {
                sb.AppendLine(
                    Pad(r.Folder, 18) +
                    Pad(r.Kind, 6) +
                    Pad(r.Status, 10) +
                    Pad(r.Enabled ? "1" : "0", 4) +
                    Pad(r.Priority.ToString(), 6) +
                    Pad(r.InManifest ? (r.Order + 1).ToString() : "-", 7) +
                    r.Name);
            }
            return sb.ToString();
        }

        static string Pad(string s, int w)
        {
            if (s == null) s = "";
            return s.Length >= w ? s.Substring(0, w) : s + new string(' ', w - s.Length);
        }
    }
}