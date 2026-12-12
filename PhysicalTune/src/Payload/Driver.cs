// Driver.cs - 常开驱动器（沿用 WindowScale 模式）：自读 ModManager 门控。
//
// 公共 Runner 的门控在停用时挂起 TickHook，会让已改写的节点值无法还原。
// 因此本 Mod 不用门控 Tick，而用独立 MonoBehaviour 每 0.5s 读 manager.txt：
//   启用 → 周期性应用调整（顺带自愈：数据表热重载换新节点后自动重新基线+应用）
//   停用 → 立即还原全部原值（只执行一次），游戏数据零残留。
using System;
using System.IO;
using UnityEngine;
using WuxiaMod;

namespace PhysicalTune
{
    public class Driver : MonoBehaviour
    {
        float nextCheck;
        bool gateEnabled;
        bool wasEnabled;
        string modsDir;

        public static void Ensure()
        {
            if (GameObject.Find("PhysicalTuneDriver") != null) return;
            GameObject go = new GameObject("PhysicalTuneDriver");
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
                    gateEnabled = ManagerState.IsEnabled(modsDir, Mod.Name);
                }
                catch { gateEnabled = true; }

                try
                {
                    if (gateEnabled)
                    {
                        if (!wasEnabled) { Log.Line("gate: ENABLED - re-apply"); Engine.ResetRelayWatch(); }
                        Engine.ApplyAll();
                    }
                    else if (wasEnabled)
                    {
                        Log.Line("gate: DISABLED - restore originals");
                        Engine.RestoreAll();
                        Engine.ResetRelayWatch();
                    }
                    wasEnabled = gateEnabled;
                }
                catch (Exception e)
                {
                    Errors.Record("driver", e);
                    Log.Line("driver " + e.GetType().Name + ": " + e.Message);
                }
            }

            // 驿站结算补偿需逐帧跟踪（结算帧签名：面板关闭+体力-4），停用后直接跳过
            if (!gateEnabled) return;
            try { Engine.TickRelayWatch(true); }
            catch (Exception e) { Errors.Record("driver-watch", e); Log.Line("watch " + e.GetType().Name + ": " + e.Message); }
        }
    }
}
