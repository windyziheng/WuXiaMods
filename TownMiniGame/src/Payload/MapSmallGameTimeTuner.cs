// MapSmallGameTimeTuner.cs - 大地图模式已有小游戏（挖矿/采药/打猎/钓鱼）耗时调节与无损还原。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace TownMiniGame
{
    public static class MapSmallGameTimeTuner
    {
        const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        static bool resolved, resolveOk;
        static Type tSmallGame;
        static FieldInfo fGameName, fAddTime;

        static readonly Dictionary<int, float> origAddTime = new Dictionary<int, float>();
        static readonly Dictionary<int, MonoBehaviour> trackedSpots = new Dictionary<int, MonoBehaviour>();
        static readonly Dictionary<int, float> lastApplied = new Dictionary<int, float>();

        static bool needSync;
        static float nextPeriodicScan;

        public static bool HasActiveOverrides
        {
            get { return lastApplied.Count > 0; }
        }

        public static bool EnsureResolved()
        {
            if (resolved) return resolveOk;
            resolved = true;
            try
            {
                tSmallGame = Util.Find("Heluo.Wulin.UI.SmallGame") ?? Util.Find("SmallGame");
                if (tSmallGame != null)
                {
                    fGameName = Util.FindField(tSmallGame, "m_strGameName");
                    fAddTime = Util.FindField(tSmallGame, "m_fAddTime");
                }
                resolveOk = tSmallGame != null && fGameName != null && fAddTime != null;
            }
            catch (Exception e)
            {
                Errors.Record("townminigame.timeResolve", e);
                resolveOk = false;
            }
            return resolveOk;
        }

        public static void OnSceneChanged()
        {
            origAddTime.Clear();
            trackedSpots.Clear();
            lastApplied.Clear();
            needSync = TownMiniGameDriver.IsGateEnabled && Config.OverrideMapGameTime;
            nextPeriodicScan = Time.realtimeSinceStartup + 0.8f;
        }

        public static void OnConfigChanged()
        {
            needSync = true;
        }

        public static void Teardown()
        {
            RestoreAll();
            needSync = false;
        }

        public static void Tick()
        {
            if (!EnsureResolved()) return;

            bool want = TownMiniGameDriver.IsGateEnabled && Config.OverrideMapGameTime;
            if (!want)
            {
                if (lastApplied.Count > 0 || needSync)
                {
                    RestoreAll();
                    needSync = false;
                }
                return;
            }

            float now = Time.realtimeSinceStartup;
            if (!needSync && now < nextPeriodicScan) return;

            needSync = false;
            nextPeriodicScan = now + 2.0f;
            ApplyAll();
        }

        static int TargetMinutesForGame(string gameName)
        {
            if (string.IsNullOrEmpty(gameName)) return -1;
            if (string.Equals(gameName, "Mining", StringComparison.OrdinalIgnoreCase)) return Config.MiningTimeMinutes;
            if (string.Equals(gameName, "Herbs", StringComparison.OrdinalIgnoreCase)) return Config.HerbsTimeMinutes;
            if (string.Equals(gameName, "Hunt", StringComparison.OrdinalIgnoreCase)) return Config.HuntTimeMinutes;
            if (string.Equals(gameName, "Fish", StringComparison.OrdinalIgnoreCase)) return Config.FishTimeMinutes;
            return -1;
        }

        static void ApplyAll()
        {
            if (!EnsureResolved()) return;
            try
            {
                UnityEngine.Object[] objs = UnityEngine.Object.FindObjectsOfType(tSmallGame);
                if (objs == null || objs.Length == 0) return;

                for (int i = 0; i < objs.Length; i++)
                {
                    MonoBehaviour mb = objs[i] as MonoBehaviour;
                    if (mb == null) continue;
                    int id = mb.GetInstanceID();

                    string gName = fGameName.GetValue(mb) as string;
                    int mins = TargetMinutesForGame(gName);
                    if (mins < 0) continue;

                    if (!origAddTime.ContainsKey(id))
                    {
                        float orig = Convert.ToSingle(fAddTime.GetValue(mb));
                        origAddTime[id] = orig;
                        trackedSpots[id] = mb;
                    }

                    float targetHours = mins / 60f;
                    float cur = Convert.ToSingle(fAddTime.GetValue(mb));
                    if (Mathf.Abs(cur - targetHours) > 0.0001f)
                    {
                        fAddTime.SetValue(mb, targetHours);
                        if (Config.Verbose)
                        {
                            Log.Line("mapSmallGame time set: " + mb.gameObject.name + "(" + gName + ") " +
                                     (origAddTime[id] * 60f).ToString("0.#", CultureInfo.InvariantCulture) + "m -> " +
                                     mins + "m (" + targetHours.ToString("0.###", CultureInfo.InvariantCulture) + "h)");
                        }
                    }
                    lastApplied[id] = targetHours;
                }
            }
            catch (Exception e)
            {
                Errors.Record("townminigame.timeApply", e);
            }
        }

        public static void RestoreAll()
        {
            if (!EnsureResolved() || origAddTime.Count == 0)
            {
                lastApplied.Clear();
                return;
            }
            foreach (KeyValuePair<int, float> kv in origAddTime)
            {
                MonoBehaviour mb;
                if (!trackedSpots.TryGetValue(kv.Key, out mb) || mb == null) continue;
                try
                {
                    fAddTime.SetValue(mb, kv.Value);
                }
                catch { }
            }
            lastApplied.Clear();
        }

        public static string DescribeSpots()
        {
            if (!EnsureResolved()) return "SmallGame reflection incomplete";
            StringBuilder sb = new StringBuilder();
            UnityEngine.Object[] objs = null;
            try { objs = UnityEngine.Object.FindObjectsOfType(tSmallGame); } catch { }
            int n = objs != null ? objs.Length : 0;
            sb.AppendLine("SmallGame spots in scene (" + n + "), override=" + Config.OverrideMapGameTime + ":");
            for (int i = 0; i < n; i++)
            {
                MonoBehaviour mb = objs[i] as MonoBehaviour;
                if (mb == null) continue;
                int id = mb.GetInstanceID();
                string gName = fGameName.GetValue(mb) as string;
                float cur = Convert.ToSingle(fAddTime.GetValue(mb));
                string origStr = origAddTime.ContainsKey(id)
                    ? (origAddTime[id] * 60f).ToString("0.#", CultureInfo.InvariantCulture) + "m"
                    : "vanilla";
                sb.AppendLine("  " + mb.gameObject.name + " [" + (gName ?? "?") + "] m_fAddTime=" +
                              cur.ToString("0.###", CultureInfo.InvariantCulture) + "h (" +
                              (cur * 60f).ToString("0.#", CultureInfo.InvariantCulture) + "m, orig=" + origStr + ")");
            }
            return sb.ToString().TrimEnd();
        }
    }
}
