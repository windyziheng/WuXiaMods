// ZipExtract.cs - 零依赖纯托管 ZIP 解包（store + deflate）。
//
// 开源跨环境通用：不依赖任何外部解压工具/平台 API，.NET 3.5 / Unity Mono 可用。
// 安全：拒绝绝对路径与 .. 穿越（zip-slip）；加密/zip64/未知压缩法返回 FAIL，
// 由 DataMod 降级到外部工具链。名称编码按通用 purpose bit 11（UTF-8）否则系统 ANSI。
using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace WuxiaMod
{
    public static class ZipExtract
    {
        public static string Extract(string zip, string dest)
        {
            try
            {
                using (FileStream fs = File.OpenRead(zip))
                {
                    long eocd = FindEocd(fs);
                    if (eocd < 0) return "FAIL: 非 zip（未找到 EOCD）";
                    fs.Position = eocd + 10;
                    ushort total = ReadU16(fs);
                    fs.Position = eocd + 16;
                    uint cdOffset = ReadU32(fs);
                    fs.Position = cdOffset;
                    for (int i = 0; i < total; i++)
                    {
                        if (ReadU32(fs) != 0x02014b50) return "FAIL: 中央目录损坏";
                        fs.Position += 4;                      // made by / needed
                        ushort flags = ReadU16(fs);
                        ushort method = ReadU16(fs);
                        fs.Position += 8;                      // time/date + crc
                        uint csize = ReadU32(fs);
                        uint usize = ReadU32(fs);
                        ushort nlen = ReadU16(fs);
                        ushort elen = ReadU16(fs);
                        ushort clen = ReadU16(fs);
                        fs.Position += 8;                      // disk/attrs
                        uint lho = ReadU32(fs);
                        byte[] nameB = new byte[nlen];
                        ReadFull(fs, nameB, nlen);
                        string name = ((flags & 0x800) != 0 ? Encoding.UTF8 : Encoding.Default).GetString(nameB);
                        fs.Position += elen + clen;
                        if ((flags & 1) != 0) return "FAIL: zip 加密条目，需外部工具";
                        if (csize == 0xFFFFFFFF || usize == 0xFFFFFFFF || lho == 0xFFFFFFFF)
                            return "FAIL: zip64，需外部工具";
                        if (name.Length == 0 || name.Contains("..") || Path.IsPathRooted(name))
                            return "FAIL: zip 内不安全路径: " + name;
                        string target = Path.Combine(dest, name.Replace('/', Path.DirectorySeparatorChar));
                        if (name.EndsWith("/", StringComparison.Ordinal))
                        {
                            Directory.CreateDirectory(target);
                            continue;
                        }
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        long save = fs.Position;
                        fs.Position = lho;
                        if (ReadU32(fs) != 0x04034b50) return "FAIL: 本地头损坏";
                        fs.Position += 22;
                        ushort lnlen = ReadU16(fs);
                        ushort lelen = ReadU16(fs);
                        fs.Position += lnlen + lelen;
                        using (FileStream outFs = File.Create(target))
                        {
                            if (method == 0) CopyExact(fs, outFs, csize);
                            else if (method == 8)
                            {
                                using (DeflateStream df = new DeflateStream(fs, CompressionMode.Decompress, true))
                                {
                                    byte[] buf = new byte[8192];
                                    long left = usize;
                                    int r;
                                    while (left > 0 && (r = df.Read(buf, 0, (int)Math.Min(buf.Length, left))) > 0)
                                    {
                                        outFs.Write(buf, 0, r);
                                        left -= r;
                                    }
                                    if (left != 0) return "FAIL: deflate 长度不符: " + name;
                                }
                            }
                            else return "FAIL: 不支持的 zip 压缩法 " + method + "，需外部工具";
                        }
                        fs.Position = save;
                    }
                }
                return "OK";
            }
            catch (Exception ex)
            {
                return "FAIL: zip 解析异常 " + ex.GetType().Name + ": " + ex.Message;
            }
        }

        static long FindEocd(FileStream fs)
        {
            long len = fs.Length;
            if (len < 22) return -1;
            long start = Math.Max(0, len - 22 - 65535);
            byte[] buf = new byte[len - start];
            fs.Position = start;
            ReadFull(fs, buf, buf.Length);
            for (long i = buf.Length - 22; i >= 0; i--)
                if (buf[i] == 0x50 && buf[i + 1] == 0x4b && buf[i + 2] == 0x05 && buf[i + 3] == 0x06)
                    return start + i;
            return -1;
        }

        static void ReadFull(Stream s, byte[] b, int n)
        {
            int off = 0;
            while (off < n)
            {
                int r = s.Read(b, off, n - off);
                if (r <= 0) throw new EndOfStreamException();
                off += r;
            }
        }

        static void CopyExact(Stream src, Stream dst, long n)
        {
            byte[] buf = new byte[8192];
            long left = n;
            while (left > 0)
            {
                int r = src.Read(buf, 0, (int)Math.Min(buf.Length, left));
                if (r <= 0) throw new EndOfStreamException();
                dst.Write(buf, 0, r);
                left -= r;
            }
        }

        static ushort ReadU16(Stream s)
        {
            int a = s.ReadByte(), b = s.ReadByte();
            if (a < 0 || b < 0) throw new EndOfStreamException();
            return (ushort)(a | (b << 8));
        }

        static uint ReadU32(Stream s)
        {
            uint v = 0;
            for (int i = 0; i < 4; i++)
            {
                int b = s.ReadByte();
                if (b < 0) throw new EndOfStreamException();
                v |= (uint)b << (8 * i);
            }
            return v;
        }
    }
}
