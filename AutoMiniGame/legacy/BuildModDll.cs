// BuildModDll.cs - assembles the native entry DLL the game loads (Mod.dll).
//
// The game resolves the single export `_HelloWorld@0` from Mod.dll once, early in
// startup. Calling into Mono synchronously from there corrupts the game's own
// asset-bundle loading (it renders black), so the stub only *prepares* at that
// point and defers the managed bootstrap to a worker thread:
//
//     entry        : load mono.dll, resolve the embedding API, remember the domain
//     worker thread: sleep, mono_thread_attach, open Payload.dll, invoke Run()
//
// Diagnostics: every stage writes 8 bytes to Mod\logs\native.txt
//     [0..3] = last step reached, [4..7] = call counter
//     0 entry   1 mono loaded   2 api resolved   3 domain   4 thread created
//     5 thread   6 slept        7 attached       8 assembly 9 class  10 invoke
//
// Calling convention: Mono's embedding API is stdcall on 32-bit Windows
// (verified with tools\mono-probe\Probe.exe, whose P/Invoke default is stdcall).
// All calls keep esp 16-byte aligned, which Mono's JIT requires.
//
// Build: csc.exe /platform:x86 /out:BuildModDll.exe BuildModDll.cs
// Usage: BuildModDll.exe <out.dll> <statusPath> [imageBaseHex] [payloadPath] [delayMs]
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

static class BuildModDll
{
    static uint IMAGE_BASE = 0x61A00000;
    const uint SECTION_RVA = 0x1000;
    const uint SECTION_ALIGN = 0x1000;
    const uint FILE_ALIGN = 0x200;

    enum Fix { VaDword, RvaDword, Rel32, CodeVa }

    class Builder
    {
        public List<byte> Code = new List<byte>();
        readonly List<int> fixAt = new List<int>();
        readonly List<string> fixLabel = new List<string>();
        readonly List<Fix> fixKind = new List<Fix>();
        public readonly Dictionary<string, uint> Data = new Dictionary<string, uint>();
        public readonly Dictionary<string, int> CodeLabels = new Dictionary<string, int>();
        public readonly List<int> Relocs = new List<int>();

        public int Here { get { return Code.Count; } }
        public void Emit(params byte[] b) { Code.AddRange(b); }
        public void Dword(uint v) { Emit((byte)v, (byte)(v >> 8), (byte)(v >> 16), (byte)(v >> 24)); }
        public void Str(string s) { Code.AddRange(Encoding.ASCII.GetBytes(s)); Code.Add(0); }
        public void Align(int n) { while (Code.Count % n != 0) Code.Add(0); }
        public uint Rva() { return (uint)(SECTION_RVA + Code.Count); }

        void Fixup(string label, Fix kind) { fixAt.Add(Code.Count - 4); fixLabel.Add(label); fixKind.Add(kind); }
        public void DwordRva(string label) { Dword(0); Fixup(label, Fix.RvaDword); }
        public void DwordVa(string label) { Dword(0); Fixup(label, Fix.VaDword); Relocs.Add(Code.Count - 4); }

        public void Label(string n) { CodeLabels[n] = Code.Count; }
        public void PushImm(uint v) { Emit(0x68); Dword(v); }
        public void PushByte(byte v) { Emit(0x6A, v); }
        public void PushVa(string d) { Emit(0x68); DwordVa(d); }
        public void PushVar(string d) { Emit(0xFF, 0x35); DwordVa(d); }
        public void PushCodeVa(string label) { Emit(0x68); Dword(0); Fixup(label, Fix.CodeVa); Relocs.Add(Code.Count - 4); }
        public void CallVa(string d) { Emit(0xFF, 0x15); DwordVa(d); }
        public void MovVarEax(string d) { Emit(0xA3); DwordVa(d); }
        public void TestEax() { Emit(0x85, 0xC0); }
        public void CmpVarMinusOne(string d) { Emit(0x83, 0x3D); DwordVa(d); Emit(0xFF); }
        public void SetStatus(byte v) { Emit(0xC6, 0x05); DwordVa("status"); Emit(v); }
        public void IncCallCount() { Emit(0xFF, 0x05); DwordVa("callCount"); }
        public void Jz(string l) { Emit(0x0F, 0x84); Dword(0); Fixup(l, Fix.Rel32); }
        public void Jmp(string l) { Emit(0xE9); Dword(0); Fixup(l, Fix.Rel32); }

        // frame with 16-byte stack alignment
        public void Prologue()
        {
            Emit(0x55);                 // push ebp
            Emit(0x8B, 0xEC);           // mov  ebp, esp
            Emit(0x53, 0x56, 0x57);     // push ebx, esi, edi
            Emit(0x83, 0xE4, 0xF0);     // and  esp, -16
            Emit(0x83, 0xEC, 0x20);     // sub  esp, 32
        }
        public void Epilogue()
        {
            Emit(0x8D, 0x65, 0xF4);     // lea esp, [ebp-12]
            Emit(0x5F, 0x5E, 0x5B);     // pop edi, esi, ebx
            Emit(0x5D);                 // pop ebp
        }
        public void Ret0() { Emit(0xC2, 0x00, 0x00); }
        public void Ret() { Emit(0xC3); }
        public void RetN(ushort bytes) { Emit(0xC2, (byte)bytes, (byte)(bytes >> 8)); }

        public int CallPad(int argBytes)
        {
            int pad = (16 - (argBytes % 16)) % 16;
            if (pad > 0) Emit(0x83, 0xEC, (byte)pad);
            return pad;
        }
        public void CallUnpad(int pad)
        {
            if (pad > 0) Emit(0x83, 0xC4, (byte)pad);
        }

        public void DataLabel(string name) { Align(4); Data[name] = Rva(); }
        public void DataStr(string name, string s) { Align(4); Data[name] = Rva(); Str(s); }
        public void DataDword(string name) { Align(4); Data[name] = Rva(); Dword(0); }

        public void Resolve()
        {
            for (int i = 0; i < fixAt.Count; i++)
            {
                int at = fixAt[i];
                if (fixKind[i] == Fix.Rel32)
                {
                    int target;
                    if (!CodeLabels.TryGetValue(fixLabel[i], out target)) throw new Exception("unresolved code label " + fixLabel[i]);
                    int rel = target - (at + 4);
                    Code[at] = (byte)rel; Code[at + 1] = (byte)(rel >> 8);
                    Code[at + 2] = (byte)(rel >> 16); Code[at + 3] = (byte)(rel >> 24);
                    continue;
                }
                uint v;
                if (fixKind[i] == Fix.CodeVa)
                {
                    int off;
                    if (!CodeLabels.TryGetValue(fixLabel[i], out off)) throw new Exception("unresolved code label " + fixLabel[i]);
                    v = SECTION_RVA + (uint)off;
                }
                else if (!Data.TryGetValue(fixLabel[i], out v)) throw new Exception("unresolved data label " + fixLabel[i]);

                if (fixKind[i] == Fix.VaDword || fixKind[i] == Fix.CodeVa) v += IMAGE_BASE;
                Code[at] = (byte)v; Code[at + 1] = (byte)(v >> 8);
                Code[at + 2] = (byte)(v >> 16); Code[at + 3] = (byte)(v >> 24);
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
                string dir = Path.GetDirectoryName(typeof(BuildModDll).Assembly.Location);
                File.WriteAllText(Path.Combine(dir, "builder-error.txt"), e.GetType().FullName + ": " + e.Message + "\n" + e.StackTrace);
            }
            catch { }
            Environment.Exit(9);
        }
    }

    static void MainInner(string[] args)
    {
        string outPath = args.Length > 0 ? args[0] : "Mod.dll";
        string statusPath = args.Length > 1 ? args[1] : @"H:\SteamLibrary\steamapps\common\Tale of Wuxia\Mod\logs\native.txt";
        if (args.Length > 2) IMAGE_BASE = Convert.ToUInt32(args[2].Replace("0x", ""), 16);
        string payloadPath = args.Length > 3 ? args[3] : @"H:\SteamLibrary\steamapps\common\Tale of Wuxia\Mod\payload\Payload.dll";
        uint delayMs = args.Length > 4 ? Convert.ToUInt32(args[4]) : 12000;
        bool minimalThread = args.Length > 5 && args[5] == "minimal";

        File.WriteAllBytes(outPath, Build(statusPath, payloadPath, delayMs, minimalThread));
        Console.WriteLine("wrote " + outPath + " (" + new FileInfo(outPath).Length + " bytes) base=0x" + IMAGE_BASE.ToString("X8") + " delay=" + delayMs + "ms");
    }

    static int markerId;

    // write {status, callCount} (8 bytes from &status) to the status file
    static void Marker(Builder b)
    {
        string skip = "mkskip" + (markerId++);

        int pad = b.CallPad(7 * 4);
        b.PushByte(0);
        b.PushImm(0x80);
        b.PushByte(2);                 // CREATE_ALWAYS
        b.PushByte(0);
        b.PushByte(3);
        b.PushImm(0x40000000);
        b.PushVa("szStatus");
        b.CallVa("iat_CreateFileA");
        b.CallUnpad(pad);
        b.MovVarEax("hFile");
        b.CmpVarMinusOne("hFile");
        b.Jz(skip);

        pad = b.CallPad(5 * 4);
        b.PushByte(0);
        b.PushVa("written");
        b.PushByte(8);
        b.PushVa("status");
        b.PushVar("hFile");
        b.CallVa("iat_WriteFile");
        b.CallUnpad(pad);

        pad = b.CallPad(1 * 4);
        b.PushVar("hFile");
        b.CallVa("iat_CloseHandle");
        b.CallUnpad(pad);

        b.Label(skip);
    }

    static void Step(Builder b, byte step)
    {
        b.SetStatus(step);
        Marker(b);
    }

    static void Api(Builder b, string apiLabel, string slot, string failLabel)
    {
        int pad = b.CallPad(2 * 4);
        b.PushVa(apiLabel);
        b.PushVar("hMono");
        b.CallVa("iat_GetProcAddress");
        b.CallUnpad(pad);
        b.MovVarEax(slot);
        b.TestEax();
        b.Jz(failLabel);
    }

    static byte[] Build(string statusPath, string payloadPath, uint delayMs, bool minimalThread)
    {
        Builder b = new Builder();

        // ---------------- entry (main thread, early startup) ----------------
        b.Label("entry");
        b.Prologue();
        b.IncCallCount();
        Step(b, 0);

        int pad = b.CallPad(1 * 4);
        b.PushVa("szMono");
        b.CallVa("iat_LoadLibraryA");
        b.CallUnpad(pad);
        b.MovVarEax("hMono");
        Step(b, 1);
        b.TestEax();
        b.Jz("err1");

        Api(b, "apiDomainGet", "pDomainGet", "err2");
        Api(b, "apiDomainAsmOpen", "pDomainAsmOpen", "err2");
        Api(b, "apiAsmGetImage", "pAsmGetImage", "err2");
        Api(b, "apiClassFromName", "pClassFromName", "err2");
        Api(b, "apiMethodFromName", "pMethodFromName", "err2");
        Api(b, "apiRuntimeInvoke", "pRuntimeInvoke", "err2");
        Api(b, "apiThreadAttach", "pThreadAttach", "err2");
        Step(b, 2);

        b.CallVa("pDomainGet");
        b.MovVarEax("domain");
        Step(b, 3);
        b.TestEax();
        b.Jz("err3");

        // worker thread so the game finishes loading before we touch Mono's loader
        pad = b.CallPad(6 * 4);
        b.PushByte(0);                    // lpThreadId
        b.PushByte(0);                    // dwCreationFlags
        b.PushCodeVa("threadMain");       // lpStartAddress
        b.PushByte(0);                    // lpParameter
        b.PushByte(0);                    // dwStackSize
        b.PushByte(0);                    // lpThreadAttributes
        b.CallVa("iat_CreateThread");
        b.CallUnpad(pad);
        b.MovVarEax("hThread");
        Step(b, 4);
        b.TestEax();
        b.Jz("err4");
        b.Jmp("done");

        b.Label("err1"); Step(b, 21); b.Jmp("done");
        b.Label("err2"); Step(b, 22); b.Jmp("done");
        b.Label("err3"); Step(b, 23); b.Jmp("done");
        b.Label("err4"); Step(b, 24); b.Jmp("done");

        b.Label("done");
        b.Epilogue();
        b.Ret0();

        // ---------------- worker thread ----------------
        b.Label("threadMain");
        b.Prologue();
        Step(b, 5);

        if (minimalThread) { b.Jmp("tdone"); }

        pad = b.CallPad(1 * 4);
        b.PushImm(delayMs);
        b.CallVa("iat_Sleep");
        b.CallUnpad(pad);
        Step(b, 6);

        pad = b.CallPad(1 * 4);
        b.PushVar("domain");
        b.CallVa("pThreadAttach");
        b.CallUnpad(pad);
        Step(b, 7);
        b.TestEax();
        b.Jz("tdone");

        pad = b.CallPad(2 * 4);
        b.PushVa("szPayload");
        b.PushVar("domain");
        b.CallVa("pDomainAsmOpen");
        b.CallUnpad(pad);
        b.MovVarEax("assembly");
        Step(b, 8);
        b.TestEax();
        b.Jz("tdone");

        pad = b.CallPad(1 * 4);
        b.PushVar("assembly");
        b.CallVa("pAsmGetImage");
        b.CallUnpad(pad);
        b.MovVarEax("image");
        b.TestEax();
        b.Jz("tdone");

        pad = b.CallPad(3 * 4);
        b.PushVa("szClassName");
        b.PushVa("szNamespace");
        b.PushVar("image");
        b.CallVa("pClassFromName");
        b.CallUnpad(pad);
        b.MovVarEax("klass");
        Step(b, 9);
        b.TestEax();
        b.Jz("tdone");

        pad = b.CallPad(3 * 4);
        b.PushByte(0);
        b.PushVa("szMethod");
        b.PushVar("klass");
        b.CallVa("pMethodFromName");
        b.CallUnpad(pad);
        b.MovVarEax("method");
        b.TestEax();
        b.Jz("tdone");

        pad = b.CallPad(4 * 4);
        b.PushVa("exc");
        b.PushByte(0);
        b.PushByte(0);
        b.PushVar("method");
        b.CallVa("pRuntimeInvoke");
        b.CallUnpad(pad);
        Step(b, 10);

        b.Label("tdone");
        b.Epilogue();
        b.RetN(4);

        // ---------------- data ----------------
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
        b.DataStr("apiThreadAttach", "mono_thread_attach");

        b.DataDword("status");
        b.DataDword("callCount");
        b.DataDword("written");
        b.DataDword("hFile");
        b.DataDword("hMono");
        b.DataDword("hThread");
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
        b.DataDword("pThreadAttach");

        // ---------------- imports ----------------
        b.Align(4);
        b.DataLabel("ilt");
        b.DwordRva("hn_LoadLibraryA"); b.DwordRva("hn_GetProcAddress");
        b.DwordRva("hn_CreateFileA");  b.DwordRva("hn_WriteFile");
        b.DwordRva("hn_CloseHandle");  b.DwordRva("hn_CreateThread");
        b.DwordRva("hn_Sleep");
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
        b.DwordRva("hn_LoadLibraryA"); b.DwordRva("hn_GetProcAddress");
        b.DwordRva("hn_CreateFileA");  b.DwordRva("hn_WriteFile");
        b.DwordRva("hn_CloseHandle");  b.DwordRva("hn_CreateThread");
        b.DwordRva("hn_Sleep");
        b.Dword(0);

        HintName(b, "hn_LoadLibraryA", "LoadLibraryA");
        HintName(b, "hn_GetProcAddress", "GetProcAddress");
        HintName(b, "hn_CreateFileA", "CreateFileA");
        HintName(b, "hn_WriteFile", "WriteFile");
        HintName(b, "hn_CloseHandle", "CloseHandle");
        HintName(b, "hn_CreateThread", "CreateThread");
        HintName(b, "hn_Sleep", "Sleep");

        b.DataStr("dllname", "kernel32.dll");

        b.Align(4);
        b.DataLabel("impdesc");
        b.DwordRva("ilt"); b.Dword(0); b.Dword(0); b.DwordRva("dllname"); b.DwordRva("iat");
        for (int i = 0; i < 5; i++) b.Dword(0);

        // ---------------- exports ----------------
        b.Align(4);
        int expDir = b.Here;
        b.Data["expdir"] = b.Rva();
        for (int i = 0; i < 10; i++) b.Dword(0);

        b.DataStr("expmodname", "Mod.dll");

        b.Align(4);
        b.Data["expfuncs"] = b.Rva();
        b.Dword(SECTION_RVA);

        b.Align(4);
        b.Data["expnames"] = b.Rva();
        b.DwordRva("expfuncname");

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

        // ---------------- relocations ----------------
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

        byte[] headers = Headers(sectionSize, rawSize,
            b.Data["expdir"], 40u, b.Data["impdesc"], 40u,
            (uint)(SECTION_RVA + relocOff), (uint)blockSize);

        byte[] file = new byte[headers.Length + rawSize];
        headers.CopyTo(file, 0);
        section.CopyTo(file, headers.Length);
        return file;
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
        uint impRva, uint impSize, uint relRva, uint relSize)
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
        Patch32(h, o + 20, SECTION_RVA);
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



