// Bootstrap.cs - PerfBoost 入口（薄壳，公共脚手架在 Mods\Common\src）。
//
// 采用常驻 PerfDriver 自读 manager.txt 门控，确保在 F9 管理器中
// 实时停用时当帧精确还原全部原版渲染/阴影/水面/灯光/NPC/读条参数，零残留。
using System;
using WuxiaMod;

namespace PerfBoost
{
    public static class Bootstrap
    {
        public static void Run()
        {
            ReplCore.Extension = Repl.ModCommand;
            ReplCore.ExtraHelp = Repl.ModHelp();

            ModEntry.Run(@"H:\SteamLibrary\steamapps\common\Tale of Wuxia\Mods\PerfBoost", new ModHooks
            {
                Configure = delegate
                {
                    HardwareProfile.Detect();
                    Config.Load();
                    PerfDriver.Ensure();
                    RenderOptimizer.MarkAllDirty();
                    Log.Line("PerfBoost hardware: " + HardwareProfile.ShortSummary());
                    Log.Line("PerfBoost ready (" + Config.Summary() + ")");
                },
                Tick = null,
                Command = Repl.Execute,
            });
        }
    }
}
