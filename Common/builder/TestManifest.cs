// TestManifest.cs - verification harness: exercises Shim.Entry.ReadManifest
// (manifest mode + fallback scan mode) outside the game. No P/Invoke is touched.
using System;
using Shim;

static class TestManifest
{
    static int Main(string[] args)
    {
        string root = args.Length > 0 ? args[0] : ".";
        string[][] entries = Entry.ReadManifest(root);
        Console.WriteLine("root=" + root);
        Console.WriteLine("count=" + entries.Length);
        foreach (string[] e in entries)
            Console.WriteLine("  folder=" + e[0] + "  dll=" + e[1] + "  ns=" + e[2]);
        return entries.Length > 0 ? 0 : 1;
    }
}
