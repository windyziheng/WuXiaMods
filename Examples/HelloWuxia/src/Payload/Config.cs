using System.Collections.Generic;
using System.IO;
using WuxiaMod;

namespace HelloWuxia
{
    public static class Config
    {
        public static bool Enabled = true;
        public static string ToastText = "侠客你好，三方 Mod 运行正常！";
        public static bool Verbose = false;

        public static void Load()
        {
            string path = Path.Combine(Mod.Root, "config.txt");
            if (!File.Exists(path))
            {
                File.WriteAllText(path,
                    "# HelloWuxia config\r\nenabled=1\r\ntoast_text=侠客你好，三方 Mod 运行正常！\r\nlog=0\r\n");
            }
            Dictionary<string, string> kv = ConfigFile.Read(path);
            Enabled = ConfigFile.Bool(kv, "enabled", true);
            string tt;
            if (kv.TryGetValue("toast_text", out tt) && tt.Trim().Length > 0) ToastText = tt.Trim();
            Verbose = ConfigFile.Bool(kv, "log", false);
        }

        public static string Summary()
        {
            return "en=" + (Enabled ? 1 : 0) + " key=" + HotkeyClient.GetSpec("hellowuxia.toast");
        }
    }
}
