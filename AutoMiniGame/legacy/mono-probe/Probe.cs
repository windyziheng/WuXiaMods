// Probe.cs - open the game's encrypted assemblies through the game's own mono.dll.
// Build: csc.exe /platform:x86 /out:Probe.exe Probe.cs
using System;
using System.IO;
using System.Runtime.InteropServices;

static class Probe
{
    const string MONO = @"H:\SteamLibrary\steamapps\common\Tale of Wuxia\wuxia_Data\Mono\mono.dll";

    [DllImport(MONO)] static extern void mono_set_dirs(string assembly_dir, string config_dir);
    [DllImport(MONO)] static extern void mono_set_assemblies_path(string path);
    [DllImport(MONO)] static extern int mono_config_parse(IntPtr filename);
    [DllImport(MONO)] static extern IntPtr mono_jit_init_version(string file, string runtime_version);
    [DllImport(MONO)] static extern IntPtr mono_domain_get();
    [DllImport(MONO)] static extern IntPtr mono_domain_assembly_open(IntPtr domain, string name);
    [DllImport(MONO)] static extern IntPtr mono_image_open(string path, out int status);
    [DllImport(MONO)] static extern IntPtr mono_image_get_name(IntPtr image);
    [DllImport(MONO)] static extern IntPtr mono_image_get_table_info(IntPtr image, int table_id);
    [DllImport(MONO)] static extern int mono_table_info_get_rows(IntPtr table);
    [DllImport(MONO)] static extern IntPtr mono_class_get(IntPtr image, uint type_token);
    [DllImport(MONO)] static extern IntPtr mono_class_get_name(IntPtr klass);
    [DllImport(MONO)] static extern IntPtr mono_class_get_namespace(IntPtr klass);
    [DllImport(MONO)] static extern IntPtr mono_assembly_get_image(IntPtr assembly);

    const int MONO_TABLE_TYPEDEF = 0x02;

    static string S(IntPtr p) { return p == IntPtr.Zero ? "(null)" : Marshal.PtrToStringAnsi(p); }
    static void Say(string s) { Console.WriteLine(s); Console.Out.Flush(); }

    static void Main(string[] args)
    {
        Say("Is64BitProcess = " + (IntPtr.Size == 8));

        string dataDir = args.Length > 0 ? args[0] : @"H:\SteamLibrary\steamapps\common\Tale of Wuxia\wuxia_Data";
        string managed = Path.Combine(dataDir, "Managed");
        string monoDir = Path.Combine(dataDir, "Mono");
        string etc = Path.Combine(monoDir, "etc");
        string target = args.Length > 1 ? args[1] : Path.Combine(managed, "Assembly-CSharp.dll");

        Say("target = " + target);
        Say("managed = " + managed);

        Say("[1] mono_set_dirs");
        mono_set_dirs(managed, etc);
        Say("[2] mono_set_assemblies_path");
        mono_set_assemblies_path(managed);
        Say("[3] mono_config_parse");
        try { int rc = mono_config_parse(IntPtr.Zero); Say("    rc=" + rc); }
        catch (Exception e) { Say("    threw: " + e.GetType().Name); }

        Say("[4] mono_jit_init_version");
        IntPtr dom = IntPtr.Zero;
        try
        {
            dom = mono_jit_init_version("wuxia-probe", "v2.0.50727");
            Say("    domain = 0x" + dom.ToString("X8"));
        }
        catch (Exception e) { Say("    threw: " + e.GetType().Name + " " + e.Message); }

        if (dom == IntPtr.Zero) { Say("RESULT: no domain, stop"); return; }

        Say("[5] mono_domain_assembly_open");
        IntPtr asm = IntPtr.Zero;
        try
        {
            asm = mono_domain_assembly_open(dom, target);
            Say("    assembly = 0x" + asm.ToString("X8"));
        }
        catch (Exception e) { Say("    threw: " + e.GetType().Name + " " + e.Message); }

        IntPtr img = IntPtr.Zero;
        if (asm != IntPtr.Zero) img = mono_assembly_get_image(asm);
        if (img == IntPtr.Zero)
        {
            Say("[5b] fallback mono_image_open");
            int st = 0;
            try
            {
                img = mono_image_open(target, out st);
                Say("    image = 0x" + img.ToString("X8") + " status=" + st);
            }
            catch (Exception e) { Say("    threw: " + e.GetType().Name + " " + e.Message); }
        }

        if (img == IntPtr.Zero) { Say("RESULT: FAILED to open image"); return; }

        Say("RESULT: OPENED");
        Say("image name = " + S(mono_image_get_name(img)));

        IntPtr tf = mono_image_get_table_info(img, MONO_TABLE_TYPEDEF);
        int rows = mono_table_info_get_rows(tf);
        Say("typedef rows = " + rows);
        Say("--- first 60 types ---");
        for (uint i = 1; i <= 60 && i <= rows; i++)
        {
            uint token = (uint)(MONO_TABLE_TYPEDEF << 24 | i);
            IntPtr k = mono_class_get(img, token);
            if (k == IntPtr.Zero) { Say(i + ": (null class)"); continue; }
            Say(i + ": " + S(mono_class_get_namespace(k)) + "." + S(mono_class_get_name(k)));
        }
    }
}
