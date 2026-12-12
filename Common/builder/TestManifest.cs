// TestManifest.cs - 游戏外验证：演练 Shim.Entry.ReadManifest 与 IsStartupEnabled（不触碰 P/Invoke）。
using System;
using System.Collections.Generic;
using Shim;

static class TestManifest
{
    static int Main(string[] args)
    {
        string root = args.Length > 0 ? args[0] : ".";
        string[][] entries = Entry.ReadManifest(root);
        Dictionary<string, bool> ov = Entry.LoadManagerOverrides(root);
        Console.WriteLine("root=" + root);
        Console.WriteLine("count=" + entries.Length + "  overrides=" + ov.Count);
        foreach (string[] e in entries)
        {
            bool en = Entry.IsStartupEnabled(root, e[0], ov);
            Console.WriteLine("  folder=" + e[0] + "  startup=" + (en ? "LOAD" : "SKIP") + "  dll=" + e[1] + "  ns=" + e[2]);
        }
        return entries.Length > 0 ? 0 : 1;
    }
}
