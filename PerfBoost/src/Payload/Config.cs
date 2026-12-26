// Config.cs - PerfBoost 配置解析、5 维正交自适应合成与跨 Mod 快捷键冲突检测。
//
// 所有选项同时兼容 F9 管理器中文枚举名与英文/REPL 别名：
//   preset: 智能适配(auto) / 纯无损(lossless) / 均衡流畅(balanced) / 极致帧率(max_fps) / 老机救星(low_spec) / 自定义(custom)
//   每项画质参数设为「跟随预设(auto)」时按预设/本机硬件自动决定；手动改动任意单项即覆盖该项，设「原版(vanilla)」则不干预该项。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using WuxiaMod;

namespace PerfBoost
{
    public sealed class EffectiveSettings
    {
        public bool LoadBoost;
        public bool FixDepthLeak;
        public bool CullFarLights;
        public int LightCullDist;
        public bool CullFarNpcs;
        public int NpcCullDist;
        public bool PhysicsGuard;
        public bool VasGuard;
        public string StorageMode;      // auto / ssd / hdd
        public string BalanceMode;      // auto / monitor / off

        public string WaterQuality;     // vanilla / high / medium / low / fastest
        public string ShadowMode;       // vanilla / 2_cascades / 1_cascade / off
        public int ShadowDistance;      // 0 = vanilla, else 25/35/45/60
        public string SsaoMode;         // vanilla / half_res / off
        public string BloomMode;        // vanilla / no_hdr / cheap / off
        public string AaMode;           // vanilla / on / off
        public int PixelLights;         // -1 = vanilla, else 0..4
        public int SkinWeights;         // 0 = vanilla, else 1/2/4
        public float LodBias;           // 0 = vanilla, else 0.7/1.0/2.0
        public int TextureLimit;        // -1 = vanilla, else 0/1/2
        public string HighlightMode;    // vanilla / fast / off
        public string TerrainLod;       // vanilla / balanced / fast
        public string CameraCull;       // vanilla / medium / aggressive
        public string VsyncMode;        // vanilla / off / on
        public int FpsCap;              // -1 = vanilla, 0 = uncapped, >0 = target FPS
    }

    public static class Config
    {
        public static bool Enabled = true;
        public static string Preset = "auto";
        public static bool LoadBoost = true;
        public static bool FixDepthLeak = true;
        public static bool CullFarLights = true;
        public static int LightCullDist = 42;
        public static bool CullFarNpcs = true;
        public static int NpcCullDist = 50;
        public static bool PhysicsGuard = true;
        public static bool VasGuard = true;
        public static string StorageMode = "auto";
        public static string RawBalanceMode = "auto";

        public static string RawWaterQuality = "auto";
        public static string RawShadowMode = "auto";
        public static string RawShadowDistance = "auto";
        public static string RawSsaoMode = "auto";
        public static string RawBloomMode = "auto";
        public static string RawAaMode = "auto";
        public static string RawPixelLights = "auto";
        public static string RawSkinWeights = "auto";
        public static string RawLodBias = "auto";
        public static string RawTextureQuality = "auto";
        public static string RawHighlightMode = "auto";
        public static string RawTerrainLod = "auto";
        public static string RawCameraCull = "auto";
        public static string RawVsyncMode = "auto";
        public static string RawFpsCap = "auto";

        public static bool ShowHud = false;
        public static bool Verbose = true;

        public static EffectiveSettings Effective = new EffectiveSettings();

        public static string FilePath { get { return Path.Combine(Mod.Root, "config.txt"); } }

        public static void Load()
        {
            Dictionary<string, string> kv = File.Exists(FilePath)
                ? ConfigFile.Read(FilePath)
                : new Dictionary<string, string>();
            Enabled = BoolVal(kv, "enabled", true);
            Preset = NormPreset(StrVal(kv, "preset", "auto"));

            LoadBoost = BoolVal(kv, "load_boost", true);
            FixDepthLeak = BoolVal(kv, "fix_depth_leak", true);
            CullFarLights = BoolVal(kv, "cull_far_lights", true);
            LightCullDist = ClampInt(IntVal(kv, "light_cull_dist", 42), 20, 80);
            CullFarNpcs = BoolVal(kv, "cull_far_npcs", true);
            NpcCullDist = ClampInt(IntVal(kv, "npc_cull_dist", 50), 25, 100);
            PhysicsGuard = BoolVal(kv, "physics_guard", true);
            VasGuard = BoolVal(kv, "vas_guard", true);
            StorageMode = NormStorage(StrVal(kv, "storage_mode", "auto"));
            RawBalanceMode = NormBalanceMode(StrVal(kv, "balance_mode", "auto"));

            RawWaterQuality = NormWater(StrVal(kv, "water_quality", "auto"));
            RawShadowMode = NormShadowMode(StrVal(kv, "shadow_mode", "auto"));
            RawShadowDistance = NormShadowDist(StrVal(kv, "shadow_distance", "auto"));
            RawSsaoMode = NormSsao(StrVal(kv, "ssao_mode", "auto"));
            RawBloomMode = NormBloom(StrVal(kv, "bloom_mode", "auto"));
            RawAaMode = NormAa(StrVal(kv, "aa_mode", "auto"));
            RawPixelLights = NormPixelLights(StrVal(kv, "pixel_lights", "auto"));
            RawSkinWeights = NormSkinWeights(StrVal(kv, "skin_weights", "auto"));
            RawLodBias = NormLodBias(StrVal(kv, "lod_bias", "auto"));
            RawTextureQuality = NormTexture(StrVal(kv, "texture_quality", "auto"));
            RawHighlightMode = NormHighlight(StrVal(kv, "highlight_mode", "auto"));
            RawTerrainLod = NormTerrain(StrVal(kv, "terrain_lod", "auto"));
            RawCameraCull = NormCameraCull(StrVal(kv, "camera_cull", "auto"));
            RawVsyncMode = NormVsync(StrVal(kv, "vsync_mode", "auto"));
            RawFpsCap = NormFpsCap(StrVal(kv, "fps_cap", "auto"));

            ShowHud = BoolVal(kv, "show_hud", false);
            Verbose = BoolVal(kv, "log", true);

            RecomputeEffective();
        }

        // 将当前 5 维硬件画像 + preset + 单项覆写合成为最终生效参数
        public static void RecomputeEffective()
        {
            if (!HardwareProfile.Detected) HardwareProfile.Detect();
            else HardwareProfile.RefreshPixels();

            EffectiveSettings e = new EffectiveSettings();
            e.LoadBoost = LoadBoost;
            e.FixDepthLeak = FixDepthLeak;
            e.CullFarLights = CullFarLights;
            e.LightCullDist = LightCullDist;
            e.CullFarNpcs = CullFarNpcs;
            e.NpcCullDist = NpcCullDist;
            e.PhysicsGuard = PhysicsGuard;
            e.VasGuard = VasGuard;
            e.StorageMode = StorageMode;
            e.BalanceMode = (Preset == "lossless") ? (RawBalanceMode == "auto" ? "monitor" : RawBalanceMode) : RawBalanceMode;

            // 先生成预设基线
            string water = "vanilla", shadow = "vanilla", ssao = "vanilla", bloom = "vanilla";
            string aa = "vanilla", hl = "vanilla", terrain = "vanilla", camCull = "vanilla", vsync = "vanilla";
            int shadowDist = 0, pixLights = -1, skinW = 0, texLim = -1, fpsCap = -1;
            float lod = 0f;

            if (Preset == "auto")
            {
                // 1) CPU 维度（所有设备在 Unity 4.6 DX9 杭州均存在主线程 DrawCall / Forward DepthNormals 双遍提交瓶颈）
                water = "fastest";
                lod = HardwareProfile.Cpu == CpuTier.Low ? 0.85f : 1.0f;
                if (HardwareProfile.Cpu == CpuTier.Low)
                {
                    shadow = "1_cascade";
                    shadowDist = 25;
                    skinW = 1;
                    pixLights = 1;
                    terrain = "fast";
                    camCull = "aggressive";
                }
                else
                {
                    shadow = "1_cascade";
                    shadowDist = 30;
                    skinW = 2;
                    pixLights = 2;
                    terrain = "balanced";
                    camCull = "medium";
                }

                // 2) GPU / 分辨率填充率维度（正交：独显保留 FXAA+去HDR Bloom；核显降全特效并控温）
                if (HardwareProfile.Gpu == GpuTier.LowIgpu)
                {
                    ssao = "off";
                    bloom = "cheap";
                    aa = "off";
                    hl = "fast";
                    fpsCap = 60;          // 核显轻薄本控温防过热降频
                    vsync = "off";
                }
                else if (HardwareProfile.Pixels == PixelTier.HiDpi)
                {
                    // 2K / 3440x1440 / 4K：关 Forward DepthNormals 双遍提交 SSAO + 去 HDR Bloom + 仅 FXAA + 闲置零渲染描边
                    ssao = "off";
                    bloom = "no_hdr";
                    aa = "fxaa_only";
                    hl = "fast";
                    vsync = "off";
                    fpsCap = HardwareProfile.RefreshRate > 60 ? Math.Min(HardwareProfile.RefreshRate, 144) : 60;
                }
                else
                {
                    // 1080P/标清 + 中高端独显：保留 FXAA、非 HDR 辉光与动态按需交互描边，彻底消灭 SSAO DepthNormals 双遍几何提交与 MSAA 冗余
                    ssao = "off";
                    bloom = "no_hdr";
                    aa = "fxaa_only";
                    hl = "fast";
                    vsync = "off";
                }

                // 3) 内存 / 32 位 VAS 维度
                if (HardwareProfile.Mem == MemTier.Tight)
                {
                    texLim = 1;          // 半分辨率贴图省 ~75% 贴图内存与 32 位 VAS
                    bloom = "off";
                }
                else if (HardwareProfile.Gpu == GpuTier.LowIgpu && HardwareProfile.Mem == MemTier.Normal)
                {
                    texLim = 1;
                }
            }
            else if (Preset == "lossless")
            {
                // 纯无损：仅启用无损层（读条加速、深度泄漏修复、远距灯/NPC/室内房间裁剪、物理防雪崩、VAS守卫与闲置零开销描边）
                hl = "fast";
                camCull = "medium";
            }
            else if (Preset == "balanced")
            {
                water = "fastest";
                shadow = "1_cascade";
                shadowDist = 32;
                ssao = "half_res";
                bloom = "no_hdr";
                aa = "fxaa_only";
                pixelLightsDefault(ref pixLights, 2);
                skinW = 2;
                lod = 1.0f;
                hl = "fast";
                terrain = "balanced";
                camCull = "medium";
                vsync = "off";
            }
            else if (Preset == "max_fps")
            {
                water = "fastest";
                shadow = "off";
                shadowDist = 25;
                ssao = "off";
                bloom = "off";
                aa = "off";
                pixLights = 1;
                skinW = 1;
                lod = 1.0f;
                hl = "fast";
                terrain = "fast";
                camCull = "aggressive";
                vsync = "off";
                fpsCap = 0;
            }
            else if (Preset == "low_spec")
            {
                water = "fastest";
                shadow = "off";
                shadowDist = 25;
                ssao = "off";
                bloom = "off";
                aa = "off";
                pixLights = 0;
                skinW = 1;
                lod = 0.7f;
                texLim = 1;
                hl = "off";
                terrain = "fast";
                camCull = "aggressive";
                vsync = "off";
                fpsCap = 60;
            }
            // Preset == "custom"：全部保持 vanilla，等待下方单项覆盖

            // 应用用户的单项手动覆盖（!= "auto" 时生效）
            e.WaterQuality = RawWaterQuality != "auto" ? RawWaterQuality : water;
            e.ShadowMode = RawShadowMode != "auto" ? RawShadowMode : shadow;
            e.ShadowDistance = RawShadowDistance != "auto" ? ParseIntOr(RawShadowDistance, 0) : shadowDist;
            e.SsaoMode = RawSsaoMode != "auto" ? RawSsaoMode : ssao;
            e.BloomMode = RawBloomMode != "auto" ? RawBloomMode : bloom;
            e.AaMode = RawAaMode != "auto" ? RawAaMode : aa;
            e.PixelLights = RawPixelLights != "auto" ? (RawPixelLights == "vanilla" ? -1 : ParseIntOr(RawPixelLights, -1)) : pixLights;
            e.SkinWeights = RawSkinWeights != "auto" ? (RawSkinWeights == "vanilla" ? 0 : ParseIntOr(RawSkinWeights, 0)) : skinW;
            e.LodBias = RawLodBias != "auto" ? (RawLodBias == "vanilla" ? 0f : ParseFloatOr(RawLodBias, 0f)) : lod;
            e.TextureLimit = RawTextureQuality != "auto" ? ParseTexLimit(RawTextureQuality) : texLim;
            e.HighlightMode = RawHighlightMode != "auto" ? RawHighlightMode : hl;
            e.TerrainLod = RawTerrainLod != "auto" ? RawTerrainLod : terrain;
            e.CameraCull = RawCameraCull != "auto" ? RawCameraCull : camCull;
            e.VsyncMode = RawVsyncMode != "auto" ? RawVsyncMode : vsync;
            e.FpsCap = RawFpsCap != "auto" ? (RawFpsCap == "vanilla" ? -1 : ParseIntOr(RawFpsCap, -1)) : fpsCap;

            Effective = e;
        }

        static void pixelLightsDefault(ref int p, int val) { p = val; }

        public static void SetAndSave(string key, string value)
        {
            Dictionary<string, string> upd = new Dictionary<string, string>();
            upd[key] = value;
            ConfigFile.Update(FilePath, upd);
            Load();
        }

        // 检测与其他已装 Mod（ModManager / QuickSave / QuickBattle）及原版保留键的冲突
        public static string PresetDisplayName(string p)
        {
            switch (p)
            {
                case "auto": return "智能适配";
                case "lossless": return "纯无损";
                case "balanced": return "均衡流畅";
                case "max_fps": return "极致帧率";
                case "low_spec": return "老机救星";
                case "custom": return "自定义";
                default: return p;
            }
        }

        public static string Summary()
        {
            EffectiveSettings e = Effective;
            return "preset=" + PresetDisplayName(Preset) +
                   " load=" + (e.LoadBoost ? "1" : "0") +
                   " depthFix=" + (e.FixDepthLeak ? "1" : "0") +
                   " water=" + e.WaterQuality +
                   " shadow=" + e.ShadowMode + (e.ShadowDistance > 0 ? "/" + e.ShadowDistance + "m" : "") +
                   " ssao=" + e.SsaoMode +
                   " bloom=" + e.BloomMode +
                   " aa=" + e.AaMode +
                   " skin=" + (e.SkinWeights > 0 ? e.SkinWeights + "B" : "van") +
                   " lightCull=" + (e.CullFarLights ? e.LightCullDist + "m" : "off") +
                   " npcCull=" + (e.CullFarNpcs ? e.NpcCullDist + "m" : "off") +
                   " bal=" + e.BalanceMode +
                   " vsync=" + e.VsyncMode +
                   " cap=" + (e.FpsCap < 0 ? "van" : (e.FpsCap == 0 ? "inf" : e.FpsCap.ToString())) +
                   " hud=" + (ShowHud ? "on" : "off") + "(" + HotkeyClient.GetSpec("perfboost.hud") + ")";
        }

        // ---- 规范化解析（同时兼容中文与英文）----

        public static string NormPreset(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "智能适配" || v == "auto" || v == "") return "auto";
            if (v == "纯无损" || v == "无损" || v == "lossless") return "lossless";
            if (v == "均衡流畅" || v == "均衡" || v == "balanced") return "balanced";
            if (v == "极致帧率" || v == "极致" || v == "max_fps" || v == "max") return "max_fps";
            if (v == "老机救星" || v == "核显" || v == "low_spec" || v == "low") return "low_spec";
            if (v == "自定义" || v == "custom") return "custom";
            return "auto";
        }

        static string NormStorage(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v.IndexOf("hdd") >= 0 || v.IndexOf("机械") >= 0) return "hdd";
            if (v.IndexOf("ssd") >= 0 || v.IndexOf("固态") >= 0) return "ssd";
            return "auto";
        }

        public static string NormBalanceMode(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "仅监控" || v == "监控" || v == "monitor") return "monitor";
            if (v == "关闭" || v == "off" || v == "0") return "off";
            return "auto";
        }

        public static string BalanceModeDisplayName(string m)
        {
            if (m == "monitor") return "仅监控";
            if (m == "off") return "关闭";
            return "自动平衡";
        }

        static string NormWater(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "跟随预设" || v == "auto" || v == "") return "auto";
            if (v == "原版" || v == "vanilla") return "vanilla";
            if (v == "高" || v == "high") return "high";
            if (v == "中" || v == "medium") return "medium";
            if (v == "低" || v == "low") return "low";
            if (v == "极速" || v == "fastest" || v == "fast") return "fastest";
            return "auto";
        }

        static string NormShadowMode(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "跟随预设" || v == "auto" || v == "") return "auto";
            if (v == "原版" || v == "vanilla") return "vanilla";
            if (v == "2级联" || v == "2_cascades" || v == "2") return "2_cascades";
            if (v == "1级联" || v == "1_cascade" || v == "1") return "1_cascade";
            if (v == "关闭" || v == "off" || v == "0") return "off";
            return "auto";
        }

        static string NormShadowDist(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "跟随预设" || v == "auto" || v == "") return "auto";
            if (v == "原版" || v == "vanilla") return "vanilla";
            int n = ParseIntOr(v, 0);
            return n > 0 ? n.ToString(CultureInfo.InvariantCulture) : "auto";
        }

        static string NormSsao(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "跟随预设" || v == "auto" || v == "") return "auto";
            if (v == "原版" || v == "vanilla") return "vanilla";
            if (v == "半分辨率" || v == "half_res" || v == "half") return "half_res";
            if (v == "关闭" || v == "off") return "off";
            return "auto";
        }

        static string NormBloom(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "跟随预设" || v == "auto" || v == "") return "auto";
            if (v == "原版" || v == "vanilla") return "vanilla";
            if (v == "去hdr" || v == "no_hdr") return "no_hdr";
            if (v == "轻量" || v == "cheap" || v == "low") return "cheap";
            if (v == "关闭" || v == "off") return "off";
            return "auto";
        }

        static string NormAa(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "跟随预设" || v == "auto" || v == "") return "auto";
            if (v == "原版" || v == "vanilla") return "vanilla";
            if (v == "仅fxaa(省msaa)" || v == "仅fxaa" || v == "fxaa_only" || v == "fxaa") return "fxaa_only";
            if (v == "开启" || v == "on" || v == "1") return "on";
            if (v == "关闭" || v == "off" || v == "0") return "off";
            return "auto";
        }

        static string NormPixelLights(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "跟随预设" || v == "auto" || v == "") return "auto";
            if (v == "原版" || v == "vanilla") return "vanilla";
            if (v == "0" || v == "1" || v == "2" || v == "4") return v;
            return "auto";
        }

        static string NormSkinWeights(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "跟随预设" || v == "auto" || v == "") return "auto";
            if (v == "原版" || v == "vanilla") return "vanilla";
            if (v.StartsWith("4")) return "4";
            if (v.StartsWith("2")) return "2";
            if (v.StartsWith("1")) return "1";
            return "auto";
        }

        static string NormLodBias(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "跟随预设" || v == "auto" || v == "") return "auto";
            if (v == "原版" || v == "vanilla") return "vanilla";
            float f = ParseFloatOr(v, 0f);
            return f > 0.1f ? f.ToString("0.0", CultureInfo.InvariantCulture) : "auto";
        }

        static string NormTexture(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "跟随预设" || v == "auto" || v == "") return "auto";
            if (v == "原版" || v == "vanilla") return "vanilla";
            if (v == "高" || v == "high" || v == "0") return "high";
            if (v == "半分辨率" || v == "half" || v == "1") return "half";
            if (v == "四分之一" || v == "quarter" || v == "2") return "quarter";
            return "auto";
        }

        static int ParseTexLimit(string s)
        {
            if (s == "high") return 0;
            if (s == "half") return 1;
            if (s == "quarter") return 2;
            return -1;
        }

        static string NormHighlight(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "跟随预设" || v == "auto" || v == "") return "auto";
            if (v == "原版" || v == "vanilla") return "vanilla";
            if (v == "轻量" || v == "fast") return "fast";
            if (v == "关闭" || v == "off") return "off";
            return "auto";
        }

        static string NormTerrain(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "跟随预设" || v == "auto" || v == "") return "auto";
            if (v == "原版" || v == "vanilla") return "vanilla";
            if (v == "均衡" || v == "balanced") return "balanced";
            if (v == "极速" || v == "fast") return "fast";
            return "auto";
        }

        static string NormCameraCull(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "跟随预设" || v == "auto" || v == "") return "auto";
            if (v == "原版" || v == "vanilla") return "vanilla";
            if (v == "均衡" || v == "medium" || v == "balanced") return "medium";
            if (v == "激进" || v == "aggressive") return "aggressive";
            return "auto";
        }

        static string NormVsync(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "跟随预设" || v == "auto" || v == "") return "auto";
            if (v == "原版" || v == "vanilla") return "vanilla";
            if (v == "关闭" || v == "off" || v == "0") return "off";
            if (v == "开启" || v == "on" || v == "1") return "on";
            return "auto";
        }

        static string NormFpsCap(string s)
        {
            string v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "跟随预设" || v == "auto" || v == "") return "auto";
            if (v == "原版" || v == "vanilla") return "vanilla";
            if (v == "不限" || v == "0") return "0";
            int n = ParseIntOr(v, -1);
            return n >= 0 ? n.ToString(CultureInfo.InvariantCulture) : "auto";
        }

        static string StrVal(Dictionary<string, string> kv, string k, string def)
        {
            string v;
            return kv.TryGetValue(k, out v) && v != null ? v.Trim() : def;
        }

        static bool BoolVal(Dictionary<string, string> kv, string k, bool def)
        {
            string v;
            if (!kv.TryGetValue(k, out v) || string.IsNullOrEmpty(v)) return def;
            string t = v.Trim().ToLowerInvariant();
            return t == "1" || t == "true" || t == "yes" || t == "on" || t == "开";
        }

        static int IntVal(Dictionary<string, string> kv, string k, int def)
        {
            string v;
            if (!kv.TryGetValue(k, out v)) return def;
            return ParseIntOr(v, def);
        }

        static int ParseIntOr(string s, int def)
        {
            int n;
            return int.TryParse((s ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : def;
        }

        static float ParseFloatOr(string s, float def)
        {
            float f;
            return float.TryParse((s ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out f) ? f : def;
        }

        static int ClampInt(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
