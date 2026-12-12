// Driver.cs - 常开驱动器（沿用 PhysicalTune/WindowScale 模式）：自读 ModManager 门控。
//
// 公共 Runner 的门控在停用时挂起 TickHook，会让已改写的速度参数无法还原。
// 因此本 Mod 不用门控 Tick，而用独立 MonoBehaviour 每 0.5s 读 manager.txt：
//   启用 → 周期性应用目标参数（顺带自愈：场景加载 Start() 重置后 ≤0.5s 重新应用；轻功变化自动跟随）
//   停用 → 立即写回原版参数（只执行一次），游戏数据零残留。
using System;
using System.IO;
using UnityEngine;
using WuxiaMod;

namespace MapSpeed
{
    public class Driver : MonoBehaviour
    {
        float nextCheck;
        bool gateEnabled;
        bool wasEnabled;
        string modsDir;

        public static void Ensure()
        {
            if (GameObject.Find("MapSpeedDriver") != null) return;
            GameObject go = new GameObject("MapSpeedDriver");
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
            if (Time.realtimeSinceStartup < nextCheck) return;
            nextCheck = Time.realtimeSinceStartup + 0.5f;
            try
            {
                if (modsDir == null) modsDir = Directory.GetParent(Mod.Root).FullName;
                gateEnabled = ManagerState.IsEnabled(modsDir, Mod.Name);
            }
            catch { gateEnabled = true; }

            try
            {
                if (gateEnabled)
                {
                    if (!wasEnabled) Log.Line("gate: ENABLED - re-apply");
                    Engine.Apply();
                }
                else if (wasEnabled)
                {
                    Log.Line("gate: DISABLED - restore vanilla speed");
                    Engine.Restore();
                }
                wasEnabled = gateEnabled;
            }
            catch (Exception e)
            {
                Errors.Record("driver", e);
                Log.Line("driver " + e.GetType().Name + ": " + e.Message);
            }
        }
    }
}