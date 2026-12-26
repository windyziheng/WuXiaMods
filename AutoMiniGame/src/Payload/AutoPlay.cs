// AutoPlay.cs - decides when the mini-game drivers should take over.
//
// Config file Mod\config.txt (all keys optional):
//     enabled=1        master switch
//     mining=1         auto play 挖矿
//     herbs=1          auto play 采药
//     autoclose=1      close the result panel when a game ends
//     log=1            verbose log lines
//
// With the master switch on, a driver arms itself as soon as its mini-game UI
// layer becomes active, so the player never has to press anything.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace Payload
{
    public static class AutoPlay
    {
        public static bool Master = true;
        public static bool Mining = true;
        public static bool Herbs = true;
        public static bool Hunt = true;
        public static bool Fish = true;
        public static bool Treasure = true;
        public static bool Alchemy = true;
        public static bool Cooking = true;
        public static bool Flower = true;
        public static bool Acupuncture = true;   // visual-only correct-point color hint (针灸)
        public static bool Puzzle = true;        // auto-clear 忘忧谷-丹青 jigsaw puzzle (拼图)
        public static bool Verbose = true;

        static float nextCheck;
        static bool miningArmed, herbsArmed, huntArmed, fishArmed, treasureArmed, alchemyArmed, cookingArmed, flowerArmed, acupunctureArmed, puzzleArmed;

        public static void LoadConfig()
        {
            try
            {
                string path = Path.Combine(Mod.Root, "config.txt");
                if (!File.Exists(path)) { SaveDefault(path); return; }
                Dictionary<string, string> kv = ConfigFile.Read(path);
                Master   = ConfigFile.Bool(kv, "enabled", Master);
                Mining   = ConfigFile.Bool(kv, "mining", Mining);
                Herbs    = ConfigFile.Bool(kv, "herbs", Herbs);
                Hunt     = ConfigFile.Bool(kv, "hunt", Hunt);
                Fish     = ConfigFile.Bool(kv, "fish", Fish);
                Treasure = ConfigFile.Bool(kv, "treasure", Treasure);
                Alchemy  = ConfigFile.Bool(kv, "alchemy", Alchemy);
                Cooking  = ConfigFile.Bool(kv, "cooking", Cooking);
                Flower   = ConfigFile.Bool(kv, "flower", Flower);
                Acupuncture = ConfigFile.Bool(kv, "acupuncture", Acupuncture);
                Puzzle   = ConfigFile.Bool(kv, "puzzle", Puzzle);
                string acupColor;
                if (kv.TryGetValue("acupuncture_color", out acupColor))
                {
                    string c = acupColor.Trim().TrimStart('#');
                    if (c.Length == 6) AcupunctureHint.ColorHex = c.ToUpperInvariant();
                }
                Verbose  = ConfigFile.Bool(kv, "log", Verbose);
                AcupunctureHint.Verbose = Verbose;
                AutoPuzzle.Verbose = Verbose;
                AutoHunt.DebugAutoStart = ConfigFile.Bool(kv, "debug_hunt_autostart", AutoHunt.DebugAutoStart);
                int n = ConfigFile.Int(kv, "fish_amount", AutoFish.AmountPerRound);
                if (n > 0) AutoFish.AmountPerRound = n;
                AutoHunt.PointCap = ConfigFile.Int(kv, "hunt_point_cap", AutoHunt.PointCap);
                bool close = ConfigFile.Bool(kv, "autoclose", AutoMining.AutoClose);
                AutoMining.AutoClose = close;
                AutoHerbs.AutoClose = close;
                AutoHunt.AutoClose = close;
                AutoFish.AutoClose = close;
                AutoTreasure.AutoClose = close;
                AutoAlchemy.AutoClose = close;
                AutoPuzzle.AutoClose = close;
                // 加速配置使用固定默认值（关闭 / 原版），确保 F9 管理器点“重置”删键时精确恢复原版
                SpeedControl.MiningSpeedEnabled = ConfigFile.Bool(kv, "mining_speed_enabled", false);
                string mDur;
                SpeedControl.MiningTargetSeconds = kv.TryGetValue("mining_duration", out mDur)
                    ? SpeedControl.ParseDuration(mDur) : 0;
                SpeedControl.HuntSpeedEnabled = ConfigFile.Bool(kv, "hunt_speed_enabled", false);
                string hDur;
                SpeedControl.HuntTargetSeconds = kv.TryGetValue("hunt_duration", out hDur)
                    ? SpeedControl.ParseDuration(hDur) : 0;
                SpeedControl.HerbsSpeedEnabled = ConfigFile.Bool(kv, "herbs_speed_enabled", false);
                string bDur;
                SpeedControl.HerbsTargetSeconds = kv.TryGetValue("herbs_duration", out bDur)
                    ? SpeedControl.ParseHerbsDuration(bDur) : 0;
                SpeedControl.OnConfigChanged();
                Log.Line("config: master=" + Master + " mining=" + Mining + " herbs=" + Herbs +
                         " hunt=" + Hunt + " fish=" + Fish + " treasure=" + Treasure +
                         " alchemy=" + Alchemy + " cooking=" + Cooking + " flower=" + Flower +
                         " acupuncture=" + Acupuncture + " puzzle=" + Puzzle +
                         " speed=(mining:" + SpeedControl.MiningSpeedEnabled + "/" + SpeedControl.FormatDuration(SpeedControl.MiningTargetSeconds) +
                         ", hunt:" + SpeedControl.HuntSpeedEnabled + "/" + SpeedControl.FormatDuration(SpeedControl.HuntTargetSeconds) +
                         ", herbs:" + SpeedControl.HerbsSpeedEnabled + "/" + SpeedControl.FormatDuration(SpeedControl.HerbsTargetSeconds) + ")" +
                         " verbose=" + Verbose + " fishAmount=" + AutoFish.AmountPerRound + " huntCap=" + AutoHunt.PointCap);
            }
            catch (Exception e)
            {
                Log.Line("config load failed: " + e.GetType().Name + " " + e.Message);
            }
        }

        static void SaveDefault(string path)
        {
            try
            {
                File.WriteAllText(path,
                    "# Tale of Wuxia auto mini-game mod\r\n" +
                    "# 1 = on, 0 = off\r\n" +
                    "enabled=1\r\n" +
                    "mining=1\r\n" +
                    "herbs=1\r\n" +
                    "autoclose=1\r\n" +
                    "log=1\r\n",
                    Encoding.UTF8);
            }
            catch { }
        }

        // called every frame from the shared Runner (WuxiaMod.Runner)
        public static void Tick()
        {
            if (!Master) return;

            if (Time.realtimeSinceStartup >= nextCheck)
            {
                nextCheck = Time.realtimeSinceStartup + 0.5f;
                try { Detect(); }
                catch (Exception e) { Errors.Record("detect", e); if (Verbose) Log.Line("detect " + e.GetType().Name + ": " + e.Message); }
            }

            if (Mining && AutoMining.Enabled) AutoMining.Tick();
            if (Herbs && AutoHerbs.Enabled) AutoHerbs.Tick();
            if (Hunt && AutoHunt.Enabled) AutoHunt.Tick();
            if (Fish && AutoFish.Enabled) AutoFish.Tick();
            if (Treasure && AutoTreasure.Enabled) AutoTreasure.Tick();
            if (Alchemy && AutoAlchemy.Enabled) AutoAlchemy.Tick();
            if (Cooking && AutoCooking.Enabled) AutoCooking.Tick();
            if (Flower && AutoFlower.Enabled) AutoFlower.Tick();
            // visual-only: recolor the correct acupuncture point; never clicks/plays
            if (Acupuncture && AcupunctureHint.Enabled) AcupunctureHint.Tick();
            if (Puzzle && AutoPuzzle.Enabled) AutoPuzzle.Tick();
        }

        // arm a driver when its layer shows up, disarm when it is gone
        static void Detect()
        {
            if (!miningArmed && !herbsArmed && !huntArmed && !fishArmed &&
                !treasureArmed && !alchemyArmed && !cookingArmed && !flowerArmed &&
                !acupunctureArmed && !puzzleArmed && !SpeedControl.IsSmallGameOrCFormContext())
                return;

            if (Mining)
            {
                bool present = Util.GetLayer(Util.Find("Heluo.Wulin.UI.UIMining")) != null;
                if (present && !miningArmed)
                {
                    miningArmed = true;
                    AutoMining.Enabled = true;
                    if (Verbose) Log.Line("auto mining armed");
                }
                else if (!present && miningArmed)
                {
                    miningArmed = false;
                    AutoMining.Enabled = false;
                }
            }

            if (Herbs)
            {
                bool present = Util.GetLayer(Util.Find("Heluo.Wulin.UI.UIHerbs")) != null;
                if (present && !herbsArmed)
                {
                    herbsArmed = true;
                    AutoHerbs.Enabled = true;
                    if (Verbose) Log.Line("auto herbs armed");
                }
                else if (!present && herbsArmed)
                {
                    herbsArmed = false;
                    AutoHerbs.Enabled = false;
                }
            }

            Watch("Heluo.Wulin.UI.UIHunt", ref huntArmed, Hunt, ref AutoHunt.Enabled, "auto hunt armed");
            Watch("Heluo.Wulin.UI.UIFish", ref fishArmed, Fish, ref AutoFish.Enabled, "auto fish armed");
            Watch("Heluo.Wulin.UI.UITreasureBox", ref treasureArmed, Treasure, ref AutoTreasure.Enabled, "auto treasure armed");
            WatchPresent(AutoAlchemy.FindAnyLayer() != null, ref alchemyArmed, Alchemy, ref AutoAlchemy.Enabled, "auto alchemy/blacksmith armed");
            Watch("Heluo.Wulin.UI.UICooking", ref cookingArmed, Cooking, ref AutoCooking.Enabled, "auto cooking armed");
            Watch("Heluo.Wulin.UI.UIFlower", ref flowerArmed, Flower, ref AutoFlower.Enabled, "auto flower armed");
            // acupuncture is a sub-game of UIDevelop; the hint driver itself waits for the
            // acupuncture board (m_GameAcupuncture active + m_bInGame) before recoloring.
            Watch("Heluo.Wulin.UI.UIDevelop", ref acupunctureArmed, Acupuncture, ref AcupunctureHint.Enabled, "acupuncture hint armed");
            Watch("Heluo.Wulin.UI.UIPuzzleGame", ref puzzleArmed, Puzzle, ref AutoPuzzle.Enabled, "auto puzzle armed");
        }

        static void Watch(string typeName, ref bool armed, bool wanted, ref bool enabled, string armedLog)
        {
            if (!wanted) return;
            bool present = Util.GetLayer(Util.Find(typeName)) != null;
            WatchPresent(present, ref armed, wanted, ref enabled, armedLog);
        }

        static void WatchPresent(bool present, ref bool armed, bool wanted, ref bool enabled, string armedLog)
        {
            if (!wanted) return;
            if (present && !armed)
            {
                armed = true;
                enabled = true;
                if (Verbose) Log.Line(armedLog);
            }
            else if (!present && armed)
            {
                armed = false;
                enabled = false;
            }
        }
    }
}




