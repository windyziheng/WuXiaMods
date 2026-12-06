// BuildProxyDll.cs - builds the Mod.dll that the game loads, without losing the
// game's own native hook.
//
// The original Mod.dll (shipped with the game) installs its asset-bundle hook from
// DllMain; removing it makes every asset bundle fail to load and the game renders
// black. So the original is kept on disk as ModHook.dll and this proxy:
//
//   1. LoadLibraryW("...\ModHook.dll")      -> runs the original DllMain (the hook)
//   2. GetProcAddress(h, "_HelloWorld@0")   -> calls the original entry point
//   3. resolves Mono and invokes Mod\payload\Payload.dll :: Payload.Bootstrap.Run()
//
// Steps write Mod\logs\native.txt ([0..3] step, [4..7] call count) so a failure is
// diagnosable even when the game dies.
//
// Build: csc.exe /platform:x86 /out:BuildProxyDll.exe BuildProxyDll.cs
// Usage: BuildProxyDll.exe <out.dll> <statusPath> [imageBaseHex] [payloadPath] [hookPath]
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

static class BuildProxyDll
{
    static uint IMAGE_BASE = 0x61A00000;
    const uint SECTION_RVA = 0x1000;
    const uint SECTION_ALIGN = 0x1000;
    const uint FILE_ALIGN = 0x200;

    class Builder
    {
        class Fixup { public int At; public int Target; public bool AbsolutePass; }

        public List<byte> Code = new List<byte>();
        readonly List<int> fixAt = new List<int>();
        readonly List<string> fixLabel = new List<string>();
        readonly List<bool> fixIsCode = new List<bool>();
        readonly List<bool> fixIsRva = new List<bool>();
        public readonly Dictionary<string, uint> Data = new Dictionary<string, uint>();
        public readonly Dictionary<string, int> CodeLabels = new Dictionary<string, int>();
        public readonly List<int> Relocs = new List<int>();

        public int Here { get { return Code.Count; } }
        public void Emit(params byte[] b) { Code.AddRange(b); }
        public void Dword(uint v) { Emit((byte)v, (byte)(v >> 8), (byte)(v >> 16), (byte)(v >> 24)); }
        public void Str(string s) { Code.AddRange(Encoding.ASCII.GetBytes(s)); Code.Add(0); }
        public void Align(int n) { while (Code.Count % n != 0) Code.Add(0); }
        public uint Rva() { return (uint)(SECTION_RVA + Code.Count); }

        void FixData(string label) { fixAt.Add(Code.Count - 4); fixLabel.Add(label); fixIsCode.Add(false); fixIsRva.Add(false); Relocs.Add(Code.Count - 4); }
        void FixRva(string label) { fixAt.Add(Code.Count - 4); fixLabel.Add(label); fixIsCode.Add(false); fixIsRva.Add(true); }
        void FixRel(string label) { fixAt.Add(Code.Count - 4); fixLabel.Add(label); fixIsCode.Add(true); fixIsRva.Add(false); }
        public void DwordRvaFix(string d) { Dword(0); FixRva(d); }

        public void Label(string n) { CodeLabels[n] = Code.Count; }
        public void PushImm(uint v) { Emit(0x68); Dword(v); }
        public void PushByte(byte v) { Emit(0x6A, v); }
        public void PushVa(string d) { Emit(0x68); Dword(0); FixData(d); }
        public void PushVar(string d) { Emit(0xFF, 0x35); Dword(0); FixData(d); }
        public void CallVa(string d) { Emit(0xFF, 0x15); Dword(0); FixData(d); }
        public void MovVarEax(string d) { Emit(0xA3); Dword(0); FixData(d); }
        public void TestEax() { Emit(0x85, 0xC0); }
        public void CmpVarMinusOne(string d) { Emit(0x83, 0x3D); Dword(0); FixData(d); Emit(0xFF); }
        public void SetStatus(byte v) { Emit(0xC6, 0x05); Dword(0); FixData("status"); Emit(v); }
        public void IncCallCount() { Emit(0xFF, 0x05); Dword(0); FixData("callCount"); }
        public void IncVar(string d) { Emit(0xFF, 0x05); Dword(0); FixData(d); }
        public void CmpVarImm(string d, uint v) { Emit(0x81, 0x3D); Dword(0); FixData(d); Dword(v); }
        public void Jz(string l) { Emit(0x0F, 0x84); Dword(0); FixRel(l); }
        public void Jnz(string l) { Emit(0x0F, 0x85); Dword(0); FixRel(l); }
        public void Jl(string l) { Emit(0x0F, 0x8C); Dword(0); FixRel(l); }
        public void Jmp(string l) { Emit(0xE9); Dword(0); FixRel(l); }
        public void MovEax(uint v) { Emit(0xB8); Dword(v); }
        public void RetN(ushort n) { Emit(0xC2, (byte)(n & 0xFF), (byte)(n >> 8)); }
        // absolute address of a code label (for CreateThread(lpStartAddress))
        public void PushCodeVa(string l) { Emit(0x68); Dword(0); absFixAt.Add(Code.Count - 4); absFixLabel.Add(l); }
        readonly List<int> absFixAt = new List<int>();
        readonly List<string> absFixLabel = new List<string>();
        public void ResolveAbs()
        {
            for (int i = 0; i < absFixAt.Count; i++)
            {
                int target;
                if (!CodeLabels.TryGetValue(absFixLabel[i], out target)) throw new Exception("unresolved code label " + absFixLabel[i]);
                uint v = IMAGE_BASE + (uint)(SECTION_RVA + target);
                int at = absFixAt[i];
                Code[at] = (byte)v; Code[at + 1] = (byte)(v >> 8);
                Code[at + 2] = (byte)(v >> 16); Code[at + 3] = (byte)(v >> 24);
            }
        }

        public void Prologue()
        {
            Emit(0x55, 0x8B, 0xEC, 0x53, 0x56, 0x57);
            Emit(0x83, 0xE4, 0xF0);
            Emit(0x83, 0xEC, 0x20);
        }
        public void Epilogue()
        {
            Emit(0x8D, 0x65, 0xF4);
            Emit(0x5F, 0x5E, 0x5B, 0x5D);
        }
        public void Ret0() { Emit(0xC2, 0x00, 0x00); }

        public int CallPad(int argBytes)
        {
            int pad = (16 - (argBytes % 16)) % 16;
            if (pad > 0) Emit(0x83, 0xEC, (byte)pad);
            return pad;
        }
        public void CallUnpad(int pad) { if (pad > 0) Emit(0x83, 0xC4, (byte)pad); }

        public void DataLabel(string n) { Align(4); Data[n] = Rva(); }
        public void DataStr(string n, string s) { Align(4); Data[n] = Rva(); Str(s); }
        public void DataDword(string n) { Align(4); Data[n] = Rva(); Dword(0); }

        public void Resolve()
        {
            for (int i = 0; i < fixAt.Count; i++)
            {
                int at = fixAt[i];
                if (fixIsCode[i])
                {
                    int target;
                    if (!CodeLabels.TryGetValue(fixLabel[i], out target)) throw new Exception("unresolved code label " + fixLabel[i]);
                    int rel = target - (at + 4);
                    Code[at] = (byte)rel; Code[at + 1] = (byte)(rel >> 8);
                    Code[at + 2] = (byte)(rel >> 16); Code[at + 3] = (byte)(rel >> 24);
                }
                else
                {
                    uint v;
                    if (!Data.TryGetValue(fixLabel[i], out v)) throw new Exception("unresolved data label " + fixLabel[i]);
                    if (!fixIsRva[i]) v += IMAGE_BASE;
                    Code[at] = (byte)v; Code[at + 1] = (byte)(v >> 8);
                    Code[at + 2] = (byte)(v >> 16); Code[at + 3] = (byte)(v >> 24);
                }
            }
        }
    }

    static void Main(string[] args)
    {
        try { MainInner(args); }
        catch (Exception e)
        {
            try
            {
                string dir = Path.GetDirectoryName(typeof(BuildProxyDll).Assembly.Location);
                File.WriteAllText(Path.Combine(dir, "proxy-error.txt"), e.GetType().FullName + ": " + e.Message + "\n" + e.StackTrace);
            }
            catch { }
            Environment.Exit(9);
        }
    }

    static void MainInner(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--probe")
        {
            // BuildD3D9Loader.exe --probe <out.dll> <markerPath>
            string outProbe = args[1];
            string marker = args.Length > 2 ? args[2] : @"C:\Temp\wuxia-probe.txt";
            Builder pb = new Builder();
            pb.Label("entry");
            pb.Prologue();
            int ppad = pb.CallPad(7 * 4);
            pb.PushByte(0); pb.PushImm(0x80); pb.PushByte(2); pb.PushByte(0); pb.PushByte(3);
            pb.PushImm(0x40000000); pb.PushVa("szProbe");
            pb.CallVa("iat_CreateFileA");
            pb.CallUnpad(ppad);
            pb.MovVarEax("hFile");
            pb.CmpVarMinusOne("hFile");
            pb.Jz("pdone");
            ppad = pb.CallPad(5 * 4);
            pb.PushByte(0); pb.PushVa("written"); pb.PushByte(4); pb.PushVa("status"); pb.PushVar("hFile");
            pb.CallVa("iat_WriteFile");
            pb.CallUnpad(ppad);
            ppad = pb.CallPad(1 * 4);
            pb.PushVar("hFile");
            pb.CallVa("iat_CloseHandle");
            pb.CallUnpad(ppad);
            pb.Label("pdone");
            pb.Epilogue();
            pb.MovEax(1);
            pb.Ret0();

            pb.DataStr("szProbe", marker);
            pb.DataDword("status");
            pb.DataDword("written");
            pb.DataDword("hFile");

            pb.Align(4);
            pb.DataLabel("ilt");
            pb.DwordRvaFix("hn_LoadLibraryA"); pb.DwordRvaFix("hn_GetProcAddress");
            pb.DwordRvaFix("hn_CreateFileA");  pb.DwordRvaFix("hn_WriteFile");
            pb.DwordRvaFix("hn_CloseHandle");
            pb.Dword(0);

            pb.Align(4);
            uint piat = pb.Rva();
            pb.Data["iat"] = piat;
            pb.Data["iat_LoadLibraryA"] = piat;
            pb.Data["iat_GetProcAddress"] = piat + 4;
            pb.Data["iat_CreateFileA"] = piat + 8;
            pb.Data["iat_WriteFile"] = piat + 12;
            pb.Data["iat_CloseHandle"] = piat + 16;
            pb.DwordRvaFix("hn_LoadLibraryA"); pb.DwordRvaFix("hn_GetProcAddress");
            pb.DwordRvaFix("hn_CreateFileA");  pb.DwordRvaFix("hn_WriteFile");
            pb.DwordRvaFix("hn_CloseHandle");
            pb.Dword(0);
            HintName(pb, "hn_LoadLibraryA", "LoadLibraryA");
            HintName(pb, "hn_GetProcAddress", "GetProcAddress");
            HintName(pb, "hn_CreateFileA", "CreateFileA");
            HintName(pb, "hn_WriteFile", "WriteFile");
            HintName(pb, "hn_CloseHandle", "CloseHandle");
            pb.DataStr("dllname", "kernel32.dll");

            pb.Align(4);
            pb.DataLabel("impdesc");
            pb.DwordRvaFix("ilt"); pb.Dword(0); pb.Dword(0); pb.DwordRvaFix("dllname"); pb.DwordRvaFix("iat");
            for (int i = 0; i < 5; i++) pb.Dword(0);

            pb.Align(4);
            int pexp = pb.Here;
            pb.Data["expdir"] = pb.Rva();
            for (int i = 0; i < 10; i++) pb.Dword(0);
            pb.DataStr("expmodname", "Mod.dll");
            pb.Align(4);
            pb.Data["expfuncs"] = pb.Rva(); pb.Dword(SECTION_RVA);
            pb.Align(4);
            pb.Data["expnames"] = pb.Rva(); pb.DwordRvaFix("expfuncname");
            pb.Align(4);
            pb.Data["expords"] = pb.Rva(); pb.Emit(0x00, 0x00);
            pb.DataStr("expfuncname", "_HelloWorld@0");
            pb.Resolve();
            pb.ResolveAbs();
            int psize = pb.Here;
            Patch32(pb.Code, pexp + 12, pb.Data["expmodname"]);
            Patch32(pb.Code, pexp + 16, 1);
            Patch32(pb.Code, pexp + 20, 1);
            Patch32(pb.Code, pexp + 24, 1);
            Patch32(pb.Code, pexp + 28, pb.Data["expfuncs"]);
            Patch32(pb.Code, pexp + 32, pb.Data["expnames"]);
            Patch32(pb.Code, pexp + 36, pb.Data["expords"]);
            Patch32(pb.Code, pexp + 4, (uint)(pb.Rva() - pb.Data["expdir"]));

            pb.Align(4);
            int preloc = pb.Here;
            int pn = pb.Relocs.Count;
            int pblock = (8 + 2 * pn + 3) / 4 * 4;
            pb.Dword(SECTION_RVA);
            pb.Emit((byte)(pblock & 0xFF), (byte)(pblock >> 8));
            foreach (int off in pb.Relocs) { uint e = (uint)((3 << 12) | (off & 0xFFF)); pb.Emit((byte)e, (byte)(e >> 8)); }
            while (pb.Here < preloc + pblock) pb.Emit(0);

            uint psecSize = (uint)pb.Here;
            int prawSize = AlignUp((int)psecSize, (int)FILE_ALIGN);
            byte[] psec = new byte[prawSize];
            pb.Code.CopyTo(0, psec, 0, pb.Code.Count);
            byte[] ph = Headers(psecSize, prawSize, pb.Data["expdir"], (uint)(pb.Rva() - pb.Data["expdir"]),
                pb.Data["impdesc"], 40u, (uint)(SECTION_RVA + preloc), (uint)pblock, SECTION_RVA);
            byte[] pfile = new byte[ph.Length + prawSize];
            ph.CopyTo(pfile, 0); psec.CopyTo(pfile, ph.Length);
            File.WriteAllBytes(outProbe, pfile);
            Console.WriteLine("probe " + outProbe + " (" + new FileInfo(outProbe).Length + " bytes) marker=" + marker);
            return;
        }
        if (args.Length >= 2 && args[0] == "--chain")
        {
            // --chain <out.dll> <statusPath> <hookPath>  (diagnostic: hook chain only)
            string outC = args[1];
            string stC = args.Length > 2 ? args[2] : @"H:\SteamLibrary\steamapps\common\Tale of Wuxia\Mods\AutoMiniGame\logs\native.txt";
            string hookC = args.Length > 3 ? args[3] : @"H:\SteamLibrary\steamapps\common\Tale of Wuxia\ModHook.dll";
            Builder cb = new Builder();
            cb.Label("entry");
            cb.Prologue();
            Step(cb, 0);
            int cpad = cb.CallPad(1 * 4);
            cb.PushVa("szHook");
            cb.CallVa("iat_LoadLibraryA");
            cb.CallUnpad(cpad);
            cb.MovVarEax("hHook");
            Step(cb, 1);
            cb.TestEax();
            cb.Jz("cerr1");
            cpad = cb.CallPad(2 * 4);
            cb.PushVa("szHelloWorld");
            cb.PushVar("hHook");
            cb.CallVa("iat_GetProcAddress");
            cb.CallUnpad(cpad);
            cb.MovVarEax("pHelloWorld");
            cb.TestEax();
            cb.Jz("cerr2");
            cb.CallVa("pHelloWorld");
            Step(cb, 2);
            cb.Jmp("cdone");
            cb.Label("cerr1"); Step(cb, 21); cb.Jmp("cdone");
            cb.Label("cerr2"); Step(cb, 22); cb.Jmp("cdone");
            cb.Label("cdone");
            cb.Epilogue();
            cb.MovEax(1);
            cb.Ret0();

            cb.DataStr("szHook", hookC);
            cb.DataStr("szHelloWorld", "_HelloWorld@0");
            cb.DataStr("szStatus", stC);
            cb.DataDword("status");
            cb.DataDword("callCount");
            cb.DataDword("written");
            cb.DataDword("hFile");
            cb.DataDword("hHook");
            cb.DataDword("pHelloWorld");

            cb.Align(4);
            cb.DataLabel("ilt");
            cb.DwordRvaFix("hn_LoadLibraryA"); cb.DwordRvaFix("hn_GetProcAddress");
            cb.DwordRvaFix("hn_CreateFileA");  cb.DwordRvaFix("hn_WriteFile");
            cb.DwordRvaFix("hn_CloseHandle");
            cb.Dword(0);
            cb.Align(4);
            uint cIat = cb.Rva();
            cb.Data["iat"] = cIat;
            cb.Data["iat_LoadLibraryA"] = cIat;
            cb.Data["iat_GetProcAddress"] = cIat + 4;
            cb.Data["iat_CreateFileA"] = cIat + 8;
            cb.Data["iat_WriteFile"] = cIat + 12;
            cb.Data["iat_CloseHandle"] = cIat + 16;
            cb.DwordRvaFix("hn_LoadLibraryA"); cb.DwordRvaFix("hn_GetProcAddress");
            cb.DwordRvaFix("hn_CreateFileA");  cb.DwordRvaFix("hn_WriteFile");
            cb.DwordRvaFix("hn_CloseHandle");
            cb.Dword(0);
            HintName(cb, "hn_LoadLibraryA", "LoadLibraryA");
            HintName(cb, "hn_GetProcAddress", "GetProcAddress");
            HintName(cb, "hn_CreateFileA", "CreateFileA");
            HintName(cb, "hn_WriteFile", "WriteFile");
            HintName(cb, "hn_CloseHandle", "CloseHandle");
            cb.DataStr("dllname", "kernel32.dll");
            cb.Align(4);
            cb.DataLabel("impdesc");
            cb.DwordRvaFix("ilt"); cb.Dword(0); cb.Dword(0); cb.DwordRvaFix("dllname"); cb.DwordRvaFix("iat");
            for (int i = 0; i < 5; i++) cb.Dword(0);
            cb.Align(4);
            int cexp = cb.Here;
            cb.Data["expdir"] = cb.Rva();
            for (int i = 0; i < 10; i++) cb.Dword(0);
            cb.DataStr("expmodname", "Mod.dll");
            cb.Align(4);
            cb.Data["expfuncs"] = cb.Rva(); cb.Dword(SECTION_RVA);
            cb.Align(4);
            cb.Data["expnames"] = cb.Rva(); cb.DwordRvaFix("expfuncname");
            cb.Align(4);
            cb.Data["expords"] = cb.Rva(); cb.Emit(0x00, 0x00);
            cb.DataStr("expfuncname", "_HelloWorld@0");
            cb.Resolve();
            Patch32(cb.Code, cexp + 12, cb.Data["expmodname"]);
            Patch32(cb.Code, cexp + 16, 1);
            Patch32(cb.Code, cexp + 20, 1);
            Patch32(cb.Code, cexp + 24, 1);
            Patch32(cb.Code, cexp + 28, cb.Data["expfuncs"]);
            Patch32(cb.Code, cexp + 32, cb.Data["expnames"]);
            Patch32(cb.Code, cexp + 36, cb.Data["expords"]);
            Patch32(cb.Code, cexp + 4, (uint)(cb.Rva() - cb.Data["expdir"]));
            cb.Align(4);
            int creloc = cb.Here;
            int cn = cb.Relocs.Count;
            int cblock = (8 + 2 * cn + 3) / 4 * 4;
            cb.Dword(SECTION_RVA);
            cb.Emit((byte)(cblock & 0xFF), (byte)(cblock >> 8));
            foreach (int off in cb.Relocs) { uint e = (uint)((3 << 12) | (off & 0xFFF)); cb.Emit((byte)e, (byte)(e >> 8)); }
            while (cb.Here < creloc + cblock) cb.Emit(0);
            uint csec = (uint)cb.Here;
            int craw = AlignUp((int)csec, (int)FILE_ALIGN);
            byte[] cs = new byte[craw];
            cb.Code.CopyTo(0, cs, 0, cb.Code.Count);
            byte[] chh = Headers(csec, craw, cb.Data["expdir"], (uint)(cb.Rva() - cb.Data["expdir"]),
                cb.Data["impdesc"], 40u, (uint)(SECTION_RVA + creloc), (uint)cblock, SECTION_RVA);
            byte[] cf = new byte[chh.Length + craw];
            chh.CopyTo(cf, 0); cs.CopyTo(cf, chh.Length);
            File.WriteAllBytes(outC, cf);
            Console.WriteLine("chain " + outC + " (" + new FileInfo(outC).Length + " bytes) hook=" + hookC);
            return;
        }
        if (args.Length >= 2 && args[0] == "--loader")
        {
            // BuildD3D9Loader.exe --loader <out.dll> <statusPath> <payloadPath> <imageBaseHex>
            string outDll = args[1];
            string st = args.Length > 2 ? args[2] : @"H:\SteamLibrary\steamapps\common\Tale of Wuxia\Mods\AutoMiniGame\logs\native.txt";
            string payload = args.Length > 3 ? args[3] : @"H:\SteamLibrary\steamapps\common\Tale of Wuxia\Mods\AutoMiniGame\payload\Payload.dll";
            if (args.Length > 4) IMAGE_BASE = Convert.ToUInt32(args[4].Replace("0x", ""), 16);
            File.WriteAllBytes(outDll, BuildLoader(st, payload));
            Console.WriteLine("wrote " + outDll + " (" + new FileInfo(outDll).Length + " bytes) base=0x" + IMAGE_BASE.ToString("X8"));
            return;
        }

        string outPath = args.Length > 0 ? args[0] : "Mod.dll";
        string statusPath = args.Length > 1 ? args[1] : @"H:\SteamLibrary\steamapps\common\Tale of Wuxia\Mod\logs\native.txt";
        if (args.Length > 2) IMAGE_BASE = Convert.ToUInt32(args[2].Replace("0x", ""), 16);
        string payloadPath = args.Length > 3 ? args[3] : @"H:\SteamLibrary\steamapps\common\Tale of Wuxia\Mod\payload\Payload.dll";
        string hookPath = args.Length > 4 ? args[4] : @"H:\SteamLibrary\steamapps\common\Tale of Wuxia\ModHook.dll";

        File.WriteAllBytes(outPath, Build(statusPath, payloadPath, hookPath));
        Console.WriteLine("wrote " + outPath + " (" + new FileInfo(outPath).Length + " bytes) base=0x" + IMAGE_BASE.ToString("X8"));
        Console.WriteLine("hook    " + hookPath);
        Console.WriteLine("payload " + payloadPath);
    }

    static int markerId;

    static void Marker(Builder b)
    {
        string skip = "mk" + (markerId++);
        int pad = b.CallPad(7 * 4);
        b.PushByte(0); b.PushImm(0x80); b.PushByte(2); b.PushByte(0); b.PushByte(3);
        b.PushImm(0x40000000); b.PushVa("szStatus");
        b.CallVa("iat_CreateFileA");
        b.CallUnpad(pad);
        b.MovVarEax("hFile");
        b.CmpVarMinusOne("hFile");
        b.Jz(skip);

        pad = b.CallPad(5 * 4);
        b.PushByte(0); b.PushVa("written"); b.PushByte(8); b.PushVa("status"); b.PushVar("hFile");
        b.CallVa("iat_WriteFile");
        b.CallUnpad(pad);

        pad = b.CallPad(1 * 4);
        b.PushVar("hFile");
        b.CallVa("iat_CloseHandle");
        b.CallUnpad(pad);

        b.Label(skip);
    }

    static void Step(Builder b, byte step) { b.SetStatus(step); Marker(b); }

    static byte[] Build(string statusPath, string payloadPath, string hookPath)
    {
        Builder b = new Builder();

        // DllMain returns immediately. Doing LoadLibrary(mono.dll) here would run under
        // the loader lock and deadlock the game startup; the chain lives in the export.
        b.Label("dllmain");
        b.MovEax(1);
        b.RetN(12);

        b.Label("entry");
        int entryOff = b.Here;
        b.Prologue();
        b.IncCallCount();
        Step(b, 0);

        // 1. load the original hook DLL (its DllMain installs the bundle hook)
        int pad = b.CallPad(1 * 4);
        b.PushVa("szHook");
        b.CallVa("iat_LoadLibraryA");
        b.CallUnpad(pad);
        b.MovVarEax("hHook");
        Step(b, 1);
        b.TestEax();
        b.Jz("err1");

        // 2. call the original entry point if it exports one
        pad = b.CallPad(2 * 4);
        b.PushVa("szHelloWorld");
        b.PushVar("hHook");
        b.CallVa("iat_GetProcAddress");
        b.CallUnpad(pad);
        b.MovVarEax("pHelloWorld");
        b.TestEax();
        b.Jz("skiphello");
        b.CallVa("pHelloWorld");
        b.Label("skiphello");
        Step(b, 2);

        // 3. mono.dll + embedding API
        pad = b.CallPad(1 * 4);
        b.PushVa("szMono");
        b.CallVa("iat_LoadLibraryA");
        b.CallUnpad(pad);
        b.MovVarEax("hMono");
        b.TestEax();
        b.Jz("err3");
        Step(b, 3);

        Api(b, "apiDomainGet", "pDomainGet");
        Api(b, "apiDomainAsmOpen", "pDomainAsmOpen");
        Api(b, "apiAsmGetImage", "pAsmGetImage");
        Api(b, "apiClassFromName", "pClassFromName");
        Api(b, "apiMethodFromName", "pMethodFromName");
        Api(b, "apiRuntimeInvoke", "pRuntimeInvoke");
        Step(b, 4);

        b.CallVa("pDomainGet");
        b.MovVarEax("domain");
        Step(b, 5);
        b.TestEax();
        b.Jz("err5");

        pad = b.CallPad(2 * 4);
        b.PushVa("szPayload");
        b.PushVar("domain");
        b.CallVa("pDomainAsmOpen");
        b.CallUnpad(pad);
        b.MovVarEax("assembly");
        Step(b, 6);
        b.TestEax();
        b.Jz("err6");

        pad = b.CallPad(1 * 4);
        b.PushVar("assembly");
        b.CallVa("pAsmGetImage");
        b.CallUnpad(pad);
        b.MovVarEax("image");
        b.TestEax();
        b.Jz("err6");

        pad = b.CallPad(3 * 4);
        b.PushVa("szClassName"); b.PushVa("szNamespace"); b.PushVar("image");
        b.CallVa("pClassFromName");
        b.CallUnpad(pad);
        b.MovVarEax("klass");
        Step(b, 7);
        b.TestEax();
        b.Jz("err6");

        pad = b.CallPad(3 * 4);
        b.PushByte(0); b.PushVa("szMethod"); b.PushVar("klass");
        b.CallVa("pMethodFromName");
        b.CallUnpad(pad);
        b.MovVarEax("method");
        b.TestEax();
        b.Jz("err6");

        pad = b.CallPad(4 * 4);
        b.PushVa("exc"); b.PushByte(0); b.PushByte(0); b.PushVar("method");
        b.CallVa("pRuntimeInvoke");
        b.CallUnpad(pad);
        Step(b, 8);
        b.Jmp("done");

        b.Label("err1"); Step(b, 21); b.Jmp("done");
        b.Label("err3"); Step(b, 23); b.Jmp("done");
        b.Label("err5"); Step(b, 25); b.Jmp("done");
        b.Label("err6"); Step(b, 26); b.Jmp("done");

        b.Label("done");
        b.Epilogue();
        b.Ret0();

        // ---- data ----
        b.DataStr("szHook", hookPath);
        b.DataStr("szHelloWorld", "_HelloWorld@0");
        b.DataStr("szMono", "mono.dll");
        b.DataStr("szPayload", payloadPath);
        b.DataStr("szNamespace", "Payload");
        b.DataStr("szClassName", "Bootstrap");
        b.DataStr("szMethod", "Run");
        b.DataStr("szStatus", statusPath);
        b.DataStr("apiDomainGet", "mono_domain_get");
        b.DataStr("apiDomainAsmOpen", "mono_domain_assembly_open");
        b.DataStr("apiAsmGetImage", "mono_assembly_get_image");
        b.DataStr("apiClassFromName", "mono_class_from_name");
        b.DataStr("apiMethodFromName", "mono_class_get_method_from_name");
        b.DataStr("apiRuntimeInvoke", "mono_runtime_invoke");

        b.DataDword("status");
        b.DataDword("callCount");
        b.DataDword("written");
        b.DataDword("hFile");
        b.DataDword("hHook");
        b.DataDword("hMono");
        b.DataDword("pHelloWorld");
        b.DataDword("domain");
        b.DataDword("assembly");
        b.DataDword("image");
        b.DataDword("klass");
        b.DataDword("method");
        b.DataDword("exc");
        b.DataDword("pDomainGet");
        b.DataDword("pDomainAsmOpen");
        b.DataDword("pAsmGetImage");
        b.DataDword("pClassFromName");
        b.DataDword("pMethodFromName");
        b.DataDword("pRuntimeInvoke");

        // ---- imports ----
        b.Align(4);
        b.DataLabel("ilt");
        b.DwordRvaFix("hn_LoadLibraryA"); b.DwordRvaFix("hn_GetProcAddress");
        b.DwordRvaFix("hn_CreateFileA");  b.DwordRvaFix("hn_WriteFile");
        b.DwordRvaFix("hn_CloseHandle");
        b.Dword(0);

        b.Align(4);
        uint iat = b.Rva();
        b.Data["iat"] = iat;
        b.Data["iat_LoadLibraryA"] = iat + 0;
        b.Data["iat_GetProcAddress"] = iat + 4;
        b.Data["iat_CreateFileA"] = iat + 8;
        b.Data["iat_WriteFile"] = iat + 12;
        b.Data["iat_CloseHandle"] = iat + 16;
        b.DwordRvaFix("hn_LoadLibraryA"); b.DwordRvaFix("hn_GetProcAddress");
        b.DwordRvaFix("hn_CreateFileA");  b.DwordRvaFix("hn_WriteFile");
        b.DwordRvaFix("hn_CloseHandle");
        b.Dword(0);

        HintName(b, "hn_LoadLibraryA", "LoadLibraryA");
        HintName(b, "hn_GetProcAddress", "GetProcAddress");
        HintName(b, "hn_CreateFileA", "CreateFileA");
        HintName(b, "hn_WriteFile", "WriteFile");
        HintName(b, "hn_CloseHandle", "CloseHandle");

        b.DataStr("dllname", "kernel32.dll");

        b.Align(4);
        b.DataLabel("impdesc");
        b.DwordRvaFix("ilt"); b.Dword(0); b.Dword(0); b.DwordRvaFix("dllname"); b.DwordRvaFix("iat");
        for (int i = 0; i < 5; i++) b.Dword(0);

        // ---- export ----
        b.Align(4);
        int expDir = b.Here;
        b.Data["expdir"] = b.Rva();
        for (int i = 0; i < 10; i++) b.Dword(0);

        b.DataStr("expmodname", "Mod.dll");

        b.Align(4);
        b.Data["expfuncs"] = b.Rva();
        b.Dword((uint)(SECTION_RVA + entryOff));

        b.Align(4);
        b.Data["expnames"] = b.Rva();
        b.DwordRvaFix("expfuncname");

        b.Align(4);
        b.Data["expords"] = b.Rva();
        b.Emit(0x00, 0x00);

        b.DataStr("expfuncname", "_HelloWorld@0");

        b.Resolve();

        Patch32(b.Code, expDir + 12, b.Data["expmodname"]);
        Patch32(b.Code, expDir + 16, 1);
        Patch32(b.Code, expDir + 20, 1);
        Patch32(b.Code, expDir + 24, 1);
        Patch32(b.Code, expDir + 28, b.Data["expfuncs"]);
        Patch32(b.Code, expDir + 32, b.Data["expnames"]);
        Patch32(b.Code, expDir + 36, b.Data["expords"]);

        // ---- relocations ----
        b.Align(4);
        int relocOff = b.Here;
        int n = b.Relocs.Count;
        int blockSize = (8 + 2 * n + 3) / 4 * 4;
        b.Dword(SECTION_RVA);
        b.Emit((byte)(blockSize & 0xFF), (byte)(blockSize >> 8));
        foreach (int off in b.Relocs)
        {
            uint e = (uint)((3 << 12) | (off & 0xFFF));
            b.Emit((byte)e, (byte)(e >> 8));
        }
        while (b.Here < relocOff + blockSize) b.Emit(0);

        uint sectionSize = (uint)b.Here;
        int rawSize = AlignUp((int)sectionSize, (int)FILE_ALIGN);
        byte[] section = new byte[rawSize];
        b.Code.CopyTo(0, section, 0, b.Code.Count);

        byte[] headers = Headers(sectionSize, rawSize, b.Data["expdir"], 40u, b.Data["impdesc"], 40u,
            (uint)(SECTION_RVA + relocOff), (uint)blockSize, SECTION_RVA);

        byte[] file = new byte[headers.Length + rawSize];
        headers.CopyTo(file, 0);
        section.CopyTo(file, headers.Length);
        return file;
    }

    static readonly string[] D3D9_EXPORTS = new string[] {
        "D3DPERF_BeginEvent", "D3DPERF_EndEvent", "D3DPERF_GetStatus", "D3DPERF_QueryRepeatFrame",
        "D3DPERF_SetMarker", "D3DPERF_SetOptions", "D3DPERF_SetRegion", "DebugSetLevel",
        "DebugSetMute", "Direct3D9EnableMaximizedWindowedModeShim", "Direct3DCreate9",
        "Direct3DCreate9Ex", "Direct3DCreate9On12", "Direct3DCreate9On12Ex",
        "Direct3DShaderValidatorCreate9", "PSGPError", "PSGPSampleTexture"
    };

    // d3d9.dll proxy: the game always loads it early (it renders with Direct3D 9), so it
    // is a safe bootstrap slot that does not touch the game's own Mod.dll hook.
    //  - every d3d9 export is forwarded to the real system DLL (absolute path, so the
    //    forwarder can never resolve back to us)
    //  - DllMain starts a worker thread that waits for mono.dll and then loads
    //    Payload.dll :: Payload.Bootstrap.Run()
    static byte[] BuildLoader(string statusPath, string payloadPath)
    {
        const string SYS = @"C:\Windows\SysWOW64\d3d9.dll.";
        Builder b = new Builder();

        // ---------- DllMain ----------
        b.Label("entry");
        b.Prologue();
        b.IncCallCount();
        Step(b, 0);
        // if (fdwReason != DLL_PROCESS_ATTACH) return TRUE;
        b.Emit(0x83, 0x7D, 0x0C, 0x01);   // cmp dword [ebp+12], 1
        b.Jnz("attach_skip");
        int pad = b.CallPad(6 * 4);
        b.PushImm(0);                       // lpThreadId
        b.PushImm(0);                       // dwCreationFlags
        b.PushImm(0);                       // lpParameter
        b.PushCodeVa("worker");             // lpStartAddress
        b.PushImm(0);                       // dwStackSize
        b.PushImm(0);                       // lpThreadAttributes
        b.CallVa("iat_CreateThread");
        b.CallUnpad(pad);
        b.MovVarEax("hThread");
        b.TestEax();
        b.Jz("err1");
        Step(b, 1);
        b.Label("attach_skip");
        b.Epilogue();
        b.MovEax(1);
        b.RetN(12);

        // ---------- worker thread ----------
        b.Label("worker");
        b.Prologue();
        Step(b, 2);

        pad = b.CallPad(1 * 4);
        b.PushImm(3000);
        b.CallVa("iat_Sleep");
        b.CallUnpad(pad);

        b.Label("poll");
        pad = b.CallPad(1 * 4);
        b.PushVa("szMono");
        b.CallVa("iat_GetModuleHandleA");
        b.CallUnpad(pad);
        b.TestEax();
        b.Jnz("mono_ready");
        pad = b.CallPad(1 * 4);
        b.PushImm(500);
        b.CallVa("iat_Sleep");
        b.CallUnpad(pad);
        b.IncVar("ticks");
        b.CmpVarImm("ticks", 120);
        b.Jl("poll");
        b.Jmp("err9");

        b.Label("mono_ready");
        pad = b.CallPad(1 * 4);
        b.PushVa("szMono");
        b.CallVa("iat_LoadLibraryA");
        b.CallUnpad(pad);
        b.MovVarEax("hMono");
        b.TestEax();
        b.Jz("err3");
        Step(b, 3);

        Api(b, "apiDomainGet", "pDomainGet");
        Api(b, "apiDomainAsmOpen", "pDomainAsmOpen");
        Api(b, "apiAsmGetImage", "pAsmGetImage");
        Api(b, "apiClassFromName", "pClassFromName");
        Api(b, "apiMethodFromName", "pMethodFromName");
        Api(b, "apiRuntimeInvoke", "pRuntimeInvoke");
        Step(b, 4);

        b.CallVa("pDomainGet");
        b.MovVarEax("domain");
        Step(b, 5);
        b.TestEax();
        b.Jz("err5");

        pad = b.CallPad(2 * 4);
        b.PushVa("szPayload");
        b.PushVar("domain");
        b.CallVa("pDomainAsmOpen");
        b.CallUnpad(pad);
        b.MovVarEax("assembly");
        Step(b, 6);
        b.TestEax();
        b.Jz("err6");

        pad = b.CallPad(1 * 4);
        b.PushVar("assembly");
        b.CallVa("pAsmGetImage");
        b.CallUnpad(pad);
        b.MovVarEax("image");
        b.TestEax();
        b.Jz("err6");

        pad = b.CallPad(3 * 4);
        b.PushVa("szClassName"); b.PushVa("szNamespace"); b.PushVar("image");
        b.CallVa("pClassFromName");
        b.CallUnpad(pad);
        b.MovVarEax("klass");
        Step(b, 7);
        b.TestEax();
        b.Jz("err6");

        pad = b.CallPad(3 * 4);
        b.PushByte(0); b.PushVa("szMethod"); b.PushVar("klass");
        b.CallVa("pMethodFromName");
        b.CallUnpad(pad);
        b.MovVarEax("method");
        b.TestEax();
        b.Jz("err6");

        pad = b.CallPad(4 * 4);
        b.PushVa("exc"); b.PushByte(0); b.PushByte(0); b.PushVar("method");
        b.CallVa("pRuntimeInvoke");
        b.CallUnpad(pad);
        Step(b, 8);
        b.Jmp("done");

        b.Label("err1"); Step(b, 21); b.Jmp("done");
        b.Label("err3"); Step(b, 23); b.Jmp("done");
        b.Label("err5"); Step(b, 25); b.Jmp("done");
        b.Label("err6"); Step(b, 26); b.Jmp("done");
        b.Label("err9"); Step(b, 29); b.Jmp("done");

        b.Label("done");
        b.Epilogue();
        b.MovEax(0);
        b.RetN(4);

        // ---------- data ----------
        b.DataStr("szMono", "mono.dll");
        b.DataStr("szPayload", payloadPath);
        b.DataStr("szNamespace", "Payload");
        b.DataStr("szClassName", "Bootstrap");
        b.DataStr("szMethod", "Run");
        b.DataStr("szStatus", statusPath);
        b.DataStr("apiDomainGet", "mono_domain_get");
        b.DataStr("apiDomainAsmOpen", "mono_domain_assembly_open");
        b.DataStr("apiAsmGetImage", "mono_assembly_get_image");
        b.DataStr("apiClassFromName", "mono_class_from_name");
        b.DataStr("apiMethodFromName", "mono_class_get_method_from_name");
        b.DataStr("apiRuntimeInvoke", "mono_runtime_invoke");

        b.DataDword("status");
        b.DataDword("callCount");
        b.DataDword("written");
        b.DataDword("hFile");
        b.DataDword("hThread");
        b.DataDword("hMono");
        b.DataDword("domain");
        b.DataDword("assembly");
        b.DataDword("image");
        b.DataDword("klass");
        b.DataDword("method");
        b.DataDword("exc");
        b.DataDword("ticks");
        b.DataDword("pDomainGet");
        b.DataDword("pDomainAsmOpen");
        b.DataDword("pAsmGetImage");
        b.DataDword("pClassFromName");
        b.DataDword("pMethodFromName");
        b.DataDword("pRuntimeInvoke");

        // import names
        b.Align(4);
        b.DataLabel("ilt");
        b.DwordRvaFix("hn_LoadLibraryA"); b.DwordRvaFix("hn_GetProcAddress");
        b.DwordRvaFix("hn_CreateFileA");  b.DwordRvaFix("hn_WriteFile");
        b.DwordRvaFix("hn_CloseHandle");  b.DwordRvaFix("hn_CreateThread");
        b.DwordRvaFix("hn_Sleep");        b.DwordRvaFix("hn_GetModuleHandleA");
        b.Dword(0);

        b.Align(4);
        uint iat = b.Rva();
        b.Data["iat"] = iat;
        b.Data["iat_LoadLibraryA"] = iat + 0;
        b.Data["iat_GetProcAddress"] = iat + 4;
        b.Data["iat_CreateFileA"] = iat + 8;
        b.Data["iat_WriteFile"] = iat + 12;
        b.Data["iat_CloseHandle"] = iat + 16;
        b.Data["iat_CreateThread"] = iat + 20;
        b.Data["iat_Sleep"] = iat + 24;
        b.Data["iat_GetModuleHandleA"] = iat + 28;
        b.DwordRvaFix("hn_LoadLibraryA"); b.DwordRvaFix("hn_GetProcAddress");
        b.DwordRvaFix("hn_CreateFileA");  b.DwordRvaFix("hn_WriteFile");
        b.DwordRvaFix("hn_CloseHandle");  b.DwordRvaFix("hn_CreateThread");
        b.DwordRvaFix("hn_Sleep");        b.DwordRvaFix("hn_GetModuleHandleA");
        b.Dword(0);

        HintName(b, "hn_LoadLibraryA", "LoadLibraryA");
        HintName(b, "hn_GetProcAddress", "GetProcAddress");
        HintName(b, "hn_CreateFileA", "CreateFileA");
        HintName(b, "hn_WriteFile", "WriteFile");
        HintName(b, "hn_CloseHandle", "CloseHandle");
        HintName(b, "hn_CreateThread", "CreateThread");
        HintName(b, "hn_Sleep", "Sleep");
        HintName(b, "hn_GetModuleHandleA", "GetModuleHandleA");
        b.DataStr("dllname", "kernel32.dll");

        b.Align(4);
        b.DataLabel("impdesc");
        b.DwordRvaFix("ilt"); b.Dword(0); b.Dword(0); b.DwordRvaFix("dllname"); b.DwordRvaFix("iat");
        for (int i = 0; i < 5; i++) b.Dword(0);

        // ---------- export: forwarders to the real d3d9.dll ----------
        b.Align(4);
        int expDir = b.Here;
        b.Data["expdir"] = b.Rva();
        for (int i = 0; i < 10; i++) b.Dword(0);

        b.DataStr("expmodname", "d3d9.dll");

        b.Align(4);
        b.Data["expfuncs"] = b.Rva();
        foreach (string n in D3D9_EXPORTS) b.DwordRvaFix("fw_" + n);

        b.Align(4);
        b.Data["expnames"] = b.Rva();
        foreach (string n in D3D9_EXPORTS) b.DwordRvaFix("en_" + n);

        b.Align(4);
        b.Data["expords"] = b.Rva();
        for (int i = 0; i < D3D9_EXPORTS.Length; i++) b.Emit((byte)i, 0);

        // name strings then forwarder strings (forwarder RVAs must live inside the
        // export directory range, which is what the loader tests for)
        foreach (string n in D3D9_EXPORTS) b.DataStr("en_" + n, n);
        int fwStart = b.Here;
        foreach (string n in D3D9_EXPORTS) b.DataStr("fw_" + n, SYS + n);
        int fwEnd = b.Here;

        b.Resolve();
        b.ResolveAbs();

        uint expSize = (uint)(b.Rva() - b.Data["expdir"]);
        Patch32(b.Code, expDir + 12, b.Data["expmodname"]);
        Patch32(b.Code, expDir + 16, 1);
        Patch32(b.Code, expDir + 20, (uint)D3D9_EXPORTS.Length);
        Patch32(b.Code, expDir + 24, (uint)D3D9_EXPORTS.Length);
        Patch32(b.Code, expDir + 28, b.Data["expfuncs"]);
        Patch32(b.Code, expDir + 32, b.Data["expnames"]);
        Patch32(b.Code, expDir + 36, b.Data["expords"]);
        Patch32(b.Code, expDir + 4, expSize);

        // ---------- relocations ----------
        b.Align(4);
        int relocOff = b.Here;
        int n2 = b.Relocs.Count;
        int blockSize = (8 + 2 * n2 + 3) / 4 * 4;
        b.Dword(SECTION_RVA);
        b.Emit((byte)(blockSize & 0xFF), (byte)(blockSize >> 8));
        foreach (int off in b.Relocs)
        {
            uint e = (uint)((3 << 12) | (off & 0xFFF));
            b.Emit((byte)e, (byte)(e >> 8));
        }
        while (b.Here < relocOff + blockSize) b.Emit(0);

        uint sectionSize = (uint)b.Here;
        int rawSize = AlignUp((int)sectionSize, (int)FILE_ALIGN);
        byte[] section = new byte[rawSize];
        b.Code.CopyTo(0, section, 0, b.Code.Count);

        byte[] headers = Headers(sectionSize, rawSize, b.Data["expdir"], expSize, b.Data["impdesc"], 40u,
            (uint)(SECTION_RVA + relocOff), (uint)blockSize, SECTION_RVA);

        byte[] file = new byte[headers.Length + rawSize];
        headers.CopyTo(file, 0);
        section.CopyTo(file, headers.Length);
        return file;
    }

    static void Api(Builder b, string apiLabel, string slot)
    {
        int pad = b.CallPad(2 * 4);
        b.PushVa(apiLabel);
        b.PushVar("hMono");
        b.CallVa("iat_GetProcAddress");
        b.CallUnpad(pad);
        b.MovVarEax(slot);
        b.TestEax();
        b.Jz("err3");
    }

    static void HintName(Builder b, string label, string name)
    {
        b.Align(2);
        b.Data[label] = b.Rva();
        b.Emit(0x00, 0x00);
        b.Str(name);
    }

    static void Patch32(List<byte> buf, int at, uint v)
    {
        buf[at] = (byte)v; buf[at + 1] = (byte)(v >> 8);
        buf[at + 2] = (byte)(v >> 16); buf[at + 3] = (byte)(v >> 24);
    }
    static void Patch16(byte[] buf, int at, ushort v) { buf[at] = (byte)v; buf[at + 1] = (byte)(v >> 8); }
    static void Patch32(byte[] buf, int at, uint v)
    {
        buf[at] = (byte)v; buf[at + 1] = (byte)(v >> 8);
        buf[at + 2] = (byte)(v >> 16); buf[at + 3] = (byte)(v >> 24);
    }
    static int AlignUp(int v, int a) { return (v + a - 1) / a * a; }

    static byte[] Headers(uint sectionSize, int rawSize, uint expRva, uint expSize,
        uint impRva, uint impSize, uint relRva, uint relSize, uint entryRva)
    {
        const int pe = 0x80;
        const int optHdr = 0xE0;
        int headersSize = AlignUp(pe + 4 + 20 + optHdr + 40, (int)FILE_ALIGN);
        byte[] h = new byte[headersSize];

        h[0] = 0x4D; h[1] = 0x5A; h[0x3C] = (byte)pe;
        h[pe] = 0x50; h[pe + 1] = 0x45;
        Patch16(h, pe + 4, 0x014C);
        Patch16(h, pe + 6, 1);
        Patch16(h, pe + 20, (ushort)optHdr);
        Patch16(h, pe + 22, 0x2102);

        int o = pe + 24;
        Patch16(h, o + 0, 0x10B);
        h[o + 2] = 8;
        Patch32(h, o + 4, sectionSize);
        Patch32(h, o + 20, entryRva);
        Patch32(h, o + 24, SECTION_RVA);
        Patch32(h, o + 28, IMAGE_BASE);
        Patch32(h, o + 32, SECTION_ALIGN);
        Patch32(h, o + 36, FILE_ALIGN);
        Patch16(h, o + 40, 4);
        Patch16(h, o + 48, 4);
        Patch32(h, o + 56, (uint)(SECTION_RVA + AlignUp((int)sectionSize, (int)SECTION_ALIGN)));
        Patch32(h, o + 60, (uint)headersSize);
        Patch16(h, o + 68, 2);
        Patch16(h, o + 70, 0x0040);
        Patch32(h, o + 72, 0x100000);
        Patch32(h, o + 76, 0x1000);
        Patch32(h, o + 80, 0x100000);
        Patch32(h, o + 84, 0x1000);
        Patch32(h, o + 92, 16);

        int dd = o + 96;
        Patch32(h, dd + 0, expRva); Patch32(h, dd + 4, expSize);
        Patch32(h, dd + 8, impRva); Patch32(h, dd + 12, impSize);
        Patch32(h, dd + 40, relRva); Patch32(h, dd + 44, relSize);

        int s = o + optHdr;
        byte[] nm = Encoding.ASCII.GetBytes(".text");
        Array.Copy(nm, 0, h, s, nm.Length);
        Patch32(h, s + 8, sectionSize);
        Patch32(h, s + 12, SECTION_RVA);
        Patch32(h, s + 16, (uint)rawSize);
        Patch32(h, s + 20, (uint)headersSize);
        Patch32(h, s + 36, 0xE00000E0);
        return h;
    }
}








