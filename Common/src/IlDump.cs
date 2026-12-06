// IlDump.cs - shared minimal IL disassembler.
// The game's assemblies are decrypted in memory, so MethodBase.GetMethodBody()
// gives real IL. Used by every mod's REPL to reverse-engineer game logic.
// (Unified from the two mods' identical private copies; includes DumpAll.)
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

namespace WuxiaMod
{
    public static class IlDump
    {
        enum Op { None, I1, I4, I8, R4, R8, Str, Method, Field, Type, Tok, Sig, Br, BrS, Var, VarS, Switch }

        static void A(Dictionary<byte, KeyValuePair<string, Op>> t, byte code, string name, Op op) { t[code] = new KeyValuePair<string, Op>(name, op); }

        static readonly Dictionary<byte, KeyValuePair<string, Op>> Table = BuildTable();
        static readonly Dictionary<byte, KeyValuePair<string, Op>> Table2 = BuildTable2();

        public static string Dump(Type type, string methodName)
        {
            StringBuilder sb = new StringBuilder();
            MethodInfo[] methods;
            try { methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly); }
            catch (Exception e) { return "GetMethods failed: " + e.GetType().Name; }

            int found = 0;
            foreach (MethodInfo m in methods)
            {
                if (!string.Equals(m.Name, methodName, StringComparison.OrdinalIgnoreCase)) continue;
                found++;
                sb.AppendLine("==== " + type.FullName + "." + m.Name + " " + Sig(m));
                try { sb.Append(DumpBody(m)); }
                catch (Exception e) { sb.AppendLine("  <dump failed: " + e.GetType().Name + " " + e.Message + ">"); }
                sb.AppendLine();
            }
            foreach (ConstructorInfo c in type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
            {
                if (!string.Equals(c.Name, methodName, StringComparison.OrdinalIgnoreCase) &&
                    !(methodName == "ctor" && c.Name == ".ctor")) continue;
                found++;
                sb.AppendLine("==== " + type.FullName + " .ctor");
                try { sb.Append(DumpBody(c)); }
                catch (Exception e) { sb.AppendLine("  <dump failed: " + e.GetType().Name + ">"); }
                sb.AppendLine();
            }
            if (found == 0) return "method not found: " + methodName + " on " + type.FullName;
            return sb.ToString();
        }

        // dump every method of a type (for exploring an unknown class)
        public static string DumpAll(Type type)
        {
            StringBuilder sb = new StringBuilder();
            MethodInfo[] methods;
            try { methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly); }
            catch (Exception e) { return "GetMethods failed: " + e.GetType().Name; }
            foreach (MethodInfo m in methods)
            {
                if (m.IsSpecialName) continue;
                sb.AppendLine("==== " + type.FullName + "." + m.Name + " " + Sig(m));
                try { sb.Append(DumpBody(m)); }
                catch (Exception e) { sb.AppendLine("  <dump failed: " + e.GetType().Name + " " + e.Message + ">"); }
                sb.AppendLine();
            }
            return sb.ToString();
        }

        static string Sig(MethodBase m)
        {
            StringBuilder sb = new StringBuilder("(");
            foreach (ParameterInfo p in m.GetParameters())
            {
                if (sb.Length > 1) sb.Append(", ");
                sb.Append(p.ParameterType.Name).Append(' ').Append(p.Name);
            }
            sb.Append(")");
            MethodInfo mi = m as MethodInfo;
            if (mi != null) sb.Append(" : ").Append(mi.ReturnType.Name);
            return sb.ToString();
        }

        static string DumpBody(MethodBase m)
        {
            MethodBody body = m.GetMethodBody();
            if (body == null) return "  <no body>\n";
            byte[] il = body.GetILAsByteArray();
            if (il == null) return "  <no IL>\n";

            Module module = m.Module;
            Type[] typeArgs = m.DeclaringType != null ? m.DeclaringType.GetGenericArguments() : new Type[0];
            Type[] methodArgs = m.IsGenericMethod ? m.GetGenericArguments() : new Type[0];

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("  locals: " + body.LocalVariables.Count);
            int pos = 0;
            while (pos < il.Length)
            {
                int start = pos;
                byte b = il[pos++];
                string name;
                Op op;

                if (b == 0xFE)
                {
                    if (pos >= il.Length) break;
                    byte b2 = il[pos++];
                    KeyValuePair<string, Op> kv2;
                    if (!Table2.TryGetValue(b2, out kv2)) { sb.AppendLine("  " + start.ToString("X4") + ": <fe " + b2.ToString("X2") + ">"); continue; }
                    name = kv2.Key; op = kv2.Value;
                }
                else
                {
                    KeyValuePair<string, Op> kv1;
                    if (!Table.TryGetValue(b, out kv1))
                    {
                        sb.AppendLine("  " + start.ToString("X4") + ": <" + b.ToString("X2") + ">");
                        continue;
                    }
                    name = kv1.Key; op = kv1.Value;
                }

                string operand = "";
                switch (op)
                {
                    case Op.I1: operand = ((sbyte)il[pos]).ToString(); pos += 1; break;
                    case Op.I4: operand = BitConverter.ToInt32(il, pos).ToString(); pos += 4; break;
                    case Op.I8: operand = BitConverter.ToInt64(il, pos).ToString(); pos += 8; break;
                    case Op.R4: operand = BitConverter.ToSingle(il, pos).ToString("G6"); pos += 4; break;
                    case Op.R8: operand = BitConverter.ToDouble(il, pos).ToString("G9"); pos += 8; break;
                    case Op.Str:
                        {
                            int tok = BitConverter.ToInt32(il, pos); pos += 4;
                            try { operand = "\"" + module.ResolveString(tok) + "\""; }
                            catch { operand = "str(0x" + tok.ToString("X8") + ")"; }
                            break;
                        }
                    case Op.Method:
                        {
                            int tok = BitConverter.ToInt32(il, pos); pos += 4;
                            try
                            {
                                MethodBase mb = module.ResolveMethod(tok, typeArgs, methodArgs);
                                operand = (mb.DeclaringType != null ? mb.DeclaringType.Name + "::" : "") + mb.Name;
                            }
                            catch { operand = "method(0x" + tok.ToString("X8") + ")"; }
                            break;
                        }
                    case Op.Field:
                        {
                            int tok = BitConverter.ToInt32(il, pos); pos += 4;
                            try
                            {
                                FieldInfo fi = module.ResolveField(tok, typeArgs, methodArgs);
                                operand = (fi.DeclaringType != null ? fi.DeclaringType.Name + "::" : "") + fi.Name;
                            }
                            catch { operand = "field(0x" + tok.ToString("X8") + ")"; }
                            break;
                        }
                    case Op.Type:
                        {
                            int tok = BitConverter.ToInt32(il, pos); pos += 4;
                            try { Type t = module.ResolveType(tok, typeArgs, methodArgs); operand = t.Name; }
                            catch { operand = "type(0x" + tok.ToString("X8") + ")"; }
                            break;
                        }
                    case Op.Tok:
                    case Op.Sig:
                        {
                            int tok = BitConverter.ToInt32(il, pos); pos += 4;
                            operand = "0x" + tok.ToString("X8");
                            break;
                        }
                    case Op.Br:
                        {
                            int delta = BitConverter.ToInt32(il, pos); pos += 4;
                            operand = "IL_" + (pos + delta).ToString("X4");
                            break;
                        }
                    case Op.BrS:
                        {
                            sbyte delta = (sbyte)il[pos]; pos += 1;
                            operand = "IL_" + (pos + delta).ToString("X4");
                            break;
                        }
                    case Op.Var: operand = BitConverter.ToInt32(il, pos).ToString(); pos += 4; break;
                    case Op.VarS: operand = il[pos].ToString(); pos += 1; break;
                    case Op.Switch:
                        {
                            int n = BitConverter.ToInt32(il, pos); pos += 4;
                            StringBuilder s2 = new StringBuilder();
                            int basePos = pos + 4 * n;
                            for (int i = 0; i < n; i++)
                            {
                                int delta = BitConverter.ToInt32(il, pos); pos += 4;
                                if (i > 0) s2.Append(", ");
                                s2.Append("IL_").Append((basePos + delta).ToString("X4"));
                            }
                            operand = "(" + s2 + ")";
                            break;
                        }
                }

                sb.Append("  IL_").Append(start.ToString("X4")).Append(": ").Append(name);
                if (operand.Length > 0) sb.Append(' ').Append(operand);
                sb.AppendLine();
            }
            return sb.ToString();
        }

        static Dictionary<byte, KeyValuePair<string, Op>> BuildTable()
        {
            var t = new Dictionary<byte, KeyValuePair<string, Op>>();
            A(t, 0x00, "nop", Op.None);
            A(t, 0x01, "break", Op.None);
            A(t, 0x02, "ldarg.0", Op.None); A(t, 0x03, "ldarg.1", Op.None); A(t, 0x04, "ldarg.2", Op.None); A(t, 0x05, "ldarg.3", Op.None);
            A(t, 0x06, "ldloc.0", Op.None); A(t, 0x07, "ldloc.1", Op.None); A(t, 0x08, "ldloc.2", Op.None); A(t, 0x09, "ldloc.3", Op.None);
            A(t, 0x0A, "stloc.0", Op.None); A(t, 0x0B, "stloc.1", Op.None); A(t, 0x0C, "stloc.2", Op.None); A(t, 0x0D, "stloc.3", Op.None);
            A(t, 0x0E, "ldarg.s", Op.VarS); A(t, 0x0F, "ldarga.s", Op.VarS); A(t, 0x10, "starg.s", Op.VarS);
            A(t, 0x11, "ldloc.s", Op.VarS); A(t, 0x12, "ldloca.s", Op.VarS); A(t, 0x13, "stloc.s", Op.VarS);
            A(t, 0x14, "ldnull", Op.None);
            A(t, 0x15, "ldc.i4.m1", Op.None);
            A(t, 0x16, "ldc.i4.0", Op.None); A(t, 0x17, "ldc.i4.1", Op.None); A(t, 0x18, "ldc.i4.2", Op.None); A(t, 0x19, "ldc.i4.3", Op.None);
            A(t, 0x1A, "ldc.i4.4", Op.None); A(t, 0x1B, "ldc.i4.5", Op.None); A(t, 0x1C, "ldc.i4.6", Op.None); A(t, 0x1D, "ldc.i4.7", Op.None);
            A(t, 0x1E, "ldc.i4.8", Op.None);
            A(t, 0x1F, "ldc.i4.s", Op.I1);
            A(t, 0x20, "ldc.i4", Op.I4);
            A(t, 0x21, "ldc.i8", Op.I8);
            A(t, 0x22, "ldc.r4", Op.R4);
            A(t, 0x23, "ldc.r8", Op.R8);
            A(t, 0x25, "dup", Op.None); A(t, 0x26, "pop", Op.None);
            A(t, 0x27, "jmp", Op.Method); A(t, 0x28, "call", Op.Method); A(t, 0x29, "calli", Op.Sig);
            A(t, 0x2A, "ret", Op.None);
            A(t, 0x2B, "br.s", Op.BrS); A(t, 0x2C, "brfalse.s", Op.BrS); A(t, 0x2D, "brtrue.s", Op.BrS);
            A(t, 0x2E, "beq.s", Op.BrS); A(t, 0x2F, "bge.s", Op.BrS); A(t, 0x30, "bgt.s", Op.BrS); A(t, 0x31, "ble.s", Op.BrS); A(t, 0x32, "blt.s", Op.BrS);
            A(t, 0x33, "bne.un.s", Op.BrS); A(t, 0x34, "bge.un.s", Op.BrS); A(t, 0x35, "bgt.un.s", Op.BrS); A(t, 0x36, "ble.un.s", Op.BrS); A(t, 0x37, "blt.un.s", Op.BrS);
            A(t, 0x38, "br", Op.Br); A(t, 0x39, "brfalse", Op.Br); A(t, 0x3A, "brtrue", Op.Br);
            A(t, 0x3B, "beq", Op.Br); A(t, 0x3C, "bge", Op.Br); A(t, 0x3D, "bgt", Op.Br); A(t, 0x3E, "ble", Op.Br); A(t, 0x3F, "blt", Op.Br);
            A(t, 0x40, "bne.un", Op.Br); A(t, 0x41, "bge.un", Op.Br); A(t, 0x42, "bgt.un", Op.Br); A(t, 0x43, "ble.un", Op.Br); A(t, 0x44, "blt.un", Op.Br);
            A(t, 0x45, "switch", Op.Switch);
            A(t, 0x46, "ldind.i1", Op.None); A(t, 0x47, "ldind.u1", Op.None); A(t, 0x48, "ldind.i2", Op.None); A(t, 0x49, "ldind.u2", Op.None);
            A(t, 0x4A, "ldind.i4", Op.None); A(t, 0x4B, "ldind.u4", Op.None); A(t, 0x4C, "ldind.i8", Op.None); A(t, 0x4D, "ldind.i", Op.None);
            A(t, 0x4E, "ldind.r4", Op.None); A(t, 0x4F, "ldind.r8", Op.None); A(t, 0x50, "ldind.ref", Op.None);
            A(t, 0x51, "stind.ref", Op.None); A(t, 0x52, "stind.i1", Op.None); A(t, 0x53, "stind.i2", Op.None); A(t, 0x54, "stind.i4", Op.None);
            A(t, 0x55, "stind.i8", Op.None); A(t, 0x56, "stind.r4", Op.None); A(t, 0x57, "stind.r8", Op.None);
            A(t, 0x58, "add", Op.None); A(t, 0x59, "sub", Op.None); A(t, 0x5A, "mul", Op.None); A(t, 0x5B, "div", Op.None); A(t, 0x5C, "div.un", Op.None);
            A(t, 0x5D, "rem", Op.None); A(t, 0x5E, "rem.un", Op.None); A(t, 0x5F, "and", Op.None); A(t, 0x60, "or", Op.None); A(t, 0x61, "xor", Op.None);
            A(t, 0x62, "shl", Op.None); A(t, 0x63, "shr", Op.None); A(t, 0x64, "shr.un", Op.None); A(t, 0x65, "neg", Op.None); A(t, 0x66, "not", Op.None);
            A(t, 0x67, "conv.i1", Op.None); A(t, 0x68, "conv.i2", Op.None); A(t, 0x69, "conv.i4", Op.None); A(t, 0x6A, "conv.i8", Op.None);
            A(t, 0x6B, "conv.r4", Op.None); A(t, 0x6C, "conv.r8", Op.None); A(t, 0x6D, "conv.u4", Op.None); A(t, 0x6E, "conv.u8", Op.None);
            A(t, 0x6F, "callvirt", Op.Method);
            A(t, 0x70, "cpobj", Op.Type); A(t, 0x71, "ldobj", Op.Type); A(t, 0x72, "ldstr", Op.Str); A(t, 0x73, "newobj", Op.Method);
            A(t, 0x74, "castclass", Op.Type); A(t, 0x75, "isinst", Op.Type); A(t, 0x76, "conv.r.un", Op.None);
            A(t, 0x79, "unbox", Op.Type); A(t, 0x7A, "throw", Op.None);
            A(t, 0x7B, "ldfld", Op.Field); A(t, 0x7C, "ldflda", Op.Field); A(t, 0x7D, "stfld", Op.Field);
            A(t, 0x7E, "ldsfld", Op.Field); A(t, 0x7F, "ldsflda", Op.Field); A(t, 0x80, "stsfld", Op.Field);
            A(t, 0x81, "stobj", Op.Type);
            A(t, 0x82, "conv.ovf.i1.un", Op.None); A(t, 0x83, "conv.ovf.i2.un", Op.None); A(t, 0x84, "conv.ovf.i4.un", Op.None);
            A(t, 0x85, "conv.ovf.i8.un", Op.None); A(t, 0x86, "conv.ovf.u1.un", Op.None); A(t, 0x87, "conv.ovf.u2.un", Op.None);
            A(t, 0x88, "conv.ovf.u4.un", Op.None); A(t, 0x89, "conv.ovf.u8.un", Op.None); A(t, 0x8A, "conv.ovf.i.un", Op.None);
            A(t, 0x8B, "conv.ovf.u.un", Op.None);
            A(t, 0x8C, "box", Op.Type); A(t, 0x8D, "newarr", Op.Type); A(t, 0x8E, "ldlen", Op.None);
            A(t, 0x8F, "ldelema", Op.Type); A(t, 0x90, "ldelem.i1", Op.None); A(t, 0x91, "ldelem.u1", Op.None);
            A(t, 0x92, "ldelem.i2", Op.None); A(t, 0x93, "ldelem.u2", Op.None); A(t, 0x94, "ldelem.i4", Op.None);
            A(t, 0x95, "ldelem.u4", Op.None); A(t, 0x96, "ldelem.i8", Op.None); A(t, 0x97, "ldelem.i", Op.None);
            A(t, 0x98, "ldelem.r4", Op.None); A(t, 0x99, "ldelem.r8", Op.None); A(t, 0x9A, "ldelem.ref", Op.None);
            A(t, 0x9B, "stelem.i", Op.None); A(t, 0x9C, "stelem.i1", Op.None); A(t, 0x9D, "stelem.i2", Op.None);
            A(t, 0x9E, "stelem.i4", Op.None); A(t, 0x9F, "stelem.i8", Op.None); A(t, 0xA0, "stelem.r4", Op.None);
            A(t, 0xA1, "stelem.r8", Op.None); A(t, 0xA2, "stelem.ref", Op.None);
            A(t, 0xA3, "ldelem", Op.Type); A(t, 0xA4, "stelem", Op.Type); A(t, 0xA5, "unbox.any", Op.Type);
            A(t, 0xB3, "conv.ovf.i1", Op.None); A(t, 0xB4, "conv.ovf.u1", Op.None); A(t, 0xB5, "conv.ovf.i2", Op.None);
            A(t, 0xB6, "conv.ovf.u2", Op.None); A(t, 0xB7, "conv.ovf.i4", Op.None); A(t, 0xB8, "conv.ovf.u4", Op.None);
            A(t, 0xB9, "conv.ovf.i8", Op.None); A(t, 0xBA, "conv.ovf.u8", Op.None);
            A(t, 0xC2, "refanyval", Op.Type); A(t, 0xC3, "ckfinite", Op.None); A(t, 0xC6, "mkrefany", Op.Type);
            A(t, 0xD0, "ldtoken", Op.Tok);
            A(t, 0xD1, "conv.u2", Op.None); A(t, 0xD2, "conv.u1", Op.None); A(t, 0xD3, "conv.i", Op.None); A(t, 0xD4, "conv.ovf.i", Op.None);
            A(t, 0xD5, "conv.ovf.u", Op.None); A(t, 0xD6, "add.ovf", Op.None); A(t, 0xD7, "add.ovf.un", Op.None);
            A(t, 0xD8, "mul.ovf", Op.None); A(t, 0xD9, "mul.ovf.un", Op.None); A(t, 0xDA, "sub.ovf", Op.None); A(t, 0xDB, "sub.ovf.un", Op.None);
            A(t, 0xDC, "endfinally", Op.None); A(t, 0xDD, "leave", Op.Br); A(t, 0xDE, "leave.s", Op.BrS);
            A(t, 0xDF, "stind.i", Op.None); A(t, 0xE0, "conv.u", Op.None);
            return t;
        }

        static Dictionary<byte, KeyValuePair<string, Op>> BuildTable2()
        {
            var t = new Dictionary<byte, KeyValuePair<string, Op>>();
            A(t, 0x00, "arglist", Op.None);
            A(t, 0x01, "ceq", Op.None); A(t, 0x02, "cgt", Op.None); A(t, 0x03, "cgt.un", Op.None); A(t, 0x04, "clt", Op.None); A(t, 0x05, "clt.un", Op.None);
            A(t, 0x06, "ldftn", Op.Method); A(t, 0x07, "ldvirtftn", Op.Method);
            A(t, 0x09, "ldarg", Op.Var); A(t, 0x0A, "ldarga", Op.Var); A(t, 0x0B, "starg", Op.Var);
            A(t, 0x0C, "ldloc", Op.Var); A(t, 0x0D, "ldloca", Op.Var); A(t, 0x0E, "stloc", Op.Var);
            A(t, 0x0F, "localloc", Op.None);
            A(t, 0x11, "endfilter", Op.None);
            A(t, 0x12, "unaligned.", Op.I1); A(t, 0x13, "volatile.", Op.None); A(t, 0x14, "tail.", Op.None);
            A(t, 0x15, "initobj", Op.Type); A(t, 0x16, "constrained.", Op.Type);
            A(t, 0x17, "cpblk", Op.None); A(t, 0x18, "initblk", Op.None);
            A(t, 0x19, "no.", Op.I1); A(t, 0x1A, "rethrow", Op.None);
            A(t, 0x1C, "sizeof", Op.Type); A(t, 0x1D, "refanytype", Op.None); A(t, 0x1E, "readonly.", Op.None);
            return t;
        }
    }
}
