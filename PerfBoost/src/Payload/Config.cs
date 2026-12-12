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
        public static KeyCode HudKey = KeyCode.F10;
        public static string KeyConflictNote = "";
        public static bool Verbose = true;

        public static EffectiveSettings Effective = new EffectiveSettings();

        static readonly KeyCode[] VanillaReserved = new KeyCode[] {
            KeyCode.Escape, KeyCode.Space, KeyCode.C, KeyCode.Q, KeyCode.Tab, KeyCode.F2, KeyCode.F12
        };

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
            HudKey = ParseKey(StrVal(kv, "hud_key", "F10"), KeyCode.F10);
            Verbose = BoolVal(kv, "log", true);

            CheckKeyConflicts();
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

            // 先生成预设基线
            string water = "vanilla", shadow = "vanilla", ssao = "vanilla", bloom = "vanilla";
            string aa = "vanilla", hl = "vanilla", terrain = "vanilla", camCull = "vanilla", vsync = "vanilla";
            int shadowDist = 0, pixLights = -1, skinW = 0, texLim = -1, fpsCap = -1;
            float lod = 0f;

            if (Preset == "auto")
            {
                // 1) CPU 维度（所有设备在 Unity 4.6 DX9 杭州均存在 CPU DrawCall 瓶颈）
                water = HardwareProfile.Gpu == GpuTier.High && HardwareProfile.Pixels == PixelTier.Std ? "fastest" : "fastest";
                if (HardwareProfile.Cpu == CpuTier.Low)
                {
                    shadow = "1_cascade";
                    shadowDist = 25;
                    skinW = 1;
                    pixLights = 1;
                    lod = 1.0f;
                    terrain = "fast";
                    camCull = "aggressive";
                }
                else
                {
                    shadow = "2_cascades";
                    shadowDist = 35;
                    skinW = 2;
                    pixLights = 2;
                    terrain = "balanced";
                    camCull = "medium";
                }

                // 2) GPU / 分辨率填充率维度（正交：独显低分屏不砍 Bloom/AA/贴图；核显或 2K/4K 针对性降填充率与 RT VAS）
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
                    // 2K / 3440x1440 / 4K：像素量 4-8x，半分辨率 SSAO + 去 HDR Bloom + 降采样描边省 75% RT 内存与带宽，肉眼几乎无损
                    ssao = "half_res";
                    bloom = "no_hdr";
                    hl = "fast";
                    vsync = "off";
                    fpsCap = HardwareProfile.RefreshRate > 60 ? Math.Min(HardwareProfile.RefreshRate, 144) : 60;
                }
                else if (HardwareProfile.Gpu == GpuTier.Mid)
                {
                    ssao = "half_res";
                    bloom = "no_hdr";
                    hl = "fast";
                    vsync = "off";
                }
                else
                {
                    // High GPU + <=1080P：保留高贴图、Bloom、AA、SSAO（只开半分辨率可选），专注 CPU DrawCall 降负
                    ssao = HardwareProfile.Pixels == PixelTier.Fhd ? "half_res" : "vanilla";
                    bloom = "vanilla";
                    aa = "vanilla";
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
                // 纯无损：仅启用无损层（读条加速、深度泄漏修复、远距灯/NPC裁剪、物理防雪崩、VAS守卫），不改画质参数
                camCull = "medium";
            }
            else if (Preset == "balanced")
            {
                water = "fastest";
                shadow = "2_cascades";
                shadowDist = 35;
                ssao = "half_res";
                bloom = "no_hdr";
                pixelLightsDefault(ref pixLights, 2);
                skinW = 2;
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
        static void CheckKeyConflicts()
        {
            KeyConflictNote = "";
            if (HudKey == KeyCode.None) return;

            for (int i = 0; i < VanillaReserved.Length; i++)
            {
                if (HudKey == VanillaReserved[i])
                {
                    KeyConflictNote = "与原版/Steam保留键 " + HudKey + " 冲突，建议改用 F10/F11/Insert";
                    Log.Line("WARN hotkey conflict: " + KeyConflictNote);
                    return;
                }
            }

            try
            {
                string modsDir = Directory.GetParent(Mod.Root).FullName;
                List<string> hits = new List<string>();
                CheckPeerKey(modsDir, "ModManager", "hotkey", KeyCode.F9, hits);
                CheckPeerKey(modsDir, "QuickSave", "savekey", KeyCode.F5, hits);
                CheckPeerKey(modsDir, "QuickSave", "loadkey", KeyCode.F8, hits);
                CheckPeerKey(modsDir, "QuickBattle", "win_key", KeyCode.F6, hits);
                CheckPeerKey(modsDir, "QuickBattle", "lose_key", KeyCode.F7, hits);
                if (hits.Count > 0)
                {
                    KeyConflictNote = "与 " + string.Join(", ", hits.ToArray()) + " 冲突 (" + HudKey + ")";
                    Log.Line("WARN hotkey conflict: " + KeyConflictNote);
                }
            }
            catch { }
        }

        static void CheckPeerKey(string modsDir, string folder, string keyName, KeyCode defKey, List<string> hits)
        {
            string p = Path.Combine(Path.Combine(modsDir, folder), "config.txt");
            KeyCode peer = defKey;
            if (File.Exists(p))
            {
                Dictionary<string, string> kv = ConfigFile.Read(p);
                string raw;
                if (kv.TryGetValue(keyName, out raw)) peer = ParseKey(raw, defKey);
            }
            if (peer != KeyCode.None && peer == HudKey) hits.Add(folder + "." + keyName);
        }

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
                   " vsync=" + e.VsyncMode +
                   " cap=" + (e.FpsCap < 0 ? "van" : (e.FpsCap == 0 ? "inf" : e.FpsCap.ToString())) +
                   " hud=" + (ShowHud ? "on" : "off") + "(" + HudKey + ")";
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

        static KeyCode ParseKey(string raw, KeyCode defKey)
        {
            if (string.IsNullOrEmpty(raw)) return defKey;
            string s = raw.Trim();
            if (s.Equals("None", StringComparison.OrdinalIgnoreCase) || s == "无") return KeyCode.None;
            try
            {
                KeyCode k = (KeyCode)Enum.Parse(typeof(KeyCode), s, true);
                if (k >= KeyCode.Mouse0 && k <= KeyCode.Mouse6) return defKey;
                return k;
            }
            catch { return defKey; }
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
