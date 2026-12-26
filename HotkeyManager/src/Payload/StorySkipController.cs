// StorySkipController.cs - 增强剧情与对话跳过控制器（接入全局 native.skip_movie 热键，默认 Q）。
//
// 职责：
//   1. 自动开启原版因 TaleOfWuxia.ini 缺失 JumpMovie 而恒为 false 的 GameGlobal.m_bCanJumpMovie
//   2. 在非战斗、非弹窗、非读条期间，按一下 native.skip_movie 即可智能分发：
//      - 开场/片头视频（UIMovie）：直接停播并进入主菜单
//      - 大地图过场电影（MovieEventMap）：驱动 JumpMovieFadeOut + 解冻 TextOut 串联跳过，遇选项/问答即停
//      - 大地图普通 NPC 对话（UITalk）：逐句调用原生 ClickBackOnClick 直达结束或选项，完整保留奖励/任务
//      - 养成模式人物/事件对话（UIDevelop）：逐句调用原生 TalkGroupsOnClick 直达结束或选项/小游戏/战斗/过场
//   3. 战斗中（GameGlobal.m_bBattle == true）完全让位给原版按住 Q 向左旋转镜头
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace HotkeyManager
{
    public static class StorySkipController
    {
        const int MaxSyncSteps = 200;
        const float MoviePumpInterval = 0.08f;
        const float DelayDrainTimeScale = 40f;
        const float ChoiceSettleTimeout = 2.0f;
        const float MovieGhostIdleDuration = 2.5f;
        const float MovieSkipHardTimeout = 25f;
        const float MovieSkipNoProgressTimeout = 12f;

        static bool resolved;
        static bool resolveOk;

        // GameGlobal
        static Type tGameGlobal;
        static FieldInfo fCanJumpMovie, fMovie, fBattle, fPlayerTalk, fUIDevelop;
        static FieldInfo fCFormOpen, fPlayingSmallGame, fLoading, fUIEnd;

        // Game
        static Type tGame;
        static MethodInfo mGameIsLoading;

        // UIMovie & UIStart
        static Type tUIMovie, tUIStart;
        static FieldInfo fMovieTex, fLogoTex, fMovieImg, fStartImg, fLogoImg;
        static FieldInfo fMovieBStart, fMovieBLogo, fMovieBBoycott, fMovieIWatch;
        static MethodInfo mStartMovieEnd, mMovieHide, mStartShow;

        // MovieEventMap & GameSetting / MovieEventTrigger / ScreenOverlay
        static Type tMovieMap, tGameSetting, tMovieTrigger, tScreenOverlay, tMovieNode;
        static FieldInfo fMapPlaying, fMapJump, fMapStartJump, fMapQuestionNextId, fMapQuestionGroupId, fMapTalkOptionMen;
        static FieldInfo fMapPlayingMeg, fMapGroupId, fMapDelayClips, fMapNextClips, fMapPlayingNodes;
        static FieldInfo fMapSO, fMapTalkNextId, fMapGroupNextId;
        static FieldInfo fNodeGroupId, fNodeOpt1, fNodeOpt2, fNodeOpt3, fNodeOpt4;
        static FieldInfo fGameSettingInst, fTrigGoMovie, fTrigGoContinue, fSOIntensity;
        static PropertyInfo pSOIntensity;
        static MethodInfo mJumpFadeOut, mTextOutOnClick, mSetPlayingStatus, mFindMovieNode, mPlayMovieNode;

        // 黑屏卡死兜底看门狗
        static bool blackRecoverPending;
        static float blackRecoverDeadline;

        // UITalk
        static Type tUITalk, tSelectBtn;
        static FieldInfo fTalkMovie, fTalkSelect, fTalkIndex, fTalkTypeNode, fTalkClickBack, fTalkOnMovieOptionClick;
        static FieldInfo fMapTalkList, fSelectBtnIndex;
        static MethodInfo mTalkClickBack, mTalkResetMovie;

        // UIDevelop
        static Type tUIDevelop;
        static FieldInfo fDevTalkGroups, fDevTalkTypeNode, fDevTalkIndex;
        static FieldInfo fDevSelect, fDevInGame, fDevGameOver, fDevOverScene;
        static FieldInfo fDevTalkList;
        static MethodInfo mDevTalkClick;

        // UIQuestion & UIStore
        static Type tUIQuestion, tUIStore;
        static FieldInfo fQuestionGroup, fQuestionOnMovieClick, fStoreGroup;
        static MethodInfo mQuestionEndMovie;

        // 选项/问答安全回调包装（修复原版 TextOutOptionOnClick/QuestionOnClick 重入覆写与 NRE）
        static MethodInfo mOnSafeMovieOptionClick, mOnSafeMovieQuestionClick;
        static Delegate safeOptionClickDel, safeQuestionClickDel;
        static object wrappedOptionMap, wrappedQuestionMap;

        // 串联电影跳过状态机（必须用 realtimeSinceStartup，防止被 TextOut 的 timeScale=1E-6 冻结）
        static bool movieSkipActive;
        static float movieSkipStartRealtime;
        static float movieSkipNextPumpAt;
        static float movieSkipIdleSince;
        static int movieSkipLastSig;
        static float movieSkipLastProgressAt;
        static string movieSkipStartScene = "";
        static int movieSkipGroups;
        static int movieSkipTalkClicks;
        static bool nativeGateSyncedOnce;

        // 选项收敛与延迟排空状态
        static bool timeScaleBoosted;
        static bool choiceSettleActive;
        static float choiceSettleDeadline;
        static object choiceSettleMap;

        // Per-scene & event-edge caches (zero per-frame full-scene FindObjectsOfType)
        static UnityEngine.Object[] cachedMovieMaps;
        static string cachedMovieMapsScene = "";
        static bool sceneSanitizedOnce;
        static bool wasGlobalMovie;
        static bool wasInBattle;
        static Camera cachedOverlayCam;
        static object cachedScreenOverlay;

        public static long TotalSkips { get; private set; }
        public static string LastResult { get; private set; }

        static StorySkipController()
        {
            LastResult = "idle";
        }

        public static bool OptionGuardReady
        {
            get
            {
                EnsureResolved();
                return safeOptionClickDel != null && mPlayMovieNode != null &&
                       mTalkResetMovie != null && tSelectBtn != null &&
                       fSelectBtnIndex != null && fNodeGroupId != null && fNodeOpt1 != null;
            }
        }

        public static bool EnsureResolved()
        {
            if (resolved) return resolveOk;
            try
            {
                tGameGlobal = Util.Find("GameGlobal") ?? Util.Find("Heluo.Wulin.GameGlobal");
                tGame = Util.Find("Heluo.Wulin.Game");
                tUIMovie = Util.Find("Heluo.Wulin.UI.UIMovie");
                tUIStart = Util.Find("Heluo.Wulin.UI.UIStart");
                tMovieMap = Util.Find("MovieEventMap");
                tUITalk = Util.Find("Heluo.Wulin.UI.UITalk");
                tUIDevelop = Util.Find("Heluo.Wulin.UI.UIDevelop");
                tUIQuestion = Util.Find("Heluo.Wulin.UI.UIQuestion");
                tUIStore = Util.Find("Heluo.Wulin.UI.UIStore");

                if (tGameGlobal != null)
                {
                    fCanJumpMovie = Util.FindField(tGameGlobal, "m_bCanJumpMovie");
                    fMovie = Util.FindField(tGameGlobal, "m_bMovie");
                    fBattle = Util.FindField(tGameGlobal, "m_bBattle");
                    fPlayerTalk = Util.FindField(tGameGlobal, "m_bPlayerTalk");
                    fUIDevelop = Util.FindField(tGameGlobal, "m_bUIDevelop");
                    fCFormOpen = Util.FindField(tGameGlobal, "m_bCFormOpen");
                    fPlayingSmallGame = Util.FindField(tGameGlobal, "m_bPlayingSmallGame");
                    fLoading = Util.FindField(tGameGlobal, "m_bLoading");
                    fUIEnd = Util.FindField(tGameGlobal, "m_bUIEnd");
                }

                if (tGame != null)
                    mGameIsLoading = Util.MethodByArity(tGame, "IsLoading", 0);

                if (tUIMovie != null)
                {
                    fMovieTex = Util.FindField(tUIMovie, "m_MovieTexture");
                    fLogoTex = Util.FindField(tUIMovie, "m_LogoTexture");
                    fMovieImg = Util.FindField(tUIMovie, "m_MovieImage");
                    fStartImg = Util.FindField(tUIMovie, "m_StartImage");
                    fLogoImg = Util.FindField(tUIMovie, "m_LogoImage");
                    fMovieBStart = Util.FindField(tUIMovie, "m_bStart");
                    fMovieBLogo = Util.FindField(tUIMovie, "m_bLogo");
                    fMovieBBoycott = Util.FindField(tUIMovie, "m_bBoycott");
                    fMovieIWatch = Util.FindField(tUIMovie, "m_iWatch");
                    mStartMovieEnd = Util.MethodByArity(tUIMovie, "StartMovieEnd", 0);
                    mMovieHide = Util.MethodByArity(tUIMovie, "Hide", 0);
                }

                if (tUIStart != null)
                    mStartShow = Util.MethodByArity(tUIStart, "Show", 0);

                if (tMovieMap != null)
                {
                    fMapPlaying = Util.FindField(tMovieMap, "bMoviePlaying");
                    fMapJump = Util.FindField(tMovieMap, "bJump");
                    fMapStartJump = Util.FindField(tMovieMap, "bStartJump");
                    fMapQuestionNextId = Util.FindField(tMovieMap, "iQuestionNextID");
                    fMapQuestionGroupId = Util.FindField(tMovieMap, "iQuestionGroupID");
                    fMapTalkOptionMen = Util.FindField(tMovieMap, "talkOptionMen");
                    fMapPlayingMeg = Util.FindField(tMovieMap, "playingMeg");
                    fMapDelayClips = Util.FindField(tMovieMap, "DelayClipList");
                    fMapNextClips = Util.FindField(tMovieMap, "NextClipList");
                    fMapPlayingNodes = Util.FindField(tMovieMap, "playingNodeList");
                    fMapSO = Util.FindField(tMovieMap, "SO");
                    fMapTalkNextId = Util.FindField(tMovieMap, "iTalkNextID");
                    fMapGroupNextId = Util.FindField(tMovieMap, "iGroupNextID");
                    mJumpFadeOut = Util.MethodByArity(tMovieMap, "JumpMovieFadeOut", 0);
                    mTextOutOnClick = Util.MethodByArity(tMovieMap, "TextOutOnClick", 1);
                    mSetPlayingStatus = Util.MethodByArity(tMovieMap, "SetPlayingStatus", 0);
                    mFindMovieNode = Util.MethodByArity(tMovieMap, "FindMovieEventNodeByID", 2);
                    mPlayMovieNode = Util.MethodByArity(tMovieMap, "PlayMovieNode", 1);
                }

                tMovieNode = Util.Find("MovieEventNode");
                if (tMovieNode != null)
                {
                    fNodeGroupId = Util.FindField(tMovieNode, "GroupID");
                    fNodeOpt1 = Util.FindField(tMovieNode, "iOption1");
                    fNodeOpt2 = Util.FindField(tMovieNode, "iOption2");
                    fNodeOpt3 = Util.FindField(tMovieNode, "iOption3");
                    fNodeOpt4 = Util.FindField(tMovieNode, "iOption4");
                }

                tGameSetting = Util.Find("GameSetting") ?? Util.Find("Heluo.Wulin.GameSetting");
                if (tGameSetting != null)
                    fGameSettingInst = Util.FindField(tGameSetting, "m_Instance");

                tMovieTrigger = Util.Find("MovieEventTrigger");
                if (tMovieTrigger != null)
                {
                    fTrigGoMovie = Util.FindField(tMovieTrigger, "goMovieEvent");
                    fTrigGoContinue = Util.FindField(tMovieTrigger, "goContinueMovieEvent");
                }

                tScreenOverlay = (fMapSO != null ? fMapSO.FieldType : null) ??
                                 Util.Find("ScreenOverlay") ??
                                 Util.Find("UnityStandardAssets.ImageEffects.ScreenOverlay");
                if (tScreenOverlay != null)
                {
                    fSOIntensity = Util.FindField(tScreenOverlay, "intensity");
                    if (fSOIntensity == null)
                    {
                        try { pSOIntensity = tScreenOverlay.GetProperty("intensity", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); }
                        catch { }
                    }
                }

                if (tUITalk != null)
                {
                    fTalkMovie = Util.FindField(tUITalk, "m_bMovie");
                    fTalkSelect = Util.FindField(tUITalk, "m_bSelect");
                    fTalkIndex = Util.FindField(tUITalk, "m_iIndex");
                    fTalkTypeNode = Util.FindField(tUITalk, "m_MapTalkTypeNode");
                    fTalkClickBack = Util.FindField(tUITalk, "m_ClickBack");
                    fTalkOnMovieOptionClick = Util.FindField(tUITalk, "OnMovieOptionClick");
                    mTalkClickBack = Util.MethodByArity(tUITalk, "ClickBackOnClick", 1);
                    mTalkResetMovie = Util.MethodByArity(tUITalk, "ResetMovieTalk", 0);
                }

                tSelectBtn = Util.Find("Heluo.Wulin.UI.SelectBtn") ?? Util.Find("SelectBtn");
                if (tSelectBtn != null)
                    fSelectBtnIndex = Util.FindField(tSelectBtn, "m_iIndex");

                if (tUIDevelop != null)
                {
                    fDevTalkGroups = Util.FindField(tUIDevelop, "m_TalkGroups");
                    fDevTalkTypeNode = Util.FindField(tUIDevelop, "m_TalkTypeNode");
                    fDevTalkIndex = Util.FindField(tUIDevelop, "m_iTalkIndex");
                    fDevSelect = Util.FindField(tUIDevelop, "m_bSelect");
                    fDevInGame = Util.FindField(tUIDevelop, "m_bInGame");
                    fDevGameOver = Util.FindField(tUIDevelop, "m_bGameOver");
                    fDevOverScene = Util.FindField(tUIDevelop, "m_bOverScene");
                    mDevTalkClick = Util.MethodByArity(tUIDevelop, "TalkGroupsOnClick", 1);
                }

                if (tUIQuestion != null)
                {
                    fQuestionGroup = Util.FindField(tUIQuestion, "m_Group");
                    fQuestionOnMovieClick = Util.FindField(tUIQuestion, "OnMovieQuestionClick");
                    mQuestionEndMovie = Util.MethodByArity(tUIQuestion, "EndMovieQuestionEvnet", 0);
                }

                if (tUIStore != null)
                    fStoreGroup = Util.FindField(tUIStore, "m_Group");

                mOnSafeMovieOptionClick = typeof(StorySkipController).GetMethod("OnSafeMovieOptionClick", BindingFlags.Static | BindingFlags.NonPublic);
                mOnSafeMovieQuestionClick = typeof(StorySkipController).GetMethod("OnSafeMovieQuestionClick", BindingFlags.Static | BindingFlags.NonPublic);
                if (fTalkOnMovieOptionClick != null && mOnSafeMovieOptionClick != null)
                    safeOptionClickDel = Delegate.CreateDelegate(fTalkOnMovieOptionClick.FieldType, mOnSafeMovieOptionClick, false);
                if (fQuestionOnMovieClick != null && mOnSafeMovieQuestionClick != null)
                    safeQuestionClickDel = Delegate.CreateDelegate(fQuestionOnMovieClick.FieldType, mOnSafeMovieQuestionClick, false);

                // 仅在核心类型都已在内存可用时锁存 resolved=true
                if (tGameGlobal != null && tMovieMap != null && tUITalk != null && tUIDevelop != null)
                {
                    resolved = true;
                    resolveOk = fCanJumpMovie != null && mJumpFadeOut != null &&
                                mTalkClickBack != null && mDevTalkClick != null;
                    return resolveOk;
                }
            }
            catch (Exception e)
            {
                Errors.Record("hk.skip.resolve", e);
                Log.Line("StorySkip resolve error: " + e.GetType().Name + ": " + e.Message);
            }
            return false;
        }

        public static void SyncNativeGate()
        {
            if (!EnsureResolved() || fCanJumpMovie == null) return;
            try
            {
                fCanJumpMovie.SetValue(null, HotkeyRegistry.StorySkipEnabled);
                nativeGateSyncedOnce = true;
            }
            catch { }
        }

        public static bool IsNativeCanJumpMovie()
        {
            EnsureResolved();
            return StaticBool(fCanJumpMovie, false);
        }

        public static void OnSceneChanged()
        {
            blackRecoverPending = false;
            cachedMovieMaps = null;
            cachedMovieMapsScene = "";
            sceneSanitizedOnce = false;
            wasGlobalMovie = false;
            wasInBattle = false;
            cachedOverlayCam = null;
            cachedScreenOverlay = null;
            choiceSettleActive = false;
            choiceSettleMap = null;
            wrappedOptionMap = null;
            wrappedQuestionMap = null;
            movieSkipIdleSince = 0f;
            RestoreTimeScale(1f);
            if (movieSkipActive)
            {
                movieSkipActive = false;
                LastResult = "movie-skip:scene-changed(" + SceneName() + ")";
            }
            SyncNativeGate();
        }

        public static void Tick()
        {
            if (!EnsureResolved()) return;
            if (!nativeGateSyncedOnce) SyncNativeGate();

            bool globalMovie = StaticBool(fMovie, false);
            bool inBattle = StaticBool(fBattle, false);
            bool loading = IsLoadingNow();
            if (wasGlobalMovie && !globalMovie)
                ScheduleBlackScreenCheck();

            if ((!sceneSanitizedOnce && !loading) || globalMovie != wasGlobalMovie || inBattle != wasInBattle)
            {
                if (!loading) sceneSanitizedOnce = true;
                SanitizeZombieMovieMaps(true, false);
            }
            wasGlobalMovie = globalMovie;
            wasInBattle = inBattle;

            if (globalMovie && !inBattle && !loading)
                EnsureMovieDelegateGuards();

            if (blackRecoverPending)
                TickBlackScreenRecovery();

            if (movieSkipActive)
                TickMovieSkip();

            if (!movieSkipActive && !choiceSettleActive && globalMovie && !inBattle && !loading)
            {
                object waitMap = ActiveMovieMap(false);
                if (waitMap != null && IsMovieWaitingChoice(waitMap) &&
                    (GetBool(waitMap, fMapStartJump) || GetBool(waitMap, fMapJump)))
                {
                    BeginChoiceSettle(waitMap);
                }
            }

            if (choiceSettleActive)
                TickChoiceSettle();

            if (!HotkeyRegistry.StorySkipEnabled)
            {
                if (timeScaleBoosted && !choiceSettleActive)
                    RestoreTimeScale(1f);
                return;
            }

            HotkeyCombo combo = HotkeyRegistry.GetCombo("native.skip_movie");
            if (combo.IsNone) return;

            if (HotkeyEngine.ShouldSuppressNativeKeys()) return;
            if (HotkeyEngine.IsTypingText() && IsTextSensitiveCombo(combo)) return;

            if (HotkeyEngine.IsComboDown(combo))
                TriggerSkip("hotkey");
        }

        public static string TriggerSkip(string source)
        {
            if (!EnsureResolved())
                return LastResult = "skip-denied:unresolved";

            if (!HotkeyRegistry.StorySkipEnabled)
                return LastResult = "skip-denied:disabled";

            if (StaticBool(fBattle, false))
                return LastResult = "skip-ignored:in-battle";

            if (IsLoadingNow())
                return LastResult = "skip-ignored:loading";

            if (StaticBool(fCFormOpen, false) || IsStoreOpen())
                return LastResult = "skip-ignored:form-open";

            if (StaticBool(fPlayingSmallGame, false) || StaticBool(fUIEnd, false) || IsQuestionOpen())
                return LastResult = "skip-ignored:minigame-or-end-or-question";

            // 1. 开场/Logo/忠告视频（UIMovie）
            object uiMovie = Util.GetLayer(tUIMovie);
            if (IsOpeningMovieActive(uiMovie))
                return ExecuteSkipOpeningMovie(uiMovie, source);

            // 2. 大地图/事件过场电影（MovieEventMap）
            if (StaticBool(fMovie, false))
                return ExecuteStartMovieSkip(source);

            // 3. 养成模式人物/事件对话（UIDevelop，需优先于 UITalk 因两者均会置 m_bPlayerTalk）
            object dev = Util.GetLayer(tUIDevelop);
            if (StaticBool(fUIDevelop, false) && IsDevelopTalkActive(dev))
                return ExecuteSkipDevelopTalk(dev, source);

            // 4. 大地图普通 NPC 对话（UITalk）
            object talk = Util.GetLayer(tUITalk);
            if (IsMapTalkActive(talk))
                return ExecuteSkipMapTalk(talk, source);

            return LastResult = "skip-ignored:no-active-story(" + source + ")";
        }

        public static string Status()
        {
            EnsureResolved();
            HotkeyCombo c = HotkeyRegistry.GetCombo("native.skip_movie");
            return "enabled=" + (HotkeyRegistry.StorySkipEnabled ? 1 : 0) +
                   " key=" + c.ToSpec() +
                   " m_bCanJumpMovie=" + StaticBool(fCanJumpMovie, false) +
                   " context=" + DetectContext() +
                   " movieSkipActive=" + movieSkipActive +
                   " optGuard=" + (OptionGuardReady ? 1 : 0) +
                   " settle=" + (choiceSettleActive ? 1 : 0) +
                   " totalSkips=" + TotalSkips +
                   " lastResult=" + LastResult +
                   " resolved=" + resolveOk;
        }

        static string DetectContext()
        {
            if (!EnsureResolved()) return "unresolved";
            if (StaticBool(fBattle, false)) return "battle";
            if (IsLoadingNow()) return "loading";
            if (StaticBool(fCFormOpen, false) || IsStoreOpen()) return "form-open";
            if (IsQuestionOpen()) return "question";

            object uiMovie = Util.GetLayer(tUIMovie);
            if (IsOpeningMovieActive(uiMovie)) return "UIMovie";

            if (StaticBool(fMovie, false))
            {
                object map = ActiveMovieMap(false);
                return IsMovieWaitingChoice(map) ? "MovieEventMap(choice-wait)" : "MovieEventMap";
            }

            object dev = Util.GetLayer(tUIDevelop);
            if (StaticBool(fUIDevelop, false) && dev != null && IsDevelopTalkGroupsActive(dev))
            {
                if (GetBool(dev, fDevSelect)) return "UIDevelop(choice-wait)";
                if (GetBool(dev, fDevInGame)) return "UIDevelop(in-game)";
                if (GetBool(dev, fDevOverScene)) return "UIDevelop(over-scene)";
                if (GetBool(dev, fDevGameOver)) return "UIDevelop(game-over)";
                if (IsDevelopTalkActive(dev)) return "UIDevelop";
            }

            object talk = Util.GetLayer(tUITalk);
            if (talk != null && StaticBool(fPlayerTalk, false) && !GetBool(talk, fTalkMovie))
            {
                if (GetBool(talk, fTalkSelect)) return "UITalk(choice-wait)";
                if (IsMapTalkActive(talk)) return "UITalk";
            }

            return "none";
        }

        // ---- 1. 开场电影跳过 ----

        static bool IsOpeningMovieActive(object movie)
        {
            if (movie == null) return false;
            Component comp = movie as Component;
            if (comp != null && comp.gameObject != null && !comp.gameObject.activeInHierarchy)
                return false;
            return GetBool(movie, fMovieBStart) || GetBool(movie, fMovieBLogo) ||
                   GetBool(movie, fMovieBBoycott) || AnyMovieTexturePlaying(movie);
        }

        static bool AnyMovieTexturePlaying(object movie)
        {
            if (movie == null) return false;
            FieldInfo[] fields = new FieldInfo[] { fMovieTex, fLogoTex };
            for (int i = 0; i < fields.Length; i++)
            {
                if (fields[i] == null) continue;
                try
                {
                    object tex = fields[i].GetValue(movie);
                    if (tex == null) continue;
                    PropertyInfo p = tex.GetType().GetProperty("isPlaying");
                    if (p != null && Convert.ToBoolean(p.GetValue(tex, null))) return true;
                }
                catch { }
            }
            return false;
        }

        static string ExecuteSkipOpeningMovie(object movie, string source)
        {
            try
            {
                SetInt(movie, fMovieIWatch, 1);
                StopMovieTex(movie, fMovieTex);
                StopMovieTex(movie, fLogoTex);
                SetBool(movie, fMovieBStart, false);
                SetBool(movie, fMovieBLogo, false);
                SetBool(movie, fMovieBBoycott, false);
                try { if (mStartMovieEnd != null) mStartMovieEnd.Invoke(movie, null); } catch { }
                DeactivateControl(movie, fMovieImg);
                DeactivateControl(movie, fLogoImg);
                DeactivateControl(movie, fStartImg);

                object start = Util.GetLayer(tUIStart);
                if (start != null && mStartShow != null)
                {
                    try { mStartShow.Invoke(start, null); } catch { }
                }
                try { if (mMovieHide != null) mMovieHide.Invoke(movie, null); } catch { }
                Component comp = movie as Component;
                if (comp != null && comp.gameObject != null) comp.gameObject.SetActive(false);

                TotalSkips++;
                LastResult = "opening-movie-skipped(" + source + ")";
                if (HotkeyRegistry.Verbose) Log.Line("StorySkip: " + LastResult);
                return LastResult;
            }
            catch (Exception e)
            {
                Errors.Record("hk.skip.opening", e);
                return LastResult = "opening-movie-error:" + e.Message;
            }
        }

        // ---- 2. 大地图/过场电影跳过（支持串联片段与 TextOut 解冻，遇选项即停） ----

        static void GetTriggerMovieMaps(out object primaryMap, out object continueMap)
        {
            primaryMap = null;
            continueMap = null;
            if (tMovieMap == null || fGameSettingInst == null || tMovieTrigger == null) return;
            try
            {
                Component gs = fGameSettingInst.GetValue(null) as Component;
                if (gs == null) return;
                Component trig = gs.GetComponent(tMovieTrigger);
                if (trig == null) return;
                if (fTrigGoMovie != null)
                {
                    GameObject go = fTrigGoMovie.GetValue(trig) as GameObject;
                    if (go != null) primaryMap = go.GetComponent(tMovieMap);
                }
                if (fTrigGoContinue != null)
                {
                    GameObject go = fTrigGoContinue.GetValue(trig) as GameObject;
                    if (go != null) continueMap = go.GetComponent(tMovieMap);
                }
            }
            catch { }
        }

        static string MapName(object map)
        {
            Component c = map as Component;
            if (c != null && c.gameObject != null) return c.gameObject.name;
            return map != null ? map.GetType().Name : "null";
        }

        static int ReadFieldInt(object obj, FieldInfo f, int fallback)
        {
            if (f == null) return fallback;
            try
            {
                object target = f.IsStatic ? null : obj;
                if (!f.IsStatic && target == null) return fallback;
                return Convert.ToInt32(f.GetValue(target));
            }
            catch { return fallback; }
        }

        static int GetMovieGroupId(object map)
        {
            if (map == null || fMapPlayingMeg == null) return -1;
            try
            {
                object meg = fMapPlayingMeg.GetValue(map);
                if (meg == null) return -1;
                if (fMapGroupId == null) fMapGroupId = Util.FindField(meg.GetType(), "ID");
                return fMapGroupId != null ? ReadInt(meg, fMapGroupId, 0) : 0;
            }
            catch { return -1; }
        }

        static bool IsMovieMapBusy(object map)
        {
            if (map == null) return false;
            if (CollectionCount(map, fMapDelayClips) > 0) return true;
            if (CollectionCount(map, fMapNextClips) > 0) return true;
            if (CollectionCount(map, fMapPlayingNodes) > 0) return true;
            if (MovieMapOwnsActiveTalk(map)) return true;
            if (fMapTalkOptionMen != null)
            {
                try { if (fMapTalkOptionMen.GetValue(map) != null) return true; } catch { }
            }
            if (ReadFieldInt(map, fMapQuestionNextId, 0) > 0) return true;
            return false;
        }

        static bool MovieMapOwnsActiveTalk(object map)
        {
            if (map == null) return false;
            object talk = Util.GetLayer(tUITalk);
            if (talk == null || !GetBool(talk, fTalkMovie)) return false;

            int talkId = ReadFieldInt(map, fMapTalkNextId, -1);
            int groupId = ReadFieldInt(map, fMapGroupNextId, -1);
            if (talkId >= 0 && groupId > 0 && mFindMovieNode != null)
            {
                try
                {
                    object node = mFindMovieNode.Invoke(map, new object[] { talkId, groupId });
                    if (node != null) return true;
                }
                catch { }
            }
            if (groupId > 0 && GetMovieGroupId(map) == groupId) return true;
            return false;
        }

        static UnityEngine.Object[] GetSceneMovieMaps(bool forceRefresh)
        {
            if (tMovieMap == null) return null;
            string sc = SceneName();
            if (!forceRefresh && cachedMovieMaps != null && string.Equals(sc, cachedMovieMapsScene, StringComparison.Ordinal))
            {
                if (cachedMovieMaps.Length == 0) return cachedMovieMaps;
                for (int i = 0; i < cachedMovieMaps.Length; i++)
                    if (cachedMovieMaps[i] != null) return cachedMovieMaps;
            }
            UnityEngine.Object[] all = null;
            try { all = UnityEngine.Object.FindObjectsOfType(tMovieMap); } catch { }
            cachedMovieMaps = all ?? new UnityEngine.Object[0];
            cachedMovieMapsScene = sc;
            return cachedMovieMaps;
        }

        static void SanitizeZombieMovieMaps(bool passive, bool forceRefresh)
        {
            if (tMovieMap == null || fMapPlaying == null) return;
            UnityEngine.Object[] all = GetSceneMovieMaps(forceRefresh);
            if (all == null || all.Length == 0) return;

            bool globalMovie = StaticBool(fMovie, false);
            bool inBattle = StaticBool(fBattle, false);
            object primaryMap, continueMap;
            GetTriggerMovieMaps(out primaryMap, out continueMap);

            object liveOwner = null;
            for (int i = 0; i < all.Length; i++)
            {
                object m = all[i];
                if (m == null || !GetBool(m, fMapPlaying)) continue;
                if (MovieMapOwnsActiveTalk(m) || IsMovieMapBusy(m))
                {
                    if (liveOwner == null || m == primaryMap || MovieMapOwnsActiveTalk(m))
                        liveOwner = m;
                }
            }
            if (liveOwner == null && primaryMap != null && GetBool(primaryMap, fMapPlaying))
                liveOwner = primaryMap;

            for (int i = 0; i < all.Length; i++)
            {
                object m = all[i];
                if (m == null || !GetBool(m, fMapPlaying)) continue;
                if (m == liveOwner) continue;
                if (MovieMapOwnsActiveTalk(m) || IsMovieMapBusy(m)) continue;

                bool shouldClear = !globalMovie || inBattle || liveOwner != null || (!passive && m == continueMap);
                if (!shouldClear) continue;

                SetBool(m, fMapPlaying, false);
                SetBool(m, fMapJump, false);
                SetBool(m, fMapStartJump, false);
                Log.Line("StorySkip: neutralized zombie MovieEventMap " + MapName(m) +
                         (m == continueMap ? " (continueMap)" : "") +
                         " while globalMovie=" + globalMovie +
                         (inBattle ? " inBattle=True" : "") +
                         (liveOwner != null ? (" owner=" + MapName(liveOwner)) : ""));
            }
        }

        static object ActiveMovieMap(bool forceRefresh)
        {
            if (tMovieMap == null) return null;
            object primaryMap, continueMap;
            GetTriggerMovieMaps(out primaryMap, out continueMap);
            string sc = SceneName();

            try
            {
                UnityEngine.Object[] all = GetSceneMovieMaps(forceRefresh);
                if (all != null && all.Length > 0)
                {
                    object best = null;
                    int bestScore = -1;
                    for (int i = 0; i < all.Length; i++)
                    {
                        object c = all[i];
                        if (c == null || !GetBool(c, fMapPlaying)) continue;
                        int score = 1;
                        if (MovieMapOwnsActiveTalk(c)) score += 8;
                        if (IsMovieMapBusy(c)) score += 4;
                        if (c == primaryMap) score += 2;
                        Component comp = c as Component;
                        if (comp != null && comp.gameObject != null && !string.IsNullOrEmpty(sc) &&
                            comp.gameObject.name.StartsWith(sc, StringComparison.OrdinalIgnoreCase))
                            score += 1;
                        if (score > bestScore)
                        {
                            bestScore = score;
                            best = c;
                        }
                    }
                    if (best != null) return best;

                    if (primaryMap != null) return primaryMap;
                    if (!string.IsNullOrEmpty(sc))
                    {
                        for (int i = 0; i < all.Length; i++)
                        {
                            Component c = all[i] as Component;
                            if (c != null && c.gameObject != null &&
                                c.gameObject.name.StartsWith(sc, StringComparison.OrdinalIgnoreCase))
                                return all[i];
                        }
                    }
                    if (all[0] != null) return all[0];
                }
            }
            catch { }
            return primaryMap ?? Util.GetLayer(tMovieMap);
        }

        static bool IsMovieWaitingChoice(object map)
        {
            object talk = Util.GetLayer(tUITalk);
            if (talk != null && GetBool(talk, fTalkSelect)) return true;
            if (IsQuestionOpen()) return true;
            if (map != null)
            {
                if (fMapQuestionNextId != null)
                {
                    try { if (Convert.ToInt32(fMapQuestionNextId.GetValue(map)) > 0) return true; } catch { }
                }
                if (fMapTalkOptionMen != null)
                {
                    try { if (fMapTalkOptionMen.GetValue(map) != null) return true; } catch { }
                }
            }
            return false;
        }

        static void EnsureMovieDelegateGuards()
        {
            if (OptionGuardReady && fTalkOnMovieOptionClick != null && safeOptionClickDel != null)
            {
                object talk = Util.GetLayer(tUITalk);
                if (talk != null)
                {
                    try
                    {
                        Delegate cur = fTalkOnMovieOptionClick.GetValue(talk) as Delegate;
                        if (cur != null && cur.Method != mOnSafeMovieOptionClick &&
                            cur.Target != null && tMovieMap.IsInstanceOfType(cur.Target))
                        {
                            wrappedOptionMap = cur.Target;
                            fTalkOnMovieOptionClick.SetValue(talk, safeOptionClickDel);
                        }
                    }
                    catch { }
                }
            }

            if (safeQuestionClickDel != null && fQuestionOnMovieClick != null && mPlayMovieNode != null &&
                mFindMovieNode != null && fMapQuestionNextId != null && fMapQuestionGroupId != null)
            {
                object q = Util.GetLayer(tUIQuestion);
                if (q != null)
                {
                    try
                    {
                        Delegate cur = fQuestionOnMovieClick.GetValue(q) as Delegate;
                        if (cur != null && cur.Method != mOnSafeMovieQuestionClick &&
                            cur.Target != null && tMovieMap.IsInstanceOfType(cur.Target))
                        {
                            wrappedQuestionMap = cur.Target;
                            fQuestionOnMovieClick.SetValue(q, safeQuestionClickDel);
                        }
                    }
                    catch { }
                }
            }
        }

        static void OnSafeMovieOptionClick(GameObject go)
        {
            try
            {
                object talk = Util.GetLayer(tUITalk);
                if (talk == null) return;

                object map = (wrappedOptionMap as UnityEngine.Object) != null ? wrappedOptionMap : ActiveMovieMap(false);

                choiceSettleActive = false;
                choiceSettleMap = null;
                timeScaleBoosted = false;
                Time.timeScale = 1f;

                if (!GetBool(talk, fTalkMovie))
                    return;

                if (movieSkipActive)
                    FinishMovieSkip("choice-clicked");

                if (map == null) return;

                // 先捕获再清空状态，彻底规避原版同步进入下一个 TextOutOption 后被外层栈末尾覆写的 Bug
                object optMen = fMapTalkOptionMen != null ? fMapTalkOptionMen.GetValue(map) : null;
                if (fMapTalkOptionMen != null) fMapTalkOptionMen.SetValue(map, null);
                SetBool(talk, fTalkSelect, false);
                if (mTalkResetMovie != null) mTalkResetMovie.Invoke(talk, null);

                // 防止选项前未收敛的 bStartJump 泄漏导致后续台词与次级选项被同步跳过
                if (GetBool(map, fMapStartJump))
                {
                    SetBool(map, fMapStartJump, false);
                    SetBool(map, fMapJump, false);
                    ClearScreenOverlay(FindScreenOverlay(map));
                }

                if (optMen == null || mFindMovieNode == null || mPlayMovieNode == null) return;

                int idx = -1;
                if (go != null && tSelectBtn != null && fSelectBtnIndex != null)
                {
                    Component sb = go.GetComponent(tSelectBtn);
                    if (sb != null) idx = ReadInt(sb, fSelectBtnIndex, -1);
                }

                FieldInfo optField = null;
                if (idx == 0) optField = fNodeOpt1;
                else if (idx == 1) optField = fNodeOpt2;
                else if (idx == 2) optField = fNodeOpt3;
                else if (idx == 3) optField = fNodeOpt4;
                if (optField == null) return;

                int nextId = ReadInt(optMen, optField, -1);
                if (nextId < 0) return;

                int groupId = ReadInt(optMen, fNodeGroupId, -1);
                object nextNode = mFindMovieNode.Invoke(map, new object[] { nextId, groupId });
                if (nextNode != null)
                    mPlayMovieNode.Invoke(map, new object[] { nextNode });
            }
            catch (Exception e)
            {
                Errors.Record("hk.skip.optclick", e);
                Log.Line("StorySkip OnSafeMovieOptionClick error: " + e.GetType().Name + ": " + e.Message);
            }
        }

        static void OnSafeMovieQuestionClick(GameObject go)
        {
            try
            {
                object map = (wrappedQuestionMap as UnityEngine.Object) != null ? wrappedQuestionMap : ActiveMovieMap(false);
                if (map == null || mFindMovieNode == null || mPlayMovieNode == null) return;

                int qNext = ReadFieldInt(map, fMapQuestionNextId, -1);
                int qGroup = ReadFieldInt(map, fMapQuestionGroupId, -1);
                if (qNext < 0) return;

                SetInt(map, fMapQuestionNextId, -1);
                SetInt(map, fMapQuestionGroupId, -1);

                object qUi = Util.GetLayer(tUIQuestion);
                if (qUi != null && mQuestionEndMovie != null)
                    mQuestionEndMovie.Invoke(qUi, null);

                choiceSettleActive = false;
                choiceSettleMap = null;
                if (timeScaleBoosted) RestoreTimeScale(1f);

                if (movieSkipActive)
                    FinishMovieSkip("question-clicked");

                if (GetBool(map, fMapStartJump))
                {
                    SetBool(map, fMapStartJump, false);
                    SetBool(map, fMapJump, false);
                    ClearScreenOverlay(FindScreenOverlay(map));
                }

                object nextNode = mFindMovieNode.Invoke(map, new object[] { qNext, qGroup });
                if (nextNode != null)
                    mPlayMovieNode.Invoke(map, new object[] { nextNode });
            }
            catch (Exception e)
            {
                Errors.Record("hk.skip.qclick", e);
                Log.Line("StorySkip OnSafeMovieQuestionClick error: " + e.GetType().Name + ": " + e.Message);
            }
        }

        static void RestoreTimeScale(float target)
        {
            if (!timeScaleBoosted) return;
            timeScaleBoosted = false;
            Time.timeScale = target;
        }

        static bool ShouldKeepChoiceTimePaused(object map)
        {
            if (map == null || fMapTalkOptionMen == null) return false;
            try
            {
                if (fMapTalkOptionMen.GetValue(map) != null) return true;
            }
            catch { }
            return false;
        }

        static void BeginChoiceSettle(object map)
        {
            if (map == null) return;
            choiceSettleActive = true;
            choiceSettleMap = map;
            choiceSettleDeadline = Time.realtimeSinceStartup + ChoiceSettleTimeout;
            if (HotkeyRegistry.Verbose)
                Log.Line("StorySkip: choice-settle started for " + MapName(map) +
                         " delayClips=" + CollectionCount(map, fMapDelayClips));
        }

        static void TickChoiceSettle()
        {
            if (!StaticBool(fMovie, false) || StaticBool(fBattle, false) || IsLoadingNow() ||
                (choiceSettleMap as UnityEngine.Object) == null)
            {
                choiceSettleActive = false;
                choiceSettleMap = null;
                RestoreTimeScale(1f);
                return;
            }

            if (!IsMovieWaitingChoice(choiceSettleMap))
            {
                choiceSettleActive = false;
                choiceSettleMap = null;
                RestoreTimeScale(1f);
                return;
            }

            bool startJump = GetBool(choiceSettleMap, fMapStartJump);
            bool jump = GetBool(choiceSettleMap, fMapJump);
            int delayCnt = CollectionCount(choiceSettleMap, fMapDelayClips);
            float restoreTarget = ShouldKeepChoiceTimePaused(choiceSettleMap) ? 1E-6f : 1f;

            if (!startJump && !jump)
            {
                RestoreTimeScale(restoreTarget);
                object so = FindScreenOverlay(choiceSettleMap);
                if (so != null && ReadSOIntensity(so) < 0.95f)
                    ClearScreenOverlay(so);
                choiceSettleActive = false;
                choiceSettleMap = null;
                if (HotkeyRegistry.Verbose) Log.Line("StorySkip: choice-settle completed cleanly");
                return;
            }

            float now = Time.realtimeSinceStartup;
            if (now < choiceSettleDeadline)
            {
                if (startJump && delayCnt > 0)
                {
                    Time.timeScale = DelayDrainTimeScale;
                    timeScaleBoosted = true;
                }
                else
                {
                    RestoreTimeScale(restoreTarget);
                }
                return;
            }

            string settledName = MapName(choiceSettleMap);
            SetBool(choiceSettleMap, fMapStartJump, false);
            SetBool(choiceSettleMap, fMapJump, false);
            ClearScreenOverlay(FindScreenOverlay(choiceSettleMap));
            RestoreTimeScale(restoreTarget);
            choiceSettleActive = false;
            choiceSettleMap = null;
            Log.Line("StorySkip: choice-settle deadline forced clear for " + settledName);
        }

        static string ExecuteStartMovieSkip(string source)
        {
            SanitizeZombieMovieMaps(false, true);
            object map = ActiveMovieMap(true);
            if (map == null)
                return LastResult = "movie-skip-ignored:no-map";

            if (IsMovieWaitingChoice(map))
                return LastResult = "movie-choice-wait";

            choiceSettleActive = false;
            choiceSettleMap = null;
            movieSkipActive = true;
            movieSkipStartRealtime = Time.realtimeSinceStartup;
            movieSkipNextPumpAt = 0f;
            movieSkipIdleSince = 0f;
            movieSkipLastSig = -1;
            movieSkipLastProgressAt = movieSkipStartRealtime;
            movieSkipStartScene = SceneName();
            movieSkipGroups = 0;
            movieSkipTalkClicks = 0;
            TotalSkips++;

            PumpMovieSkip(map, true);
            LastResult = "movie-skip-started(" + source + ",groups=" + movieSkipGroups + ",talks=" + movieSkipTalkClicks + ")";
            if (HotkeyRegistry.Verbose) Log.Line("StorySkip: " + LastResult);
            return LastResult;
        }

        static void TickMovieSkip()
        {
            if (!HotkeyRegistry.StorySkipEnabled)
            {
                FinishMovieSkip("disabled");
                return;
            }
            if (!StaticBool(fMovie, false))
            {
                FinishMovieSkip("ended");
                ScheduleBlackScreenCheck();
                return;
            }
            if (StaticBool(fBattle, false))
            {
                FinishMovieSkip("battle");
                return;
            }
            if (IsLoadingNow() || !string.Equals(SceneName(), movieSkipStartScene, StringComparison.Ordinal))
            {
                FinishMovieSkip("loading-or-scene-change");
                return;
            }

            SanitizeZombieMovieMaps(true, false);
            object map = ActiveMovieMap(false);
            if (map == null)
            {
                RecoverBlackScreen(null);
                FinishMovieSkip("no-map");
                return;
            }
            if (IsMovieWaitingChoice(map))
            {
                if (GetBool(map, fMapStartJump) || GetBool(map, fMapJump))
                    BeginChoiceSettle(map);
                FinishMovieSkip("choice-wait");
                return;
            }

            object talk = Util.GetLayer(tUITalk);
            bool inMovieTalk = talk != null && GetBool(talk, fTalkMovie);
            bool startJump = GetBool(map, fMapStartJump);
            bool jump = GetBool(map, fMapJump);
            int delayCnt = CollectionCount(map, fMapDelayClips);
            int nextCnt = CollectionCount(map, fMapNextClips);
            int playingCnt = CollectionCount(map, fMapPlayingNodes);

            if (startJump && delayCnt > 0 && !inMovieTalk)
            {
                Time.timeScale = DelayDrainTimeScale;
                timeScaleBoosted = true;
            }
            else if (timeScaleBoosted)
            {
                RestoreTimeScale(1f);
            }

            float now = Time.realtimeSinceStartup;
            int sig = (GetMovieGroupId(map) * 397) ^ (movieSkipTalkClicks * 31) ^ (delayCnt * 7) ^
                      (nextCnt * 13) ^ (playingCnt * 17) ^ (inMovieTalk ? 1 : 0) ^ (startJump ? 2 : 0);
            if (sig != movieSkipLastSig)
            {
                movieSkipLastSig = sig;
                movieSkipLastProgressAt = now;
            }

            bool fadeOutPending = jump && !startJump;
            bool busyNow = IsMovieMapBusy(map) || MovieMapOwnsActiveTalk(map) || inMovieTalk || fadeOutPending;
            if (busyNow)
            {
                movieSkipIdleSince = 0f;
            }
            else
            {
                if (movieSkipIdleSince <= 0f) movieSkipIdleSince = now;
                if (now - movieSkipIdleSince >= MovieGhostIdleDuration)
                {
                    RestoreTimeScale(1f);
                    RecoverBlackScreen(map);
                    FinishMovieSkip("ghost-idle");
                    return;
                }
            }

            if (now - movieSkipStartRealtime > MovieSkipHardTimeout ||
                now - movieSkipLastProgressAt > MovieSkipNoProgressTimeout)
            {
                RestoreTimeScale(1f);
                RecoverBlackScreen(map);
                FinishMovieSkip("timeout");
                return;
            }

            if (now < movieSkipNextPumpAt) return;
            movieSkipNextPumpAt = now + MoviePumpInterval;
            PumpMovieSkip(map, false);
        }

        static void PumpMovieSkip(object map, bool immediate)
        {
            if (map == null) return;
            // 1. 先触发 JumpMovieFadeOut（0.25s 实时淡出），避免先点掉最后一句对白导致 SetPlayingStatus 时 bStartJump=false 而跳过 JumpMovieFadeIn
            if (GetBool(map, fMapPlaying) && !GetBool(map, fMapJump) && Camera.main != null && mJumpFadeOut != null)
            {
                if (Time.timeScale < 0.01f) Time.timeScale = 1f;
                SetBool(map, fMapJump, true);
                try
                {
                    IEnumerator it = (IEnumerator)mJumpFadeOut.Invoke(map, null);
                    MonoBehaviour mb = map as MonoBehaviour;
                    if (it != null && mb != null)
                    {
                        mb.StartCoroutine(it);
                        movieSkipGroups++;
                    }
                }
                catch (Exception e)
                {
                    Log.Line("StorySkip JumpMovieFadeOut error: " + e.GetType().Name + ": " + e.Message);
                }
            }
            else if (Time.timeScale < 0.01f)
            {
                Time.timeScale = 1f;
            }

            // 2. 等待 bStartJump 就绪后，再推进确实归属于当前 MovieEventMap 的电影内对白
            bool fadeReady = fMapStartJump == null || !GetBool(map, fMapJump) || GetBool(map, fMapStartJump) || !GetBool(map, fMapPlaying);
            if (!fadeReady) return;

            object talk = Util.GetLayer(tUITalk);
            if (talk != null && GetBool(talk, fTalkMovie) && !GetBool(talk, fTalkSelect))
            {
                int nextTalk = ReadFieldInt(map, fMapTalkNextId, -1);
                if (!MovieMapOwnsActiveTalk(map) && nextTalk >= 0) return;

                if (Time.timeScale < 0.01f) Time.timeScale = 1f;
                try
                {
                    if (mTextOutOnClick != null)
                    {
                        mTextOutOnClick.Invoke(map, new object[] { null });
                        movieSkipTalkClicks++;
                    }
                }
                catch { }
            }
        }

        static object FindScreenOverlay(object map)
        {
            if (map != null && fMapSO != null)
            {
                try
                {
                    object so = fMapSO.GetValue(map);
                    if (so != null) return so;
                }
                catch { }
            }
            Camera mc = Camera.main;
            if (mc != null && tScreenOverlay != null)
            {
                if (cachedOverlayCam == mc && (cachedScreenOverlay as UnityEngine.Object) != null)
                    return cachedScreenOverlay;
                try
                {
                    object so = mc.GetComponent(tScreenOverlay);
                    cachedOverlayCam = mc;
                    cachedScreenOverlay = so;
                    if (so != null) return so;
                }
                catch { }
            }
            return null;
        }

        static float ReadSOIntensity(object so)
        {
            if (so == null) return 1f;
            try
            {
                if (fSOIntensity != null) return Convert.ToSingle(fSOIntensity.GetValue(so));
                if (pSOIntensity != null) return Convert.ToSingle(pSOIntensity.GetValue(so, null));
            }
            catch { }
            return 1f;
        }

        static void ClearScreenOverlay(object so)
        {
            if (so == null) return;
            try
            {
                if (fSOIntensity != null) fSOIntensity.SetValue(so, 1f);
                else if (pSOIntensity != null) pSOIntensity.SetValue(so, 1f, null);
                Behaviour b = so as Behaviour;
                if (b != null) b.enabled = false;
            }
            catch { }
        }

        static void ScheduleBlackScreenCheck()
        {
            blackRecoverPending = true;
            blackRecoverDeadline = Time.realtimeSinceStartup + 0.6f;
        }

        static void TickBlackScreenRecovery()
        {
            if (!blackRecoverPending) return;
            if (movieSkipActive || StaticBool(fMovie, false) || IsLoadingNow())
            {
                blackRecoverPending = false;
                return;
            }
            object so = FindScreenOverlay(null);
            Behaviour b = so as Behaviour;
            bool stuckBlack = b != null && b.enabled && ReadSOIntensity(so) < 0.05f;
            if (!stuckBlack)
            {
                blackRecoverPending = false;
                return;
            }
            if (Time.realtimeSinceStartup >= blackRecoverDeadline)
            {
                blackRecoverPending = false;
                ClearScreenOverlay(so);
                if (Time.timeScale < 0.01f) Time.timeScale = 1f;
                Log.Line("StorySkip: watchdog cleared stuck black ScreenOverlay");
            }
        }

        static void RecoverBlackScreen(object map)
        {
            RestoreTimeScale(1f);
            if (Time.timeScale < 0.01f) Time.timeScale = 1f;
            ClearScreenOverlay(FindScreenOverlay(map));
            if (map != null && GetBool(map, fMapPlaying))
            {
                try
                {
                    if (mSetPlayingStatus != null) mSetPlayingStatus.Invoke(map, null);
                }
                catch { }
                SetBool(map, fMapPlaying, false);
                SetBool(map, fMapJump, false);
                SetBool(map, fMapStartJump, false);
            }
            SanitizeZombieMovieMaps(false, true);
            Log.Line("StorySkip: RecoverBlackScreen executed for " + MapName(map) +
                     " group=" + GetMovieGroupId(map) + " scene=" + SceneName());
        }

        static void FinishMovieSkip(string reason)
        {
            movieSkipActive = false;
            movieSkipIdleSince = 0f;
            if (!choiceSettleActive) RestoreTimeScale(1f);
            LastResult = "movie-skip:" + reason + "(groups=" + movieSkipGroups + ",talks=" + movieSkipTalkClicks + ")";
            if (HotkeyRegistry.Verbose) Log.Line("StorySkip: " + LastResult);
        }

        // ---- 3. 大地图普通 NPC 对话跳过（UITalk） ----

        static bool IsMapTalkActive(object talk)
        {
            if (talk == null) return false;
            if (!StaticBool(fPlayerTalk, false)) return false;
            if (StaticBool(fMovie, false) || GetBool(talk, fTalkMovie)) return false;
            if (GetBool(talk, fTalkSelect)) return false;
            object typeNode = fTalkTypeNode != null ? fTalkTypeNode.GetValue(talk) : null;
            if (typeNode == null) return false;
            GameObject clickGo = fTalkClickBack != null ? Util.ControlGo(fTalkClickBack.GetValue(talk)) : null;
            return clickGo != null && clickGo.activeInHierarchy;
        }

        static string ExecuteSkipMapTalk(object talk, string source)
        {
            int steps = 0;
            string stopReason = "max-steps";

            for (int i = 0; i < MaxSyncSteps; i++)
            {
                if (!StaticBool(fPlayerTalk, false)) { stopReason = "ended"; break; }
                if (GetBool(talk, fTalkSelect)) { stopReason = "choice"; break; }
                if (StaticBool(fMovie, false) || GetBool(talk, fTalkMovie)) { stopReason = "movie"; break; }
                if (StaticBool(fBattle, false)) { stopReason = "battle"; break; }
                if (StaticBool(fCFormOpen, false) || IsStoreOpen() || IsQuestionOpen()) { stopReason = "popup"; break; }
                if (IsLoadingNow()) { stopReason = "loading"; break; }

                object prevNode = fTalkTypeNode != null ? fTalkTypeNode.GetValue(talk) : null;
                if (prevNode == null) { stopReason = "no-node"; break; }
                int prevIdx = ReadInt(talk, fTalkIndex, -1);
                int count = GetListCount(prevNode, ref fMapTalkList, "m_MapTalkNodeList");
                if (prevIdx < 0 || (count >= 0 && prevIdx >= count)) { stopReason = "index-oob"; break; }

                try
                {
                    mTalkClickBack.Invoke(talk, new object[] { null });
                    steps++;
                }
                catch (Exception e)
                {
                    Errors.Record("hk.skip.maptalk", e);
                    stopReason = "error:" + e.GetType().Name;
                    break;
                }

                if (!StaticBool(fPlayerTalk, false)) { stopReason = "ended"; break; }
                if (GetBool(talk, fTalkSelect)) { stopReason = "choice"; break; }
                if (StaticBool(fMovie, false) || GetBool(talk, fTalkMovie)) { stopReason = "movie"; break; }
                if (StaticBool(fBattle, false)) { stopReason = "battle"; break; }
                if (StaticBool(fCFormOpen, false) || IsStoreOpen() || IsQuestionOpen()) { stopReason = "popup"; break; }
                if (IsLoadingNow()) { stopReason = "loading"; break; }

                object curNode = fTalkTypeNode != null ? fTalkTypeNode.GetValue(talk) : null;
                int curIdx = ReadInt(talk, fTalkIndex, -1);
                if (curNode == prevNode && curIdx == prevIdx)
                {
                    stopReason = "stalled";
                    break;
                }
            }

            if (steps > 0) TotalSkips++;
            LastResult = "map-talk:" + stopReason + "(" + source + ",steps=" + steps + ")";
            if (HotkeyRegistry.Verbose) Log.Line("StorySkip: " + LastResult);
            return LastResult;
        }

        // ---- 4. 养成模式人物/事件对话跳过（UIDevelop） ----

        static bool IsDevelopTalkGroupsActive(object dev)
        {
            if (dev == null || fDevTalkGroups == null) return false;
            try
            {
                GameObject go = Util.ControlGo(fDevTalkGroups.GetValue(dev));
                return go != null && go.activeInHierarchy;
            }
            catch { return false; }
        }

        static bool IsDevelopTalkActive(object dev)
        {
            if (dev == null) return false;
            Component comp = dev as Component;
            if (comp != null && comp.gameObject != null && !comp.gameObject.activeInHierarchy) return false;
            if (!IsDevelopTalkGroupsActive(dev)) return false;
            if (GetBool(dev, fDevSelect) || GetBool(dev, fDevInGame) ||
                GetBool(dev, fDevGameOver) || GetBool(dev, fDevOverScene))
                return false;
            object typeNode = fDevTalkTypeNode != null ? fDevTalkTypeNode.GetValue(dev) : null;
            if (typeNode == null) return false;
            int idx = ReadInt(dev, fDevTalkIndex, -1);
            int count = GetListCount(typeNode, ref fDevTalkList, "m_TalkNodeList");
            return idx >= 0 && count > 0 && idx < count;
        }

        static string ExecuteSkipDevelopTalk(object dev, string source)
        {
            int steps = 0;
            string stopReason = "max-steps";

            for (int i = 0; i < MaxSyncSteps; i++)
            {
                if (!IsDevelopTalkGroupsActive(dev)) { stopReason = "ended"; break; }
                if (GetBool(dev, fDevSelect)) { stopReason = "choice"; break; }
                if (GetBool(dev, fDevInGame)) { stopReason = "ingame"; break; }
                if (GetBool(dev, fDevGameOver)) { stopReason = "gameover"; break; }
                if (GetBool(dev, fDevOverScene)) { stopReason = "overscene"; break; }
                if (StaticBool(fBattle, false)) { stopReason = "battle"; break; }
                if (StaticBool(fMovie, false)) { stopReason = "movie"; break; }
                if (StaticBool(fPlayingSmallGame, false) || StaticBool(fUIEnd, false)) { stopReason = "minigame-or-end"; break; }
                if (StaticBool(fCFormOpen, false) || IsStoreOpen() || IsQuestionOpen()) { stopReason = "popup"; break; }
                if (IsLoadingNow()) { stopReason = "loading"; break; }

                object prevNode = fDevTalkTypeNode != null ? fDevTalkTypeNode.GetValue(dev) : null;
                if (prevNode == null) { stopReason = "no-node"; break; }
                int prevIdx = ReadInt(dev, fDevTalkIndex, -1);
                int count = GetListCount(prevNode, ref fDevTalkList, "m_TalkNodeList");
                if (prevIdx < 0 || count <= 0 || prevIdx >= count) { stopReason = "index-oob"; break; }

                try
                {
                    mDevTalkClick.Invoke(dev, new object[] { null });
                    steps++;
                }
                catch (Exception e)
                {
                    Errors.Record("hk.skip.devtalk", e);
                    stopReason = "error:" + e.GetType().Name;
                    break;
                }

                if (!IsDevelopTalkGroupsActive(dev)) { stopReason = "ended"; break; }
                if (GetBool(dev, fDevSelect)) { stopReason = "choice"; break; }
                if (GetBool(dev, fDevInGame)) { stopReason = "ingame"; break; }
                if (GetBool(dev, fDevGameOver)) { stopReason = "gameover"; break; }
                if (GetBool(dev, fDevOverScene)) { stopReason = "overscene"; break; }
                if (StaticBool(fBattle, false)) { stopReason = "battle"; break; }
                if (StaticBool(fMovie, false)) { stopReason = "movie"; break; }
                if (StaticBool(fPlayingSmallGame, false) || StaticBool(fUIEnd, false)) { stopReason = "minigame-or-end"; break; }
                if (StaticBool(fCFormOpen, false) || IsStoreOpen() || IsQuestionOpen()) { stopReason = "popup"; break; }
                if (IsLoadingNow()) { stopReason = "loading"; break; }

                object curNode = fDevTalkTypeNode != null ? fDevTalkTypeNode.GetValue(dev) : null;
                int curIdx = ReadInt(dev, fDevTalkIndex, -1);
                if (curNode == prevNode && curIdx == prevIdx)
                {
                    stopReason = "stalled";
                    break;
                }
            }

            if (steps > 0) TotalSkips++;
            LastResult = "develop-talk:" + stopReason + "(" + source + ",steps=" + steps + ")";
            if (HotkeyRegistry.Verbose) Log.Line("StorySkip: " + LastResult);
            return LastResult;
        }

        // ---- 辅助工具 ----

        static bool IsLoadingNow()
        {
            if (StaticBool(fLoading, false)) return true;
            if (mGameIsLoading != null)
            {
                try { if (Convert.ToBoolean(mGameIsLoading.Invoke(null, null))) return true; } catch { }
            }
            string sc = SceneName();
            return !StaticBool(fUIDevelop, false) &&
                   sc.IndexOf("Loading", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static bool IsQuestionOpen()
        {
            object q = Util.GetLayer(tUIQuestion);
            if (q != null && fQuestionGroup != null)
            {
                try
                {
                    GameObject go = Util.ControlGo(fQuestionGroup.GetValue(q));
                    if (go != null && go.activeInHierarchy) return true;
                }
                catch { }
            }
            return false;
        }

        static bool IsStoreOpen()
        {
            object s = Util.GetLayer(tUIStore);
            if (s != null && fStoreGroup != null)
            {
                try
                {
                    GameObject go = Util.ControlGo(fStoreGroup.GetValue(s));
                    if (go != null && go.activeInHierarchy) return true;
                }
                catch { }
            }
            return false;
        }

        static bool IsTextSensitiveCombo(HotkeyCombo c)
        {
            if (c.Mods != HotkeyMods.None) return false;
            return (c.Key >= 97 && c.Key <= 122) || (c.Key >= 48 && c.Key <= 57) || c.Key == 32;
        }

        static string SceneName()
        {
            try { return Application.loadedLevelName ?? ""; } catch { return ""; }
        }

        static bool StaticBool(FieldInfo f, bool fallback)
        {
            if (f == null) return fallback;
            try { return Convert.ToBoolean(f.GetValue(null)); } catch { return fallback; }
        }

        static bool GetBool(object o, FieldInfo f)
        {
            if (o == null || f == null) return false;
            try { return Convert.ToBoolean(f.GetValue(o)); } catch { return false; }
        }

        static int ReadInt(object o, FieldInfo f, int fallback)
        {
            if (o == null || f == null) return fallback;
            try { return Convert.ToInt32(f.GetValue(o)); } catch { return fallback; }
        }

        static int CollectionCount(object owner, FieldInfo f)
        {
            if (owner == null || f == null) return -1;
            try
            {
                ICollection col = f.GetValue(owner) as ICollection;
                return col != null ? col.Count : -1;
            }
            catch { return -1; }
        }

        static int GetListCount(object owner, ref FieldInfo cachedField, string fieldName)
        {
            if (owner == null) return -1;
            if (cachedField == null) cachedField = Util.FindField(owner.GetType(), fieldName);
            if (cachedField == null) return -1;
            try
            {
                ICollection col = cachedField.GetValue(owner) as ICollection;
                return col != null ? col.Count : -1;
            }
            catch { return -1; }
        }

        static void SetBool(object o, FieldInfo f, bool v)
        {
            if (o == null || f == null) return;
            try { f.SetValue(o, v); } catch { }
        }

        static void SetInt(object o, FieldInfo f, int v)
        {
            if (o == null || f == null) return;
            try { f.SetValue(o, v); } catch { }
        }

        static void StopMovieTex(object movie, FieldInfo f)
        {
            if (movie == null || f == null) return;
            try
            {
                object tex = f.GetValue(movie);
                if (tex == null) return;
                MethodInfo stop = tex.GetType().GetMethod("Stop", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                if (stop != null) stop.Invoke(tex, null);
            }
            catch { }
        }

        static void DeactivateControl(object layer, FieldInfo f)
        {
            if (layer == null || f == null) return;
            try
            {
                GameObject go = Util.ControlGo(f.GetValue(layer));
                if (go != null) go.SetActive(false);
            }
            catch { }
        }
    }
}
