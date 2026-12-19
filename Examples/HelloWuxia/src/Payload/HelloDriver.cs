using System;
using System.IO;
using UnityEngine;
using WuxiaMod;

namespace HelloWuxia
{
    public sealed class HelloDriver : MonoBehaviour
    {
        static HelloDriver instance;
        static string modsDir;
        bool lastAllowed = true;
        int lastGateFrame = -999;
        static int triggerCount;

        public static void Ensure()
        {
            if (instance != null) return;
            modsDir = Directory.GetParent(Mod.Root).FullName;
            GameObject go = new GameObject("HelloWuxiaDriver");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<HelloDriver>();
        }

        bool IsAllowed()
        {
            if (!Config.Enabled) return false;
            if (Time.frameCount - lastGateFrame >= 30 || lastGateFrame < 0)
            {
                lastGateFrame = Time.frameCount;
                try { lastAllowed = string.IsNullOrEmpty(modsDir) || ManagerState.IsEnabled(modsDir, Mod.Name); }
                catch { lastAllowed = true; }
            }
            return lastAllowed;
        }

        void Update()
        {
            try
            {
                if (!IsAllowed()) return;
                if (HotkeyClient.IsDown("hellowuxia.toast"))
                {
                    triggerCount++;
                    Log.Line("HelloWuxia toast #" + triggerCount + ": " + Config.ToastText);
                }
            }
            catch (Exception ex)
            {
                Errors.Record("hellowuxia.tick", ex);
            }
        }

        public static string ModCommand(string[] p)
        {
            if (p.Length == 0) return null;
            if (!string.Equals(p[0], "hello", StringComparison.OrdinalIgnoreCase)) return null;
            return "HelloWuxia OK | count=" + triggerCount + " | " + Config.Summary();
        }

        public static string ModHelp()
        {
            return "-- HelloWuxia (官方三方示例 Mod) --\nhello - 查看示例 Mod 状态与触发次数";
        }
    }
}
