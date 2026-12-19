using WuxiaMod;

namespace HelloWuxia
{
    public static class Bootstrap
    {
        public static void Run()
        {
            ReplCore.Extension = HelloDriver.ModCommand;
            ReplCore.ExtraHelp = HelloDriver.ModHelp();

            ModEntry.Run("HelloWuxia", new ModHooks
            {
                Configure = delegate
                {
                    Config.Load();
                    HotkeyClient.RegisterAction(
                        "hellowuxia.toast",
                        "示例：江湖问候提示",
                        "按下后记录一条问候并在屏幕提示（三方示例 Mod）",
                        "HelloWuxia",
                        "Alt+H");
                    HelloDriver.Ensure();
                    Log.Line("HelloWuxia ready (" + Config.Summary() + ")");
                },
                Tick = null,
                Command = ReplCore.Execute,
            });
        }
    }
}
