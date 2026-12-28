// TestPayloads.cs - verification harness: reflection-only check that each mod
// payload exposes <ns>.Bootstrap.Run (what Shim looks up) and carries the common
// WuxiaMod scaffolding compiled in. No game/Mono needed.
using System;
using System.Reflection;

static class TestPayloads
{
    static int Main(string[] args)
    {
        AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve += delegate(object s, ResolveEventArgs e)
        {
            try
            {
                string mdir = Environment.GetEnvironmentVariable("WUXIA_MANAGED_DIR");
                if (!string.IsNullOrEmpty(mdir))
                {
                    string name = new AssemblyName(e.Name).Name;
                    string cand = System.IO.Path.Combine(mdir, name + ".dll");
                    if (System.IO.File.Exists(cand)) return Assembly.ReflectionOnlyLoadFrom(cand);
                }
            }
            catch { }
            return null;
        };

        int bad = 0;
        for (int i = 0; i + 1 < args.Length; i += 2)
        {
            string dll = args[i], ns = args[i + 1];
            Assembly a = Assembly.ReflectionOnlyLoadFrom(dll);
            Type boot = a.GetType(ns + ".Bootstrap", false);
            MethodInfo run = boot != null ? boot.GetMethod("Run", Type.EmptyTypes) : null;
            Type entry = a.GetType("WuxiaMod.ModEntry", false);
            Type repl = a.GetType("WuxiaMod.ReplCore", false);
            Type util = a.GetType("WuxiaMod.Util", false);
            Type errors = a.GetType("WuxiaMod.Errors", false);
            Type health = a.GetType("WuxiaMod.Health", false);
            Type pkg = a.GetType("WuxiaMod.ModPackage", false);
            bool ok = run != null && entry != null && repl != null && util != null && errors != null && health != null && pkg != null;
            Console.WriteLine((ok ? "OK  " : "FAIL") + "  " + dll + "  ver=" + a.GetName().Version);
            Console.WriteLine("      " + ns + ".Bootstrap.Run=" + (run != null) +
                              "  ModEntry=" + (entry != null) + "  ReplCore=" + (repl != null) + "  Util=" + (util != null) +
                              "  Errors=" + (errors != null) + "  Health=" + (health != null) + "  ModPackage=" + (pkg != null));
            if (!ok) bad++;
        }
        return bad;
    }
}
