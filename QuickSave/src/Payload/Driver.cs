// Driver.cs - 常开驱动器（沿用 QuickStart/PhysicalTune 模式）：自读 ModManager 门控。
//
// 不用公共 Runner 的门控 Tick（停用时会被挂起），而用独立 MonoBehaviour 每帧跑 Engine.Tick
// （GetKeyDown 必须逐帧检测），并在 0.5s 节流里读 manager.txt：停用即完全停手。
// 本 Mod 不改写任何游戏数值，停用无需还原态。
using System;
using System.IO;
using UnityEngine;
using WuxiaMod;

namespace QuickSave
{
    public class Driver : MonoBehaviour
    {
        float nextCheck;
        bool gateEnabled;
        string modsDir;

        public static void Ensure()
        {
            if (GameObject.Find("QuickSaveDriver") != null) return;
            GameObject go = new GameObject("QuickSaveDriver");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Driver>();
        }

        void Awake()
        {
            try
            {
                if (modsDir == null && Mod.Root != null) modsDir = Directory.GetParent(Mod.Root).FullName;
                gateEnabled = modsDir != null ? ManagerState.IsEnabled(modsDir, Mod.Name) : true;
            }
            catch { gateEnabled = true; }
        }

        void Update()
        {
            if (Time.realtimeSinceStartup >= nextCheck)
            {
                nextCheck = Time.realtimeSinceStartup + 0.5f;
                try
                {
                    if (modsDir == null) modsDir = Directory.GetParent(Mod.Root).FullName;
                    bool now = ManagerState.IsEnabled(modsDir, Mod.Name);
                    if (now != gateEnabled)
                        Log.Line("gate: " + (now ? "ENABLED" : "DISABLED - 快捷键停手"));
                    gateEnabled = now;
                }
                catch { gateEnabled = true; }
            }

            // 每帧：按键检测 + 读档状态机 + 提示过期（Engine 内部自带节流/冷却）
            try { Engine.Tick(gateEnabled); }
            catch (Exception e) { Errors.Record("qsl-driver", e); Log.Line("driver " + e.GetType().Name + ": " + e.Message); }

            try { Toast.Tick(); }
            catch (Exception e) { Errors.Record("qsl-toast", e); }
        }
    }
}
