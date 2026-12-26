// Config.cs - TownMiniGame 配置加载与热重载（与 F9 Mod 管理器实时同步）。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using WuxiaMod;

namespace TownMiniGame
{
    public static class Config
    {
        public static bool Enabled = true;
        public static bool EnableBlacksmith = true;
        public static int BlacksmithTimeMinutes = 15;
        public static int BlacksmithCostMoney = 1000;
        public static bool EnableAlchemy = true;
        public static int AlchemyTimeMinutes = 20;
        public static int AlchemyCostMoney = 500;

        public static bool OverrideMapGameTime = false;
        public static int MiningTimeMinutes = 18;
        public static int HerbsTimeMinutes = 30;
        public static int HuntTimeMinutes = 18;
        public static int FishTimeMinutes = 12;

        public static bool Verbose = true;
        public static int Version = 1;

        public static string Path
        {
            get { return System.IO.Path.Combine(Mod.Root, "config.txt"); }
        }

        public static int GetCraftTimeMinutes(CraftKind kind)
        {
            if (kind == CraftKind.Blacksmith) return BlacksmithTimeMinutes;
            if (kind == CraftKind.Alchemy) return AlchemyTimeMinutes;
            return 0;
        }

        public static int GetCraftCostMoney(CraftKind kind)
        {
            if (kind == CraftKind.Blacksmith) return BlacksmithCostMoney;
            if (kind == CraftKind.Alchemy) return AlchemyCostMoney;
            return 0;
        }

        public static void Load()
        {
            try
            {
                if (!File.Exists(Path)) SaveDefault();
                Dictionary<string, string> kv = ConfigFile.Read(Path);
                Enabled = ConfigFile.Bool(kv, "enabled", true);
                EnableBlacksmith = ConfigFile.Bool(kv, "enable_blacksmith", true);
                BlacksmithTimeMinutes = Clamp(ConfigFile.Int(kv, "blacksmith_time_minutes", 15), 0, 120);
                BlacksmithCostMoney = Clamp(ConfigFile.Int(kv, "blacksmith_cost_money", 1000), 0, 10000);
                EnableAlchemy = ConfigFile.Bool(kv, "enable_alchemy", true);
                AlchemyTimeMinutes = Clamp(ConfigFile.Int(kv, "alchemy_time_minutes", 20), 0, 120);
                AlchemyCostMoney = Clamp(ConfigFile.Int(kv, "alchemy_cost_money", 500), 0, 10000);

                OverrideMapGameTime = ConfigFile.Bool(kv, "override_map_game_time", false);
                MiningTimeMinutes = Clamp(ConfigFile.Int(kv, "mining_time_minutes", 18), 0, 120);
                HerbsTimeMinutes = Clamp(ConfigFile.Int(kv, "herbs_time_minutes", 30), 0, 120);
                HuntTimeMinutes = Clamp(ConfigFile.Int(kv, "hunt_time_minutes", 18), 0, 120);
                FishTimeMinutes = Clamp(ConfigFile.Int(kv, "fish_time_minutes", 12), 0, 120);

                Verbose = ConfigFile.Bool(kv, "log", true);
                Version++;

                CraftTalkInjector.OnConfigChanged();
                MapSmallGameTimeTuner.OnConfigChanged();
                Log.Line("config: " + Summary());
            }
            catch (Exception e)
            {
                Log.Line("config load failed: " + e.GetType().Name + " " + e.Message);
            }
        }

        static int Clamp(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        public static void SetKey(string key, string value)
        {
            Dictionary<string, string> upd = new Dictionary<string, string>();
            upd[key.ToLowerInvariant()] = value;
            ConfigFile.Update(Path, upd);
            Load();
        }

        public static bool RemoveKey(string key)
        {
            bool removed = ConfigFile.Remove(Path, key);
            Load();
            return removed;
        }

        public static string Summary()
        {
            return "enabled=" + (Enabled ? "1" : "0") +
                   " bs=" + (EnableBlacksmith ? "1" : "0") + "(" + BlacksmithCostMoney + "$/" + BlacksmithTimeMinutes + "m)" +
                   " al=" + (EnableAlchemy ? "1" : "0") + "(" + AlchemyCostMoney + "$/" + AlchemyTimeMinutes + "m)" +
                   " mapTime=" + (OverrideMapGameTime ? "1" : "0") +
                   "(" + MiningTimeMinutes + "/" + HerbsTimeMinutes + "/" + HuntTimeMinutes + "/" + FishTimeMinutes + "m)" +
                   " log=" + (Verbose ? "1" : "0");
        }

        static void SaveDefault()
        {
            try
            {
                File.WriteAllText(Path,
                    "# TownMiniGame 城镇小游戏配置（F9 管理器实时可调）\r\n" +
                    "enabled=1\r\n" +
                    "enable_blacksmith=1\r\n" +
                    "blacksmith_time_minutes=15\r\n" +
                    "blacksmith_cost_money=1000\r\n" +
                    "enable_alchemy=1\r\n" +
                    "alchemy_time_minutes=20\r\n" +
                    "alchemy_cost_money=500\r\n" +
                    "override_map_game_time=0\r\n" +
                    "mining_time_minutes=18\r\n" +
                    "herbs_time_minutes=30\r\n" +
                    "hunt_time_minutes=18\r\n" +
                    "fish_time_minutes=12\r\n" +
                    "log=1\r\n",
                    new UTF8Encoding(false));
            }
            catch { }
        }
    }
}
