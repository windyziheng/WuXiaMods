// Engine.cs - QuickSave 核心：无头快速存档/读档 + 门控 + 读档状态机 + 落盘校验。
//
// 调用契约（Phase 0 活体往返实证，见 analysis\phase0-findings.txt）：
//   存档 = UISaveLoad.m_iIndex = 槽位-1 → SaveData()
//          （SteamRemoteStorage.FileWrite 双文件：SaveTitle.SaveTitle + Save{N}.Save，无确认弹窗）
//   读档 = UISaveLoad.m_iIndex = 槽位-1 → LoadData()
//          （内建 FileExists 空槽守卫 → 还原状态 → Game.LoadScene；不激活任何表单）
// 门控沿用原版 Esc 菜单旗标集（GameGlobal 静态 bool）：电影/战斗/对话/小游戏/回合切换/结局/
// 模态表单（含 F9 面板）拒绝；存档另拒标题界面；读档标题界面由 titleload 开关决定。
// 加载完成信号 = Game.IsLoading()（SceneName 非空）；LoadScene 期间 m_bCFormOpen=true，
// ToLoadScene 完成分支清零（IL 实证），门控不会卡死。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using WuxiaMod;

namespace QuickSave
{
    public static class Engine
    {
        // ── 反射契约缓存 ──
        static Type tUISaveLoad, tGameGlobal, tPlayerStatus, tGame;
        static FieldInfo fIndex;
        static MethodInfo mSaveData, mLoadData, mBtnClose, mIsLoading;
        static readonly Dictionary<string, FieldInfo> flags = new Dictionary<string, FieldInfo>();
        static FieldInfo fPSInstance, fPSLoad;
        static bool resolved;

        static readonly string[] FlagNames =
            { "m_bUIStart", "m_bMovie", "m_bPlayerTalk", "m_bChangeDevelopRound",
              "m_bPlayingSmallGame", "m_bBattle", "m_bCFormOpen", "m_bUIEnd", "m_bUIDevelop" };

        // ── 读档状态机 ──
        enum LoadState { Idle, Loading, Settling }
        static LoadState loadState = LoadState.Idle;
        static float loadT0, settleT0;
        static bool sawLoading;
        const float LoadTimeout = 30f;   // 读档超时守卫
        const float SettleTime = 0.6f;   // 加载完成后的稳定帧
        const float NoStartGrace = 3f;   // LoadData 后迟迟未进入加载的判失败宽限

        // ── 冷却与拒绝提示节流 ──
        static float lastAction = -100f;
        const float Cooldown = 1.5f;
        static float lastDenyToast = -100f;
        const float DenyToastGap = 2f;

        // ── Steam 存档目录解析 ──
        static string remoteDir;
        static float nextRemoteRetry;
        static bool remoteWarned;

        // ================================================================ tick

        public static void Tick(bool enabled)
        {
            // 读档状态机不受门控影响：停用 Mod 也要把已发起的读档收尾干净
            try { TickLoadState(); }
            catch (Exception e) { Errors.Record("qsl-loadstate", e); loadState = LoadState.Idle; }

            if (!enabled) return;
            if (Config.KeyConflict) return;   // 冲突键位：两键失效（Load 时已警告）

            try
            {
                if (Config.SaveKey != KeyCode.None && Input.GetKeyDown(Config.SaveKey)) TrySave();
                if (Config.LoadKey != KeyCode.None && Input.GetKeyDown(Config.LoadKey)) TryLoad();
            }
            catch (Exception e) { Errors.Record("qsl-keys", e); Log.Line("keys " + e.GetType().Name + ": " + e.Message); }
        }

        // ================================================================ save

        public static string TrySave()
        {
            if (loadState != LoadState.Idle) return Deny("读档进行中");
            if (Time.realtimeSinceStartup - lastAction < Cooldown) return null;

            string reason = Gate(false);
            if (reason != null) return Deny(reason);

            object layer = Util.GetLayer(tUISaveLoad);
            if (layer == null) return Deny("存档界面未就绪");

            DateTime t0 = DateTime.Now;
            int oldIndex = 0;
            try { oldIndex = (int)fIndex.GetValue(layer); } catch { }
            try
            {
                fIndex.SetValue(layer, Config.Slot - 1);
                mSaveData.Invoke(layer, null);
            }
            catch (Exception e)
            {
                try { fIndex.SetValue(layer, oldIndex); } catch { }
                Errors.Record("qsl-save", e);
                Log.Line("save FAILED: " + e.GetType().Name + " " + e.Message);
                Toast.Show("存档异常：" + e.GetType().Name, Toast.Kind.Fail);
                return "save exception: " + e.Message;
            }
            try { fIndex.SetValue(layer, oldIndex); } catch { }
            lastAction = Time.realtimeSinceStartup;

            string verify = VerifySave(t0);
            if (verify == "ok")
            {
                Toast.Show("已存档 槽位" + Config.Slot, Toast.Kind.Ok);
                if (Config.Verbose) Log.Line("save ok: slot=" + Config.Slot + " (Save" + (Config.Slot - 1) + ".Save 落盘已校验)");
                return "save ok slot=" + Config.Slot;
            }
            if (verify == "unknown")
            {
                Toast.Show("已存档 槽位" + Config.Slot + "（未校验）", Toast.Kind.Ok);
                Log.Line("save done slot=" + Config.Slot + " WARN: 存档目录未解析，落盘未校验");
                return "save done (unverified) slot=" + Config.Slot;
            }
            Toast.Show("存档可能失败（未检测到落盘）", Toast.Kind.Fail);
            Log.Line("save WARN: slot=" + Config.Slot + " 调用成功但未检测到落盘更新");
            return "save unverified-write slot=" + Config.Slot;
        }

        // 落盘校验：Save{N}.Save 与 SaveTitle.SaveTitle 的 mtime 均须不早于触发时刻（2s 容差）。
        static string VerifySave(DateTime t0)
        {
            string dir = ResolveRemote();
            if (dir == null) return "unknown";
            try
            {
                DateTime limit = t0.AddSeconds(-2);
                FileInfo f1 = new FileInfo(Path.Combine(dir, "Save" + (Config.Slot - 1) + ".Save"));
                FileInfo f2 = new FileInfo(Path.Combine(dir, "SaveTitle.SaveTitle"));
                if (f1.Exists && f1.Length > 0 && f1.LastWriteTime >= limit &&
                    f2.Exists && f2.LastWriteTime >= limit)
                    return "ok";
                return "fail";
            }
            catch (Exception e) { Log.Line("verify WARN: " + e.Message); return "unknown"; }
        }

        // ================================================================ load

        public static string TryLoad()
        {
            if (loadState != LoadState.Idle) return Deny("读档进行中");
            if (Time.realtimeSinceStartup - lastAction < Cooldown) return null;

            string reason = Gate(true);
            if (reason != null) return Deny(reason);

            string dir = ResolveRemote();
            if (dir == null)
            {
                // 失败安全：目录未解析时不读档（无法预检空槽，也无法给出可靠反馈）
                if (!remoteWarned) { remoteWarned = true; Log.Line("load BLOCKED: 存档目录解析失败"); }
                Toast.Show("存档路径解析失败，快速读档暂不可用", Toast.Kind.Fail);
                return "load blocked: remote dir unresolved";
            }
            string file = Path.Combine(dir, "Save" + (Config.Slot - 1) + ".Save");
            if (!File.Exists(file))
            {
                Toast.Show("快速存档为空（槽位" + Config.Slot + "）", Toast.Kind.Info);
                if (Config.Verbose) Log.Line("load skip: slot=" + Config.Slot + " 文件不存在");
                return "load skip: empty slot";
            }

            object layer = Util.GetLayer(tUISaveLoad);
            if (layer == null) return Deny("存档界面未就绪");

            int oldIndex = 0;
            try { oldIndex = (int)fIndex.GetValue(layer); } catch { }
            try
            {
                fIndex.SetValue(layer, Config.Slot - 1);
                mLoadData.Invoke(layer, null);
            }
            catch (Exception e)
            {
                try { fIndex.SetValue(layer, oldIndex); } catch { }
                Errors.Record("qsl-load", e);
                Log.Line("load FAILED: " + e.GetType().Name + " " + e.Message);
                Toast.Show("读档异常：" + e.GetType().Name, Toast.Kind.Fail);
                return "load exception: " + e.Message;
            }
            try { fIndex.SetValue(layer, oldIndex); } catch { }

            loadState = LoadState.Loading;
            loadT0 = Time.realtimeSinceStartup;
            sawLoading = false;
            lastAction = loadT0;
            Toast.Show("读档中 槽位" + Config.Slot, Toast.Kind.Info);
            if (Config.Verbose) Log.Line("load start: slot=" + Config.Slot);
            return "load start slot=" + Config.Slot;
        }

        static void TickLoadState()
        {
            if (loadState == LoadState.Idle) return;
            float now = Time.realtimeSinceStartup;

            if (loadState == LoadState.Loading)
            {
                if (now - loadT0 > LoadTimeout)
                {
                    Errors.Record("qsl-load-timeout", new Exception("load timeout " + LoadTimeout + "s"));
                    Log.Line("load TIMEOUT: 强制收尾复位");
                    DefensiveClose();
                    loadState = LoadState.Idle;
                    Toast.Show("读档超时，已复位", Toast.Kind.Fail);
                    return;
                }
                bool loading = IsLoadingSafe();
                if (loading) { sawLoading = true; return; }
                if (sawLoading) { loadState = LoadState.Settling; settleT0 = now; return; }
                // 从未进入加载：宽限期内查 m_bLoad（LoadData 成功即置 true）；否则判失败
                if (now - loadT0 > NoStartGrace)
                {
                    if (IsLoadFlagSet()) { loadState = LoadState.Settling; settleT0 = now; }
                    else
                    {
                        loadState = LoadState.Idle;
                        Log.Line("load FAILED: 未进入加载（文件守卫或场景异常）");
                        Toast.Show("读档失败（未进入加载）", Toast.Kind.Fail);
                    }
                }
                return;
            }

            // Settling：稳定帧后防御性收尾（无头路径 Group 恒 inactive，正常不会触发）
            if (now - settleT0 >= SettleTime)
            {
                DefensiveClose();
                loadState = LoadState.Idle;
                Toast.Show("已读档 槽位" + Config.Slot, Toast.Kind.Ok);
                if (Config.Verbose) Log.Line("load ok: slot=" + Config.Slot);
            }
        }

        // 仅当可见面板 Group 激活时才调 BtnCloseOnClick（cFormSaveLoad 根节点恒 active，不能作判据）。
        static void DefensiveClose()
        {
            try
            {
                GameObject form = GameObject.Find("cFormSaveLoad");
                if (form == null) return;
                Transform grp = form.transform.Find("Group");
                if (grp == null || !grp.gameObject.activeSelf) return;
                object layer = Util.GetLayer(tUISaveLoad);
                if (layer != null && mBtnClose != null)
                {
                    mBtnClose.Invoke(layer, new object[] { null });
                    Log.Line("defensive close: 残留存档表单已关闭");
                }
            }
            catch (Exception e) { Errors.Record("qsl-close", e); }
        }

        // ================================================================ gate

        // 返回 null=放行；否则为拒绝原因。forLoad=true 时标题界面按 titleload 决定。
        static string Gate(bool forLoad)
        {
            if (!EnsureResolved()) return "反射契约未就绪";
            if (IsLoadingSafe()) return "加载中";
            if (Flag("m_bMovie")) return "电影中无法操作";
            if (Flag("m_bBattle")) return "战斗中无法操作";
            if (Flag("m_bPlayerTalk")) return "对话中无法操作";
            if (Flag("m_bPlayingSmallGame")) return "小游戏中无法操作";
            if (Flag("m_bChangeDevelopRound")) return "回合切换中无法操作";
            if (Flag("m_bUIEnd")) return "结局中无法操作";
            if (Flag("m_bCFormOpen")) return "请先关闭当前界面(Esc)";
            if (Flag("m_bUIStart"))
            {
                if (forLoad) return Config.TitleLoad ? null : "标题界面读档已禁用(titleload=0)";
                return "标题界面无法存档";
            }
            if (!forLoad && GetPSInstance() == null) return "未进入游戏";
            return null;
        }

        static string Deny(string reason)
        {
            float now = Time.realtimeSinceStartup;
            if (now - lastDenyToast >= DenyToastGap)
            {
                lastDenyToast = now;
                Toast.Show(reason, Toast.Kind.Info);
            }
            if (Config.Verbose) Log.Line("deny: " + reason);
            return "deny: " + reason;
        }

        static bool Flag(string name)
        {
            FieldInfo f;
            if (!flags.TryGetValue(name, out f) || f == null) return false;
            try { return (bool)f.GetValue(null); } catch { return false; }
        }

        static bool IsLoadingSafe()
        {
            try
            {
                if (mIsLoading == null) return false;
                object game = Util.GetSingleton(tGame);
                if (game == null) return false;
                return (bool)mIsLoading.Invoke(game, null);
            }
            catch { return false; }
        }

        static object GetPSInstance()
        {
            try { return fPSInstance != null ? fPSInstance.GetValue(null) : null; }
            catch { return null; }
        }

        static bool IsLoadFlagSet()
        {
            try
            {
                object ps = GetPSInstance();
                if (ps == null || fPSLoad == null) return false;
                return (bool)fPSLoad.GetValue(ps);
            }
            catch { return false; }
        }

        // ================================================================ reflection

        static bool EnsureResolved()
        {
            if (resolved) return true;
            try
            {
                tUISaveLoad = Util.Find("Heluo.Wulin.UI.UISaveLoad");
                tGameGlobal = Util.Find("GameGlobal");
                tPlayerStatus = Util.Find("PlayerStatus");
                tGame = Util.Find("Heluo.Wulin.Game");
                if (tUISaveLoad == null || tGameGlobal == null || tPlayerStatus == null || tGame == null)
                    return false;

                fIndex = Util.FindField(tUISaveLoad, "m_iIndex");
                mSaveData = tUISaveLoad.GetMethod("SaveData", Util.All);
                mLoadData = tUISaveLoad.GetMethod("LoadData", Util.All);
                mBtnClose = tUISaveLoad.GetMethod("BtnCloseOnClick", Util.All);
                mIsLoading = tGame.GetMethod("IsLoading", Util.All);
                fPSInstance = Util.FindField(tPlayerStatus, "m_Instance");
                fPSLoad = Util.FindField(tPlayerStatus, "m_bLoad");
                if (fIndex == null || mSaveData == null || mLoadData == null || mIsLoading == null || fPSInstance == null)
                    return false;

                flags.Clear();
                foreach (string n in FlagNames) flags[n] = Util.FindField(tGameGlobal, n);

                resolved = true;
                if (Config.Verbose) Log.Line("reflection contracts resolved");
                return true;
            }
            catch (Exception e) { Errors.Record("qsl-resolve", e); return false; }
        }

        // ================================================================ remote dir

        // Steam Auto-Cloud 目录：<SteamPath>\userdata\<accountid>\<appid>\remote
        // SteamPath=注册表；accountid=游戏自维护的 steam_autocloud.vdf；appid=Steamworks.SteamAPI.GetAppId()。
        // 回退：扫描 userdata 下含 SaveTitle.SaveTitle 的 remote 目录。失败 30s 后重试。
        static string ResolveRemote()
        {
            if (remoteDir != null) return remoteDir;
            float now = Time.realtimeSinceStartup;
            if (now < nextRemoteRetry) return null;
            nextRemoteRetry = now + 30f;
            try
            {
                string steamPath = Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
                if (string.IsNullOrEmpty(steamPath))
                {
                    if (!remoteWarned) { remoteWarned = true; Log.Line("remote WARN: 注册表无 SteamPath"); }
                    return null;
                }
                steamPath = steamPath.Replace('/', '\\').TrimEnd('\\');

                string accountId = null;
                try
                {
                    string gameRoot = Directory.GetParent(Mod.Root).Parent.FullName;
                    string vdf = Path.Combine(gameRoot, @"Config\SaveData\steam_autocloud.vdf");
                    if (File.Exists(vdf))
                    {
                        Match m = Regex.Match(File.ReadAllText(vdf), "\"accountid\"\\s+\"(\\d+)\"");
                        if (m.Success) accountId = m.Groups[1].Value;
                    }
                }
                catch { }

                string appId = null;
                try
                {
                    Type api = Util.Find("Steamworks.SteamAPI");
                    MethodInfo getApp = api != null ? api.GetMethod("GetAppId", BindingFlags.Public | BindingFlags.Static) : null;
                    if (getApp != null)
                    {
                        object v = getApp.Invoke(null, null);
                        if (v != null) appId = Convert.ToString(v, CultureInfo.InvariantCulture);
                    }
                }
                catch { }

                if (accountId != null && appId != null && appId != "0")
                {
                    string cand = Path.Combine(Path.Combine(Path.Combine(Path.Combine(steamPath, "userdata"), accountId), appId), "remote");
                    if (Directory.Exists(cand)) { remoteDir = cand; Log.Line("remote dir: " + cand); return remoteDir; }
                }

                // 回退扫描（appid 反射失败或目录不符时）
                string userdata = Path.Combine(steamPath, "userdata");
                if (Directory.Exists(userdata))
                {
                    foreach (string acc in Directory.GetDirectories(userdata))
                    {
                        if (accountId != null && Path.GetFileName(acc) != accountId) continue;
                        foreach (string app in Directory.GetDirectories(acc))
                        {
                            string cand = Path.Combine(app, "remote");
                            if (File.Exists(Path.Combine(cand, "SaveTitle.SaveTitle")))
                            { remoteDir = cand; Log.Line("remote dir (scan): " + cand); return remoteDir; }
                        }
                    }
                }
                if (!remoteWarned) { remoteWarned = true; Log.Line("remote WARN: 未找到存档目录"); }
                return null;
            }
            catch (Exception e)
            {
                if (!remoteWarned) { remoteWarned = true; Log.Line("remote WARN: " + e.Message); }
                return null;
            }
        }

        // ================================================================ status / selftest

        public static string Status()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("QuickSave 快速存档状态");
            sb.AppendLine("  键位: save=" + Config.KeyName(Config.SaveKey) + " load=" + Config.KeyName(Config.LoadKey) +
                          (Config.KeyConflict ? "  [冲突!两键失效]" : ""));
            sb.AppendLine("  槽位: " + Config.Slot + " (Save" + (Config.Slot - 1) + ".Save)  titleload=" + Config.TitleLoad +
                          " toast=" + Config.Toast + " log=" + Config.Verbose);
            sb.AppendLine("  状态机: " + loadState + (loadState != LoadState.Idle ? " t=" + (Time.realtimeSinceStartup - loadT0).ToString("F1") + "s" : ""));
            EnsureResolved();
            if (resolved)
            {
                sb.Append("  旗标:");
                foreach (string n in FlagNames) sb.Append(" " + n.Substring(3) + "=" + Flag(n));
                sb.AppendLine();
                sb.AppendLine("  IsLoading=" + IsLoadingSafe() + "  PSInstance=" + (GetPSInstance() != null));
            }
            else sb.AppendLine("  反射契约: 未就绪");
            string dir = ResolveRemote();
            sb.AppendLine("  存档目录: " + (dir ?? "未解析"));
            if (dir != null)
            {
                try
                {
                    FileInfo fi = new FileInfo(Path.Combine(dir, "Save" + (Config.Slot - 1) + ".Save"));
                    sb.AppendLine("  槽位文件: " + (fi.Exists ? fi.Length + "B @" + fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss") : "不存在（空槽）"));
                }
                catch { }
            }
            return sb.ToString();
        }

        public static string SelfTest()
        {
            StringBuilder sb = new StringBuilder();
            int pass = 0, warn = 0, fail = 0;
            Action<bool, string, string> chk = (ok, name, detail) =>
            {
                if (ok) { pass++; sb.AppendLine("PASS " + name + (detail != null ? " - " + detail : "")); }
                else { fail++; sb.AppendLine("FAIL " + name + (detail != null ? " - " + detail : "")); }
            };

            bool r = EnsureResolved();
            chk(r, "反射契约", r ? "UISaveLoad/GameGlobal/PlayerStatus/Game" : "类型或成员缺失");
            if (r)
            {
                chk(mBtnClose != null, "BtnCloseOnClick", null);
                chk(fPSLoad != null, "PlayerStatus.m_bLoad", null);
                int missing = 0;
                foreach (string n in FlagNames) if (flags[n] == null) missing++;
                chk(missing == 0, "GameGlobal 旗标", missing == 0 ? FlagNames.Length + " 个齐全" : missing + " 个缺失");
                object ps = GetPSInstance();
                if (ps != null)
                {
                    try
                    {
                        FieldInfo fl = Util.FindField(tPlayerStatus, "m_ManuallySaveTitleList");
                        System.Collections.ICollection list = fl != null ? fl.GetValue(ps) as System.Collections.ICollection : null;
                        chk(list != null && list.Count == Config.SlotMax, "手动槽列表=20", list != null ? "count=" + list.Count : "null");
                    }
                    catch (Exception e) { chk(false, "手动槽列表=20", e.Message); }
                }
                else { warn++; sb.AppendLine("WARN 手动槽列表=20 - 标题/未进入游戏，跳过"); }
            }

            bool keysOk = true;
            foreach (string k in Config.AllowedKeys)
            {
                KeyCode parsed;
                if (!Config.TryParseKey(k, out parsed)) { keysOk = false; break; }
            }
            chk(keysOk, "候选键解析", Config.AllowedKeys.Length + " 个");
            chk(!Config.KeyConflict, "键位无冲突", Config.KeyConflict ? "save==load==" + Config.KeyName(Config.SaveKey) : null);
            chk(Config.Slot >= Config.SlotMin && Config.Slot <= Config.SlotMax, "槽位范围", "slot=" + Config.Slot);
            chk(Config.SaveKey != KeyCode.None || Config.LoadKey != KeyCode.None, "至少一键启用", null);

            string dir = ResolveRemote();
            if (dir != null) chk(true, "存档目录解析", dir);
            else { warn++; sb.AppendLine("WARN 存档目录解析 - 未解析（读档守卫禁用，30s 重试）"); }

            sb.AppendLine("selftest: PASS=" + pass + " WARN=" + warn + " FAIL=" + fail);
            return sb.ToString();
        }
    }
}
