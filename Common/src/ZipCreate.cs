// ZipCreate.cs - 零依赖纯托管 ZIP 写入器（Store + 纯托管 RFC 1951 Deflate，UTF-8 bit 11）。
//
// ZipExtract.cs 的对称实现，完全不依赖 System.IO.Compression.DeflateStream
// （Unity 4.6.9f1 Mono 运行时缺失 MonoPosixHelper!CreateZStream 原生符号），
// 仅用纯 BCL / C# 3.0 实现标准 RFC 1951 Fixed-Huffman LZ77 压缩与 Store 回退，
// 在 .NET 3.5 与 Unity Mono 游戏进程内行为 100% 一致。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WuxiaMod
{
    public sealed class ZipEntryData
    {
        public string Path;
        public byte[] Data;
        public DateTime ModifiedUtc;
        public bool PreferStore;
    }

    public static class ZipCreate
    {
        static uint[] crcTable;

        public static void Create(string zipPath, IList<ZipEntryData> entries)
        {
            if (string.IsNullOrEmpty(zipPath)) throw new ArgumentException("zipPath");
            byte[] bytes = CreateToBytes(entries);
            string full = Path.GetFullPath(zipPath);
            string dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = full + ".tmp";
            File.WriteAllBytes(tmp, bytes);
            if (File.Exists(full))
            {
                try { File.Delete(full); } catch { }
            }
            File.Move(tmp, full);
        }

        public static byte[] CreateToBytes(IList<ZipEntryData> entries)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                WriteStream(ms, entries);
                return ms.ToArray();
            }
        }

        sealed class CdRecord
        {
            public byte[] NameBytes;
            public ushort Method;
            public ushort DosTime;
            public ushort DosDate;
            public uint Crc;
            public uint CompSize;
            public uint UncompSize;
            public uint LocalHeaderOffset;
        }

        static void WriteStream(Stream dst, IList<ZipEntryData> entries)
        {
            if (entries == null) entries = new List<ZipEntryData>();
            List<CdRecord> cds = new List<CdRecord>(entries.Count);
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < entries.Count; i++)
            {
                ZipEntryData e = entries[i];
                if (e == null) continue;
                string name = NormalizeEntryPath(e.Path);
                if (string.IsNullOrEmpty(name)) continue;
                if (!seen.Add(name)) continue;

                byte[] raw = e.Data ?? new byte[0];
                uint crc = ComputeCrc32(raw);
                bool preferStore = e.PreferStore || ShouldStoreByExt(name) || raw.Length < 16;

                ushort method = 0;
                byte[] payload = raw;
                if (!preferStore)
                {
                    byte[] deflated = CompressRawDeflate(raw);
                    if (deflated.Length < raw.Length)
                    {
                        method = 8;
                        payload = deflated;
                    }
                }

                DateTime dt = e.ModifiedUtc.Year >= 1980 ? e.ModifiedUtc.ToLocalTime() : DateTime.Now;
                ushort dosTime, dosDate;
                ToDosDateTime(dt, out dosTime, out dosDate);

                byte[] nameBytes = Encoding.UTF8.GetBytes(name);
                if (nameBytes.Length > 65535) throw new ArgumentException("ZIP entry path too long: " + name);

                uint localOff = (uint)dst.Position;
                WriteU32(dst, 0x04034B50u);
                WriteU16(dst, 20);           // version needed: 2.0
                WriteU16(dst, 0x0800);       // general purpose bit flag: UTF-8 (bit 11)
                WriteU16(dst, method);
                WriteU16(dst, dosTime);
                WriteU16(dst, dosDate);
                WriteU32(dst, crc);
                WriteU32(dst, (uint)payload.Length);
                WriteU32(dst, (uint)raw.Length);
                WriteU16(dst, (ushort)nameBytes.Length);
                WriteU16(dst, 0);            // extra len
                dst.Write(nameBytes, 0, nameBytes.Length);
                if (payload.Length > 0) dst.Write(payload, 0, payload.Length);

                CdRecord cd = new CdRecord();
                cd.NameBytes = nameBytes;
                cd.Method = method;
                cd.DosTime = dosTime;
                cd.DosDate = dosDate;
                cd.Crc = crc;
                cd.CompSize = (uint)payload.Length;
                cd.UncompSize = (uint)raw.Length;
                cd.LocalHeaderOffset = localOff;
                cds.Add(cd);
            }

            uint cdOffset = (uint)dst.Position;
            for (int i = 0; i < cds.Count; i++)
            {
                CdRecord cd = cds[i];
                WriteU32(dst, 0x02014B50u);
                WriteU16(dst, 20);           // version made by (MS-DOS / 2.0)
                WriteU16(dst, 20);           // version needed
                WriteU16(dst, 0x0800);       // UTF-8 (bit 11)
                WriteU16(dst, cd.Method);
                WriteU16(dst, cd.DosTime);
                WriteU16(dst, cd.DosDate);
                WriteU32(dst, cd.Crc);
                WriteU32(dst, cd.CompSize);
                WriteU32(dst, cd.UncompSize);
                WriteU16(dst, (ushort)cd.NameBytes.Length);
                WriteU16(dst, 0);            // extra len
                WriteU16(dst, 0);            // comment len
                WriteU16(dst, 0);            // disk number start
                WriteU16(dst, 0);            // internal file attrs
                WriteU32(dst, 0x20u);        // external file attrs (archive)
                WriteU32(dst, cd.LocalHeaderOffset);
                dst.Write(cd.NameBytes, 0, cd.NameBytes.Length);
            }
            uint cdSize = (uint)dst.Position - cdOffset;

            WriteU32(dst, 0x06054B50u);
            WriteU16(dst, 0);
            WriteU16(dst, 0);
            WriteU16(dst, (ushort)cds.Count);
            WriteU16(dst, (ushort)cds.Count);
            WriteU32(dst, cdSize);
            WriteU32(dst, cdOffset);
            WriteU16(dst, 0);
        }

        // ---------------------------------------------------------------- 纯托管 RFC 1951 Fixed-Huffman LZ77 压缩器

        static readonly int[] LenBase = new int[]
        {
            3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31,
            35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258
        };

        static readonly int[] LenExtra = new int[]
        {
            0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2,
            3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0
        };

        static readonly int[] DistBase = new int[]
        {
            1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193,
            257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577
        };

        static readonly int[] DistExtra = new int[]
        {
            0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6,
            7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13
        };

        sealed class BitWriter
        {
            readonly MemoryStream ms;
            uint buf;
            int cnt;

            public BitWriter(int capacity)
            {
                ms = new MemoryStream(capacity);
            }

            public void WriteBits(uint val, int n)
            {
                buf |= (val << cnt);
                cnt += n;
                while (cnt >= 8)
                {
                    ms.WriteByte((byte)(buf & 0xFFu));
                    buf >>= 8;
                    cnt -= 8;
                }
            }

            public void WriteHuffman(uint code, int n)
            {
                // RFC 1951 §3.1.1: Huffman 码按 MSB-first 写入位流
                uint rev = 0;
                for (int i = 0; i < n; i++)
                    rev = (rev << 1) | ((code >> i) & 1u);
                WriteBits(rev, n);
            }

            public void WriteFixedSym(int sym)
            {
                if (sym <= 143) WriteHuffman((uint)(0x30 + sym), 8);
                else if (sym <= 255) WriteHuffman((uint)(0x190 + (sym - 144)), 9);
                else if (sym <= 279) WriteHuffman((uint)(sym - 256), 7);
                else WriteHuffman((uint)(0xC0 + (sym - 280)), 8);
            }

            public byte[] Finish()
            {
                if (cnt > 0) ms.WriteByte((byte)(buf & 0xFFu));
                buf = 0;
                cnt = 0;
                return ms.ToArray();
            }
        }

        public static byte[] CompressRawDeflate(byte[] raw)
        {
            const int HashBits = 15;
            const int HashSize = 1 << HashBits;
            const int HashMask = HashSize - 1;
            const int WinSize = 32768;
            const int WinMask = WinSize - 1;
            const int MaxChain = 16;

            int len = raw != null ? raw.Length : 0;
            BitWriter bw = new BitWriter(Math.Max(64, len / 2 + 16));

            // 单一终结块：BFINAL=1 (1bit) + BTYPE=01 Fixed Huffman (2bits)
            bw.WriteBits(1u, 1);
            bw.WriteBits(1u, 2);

            if (len > 0)
            {
                int[] head = new int[HashSize];
                for (int i = 0; i < HashSize; i++) head[i] = -1;
                int[] prev = new int[WinSize];

                int pos = 0;
                while (pos < len)
                {
                    int bestLen = 0;
                    int bestDist = 0;

                    if (pos + 2 < len)
                    {
                        int h = ((raw[pos] << 10) ^ (raw[pos + 1] << 5) ^ raw[pos + 2]) & HashMask;
                        int cur = head[h];
                        prev[pos & WinMask] = cur;
                        head[h] = pos;

                        int maxMatch = len - pos;
                        if (maxMatch > 258) maxMatch = 258;
                        int limit = pos - WinSize;
                        int steps = MaxChain;

                        while (cur >= 0 && cur >= limit && steps-- > 0)
                        {
                            if (cur < pos &&
                                (bestLen < 3 || (bestLen < maxMatch && raw[cur + bestLen] == raw[pos + bestLen])) &&
                                raw[cur] == raw[pos] && raw[cur + 1] == raw[pos + 1] && raw[cur + 2] == raw[pos + 2])
                            {
                                int mLen = 3;
                                while (mLen < maxMatch && raw[cur + mLen] == raw[pos + mLen]) mLen++;
                                if (mLen > bestLen)
                                {
                                    bestLen = mLen;
                                    bestDist = pos - cur;
                                    if (bestLen >= maxMatch) break;
                                }
                            }
                            int nxt = prev[cur & WinMask];
                            if (nxt >= cur) break;
                            cur = nxt;
                        }
                    }

                    if (bestLen >= 3)
                    {
                        int li = 28;
                        while (li > 0 && bestLen < LenBase[li]) li--;
                        bw.WriteFixedSym(257 + li);
                        int lex = LenExtra[li];
                        if (lex > 0) bw.WriteBits((uint)(bestLen - LenBase[li]), lex);

                        int di = 29;
                        while (di > 0 && bestDist < DistBase[di]) di--;
                        bw.WriteHuffman((uint)di, 5);
                        int dex = DistExtra[di];
                        if (dex > 0) bw.WriteBits((uint)(bestDist - DistBase[di]), dex);

                        // 更新跳过位置上的哈希链（首字节已在前面插入）
                        for (int k = 1; k < bestLen; k++)
                        {
                            int p = pos + k;
                            if (p + 2 < len)
                            {
                                int hk = ((raw[p] << 10) ^ (raw[p + 1] << 5) ^ raw[p + 2]) & HashMask;
                                prev[p & WinMask] = head[hk];
                                head[hk] = p;
                            }
                        }
                        pos += bestLen;
                    }
                    else
                    {
                        bw.WriteFixedSym(raw[pos]);
                        pos++;
                    }
                }
            }

            bw.WriteFixedSym(256); // EOB
            return bw.Finish();
        }

        // ---------------------------------------------------------------- 路径归一化与校验工具

        public static string NormalizeEntryPath(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            string s = p.Replace('\\', '/').Trim();
            while (s.StartsWith("/", StringComparison.Ordinal)) s = s.Substring(1);
            if (s.Length == 0 || Path.IsPathRooted(s)) throw new ArgumentException("Invalid zip entry path: " + p);
            string[] segs = s.Split('/');
            List<string> clean = new List<string>(segs.Length);
            for (int i = 0; i < segs.Length; i++)
            {
                string seg = segs[i];
                if (seg.Length == 0 || seg == ".") continue;
                if (seg == "..") throw new ArgumentException("Unsafe zip entry path: " + p);
                clean.Add(seg);
            }
            return string.Join("/", clean.ToArray());
        }

        static bool ShouldStoreByExt(string name)
        {
            string low = name.ToLowerInvariant();
            return low.EndsWith(".png", StringComparison.Ordinal) ||
                   low.EndsWith(".jpg", StringComparison.Ordinal) ||
                   low.EndsWith(".jpeg", StringComparison.Ordinal) ||
                   low.EndsWith(".zip", StringComparison.Ordinal) ||
                   low.EndsWith(".gz", StringComparison.Ordinal) ||
                   low.EndsWith(".7z", StringComparison.Ordinal) ||
                   low.EndsWith(".rar", StringComparison.Ordinal);
        }

        public static uint ComputeCrc32(byte[] data)
        {
            uint[] table = crcTable;
            if (table == null)
            {
                table = new uint[256];
                for (uint i = 0; i < 256; i++)
                {
                    uint c = i;
                    for (int k = 0; k < 8; k++)
                        c = (c & 1u) != 0 ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                    table[i] = c;
                }
                crcTable = table;
            }
            uint crc = 0xFFFFFFFFu;
            for (int i = 0; i < data.Length; i++)
                crc = table[(crc ^ data[i]) & 0xFFu] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        static void ToDosDateTime(DateTime dt, out ushort dosTime, out ushort dosDate)
        {
            int y = dt.Year;
            if (y < 1980) y = 1980;
            if (y > 2107) y = 2107;
            dosDate = (ushort)(((y - 1980) << 9) | (dt.Month << 5) | dt.Day);
            dosTime = (ushort)((dt.Hour << 11) | (dt.Minute << 5) | (dt.Second >> 1));
        }

        static void WriteU16(Stream s, ushort v)
        {
            s.WriteByte((byte)(v & 0xFF));
            s.WriteByte((byte)((v >> 8) & 0xFF));
        }

        static void WriteU32(Stream s, uint v)
        {
            s.WriteByte((byte)(v & 0xFF));
            s.WriteByte((byte)((v >> 8) & 0xFF));
            s.WriteByte((byte)((v >> 16) & 0xFF));
            s.WriteByte((byte)((v >> 24) & 0xFF));
        }
    }
}
