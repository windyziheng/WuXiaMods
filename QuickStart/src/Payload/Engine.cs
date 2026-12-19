// Engine.cs - QuickStart 核心：跳过开场动画 + 新游戏自动快进到杜康村并打通仇霸教程战。
//
// 机制（活体实证）：
//   开场：UIMovie.Update() 播 m_bBoycott(忠告~1s)→m_bLogo(Logo片)→m_bStart(片头)；
//         m_iWatch = PlayerPrefs("Movie")（首启强制看）。跳过 = 停片+清标志+StartMovieEnd 的
//         BGM/PlayerPrefs 收束 + 显示 UIStart（并隐藏 UIMovie）。
//   新游戏：UIStart.BtnPlayerOkOnClick → Game.LoadScene("M0026")；M0026 播"说书人/十三大盗"
//         短电影（组 22610001→22610002→10500001→10500003→10500002），随后 M0005(杜康) 进入战前剧情，
//         由游戏自带 F2 跳过通道（bJump + JumpMovieFadeOut）直接跳；若电影对话框已弹出且等待点击，
//         则仅在 UITalk.m_bMovie==true 且非选择状态时调用 TextOutOnClick 安全推进。
//   杜康开场后触发仇霸战（BattleControl.iLastBattleID=210038，=105003 复用）：BattleControl.EndBattle(0)
//         判玩家胜；胜利结算把 10500004 写入 PlayerStatus.m_EventList。
//   终点：胜利事件 10500004 写入即停手，停在仇霸战刚结束的史刚战后对话处。
//
// 一切都是反射调用游戏原生方法（不伪造状态），停用/关开关即停手，游戏数据零残留。
using System;
using System.Collections;
using System.Reflection;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace QuickStart
{
    public static class Engine
    {
        public const string OpeningScene = "M0026";
        public const string DukangScene = "M0005";
        public const int EmbaBattleA = 210038;   // 仇霸战（本次实测）
        public const int EmbaBattleB = 105003;   // 同表复用 ID
        public const int EmbaVictoryMovie = 10500004; // 仇霸战胜利后续电影（写入 m_EventList）

        static bool resolved;
        static string resolveNote = "";

        // UIMovie
        static Type tMovie;
        static FieldInfo fMovieTex, fLogoTex, fMovieImg, fStartImg, fLogoImg, fBStart, fBLogo, fBBoycott, fIWatch;
        static MethodInfo mStartMovieEnd, mHideMovie;

        // MovieEventMap
        static Type tMovieMap;
        static MethodInfo mTextOutClick;
        static FieldInfo fBMoviePlaying;
        static FieldInfo fBJump;
        static FieldInfo fBStartJump;
        static FieldInfo fQuestionNextId;
        static FieldInfo fTalkOptionMen;
        static FieldInfo fTalkNextId;      // MovieEventMap.iTalkNextID（static，卡死诊断用）
        static FieldInfo fNextClipList;    // MovieEventMap.NextClipList（卡死诊断用）
        static FieldInfo fDelayClipList;   // MovieEventMap.DelayClipList（卡死诊断用）
        static FieldInfo fPlayingNodeList; // MovieEventMap.playingNodeList（卡死诊断用）
        static MethodInfo mJumpFadeOut;

        // GameGlobal（电影/战斗门控）
        static Type tGameGlobal;
        static FieldInfo fGMovie, fGBattle, fGBattleTalk, fGCanJump;

        // UITalk
        static Type tTalk;
        static FieldInfo fTalkMovie;
        static FieldInfo fTalkSelect;

        // BattleControl
        static Type tBattle;
        static FieldInfo fBattleInstance, fLastBattleId;
        static MethodInfo mEndBattle;

        // UINGUIGameOverMenu（保留：若 EndBattle 后停在结算界面，可自动点继续）
        static Type tGameOver;
        static MethodInfo mOnMenuButton;

        // UIStart
        static Type tStart;
        static MethodInfo mStartShow, mStartHide;

        // PlayerStatus
        static Type tStatus;
        static FieldInfo fEventList;

        public static bool IntroSkipped;
        public static int Stage;   // 0=idle 1=driving 2=done
        static bool battleEnded;
        static float battleSeenAt = -1f;
        static float nextTick;
        static float nextAdvance;      // 电影对话安全快进节流
        static float jumpSeenAt = -1f; // 观察到 bJump=true 的起始时刻（卡死诊断）
        static bool skipLogged;
        static bool stuckLogged;
        static string lastScene = "";

        public static string ResolveNote { get { return resolveNote; } }
        public static bool Resolved { get { return resolved; } }
        public static string StageName { get { return Stage == 0 ? "idle" : Stage == 1 ? "driving" : "done"; } }

        // ── 反射解析（游戏程序集已在内存解密，Util.Find 直读活体类型） ──
        public static bool Resolve()
        {
            if (resolved) return true;
            resolved = false;
            resolveNote = "";
            try
            {
                tMovie = Util.Find("Heluo.Wulin.UI.UIMovie");
                tStart = Util.Find("Heluo.Wulin.UI.UIStart");
                tMovieMap = Util.Find("MovieEventMap");
                tTalk = Util.Find("Heluo.Wulin.UI.UITalk");
                tBattle = Util.Find("BattleControl");
                tGameOver = Util.Find("UINGUIGameOverMenu");
                tStatus = Util.Find("Heluo.Wulin.PlayerStatus");
                tGameGlobal = Util.Find("GameGlobal");

                if (tMovie != null)
                {
                    fMovieTex = Util.FindField(tMovie, "m_MovieTexture");
                    fLogoTex = Util.FindField(tMovie, "m_LogoTexture");
                    fMovieImg = Util.FindField(tMovie, "m_MovieImage");
                    fStartImg = Util.FindField(tMovie, "m_StartImage");
                    fLogoImg = Util.FindField(tMovie, "m_LogoImage");
                    fBStart = Util.FindField(tMovie, "m_bStart");
                    fBLogo = Util.FindField(tMovie, "m_bLogo");
                    fBBoycott = Util.FindField(tMovie, "m_bBoycott");
                    fIWatch = Util.FindField(tMovie, "m_iWatch");
                    mStartMovieEnd = Util.MethodByArity(tMovie, "StartMovieEnd", 0);
                    mHideMovie = Util.MethodByArity(tMovie, "Hide", 0);
                }
                if (tMovieMap != null)
                {
                    mTextOutClick = Util.MethodByArity(tMovieMap, "TextOutOnClick", 1);
                    fBMoviePlaying = Util.FindField(tMovieMap, "bMoviePlaying");
                    fBJump = Util.FindField(tMovieMap, "bJump");
                    fBStartJump = Util.FindField(tMovieMap, "bStartJump");
                    fQuestionNextId = Util.FindField(tMovieMap, "iQuestionNextID");
                    fTalkOptionMen = Util.FindField(tMovieMap, "talkOptionMen");
                    fTalkNextId = Util.FindField(tMovieMap, "iTalkNextID");
                    fNextClipList = Util.FindField(tMovieMap, "NextClipList");
                    fDelayClipList = Util.FindField(tMovieMap, "DelayClipList");
                    fPlayingNodeList = Util.FindField(tMovieMap, "playingNodeList");
                    mJumpFadeOut = Util.MethodByArity(tMovieMap, "JumpMovieFadeOut", 0);
                }
                if (tTalk != null)
                {
                    fTalkMovie = Util.FindField(tTalk, "m_bMovie");
                    fTalkSelect = Util.FindField(tTalk, "m_bSelect");
                }
                if (tBattle != null)
                {
                    fBattleInstance = Util.FindField(tBattle, "instance");
                    fLastBattleId = Util.FindField(tBattle, "iLastBattleID");
                    mEndBattle = Util.MethodByArity(tBattle, "EndBattle", 1);
                }
                if (tGameOver != null) mOnMenuButton = Util.MethodByArity(tGameOver, "OnMenuButton", 0);
                if (tStart != null)
                {
                    mStartShow = Util.MethodByArity(tStart, "Show", 0);
                    mStartHide = Util.MethodByArity(tStart, "Hide", 0);
                }
                if (tStatus != null) fEventList = Util.FindField(tStatus, "m_EventList");
                if (tGameGlobal != null)
                {
                    fGMovie = Util.FindField(tGameGlobal, "m_bMovie");
                    fGBattle = Util.FindField(tGameGlobal, "m_bBattle");
                    fGBattleTalk = Util.FindField(tGameGlobal, "m_bBattleTalk");
                    fGCanJump = Util.FindField(tGameGlobal, "m_bCanJumpMovie");
                }

                resolved = tMovie != null && tMovieMap != null && tTalk != null && tBattle != null;
                resolveNote = "movie=" + (tMovie != null) + " map=" + (tMovieMap != null) +
                              " talk=" + (tTalk != null) + " battle=" + (tBattle != null) +
                              " gameOver=" + (tGameOver != null) + " start=" + (tStart != null) +
                              " player=" + (tStatus != null);
                return resolved;
            }
            catch (Exception e)
            {
                resolveNote = e.GetType().Name + ": " + e.Message;
                Errors.Record("qs-resolve", e);
                return false;
            }
        }

        // ── 每帧驱动（Driver 调用）+ 0.15s 节流 ──
        public static void Tick(bool gateEnabled)
        {
            if (Time.realtimeSinceStartup < nextTick) return;
            nextTick = Time.realtimeSinceStartup + 0.15f;
            try
            {
                if (!Resolve()) return;
                if (!gateEnabled) return;

                if (Config.Intro && !IntroSkipped)
                {
                    object movie = Util.GetLayer(tMovie);
                    if (movie != null) SkipIntro(movie);
                }

                if (Config.QuickStart) DriveQuickStart();
            }
            catch (Exception e)
            {
                Errors.Record("qs-tick", e);
                if (Config.Verbose) Log.Line("tick " + e.GetType().Name + ": " + e.Message);
            }
        }

        // ── 功能一：跳过开场 ──
        static void SkipIntro(object movie)
        {
            if (movie == null || IntroSkipped) return;
            bool playing = GetBool(movie, fBStart) || GetBool(movie, fBLogo) || GetBool(movie, fBBoycott);
            if (!playing && !AnyTexturePlaying(movie)) return;

            if (Config.Verbose)
                Log.Line("intro: skip opening movie (bStart=" + GetBool(movie, fBStart) +
                         " bLogo=" + GetBool(movie, fBLogo) + " bBoycott=" + GetBool(movie, fBBoycott) + ")");
            SetInt(movie, fIWatch, 1);
            StopTex(movie, fMovieTex);
            StopTex(movie, fLogoTex);
            SetBool(movie, fBStart, false);
            SetBool(movie, fBLogo, false);
            SetBool(movie, fBBoycott, false);
            // StartMovieEnd(): 停片/停音频 + 播放主菜单 BGM + 记录 PlayerPrefs("Movie")=1
            try { if (mStartMovieEnd != null) mStartMovieEnd.Invoke(movie, null); } catch { }
            Deactivate(movie, fMovieImg);
            Deactivate(movie, fLogoImg);
            Deactivate(movie, fStartImg);
            // 显示主菜单
            object start = Util.GetLayer(tStart);
            if (start != null) { try { if (mStartShow != null) mStartShow.Invoke(start, null); } catch { } }
            // 隐藏电影层
            try { if (mHideMovie != null) mHideMovie.Invoke(movie, null); } catch { }
            try { if (movie is Component && ((Component)movie).gameObject != null) ((Component)movie).gameObject.SetActive(false); } catch { }
            IntroSkipped = true;
            Log.Line("intro: skipped -> main menu");
        }

        // ── 功能二：快速开局驱动 ──
        static void DriveQuickStart()
        {
            string scene = SceneName();
            if (scene != lastScene)
            {
                if (Config.Verbose) Log.Line("scene: " + lastScene + " -> " + scene);
                lastScene = scene;
            }

            // 回到主菜单时彻底复位；Loading 仅在已完成后复位，保留 M0026 -> Loading -> M0005 期间的 Stage=1
            if (scene == "GameMain")
            {
                if (Stage != 0) ResetDrive();
                return;
            }
            if (scene == "Loading")
            {
                if (Stage == 2) ResetDrive();
                return;
            }

            if (Stage == 0)
            {
                if (scene == OpeningScene)
                {
                    Stage = 1;
                    battleEnded = false;
                    battleSeenAt = -1f;
                    jumpSeenAt = -1f;
                    stuckLogged = false;
                    skipLogged = false;
                    Log.Line("quickstart: opening detected (" + scene + ") - driving");
                }
                return;
            }
            if (Stage != 1) return;
            if (scene != OpeningScene && scene != DukangScene) return;

            // 终点优先：仇霸战胜利事件 10500004 已写入事件表 → 立即停手（保留战后史刚对话）
            if (EventHas(EmbaVictoryMovie))
            {
                if (!StaticBool(fGBattle, false)) ClearBattleTalk();
                Stage = 2;
                Log.Line("quickstart: 仇霸 tutorial battle passed (event " + EmbaVictoryMovie + ") -> done");
                return;
            }

            bool inBattle = StaticBool(fGBattle, false);
            if (!inBattle)
            {
                TrySkipMovie();
                AutoAdvanceMovieTalk();
            }

            // 自动判胜仇霸战
            TryAutoWin();
        }

        static void ResetDrive()
        {
            Stage = 0;
            battleEnded = false;
            battleSeenAt = -1f;
            jumpSeenAt = -1f;
            stuckLogged = false;
            skipLogged = false;
        }

        static void TryAutoWin()
        {
            if (!StaticBool(fGBattle, false)) return;   // 防止残留 iLastBattleID 在非战斗帧误触发
            object battle = BattleInstance();
            if (battle == null) return;
            int bid = 0;
            try { if (fLastBattleId != null) bid = (int)fLastBattleId.GetValue(battle); } catch { }
            if (bid != EmbaBattleA && bid != EmbaBattleB) return;
            if (battleEnded) return;
            if (battleSeenAt < 0f)
            {
                battleSeenAt = Time.realtimeSinceStartup;
                if (Config.Verbose) Log.Line("quickstart: 仇霸 battle started id=" + bid + " - auto-win scheduled");
                return;
            }
            if (Time.realtimeSinceStartup - battleSeenAt < 0.6f) return;   // 等战场构建完成
            try
            {
                mEndBattle.Invoke(battle, new object[] { 0 });
                ClearBattleTalk();
                battleEnded = true;
                Log.Line("quickstart: EndBattle(0) -> judge player win + cleared m_bBattleTalk (battle " + bid + ")");
            }
            catch (Exception e)
            {
                Log.Line("quickstart: EndBattle failed: " + e.GetType().Name + " " + e.Message);
                battleEnded = true;   // 避免死循环重试
            }
        }

        // ── 手动（REPL 调试） ──
        public static void Fire()
        {
            Resolve();
            Stage = 1;
            battleEnded = false;
            battleSeenAt = -1f;
            jumpSeenAt = -1f;
            stuckLogged = false;
            skipLogged = false;
            Log.Line("quickstart: manual fire");
        }

        public static void ResetState()
        {
            ResetDrive();
            IntroSkipped = false;
            Log.Line("quickstart: manual reset");
        }

        static void ClearBattleTalk()
        {
            if (fGBattleTalk == null) return;
            try { fGBattleTalk.SetValue(null, false); } catch { }
        }

        // ── 诊断 ──
        public static string Status()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("QuickStart status " + DateTime.Now.ToString("HH:mm:ss"));
            sb.AppendLine("resolve=" + (resolved ? "OK" : "FAIL") + "  " + resolveNote);
            sb.AppendLine("config: intro=" + Config.Intro + " quickstart=" + Config.QuickStart + " verbose=" + Config.Verbose);
            sb.AppendLine("stage=" + StageName + " introSkipped=" + IntroSkipped +
                          " battleEnded=" + battleEnded + " scene=" + SceneName());
            int bid = -1;
            object b = BattleInstance();
            if (b != null && fLastBattleId != null) { try { bid = (int)fLastBattleId.GetValue(b); } catch { } }
            sb.AppendLine("lastBattleId=" + bid + " embaVictoryEvent=" + EmbaVictoryMovie + " present=" + EventHas(EmbaVictoryMovie) +
                          " battleTalk=" + StaticBool(fGBattleTalk, false));
            return sb.ToString();
        }

        public static string SelfTest()
        {
            StringBuilder sb = new StringBuilder();
            int pass = 0, warn = 0, fail = 0;
            sb.AppendLine("qs selftest " + DateTime.Now.ToString("HH:mm:ss"));
            Check(sb, ref pass, ref warn, ref fail, "Resolve()", Resolve(), resolveNote);
            Check(sb, ref pass, ref warn, ref fail, "UIMovie.StartMovieEnd", mStartMovieEnd != null, "开场跳过钩子");
            Check(sb, ref pass, ref warn, ref fail, "UIMovie.Hide", mHideMovie != null, "隐藏电影层");
            Check(sb, ref pass, ref warn, ref fail, "MovieEventMap.TextOutOnClick", mTextOutClick != null, "对话快进");
            Check(sb, ref pass, ref warn, ref fail, "UITalk.m_bMovie", fTalkMovie != null, "对话判定");
            Check(sb, ref pass, ref warn, ref fail, "BattleControl.EndBattle", mEndBattle != null, "自动判胜");
            Check(sb, ref pass, ref warn, ref fail, "PlayerStatus.m_EventList", fEventList != null, "终点检测");
            Check(sb, ref pass, ref warn, ref fail, "UIStart.Show", mStartShow != null, "主菜单显示");
            sb.AppendLine("summary: " + pass + " pass, " + warn + " warn, " + fail + " fail");
            return sb.ToString();
        }

        static void Check(StringBuilder sb, ref int pass, ref int warn, ref int fail, string name, bool ok, string detail)
        {
            if (ok) { pass++; sb.AppendLine("[PASS] " + name + "  (" + detail + ")"); }
            else { fail++; sb.AppendLine("[FAIL] " + name + "  (" + detail + ")"); }
        }

        // ── 小工具 ──
        static string SceneName()
        {
            try { return Application.loadedLevelName; } catch { return ""; }
        }

        static object BattleInstance()
        {
            if (fBattleInstance != null)
            {
                try { object b = fBattleInstance.GetValue(null); if (b != null) return b; } catch { }
            }
            return Util.GetLayer(tBattle);
        }

        static bool TalkMovie()
        {
            object talk = Util.GetLayer(tTalk);
            if (talk == null) return false;
            return GetBool(talk, fTalkMovie);
        }

        static object ActiveMovieMap()
        {
            if (tMovieMap == null) return null;
            try
            {
                UnityEngine.Object[] all = UnityEngine.Object.FindObjectsOfType(tMovieMap);
                if (all != null && all.Length > 0)
                {
                    for (int i = 0; i < all.Length; i++)
                    {
                        if (all[i] != null && GetBool(all[i], fBMoviePlaying)) return all[i];
                    }
                    string sc = SceneName();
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
            return Util.GetLayer(tMovieMap);
        }

        static void ClickTextOut()
        {
            object map = ActiveMovieMap();
            if (map == null) return;
            try { if (mTextOutClick != null) mTextOutClick.Invoke(map, new object[] { null }); } catch { }
        }

        static bool BusyMovie()
        {
            object map = ActiveMovieMap();
            if (map == null || fBMoviePlaying == null) return false;
            try { return Convert.ToBoolean(fBMoviePlaying.GetValue(map)); } catch { return false; }
        }

        static int TalkNextId()
        {
            if (fTalkNextId == null) return -1;
            try { return Convert.ToInt32(fTalkNextId.GetValue(null)); } catch { return -1; }
        }

        static int ListCount(object obj, FieldInfo f)
        {
            if (obj == null || f == null) return -1;
            try
            {
                ICollection c = f.GetValue(obj) as ICollection;
                return c != null ? c.Count : -1;
            }
            catch { return -1; }
        }

        // 跳过当前电影段落：镜像游戏 F2 跳过（bJump + StartCoroutine(JumpMovieFadeOut)）。
        // 直接调协程绕过 Update 里的 F2 输入门控。
        static void TrySkipMovie()
        {
            object map = ActiveMovieMap();
            if (map == null) return;
            if (mJumpFadeOut == null) return;
            if (!GetBool(map, fBMoviePlaying)) return;
            if (StaticBool(fGBattle, false)) return;     // 战斗中不跳（会把电影状态卡住）
            if (Camera.main == null) return;             // 场景切换期 JumpMovieFadeOut 会 NRE
            if (WaitingChoice(map)) return;              // 存在问题/分支选项时不跳
            // bJump 是游戏"跳过中"门闩：淡入(JumpMovieFadeIn)收尾时自动清。
            if (GetBool(map, fBJump))
            {
                if (jumpSeenAt < 0f) jumpSeenAt = Time.realtimeSinceStartup;
                else if (!stuckLogged && Time.realtimeSinceStartup - jumpSeenAt > 4f)
                {
                    stuckLogged = true;
                    Log.Line("skip: bJump held " + (Time.realtimeSinceStartup - jumpSeenAt).ToString("0.0") +
                             "s m_bMovie=" + TalkMovie() + " iTalkNextID=" + TalkNextId() +
                             " bStartJump=" + GetBool(map, fBStartJump) +
                             " nextClip=" + ListCount(map, fNextClipList) +
                             " delayClip=" + ListCount(map, fDelayClipList) +
                             " playingNode=" + ListCount(map, fPlayingNodeList));
                }
                return;
            }
            jumpSeenAt = -1f;
            stuckLogged = false;
            if (!skipLogged)
            {
                skipLogged = true;
                Log.Line("skip gate: m_bMovie=" + StaticBool(fGMovie, false) +
                         " m_bBattle=" + StaticBool(fGBattle, false) +
                         " m_bCanJumpMovie=" + StaticBool(fGCanJump, true) +
                         " bMoviePlaying=true bJump=false");
            }
            SetBool(map, fBJump, true);
            try
            {
                IEnumerator it = (IEnumerator)mJumpFadeOut.Invoke(map, null);
                if (it != null) ((MonoBehaviour)map).StartCoroutine(it);
                if (Config.Verbose) Log.Line("quickstart: skip movie (JumpMovieFadeOut)");
            }
            catch (Exception e) { Log.Line("quickstart: skip failed: " + e.GetType().Name + " " + e.Message); }
        }

        // 仅在电影对话真激活时调 TextOutOnClick 安全推进（兜底 iTalkNextID<=0 等情况）；
        // 绝不在 !TalkMovie() 时调 UITalk.ClickBackOnClick，防止误触普通地图对话链路。
        static void AutoAdvanceMovieTalk()
        {
            if (Time.realtimeSinceStartup < nextAdvance) return;
            nextAdvance = Time.realtimeSinceStartup + 0.25f;
            if (StaticBool(fGBattle, false)) return;
            if (!BusyMovie()) return;
            object map = ActiveMovieMap();
            if (map == null || WaitingChoice(map)) return;
            if (TalkMovie()) ClickTextOut();
        }

        static bool WaitingChoice(object map)
        {
            object talk = Util.GetLayer(tTalk);
            if (talk != null && GetBool(talk, fTalkSelect)) return true;
            if (map != null)
            {
                if (fQuestionNextId != null)
                {
                    try { if (Convert.ToInt32(fQuestionNextId.GetValue(map)) > 0) return true; } catch { }
                }
                if (fTalkOptionMen != null)
                {
                    try { if (fTalkOptionMen.GetValue(map) != null) return true; } catch { }
                }
            }
            return false;
        }

        static bool StaticBool(FieldInfo f, bool fallback)
        {
            if (f == null) return fallback;
            try { return Convert.ToBoolean(f.GetValue(null)); } catch { return fallback; }
        }

        static bool EventHas(int id)
        {
            if (fEventList == null) return false;
            object ps = Util.GetSingleton(tStatus);
            if (ps == null) return false;
            IList list;
            try { list = fEventList.GetValue(ps) as IList; } catch { return false; }
            if (list == null) return false;
            foreach (object o in list)
            {
                try { if (Convert.ToInt32(o) == id) return true; } catch { }
            }
            return false;
        }

        static bool GetBool(object o, FieldInfo f)
        {
            if (f == null || o == null) return false;
            try { return Convert.ToBoolean(f.GetValue(o)); } catch { return false; }
        }

        static void SetBool(object o, FieldInfo f, bool v)
        {
            if (f == null || o == null) return;
            try { f.SetValue(o, v); } catch { }
        }

        static void SetInt(object o, FieldInfo f, int v)
        {
            if (f == null || o == null) return;
            try { f.SetValue(o, v); } catch { }
        }

        static void Deactivate(object layer, FieldInfo f)
        {
            if (f == null || layer == null) return;
            try
            {
                object control = f.GetValue(layer);
                GameObject go = Util.ControlGo(control);
                if (go != null) go.SetActive(false);
            }
            catch { }
        }

        static void StopTex(object movie, FieldInfo f)
        {
            if (f == null || movie == null) return;
            try
            {
                object tex = f.GetValue(movie);
                if (tex == null) return;
                MethodInfo stop = tex.GetType().GetMethod("Stop", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                if (stop != null) stop.Invoke(tex, null);
            }
            catch { }
        }

        static bool AnyTexturePlaying(object movie)
        {
            if (movie == null) return false;
            foreach (FieldInfo f in new FieldInfo[] { fMovieTex, fLogoTex })
            {
                if (f == null) continue;
                try
                {
                    object tex = f.GetValue(movie);
                    if (tex == null) continue;
                    PropertyInfo p = tex.GetType().GetProperty("isPlaying");
                    if (p != null && Convert.ToBoolean(p.GetValue(tex, null))) return true;
                }
                catch { }
            }
            return false;
        }
    }
}
