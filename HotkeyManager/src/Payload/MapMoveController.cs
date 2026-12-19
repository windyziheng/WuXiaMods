// MapMoveController.cs - 大地图与城镇步行场景统一八向键盘移动控制器。
//
// 特性：
//   * 主相机水平投影基底 + 对角线单位归一化（8 方向速率完全一致，无 √2 加速）
//   * 通过 HotkeyEngine 读取可自定义的 mapmove.up/down/left/right 键位（默认 WASD，一键切换方向键/关闭）
//   * 驱动原版 PlayerController.m_bMouseLDown 触发轻功冲刺渐变，并与 MapSpeed 倍率/上下限完美兼容
//   * 鼠标左键按住立即让位给点击寻路；对话/剧情/弹窗/小游戏/战斗自动安全停走
using System;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace HotkeyManager
{
    public static class MapMoveController
    {
        public static long TotalMoveFrames { get; private set; }
        public static bool IsMovingNow { get { return wasKeyMoving; } }

        static bool wasKeyMoving;
        static bool keyDrivingSprint;

        // 模拟移动测试状态（hk move sim）
        static int simH, simV, simFrames;
        static Vector3 simStartPos, simLastPos;
        static float simMovedDist;
        static bool simHasStart;

        // 反射缓存
        static bool resolved;
        static Type tPC, tGG, tUiTime;
        static FieldInfo fPcInst, fAgent, fTarget, fDest, fDist, fOldDist, fAnimState;
        static FieldInfo fMouseLDown, fMouseDownTime, fNowSpeed, fBaseSpeed, fDecSpeed;
        static FieldInfo fDontClick, fOpenStore, fJumpIng, fBigJump, fCFormTime;
        static FieldInfo fMovie, fCFormOpen, fSmallGame, fTalk, fBattle, fLoading, fUIStart, fUIDevelop, fUIEnd;
        static FieldInfo fBtnProDown;

        static void EnsureReflect()
        {
            if (resolved) return;
            resolved = true;
            try
            {
                BindingFlags bfs = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                BindingFlags bfi = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

                tPC = Util.Find("PlayerController");
                if (tPC != null)
                {
                    fPcInst = tPC.GetField("m_Instance", bfs);
                    fAgent = tPC.GetField("m_Player", bfi);
                    fTarget = tPC.GetField("m_Target", bfi);
                    fDest = tPC.GetField("m_DestinationPosition", bfi);
                    fDist = tPC.GetField("m_fDestinationDistance", bfi);
                    fOldDist = tPC.GetField("m_fOldDestinationDistance", bfi);
                    fAnimState = tPC.GetField("m_CtrlAnimState", bfi);
                    fMouseLDown = tPC.GetField("m_bMouseLDown", bfi);
                    fMouseDownTime = tPC.GetField("m_fMouseDownTime", bfi);
                    fNowSpeed = tPC.GetField("m_fNowSpeed", bfi);
                    fBaseSpeed = tPC.GetField("m_fBaseSpeed", bfi);
                    fDecSpeed = tPC.GetField("m_fDecSpeed", bfi);
                    fDontClick = tPC.GetField("m_bDontClick", bfi);
                    fOpenStore = tPC.GetField("m_bOpenStore", bfi);
                    fJumpIng = tPC.GetField("m_bJumpIng", bfi);
                    fBigJump = tPC.GetField("m_bBigJump", bfi);
                    fCFormTime = tPC.GetField("m_cFormTime", bfi);
                }

                tGG = Util.Find("GameGlobal");
                if (tGG != null)
                {
                    fMovie = tGG.GetField("m_bMovie", bfs);
                    fCFormOpen = tGG.GetField("m_bCFormOpen", bfs);
                    fSmallGame = tGG.GetField("m_bPlayingSmallGame", bfs);
                    fTalk = tGG.GetField("m_bPlayerTalk", bfs);
                    fBattle = tGG.GetField("m_bBattle", bfs);
                    fLoading = tGG.GetField("m_bLoading", bfs);
                    fUIStart = tGG.GetField("m_bUIStart", bfs);
                    fUIDevelop = tGG.GetField("m_bUIDevelop", bfs);
                    fUIEnd = tGG.GetField("m_bUIEnd", bfs);
                }

                tUiTime = Util.Find("UITime") ?? Util.Find("Heluo.Wulin.UI.UITime");
                if (tUiTime != null)
                    fBtnProDown = tUiTime.GetField("m_bBtnProDown", bfi);
            }
            catch (Exception e)
            {
                Errors.Record("hk.mapmove.reflect", e);
            }
        }

        public static void OnSceneChanged()
        {
            wasKeyMoving = false;
            keyDrivingSprint = false;
            simFrames = 0;
        }

        public static string StartSim(int vx, int vz, int frames)
        {
            EnsureReflect();
            object pc = fPcInst != null ? fPcInst.GetValue(null) : null;
            Component pcComp;
            NavMeshAgent agent;
            if (!CanMoveNow(pc, out pcComp, out agent))
                return "FAIL cannot move in current scene (scene=" + Application.loadedLevelName + " pcPresent=" + (pc != null) + ")";

            simH = vx < 0 ? -1 : (vx > 0 ? 1 : 0);
            simV = vz < 0 ? -1 : (vz > 0 ? 1 : 0);
            simFrames = Math.Max(1, Math.Min(frames, 120));
            simStartPos = pcComp.transform.position;
            simLastPos = simStartPos;
            simMovedDist = 0f;
            simHasStart = true;
            return "sim started (" + simH + "," + simV + ") frames=" + simFrames +
                   " start=(" + simStartPos.x.ToString("F2") + "," + simStartPos.z.ToString("F2") + ")";
        }

        public static string Status()
        {
            EnsureReflect();
            object pc = fPcInst != null ? fPcInst.GetValue(null) : null;
            Component pcComp;
            NavMeshAgent agent;
            bool canMove = CanMoveNow(pc, out pcComp, out agent);
            int anim = pc != null ? ReadIntField(fAnimState, pc, -1) : -1;
            string posStr = pcComp != null
                ? ("(" + pcComp.transform.position.x.ToString("F2") + "," + pcComp.transform.position.z.ToString("F2") + ")")
                : "none";
            string simStr = simHasStart
                ? (" simRem=" + simFrames + " lastSimDist=" + simMovedDist.ToString("F3"))
                : "";
            return "scene=" + Application.loadedLevelName +
                   " style=" + HotkeyRegistry.MapMoveStyle +
                   " enabled=" + (HotkeyRegistry.MapMoveEnabled ? 1 : 0) +
                   " pcPresent=" + (pc != null) +
                   " canMove=" + canMove +
                   " moving=" + wasKeyMoving +
                   " animState=" + anim +
                   " frames=" + TotalMoveFrames +
                   " pos=" + posStr +
                   simStr;
        }

        public static void TickLate()
        {
            EnsureReflect();
            if (fPcInst == null) return;

            object pc = null;
            try { pc = fPcInst.GetValue(null); } catch { }
            Component pcComp;
            NavMeshAgent agent;
            bool canMove = CanMoveNow(pc, out pcComp, out agent);

            if (!canMove)
            {
                if (wasKeyMoving) StopKeyboardMove(pc, agent, true);
                simFrames = 0;
                return;
            }

            // 物理鼠标左键按住时，立即让位给点击寻路/拖拽移动
            if (Input.GetMouseButton(0))
            {
                if (wasKeyMoving)
                {
                    wasKeyMoving = false;
                    keyDrivingSprint = false;
                }
                return;
            }

            int h = 0, v = 0;
            bool isSimFrame = false;
            if (simFrames > 0)
            {
                h = simH;
                v = simV;
                simFrames--;
                isSimFrame = true;
            }
            else if (HotkeyRegistry.MapMoveEnabled)
            {
                if (HotkeyEngine.IsComboHeld(HotkeyRegistry.GetCombo("mapmove.up"))) v += 1;
                if (HotkeyEngine.IsComboHeld(HotkeyRegistry.GetCombo("mapmove.down"))) v -= 1;
                if (HotkeyEngine.IsComboHeld(HotkeyRegistry.GetCombo("mapmove.right"))) h += 1;
                if (HotkeyEngine.IsComboHeld(HotkeyRegistry.GetCombo("mapmove.left"))) h -= 1;
            }

            if (h == 0 && v == 0)
            {
                if (wasKeyMoving) StopKeyboardMove(pc, agent, true);
                return;
            }

            ApplyKeyboardMove(pc, pcComp, agent, h, v);
            if (isSimFrame && simHasStart)
            {
                simLastPos = pcComp.transform.position;
                Vector2 a = new Vector2(simStartPos.x, simStartPos.z);
                Vector2 b = new Vector2(simLastPos.x, simLastPos.z);
                simMovedDist = Vector2.Distance(a, b);
            }
        }

        static bool CanMoveNow(object pc, out Component pcComp, out NavMeshAgent agent)
        {
            pcComp = pc as Component;
            agent = null;
            if (!HotkeyRegistry.MapMoveEnabled) return false;
            if (pc == null || pcComp == null) return false;
            if (!pcComp.gameObject.activeInHierarchy) return false;

            if (HotkeyEngine.ShouldSuppressNativeKeys() || HotkeyEngine.IsTypingText()) return false;

            if (ReadStaticBool(fMovie) || ReadStaticBool(fCFormOpen) || ReadStaticBool(fSmallGame) ||
                ReadStaticBool(fTalk) || ReadStaticBool(fBattle) || ReadStaticBool(fLoading) ||
                ReadStaticBool(fUIStart) || ReadStaticBool(fUIDevelop) || ReadStaticBool(fUIEnd))
                return false;

            if (ReadBoolField(fDontClick, pc) || ReadBoolField(fOpenStore, pc) ||
                ReadBoolField(fJumpIng, pc) || ReadBoolField(fBigJump, pc))
                return false;

            if (IsProBtnDown(pc)) return false;

            int anim = ReadIntField(fAnimState, pc, 0);
            if (anim == 3) return false; // 对话状态锁

            if (fAgent != null) agent = fAgent.GetValue(pc) as NavMeshAgent;
            if (agent == null || !agent.isActiveAndEnabled) return false;
            if (agent.isOnOffMeshLink) return false;
            return true;
        }

        static void ApplyKeyboardMove(object pc, Component pcComp, NavMeshAgent agent, int h, int v)
        {
            // 计算主相机水平投影方向（垂直屏幕上方与右方）
            Vector3 fwd = Vector3.forward;
            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector3 cf = cam.transform.forward;
                cf.y = 0f;
                if (cf.sqrMagnitude < 0.0004f)
                {
                    cf = cam.transform.up;
                    cf.y = 0f;
                }
                if (cf.sqrMagnitude > 0.0004f)
                {
                    cf.Normalize();
                    fwd = cf;
                }
            }
            Vector3 rightVec = new Vector3(fwd.z, 0f, -fwd.x);
            Vector3 worldDir = fwd * v + rightVec * h;
            if (worldDir.sqrMagnitude < 0.0001f) return;
            worldDir.Normalize();

            if (!wasKeyMoving)
            {
                wasKeyMoving = true;
                try { agent.Resume(); } catch { }
                if (fMouseLDown != null) fMouseLDown.SetValue(pc, true);
                if (fMouseDownTime != null) fMouseDownTime.SetValue(pc, Time.time);
                keyDrivingSprint = true;
            }

            if (fTarget != null) fTarget.SetValue(pc, null);
            try { if (agent.hasPath) agent.ResetPath(); } catch { }

            float speed = ReadFloatField(fNowSpeed, pc, 0f);
            if (speed < 0.01f) speed = agent.speed > 0.01f ? agent.speed : 5f;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            if (dt > 0f)
            {
                try { agent.Move(worldDir * (speed * dt)); } catch { }
                Quaternion targetRot = Quaternion.LookRotation(worldDir);
                pcComp.transform.rotation = Quaternion.Slerp(pcComp.transform.rotation, targetRot, Mathf.Min(1f, dt * 15f));
            }

            Vector3 pos = pcComp.transform.position;
            if (fDest != null) fDest.SetValue(pc, pos + worldDir * 10f);
            if (fDist != null) fDist.SetValue(pc, 10f);
            if (fOldDist != null) fOldDist.SetValue(pc, 999f);
            WriteAnimState(pc, 1); // ControlAnimationState.Run

            TotalMoveFrames++;
        }

        static void StopKeyboardMove(object pc, NavMeshAgent agent, bool releaseMouseFlag)
        {
            wasKeyMoving = false;
            if (pc == null) { keyDrivingSprint = false; return; }

            try
            {
                Component pcComp = pc as Component;
                if (pcComp != null && fDest != null) fDest.SetValue(pc, pcComp.transform.position);
                if (fDist != null) fDist.SetValue(pc, 0f);
                if (fOldDist != null) fOldDist.SetValue(pc, 0f);
                WriteAnimState(pc, 0); // ControlAnimationState.Stand

                if (keyDrivingSprint && releaseMouseFlag)
                {
                    float nowSp = ReadFloatField(fNowSpeed, pc, 5f);
                    float baseSp = ReadFloatField(fBaseSpeed, pc, 5f);
                    if (fMouseLDown != null) fMouseLDown.SetValue(pc, false);
                    if (fMouseDownTime != null) fMouseDownTime.SetValue(pc, Time.time);
                    if (fDecSpeed != null) fDecSpeed.SetValue(pc, Mathf.Max(0f, nowSp - baseSp));
                }
                keyDrivingSprint = false;

                if (agent != null && agent.isActiveAndEnabled)
                {
                    agent.ResetPath();
                    agent.velocity = Vector3.zero;
                    agent.Stop(false);
                }
            }
            catch (Exception e)
            {
                Errors.Record("hk.mapmove.stop", e);
                keyDrivingSprint = false;
            }
        }

        static void WriteAnimState(object pc, int val)
        {
            if (fAnimState == null || pc == null) return;
            if (fAnimState.FieldType.IsEnum)
                fAnimState.SetValue(pc, Enum.ToObject(fAnimState.FieldType, val));
            else
                fAnimState.SetValue(pc, val);
        }

        static bool IsProBtnDown(object pc)
        {
            try
            {
                if (fCFormTime == null || fBtnProDown == null || tUiTime == null) return false;
                GameObject go = fCFormTime.GetValue(pc) as GameObject;
                if (go == null) return false;
                Component comp = go.GetComponent(tUiTime);
                if (comp == null) return false;
                object v = fBtnProDown.GetValue(comp);
                return v is bool && (bool)v;
            }
            catch { return false; }
        }

        static bool ReadStaticBool(FieldInfo f)
        {
            if (f == null) return false;
            try { object v = f.GetValue(null); return v is bool && (bool)v; }
            catch { return false; }
        }

        static bool ReadBoolField(FieldInfo f, object inst)
        {
            if (f == null || inst == null) return false;
            try { object v = f.GetValue(inst); return v is bool && (bool)v; }
            catch { return false; }
        }

        static int ReadIntField(FieldInfo f, object inst, int fallback)
        {
            if (f == null || inst == null) return fallback;
            try { object v = f.GetValue(inst); return v != null ? Convert.ToInt32(v) : fallback; }
            catch { return fallback; }
        }

        static float ReadFloatField(FieldInfo f, object inst, float fallback)
        {
            if (f == null || inst == null) return fallback;
            try { object v = f.GetValue(inst); return v is float ? (float)v : fallback; }
            catch { return fallback; }
        }
    }
}
