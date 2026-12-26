// SpeedControl.cs - 挖矿（UIMining）、打猎（UIHunt）与采药（UIHerbs）整体流程加速控制与常驻安全还原守卫。
//
// 原理：
//   - 不改动游戏原版流程、刷怪、奖励或倒计时公式；仅在局内推进 Time.timeScale，
//     将整局真实耗时压缩到目标档位（20秒 / 10秒 / 5秒），保持单位游戏时间收益一致。
//   - 挖矿/采药额外同步：NGUI UITweener 默认 ignoreTimeScale=true，若不改为 false 会导致
//     地鼠/锤子、锄头/药材等动画仍按真实时间跑、产出大幅缩水；开局时将 UIMining / UIHerbs
//     （各自排除结算面板）下 UITweener 暂置 ignoreTimeScale=false，局末/还原时逐一恢复原值。
//   - 采药 EndGame() 同步置 m_bEnd 并弹结算面板（无挖矿 SetNext->SetEnd 的动画收尾段），
//     故无需 tail guard：倒计时归零或驱动挖完提前 EndGame 都在当帧还原。
//   - 常驻守卫（SpeedGuard）：沿用 MapSpeed/PhysicalTune/WindowScale 范式，独立
//     MonoBehaviour 自读 manager.txt 门控，防止在 F9 停用本 Mod 时因 Runner 挂起而
//     导致 Time.timeScale 残留。同时在 F9 面板打开或外部 timeScale==0 时自动让出控制。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace Payload
{
    public static class SpeedControl
    {
        // 配置项（由 AutoPlay.LoadConfig / REPL 写入）
        public static bool MiningSpeedEnabled = false;
        public static bool HuntSpeedEnabled = false;
        public static bool HerbsSpeedEnabled = false;
        public const int InstantMode = -1;
        public static int MiningTargetSeconds = 0;   // 0 = 原版，20 / 10 / 5
        public static int HuntTargetSeconds = 0;     // 0 = 原版，20 / 10 / 5
        public static int HerbsTargetSeconds = 0;    // 0 = 原版，20 / 10 / 5，-1 = 一键全挖
        public static bool IsHerbsInstant { get { return HerbsSpeedEnabled && HerbsTargetSeconds == InstantMode; } }

        const BindingFlags InstFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        const BindingFlags StatFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        const float MaxScale = 25f;
        const float MiningTailGuardSec = 2.0f;       // 挖矿计时归零后等待最终 SetNext->SetEnd 的保护上限

        // 运行态
        static bool applied;
        static float appliedScale = 1f;
        static float lastLoggedScale = 1f;
        static float lastMiningScale = 1f;
        static string activeGame = "";               // "mining" / "hunt" / "herbs" / ""
        static float activeBaseDuration;
        static int activeTargetSeconds;
        static float roundRealStart;

        // 挖矿局跟踪与帧率自适应保护
        static object miningLayer;
        static bool miningInRound;
        static float miningBaseDuration = 60f;
        static float miningTailUntil = -1f;
        static float miningMoleDuration = 1.25f;
        static float miningFrameDt = 0.016f;
        static float prevUpdateReal = -1f;
        static float origMaxDeltaTime = 0.3333333f;
        static bool maxDtPatched;

        // 打猎局跟踪
        static object huntLayer;
        static bool huntInRound;
        static float huntBaseDuration = 90f;

        // 采药局跟踪
        static object herbsLayer;
        static bool herbsInRound;
        static float herbsBaseDuration = 60f;

        // 挖矿/采药 UITweener.ignoreTimeScale 备份与还原
        static readonly Dictionary<Component, bool> patchedTweens = new Dictionary<Component, bool>();
        static object tweensLayer;

        // 反射缓存（延迟初始化）
        static bool reflReady;
        static Type miningType, huntType, herbsType, tweenType, tweenPosType;
        static FieldInfo mStart, mEnd, mOverTime, mAllGet, mEndBg, mGophersIcons;
        static FieldInfo hStart, hEnd, hOverTime, hLessTime, hEndBg;
        static FieldInfo bStart, bEnd, bOverTime, bEndBg;
        static FieldInfo fIgnoreTimeScale, fTweenDuration;
        static PropertyInfo pIgnoreTimeScale;

        // 可选检测 ModManager.ManagerUI.IsOpen（零硬依赖）与 GameGlobal 小游戏空转守卫
        static float nextMgrCheck;
        static FieldInfo fMgrIsOpen;
        static bool globalChecked;
        static Type tGameGlobal;
        static FieldInfo fGlobalSmallGame, fGlobalDevelop, fGlobalCForm;

        static void EnsureGlobalFlags()
        {
            if (globalChecked) return;
            globalChecked = true;
            tGameGlobal = Util.Find("GameGlobal") ?? Util.Find("Heluo.Wulin.GameGlobal");
            if (tGameGlobal != null)
            {
                fGlobalSmallGame = Util.FindField(tGameGlobal, "m_bPlayingSmallGame");
                fGlobalDevelop = Util.FindField(tGameGlobal, "m_bUIDevelop");
                fGlobalCForm = Util.FindField(tGameGlobal, "m_bCFormOpen");
            }
        }

        internal static bool IsSmallGameContext()
        {
            EnsureGlobalFlags();
            if (fGlobalSmallGame == null) return true;
            try
            {
                object v = fGlobalSmallGame.GetValue(null);
                return v is bool && (bool)v;
            }
            catch { return true; }
        }

        internal static bool IsSmallGameOrCFormContext()
        {
            EnsureGlobalFlags();
            if (fGlobalSmallGame == null || fGlobalDevelop == null || fGlobalCForm == null) return true;
            try
            {
                if (fGlobalSmallGame.GetValue(null) is bool && (bool)fGlobalSmallGame.GetValue(null)) return true;
                if (fGlobalDevelop.GetValue(null) is bool && (bool)fGlobalDevelop.GetValue(null)) return true;
                if (fGlobalCForm.GetValue(null) is bool && (bool)fGlobalCForm.GetValue(null)) return true;
                return false;
            }
            catch { return true; }
        }

        public static bool IsActive { get { return applied; } }
        public static float CurrentScale { get { return applied ? appliedScale : 1f; } }
        public static float LastMiningScale { get { return lastMiningScale; } }

        public static int ParseDuration(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 0;
            string s = raw.Trim().ToLowerInvariant();
            if (s == "原版" || s == "0" || s == "off" || s == "none" || s == "vanilla") return 0;
            if (s.EndsWith("秒")) s = s.Substring(0, s.Length - 1).Trim();
            else if (s.EndsWith("s")) s = s.Substring(0, s.Length - 1).Trim();
            int n;
            if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return 0;
            if (n == 5 || n == 10 || n == 20) return n;
            return 0;
        }

        public static int ParseHerbsDuration(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 0;
            string s = raw.Trim().ToLowerInvariant();
            if (s == "一键全挖" || s == "instant" || s == "all" || s == "秒挖" || s == "-1") return InstantMode;
            return ParseDuration(raw);
        }

        public static string FormatDuration(int sec)
        {
            if (sec == InstantMode) return "一键全挖";
            if (sec <= 0) return "原版";
            return sec.ToString(CultureInfo.InvariantCulture) + "秒";
        }

        public static string Status()
        {
            return "speed: mining=" + (MiningSpeedEnabled ? "on" : "off") + "/" + FormatDuration(MiningTargetSeconds) +
                   " hunt=" + (HuntSpeedEnabled ? "on" : "off") + "/" + FormatDuration(HuntTargetSeconds) +
                   " herbs=" + (HerbsSpeedEnabled ? "on" : "off") + "/" + FormatDuration(HerbsTargetSeconds) +
                   " active=" + (applied ? activeGame : "none") +
                   " scale=" + CurrentScale.ToString("F2", CultureInfo.InvariantCulture) + "x" +
                   " timeScale=" + Time.timeScale.ToString("F2", CultureInfo.InvariantCulture) +
                   " maxDt=" + Time.maximumDeltaTime.ToString("F3", CultureInfo.InvariantCulture) +
                   " baseDur=" + activeBaseDuration.ToString("F1", CultureInfo.InvariantCulture) + "s" +
                   " patchedTweens=" + patchedTweens.Count;
        }

        public static void OnConfigChanged()
        {
            bool anyActive = (MiningSpeedEnabled && MiningTargetSeconds > 0) ||
                             (HuntSpeedEnabled && HuntTargetSeconds > 0) ||
                             (HerbsSpeedEnabled && HerbsTargetSeconds > 0);
            if (!anyActive) Restore("config disabled");
        }

        // 每帧由常驻 SpeedGuard 调用；gateEnabled 来自 manager.txt 门控
        public static void Update(bool gateEnabled)
        {
            float nowReal = Time.realtimeSinceStartup;
            float realDt = prevUpdateReal > 0f ? (nowReal - prevUpdateReal) : 0.016f;
            prevUpdateReal = nowReal;
            if (realDt < 0.001f) realDt = 0.001f;
            if (realDt > 0.25f) realDt = 0.25f;
            // 快升慢降帧耗时包络，避免刚掉帧时单帧双步进过冲断连击
            float alpha = realDt > miningFrameDt ? 0.6f : 0.05f;
            miningFrameDt = Mathf.Clamp(miningFrameDt + (realDt - miningFrameDt) * alpha, 0.004f, 0.25f);

            // 若游戏/外部主动将 timeScale 置 0（暂停），绝不覆盖，先撤出我方接管
            if (Time.timeScale <= 0.001f)
            {
                if (applied || maxDtPatched)
                {
                    RestoreTweens();
                    RestoreMaxDeltaTime();
                    applied = false;
                    appliedScale = 1f;
                    lastLoggedScale = 1f;
                    activeGame = "";
                    Log.Line("speed: external pause detected (timeScale=0), yielded");
                }
                return;
            }

            // 门控关闭 / 总开关关闭 / 三个加速开关均关闭 → 立即还原并清局跟踪
            if (!gateEnabled || !AutoPlay.Master || (!MiningSpeedEnabled && !HuntSpeedEnabled && !HerbsSpeedEnabled))
            {
                ResetRoundTracking();
                if (applied || patchedTweens.Count > 0 || maxDtPatched) Restore("disabled");
                return;
            }

            // 大地图/城镇自由跑动且无未还原加减速时零开销早退，避免每帧查 UILayer/ModManager
            if (!applied && !maxDtPatched && patchedTweens.Count == 0 && !IsSmallGameContext())
                return;

            // F9 管理器面板打开时临时让回 1.0x（保留本局基准时长，关闭后自动继续）
            if (IsModManagerOpen())
            {
                if (applied || patchedTweens.Count > 0 || maxDtPatched) Restore("ModManager open");
                return;
            }

            EnsureReflection();

            string wantGame = "";
            object wantLayer = null;
            float wantBase = 0f;
            int wantTarget = 0;

            if (CheckMining(out wantLayer, out wantBase))
            {
                wantGame = "mining";
                wantTarget = MiningTargetSeconds;
            }
            else if (CheckHunt(out wantLayer, out wantBase))
            {
                wantGame = "hunt";
                wantTarget = HuntTargetSeconds;
            }
            else if (CheckHerbs(out wantLayer, out wantBase))
            {
                wantGame = "herbs";
                wantTarget = HerbsTargetSeconds;
            }

            if (wantGame.Length == 0 || wantTarget <= 0)
            {
                if (applied || patchedTweens.Count > 0 || maxDtPatched)
                {
                    string elapsed = roundRealStart > 0f
                        ? " elapsed=" + (Time.realtimeSinceStartup - roundRealStart).ToString("F2", CultureInfo.InvariantCulture) + "s"
                        : "";
                    Restore("round ended" + elapsed);
                }
                return;
            }

            float scale = wantBase / (float)wantTarget;
            if (scale < 1f) scale = 1f;
            if (scale > MaxScale) scale = MaxScale;

            if (wantGame == "mining")
            {
                if (!ReferenceEquals(tweensLayer, wantLayer) || patchedTweens.Count == 0)
                    ProbeMiningMoleDuration(wantLayer);
                float maxSafeScale = (0.35f * miningMoleDuration) / miningFrameDt;
                if (maxSafeScale < 1f) maxSafeScale = 1f;
                if (scale > maxSafeScale) scale = maxSafeScale;
                lastMiningScale = scale;
            }

            if (scale <= 1.01f)
            {
                if (applied || patchedTweens.Count > 0 || maxDtPatched) Restore("scale<=1");
                return;
            }

            // 挖矿/采药需同步 UITweener.ignoreTimeScale=false；切到打猎时确保清理旧 tween 补丁
            if (wantGame == "mining")
            {
                PatchLayerTweens(wantLayer, mEndBg);
                ApplyMiningMaxDeltaTime(scale);
            }
            else if (wantGame == "herbs")
            {
                RestoreMaxDeltaTime();
                PatchLayerTweens(wantLayer, bEndBg);
            }
            else
            {
                RestoreMaxDeltaTime();
                if (patchedTweens.Count > 0) RestoreTweens();
            }

            bool newlyApplied = !applied || activeGame != wantGame;
            bool scaleChanged = Math.Abs(appliedScale - scale) > 0.05f || Math.Abs(Time.timeScale - scale) > 0.05f;
            if (newlyApplied) roundRealStart = Time.realtimeSinceStartup;

            activeGame = wantGame;
            activeBaseDuration = wantBase;
            activeTargetSeconds = wantTarget;
            applied = true;
            appliedScale = scale;

            if (scaleChanged)
            {
                Time.timeScale = scale;
                if (newlyApplied || (AutoPlay.Verbose && Math.Abs(lastLoggedScale - scale) > 1.0f))
                {
                    lastLoggedScale = scale;
                    Log.Line("speed: apply game=" + wantGame +
                             " base=" + wantBase.ToString("F1", CultureInfo.InvariantCulture) + "s" +
                             " target=" + wantTarget + "s" +
                             " scale=" + scale.ToString("F2", CultureInfo.InvariantCulture) + "x" +
                             (wantGame == "mining" ? " moleDur=" + miningMoleDuration.ToString("F2", CultureInfo.InvariantCulture) + "s tweens=" + patchedTweens.Count
                                                   : (wantGame == "herbs" ? " tweens=" + patchedTweens.Count : "")));
                }
            }
        }

        public static void Restore(string reason)
        {
            bool hadWork = applied || patchedTweens.Count > 0 || maxDtPatched;
            string prevGame = activeGame;
            float prevScale = appliedScale;

            RestoreTweens();
            RestoreMaxDeltaTime();

            if (applied)
            {
                // 若外部已置 0 暂停则不破坏暂停；否则精确归 1.0f
                if (Time.timeScale > 0.001f) Time.timeScale = 1f;
            }

            applied = false;
            appliedScale = 1f;
            lastLoggedScale = 1f;
            activeGame = "";
            activeBaseDuration = 0f;
            activeTargetSeconds = 0;
            roundRealStart = 0f;

            if (hadWork)
            {
                Log.Line("speed: restored to 1.00x (was " + prevGame + " " +
                         prevScale.ToString("F2", CultureInfo.InvariantCulture) + "x, reason=" + reason + ")");
            }
        }

        static void ApplyMiningMaxDeltaTime(float scale)
        {
            if (scale <= 1.01f) return;
            if (!maxDtPatched)
            {
                origMaxDeltaTime = Time.maximumDeltaTime;
                maxDtPatched = true;
            }
            float clampedMaxDt = Mathf.Clamp((0.35f * miningMoleDuration) / scale, 0.015f, origMaxDeltaTime);
            if (Math.Abs(Time.maximumDeltaTime - clampedMaxDt) > 0.001f)
                Time.maximumDeltaTime = clampedMaxDt;
        }

        static void RestoreMaxDeltaTime()
        {
            if (!maxDtPatched) return;
            Time.maximumDeltaTime = origMaxDeltaTime;
            maxDtPatched = false;
        }

        static void ProbeMiningMoleDuration(object layer)
        {
            float found = 0f;
            try
            {
                if (layer != null && mGophersIcons != null && tweenType != null && fTweenDuration != null)
                {
                    IList list = mGophersIcons.GetValue(layer) as IList;
                    if (list != null && list.Count > 0)
                    {
                        GameObject go = Util.ControlGo(list[0]);
                        if (go != null)
                        {
                            Component[] tws = go.GetComponents(tweenType);
                            float posDur = 0f;
                            float maxDur = 0f;
                            for (int i = 0; i < tws.Length; i++)
                            {
                                Component tw = tws[i];
                                if (tw == null) continue;
                                object dv = fTweenDuration.GetValue(tw);
                                if (!(dv is float)) continue;
                                float d = (float)dv;
                                if (tweenPosType != null && tweenPosType.IsInstanceOfType(tw) && d > posDur)
                                    posDur = d;
                                if (d > maxDur) maxDur = d;
                            }
                            found = posDur > 0.01f ? posDur : maxDur;
                        }
                    }
                }
            }
            catch { }
            if (found > 0.01f)
                miningMoleDuration = Mathf.Clamp(found, 0.3f, 5.0f);
            else
                miningMoleDuration = 1.25f;
        }

        static void ResetRoundTracking()
        {
            miningInRound = false;
            miningTailUntil = -1f;
            huntInRound = false;
            herbsInRound = false;
        }

        // ---------------------------------------------------------------- 小游戏状态检测

        static bool CheckMining(out object outLayer, out float outBase)
        {
            outLayer = null;
            outBase = 0f;

            // 仅在挖矿自动化与挖矿加速均开启且配置了加速档位时生效
            if (!MiningSpeedEnabled || !AutoPlay.Mining || !AutoMining.Enabled || MiningTargetSeconds <= 0 || miningType == null || mStart == null || mEnd == null)
            {
                miningInRound = false;
                miningTailUntil = -1f;
                return false;
            }

            object layer = Util.GetLayer(miningType);
            if (layer == null)
            {
                miningLayer = null;
                miningInRound = false;
                miningTailUntil = -1f;
                return false;
            }

            bool groupActive = MiniGameUtil.GroupActive(layer);
            bool ended = (bool)mEnd.GetValue(layer) || (mEndBg != null && MiniGameUtil.PanelActive(layer, mEndBg));
            bool started = (bool)mStart.GetValue(layer);

            if (!groupActive || ended)
            {
                miningInRound = false;
                miningTailUntil = -1f;
                return false;
            }

            if (started)
            {
                if (!miningInRound || !ReferenceEquals(miningLayer, layer))
                {
                    float rem = mOverTime != null ? ((float)mOverTime.GetValue(layer) - Time.time) : 60f;
                    miningBaseDuration = (rem >= 30f && rem <= 120f) ? rem : 60f;
                    miningLayer = layer;
                    miningInRound = true;
                    miningTailUntil = -1f;
                }
                outLayer = layer;
                outBase = miningBaseDuration;
                return true;
            }

            // 挖矿倒计时归零后 m_bStart 落为 false，等待最后一轮动画调 SetNext->SetEnd
            if (miningInRound && ReferenceEquals(miningLayer, layer))
            {
                int allGet = mAllGet != null ? (int)mAllGet.GetValue(layer) : 0;
                if (allGet > 0)
                {
                    if (miningTailUntil < 0f) miningTailUntil = Time.realtimeSinceStartup + MiningTailGuardSec;
                    if (Time.realtimeSinceStartup < miningTailUntil)
                    {
                        outLayer = layer;
                        outBase = miningBaseDuration;
                        return true;
                    }
                }
                miningInRound = false;
                miningTailUntil = -1f;
            }

            return false;
        }

        static bool CheckHunt(out object outLayer, out float outBase)
        {
            outLayer = null;
            outBase = 0f;

            // 仅在打猎自动化与打猎加速均开启且配置了加速档位时生效
            if (!HuntSpeedEnabled || !AutoPlay.Hunt || !AutoHunt.Enabled || HuntTargetSeconds <= 0 || huntType == null || hStart == null || hEnd == null)
            {
                huntInRound = false;
                return false;
            }

            object layer = Util.GetLayer(huntType);
            if (layer == null)
            {
                huntLayer = null;
                huntInRound = false;
                return false;
            }

            bool ended = (bool)hEnd.GetValue(layer) || (hEndBg != null && MiniGameUtil.PanelActive(layer, hEndBg));
            bool started = (bool)hStart.GetValue(layer);

            if (ended || !started)
            {
                huntInRound = false;
                return false;
            }

            if (!huntInRound || !ReferenceEquals(huntLayer, layer))
            {
                float over = hOverTime != null ? (float)hOverTime.GetValue(layer) : 0f;
                float less = hLessTime != null ? (float)hLessTime.GetValue(layer) : 0f;
                float rem = over - Time.time - less;
                huntBaseDuration = (rem >= 30f && rem <= 180f) ? rem : 90f;
                huntLayer = layer;
                huntInRound = true;
            }

            outLayer = layer;
            outBase = huntBaseDuration;
            return true;
        }

        static bool CheckHerbs(out object outLayer, out float outBase)
        {
            outLayer = null;
            outBase = 0f;

            // 仅在采药自动化与采药加速均开启且配置了加速档位时生效
            if (!HerbsSpeedEnabled || !AutoPlay.Herbs || !AutoHerbs.Enabled || HerbsTargetSeconds <= 0 || herbsType == null || bStart == null || bEnd == null)
            {
                herbsInRound = false;
                return false;
            }

            object layer = Util.GetLayer(herbsType);
            if (layer == null)
            {
                herbsLayer = null;
                herbsInRound = false;
                return false;
            }

            bool groupActive = MiniGameUtil.GroupActive(layer);
            bool ended = (bool)bEnd.GetValue(layer) || (bEndBg != null && MiniGameUtil.PanelActive(layer, bEndBg));
            bool started = (bool)bStart.GetValue(layer);

            // EndGame() 同步置 m_bEnd（倒计时归零由游戏触发、挖完由驱动触发），
            // 无挖矿式动画收尾段，故结束即还原、不需要 tail guard
            if (!groupActive || ended || !started)
            {
                herbsInRound = false;
                return false;
            }

            if (!herbsInRound || !ReferenceEquals(herbsLayer, layer))
            {
                // SetHerbsGameStart: m_fOverTime = Time.time + 60 + 采药技能×0.5
                float rem = bOverTime != null ? ((float)bOverTime.GetValue(layer) - Time.time) : 60f;
                herbsBaseDuration = (rem >= 30f && rem <= 120f) ? rem : 60f;
                herbsLayer = layer;
                herbsInRound = true;
            }

            outLayer = layer;
            outBase = herbsBaseDuration;
            return true;
        }

        // ---------------------------------------------------------------- 挖矿/采药 UITweener 同步

        static void PatchLayerTweens(object layer, FieldInfo endBgField)
        {
            if (layer == null || tweenType == null || (fIgnoreTimeScale == null && pIgnoreTimeScale == null)) return;
            if (ReferenceEquals(tweensLayer, layer) && patchedTweens.Count > 0) return;

            RestoreTweens();

            Component layerComp = layer as Component;
            if (layerComp == null) return;

            Transform endBgTr = null;
            if (endBgField != null)
            {
                GameObject endGo = Util.ControlGo(endBgField.GetValue(layer));
                if (endGo != null) endBgTr = endGo.transform;
            }

            Component[] tweens = layerComp.GetComponentsInChildren(tweenType, true);
            for (int i = 0; i < tweens.Length; i++)
            {
                Component tw = tweens[i];
                if (tw == null) continue;
                if (endBgTr != null && IsDescendantOf(tw.transform, endBgTr)) continue;

                bool orig;
                if (!GetIgnoreTimeScale(tw, out orig)) continue;
                if (!patchedTweens.ContainsKey(tw)) patchedTweens[tw] = orig;
                if (orig) SetIgnoreTimeScale(tw, false);
            }
            tweensLayer = layer;
        }

        static void RestoreTweens()
        {
            if (patchedTweens.Count > 0)
            {
                foreach (KeyValuePair<Component, bool> kv in patchedTweens)
                {
                    if (kv.Key != null) SetIgnoreTimeScale(kv.Key, kv.Value);
                }
                patchedTweens.Clear();
            }
            tweensLayer = null;
        }

        static bool GetIgnoreTimeScale(Component tw, out bool val)
        {
            val = true;
            try
            {
                object v = fIgnoreTimeScale != null
                    ? fIgnoreTimeScale.GetValue(tw)
                    : (pIgnoreTimeScale != null ? pIgnoreTimeScale.GetValue(tw, null) : null);
                if (v is bool) { val = (bool)v; return true; }
            }
            catch { }
            return false;
        }

        static void SetIgnoreTimeScale(Component tw, bool val)
        {
            try
            {
                if (fIgnoreTimeScale != null) fIgnoreTimeScale.SetValue(tw, val);
                else if (pIgnoreTimeScale != null) pIgnoreTimeScale.SetValue(tw, val, null);
            }
            catch { }
        }

        static bool IsDescendantOf(Transform child, Transform ancestor)
        {
            for (Transform cur = child; cur != null; cur = cur.parent)
                if (ReferenceEquals(cur, ancestor)) return true;
            return false;
        }

        // ---------------------------------------------------------------- 反射与外部检测

        static void EnsureReflection()
        {
            if (reflReady) return;
            miningType = Util.Find("Heluo.Wulin.UI.UIMining");
            huntType = Util.Find("Heluo.Wulin.UI.UIHunt");
            herbsType = Util.Find("Heluo.Wulin.UI.UIHerbs");
            tweenType = Util.Find("UITweener");
            tweenPosType = Util.Find("TweenPosition");

            if (miningType != null)
            {
                mStart = Field(miningType, "m_bStart");
                mEnd = Field(miningType, "m_bEnd");
                mOverTime = Field(miningType, "m_fOverTime");
                mAllGet = Field(miningType, "m_iAllGet");
                mEndBg = Field(miningType, "m_EndBackground");
                mGophersIcons = Field(miningType, "m_GophersIconList");
            }
            if (huntType != null)
            {
                hStart = Field(huntType, "m_bStart");
                hEnd = Field(huntType, "m_bEnd");
                hOverTime = Field(huntType, "m_fOverTime");
                hLessTime = Field(huntType, "m_fLessTime");
                hEndBg = Field(huntType, "m_EndBackground");
            }
            if (herbsType != null)
            {
                bStart = Field(herbsType, "m_bStart");
                bEnd = Field(herbsType, "m_bEnd");
                bOverTime = Field(herbsType, "m_fOverTime");
                bEndBg = Field(herbsType, "m_EndBackground");
            }
            if (tweenType != null)
            {
                fIgnoreTimeScale = Field(tweenType, "ignoreTimeScale");
                if (fIgnoreTimeScale == null) pIgnoreTimeScale = tweenType.GetProperty("ignoreTimeScale", InstFlags);
                fTweenDuration = Field(tweenType, "duration");
            }

            reflReady = miningType != null && huntType != null && herbsType != null;
        }

        static bool IsModManagerOpen()
        {
            if (fMgrIsOpen == null && Time.realtimeSinceStartup >= nextMgrCheck)
            {
                nextMgrCheck = Time.realtimeSinceStartup + 5f;
                Type ui = Util.Find("ModManager.ManagerUI");
                if (ui != null) fMgrIsOpen = ui.GetField("IsOpen", StatFlags);
            }
            if (fMgrIsOpen == null) return false;
            try
            {
                object v = fMgrIsOpen.GetValue(null);
                return v is bool && (bool)v;
            }
            catch { return false; }
        }

        static FieldInfo Field(Type t, string name)
        {
            for (Type c = t; c != null; c = c.BaseType)
            {
                FieldInfo f = c.GetField(name, InstFlags | StatFlags | BindingFlags.DeclaredOnly);
                if (f != null) return f;
            }
            return null;
        }
    }

    // 常驻守卫：不受公共 Runner 门控挂起影响，保证 F9 停用本 Mod 或退出游戏时必定还原 Time.timeScale
    public class SpeedGuard : MonoBehaviour
    {
        static SpeedGuard instance;
        float nextGateCheck;
        bool gateEnabled;
        string modsDir;

        void Awake()
        {
            try
            {
                if (modsDir == null && Mod.Root != null) modsDir = Directory.GetParent(Mod.Root).FullName;
                gateEnabled = modsDir != null ? ManagerState.IsEnabled(modsDir, Mod.Name) : true;
            }
            catch { gateEnabled = true; }
        }

        public static void Ensure()
        {
            if (instance != null) return;
            try
            {
                GameObject existing = GameObject.Find("AutoMiniGameSpeedGuard");
                if (existing != null)
                {
                    instance = existing.GetComponent<SpeedGuard>();
                    if (instance != null) return;
                }
                GameObject go = new GameObject("AutoMiniGameSpeedGuard");
                UnityEngine.Object.DontDestroyOnLoad(go);
                instance = go.AddComponent<SpeedGuard>();
                Log.Line("SpeedGuard attached");
            }
            catch (Exception e)
            {
                Log.Line("SpeedGuard ensure failed: " + e.GetType().Name + ": " + e.Message);
            }
        }

        void Update()
        {
            if (Time.realtimeSinceStartup >= nextGateCheck)
            {
                nextGateCheck = Time.realtimeSinceStartup + 0.5f;
                try
                {
                    if (modsDir == null) modsDir = Directory.GetParent(Mod.Root).FullName;
                    gateEnabled = ManagerState.IsEnabled(modsDir, Mod.Name);
                }
                catch { gateEnabled = true; }
            }

            try
            {
                SpeedControl.Update(gateEnabled);
            }
            catch (Exception e)
            {
                Errors.Record("speed", e);
                Log.Line("speed error " + e.GetType().Name + ": " + e.Message);
                SpeedControl.Restore("exception");
            }
        }

        void LateUpdate()
        {
            if (!gateEnabled || !AutoPlay.Master || !AutoPlay.Mining || !AutoMining.Enabled) return;
            try
            {
                AutoMining.LateTick();
            }
            catch (Exception e)
            {
                Errors.Record("mining_late", e);
                Log.Line("mining LateTick error " + e.GetType().Name + ": " + e.Message);
            }
        }

        void OnDestroy()
        {
            SpeedControl.Restore("SpeedGuard OnDestroy");
            if (ReferenceEquals(instance, this)) instance = null;
        }

        void OnApplicationQuit()
        {
            SpeedControl.Restore("ApplicationQuit");
        }
    }
}
