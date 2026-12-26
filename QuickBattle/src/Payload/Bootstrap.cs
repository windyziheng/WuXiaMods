// Bootstrap.cs - QuickBattle 入口（薄壳，公共脚手架在 Mods\Common\src）。
//
// 采用常开 QuickBattleDriver 自读 manager.txt 门控，保证在 F9 管理器中
// 实时停用时即刻关闭确认弹窗、移除可选提示并停止快捷键监听，零残留。
using System;
using WuxiaMod;

namespace QuickBattle
{
    public static class Bootstrap
    {
        public static void Run()
        {
            ReplCore.Extension = Repl.ModCommand;
            ReplCore.ExtraHelp = Repl.ModHelp();

            ModEntry.Run("QuickBattle", new ModHooks
            {
                Configure = delegate
                {
                    HotkeyClient.RegisterAction("quickbattle.win", "快速战斗 · 直接战胜",
                        "战斗中快速判定当前战斗直接获胜（可配二次确认）", "QuickBattle", "F6");
                    HotkeyClient.RegisterAction("quickbattle.lose", "快速战斗 · 直接战败",
                        "战斗中快速判定当前战斗直接战败（可配二次确认）", "QuickBattle", "F7");
                    Config.Load();
                    QuickBattleDriver.Ensure();
                    ConfirmUI.DestroyHint();
                    Log.Line("QuickBattle ready (" + Config.Summary() + ")");
                },
                Tick = null,
                Command = Repl.Execute,
            });
        }
    }
}
