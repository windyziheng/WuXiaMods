// SemVer.cs - 零依赖 SemVer 解析、比较、版本约束与游戏版本匹配（.NET 3.5 / C# 3.0）。
//
// 纯 BCL 实现（不依赖 UnityEngine），供 ModPackage、CompatChecker、UpdateCore 与 TestManager 共享。
using System;
using System.Globalization;

namespace WuxiaMod
{
    public sealed class SemVer : IComparable<SemVer>
    {
        public readonly int Major;
        public readonly int Minor;
        public readonly int Patch;
        public readonly string Prerelease;
        public readonly string Raw;

        public SemVer(int major, int minor, int patch, string prerelease, string raw)
        {
            Major = major;
            Minor = minor;
            Patch = patch;
            Prerelease = prerelease ?? "";
            Raw = raw ?? ToString();
        }

        public static bool TryParse(string raw, out SemVer version)
        {
            version = null;
            if (string.IsNullOrEmpty(raw)) return false;
            string s = raw.Trim();
            if (s.Length == 0) return false;
            if (s[0] == 'v' || s[0] == 'V') s = s.Substring(1).Trim();
            if (s.Length == 0) return false;

            int plus = s.IndexOf('+');
            if (plus >= 0) s = s.Substring(0, plus).Trim();

            string pre = "";
            int dash = s.IndexOf('-');
            if (dash >= 0)
            {
                pre = s.Substring(dash + 1).Trim();
                if (pre.Length == 0) return false;
                s = s.Substring(0, dash).Trim();
            }

            string[] parts = s.Split('.');
            if (parts.Length < 2 || parts.Length > 3) return false;
            int maj, min, pat = 0;
            if (!TryParsePart(parts[0], out maj) || !TryParsePart(parts[1], out min)) return false;
            if (parts.Length == 3 && !TryParsePart(parts[2], out pat)) return false;

            version = new SemVer(maj, min, pat, pre, raw.Trim());
            return true;
        }

        static bool TryParsePart(string s, out int value)
        {
            value = 0;
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
                if (s[i] < '0' || s[i] > '9') return false;
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value >= 0;
        }

        public int CompareTo(SemVer other)
        {
            if (other == null) return 1;
            if (Major != other.Major) return Major < other.Major ? -1 : 1;
            if (Minor != other.Minor) return Minor < other.Minor ? -1 : 1;
            if (Patch != other.Patch) return Patch < other.Patch ? -1 : 1;

            bool emptyA = string.IsNullOrEmpty(Prerelease);
            bool emptyB = string.IsNullOrEmpty(other.Prerelease);
            if (emptyA && emptyB) return 0;
            if (emptyA) return 1;  // 正式版 > 同号预发布版
            if (emptyB) return -1;
            return ComparePrerelease(Prerelease, other.Prerelease);
        }

        static int ComparePrerelease(string a, string b)
        {
            string[] pa = a.Split('.');
            string[] pb = b.Split('.');
            int n = pa.Length < pb.Length ? pa.Length : pb.Length;
            for (int i = 0; i < n; i++)
            {
                int na, nb;
                bool isNumA = int.TryParse(pa[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out na);
                bool isNumB = int.TryParse(pb[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out nb);
                if (isNumA && isNumB)
                {
                    if (na != nb) return na < nb ? -1 : 1;
                }
                else if (isNumA != isNumB)
                {
                    return isNumA ? -1 : 1; // SemVer: 数字标识符优先级低于非数字
                }
                else
                {
                    int c = string.CompareOrdinal(pa[i], pb[i]);
                    if (c != 0) return c < 0 ? -1 : 1;
                }
            }
            if (pa.Length == pb.Length) return 0;
            return pa.Length < pb.Length ? -1 : 1;
        }

        public override string ToString()
        {
            string baseVer = Major + "." + Minor + "." + Patch;
            return string.IsNullOrEmpty(Prerelease) ? baseVer : (baseVer + "-" + Prerelease);
        }

        // 解析依赖项 token，如 "PerfBoost>=1.0.0" / "WindowScale^1.0.0" / "QuickSave"。
        public static bool ParseDependencyToken(string token, out string modId, out string constraint)
        {
            modId = "";
            constraint = "";
            if (string.IsNullOrEmpty(token)) return false;
            string t = token.Trim();
            if (t.Length == 0) return false;
            int split = -1;
            for (int i = 0; i < t.Length; i++)
            {
                char ch = t[i];
                if (ch == '>' || ch == '<' || ch == '=' || ch == '^' || ch == '~' || ch == ' ')
                {
                    split = i;
                    break;
                }
            }
            if (split < 0)
            {
                modId = t;
                return true;
            }
            modId = t.Substring(0, split).Trim();
            constraint = t.Substring(split).Trim();
            return modId.Length > 0;
        }

        // 判断 actual 是否满足 constraint（支持 *, >=, >, <=, <, ==, =, ^, X.Y.x, 裸版本号视为 >=）。
        public static bool Satisfies(SemVer actual, string constraint)
        {
            if (actual == null) return false;
            if (string.IsNullOrEmpty(constraint)) return true;
            string raw = constraint.Trim();
            if (raw.Length == 0 || raw == "*") return true;

            // 支持空格或逗号分隔 AND 约束（例如 ">=1.0.0 <2.0.0"）
            if (raw.IndexOf(' ') >= 0)
            {
                string[] clauses = raw.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (clauses.Length > 1)
                {
                    for (int i = 0; i < clauses.Length; i++)
                        if (!SatisfiesSingle(actual, clauses[i])) return false;
                    return true;
                }
            }
            return SatisfiesSingle(actual, raw);
        }

        static bool SatisfiesSingle(SemVer actual, string c)
        {
            if (string.IsNullOrEmpty(c) || c == "*") return true;
            c = c.Trim();

            if (c.EndsWith(".x", StringComparison.OrdinalIgnoreCase) || c.EndsWith(".*", StringComparison.Ordinal))
            {
                string prefix = c.Substring(0, c.Length - 2);
                string[] p = prefix.TrimStart('v', 'V').Split('.');
                int maj;
                if (p.Length >= 1 && TryParsePart(p[0], out maj))
                {
                    if (actual.Major != maj) return false;
                    if (p.Length >= 2)
                    {
                        int min;
                        if (TryParsePart(p[1], out min) && actual.Minor != min) return false;
                    }
                    return true;
                }
                return false;
            }

            string op = ">=";
            string verPart = c;
            if (c.StartsWith(">=", StringComparison.Ordinal) || c.StartsWith("<=", StringComparison.Ordinal) ||
                c.StartsWith("==", StringComparison.Ordinal) || c.StartsWith("~=", StringComparison.Ordinal))
            {
                op = c.Substring(0, 2);
                verPart = c.Substring(2).Trim();
            }
            else if (c[0] == '>' || c[0] == '<' || c[0] == '=' || c[0] == '^' || c[0] == '~')
            {
                op = c.Substring(0, 1);
                verPart = c.Substring(1).Trim();
            }

            SemVer target;
            if (!TryParse(verPart, out target)) return false;

            int cmp = actual.CompareTo(target);
            if (op == ">=") return cmp >= 0;
            if (op == ">") return cmp > 0;
            if (op == "<=") return cmp <= 0;
            if (op == "<") return cmp < 0;
            if (op == "==" || op == "=") return cmp == 0;
            if (op == "^")
            {
                if (cmp < 0) return false;
                if (target.Major > 0) return actual.Major == target.Major;
                if (target.Minor > 0) return actual.Major == 0 && actual.Minor == target.Minor;
                return actual.Major == 0 && actual.Minor == 0 && actual.Patch == target.Patch;
            }
            if (op == "~" || op == "~=")
            {
                return cmp >= 0 && actual.Major == target.Major && actual.Minor == target.Minor;
            }
            return false;
        }

        // 游戏版本匹配（如 1.0.3.1 与声明 1.0.3.1 / 1.0.3.x / *）。
        public static bool MatchesGameVersion(string declared, string actual)
        {
            if (string.IsNullOrEmpty(declared) || string.IsNullOrEmpty(actual)) return true;
            string d = declared.Trim();
            string a = actual.Trim();
            if (d.Length == 0 || d == "*" || string.Equals(d, a, StringComparison.OrdinalIgnoreCase)) return true;

            if (d.EndsWith(".x", StringComparison.OrdinalIgnoreCase) || d.EndsWith(".*", StringComparison.Ordinal))
            {
                string prefix = d.Substring(0, d.Length - 1);
                return a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }
    }
}
