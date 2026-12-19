// InputHook.cs - 底层拦截 UnityEngine.Input.GetKeyDownInt / GetKeyInt / GetKeyUpInt，
// 实现游戏原生硬编码快捷键重映射、多键组合支持与录键期防误触隔离。
//
// 关键避坑：Unity 4.6 (x86) 的 C++ icall 返回 1 字节 bool（仅低字节 AL 有效，EAX 高 24 位非零），
// 因此 NativeKeyFn 委托必须声明为返回 byte（不可用 4 字节 Win32 BOOL 封送）。
// 主通道：mono_add_internal_call（零机器码修改）；
// 自动兜底：若启动探针发现wrapper已被提前 JIT，自动对 mono_compile_method 目标写 5 字节 E9 相对跳转（带备份）。
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using UnityEngine;
using WuxiaMod;

namespace HotkeyManager
{
    public enum KeyPollKind
    {
        Down = 0,
        Hold = 1,
        Up = 2
    }

    public static class InputHook
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate byte NativeKeyFn(int key);

        [DllImport("mono.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr mono_domain_get();

        [DllImport("mono.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr mono_lookup_internal_call(IntPtr method);

        [DllImport("mono.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        static extern void mono_add_internal_call(string name, IntPtr method);

        [DllImport("mono.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr mono_compile_method(IntPtr method);

        [DllImport("mono.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr mono_jit_info_table_find(IntPtr domain, IntPtr addr);

        [DllImport("mono.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern int mono_jit_info_get_code_size(IntPtr jitInfo);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool VirtualProtect(IntPtr lpAddress, UIntPtr dwSize, uint flNewProtect, out uint lpflOldProtect);

        const uint PAGE_EXECUTE_READWRITE = 0x40;

        public static string Mode = "uninstalled";   // icall / jit-detour / fallback
        public static bool ProbePassed;
        public static string LastError = "";
        public static long TotalIntercepts;
        public static long TotalRemaps;

        static bool installed;
        static bool probeActive;
        static int probeHits;

        // 原始 C++ icall 函数指针（始终指向 UnityEngine 原生键盘状态查询，零递归）
        static NativeKeyFn origDown;
        static NativeKeyFn origHold;
        static NativeKeyFn origUp;

        // 固定防 GC 的 Cdecl 回调委托
        static NativeKeyFn hookDownDel;
        static NativeKeyFn hookHoldDel;
        static NativeKeyFn hookUpDel;
        static GCHandle gchDown, gchHold, gchUp;

        // JIT 5 字节跳转兜底备份
        static readonly List<DetourPatch> patches = new List<DetourPatch>();

        sealed class DetourPatch
        {
            public IntPtr Addr;
            public byte[] OrigBytes;
        }

        // 受管原生键 512 项 O(1) 路由表（索引 = 游戏原始 KeyCode 整数，值 = ActionDef）
        static readonly HotkeyActionDef[] nativeByKey = new HotkeyActionDef[512];

        public static void RefreshNativeTable(List<HotkeyActionDef> defs)
        {
            for (int i = 0; i < nativeByKey.Length; i++) nativeByKey[i] = null;
            if (defs == null) return;
            for (int i = 0; i < defs.Count; i++)
            {
                HotkeyActionDef d = defs[i];
                if (d != null && d.NativeKeyCode > 0 && d.NativeKeyCode < nativeByKey.Length)
                    nativeByKey[d.NativeKeyCode] = d;
            }
        }

        public static void Install()
        {
            if (installed) return;
            installed = true;

            try
            {
                BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                MethodInfo mDown = typeof(Input).GetMethod("GetKeyDownInt", bf, null, new Type[] { typeof(int) }, null);
                MethodInfo mHold = typeof(Input).GetMethod("GetKeyInt", bf, null, new Type[] { typeof(int) }, null);
                MethodInfo mUp = typeof(Input).GetMethod("GetKeyUpInt", bf, null, new Type[] { typeof(int) }, null);

                if (mDown == null || mHold == null || mUp == null)
                {
                    Mode = "fallback";
                    LastError = "UnityEngine.Input.GetKey*Int method not found";
                    Log.Line("InputHook WARN: " + LastError);
                    return;
                }

                IntPtr pOrigDown = mono_lookup_internal_call(mDown.MethodHandle.Value);
                IntPtr pOrigHold = mono_lookup_internal_call(mHold.MethodHandle.Value);
                IntPtr pOrigUp = mono_lookup_internal_call(mUp.MethodHandle.Value);

                if (pOrigDown == IntPtr.Zero || pOrigHold == IntPtr.Zero || pOrigUp == IntPtr.Zero)
                {
                    Mode = "fallback";
                    LastError = "mono_lookup_internal_call returned Zero";
                    Log.Line("InputHook WARN: " + LastError);
                    return;
                }

                origDown = (NativeKeyFn)Marshal.GetDelegateForFunctionPointer(pOrigDown, typeof(NativeKeyFn));
                origHold = (NativeKeyFn)Marshal.GetDelegateForFunctionPointer(pOrigHold, typeof(NativeKeyFn));
                origUp = (NativeKeyFn)Marshal.GetDelegateForFunctionPointer(pOrigUp, typeof(NativeKeyFn));

                // 方案 A：mono_add_internal_call（零机器码修改）
                hookDownDel = OnHookDown;
                hookHoldDel = OnHookHold;
                hookUpDel = OnHookUp;
                gchDown = GCHandle.Alloc(hookDownDel);
                gchHold = GCHandle.Alloc(hookHoldDel);
                gchUp = GCHandle.Alloc(hookUpDel);

                mono_add_internal_call("UnityEngine.Input::GetKeyDownInt", Marshal.GetFunctionPointerForDelegate(hookDownDel));
                mono_add_internal_call("UnityEngine.Input::GetKeyInt", Marshal.GetFunctionPointerForDelegate(hookHoldDel));
                mono_add_internal_call("UnityEngine.Input::GetKeyUpInt", Marshal.GetFunctionPointerForDelegate(hookUpDel));

                if (RunProbe())
                {
                    Mode = "icall";
                    ProbePassed = true;
                    Log.Line("InputHook installed cleanly (mode=icall, probe=PASS)");
                    return;
                }

                // 方案 B（自动兜底）：对已 JIT 编译的 icall 托管封装桩写 5 字节 E9 相对跳转
                Log.Line("InputHook icall probe miss -> trying jit-detour fallback...");
                if (TryInstallJitDetours(mDown, mHold, mUp) && RunProbe())
                {
                    Mode = "jit-detour";
                    ProbePassed = true;
                    Log.Line("InputHook installed cleanly (mode=jit-detour, probe=PASS)");
                    return;
                }

                RestoreDetours();
                Mode = "fallback";
                ProbePassed = false;
                LastError = "probe miss under both icall and jit-detour";
                Log.Line("InputHook WARN: " + LastError + " (Mod hotkeys remain active)");
            }
            catch (Exception e)
            {
                RestoreDetours();
                Mode = "fallback";
                ProbePassed = false;
                LastError = e.GetType().Name + ": " + e.Message;
                Errors.Record("inputhook.install", e);
                Log.Line("InputHook ERROR: " + LastError);
            }
        }

        public static bool RunProbe()
        {
            try
            {
                probeHits = 0;
                probeActive = true;
                bool dummy = Input.GetKeyDown(KeyCode.None);
                probeActive = false;
                if (dummy) { }
                return probeHits > 0;
            }
            catch (Exception e)
            {
                probeActive = false;
                LastError = e.GetType().Name + ": " + e.Message;
                return false;
            }
        }

        static bool TryInstallJitDetours(MethodInfo mDown, MethodInfo mHold, MethodInfo mUp)
        {
            IntPtr domain = mono_domain_get();
            if (domain == IntPtr.Zero) return false;

            MethodInfo tDown = typeof(InputHook).GetMethod("ManagedHookDown", BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo tHold = typeof(InputHook).GetMethod("ManagedHookHold", BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo tUp = typeof(InputHook).GetMethod("ManagedHookUp", BindingFlags.Static | BindingFlags.NonPublic);
            if (tDown == null || tHold == null || tUp == null) return false;

            if (!PatchOneMethod(domain, mDown, tDown)) return false;
            if (!PatchOneMethod(domain, mHold, tHold)) { RestoreDetours(); return false; }
            if (!PatchOneMethod(domain, mUp, tUp)) { RestoreDetours(); return false; }
            return true;
        }

        static bool PatchOneMethod(IntPtr domain, MethodInfo origMethod, MethodInfo hookMethod)
        {
            IntPtr dst = mono_compile_method(hookMethod.MethodHandle.Value);
            IntPtr src = mono_compile_method(origMethod.MethodHandle.Value);
            if (src == IntPtr.Zero || dst == IntPtr.Zero || src == dst) return false;

            IntPtr ji = mono_jit_info_table_find(domain, src);
            int codeSize = ji != IntPtr.Zero ? mono_jit_info_get_code_size(ji) : 0;
            if (codeSize > 0 && codeSize < 5)
            {
                LastError = origMethod.Name + " code_size=" + codeSize + " < 5";
                return false;
            }

            uint oldProt;
            if (!VirtualProtect(src, (UIntPtr)5, PAGE_EXECUTE_READWRITE, out oldProt))
            {
                LastError = "VirtualProtect failed for " + origMethod.Name;
                return false;
            }

            byte[] origBytes = new byte[5];
            Marshal.Copy(src, origBytes, 0, 5);
            DetourPatch p = new DetourPatch();
            p.Addr = src;
            p.OrigBytes = origBytes;
            patches.Add(p);

            int rel = unchecked((int)(dst.ToInt64() - src.ToInt64() - 5));
            byte[] jmp = new byte[] {
                0xE9,
                (byte)(rel & 0xFF),
                (byte)((rel >> 8) & 0xFF),
                (byte)((rel >> 16) & 0xFF),
                (byte)((rel >> 24) & 0xFF)
            };
            Marshal.Copy(jmp, 0, src, 5);
            uint unused;
            VirtualProtect(src, (UIntPtr)5, oldProt, out unused);
            return true;
        }

        static void RestoreDetours()
        {
            for (int i = 0; i < patches.Count; i++)
            {
                DetourPatch p = patches[i];
                try
                {
                    uint oldProt, unused;
                    if (VirtualProtect(p.Addr, (UIntPtr)5, PAGE_EXECUTE_READWRITE, out oldProt))
                    {
                        Marshal.Copy(p.OrigBytes, 0, p.Addr, 5);
                        VirtualProtect(p.Addr, (UIntPtr)5, oldProt, out unused);
                    }
                }
                catch { }
            }
            patches.Clear();
        }

        // ---- 物理键盘原语（直读原始 C++ 函数指针，绝不触发重映射递归）----

        public static bool RawGetKeyDown(int key)
        {
            if (key <= 0) return false;
            if (origDown != null) return origDown(key) != 0;
            try { return Input.GetKeyDown((KeyCode)key); } catch { return false; }
        }

        public static bool RawGetKey(int key)
        {
            if (key <= 0) return false;
            if (origHold != null) return origHold(key) != 0;
            try { return Input.GetKey((KeyCode)key); } catch { return false; }
        }

        public static bool RawGetKeyUp(int key)
        {
            if (key <= 0) return false;
            if (origUp != null) return origUp(key) != 0;
            try { return Input.GetKeyUp((KeyCode)key); } catch { return false; }
        }

        // ---- icall / jit-detour 钩子入口 ----

        static byte OnHookDown(int key) { return RouteKey(key, KeyPollKind.Down, origDown); }
        static byte OnHookHold(int key) { return RouteKey(key, KeyPollKind.Hold, origHold); }
        static byte OnHookUp(int key) { return RouteKey(key, KeyPollKind.Up, origUp); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool ManagedHookDown(int key) { return RouteKey(key, KeyPollKind.Down, origDown) != 0; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool ManagedHookHold(int key) { return RouteKey(key, KeyPollKind.Hold, origHold) != 0; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool ManagedHookUp(int key) { return RouteKey(key, KeyPollKind.Up, origUp) != 0; }

        static byte RouteKey(int key, KeyPollKind kind, NativeKeyFn fallbackOrig)
        {
            if (probeActive)
            {
                probeHits++;
                return 0;
            }

            if (key <= 0 || key >= nativeByKey.Length)
                return fallbackOrig != null ? fallbackOrig(key) : (byte)0;

            HotkeyActionDef def = nativeByKey[key];
            if (def == null)
                return fallbackOrig != null ? fallbackOrig(key) : (byte)0;

            TotalIntercepts++;

            // 录键中或冷却期 / HotkeyUI 打开期间屏蔽全部受管原生键防误触
            if (HotkeyEngine.ShouldSuppressNativeKeys())
                return 0;

            // 系统锁定 Esc 正常穿透原版行为（仅在上面一行录键态屏蔽），并支持右键等效合成 ESC
            if (def.Locked || key == 27)
            {
                byte raw = fallbackOrig != null ? fallbackOrig(key) : (byte)0;
                if (raw != 0) return raw;
                if (key == 27 && kind == KeyPollKind.Down && RightClickEsc.IsSyntheticEscThisFrame())
                {
                    TotalRemaps++;
                    return 1;
                }
                return 0;
            }

            // 正在输入文本框时屏蔽非功能原生键（避免输 C/Q/M/空格触发状态栏等）
            if (HotkeyEngine.IsTypingText() && IsTextSensitiveKey(key))
                return 0;

            bool matched = HotkeyEngine.EvaluateNativeAction(def, kind);
            if (matched) TotalRemaps++;
            return matched ? (byte)1 : (byte)0;
        }

        static bool IsTextSensitiveKey(int key)
        {
            if (key >= 97 && key <= 122) return true;   // A..Z
            if (key >= 48 && key <= 57) return true;    // 0..9
            if (key == 32) return true;                 // Space
            return false;
        }

        public static string Status()
        {
            return "mode=" + Mode +
                   " probe=" + (ProbePassed ? "PASS" : "FAIL") +
                   " intercepts=" + TotalIntercepts +
                   " triggers=" + TotalRemaps +
                   (string.IsNullOrEmpty(LastError) ? "" : (" lastErr=" + LastError));
        }
    }
}
