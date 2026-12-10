// Engine.cs - MapSpeed 核心：重写 PlayerController 的两个速度参数，原版管线自动生效。
//
// 机制（IL 实证，见 docs/design.md 与 analysis\ilall-PlayerController.txt）：
//   PlayerController.Start()（每次场景加载）：
//     q = PlayerStatus.m_Instance.GetPropert(1,4)          —— 轻功（上限100；转世神童天赋120）
//     m_fAddSpeed = (40 < q <= 120) ? (q-40)/80 : 0        —— 冲刺加成 [0,1]
//     m_fBaseSpeed = 5；m_fNowSpeed = m_fMoveSpeed = 5；NavMeshAgent.speed = 5
//   PlayerController.UpdateMoveSpeed()（每帧，按住左键时）：
//     0.5s 线性升至 base×(1+add)，松开 0.5s 回落；写 NavMeshAgent.speed 与 run 动画速度(=now/base)
//   速度参数仅 Start() 写入（TalkStop/ReSetMoveDate/ResetNav 等不触碰；跳跃用独立 m_fJumpSpeed=8）。
//
// 因此本 Mod 只需按配置重写 m_fBaseSpeed/m_fAddSpeed：
//   倍率   ：base' = 5×mult，add' = vanillaAdd(q)        → 速度 = 原版×mult
//   上下限 ：base' = min，  add' = (max-min)/min×vanillaAdd(q) → 步行=min，冲刺(q)=min+(max-min)×vanillaAdd(q)
// 默认参数（1.0x / 5 / 10）下目标==原版，零写入。base 变化时按比例同步 now/dec/move/agent.speed，
// 按住/回落中途改配不跳变；动画速度比值由原版管线自动保持一致。停用写回原版值，零残留。
using System;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace MapSpeed
{
    public static class Engine
    {
        const float Eps = 0.001f;

        static Type tPC, tPS;
        static FieldInfo fPcInstance;      // PlayerController.m_Instance（静态）
        static FieldInfo fPsInstance;      // PlayerStatus.m_Instance（静态）
        static FieldInfo fBase, fAdd, fNow, fMove, fDec, fMouse, fPlayer;
        static MethodInfo mGetPropert;     // PlayerStatus.GetPropert(int,int)
        static bool resolved;
        static string resolveNote = "";

        // 最近一次 Apply/Restore 的观测值（status 用）
        public static bool PcPresent { get; private set; }
        public static int LastQ { get; private set; }
        public static float LastVanillaAdd { get; private set; }
        public static float LastTargetBase { get; private set; }
        public static float LastTargetAdd { get; private set; }
        public static string ResolveNote { get { return resolveNote; } }

        // ── 原版公式（逐点复刻 Start() 的窗口，含转世神童 q=120） ──
        public static float VanillaAdd(int q)
        {
            return (q > 40 && q <= 120) ? (q - 40) / 80f : 0f;
        }

        // 纯函数：给定配置与轻功 → 目标参数（Apply 与 selftest 共用）
        public static void TargetsFor(string mode, float mult, float min, float max, int q,
                                      out float targetBase, out float targetAdd)
        {
            float vadd = VanillaAdd(q);
            if (mode == Config.ModeBounds)
            {
                targetBase = min;
                targetAdd = min > 0.01f ? (max - min) / min * vadd : 0f;
            }
            else
            {
                targetBase = Config.VanillaBase * mult;
                targetAdd = vadd;
            }
        }

        // ── 反射解析（游戏程序集已在内存解密，Util.Find 直读活体类型） ──
        public static bool Resolve()
        {
            if (resolved) return true;
            resolveNote = "";
            try
            {
                tPC = Util.Find("PlayerController");
                tPS = Util.Find("Heluo.Wulin.PlayerStatus");
                if (tPC == null || tPS == null)
                { resolveNote = "类型缺失 PlayerController=" + (tPC != null) + " PlayerStatus=" + (tPS != null); return false; }

                fPcInstance = Util.FindField(tPC, "m_Instance");
                fPsInstance = Util.FindField(tPS, "m_Instance");
                fBase = Util.FindField(tPC, "m_fBaseSpeed");
                fAdd = Util.FindField(tPC, "m_fAddSpeed");
                fNow = Util.FindField(tPC, "m_fNowSpeed");
                fMove = Util.FindField(tPC, "m_fMoveSpeed");
                fDec = Util.FindField(tPC, "m_fDecSpeed");
                fMouse = Util.FindField(tPC, "m_bMouseLDown");
                fPlayer = Util.FindField(tPC, "m_Player");
                mGetPropert = Util.MethodByArity(tPS, "GetPropert", 2);

                if (fPcInstance == null || fBase == null || fAdd == null || fNow == null ||
                    fMove == null || fDec == null || fPlayer == null || mGetPropert == null)
                {
                    resolveNote = "字段/方法缺失 base=" + (fBase != null) + " add=" + (fAdd != null) +
                                  " now=" + (fNow != null) + " move=" + (fMove != null) +
                                  " dec=" + (fDec != null) + " player=" + (fPlayer != null) +
                                  " GetPropert=" + (mGetPropert != null);
                    return false;
                }
                resolved = true;
                resolveNote = "PlayerController + PlayerStatus.GetPropert(1,4) 解析完成";
                return true;
            }
            catch (Exception e)
            {
                resolveNote = e.GetType().Name + ": " + e.Message;
                Errors.Record("resolve", e);
                return false;
            }
        }

        static object Pc()
        {
            return fPcInstance != null ? fPcInstance.GetValue(null) : null;
        }

        static int ReadQ()
        {
            object ps = fPsInstance != null ? fPsInstance.GetValue(null) : null;
            if (ps == null) return 0;
            return (int)mGetPropert.Invoke(ps, new object[] { 1, 4 });
        }

        // ── 应用（Driver 每 0.5s；目标==当前则零写入） ──
        public static int Apply()
        {
            if (!Resolve()) return 0;
            object pc = Pc();
            PcPresent = pc != null;
            if (pc == null) return 0;   // 标题/养成/战斗/小游戏：无步行控制器

            int q = ReadQ();
            float vadd = VanillaAdd(q);
            float tb, ta;
            TargetsFor(Config.Mode, Config.Mult, Config.Min, Config.Max, q, out tb, out ta);
            LastQ = q; LastVanillaAdd = vadd; LastTargetBase = tb; LastTargetAdd = ta;

            int n = WriteTargets(pc, tb, ta);
            if (n > 0 && Config.Verbose)
                Log.Line("apply: q=" + q + " vadd=" + vadd.ToString("0.###") +
                         " base=" + tb.ToString("0.###") + " add=" + ta.ToString("0.###") +
                         " (mode=" + Config.Mode + ")");
            return n;
        }

        // ── 还原（门控停用翻转时一次；写回原版参数） ──
        public static int Restore()
        {
            if (!Resolve()) return 0;
            object pc = Pc();
            PcPresent = pc != null;
            if (pc == null) return 0;   // 无实例无需还原（下次场景 Start() 自写原版值）

            int q = ReadQ();
            float tb = Config.VanillaBase, ta = VanillaAdd(q);
            LastQ = q; LastVanillaAdd = ta; LastTargetBase = tb; LastTargetAdd = ta;
            int n = WriteTargets(pc, tb, ta);
            if (n > 0) Log.Line("restore: base=5 add=" + ta.ToString("0.###") + " (q=" + q + ") 原版移速已还原");
            return n;
        }

        // 写入目标参数；base 变化时按 ratio 同步 now/dec/move/agent.speed（保持冲刺/回落相位）。
        static int WriteTargets(object pc, float tb, float ta)
        {
            float cb = (float)fBase.GetValue(pc);
            float ca = (float)fAdd.GetValue(pc);
            bool baseChanged = Math.Abs(cb - tb) > Eps;
            bool addChanged = Math.Abs(ca - ta) > Eps;
            if (!baseChanged && !addChanged) return 0;

            if (baseChanged)
            {
                float now = (float)fNow.GetValue(pc);
                float dec = (float)fDec.GetValue(pc);
                if (cb > 0.01f)
                {
                    float ratio = tb / cb;
                    now *= ratio;
                    dec *= ratio;
                }
                else { now = tb; dec = 0f; }
                fNow.SetValue(pc, now);
                fDec.SetValue(pc, dec);
                fMove.SetValue(pc, now);
                NavMeshAgent agent = fPlayer.GetValue(pc) as NavMeshAgent;
                if (agent != null) agent.speed = now;
            }
            fBase.SetValue(pc, tb);
            fAdd.SetValue(pc, ta);
            return 1;
        }

        // ── 状态（REPL speed status） ──
        public static string Status()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("MapSpeed status " + DateTime.Now.ToString("HH:mm:ss"));
            sb.AppendLine("config: mode=" + Config.Mode + " mult=" + Config.MultText(Config.Mult) +
                          " min=" + Config.Min.ToString("0.##") + " max=" + Config.Max.ToString("0.##") +
                          " log=" + (Config.Verbose ? 1 : 0));
            sb.AppendLine("resolve: " + (resolved ? "OK" : "FAIL") + " (" + resolveNote + ")");
            string modsDir = System.IO.Path.GetDirectoryName(Mod.Root);
            bool gate = true;
            try { gate = ManagerState.IsEnabled(modsDir, Mod.Name); } catch { }
            sb.AppendLine("gate: " + (gate ? "ENABLED" : "DISABLED"));
            sb.AppendLine("scene: " + Application.loadedLevelName);

            if (!Resolve()) return sb.ToString();
            object pc = Pc();
            PcPresent = pc != null;
            if (pc == null)
            {
                sb.AppendLine("PlayerController.m_Instance = null（非步行场景：标题/养成/战斗/小游戏）");
                return sb.ToString();
            }
            int q = ReadQ();
            float vadd = VanillaAdd(q);
            float tb, ta;
            TargetsFor(Config.Mode, Config.Mult, Config.Min, Config.Max, q, out tb, out ta);
            float cb = (float)fBase.GetValue(pc);
            float ca = (float)fAdd.GetValue(pc);
            float now = (float)fNow.GetValue(pc);
            float move = (float)fMove.GetValue(pc);
            float dec = (float)fDec.GetValue(pc);
            bool mouse = fMouse != null && (bool)fMouse.GetValue(pc);
            NavMeshAgent agent = fPlayer.GetValue(pc) as NavMeshAgent;
            sb.AppendLine("qinggong q=" + q + "  vanillaAdd=" + vadd.ToString("0.###") +
                          "  原版步行=5 原版冲刺=" + (5f * (1f + vadd)).ToString("0.###"));
            sb.AppendLine("current: base=" + cb.ToString("0.###") + " add=" + ca.ToString("0.###") +
                          " now=" + now.ToString("0.###") + " move=" + move.ToString("0.###") +
                          " dec=" + dec.ToString("0.###") + " mouseLDown=" + mouse +
                          " agent.speed=" + (agent != null ? agent.speed.ToString("0.###") : "null"));
            sb.AppendLine("target : base=" + tb.ToString("0.###") + " add=" + ta.ToString("0.###") +
                          " → 步行=" + tb.ToString("0.###") + " 满冲刺=" + (tb * (1f + ta)).ToString("0.###"));
            sb.AppendLine(Math.Abs(cb - tb) <= Eps && Math.Abs(ca - ta) <= Eps ? "applied: YES" : "applied: NO（等待 Driver 下一 tick）");
            return sb.ToString();
        }

        // ── 字段可写往返（selftest；pc 存在时 base +0.5 再写回） ──
        public static bool FieldRoundTrip(out string detail)
        {
            detail = "";
            if (!Resolve()) { detail = resolveNote; return false; }
            object pc = Pc();
            if (pc == null) { detail = "PlayerController.m_Instance=null（非步行场景，跳过）"; return false; }
            try
            {
                float orig = (float)fBase.GetValue(pc);
                float probe = orig + 0.5f;
                fBase.SetValue(pc, probe);
                float back = (float)fBase.GetValue(pc);
                fBase.SetValue(pc, orig);
                bool ok = Math.Abs(back - probe) < Eps && Math.Abs((float)fBase.GetValue(pc) - orig) < Eps;
                detail = "base " + orig.ToString("0.###") + " -> " + probe.ToString("0.###") + " -> " + orig.ToString("0.###");
                return ok;
            }
            catch (Exception e) { detail = e.GetType().Name + ": " + e.Message; return false; }
        }
    }
}