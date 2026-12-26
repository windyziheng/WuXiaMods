// Hotkey.cs - 全局快捷键契约、多键组合编解码、内置 19 项定义与 Mods\hotkeys.txt 唯一存储。
//
// 纯 .NET 3.5 实现（零 UnityEngine 编译依赖，便于游戏外 TestManager.exe 契约单测复用）。
// 键码整数与 UnityEngine.KeyCode 严格一致：
//   None=0, Tab=9, Escape=27, Space=32, Alpha0..9=48..57, A..Z=97..122,
//   Keypad0..9=256..265, Insert=277, Home=278, End=279, PageUp=280, PageDown=281, F1..F12=282..293 等。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WuxiaMod
{
    [Flags]
    public enum HotkeyMods
    {
        None = 0,
        Ctrl = 1,
        Alt = 2,
        Shift = 4
    }

    public struct HotkeyCombo : IEquatable<HotkeyCombo>
    {
        public HotkeyMods Mods;
        public int Key;

        public static readonly HotkeyCombo None = new HotkeyCombo(HotkeyMods.None, 0);
        public static readonly HotkeyCombo EscapeLocked = new HotkeyCombo(HotkeyMods.None, 27);

        public HotkeyCombo(HotkeyMods mods, int key)
        {
            if (key == 0)
            {
                Mods = HotkeyMods.None;
                Key = 0;
            }
            else
            {
                Mods = mods;
                Key = key;
            }
        }

        public bool IsNone { get { return Key == 0; } }

        public bool Equals(HotkeyCombo other)
        {
            return Mods == other.Mods && Key == other.Key;
        }

        public override bool Equals(object obj)
        {
            if (!(obj is HotkeyCombo)) return false;
            return Equals((HotkeyCombo)obj);
        }

        public override int GetHashCode()
        {
            return (((int)Mods) << 16) ^ Key;
        }

        public static bool operator ==(HotkeyCombo a, HotkeyCombo b) { return a.Equals(b); }
        public static bool operator !=(HotkeyCombo a, HotkeyCombo b) { return !a.Equals(b); }

        public override string ToString() { return ToSpec(); }

        public string ToSpec()
        {
            if (Key == 0) return "None";
            StringBuilder sb = new StringBuilder();
            if ((Mods & HotkeyMods.Ctrl) != 0) sb.Append("Ctrl+");
            if ((Mods & HotkeyMods.Alt) != 0) sb.Append("Alt+");
            if ((Mods & HotkeyMods.Shift) != 0) sb.Append("Shift+");
            sb.Append(PrimaryToSpec(Key));
            return sb.ToString();
        }

        public string ToDisplay()
        {
            if (Key == 0) return "未绑定";
            StringBuilder sb = new StringBuilder();
            if ((Mods & HotkeyMods.Ctrl) != 0) sb.Append("Ctrl + ");
            if ((Mods & HotkeyMods.Alt) != 0) sb.Append("Alt + ");
            if ((Mods & HotkeyMods.Shift) != 0) sb.Append("Shift + ");
            sb.Append(PrimaryToDisplay(Key));
            return sb.ToString();
        }

        public static string ModsPrefixDisplay(HotkeyMods mods)
        {
            StringBuilder sb = new StringBuilder();
            if ((mods & HotkeyMods.Ctrl) != 0) sb.Append("Ctrl + ");
            if ((mods & HotkeyMods.Alt) != 0) sb.Append("Alt + ");
            if ((mods & HotkeyMods.Shift) != 0) sb.Append("Shift + ");
            return sb.ToString();
        }

        // 所有允许玩家录键绑定的主键（严格排除 Esc=27、Return=13、方向键、修饰键 303..319、锁键 300..302、鼠标键 323..329）。
        public static readonly int[] AllowedPrimaries = BuildAllowedPrimaries();

        static int[] BuildAllowedPrimaries()
        {
            List<int> list = new List<int>();
            for (int k = 282; k <= 293; k++) list.Add(k);   // F1..F12
            for (int k = 97; k <= 122; k++) list.Add(k);    // A..Z
            for (int k = 48; k <= 57; k++) list.Add(k);     // Alpha0..9
            list.Add(9);    // Tab
            list.Add(32);   // Space
            list.Add(8);    // Backspace
            list.Add(127);  // Delete
            list.Add(277);  // Insert
            list.Add(278);  // Home
            list.Add(279);  // End
            list.Add(280);  // PageUp
            list.Add(281);  // PageDown
            list.Add(96);   // BackQuote `
            list.Add(45);   // Minus -
            list.Add(61);   // Equals =
            list.Add(91);   // LeftBracket [
            list.Add(93);   // RightBracket ]
            list.Add(92);   // Backslash \
            list.Add(59);   // Semicolon ;
            list.Add(39);   // Quote '
            list.Add(44);   // Comma ,
            list.Add(46);   // Period .
            list.Add(47);   // Slash /
            list.Add(273);  // UpArrow
            list.Add(274);  // DownArrow
            list.Add(275);  // RightArrow
            list.Add(276);  // LeftArrow
            for (int k = 256; k <= 270; k++) list.Add(k);   // Keypad0..9 + . / * - +
            return list.ToArray();
        }

        public static bool IsAllowedPrimaryKey(int key)
        {
            for (int i = 0; i < AllowedPrimaries.Length; i++)
                if (AllowedPrimaries[i] == key) return true;
            return false;
        }

        public static bool TryParse(string raw, out HotkeyCombo combo)
        {
            combo = None;
            string s = (raw ?? "").Trim();
            if (s.Length == 0 ||
                string.Equals(s, "None", StringComparison.OrdinalIgnoreCase) ||
                s == "未绑定" || s == "禁用" || s == "无")
            {
                combo = None;
                return true;
            }

            string[] parts = s.Split('+');
            HotkeyMods mods = HotkeyMods.None;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                string m = parts[i].Trim().ToLowerInvariant();
                if (m.Length == 0) return false;
                if (m == "ctrl" || m == "control" || m == "lctrl" || m == "rctrl") mods |= HotkeyMods.Ctrl;
                else if (m == "alt" || m == "lalt" || m == "ralt") mods |= HotkeyMods.Alt;
                else if (m == "shift" || m == "lshift" || m == "rshift") mods |= HotkeyMods.Shift;
                else return false;
            }

            string keyPart = parts[parts.Length - 1].Trim();
            int key;
            if (!TryParsePrimaryKey(keyPart, out key)) return false;
            if (!IsAllowedPrimaryKey(key)) return false;
            combo = new HotkeyCombo(mods, key);
            return true;
        }

        public static bool TryParsePrimaryKey(string raw, out int key)
        {
            key = 0;
            string k = (raw ?? "").Trim();
            if (k.Length == 0) return false;
            string low = k.ToLowerInvariant();

            if (low.Length == 1)
            {
                char ch = low[0];
                if (ch >= 'a' && ch <= 'z') { key = (int)ch; return true; }
                if (ch >= '0' && ch <= '9') { key = (int)ch; return true; }
                if (ch == '`') { key = 96; return true; }
                if (ch == '-') { key = 45; return true; }
                if (ch == '=') { key = 61; return true; }
                if (ch == '[') { key = 91; return true; }
                if (ch == ']') { key = 93; return true; }
                if (ch == '\\') { key = 92; return true; }
                if (ch == ';') { key = 59; return true; }
                if (ch == '\'') { key = 39; return true; }
                if (ch == ',') { key = 44; return true; }
                if (ch == '.') { key = 46; return true; }
                if (ch == '/') { key = 47; return true; }
            }

            if (low.StartsWith("f", StringComparison.Ordinal) && low.Length >= 2 && low.Length <= 3)
            {
                int fn;
                if (int.TryParse(low.Substring(1), out fn) && fn >= 1 && fn <= 12)
                {
                    key = 281 + fn;
                    return true;
                }
            }

            if (low.StartsWith("alpha", StringComparison.Ordinal) && low.Length == 6)
            {
                char ch = low[5];
                if (ch >= '0' && ch <= '9') { key = (int)ch; return true; }
            }

            if (low.StartsWith("keypad", StringComparison.Ordinal) && low.Length == 7)
            {
                char ch = low[6];
                if (ch >= '0' && ch <= '9') { key = 256 + (ch - '0'); return true; }
            }
            if (low.StartsWith("num", StringComparison.Ordinal) && low.Length == 4)
            {
                char ch = low[3];
                if (ch >= '0' && ch <= '9') { key = 256 + (ch - '0'); return true; }
            }

            switch (low)
            {
                case "tab": key = 9; return true;
                case "space": key = 32; return true;
                case "backspace": key = 8; return true;
                case "delete":
                case "del": key = 127; return true;
                case "insert":
                case "ins": key = 277; return true;
                case "home": key = 278; return true;
                case "end": key = 279; return true;
                case "pageup":
                case "pgup": key = 280; return true;
                case "pagedown":
                case "pgdn": key = 281; return true;
                case "backquote":
                case "tilde": key = 96; return true;
                case "minus": key = 45; return true;
                case "equals": key = 61; return true;
                case "leftbracket": key = 91; return true;
                case "rightbracket": key = 93; return true;
                case "backslash": key = 92; return true;
                case "semicolon": key = 59; return true;
                case "quote": key = 39; return true;
                case "comma": key = 44; return true;
                case "period": key = 46; return true;
                case "slash": key = 47; return true;
                case "keypadperiod":
                case "num.": key = 266; return true;
                case "keypaddivide":
                case "num/": key = 267; return true;
                case "keypadmultiply":
                case "num*": key = 268; return true;
                case "keypadminus":
                case "num-": key = 269; return true;
                case "keypadplus":
                case "numplus": key = 270; return true;
                case "up":
                case "uparrow":
                case "↑":
                case "方向键↑":
                case "方向键 ↑": key = 273; return true;
                case "down":
                case "downarrow":
                case "↓":
                case "方向键↓":
                case "方向键 ↓": key = 274; return true;
                case "right":
                case "rightarrow":
                case "→":
                case "方向键→":
                case "方向键 →": key = 275; return true;
                case "left":
                case "leftarrow":
                case "←":
                case "方向键←":
                case "方向键 ←": key = 276; return true;
                default: return false;
            }
        }

        public static string PrimaryToSpec(int key)
        {
            if (key == 0) return "None";
            if (key == 27) return "Escape";
            if (key >= 282 && key <= 293) return "F" + (key - 281);
            if (key >= 97 && key <= 122) return ((char)('A' + (key - 97))).ToString();
            if (key >= 48 && key <= 57) return ((char)key).ToString();
            if (key >= 256 && key <= 265) return "Keypad" + (key - 256);
            switch (key)
            {
                case 9: return "Tab";
                case 32: return "Space";
                case 8: return "Backspace";
                case 127: return "Delete";
                case 277: return "Insert";
                case 278: return "Home";
                case 279: return "End";
                case 280: return "PageUp";
                case 281: return "PageDown";
                case 96: return "BackQuote";
                case 45: return "Minus";
                case 61: return "Equals";
                case 91: return "LeftBracket";
                case 93: return "RightBracket";
                case 92: return "Backslash";
                case 59: return "Semicolon";
                case 39: return "Quote";
                case 44: return "Comma";
                case 46: return "Period";
                case 47: return "Slash";
                case 266: return "KeypadPeriod";
                case 267: return "KeypadDivide";
                case 268: return "KeypadMultiply";
                case 269: return "KeypadMinus";
                case 270: return "KeypadPlus";
                case 273: return "Up";
                case 274: return "Down";
                case 275: return "Right";
                case 276: return "Left";
                default: return key.ToString();
            }
        }

        public static string PrimaryToDisplay(int key)
        {
            if (key == 0) return "未绑定";
            if (key == 27) return "Esc";
            if (key >= 256 && key <= 265) return "Num" + (key - 256);
            switch (key)
            {
                case 280: return "PgUp";
                case 281: return "PgDn";
                case 277: return "Insert";
                case 127: return "Del";
                case 8: return "Back";
                case 96: return "`";
                case 45: return "-";
                case 61: return "=";
                case 91: return "[";
                case 93: return "]";
                case 92: return "\\";
                case 59: return ";";
                case 39: return "'";
                case 44: return ",";
                case 46: return ".";
                case 47: return "/";
                case 266: return "Num.";
                case 267: return "Num/";
                case 268: return "Num*";
                case 269: return "Num-";
                case 270: return "Num+";
                case 273: return "方向键 ↑";
                case 274: return "方向键 ↓";
                case 275: return "方向键 →";
                case 276: return "方向键 ←";
                default: return PrimaryToSpec(key);
            }
        }
    }

    public sealed class HotkeyActionDef
    {
        public string Id;
        public string Name;
        public string Description;
        public string Category;       // core / mod / mapmove / third_party / native_common / native_battle
        public string OwnerMod;       // "ModManager", ..., or "Native"
        public HotkeyCombo DefaultCombo;
        public bool Locked;
        public bool IsDynamic;        // 运行期由三方/业务 Mod 动态注册
        public int NativeKeyCode;     // 非 0 表示映射对应的游戏原生 Input 按键码
        public bool NativeUsesHold;   // true = GetKey 也按新绑定映射（如战斗镜头按住旋转）
    }

    public sealed class HotkeySwapResult
    {
        public bool Success;
        public bool Changed;
        public string ActionId = "";
        public HotkeyCombo NewCombo = HotkeyCombo.None;
        public string SwappedWithId = "";
        public HotkeyCombo SwappedToCombo = HotkeyCombo.None;
        public string Message = "";
    }

    public static class HotkeyCatalog
    {
        public static List<HotkeyActionDef> BuildDefaults()
        {
            List<HotkeyActionDef> list = new List<HotkeyActionDef>();

            // ---- 核心框架 ----
            list.Add(Make("modmanager.toggle", "打开/关闭 Mod 管理器",
                "随时呼出或关闭 Mod 管理器面板（全局生效）",
                "core", "ModManager", HotkeyMods.None, 290 /*F9*/, false, 0, false));
            list.Add(Make("hotkeymanager.toggle", "打开/关闭快捷键管理",
                "随时呼出或关闭全局快捷键统一管理面板",
                "core", "HotkeyManager", HotkeyMods.None, 292 /*F11*/, false, 0, false));

            // ---- 大地图八向移动 ----
            list.Add(Make("mapmove.up", "大地图向上移动",
                "大地图与城镇探索场景向屏幕对应方向移动（支持双键八向与轻功冲刺）",
                "mapmove", "HotkeyManager", HotkeyMods.None, 119 /*W*/, false, 0, false));
            list.Add(Make("mapmove.down", "大地图向下移动",
                "大地图与城镇探索场景向屏幕对应方向移动（支持双键八向与轻功冲刺）",
                "mapmove", "HotkeyManager", HotkeyMods.None, 115 /*S*/, false, 0, false));
            list.Add(Make("mapmove.left", "大地图向左移动",
                "大地图与城镇探索场景向屏幕对应方向移动（支持双键八向与轻功冲刺）",
                "mapmove", "HotkeyManager", HotkeyMods.None, 97 /*A*/, false, 0, false));
            list.Add(Make("mapmove.right", "大地图向右移动",
                "大地图与城镇探索场景向屏幕对应方向移动（支持双键八向与轻功冲刺）",
                "mapmove", "HotkeyManager", HotkeyMods.None, 100 /*D*/, false, 0, false));

            // ---- 游戏原生 · 系统保留（锁定）----
            list.Add(Make("native.system_esc", "返回 / 关窗 / 系统菜单 / 战斗取消",
                "游戏与所有弹窗通用退出及取消键，系统锁定保留不可更改",
                "native_common", "Native", HotkeyMods.None, 27 /*Escape*/, true, 27, false));

            // ---- 游戏原生 · 常规与探索 ----
            list.Add(Make("native.player_status", "人物状态栏 / 战斗停特写",
                "非战斗下开关主角属性状态栏；战斗中停止镜头特写追踪",
                "native_common", "Native", HotkeyMods.None, 99 /*C*/, false, 99, false));
            list.Add(Make("native.skip_movie", "跳过剧情与对话 / 战斗镜头左旋",
                "按一下跳过开场电影、过场剧情及大地图/养成人物对话至结束或选择点；战斗中按住向左旋转镜头",
                "native_common", "Native", HotkeyMods.None, 113 /*Q*/, false, 113, true));
            list.Add(Make("native.view_switch", "探索视角远近 / 战斗切人与布阵",
                "探索场景切换俯瞰视角；战斗中切换己方角色或浏览布阵位",
                "native_common", "Native", HotkeyMods.None, 9 /*Tab*/, false, 9, false));
            list.Add(Make("native.create_reroll", "新建角色随机属性",
                "开局创建人物界面随机重随初始资质天赋属性",
                "native_common", "Native", HotkeyMods.None, 32 /*Space*/, false, 32, false));
            list.Add(Make("native.screenshot", "游戏原生截图",
                "保存游戏 ScreenShot 目录截图（注：不含 Steam 客户端自身截图）",
                "native_common", "Native", HotkeyMods.None, 293 /*F12*/, false, 293, false));

            // ---- 游戏原生 · 战斗 ----
            list.Add(Make("native.battle_cam_rot_right", "战斗镜头右旋（按住）",
                "六角格战斗中按住向右平滑旋转战场镜头",
                "native_battle", "Native", HotkeyMods.None, 101 /*E*/, false, 101, true));
            list.Add(Make("native.battle_skill_1", "战斗招式 1",
                "战斗行动栏快速选中当前套路第 1 式招式",
                "native_battle", "Native", HotkeyMods.None, 49 /*Alpha1*/, false, 49, false));
            list.Add(Make("native.battle_skill_2", "战斗招式 2",
                "战斗行动栏快速选中当前套路第 2 式招式",
                "native_battle", "Native", HotkeyMods.None, 50 /*Alpha2*/, false, 50, false));
            list.Add(Make("native.battle_skill_3", "战斗招式 3",
                "战斗行动栏快速选中当前套路第 3 式招式",
                "native_battle", "Native", HotkeyMods.None, 51 /*Alpha3*/, false, 51, false));

            return list;
        }

        static HotkeyActionDef Make(string id, string name, string desc, string cat, string owner,
            HotkeyMods mods, int key, bool locked, int nativeKey, bool nativeHold)
        {
            HotkeyActionDef d = new HotkeyActionDef();
            d.Id = id;
            d.Name = name;
            d.Description = desc;
            d.Category = cat;
            d.OwnerMod = owner;
            d.DefaultCombo = new HotkeyCombo(mods, key);
            d.Locked = locked;
            d.NativeKeyCode = nativeKey;
            d.NativeUsesHold = nativeHold;
            return d;
        }

        // 从 Mods\ 中真实存在的 Mod 目录的 config.schema.txt 声明式发现快捷键（完全去硬编码）。
        // 返回历史 config.txt 迁移元组 { folder, cfgKey, actionId }，供首次初始化 hotkeys.txt 无损迁移。
        public static List<string[]> DiscoverModHotkeys(string modsDir, List<HotkeyActionDef> target)
        {
            List<string[]> migs = new List<string[]>();
            migs.Add(new string[] { "ModManager", "hotkey", "modmanager.toggle" });

            if (string.IsNullOrEmpty(modsDir) || !Directory.Exists(modsDir))
                return migs;

            List<string> folders = new List<string>();
            HashSet<string> seenFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<ManifestEntry> manifest = ModManifest.Read(modsDir);
            for (int i = 0; i < manifest.Count; i++)
            {
                string f = manifest[i].Folder;
                if (!string.IsNullOrEmpty(f) && seenFolders.Add(f)) folders.Add(f);
            }
            if (folders.Count == 0)
            {
                try
                {
                    string[] dirs = Directory.GetDirectories(modsDir);
                    Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < dirs.Length; i++)
                    {
                        string bn = Path.GetFileName(dirs[i]);
                        if (!string.IsNullOrEmpty(bn) && seenFolders.Add(bn)) folders.Add(bn);
                    }
                }
                catch { }
            }

            List<HotkeyActionDef> builtinMods = new List<HotkeyActionDef>();
            List<HotkeyActionDef> thirdPartyMods = new List<HotkeyActionDef>();

            for (int i = 0; i < folders.Count; i++)
            {
                string folder = folders[i];
                string modDir = Path.Combine(modsDir, folder);
                if (!Directory.Exists(modDir)) continue;

                List<ConfigField> fields = ConfigSchema.Read(modDir);
                if (fields == null || fields.Count == 0) continue;

                bool isCore = ManagerState.IsCoreMod(folder);
                bool isThird = !isCore && string.Equals(ModPackage.ReadModMeta(modDir).SourceOrigin,
                    "third_party", StringComparison.OrdinalIgnoreCase);

                for (int j = 0; j < fields.Count; j++)
                {
                    ConfigField cf = fields[j];
                    if (!string.Equals(cf.Type, "hotkey", StringComparison.OrdinalIgnoreCase)) continue;
                    string actionId = (cf.Default ?? "").Trim();
                    if (actionId.Length == 0) continue;

                    if (!isCore)
                        migs.Add(new string[] { folder, cf.Key, actionId });

                    if (target == null || isCore) continue;
                    if (Find(target, actionId) != null) continue;
                    string extra = (cf.Extra ?? "").Trim();
                    if (extra.Length == 0) continue;

                    string[] ep = extra.Split(';');
                    string rawSpec = ep[0].Trim();
                    HotkeyCombo defCombo = HotkeyCombo.None;
                    if (rawSpec.Length > 0 && !HotkeyCombo.TryParse(rawSpec, out defCombo))
                        continue;

                    string dName = (ep.Length >= 2 && ep[1].Trim().Length > 0)
                        ? ep[1].Trim()
                        : (string.IsNullOrEmpty(cf.Label) ? actionId : cf.Label);
                    string dDesc = (ep.Length >= 3 && ep[2].Trim().Length > 0)
                        ? ep[2].Trim()
                        : (string.IsNullOrEmpty(cf.Label) ? dName : cf.Label);

                    HotkeyActionDef def = Make(actionId, dName, dDesc, isThird ? "third_party" : "mod",
                        folder, defCombo.Mods, defCombo.Key, false, 0, false);
                    if (isThird) thirdPartyMods.Add(def);
                    else builtinMods.Add(def);
                }
            }

            if (target != null)
            {
                if (builtinMods.Count > 0)
                {
                    int modIdx = FindInsertIndexBefore(target, new string[] { "mapmove", "third_party", "native_common", "native_battle" });
                    for (int i = 0; i < builtinMods.Count; i++)
                    {
                        if (Find(target, builtinMods[i].Id) == null)
                            target.Insert(modIdx++, builtinMods[i]);
                    }
                }
                if (thirdPartyMods.Count > 0)
                {
                    int tpIdx = FindInsertIndexBefore(target, new string[] { "native_common", "native_battle" });
                    for (int i = 0; i < thirdPartyMods.Count; i++)
                    {
                        if (Find(target, thirdPartyMods[i].Id) == null)
                            target.Insert(tpIdx++, thirdPartyMods[i]);
                    }
                }
            }

            return migs;
        }

        static int FindInsertIndexBefore(List<HotkeyActionDef> target, string[] stopCats)
        {
            for (int i = 0; i < target.Count; i++)
            {
                string c = target[i].Category;
                for (int s = 0; s < stopCats.Length; s++)
                    if (string.Equals(c, stopCats[s], StringComparison.Ordinal)) return i;
            }
            return target.Count;
        }

        public static HotkeyActionDef Find(List<HotkeyActionDef> defs, string actionId)
        {
            if (defs == null || string.IsNullOrEmpty(actionId)) return null;
            for (int i = 0; i < defs.Count; i++)
                if (string.Equals(defs[i].Id, actionId, StringComparison.OrdinalIgnoreCase))
                    return defs[i];
            return null;
        }
    }

    public static class HotkeyStore
    {
        public static string FilePath(string modsDir)
        {
            return Path.Combine(modsDir, "hotkeys.txt");
        }

        public static Dictionary<string, HotkeyCombo> LoadOrMigrate(string modsDir, List<HotkeyActionDef> defs, out List<string> notes)
        {
            Dictionary<string, string> unused;
            return LoadOrMigrate(modsDir, defs, out notes, out unused);
        }

        public static Dictionary<string, HotkeyCombo> LoadOrMigrate(string modsDir, List<HotkeyActionDef> defs,
            out List<string> notes, out Dictionary<string, string> unknownEntries)
        {
            notes = new List<string>();
            unknownEntries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string path = FilePath(modsDir);
            bool existed = File.Exists(path);
            Dictionary<string, HotkeyCombo> map = CreateDefaultMap(defs);

            if (existed)
            {
                Dictionary<string, string> kv = null;
                try
                {
                    kv = ConfigFile.Read(path);
                    foreach (KeyValuePair<string, string> pair in kv)
                    {
                        HotkeyActionDef def = HotkeyCatalog.Find(defs, pair.Key);
                        if (def == null)
                        {
                            string rawVal = (pair.Value ?? "").Trim();
                            if (pair.Key.Length > 0 && rawVal.Length > 0)
                                unknownEntries[pair.Key] = rawVal;
                            continue;
                        }
                        if (def.Locked) continue;
                        HotkeyCombo parsed;
                        if (HotkeyCombo.TryParse(pair.Value, out parsed))
                        {
                            map[def.Id] = parsed;
                        }
                        else
                        {
                            notes.Add("WARN invalid hotkey in hotkeys.txt: " + pair.Key + "=" + pair.Value + " -> keeping default " + def.DefaultCombo.ToSpec());
                        }
                    }
                }
                catch (Exception e)
                {
                    notes.Add("WARN failed reading hotkeys.txt: " + e.Message);
                }

                bool missingAny = false;
                if (kv != null)
                {
                    for (int i = 0; i < defs.Count; i++)
                    {
                        if (!defs[i].Locked && !kv.ContainsKey(defs[i].Id.ToLowerInvariant()))
                        {
                            missingAny = true;
                            break;
                        }
                    }
                }

                List<string> dupNotes;
                bool fixedAny = SanitizeDuplicates(map, defs, out dupNotes);
                if (dupNotes.Count > 0) notes.AddRange(dupNotes);
                if (missingAny) notes.Add("upgraded hotkeys.txt with new default actions");
                if (fixedAny || missingAny) Save(modsDir, defs, map, unknownEntries);
                return map;
            }

            // 首次初始化：尝试从旧各 Mod config.txt 无损迁移玩家自定义键位
            List<string> migNotes = MigrateLegacy(modsDir, defs, map);
            if (migNotes.Count > 0) notes.AddRange(migNotes);
            Save(modsDir, defs, map, unknownEntries);
            return map;
        }

        // 动态注册三方/扩展快捷键：已有存档键位优先；默认键撞车自动降级为 None，绝不抢占内置或玩家已有按键。
        public static bool RegisterDynamic(List<HotkeyActionDef> defs, Dictionary<string, HotkeyCombo> map,
            Dictionary<string, string> unknownEntries, string actionId, string name, string desc,
            string ownerMod, string defaultSpec, out string statusMsg)
        {
            if (defs == null || map == null || string.IsNullOrEmpty(actionId))
            {
                statusMsg = "WARN: empty dynamic hotkey actionId";
                return false;
            }
            string id = actionId.Trim();
            HotkeyCombo defCombo = HotkeyCombo.None;
            if (!string.IsNullOrEmpty(defaultSpec))
            {
                HotkeyCombo parsedDef;
                if (HotkeyCombo.TryParse(defaultSpec, out parsedDef)) defCombo = parsedDef;
            }

            HotkeyActionDef existing = HotkeyCatalog.Find(defs, id);
            if (existing != null)
            {
                if (!string.IsNullOrEmpty(name)) existing.Name = name;
                if (!string.IsNullOrEmpty(desc)) existing.Description = desc;
                if (!string.IsNullOrEmpty(ownerMod)) existing.OwnerMod = ownerMod;
                if (existing.IsDynamic) existing.DefaultCombo = defCombo;
                HotkeyCombo cur;
                statusMsg = "OK: 已更新快捷键定义 " + id + "=" + (map.TryGetValue(id, out cur) ? cur.ToDisplay() : defCombo.ToDisplay());
                return false;
            }

            HotkeyActionDef d = new HotkeyActionDef();
            d.Id = id;
            d.Name = string.IsNullOrEmpty(name) ? id : name;
            d.Description = desc ?? "";
            d.Category = "third_party";
            d.OwnerMod = string.IsNullOrEmpty(ownerMod) ? "ThirdParty" : ownerMod;
            d.DefaultCombo = defCombo;
            d.Locked = false;
            d.IsDynamic = true;
            d.NativeKeyCode = 0;
            d.NativeUsesHold = false;
            defs.Add(d);

            HotkeyCombo cand = defCombo;
            bool fromSaved = false;
            string savedRaw;
            if (unknownEntries != null && unknownEntries.TryGetValue(id, out savedRaw))
            {
                unknownEntries.Remove(id);
                HotkeyCombo savedCombo;
                if (HotkeyCombo.TryParse(savedRaw, out savedCombo))
                {
                    cand = savedCombo;
                    fromSaved = true;
                }
            }

            if (!cand.IsNone)
            {
                HotkeyActionDef conflict = null;
                for (int i = 0; i < defs.Count - 1; i++)
                {
                    HotkeyActionDef other = defs[i];
                    HotkeyCombo oc;
                    if (other.Locked)
                    {
                        if (other.DefaultCombo == cand) { conflict = other; break; }
                    }
                    else if (map.TryGetValue(other.Id, out oc) && !oc.IsNone && oc == cand)
                    {
                        conflict = other;
                        break;
                    }
                }
                if (conflict != null)
                {
                    map[id] = HotkeyCombo.None;
                    statusMsg = "WARN: 快捷键 " + id + " " + (fromSaved ? "原配置 " : "默认键 ") +
                                cand.ToDisplay() + " 与「" + conflict.Name + "」冲突，已降级为未绑定";
                    return true;
                }
            }

            map[id] = cand;
            statusMsg = "OK: 注册动态快捷键 " + id + "=" + cand.ToDisplay();
            return true;
        }

        public static bool UnregisterDynamic(List<HotkeyActionDef> defs, Dictionary<string, HotkeyCombo> map, string actionId)
        {
            if (defs == null || map == null || string.IsNullOrEmpty(actionId)) return false;
            bool removed = false;
            for (int i = defs.Count - 1; i >= 0; i--)
            {
                if (defs[i].IsDynamic && string.Equals(defs[i].Id, actionId, StringComparison.OrdinalIgnoreCase))
                {
                    defs.RemoveAt(i);
                    removed = true;
                }
            }
            if (removed) map.Remove(actionId);
            return removed;
        }

        public static Dictionary<string, HotkeyCombo> CreateDefaultMap(List<HotkeyActionDef> defs)
        {
            Dictionary<string, HotkeyCombo> map = new Dictionary<string, HotkeyCombo>(StringComparer.OrdinalIgnoreCase);
            if (defs == null) return map;
            for (int i = 0; i < defs.Count; i++)
                map[defs[i].Id] = defs[i].DefaultCombo;
            return map;
        }

        static List<string> MigrateLegacy(string modsDir, List<HotkeyActionDef> defs, Dictionary<string, HotkeyCombo> map)
        {
            List<string> notes = new List<string>();
            if (string.IsNullOrEmpty(modsDir)) return notes;

            List<string[]> sources = HotkeyCatalog.DiscoverModHotkeys(modsDir, null);

            for (int i = 0; i < sources.Count; i++)
            {
                string folder = sources[i][0];
                string cfgKey = sources[i][1];
                string actionId = sources[i][2];
                HotkeyActionDef def = HotkeyCatalog.Find(defs, actionId);
                if (def == null) continue;

                try
                {
                    string cfgPath = Path.Combine(Path.Combine(modsDir, folder), "config.txt");
                    if (!File.Exists(cfgPath)) continue;
                    Dictionary<string, string> kv = ConfigFile.Read(cfgPath);
                    string raw;
                    if (!kv.TryGetValue(cfgKey, out raw)) continue;
                    HotkeyCombo c;
                    if (!HotkeyCombo.TryParse(raw, out c)) continue;
                    if (c == def.DefaultCombo) continue;
                    HotkeySwapResult res = ApplySet(map, defs, actionId, c);
                    if (res.Success && res.Changed)
                        notes.Add("migrated " + folder + "." + cfgKey + " -> " + actionId + "=" + c.ToSpec() +
                                  (res.SwappedWithId.Length > 0 ? (" (swapped with " + res.SwappedWithId + ")") : ""));
                }
                catch { }
            }
            return notes;
        }

        public static bool SanitizeDuplicates(Dictionary<string, HotkeyCombo> map, List<HotkeyActionDef> defs, out List<string> warnings)
        {
            warnings = new List<string>();
            bool changed = false;

            // 先锁定全部锁定项（如 Esc），防止任何手改误占用锁定键
            Dictionary<HotkeyCombo, string> used = new Dictionary<HotkeyCombo, string>();
            for (int i = 0; i < defs.Count; i++)
            {
                if (!defs[i].Locked) continue;
                map[defs[i].Id] = defs[i].DefaultCombo;
                if (!defs[i].DefaultCombo.IsNone) used[defs[i].DefaultCombo] = defs[i].Id;
            }

            // 第一遍登记非锁定项首次出现的绑定；发现撞车标记为待修复
            List<HotkeyActionDef> conflicts = new List<HotkeyActionDef>();
            for (int i = 0; i < defs.Count; i++)
            {
                HotkeyActionDef d = defs[i];
                if (d.Locked) continue;
                HotkeyCombo cur;
                if (!map.TryGetValue(d.Id, out cur))
                {
                    cur = d.DefaultCombo;
                    map[d.Id] = cur;
                }
                if (cur.IsNone) continue;
                string holder;
                if (used.TryGetValue(cur, out holder))
                {
                    conflicts.Add(d);
                }
                else
                {
                    used[cur] = d.Id;
                }
            }

            for (int i = 0; i < conflicts.Count; i++)
            {
                HotkeyActionDef d = conflicts[i];
                HotkeyCombo bad = map[d.Id];
                if (!d.DefaultCombo.IsNone && !used.ContainsKey(d.DefaultCombo))
                {
                    map[d.Id] = d.DefaultCombo;
                    used[d.DefaultCombo] = d.Id;
                    warnings.Add("WARN duplicate hotkey " + d.Id + "=" + bad.ToSpec() + " -> restored default " + d.DefaultCombo.ToSpec());
                }
                else
                {
                    map[d.Id] = HotkeyCombo.None;
                    warnings.Add("WARN duplicate hotkey " + d.Id + "=" + bad.ToSpec() + " -> unbound (None)");
                }
                changed = true;
            }
            return changed;
        }

        public static void Save(string modsDir, List<HotkeyActionDef> defs, Dictionary<string, HotkeyCombo> map)
        {
            Save(modsDir, defs, map, null);
        }

        public static void Save(string modsDir, List<HotkeyActionDef> defs, Dictionary<string, HotkeyCombo> map,
            Dictionary<string, string> unknownEntries)
        {
            if (string.IsNullOrEmpty(modsDir)) return;
            Directory.CreateDirectory(modsDir);
            string path = FilePath(modsDir);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# 《侠客风云传》全局快捷键配置（由核心 Mod HotkeyManager 统一维护）");
            sb.AppendLine("# 格式：<action_id>=<快捷键>，示例：F9 / Alt+F1 / Ctrl+Shift+M / None（未绑定）");
            sb.AppendLine("# 规则：全表非空键位全局严格唯一，撞键自动互换；Esc 为系统锁定保留键不可绑定。");
            sb.AppendLine();

            string lastCat = null;
            for (int i = 0; i < defs.Count; i++)
            {
                HotkeyActionDef d = defs[i];
                if (d.Locked) continue;
                if (!string.Equals(lastCat, d.Category, StringComparison.Ordinal))
                {
                    lastCat = d.Category;
                    sb.AppendLine("# ---- " + CategoryHeader(lastCat) + " ----");
                }
                HotkeyCombo c;
                if (!map.TryGetValue(d.Id, out c)) c = d.DefaultCombo;
                sb.AppendLine(d.Id + "=" + c.ToSpec());
            }

            if (unknownEntries != null && unknownEntries.Count > 0)
            {
                List<string> keys = new List<string>(unknownEntries.Keys);
                keys.Sort(StringComparer.OrdinalIgnoreCase);
                sb.AppendLine("# ---- 待加载三方 Mod 快捷键保留 ----");
                for (int i = 0; i < keys.Count; i++)
                {
                    string k = keys[i];
                    if (HotkeyCatalog.Find(defs, k) != null) continue;
                    sb.AppendLine(k + "=" + unknownEntries[k]);
                }
            }

            string tmp = path + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        static string CategoryHeader(string cat)
        {
            switch (cat)
            {
                case "core": return "核心框架";
                case "mod": return "玩法与界面 Mod";
                case "mapmove": return "大地图八向移动";
                case "third_party": return "三方 Mod 快捷键";
                case "native_common": return "游戏原生 · 常规与探索";
                case "native_battle": return "游戏原生 · 战斗";
                default: return cat;
            }
        }

        public static HotkeySwapResult ApplySet(Dictionary<string, HotkeyCombo> map, List<HotkeyActionDef> defs,
            string actionId, HotkeyCombo newCombo)
        {
            HotkeySwapResult res = new HotkeySwapResult();
            HotkeyActionDef target = HotkeyCatalog.Find(defs, actionId);
            if (target == null)
            {
                res.Success = false;
                res.Message = "未知快捷键动作：" + actionId;
                return res;
            }
            if (target.Locked)
            {
                res.Success = false;
                res.Message = "「" + target.Name + "」为系统锁定快捷键，不可修改";
                return res;
            }
            if (!newCombo.IsNone && !HotkeyCombo.IsAllowedPrimaryKey(newCombo.Key))
            {
                res.Success = false;
                res.Message = (newCombo.Key == 27)
                    ? "Esc 为系统锁定保留键，不可占用或互换"
                    : ("不支持绑定的按键：" + newCombo.ToDisplay());
                return res;
            }

            // 再次防锁定项碰撞（如 Esc）
            for (int i = 0; i < defs.Count; i++)
            {
                if (defs[i].Locked && !newCombo.IsNone && defs[i].DefaultCombo == newCombo)
                {
                    res.Success = false;
                    res.Message = newCombo.ToDisplay() + " 为系统锁定保留键，不可占用或互换";
                    return res;
                }
            }

            HotkeyCombo oldCombo;
            if (!map.TryGetValue(target.Id, out oldCombo)) oldCombo = target.DefaultCombo;
            res.ActionId = target.Id;
            res.NewCombo = newCombo;

            if (oldCombo == newCombo)
            {
                res.Success = true;
                res.Changed = false;
                res.Message = "「" + target.Name + "」保持为 " + newCombo.ToDisplay();
                return res;
            }

            if (newCombo.IsNone)
            {
                map[target.Id] = HotkeyCombo.None;
                res.Success = true;
                res.Changed = true;
                res.Message = "已解绑「" + target.Name + "」（原键 " + oldCombo.ToDisplay() + " 已释放）";
                return res;
            }

            // 检查是否已有其他动作占用 newCombo -> 严格全局唯一，执行原子互换！
            HotkeyActionDef holder = null;
            for (int i = 0; i < defs.Count; i++)
            {
                HotkeyActionDef other = defs[i];
                if (string.Equals(other.Id, target.Id, StringComparison.OrdinalIgnoreCase)) continue;
                HotkeyCombo oc;
                if (map.TryGetValue(other.Id, out oc) && !oc.IsNone && oc == newCombo)
                {
                    holder = other;
                    break;
                }
            }

            if (holder != null)
            {
                if (holder.Locked)
                {
                    res.Success = false;
                    res.Message = newCombo.ToDisplay() + " 为系统锁定键，不可互换";
                    return res;
                }
                map[target.Id] = newCombo;
                map[holder.Id] = oldCombo;
                res.Success = true;
                res.Changed = true;
                res.SwappedWithId = holder.Id;
                res.SwappedToCombo = oldCombo;
                res.Message = "已互换：「" + target.Name + "」→ " + newCombo.ToDisplay() +
                              "  ↔  「" + holder.Name + "」→ " + oldCombo.ToDisplay();
                return res;
            }

            map[target.Id] = newCombo;
            res.Success = true;
            res.Changed = true;
            res.Message = "已将「" + target.Name + "」设为 " + newCombo.ToDisplay();
            return res;
        }

        public static HotkeySwapResult ApplyResetOne(Dictionary<string, HotkeyCombo> map, List<HotkeyActionDef> defs, string actionId)
        {
            HotkeyActionDef target = HotkeyCatalog.Find(defs, actionId);
            if (target == null)
            {
                HotkeySwapResult fail = new HotkeySwapResult();
                fail.Success = false;
                fail.Message = "未知快捷键动作：" + actionId;
                return fail;
            }
            return ApplySet(map, defs, target.Id, target.DefaultCombo);
        }

        public static int ApplyResetAll(Dictionary<string, HotkeyCombo> map, List<HotkeyActionDef> defs)
        {
            int changed = 0;
            for (int i = 0; i < defs.Count; i++)
            {
                HotkeyActionDef d = defs[i];
                HotkeyCombo cur;
                if (!map.TryGetValue(d.Id, out cur) || cur != d.DefaultCombo)
                {
                    map[d.Id] = d.DefaultCombo;
                    changed++;
                }
            }
            return changed;
        }

        public static string NormalizeMapMoveStyle(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            if (s == "方向键" || s == "arrows" || s == "arrow" || s == "dir") return "方向键";
            if (s == "关闭" || s == "off" || s == "none" || s == "disable" || s == "disabled" || s == "0") return "关闭";
            return "WASD";
        }

        public static string ApplyMapMovePreset(Dictionary<string, HotkeyCombo> map, List<HotkeyActionDef> defs,
            string rawStyle, out int changedCount, out List<string> swapNotes)
        {
            string style = NormalizeMapMoveStyle(rawStyle);
            changedCount = 0;
            swapNotes = new List<string>();
            if (map == null || defs == null) return style;

            string[] ids = new string[] { "mapmove.up", "mapmove.down", "mapmove.left", "mapmove.right" };
            int[] targetKeys;
            if (style == "WASD")
                targetKeys = new int[] { 119 /*W*/, 115 /*S*/, 97 /*A*/, 100 /*D*/ };
            else if (style == "方向键")
                targetKeys = new int[] { 273 /*Up*/, 274 /*Down*/, 276 /*Left*/, 275 /*Right*/ };
            else
                targetKeys = new int[] { 0, 0, 0, 0 };

            for (int i = 0; i < ids.Length; i++)
            {
                HotkeyCombo next = targetKeys[i] == 0 ? HotkeyCombo.None : new HotkeyCombo(HotkeyMods.None, targetKeys[i]);
                HotkeySwapResult r = ApplySet(map, defs, ids[i], next);
                if (r.Success && r.Changed)
                {
                    changedCount++;
                    if (!string.IsNullOrEmpty(r.SwappedWithId)) swapNotes.Add(r.Message);
                }
            }
            return style;
        }
    }
}
