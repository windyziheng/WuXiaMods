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
            ModRecord r = ModRegistry.Find(folder);
            if (r == null) return "no such mod: " + folder;
            if (!on && string.Equals(r.Folder, Mod.Name, StringComparison.OrdinalIgnoreCase))
                return "refused: cannot disable the ModManager itself";
            ManagerState.Set(ModRegistry.ModsDir, r.Folder, on, r.Priority);
            string note = "";
            if (on && !r.Loaded && r.HasPayload) note = " | " + LiveLoad(r.Folder);
            Log.Line("manager: " + r.Folder + " -> " + (on ? "enabled" : "disabled") + note);
            return r.Folder + (on ? " 已启用" : " 已停用（Tick 挂起，即时生效）") + note;
        }

        public static string LiveLoad(string folder)
        {
            ModRecord r = ModRegistry.Find(folder);
            if (r == null) return "no such mod: " + folder;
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
                Errors.Record("reload " + folder, inner);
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
            key = (key ?? "").Trim().ToLowerInvariant();
            if (key.Length == 0) return "empty key";
            List<ConfigField> schema = ConfigSchema.Read(r.Root);
            ConfigField f = ConfigSchema.Find(schema, key);
            string norm = ConfigSchema.Normalize(f, value);
            if (norm == null)
                return "invalid value for " + key + " (" + (f != null ? f.Type : "string") + "): " + value;
            Dictionary<string, string> upd = new Dictionary<string, string>();
            upd[key] = norm;
            ConfigFile.Update(Path.Combine(r.Root, "config.txt"), upd);
            string reload = r.Loaded ? ReloadConfig(r.Folder) : "未加载，下次启动生效";
            Log.Line("manager: config " + r.Folder + " " + key + "=" + norm);
            return r.Folder + " " + key + "=" + norm + " | " + reload;
        }

        public static string SetPriority(string folder, int n)
        {
            ModRecord r = ModRegistry.Find(folder);
            if (r == null) return "no such mod: " + folder;
            ManagerState.Set(ModRegistry.ModsDir, r.Folder, r.Enabled, n);
            Log.Line("manager: priority " + r.Folder + "=" + n);
            return r.Folder + " priority=" + n;
        }

        public static string Move(string folder, string how)
        {
            List<ManifestEntry> order = ModManifest.Read(ModRegistry.ModsDir);
            int idx = -1;
            for (int i = 0; i < order.Count; i++)
                if (string.Equals(order[i].Folder, folder, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
            if (idx < 0) return folder + " not in manifest (加入清单 first)";
            int to = idx;
            switch ((how ?? "").ToLowerInvariant())
            {
                case "up": to = idx - 1; break;
                case "down": to = idx + 1; break;
                case "top": to = 0; break;
                case "bottom": to = order.Count - 1; break;
                default: return "usage: move <folder> up|down|top|bottom";
            }
            if (to < 0 || to >= order.Count || to == idx) return "no move";
            ManifestEntry e = order[idx];
            order.RemoveAt(idx);
            order.Insert(to, e);
            ModManifest.WriteOrder(ModRegistry.ModsDir, order);
            Log.Line("manager: order " + folder + " " + (idx + 1) + " -> " + (to + 1));
            return folder + " -> 第 " + (to + 1) + " 位（下次重启生效）";
        }

        public static string SortByPriority()
        {
            List<ModRecord> all = ModRegistry.Scan();
            List<ManifestEntry> order = ModManifest.Read(ModRegistry.ModsDir);
            // stable insertion sort, priority descending
            for (int i = 1; i < order.Count; i++)
            {
                ManifestEntry cur = order[i];
                int pi = PriorityOf(all, cur.Folder);
                int j = i - 1;
                while (j >= 0 && PriorityOf(all, order[j].Folder) < pi)
                {
                    order[j + 1] = order[j];
                    j--;
                }
                order[j + 1] = cur;
            }
            ModManifest.WriteOrder(ModRegistry.ModsDir, order);
            Log.Line("manager: manifest sorted by priority");
            return "已按优先级降序重排加载顺序（下次重启生效）";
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
            if (r.InManifest) return folder + " already in manifest";
            if (!r.HasPayload) return folder + " has no payload dll";
            ManifestEntry e = new ManifestEntry();
            e.Folder = r.Folder;
            e.Dll = r.Dll;
            e.Namespace = r.Ns;
            ModManifest.Add(ModRegistry.ModsDir, e);
            Log.Line("manager: manifest += " + folder);
            return folder + " 已加入清单（下次重启自动加载；现在可点启动加载）";
        }

        public static string RemoveFromManifest(string folder)
        {
            ModRecord r = ModRegistry.Find(folder);
            if (r == null) return "no such mod: " + folder;
            if (string.Equals(r.Folder, Mod.Name, StringComparison.OrdinalIgnoreCase))
                return "refused: cannot remove the ModManager itself";
            if (!r.InManifest) return folder + " not in manifest";
            ModManifest.Remove(ModRegistry.ModsDir, r.Folder);
            Log.Line("manager: manifest -= " + folder);
            return folder + " 已移出清单（下次重启不再加载）";
        }

        public static string LogTail(string folder, int n)
        {
            ModRecord r = ModRegistry.Find(folder);
            if (r == null) return "no such mod: " + folder;
            string path = Path.Combine(r.Root, "logs\\mod.log");
            if (!File.Exists(path)) return "no log: " + path;
            string[] all = File.ReadAllLines(path);
            if (n <= 0) n = 14;
            int start = Math.Max(0, all.Length - n);
            StringBuilder sb = new StringBuilder();
            for (int i = start; i < all.Length; i++) sb.AppendLine(all[i]);
            return sb.ToString();
        }

        public static string Summary()
        {
            List<ModRecord> all = ModRegistry.Scan();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("mods = " + all.Count + "  (manager.txt + mods.txt)");
            sb.AppendLine("folder            status    en  prio  order  name");
            foreach (ModRecord r in all)
            {
                sb.AppendLine(
                    Pad(r.Folder, 18) +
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