// DataModTool.cs - 游戏外 CLI：外部数据 Mod 导入/启停/状态（DataMod 的离线入口）。
//
// 编译（csc v3.5，纯 .NET，无需 UnityEngine）：
//   csc /nologo /target:exe /out:Common\build\DataModTool.exe ^
//       Common\builder\DataModTool.cs Common\src\DataMod.cs Common\src\ManagerState.cs
// 用法：
//   DataModTool probe <包根>
//   DataModTool import <modsDir> <源包根> [id] [gameVersion] [name] [author] [description]
//   DataModTool enable <modsDir> <id> [gameVersion]
//   DataModTool disable <modsDir> <id>
//   DataModTool remove <modsDir> <id>
//   DataModTool status <modsDir> <id> [gameVersion]
//   DataModTool list <modsDir>
//   DataModTool resolve-version <游戏根>      （从 output_log 解析游戏版本）
// 退出码：0=OK 1=FAIL 2=WARN/未命中
using System;
using System.IO;
using System.Text.RegularExpressions;
using WuxiaMod;

static class DataModTool
{
    static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        if (args.Length == 0) { Usage(); return 1; }
        try
        {
            string cmd = args[0].ToLowerInvariant();
            if (cmd == "probe")
            {
                if (args.Length < 2) { Usage(); return 1; }
                DataModLayout lay = DataMod.ProbeLayout(args[1]);
                if (lay == null) { Console.WriteLine("FAIL: 不是官方通道数据 Mod 包: " + args[1]); return 1; }
                Console.WriteLine("OK: root=" + lay.Root);
                Console.WriteLine("  version=" + (lay.VersionDirName ?? "(无)") + " dir=" + (lay.VersionDir ?? "-"));
                for (int i = 0; i < lay.ImageNames.Count; i++)
                    Console.WriteLine("  image=" + lay.ImageNames[i] + " dir=" + lay.ImageDirs[i]);
                Console.WriteLine("  flat=" + lay.FlatTextFiles.Count);
                Console.WriteLine("  defaultId=" + DataMod.DefaultId(args[1]));
                return 0;
            }
            if (cmd == "mklink")
            {
                if (args.Length < 3) { Usage(); return 1; }
                try { DataMod.CreateJunction(args[1], args[2]); Console.WriteLine("OK: " + args[1]); return 0; }
                catch (Exception ex) { Console.WriteLine("FAIL: " + ex.Message); return 1; }
            }
            if (cmd == "mkdir")
            {
                if (args.Length < 2) { Usage(); return 1; }
                try { System.IO.Directory.CreateDirectory(args[1]); Console.WriteLine("OK: " + args[1]); return 0; }
                catch (Exception ex) { Console.WriteLine("FAIL: " + ex.Message); return 1; }
            }
            if (cmd == "mklink-ps")
            {
                if (args.Length < 3) { Usage(); return 1; }
                string psi = "New-Item -ItemType Junction -Path '" + args[1].Replace("'", "''") + "' -Target '" + args[2].Replace("'", "''") + "' | Out-Null";
                var p = new System.Diagnostics.Process();
                p.StartInfo.FileName = "powershell.exe";
                p.StartInfo.Arguments = "-NoProfile -Command \"" + psi.Replace("\"", "\\\"") + "\"";
                p.StartInfo.UseShellExecute = false;
                p.StartInfo.CreateNoWindow = true;
                p.Start();
                p.WaitForExit();
                Console.WriteLine((p.ExitCode == 0 && System.IO.Directory.Exists(args[1]) ? "OK: " : "FAIL: ") + args[1] + " exit=" + p.ExitCode);
                return p.ExitCode == 0 ? 0 : 1;
            }
            if (cmd == "rebuild")
            {
                if (args.Length < 2) { Usage(); return 1; }
                string gv = args.Length > 2 ? args[2] : DataMod.ResolveGameVersion(Path.GetFullPath(Path.Combine(args[1], "..")));
                string r = DataMod.Rebuild(args[1], gv);
                Console.WriteLine(r);
                return r.StartsWith("OK", StringComparison.Ordinal) ? 0 : 1;
            }
            if (cmd == "merge")
            {
                if (args.Length < 3) { Usage(); return 1; }
                string gv = args.Length > 3 ? args[3] : DataMod.ResolveGameVersion(Path.GetFullPath(Path.Combine(args[1], "..")));
                int[] mi = DataMod.MergeInfo(args[1], args[2], gv);
                Console.WriteLine("won=" + mi[0] + " overridden=" + mi[1]);
                return 0;
            }
            if (cmd == "target")
            {
                if (args.Length < 2) { Usage(); return 1; }
                if (!DataMod.IsReparsePoint(args[1])) { Console.WriteLine("FAIL: 不是 reparse point: " + args[1]); return 1; }
                string t = DataMod.GetReparseTarget(args[1]);
                if (t == null) { Console.WriteLine("FAIL: 无法读取链接目标: " + args[1]); return 1; }
                Console.WriteLine(t);
                return 0;
            }
            if (cmd == "resolve-version")
            {
                if (args.Length < 2) { Usage(); return 1; }
                string v = ResolveVersion(args[1]);
                if (v == null) { Console.WriteLine("FAIL: 未能从 output_log 解析版本"); return 1; }
                Console.WriteLine(v);
                return 0;
            }
            if (args.Length < 2) { Usage(); return 1; }
            string modsDir = args[1];
            if (cmd == "list")
            {
                foreach (DataModRecord r in DataMod.ListRecords(modsDir))
                    Console.WriteLine(r.Id + "|" + r.Name + "|" + r.ModVersion + "|" +
                        DataMod.Status(modsDir, r.Id, null) + "|" + r.Source);
                return 0;
            }
            if (args.Length < 3) { Usage(); return 1; }
            string id = args[2];
            string result;
            switch (cmd)
            {
                case "import":
                    result = DataMod.Import(modsDir, args[2],
                        Arg(args, 3), Arg(args, 4), Arg(args, 5), Arg(args, 6), Arg(args, 7));
                    break;
                case "enable": result = DataMod.Enable(modsDir, id, Arg(args, 3)); break;
                case "disable": result = DataMod.Disable(modsDir, id); break;
                case "remove": result = DataMod.Remove(modsDir, id); break;
                case "status":
                    string st = DataMod.Status(modsDir, id, Arg(args, 3));
                    Console.WriteLine(st);
                    return st == "linked" || st == "unlinked" ? 0 : 2;
                default: Usage(); return 1;
            }
            Console.WriteLine(result);
            if (result.StartsWith("OK", StringComparison.Ordinal)) return 0;
            if (result.StartsWith("WARN", StringComparison.Ordinal)) return 2;
            return 1;
        }
        catch (Exception ex)
        {
            Console.WriteLine("FAIL: " + ex.GetType().Name + ": " + ex.Message);
            return 1;
        }
    }

    static string Arg(string[] a, int i)
    {
        if (i >= a.Length) return null;
        string v = a[i];
        return v == "-" ? null : v;
    }

    // output_log 启动段有一行裸版本号（实测 "1.0.3.1"）；容忍游戏写锁。
    static string ResolveVersion(string gameRoot)
    {
        return DataMod.ResolveGameVersion(gameRoot);
    }

    static void Usage()
    {
        Console.WriteLine("DataModTool probe <包根> | import <modsDir> <源包根> [id] [gameVersion] [name] [author] [desc]");
        Console.WriteLine("            enable <modsDir> <id> [gameVersion] | disable <modsDir> <id> | remove <modsDir> <id>");
        Console.WriteLine("            status <modsDir> <id> [gameVersion] | list <modsDir> | resolve-version <游戏根> | target <链接路径>");
    }
}
