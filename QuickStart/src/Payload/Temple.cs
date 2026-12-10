// Temple.cs - QuickStart 圣堂之力覆盖：捏人界面把可用圣堂之力绝对值设为 X（固定 0..10）。
//
// 机制（IL 实证 Mods\ModManager\logs\ilall-UIStart.txt）：
//   ShowCreatePlayerBackground() 从 RoundManager.GetTemplePowerCount()（周目存档，随通关递增）
//   读出真实值，写入 m_iTemplePowerCount(总预算) 与 m_iNowTemplePowerCount(剩余可用)，清锁，
//   再 UpdateTemple()+RandomValue()。UpdateTemple 用剩余点数算属性随机上限：
//     m_iMax=剩余*10+30, m_iMaxHp=剩余*100+800, m_iMaxMp=剩余*100+400，并刷新 10 个图标。
//   TemplePowerLockOnClick 锁定-1/解锁+1（剩余>0 才能锁），维持 剩余+已锁数=总量。
//   BtnPlayerOkOnClick 把随机出的 m_ValueArray 写入 PlayerStatus（点数本身不入档）。
//
// 本 Mod 只覆盖这两个 UI 临时字段，绝不写 RoundManager/PlayerPrefs/存档 → 通关累加原逻辑零干预。
// 每次进入捏人界面重取基线（=原生刚设的真实值），覆盖为 X；重置/删键/停用还原（保留已锁定组，
// 已锁数超出真实预算时回退原生清锁）。无键=不覆盖，游戏走原版链路。
using System;
using System.Reflection;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace QuickStart
{
    public static class Temple
    {
        public const int Min = 0;    // 下限：游戏自身下限
        public const int Max = 10;   // 上限：圣堂之力图标数（Q7=B，不改 UI 布局）

        static bool resolved;
        static string resolveNote = "";
        static Type tStart;
        static FieldInfo fTotal, fNow, fLocks, fCreateBg;
        static MethodInfo mUpdateTemple, mRandomValue;

        // 本次捏人会话状态（离开界面即清，下次进入重取基线）
        static bool applied;        // 已对当前进入覆盖
        static int baseline;        // 进入时的真实值（原生刚从 RoundManager 读出）
        static int overrideX;       // 当前覆盖目标
        static float nextTick;

        public static bool Resolved { get { return resolved; } }
        public static string ResolveNote { get { return resolveNote; } }
        public static bool Applied { get { return applied; } }
        public static int Baseline { get { return baseline; } }

        public static int Clamp(int v) { return v < Min ? Min : (v > Max ? Max : v); }

        // ── 反射解析（游戏程序集已在内存解密，Util.Find 直读活体类型） ──
        public static bool Resolve()
        {
            if (resolved) return true;
            resolved = false; resolveNote = "";
            try
            {
                tStart = Util.Find("Heluo.Wulin.UI.UIStart");
                if (tStart != null)
                {
                    fTotal = Util.FindField(tStart, "m_iTemplePowerCount");
                    fNow = Util.FindField(tStart, "m_iNowTemplePowerCount");
                    fLocks = Util.FindField(tStart, "m_bTempleLockList");
                    fCreateBg = Util.FindField(tStart, "m_CreatePlayerBackground");
                    mUpdateTemple = Util.MethodByArity(tStart, "UpdateTemple", 0);
                    mRandomValue = Util.MethodByArity(tStart, "RandomValue", 0);
                }
                resolved = tStart != null && fTotal != null && fNow != null && fCreateBg != null
                           && mUpdateTemple != null;
                resolveNote = "start=" + (tStart != null) + " total=" + (fTotal != null) +
                              " now=" + (fNow != null) + " locks=" + (fLocks != null) +
                              " bg=" + (fCreateBg != null) + " update=" + (mUpdateTemple != null) +
                              " random=" + (mRandomValue != null);
                return resolved;
            }
            catch (Exception e)
            {
                resolveNote = e.GetType().Name + ": " + e.Message;
                Errors.Record("temple-resolve", e);
                return false;
            }
        }

        // ── 每帧驱动（Driver 调用）+ 0.15s 节流。gateEnabled=Mod 启用。 ──
        // 注意：与 Engine.Tick 不同，停用时不提前 return —— 需要还原已覆盖的字段。
        public static void Tick(bool gateEnabled)
        {
            if (Time.realtimeSinceStartup < nextTick) return;
            nextTick = Time.realtimeSinceStartup + 0.15f;
            try
            {
                if (!Resolve()) return;
                object start = Util.GetLayer(tStart);
                bool active = start != null && CreationActive(start);

                // 离开捏人界面：清状态（临时字段已无意义，下次进入重取基线）
                if (!active) { applied = false; return; }

                bool want = gateEnabled && Config.HasTemple;   // 启用且有键才覆盖
                if (!want)
                {
                    if (applied) Restore(start);   // 无键/删键/停用 → 还原真实值
                    return;
                }

                int x = Clamp(Config.Temple);
                if (!applied)
                {
                    // 新进入：取基线（原生刚设的真实值），覆盖为 X
                    baseline = GetInt(start, fTotal);
                    overrideX = x;
                    SetInt(start, fTotal, x);
                    SetInt(start, fNow, x);
                    Refresh(start);
                    applied = true;
                    Log.Line("temple: enter creation baseline=" + baseline + " override=" + x);
                }
                else if (x != overrideX)
                {
                    // 覆盖目标变了（F9 中途调整）：以当前剩余推算已锁数，保留锁定重设
                    int locked = overrideX - GetInt(start, fNow);
                    if (locked < 0) locked = 0;
                    overrideX = x;
                    SetInt(start, fTotal, x);
                    if (locked <= x) SetInt(start, fNow, x - locked);
                    else { ClearLocks(start); SetInt(start, fNow, x); }  // 锁超出新预算→清锁回满
                    Refresh(start);
                    if (Config.Verbose) Log.Line("temple: retarget=" + x + " locked=" + locked);
                }
            }
            catch (Exception e)
            {
                Errors.Record("temple-tick", e);
                if (Config.Verbose) Log.Line("temple tick " + e.GetType().Name + ": " + e.Message);
            }
        }

        static void Refresh(object start)
        {
            try { if (mUpdateTemple != null) mUpdateTemple.Invoke(start, null); } catch { }
            try { if (mRandomValue != null) mRandomValue.Invoke(start, null); } catch { }
        }

        // 还原：总量←基线；剩余←当前剩余+(基线−X)（保留已锁定组）。
        // 若已锁数>基线（把 X 调到比真实还小且锁超了）→ 回退原生初始化（清锁、总=剩=基线）。
        public static void Restore(object start)
        {
            if (start == null) start = Util.GetLayer(tStart);
            if (start == null || !applied) { applied = false; return; }
            int curNow = GetInt(start, fNow);
            int locked = overrideX - curNow;
            if (locked < 0) locked = 0;
            if (locked > baseline)
            {
                ClearLocks(start);
                SetInt(start, fTotal, baseline);
                SetInt(start, fNow, baseline);
                Refresh(start);
                Log.Line("temple: restore (locks " + locked + " > baseline " + baseline + ") -> native reset");
            }
            else
            {
                int now = curNow + (baseline - overrideX);
                if (now < 0) now = 0;
                if (now > baseline) now = baseline;
                SetInt(start, fTotal, baseline);
                SetInt(start, fNow, now);
                try { if (mUpdateTemple != null) mUpdateTemple.Invoke(start, null); } catch { }
                Log.Line("temple: restore baseline=" + baseline + " now=" + now + " locked=" + locked);
            }
            applied = false;
        }

        // 停用/重置时由 REPL/Driver 调用（可能不在捏人界面）。
        public static void RestoreIfApplied()
        {
            if (!applied) return;
            object start = Util.GetLayer(tStart);
            if (start != null && CreationActive(start)) Restore(start);
            else applied = false;   // 已离开界面，临时字段无意义
        }

        static void ClearLocks(object start)
        {
            if (fLocks == null) return;
            try
            {
                bool[] arr = fLocks.GetValue(start) as bool[];
                if (arr != null) for (int i = 0; i < arr.Length; i++) arr[i] = false;
            }
            catch { }
        }

        static bool CreationActive(object start)
        {
            if (fCreateBg == null) return false;
            try
            {
                object ctrl = fCreateBg.GetValue(start);
                GameObject go = Util.ControlGo(ctrl);
                return go != null && go.activeInHierarchy;
            }
            catch { return false; }
        }

        public static int LockedCount(object start)
        {
            if (start == null || fLocks == null) return 0;
            try
            {
                bool[] arr = fLocks.GetValue(start) as bool[];
                if (arr == null) return 0;
                int n = 0; foreach (bool b in arr) if (b) n++;
                return n;
            }
            catch { return 0; }
        }

        static int GetInt(object o, FieldInfo f)
        {
            if (f == null || o == null) return 0;
            try { return Convert.ToInt32(f.GetValue(o)); } catch { return 0; }
        }
        static void SetInt(object o, FieldInfo f, int v)
        {
            if (f == null || o == null) return;
            try { f.SetValue(o, v); } catch { }
        }

        // ── 诊断 ──
        public static string Status()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("temple: resolve=" + (resolved ? "OK" : "FAIL") + "  " + resolveNote);
            sb.AppendLine("config: " + (Config.HasTemple ? ("temple=" + Config.Temple) : "(无键=原版)") +
                          "  range=" + Min + ".." + Max);
            object start = Util.GetLayer(tStart);
            bool active = start != null && CreationActive(start);
            sb.AppendLine("creation=" + active + " applied=" + applied + " baseline=" + baseline +
                          " overrideX=" + overrideX);
            if (start != null)
                sb.AppendLine("fields: total=" + GetInt(start, fTotal) + " now=" + GetInt(start, fNow) +
                              " locked=" + LockedCount(start));
            return sb.ToString();
        }

        public static string SelfTest()
        {
            StringBuilder sb = new StringBuilder();
            int pass = 0, fail = 0;
            sb.AppendLine("temple selftest " + DateTime.Now.ToString("HH:mm:ss"));
            Check(sb, ref pass, ref fail, "Resolve()", Resolve(), resolveNote);
            Check(sb, ref pass, ref fail, "m_iTemplePowerCount", fTotal != null, "总预算字段");
            Check(sb, ref pass, ref fail, "m_iNowTemplePowerCount", fNow != null, "剩余字段");
            Check(sb, ref pass, ref fail, "m_bTempleLockList", fLocks != null, "锁定数组");
            Check(sb, ref pass, ref fail, "m_CreatePlayerBackground", fCreateBg != null, "捏人背景");
            Check(sb, ref pass, ref fail, "UpdateTemple", mUpdateTemple != null, "刷新上限/图标");
            Check(sb, ref pass, ref fail, "RandomValue", mRandomValue != null, "重随属性");
            sb.AppendLine("summary: " + pass + " pass, " + fail + " fail");
            return sb.ToString();
        }
        static void Check(StringBuilder sb, ref int pass, ref int fail, string name, bool ok, string detail)
        {
            if (ok) { pass++; sb.AppendLine("[PASS] " + name + "  (" + detail + ")"); }
            else { fail++; sb.AppendLine("[FAIL] " + name + "  (" + detail + ")"); }
        }
    }
}
