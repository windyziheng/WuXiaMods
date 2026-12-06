// CryptProbe.cs - recover the AES key the game uses to wrap its data files.
//
// Facts established offline:
//   * All four game assemblies are wrapped and begin with identical bytes,
//     although the plain .NET assemblies in Managed\ share an identical
//     0x80-byte DOS header/stub -> the first 128 bytes of those files are known
//     plaintext, which yields 128 keystream bytes.
//   * File sizes are not multiples of 16 (159507088 % 16 == 8), so the wrapper
//     is a stream mode (CTR/OFB/CFB) with a fixed key, not ECB.
//   * wuxia.exe contains the AES S-box at 0x65AB00, so AES is used.
//
// This tool scans every 16-byte window of the given binaries as an AES-128 key
// candidate and tests the CTR-style hypotheses:
//     E_k(0) == ks0        (counter starts at 0)
//     E_k(1) == ks0        (counter starts at 1)
//     E_k(P0) == C0        (ECB / CBC with zero IV)
//
// Build: csc.exe /platform:x86 /out:CryptProbe.exe CryptProbe.cs
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;

static class CryptProbe
{
    // ---------- AES-128 encryption (standard, validated against RijndaelManaged) ----------

    static readonly byte[] SBOX = new byte[256] {
        0x63,0x7c,0x77,0x7b,0xf2,0x6b,0x6f,0xc5,0x30,0x01,0x67,0x2b,0xfe,0xd7,0xab,0x76,
        0xca,0x82,0xc9,0x7d,0xfa,0x59,0x47,0xf0,0xad,0xd4,0xa2,0xaf,0x9c,0xa4,0x72,0xc0,
        0xb7,0xfd,0x93,0x26,0x36,0x3f,0xf7,0xcc,0x34,0xa5,0xe5,0xf1,0x71,0xd8,0x31,0x15,
        0x04,0xc7,0x23,0xc3,0x18,0x96,0x05,0x9a,0x07,0x12,0x80,0xe2,0xeb,0x27,0xb2,0x75,
        0x09,0x83,0x2c,0x1a,0x1b,0x6e,0x5a,0xa0,0x52,0x3b,0xd6,0xb3,0x29,0xe3,0x2f,0x84,
        0x53,0xd1,0x00,0xed,0x20,0xfc,0xb1,0x5b,0x6a,0xcb,0xbe,0x39,0x4a,0x4c,0x58,0xcf,
        0xd0,0xef,0xaa,0xfb,0x43,0x4d,0x33,0x85,0x45,0xf9,0x02,0x7f,0x50,0x3c,0x9f,0xa8,
        0x51,0xa3,0x40,0x8f,0x92,0x9d,0x38,0xf5,0xbc,0xb6,0xda,0x21,0x10,0xff,0xf3,0xd2,
        0xcd,0x0c,0x13,0xec,0x5f,0x97,0x44,0x17,0xc4,0xa7,0x7e,0x3d,0x64,0x5d,0x19,0x73,
        0x60,0x81,0x4f,0xdc,0x22,0x2a,0x90,0x88,0x46,0xee,0xb8,0x14,0xde,0x5e,0x0b,0xdb,
        0xe0,0x32,0x3a,0x0a,0x49,0x06,0x24,0x5c,0xc2,0xd3,0xac,0x62,0x91,0x95,0xe4,0x79,
        0xe7,0xc8,0x37,0x6d,0x8d,0xd5,0x4e,0xa9,0x6c,0x56,0xf4,0xea,0x65,0x7a,0xae,0x08,
        0xba,0x78,0x25,0x2e,0x1c,0xa6,0xb4,0xc6,0xe8,0xdd,0x74,0x1f,0x4b,0xbd,0x8b,0x8a,
        0x70,0x3e,0xb5,0x66,0x48,0x03,0xf6,0x0e,0x61,0x35,0x57,0xb9,0x86,0xc1,0x1d,0x9e,
        0xe1,0xf8,0x98,0x11,0x69,0xd9,0x8e,0x94,0x9b,0x1e,0x87,0xe9,0xce,0x55,0x28,0xdf,
        0x8c,0xa1,0x89,0x0d,0xbf,0xe6,0x42,0x68,0x41,0x99,0x2d,0x0f,0xb0,0x54,0xbb,0x16
    };
    static readonly byte[] RCON = new byte[11] { 0x00,0x01,0x02,0x04,0x08,0x10,0x20,0x40,0x80,0x1b,0x36 };

    static byte xtime(byte x) { return (byte)((x << 1) ^ ((x & 0x80) != 0 ? 0x1b : 0x00)); }

    static void ExpandKey(byte[] key, byte[] rk) // rk = 176 bytes
    {
        Array.Copy(key, rk, 16);
        byte rcon = 1;
        for (int i = 16; i < 176; i += 4)
        {
            byte t0 = rk[i - 4], t1 = rk[i - 3], t2 = rk[i - 2], t3 = rk[i - 1];
            if (i % 16 == 0)
            {
                byte tmp = t0;
                t0 = (byte)(SBOX[t1] ^ rcon); t1 = SBOX[t2]; t2 = SBOX[t3]; t3 = SBOX[tmp];
                rcon = xtime(rcon);
            }
            rk[i] = (byte)(rk[i - 16] ^ t0);
            rk[i + 1] = (byte)(rk[i - 15] ^ t1);
            rk[i + 2] = (byte)(rk[i - 14] ^ t2);
            rk[i + 3] = (byte)(rk[i - 13] ^ t3);
        }
    }

    // Encrypt one block in place. State is column-major: s[r + 4c].
    static void EncryptBlock(byte[] rk, byte[] inp, byte[] outp)
    {
        byte[] s = new byte[16];
        for (int i = 0; i < 16; i++) s[i] = (byte)(inp[i] ^ rk[i]);

        for (int round = 1; round <= 10; round++)
        {
            // SubBytes + ShiftRows
            byte[] t = new byte[16];
            for (int c = 0; c < 4; c++)
                for (int r = 0; r < 4; r++)
                    t[r + 4 * c] = SBOX[s[r + 4 * ((c + r) & 3)]];
            // MixColumns
            if (round != 10)
            {
                for (int c = 0; c < 4; c++)
                {
                    byte a0 = t[4 * c], a1 = t[4 * c + 1], a2 = t[4 * c + 2], a3 = t[4 * c + 3];
                    s[4 * c]     = (byte)(xtime(a0) ^ (xtime(a1) ^ a1) ^ a2 ^ a3);
                    s[4 * c + 1] = (byte)(a0 ^ xtime(a1) ^ (xtime(a2) ^ a2) ^ a3);
                    s[4 * c + 2] = (byte)(a0 ^ a1 ^ xtime(a2) ^ (xtime(a3) ^ a3));
                    s[4 * c + 3] = (byte)((xtime(a0) ^ a0) ^ a1 ^ a2 ^ xtime(a3));
                }
            }
            else { Array.Copy(t, s, 16); }
            // AddRoundKey
            int off = round * 16;
            for (int i = 0; i < 16; i++) s[i] ^= rk[off + i];
        }
        Array.Copy(s, outp, 16);
    }

    static string Hex(byte[] b)
    {
        char[] c = new char[b.Length * 2];
        const string h = "0123456789ABCDEF";
        for (int i = 0; i < b.Length; i++) { c[2 * i] = h[b[i] >> 4]; c[2 * i + 1] = h[b[i] & 15]; }
        return new string(c);
    }

    static bool Eq(byte[] a, byte[] b)
    {
        for (int i = 0; i < 16; i++) if (a[i] != b[i]) return false;
        return true;
    }

    // ---------- self test ----------

    static bool SelfTest()
    {
        byte[] rk = new byte[176];
        ExpandKey(new byte[16], rk);
        byte[] outp = new byte[16];
        EncryptBlock(rk, new byte[16], outp);
        string got = Hex(outp);
        string want = "66E94BD4EF8A2C3B884CFA59CA342B2E";
        Console.WriteLine("selftest AES-128(0,0) = " + got + "  expected " + want + "  " + (got == want ? "OK" : "FAIL"));

        // cross-check against the framework implementation
        try
        {
            byte[] key = new byte[16];
            for (int i = 0; i < 16; i++) key[i] = (byte)(i * 7 + 3);
            byte[] pt = new byte[16];
            for (int i = 0; i < 16; i++) pt[i] = (byte)(255 - i * 5);
            ExpandKey(key, rk);
            EncryptBlock(rk, pt, outp);
            RijndaelManaged r = new RijndaelManaged();
            r.Mode = CipherMode.ECB; r.Padding = PaddingMode.None; r.Key = key;
            byte[] fw = r.CreateEncryptor().TransformFinalBlock(pt, 0, 16);
            Console.WriteLine("selftest vs framework = " + Hex(outp) + " / " + Hex(fw) + "  " + (Hex(outp) == Hex(fw) ? "OK" : "FAIL"));
            return got == want && Hex(outp) == Hex(fw);
        }
        catch (Exception e) { Console.WriteLine("framework check failed: " + e.Message); return got == want; }
    }

    // ---------- scan ----------

    static void Main(string[] args)
    {
        Console.WriteLine("CryptProbe - AES key recovery for the Tale of Wuxia wrapper");
        if (!SelfTest()) { Console.WriteLine("ABORT: AES implementation is wrong"); return; }

        string root = args.Length > 0 ? args[0] : @"H:\SteamLibrary\steamapps\common\Tale of Wuxia";
        string encFile = Path.Combine(root, @"wuxia_Data\Managed\Assembly-CSharp.dll");
        string plainRef = Path.Combine(root, @"wuxia_Data\Managed\mscorlib.dll");

        byte[] enc = File.ReadAllBytes(encFile);
        byte[] plain = File.ReadAllBytes(plainRef);
        byte[] ks0 = new byte[16], c0 = new byte[16], p0 = new byte[16];
        for (int i = 0; i < 16; i++) { p0[i] = plain[i]; c0[i] = enc[i]; ks0[i] = (byte)(enc[i] ^ plain[i]); }
        byte[] ks1 = new byte[16];
        for (int i = 0; i < 16; i++) ks1[i] = (byte)(enc[16 + i] ^ plain[16 + i]);

        Console.WriteLine("keystream[0..15] = " + Hex(ks0));
        Console.WriteLine("keystream[16..31]= " + Hex(ks1));
        Console.WriteLine("P0 = " + Hex(p0));

        // candidate sources
        List<string> files = new List<string>();
        files.Add(Path.Combine(root, "wuxia.exe"));
        files.Add(Path.Combine(root, @"wuxia_Data\Mono\mono.dll"));
        files.Add(Path.Combine(root, "Mod.dll"));

        byte[] zero = new byte[16];
        byte[] one = new byte[16]; one[0] = 0x01;
        byte[] oneBE = new byte[16]; oneBE[15] = 0x01;
        byte[] outp = new byte[16];
        byte[] rk = new byte[176];

        Stopwatch sw = Stopwatch.StartNew();
        long tested = 0;
        int hits = 0;

        foreach (string f in files)
        {
            if (!File.Exists(f)) continue;
            byte[] data = File.ReadAllBytes(f);
            Console.WriteLine("scanning " + Path.GetFileName(f) + " (" + data.Length + " bytes) ...");
            for (int off = 0; off + 16 <= data.Length; off++)
            {
                // cheap entropy gate: skip obviously structured / zero-heavy windows
                int zeros = 0;
                for (int i = 0; i < 16; i++) if (data[off + i] == 0) zeros++;
                if (zeros > 6) continue;

                byte[] key = new byte[16];
                Array.Copy(data, off, key, 0, 16);
                ExpandKey(key, rk);
                tested++;

                EncryptBlock(rk, zero, outp);
                if (Eq(outp, ks0)) { Console.WriteLine("HIT CTR0  file=" + Path.GetFileName(f) + " off=0x" + off.ToString("X") + " key=" + Hex(key)); hits++; }

                EncryptBlock(rk, one, outp);
                if (Eq(outp, ks0)) { Console.WriteLine("HIT CTR1  file=" + Path.GetFileName(f) + " off=0x" + off.ToString("X") + " key=" + Hex(key)); hits++; }

                EncryptBlock(rk, oneBE, outp);
                if (Eq(outp, ks0)) { Console.WriteLine("HIT CTR1BE file=" + Path.GetFileName(f) + " off=0x" + off.ToString("X") + " key=" + Hex(key)); hits++; }

                EncryptBlock(rk, p0, outp);
                if (Eq(outp, c0)) { Console.WriteLine("HIT ECB-P0 file=" + Path.GetFileName(f) + " off=0x" + off.ToString("X") + " key=" + Hex(key)); hits++; }
            }
            Console.WriteLine("  done, elapsed " + sw.Elapsed.TotalSeconds.ToString("F1") + "s, tested " + tested + ", hits " + hits);
        }

        Console.WriteLine("TOTAL tested=" + tested + " hits=" + hits + " elapsed=" + sw.Elapsed.TotalSeconds.ToString("F1") + "s");
        if (hits == 0) Console.WriteLine("No candidate key matched. The key is probably derived at runtime or stored as an expanded schedule.");
    }
}
