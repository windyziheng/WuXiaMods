// Driver.cs - 常开驱动器（沿用 PhysicalTune/WindowScale 模式）：自读 ModManager 门控。
//
// 不用公共 Runner 的门控 Tick（停用时会被挂起），而用独立 MonoBehaviour 每帧跑 Engine.Tick
// 与 Temple.Tick，并在 0.5s 节流里读 manager.txt：停用即完全停手（开场/快速开局都不作，
// 圣堂之力覆盖还原真实值），游戏走原版。
using System;
using System.IO;
using UnityEngine;
using WuxiaMod;

namespace QuickStart
{
    public class Driver : MonoBehaviour
    {
        float nextCheck;
        bool gateEnabled;
        bool wasEnabled;
        string modsDir;

        public static void Ensure()
        {
            if (GameObject.Find("QuickStartDriver") != null) return;
            GameObject go = new GameObject("QuickStartDriver");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Driver>();
        }

        void Awake()
        {
            RefreshGate(true);
        }

        void RefreshGate(bool initial)
        {
            try
            {
                if (modsDir == null && Mod.Root != null) modsDir = Directory.GetParent(Mod.Root).FullName;
                bool now = modsDir != null ? ManagerState.IsEnabled(modsDir, Mod.Name) : true;
                if (!initial && now != gateEnabled)
                    Log.Line("gate: " + (now ? "ENABLED" : "DISABLED - 停手还原"));
                gateEnabled = now;
                if (!initial) wasEnabled = gateEnabled;
            }
            catch { gateEnabled = true; }
        }

        void Update()
        {
            if (Time.realtimeSinceStartup >= nextCheck)
            {
                nextCheck = Time.realtimeSinceStartup + 0.5f;
                RefreshGate(false);
            }

            // 每帧跑（Engine.Tick 内部 0.15s 节流）；开场电影需要逐帧及时拦截
            if (gateEnabled || wasEnabled)
            {
                try { Engine.Tick(gateEnabled); }
                catch (Exception e) { Errors.Record("qs-driver", e); }

                // 圣堂之力覆盖独立驱动：停用时内部还原已覆盖字段
                try { Temple.Tick(gateEnabled); }
                catch (Exception e) { Errors.Record("qs-temple-driver", e); }
                wasEnabled = gateEnabled;
            }
        }
    }
}
