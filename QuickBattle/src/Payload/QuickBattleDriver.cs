// QuickBattleDriver.cs - 常开驱动器（自读 ModManager 门控、监听快捷键并驱动二次确认弹窗）。
using System;
using System.IO;
using UnityEngine;
using WuxiaMod;

namespace QuickBattle
{
    public class QuickBattleDriver : MonoBehaviour
    {
        float nextGateCheck;
        bool gateEnabled;
        bool wasEnabled;
        string modsDir;

        public static bool IsGateEnabled { get; private set; }

        public static void Ensure()
        {
            if (GameObject.Find("QuickBattleDriver") != null) return;
            GameObject go = new GameObject("QuickBattleDriver");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<QuickBattleDriver>();
        }

        void Awake()
        {
            try
            {
                if (modsDir == null && Mod.Root != null) modsDir = Directory.GetParent(Mod.Root).FullName;
                gateEnabled = (modsDir != null ? ManagerState.IsEnabled(modsDir, Mod.Name) : true) && Config.Enabled;
            }
            catch { gateEnabled = Config.Enabled; }
            IsGateEnabled = gateEnabled;
        }

        void Update()
        {
            if (Time.realtimeSinceStartup >= nextGateCheck)
            {
                nextGateCheck = Time.realtimeSinceStartup + 0.5f;
                try
                {
                    if (modsDir == null) modsDir = Directory.GetParent(Mod.Root).FullName;
                    gateEnabled = ManagerState.IsEnabled(modsDir, Mod.Name) && Config.Enabled;
                    IsGateEnabled = gateEnabled;
                }
                catch
                {
                    gateEnabled = Config.Enabled;
                    IsGateEnabled = gateEnabled;
                }

                if (gateEnabled && !wasEnabled)
                {
                    Log.Line("gate: ENABLED - quick battle hotkeys active");
                }
                else if (!gateEnabled && (wasEnabled || ConfirmUI.IsOpen || ConfirmUI.HasHint || BattleEngine.HasPendingOutcome))
                {
                    Log.Line("gate: DISABLED - closing modal and clearing quick battle state");
                    ConfirmUI.Close();
                    ConfirmUI.DestroyHint();
                    BattleEngine.ClearPending();
                }
                wasEnabled = gateEnabled;
            }

            if (!gateEnabled) return;

            try
            {
                BattleEngine.TickPending();
                ConfirmUI.Tick();
                ConfirmUI.SyncHint();
                PollHotkeys();
            }
            catch (Exception e)
            {
                Errors.Record("driver", e);
                Log.Line("driver " + e.GetType().Name + ": " + e.Message);
            }
        }

        static void PollHotkeys()
        {
            if (!BattleEngine.IsInBattleQuick()) return;

            bool winHit = Config.WinKey != KeyCode.None && Input.GetKeyDown(Config.WinKey);
            bool loseHit = Config.LoseKey != KeyCode.None && Input.GetKeyDown(Config.LoseKey);
            if (!winHit && !loseHit) return;

            if (Config.KeyConflict)
            {
                BattleEngine.ShowBattleToast("快速战斗快捷键冲突（战胜与战败相同），请在 F9 修改");
                return;
            }

            bool isWin = winHit;

            // 弹窗已打开时：再按同键关闭取消，按另一键直接切换胜/败确认框
            if (ConfirmUI.IsOpen)
            {
                if (ConfirmUI.PendingWin == isWin) ConfirmUI.Close();
                else ConfirmUI.Open(isWin, BattleEngine.Probe());
                return;
            }

            BattleSnapshot snap = BattleEngine.Probe();
            if (!snap.CanTrigger)
            {
                if (snap.InBattle && snap.IsPlacement)
                    BattleEngine.ShowBattleToast("请先完成布阵后再使用快速战斗");
                else if (Config.Verbose)
                    Log.Line("hotkey ignored: " + snap.DenyReason);
                return;
            }

            if (Config.Confirm)
                ConfirmUI.Open(isWin, snap);
            else
                BattleEngine.QueueOutcome(isWin);
        }
    }
}
