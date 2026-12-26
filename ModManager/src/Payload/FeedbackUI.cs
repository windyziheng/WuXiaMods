// FeedbackUI.cs - 「问题反馈与诊断打包」水墨模态窗 + 待打包文件清单预览子弹窗。
//
// 设计：
//   * 独立高层 UIPanel（DepthBase + 32 / +36），挂载于 ManagerUI root 下，
//     分辨率热重建/关闭面板/截屏隐藏 1 帧均自动联动
//   * 左栏：问题类型、关联 Mod（三方 Mod 自动显示原作者提示与主页直达）、标题、复现描述
//     （游戏内 UIInput + 原生中文编辑器 + 一键粘贴剪贴板）
//   * 右栏：6 大授权采集项（含 1 帧无遮挡截屏与只读实时快照/Steam云存档单槽选择）、
//     隐私脱敏开关、文件清单预览、显式授权门控
//   * 底栏：打包前（仅复制模板 / 生成本地诊断包 / 关闭）；
//     打包后自动切换为 2 步引导态（打开 GitHub 提交 Issue ↗ / 打开压缩包目录 / 重新复制模板）
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using WuxiaMod;

namespace ModManager
{
    public static class FeedbackUI
    {
        public static bool IsOpen { get { return root != null; } }
        public static bool IsPreviewOpen { get { return previewModal != null; } }
        public static bool IsDropdownOpen { get { return dropdownModal != null; } }

        sealed class ModChoice
        {
            public string Folder;
            public string DisplayName;
            public string Origin;
            public string Author;
            public string Homepage;
            public string StatusCn;
            public bool IsCore;
        }

        sealed class DropdownItem
        {
            public string Text;
            public string Badge;
            public Color BadgeColor;
        }

        static GameObject root;
        static GameObject previewModal;
        static GameObject dropdownModal;
        static Transform hostParent;
        static object font;
        static WidgetStyle btnStyle;
        static Texture2D chkTex, grnTex;
        static float Wd, Hd, F, K, Hv;
        static int DepthBase;

        static readonly BugReportInput state = new BugReportInput();
        static readonly List<ModChoice> modChoices = new List<ModChoice>();
        static int modChoiceIdx;
        static readonly List<SaveSlotEntry> saveChoices = new List<SaveSlotEntry>();
        static int saveChoiceIdx;
        static string liveSaveUnavailableReason;
        static List<BugFileSpec> previewSpecs = new List<BugFileSpec>();

        static BugPackResult lastResult;
        static bool packingBusy;
        static string statusText = "请填写问题描述并核对右侧采集项；所有数据仅保存在本机。";
        static int statusKind; // 0=normal, 1=ok, 2=warn, 3=err

        // 动态控件引用
        static object catLabel, modLabel, thirdPartyLabel, saveSlotLabel, saveHintLabel;
        static GameObject thirdPartyRow, btnThirdPartyUrl;
        static GameObject titleInputObj, descInputObj;
        static object titleInput, titleValLbl, titlePhLbl;
        static object descInput, descValLbl, descPhLbl;
        static GameObject chkEnv, chkCfg, chkLog, chkState, chkShot, chkSave, chkRedact, chkAuth;
        static object lblSizeEnv, lblSizeCfg, lblSizeLog, lblSizeState, lblSizeShot, lblSizeSave, lblImgName;
        static GameObject btnClearImg, savePickerBox, btnPreviewObj;
        static object lblPreviewBtn;
        static object statusDot, statusLbl;
        static GameObject footerPreObj, footerPostObj, btnPackActive, btnPackDisabled;

        // ---------------------------------------------------------------- 生命周期

        public static void Open(Transform managerRoot, object uiFont, WidgetStyle style,
            Texture2D checkTex, Texture2D greenTex, float wd, float hd, float f, float k, float hv,
            int depthBase, string preselectedMod)
        {
            Close();
            if (managerRoot == null || uiFont == null) return;

            hostParent = managerRoot;
            font = uiFont;
            btnStyle = style;
            chkTex = checkTex;
            grnTex = greenTex;
            Wd = wd; Hd = hd; F = f; K = k; Hv = hv;
            DepthBase = depthBase;

            state.Authorized = false;
            lastResult = null;
            packingBusy = false;
            statusKind = 0;
            statusText = "请填写问题描述并核对右侧采集项；所有数据仅保存在本机，绝不自动上传。";

            RefreshModChoices(preselectedMod);
            RefreshSaveChoices();
            RefreshPreviewSpecs();
            BuildModal();
        }

        public static void Close()
        {
            CloseDropdownModal();
            ClosePreviewModal();
            if (root != null)
            {
                root.SetActive(false);
                root.transform.parent = null;
                UnityEngine.Object.Destroy(root);
                root = null;
            }
            catLabel = modLabel = thirdPartyLabel = saveSlotLabel = saveHintLabel = null;
            thirdPartyRow = btnThirdPartyUrl = null;
            titleInputObj = descInputObj = null;
            titleInput = titleValLbl = titlePhLbl = null;
            descInput = descValLbl = descPhLbl = null;
            chkEnv = chkCfg = chkLog = chkState = chkShot = chkSave = chkRedact = chkAuth = null;
            lblSizeEnv = lblSizeCfg = lblSizeLog = lblSizeState = lblSizeShot = lblSizeSave = lblImgName = null;
            btnClearImg = savePickerBox = btnPreviewObj = null;
            lblPreviewBtn = statusDot = statusLbl = null;
            footerPreObj = footerPostObj = btnPackActive = btnPackDisabled = null;
            Ngui.CleanHandlers();
        }

        public static bool IsInputFocused()
        {
            if (root == null) return false;
            try
            {
                Type it = Ngui.T("UIInput");
                if (it == null) return false;
                System.Reflection.FieldInfo sf = it.GetField("selection",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                object cur = sf != null ? sf.GetValue(null) : null;
                if (cur == null) return false;
                return object.ReferenceEquals(cur, titleInput) || object.ReferenceEquals(cur, descInput);
            }
            catch { return false; }
        }

        public static bool HandleEscape()
        {
            if (root == null) return false;
            if (IsInputFocused())
            {
                BlurInputs();
                return true;
            }
            if (dropdownModal != null)
            {
                CloseDropdownModal();
                return true;
            }
            if (previewModal != null)
            {
                ClosePreviewModal();
                return true;
            }
            if (packingBusy || FeedbackCaptureHost.IsBusy) return true;
            Close();
            return true;
        }

        public static void Tick()
        {
            if (root == null) return;

            // 同步原生中文编辑器结果
            bool editAcc;
            string editT, editD, editErr;
            if (FeedbackHelper.ConsumeEditText(out editAcc, out editT, out editD, out editErr))
            {
                if (!string.IsNullOrEmpty(editErr))
                {
                    SetStatus(3, "原生编辑器异常：" + editErr);
                }
                else if (editAcc)
                {
                    SetInputStrings(editT ?? "", (editD ?? "").Replace("\r\n", "\n"));
                    InvalidateResult();
                    SetStatus(1, "已从原生编辑器回填标题与描述");
                }
                else
                {
                    SetStatus(2, "已取消外部编辑");
                }
            }

            // 同步本地截图选择结果
            string pickedImg = FeedbackHelper.ConsumePickImage();
            if (pickedImg != null)
            {
                if (pickedImg.Length > 0 && pickedImg[0] == '!')
                {
                    SetStatus(3, "选择图片失败：" + pickedImg.Substring(1));
                }
                else if (pickedImg.Length == 0)
                {
                    SetStatus(2, "已取消附加图片");
                }
                else
                {
                    long len = 0;
                    try { len = new FileInfo(pickedImg).Length; } catch { }
                    if (len <= 0 || len > BugReportCore.MaxAttachedImageBytes)
                    {
                        SetStatus(3, "附加图片无效或超过 8 MB 限制");
                    }
                    else
                    {
                        state.AttachedImagePath = pickedImg;
                        state.IncludeScreenshot = true;
                        InvalidateResult();
                        RefreshDynamicControls();
                        SetStatus(1, "已附加图片：" + Path.GetFileName(pickedImg));
                    }
                }
            }

            SyncInputFields();
        }

        // ---------------------------------------------------------------- 数据准备

        static void RefreshModChoices(string preselectedMod)
        {
            modChoices.Clear();

            ModChoice mcAll = new ModChoice();
            mcAll.Folder = "__ALL__";
            mcAll.DisplayName = "全部 / 框架通用";
            mcAll.Origin = "builtin";
            mcAll.StatusCn = "框架";
            modChoices.Add(mcAll);

            ModChoice mcUnk = new ModChoice();
            mcUnk.Folder = "__UNKNOWN__";
            mcUnk.DisplayName = "不确定（请辅助排查）";
            mcUnk.Origin = "builtin";
            mcUnk.StatusCn = "待排查";
            modChoices.Add(mcUnk);

            List<ModRecord> mods = ModRegistry.Scan();
            for (int i = 0; i < mods.Count; i++)
            {
                ModRecord m = mods[i];
                ModChoice c = new ModChoice();
                c.Folder = m.Folder;
                c.DisplayName = m.Name + " (" + m.Folder + ")";
                c.Origin = m.Origin ?? "builtin";
                c.Author = m.Author ?? "";
                c.Homepage = m.Homepage ?? "";
                c.StatusCn = m.StatusCn ?? "";
                c.IsCore = ManagerState.IsCoreMod(m.Folder);
                modChoices.Add(c);
            }

            string target = !string.IsNullOrEmpty(preselectedMod) ? preselectedMod : state.ModFolder;
            modChoiceIdx = 0;
            if (!string.IsNullOrEmpty(target))
            {
                for (int i = 0; i < modChoices.Count; i++)
                {
                    if (string.Equals(modChoices[i].Folder, target, StringComparison.OrdinalIgnoreCase))
                    {
                        modChoiceIdx = i;
                        break;
                    }
                }
            }
            ApplySelectedModChoice();
        }

        static void ApplySelectedModChoice()
        {
            if (modChoices.Count == 0) return;
            if (modChoiceIdx < 0 || modChoiceIdx >= modChoices.Count) modChoiceIdx = 0;
            ModChoice c = modChoices[modChoiceIdx];
            state.ModFolder = c.Folder;
            state.ModDisplayName = c.DisplayName;
            state.ModOrigin = c.Origin;
            state.ModAuthor = c.Author;
            state.ModHomepage = c.Homepage;
        }

        static void RefreshSaveChoices()
        {
            saveChoices.Clear();
            List<SaveSlotEntry> list = FeedbackCollector.ListAvailableSaves(out liveSaveUnavailableReason);
            saveChoices.AddRange(list);

            saveChoiceIdx = 0;
            bool preferLive = saveChoices.Count > 0 && saveChoices[0].IsLiveSnapshot && !state.IncludeRawSave;
            if (!preferLive && !string.IsNullOrEmpty(state.SelectedSaveId))
            {
                for (int i = 0; i < saveChoices.Count; i++)
                {
                    if (string.Equals(saveChoices[i].Id, state.SelectedSaveId, StringComparison.OrdinalIgnoreCase))
                    {
                        saveChoiceIdx = i;
                        break;
                    }
                }
            }
            ApplySelectedSaveChoice();
        }

        static void ApplySelectedSaveChoice()
        {
            if (saveChoices.Count == 0)
            {
                state.SelectedSaveId = "";
                state.SelectedSaveLabel = "未检测到可用存档";
                return;
            }
            if (saveChoiceIdx < 0 || saveChoiceIdx >= saveChoices.Count) saveChoiceIdx = 0;
            SaveSlotEntry s = saveChoices[saveChoiceIdx];
            state.SelectedSaveId = s.Id;
            state.SelectedSaveLabel = s.DisplayLabel;
        }

        static void RefreshPreviewSpecs()
        {
            previewSpecs = FeedbackCollector.BuildPreview(state);
        }

        static void InvalidateResult()
        {
            lastResult = null;
            RefreshPreviewSpecs();
            UpdateFooterMode();
            UpdatePreviewButtonText();
        }

        // ---------------------------------------------------------------- UI 构建

        static void BuildModal()
        {
            int prevOff = Ngui.DepthOffset;
            try
            {
                root = Ngui.Node("FeedbackModal", hostParent, Vector3.zero);
                Ngui.Panel(root, DepthBase + 32);
                Ngui.DepthOffset = DepthBase + 32;

                // 遮罩底层
                GameObject bg = Ngui.Node("Mask", root.transform, Vector3.zero);
                UiKit.Solid(bg, new Color(0f, 0f, 0f, 0.74f), (int)Wd, (int)Hd, 0);
                Ngui.Box(bg, Wd, Hd, btnStyle != null && btnStyle.Trigger);
                Ngui.Click(bg, delegate { BlurInputs(); });

                int dlgW = Mathf.Clamp(Mathf.RoundToInt(1520f * F), 760, Mathf.RoundToInt(Wd - 32f));
                int dlgH = Mathf.Clamp(Mathf.RoundToInt(860f * Hv), 540, Mathf.RoundToInt(Hd - 32f));
                float sf = dlgW / 1520f;
                float sv = dlgH / 860f;

                GameObject panel = Ngui.Node("Panel", root.transform, Vector3.zero);
                UiKit.RoundSolid(panel.transform, "Bg", Vector3.zero, dlgW, dlgH, 14, UiKit.Ink, 1);
                UiKit.RoundFrame(panel.transform, "Fr", Vector3.zero, dlgW, dlgH, 14, 2, UiKit.TealBright, 3);

                // ---- 顶栏 ----
                float headY = dlgH * 0.5f - 36f * sv;
                float padX = 28f * sf;
                float leftEdge = -dlgW * 0.5f + padX;
                float rightEdge = dlgW * 0.5f - padX;

                object ttl = Ngui.Label(Ngui.Node("Title", panel.transform, new Vector3(leftEdge, headY, 0f)),
                    font, "问题反馈与诊断打包 (GitHub Issues)", Mathf.RoundToInt(25 * Mathf.Min(1f, sv * 1.05f)),
                    UiKit.Gold, 5, "Left", "Left", false, 0);
                UiKit.Shadow(ttl);

                int clsBtnW = 34;
                UiKit.GhostButton(panel.transform, "BtnCloseX", new Vector3(rightEdge - clsBtnW * 0.5f, headY, 0f),
                    clsBtnW, 34, "×", 20, new Color(0.68f, 0.28f, 0.26f, 0.9f), Color.white,
                    delegate { if (!packingBusy) Close(); }, font, btnStyle);

                int quickGhW = Mathf.RoundToInt(228f * sf);
                UiKit.GhostButton(panel.transform, "BtnDirectIssue",
                    new Vector3(rightEdge - clsBtnW - 14f * sf - quickGhW * 0.5f, headY, 0f),
                    quickGhW, 34, "直接打开 GitHub Issue ↗", Mathf.Max(14, Mathf.RoundToInt(17 * Mathf.Min(1f, sf * 1.05f))),
                    UiKit.Teal, UiKit.Gold, delegate { DirectOpenGitHub(); }, font, btnStyle);

                float divTopY = dlgH * 0.5f - 68f * sv;
                float divBotY = -dlgH * 0.5f + 80f * sv;
                UiKit.Solid(Ngui.Node("DivTop", panel.transform, new Vector3(0f, divTopY, 0f)),
                    new Color(0.08f, 0.46f, 0.52f, 0.55f), dlgW - Mathf.RoundToInt(padX * 2f), 2, 4);
                UiKit.Solid(Ngui.Node("DivBot", panel.transform, new Vector3(0f, divBotY, 0f)),
                    new Color(0.08f, 0.46f, 0.52f, 0.55f), dlgW - Mathf.RoundToInt(padX * 2f), 2, 4);

                float gapX = 28f * sf;
                float innerW = dlgW - padX * 2f;
                float leftW = (innerW - gapX) * 0.49f;
                float rightW = innerW - gapX - leftW;
                float leftX0 = leftEdge;
                float rightX0 = leftEdge + leftW + gapX;
                float midX = leftEdge + leftW + gapX * 0.5f;

                UiKit.Solid(Ngui.Node("DivMid", panel.transform, new Vector3(midX, (divTopY + divBotY) * 0.5f, 0f)),
                    new Color(0.08f, 0.44f, 0.50f, 0.40f), 2, Mathf.RoundToInt(divTopY - divBotY - 16f * sv), 4);

                // ---- 左栏：问题描述 ----
                BuildLeftColumn(panel.transform, leftX0, leftW, divTopY, divBotY, sf, sv);

                // ---- 右栏：授权诊断资源打包 ----
                BuildRightColumn(panel.transform, rightX0, rightW, divTopY, divBotY, sf, sv);

                // ---- 底栏 ----
                BuildFooter(panel.transform, leftEdge, rightEdge, dlgW, divBotY, sf, sv);

                RefreshDynamicControls();
                SetStatus(statusKind, statusText);
                Ngui.CleanHandlers();
            }
            finally
            {
                Ngui.DepthOffset = prevOff;
            }
        }

        static void BuildLeftColumn(Transform parent, float x0, float colW, float divTopY, float divBotY, float sf, float sv)
        {
            float y = divTopY - 24f * sv;
            int hdrFs = Mathf.Max(16, Mathf.RoundToInt(20 * Mathf.Min(1f, sv * 1.05f)));
            int lblFs = Mathf.Max(14, Mathf.RoundToInt(17 * Mathf.Min(1f, sv * 1.05f)));

            object h1 = Ngui.Label(Ngui.Node("SecLeft", parent, new Vector3(x0, y, 0f)),
                font, "【1. 问题描述】", hdrFs, UiKit.Gold, 5, "Left", "Left", false, 0);
            UiKit.Shadow(h1);

            float lblW = 94f * sf;
            float cyW = colW - lblW;
            float cyCx = x0 + lblW + cyW * 0.5f;

            // 问题类型下拉选择器
            y -= 42f * sv;
            Ngui.Label(Ngui.Node("CatKey", parent, new Vector3(x0, y, 0f)), font, "问题类型", lblFs, Color.white, 5, "Left", "Left", false, 0);
            float catDropY = y;
            BuildDropdownControl(parent, "CatDrop", cyCx, y, cyW, 36f * sv, out catLabel,
                delegate { OpenCategoryDropdown(cyCx, catDropY - 18f * sv, cyW); });

            // 关联 Mod 下拉选择器
            y -= 46f * sv;
            Ngui.Label(Ngui.Node("ModKey", parent, new Vector3(x0, y, 0f)), font, "关联 Mod", lblFs, Color.white, 5, "Left", "Left", false, 0);
            float modDropY = y;
            BuildDropdownControl(parent, "ModDrop", cyCx, y, cyW, 36f * sv, out modLabel,
                delegate { OpenModDropdown(cyCx, modDropY - 18f * sv, cyW); });

            // 三方 Mod 提示区（动态显隐）
            y -= 34f * sv;
            thirdPartyRow = Ngui.Node("ThirdPartyRow", parent, new Vector3(x0, y, 0f));
            int urlBtnW = Mathf.RoundToInt(144f * sf);
            object tpLbl = Ngui.Label(Ngui.Node("TpMsg", thirdPartyRow.transform, Vector3.zero),
                font, "", 15, new Color(0.96f, 0.80f, 0.44f, 1f), 5, "Left", "Left", false, 0);
            Ngui.Set(tpLbl, "mEncoding", false);
            Ngui.Set(tpLbl, "mWidth", Mathf.Max(120, Mathf.RoundToInt(colW - urlBtnW - 10f)));
            Ngui.Set(tpLbl, "mHeight", 28);
            Ngui.Set(tpLbl, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.MarkChanged(tpLbl);
            thirdPartyLabel = tpLbl;

            btnThirdPartyUrl = UiKit.GhostButton(thirdPartyRow.transform, "BtnTpHome",
                new Vector3(colW - urlBtnW * 0.5f, 0f, 0f), urlBtnW, 28, "三方主页 ↗", 15,
                new Color(0.86f, 0.68f, 0.30f, 0.9f), UiKit.Gold,
                delegate
                {
                    string err;
                    if (!FeedbackHelper.OpenUrl(state.ModHomepage, false, out err))
                        SetStatus(3, "打开三方主页失败：" + (err ?? ""));
                }, font, btnStyle);

            // 问题标题输入框
            y -= 34f * sv;
            Ngui.Label(Ngui.Node("TitleKey", parent, new Vector3(x0, y, 0f)), font, "问题标题", lblFs, Color.white, 5, "Left", "Left", false, 0);
            Ngui.Label(Ngui.Node("TitleHint", parent, new Vector3(x0 + colW, y, 0f)), font, "建议 ≤40 字", 14, new Color(0.60f, 0.68f, 0.68f), 5, "Right", "Right", false, 0);

            y -= 34f * sv;
            int boxW = Mathf.RoundToInt(colW);
            int titleH = Mathf.RoundToInt(38f * sv);
            titleInputObj = Ngui.Node("TitleInput", parent, new Vector3(x0 + colW * 0.5f, y, 0f));
            UiKit.RoundSolid(titleInputObj.transform, "Bg", Vector3.zero, boxW, titleH, 8, new Color(0.02f, 0.045f, 0.06f, 0.95f), 4);
            RoundRef tFr = UiKit.RoundFrame(titleInputObj.transform, "Fr", Vector3.zero, boxW, titleH, 8, 2, UiKit.Teal, 5);
            titleValLbl = Ngui.Label(Ngui.Node("ValLbl", titleInputObj.transform, new Vector3(-boxW * 0.5f + 12f, 0f, 0f)),
                font, state.Title ?? "", 18, Color.white, 6, "Left", "Left", false, 0);
            Ngui.Set(titleValLbl, "mEncoding", false);
            Ngui.Set(titleValLbl, "mWidth", boxW - 24);
            Ngui.Set(titleValLbl, "mHeight", titleH - 8);
            Ngui.Set(titleValLbl, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ClampContent"));
            Ngui.MarkChanged(titleValLbl);

            titlePhLbl = Ngui.Label(Ngui.Node("PhLbl", titleInputObj.transform, new Vector3(-boxW * 0.5f + 12f, 0f, 0f)),
                font, "点击输入简短标题（如：杭州室内场景黑屏 / 某功能无响应…）", 16, new Color(0.50f, 0.58f, 0.60f, 0.9f), 6, "Left", "Left", false, 0);
            Ngui.Set(titlePhLbl, "mWidth", boxW - 24);
            Ngui.Set(titlePhLbl, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.MarkChanged(titlePhLbl);

            titleInput = Ngui.Input(titleInputObj, titleValLbl, "None", 120);
            Ngui.Set(titleInput, "selectAllTextOnFocus", false);
            Ngui.Set(titleInput, "value", state.Title ?? "");
            Ngui.Box(titleInputObj, boxW, titleH, btnStyle != null && btnStyle.Trigger);
            UiKit.AddRoundHover(titleInputObj, null, Color.clear, Color.clear, tFr, UiKit.Teal, UiKit.TealBright);

            // 复现步骤工具条
            y -= 44f * sv;
            Ngui.Label(Ngui.Node("DescKey", parent, new Vector3(x0, y, 0f)), font, "复现步骤与现象", lblFs, Color.white, 5, "Left", "Left", false, 0);

            int clrW = Mathf.RoundToInt(64f * sf);
            int pstW = Mathf.RoundToInt(106f * sf);
            int natW = Mathf.RoundToInt(156f * sf);
            float rightCur = x0 + colW;
            UiKit.GhostButton(parent, "BtnDescClear", new Vector3(rightCur - clrW * 0.5f, y, 0f), clrW, 28, "清空", 14,
                UiKit.Teal, Color.white, delegate
                {
                    SetInputStrings(state.Title ?? "", "");
                    InvalidateResult();
                    SetStatus(0, "已清空复现描述");
                }, font, btnStyle);
            rightCur -= clrW + 8f * sf;
            UiKit.GhostButton(parent, "BtnDescPaste", new Vector3(rightCur - pstW * 0.5f, y, 0f), pstW, 28, "粘贴剪贴板", 14,
                UiKit.Teal, Color.white, delegate
                {
                    string clip = FeedbackHelper.GetClipboardText();
                    if (string.IsNullOrEmpty(clip))
                    {
                        SetStatus(2, "剪贴板为空或不是文本");
                        return;
                    }
                    string trimmed = clip.Length > 2000 ? clip.Substring(0, 2000) : clip;
                    SetInputStrings(state.Title ?? "", trimmed);
                    InvalidateResult();
                    SetStatus(1, "已从剪贴板粘贴描述（" + trimmed.Length + " 字）");
                }, font, btnStyle);
            rightCur -= pstW + 8f * sf;
            UiKit.GhostButton(parent, "BtnDescNativeEdit", new Vector3(rightCur - natW * 0.5f, y, 0f), natW, 28, "原生中文编辑器…", 14,
                UiKit.TealBright, UiKit.Gold, delegate
                {
                    if (FeedbackHelper.EditPending) { SetStatus(2, "原生编辑器窗口已打开"); return; }
                    SyncInputFields();
                    string err;
                    if (FeedbackHelper.BeginEditText(state.Title, state.Description, Mod.LogDir, out err))
                        SetStatus(0, "已打开原生中文描述编辑器（支持输入法与换行）…");
                    else
                        SetStatus(3, "无法打开原生编辑器：" + (err ?? ""));
                }, font, btnStyle);

            // 多行描述输入区
            float boxTop = y - 22f * sv;
            float boxBot = divBotY + 38f * sv;
            int descH = Mathf.Max(120, Mathf.RoundToInt(boxTop - boxBot));
            float boxCy = (boxTop + boxBot) * 0.5f;

            descInputObj = Ngui.Node("DescInput", parent, new Vector3(x0 + colW * 0.5f, boxCy, 0f));
            UiKit.RoundSolid(descInputObj.transform, "Bg", Vector3.zero, boxW, descH, 10, new Color(0.02f, 0.045f, 0.06f, 0.95f), 4);
            RoundRef dFr = UiKit.RoundFrame(descInputObj.transform, "Fr", Vector3.zero, boxW, descH, 10, 2, UiKit.Teal, 5);

            descValLbl = Ngui.Label(Ngui.Node("ValLbl", descInputObj.transform, new Vector3(-boxW * 0.5f + 12f, descH * 0.5f - 10f, 0f)),
                font, state.Description ?? "", 17, new Color(0.92f, 0.95f, 0.92f), 6, "TopLeft", "Left", true, boxW - 24);
            Ngui.Set(descValLbl, "mEncoding", false);
            Ngui.Set(descValLbl, "mHeight", descH - 20);
            Ngui.Set(descValLbl, "mMaxLineCount", 12);
            Ngui.Set(descValLbl, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ClampContent"));
            Ngui.MarkChanged(descValLbl);

            descPhLbl = Ngui.Label(Ngui.Node("PhLbl", descInputObj.transform, new Vector3(-boxW * 0.5f + 12f, descH * 0.5f - 10f, 0f)),
                font, "1. 触发前所在场景与操作：\n2. 期望行为 vs 实际看到的异常现象：\n3. 是否稳定必现 / 复现条件：",
                16, new Color(0.50f, 0.58f, 0.60f, 0.85f), 6, "TopLeft", "Left", true, boxW - 24);
            Ngui.Set(descPhLbl, "mEncoding", false);

            descInput = Ngui.Input(descInputObj, descValLbl, "None", 2000);
            Ngui.Set(descInput, "selectAllTextOnFocus", false);
            Ngui.Set(descInput, "value", state.Description ?? "");
            Ngui.Box(descInputObj, boxW, descH, btnStyle != null && btnStyle.Trigger);
            UiKit.AddRoundHover(descInputObj, null, Color.clear, Color.clear, dFr, UiKit.Teal, UiKit.TealBright);

            Ngui.Label(Ngui.Node("DescTip", parent, new Vector3(x0, divBotY + 20f * sv, 0f)),
                font, "提示：Unity 文本框多行中文输入法若不便，推荐点击上方「原生中文编辑器…」或粘贴撰写。",
                14, new Color(0.58f, 0.66f, 0.66f), 5, "Left", "Left", false, 0);
        }

        static void BuildRightColumn(Transform parent, float x0, float colW, float divTopY, float divBotY, float sf, float sv)
        {
            float y = divTopY - 24f * sv;
            int hdrFs = Mathf.Max(16, Mathf.RoundToInt(20 * Mathf.Min(1f, sv * 1.05f)));

            object h2 = Ngui.Label(Ngui.Node("SecRight", parent, new Vector3(x0, y, 0f)),
                font, "【2. 授权诊断资源打包】", hdrFs, UiKit.Gold, 5, "Left", "Left", false, 0);
            UiKit.Shadow(h2);
            Ngui.Label(Ngui.Node("LocalOnlyBadge", parent, new Vector3(x0 + colW, y, 0f)),
                font, "仅保存本机 · 绝不自动上传", 15, new Color(0.44f, 0.88f, 0.78f, 0.95f), 5, "Right", "Right", false, 0);

            float rowStep = 53f * sv;
            y -= 42f * sv;
            chkEnv = BuildCheckOptionRow(parent, "OptEnv", x0, y, colW, state.IncludeEnv,
                "系统与游戏画质配置", "硬件 / 分辨率 / 32位 VAS 内存 / TaleOfWuxia.ini / 摄像机",
                out lblSizeEnv, delegate
                {
                    state.IncludeEnv = !state.IncludeEnv;
                    InvalidateResult();
                    RefreshDynamicControls();
                });

            y -= rowStep;
            chkCfg = BuildCheckOptionRow(parent, "OptCfg", x0, y, colW, state.IncludeConfigs,
                "Mod 清单与全部 Mod 配置", "mods / manager / hotkeys / 各 Mod config.txt 与运行态（不含源码/DLL）",
                out lblSizeCfg, delegate
                {
                    state.IncludeConfigs = !state.IncludeConfigs;
                    InvalidateResult();
                    RefreshDynamicControls();
                });

            y -= rowStep;
            chkLog = BuildCheckOptionRow(parent, "OptLog", x0, y, colW, state.IncludeLogs,
                "运行日志与异常堆栈", "native 链状态 / host / errors.log / mod.log 末尾 / Unity output_log",
                out lblSizeLog, delegate
                {
                    state.IncludeLogs = !state.IncludeLogs;
                    InvalidateResult();
                    RefreshDynamicControls();
                });

            y -= rowStep;
            chkState = BuildCheckOptionRow(parent, "OptState", x0, y, colW, state.IncludeStateSummary,
                "当前存档状态摘要（只读快照）", "场景 / 活跃界面 / 年月回合 / 任务与事件标记摘要（不含完整存档）",
                out lblSizeState, delegate
                {
                    state.IncludeStateSummary = !state.IncludeStateSummary;
                    InvalidateResult();
                    RefreshDynamicControls();
                });

            // 截图行 + 独立附加本地图片子行（零遮挡）
            y -= rowStep;
            chkShot = BuildCheckOptionRow(parent, "OptShot", x0, y, colW, state.IncludeScreenshot,
                "当前游戏画面截图（隐藏面板 1 帧抓图）", "临时隐去管理器 1 帧抓取真实场景，绝不漏拍游戏外屏幕",
                out lblSizeShot, delegate
                {
                    state.IncludeScreenshot = !state.IncludeScreenshot;
                    InvalidateResult();
                    RefreshDynamicControls();
                });

            y -= 34f * sv;
            int pickImgW = Mathf.RoundToInt(136f * sf);
            int clrImgW = 54;
            UiKit.GhostButton(parent, "BtnPickImg", new Vector3(x0 + 40f + pickImgW * 0.5f, y, 0f),
                pickImgW, 28, "附加本地图片…", 14, UiKit.Teal, Color.white, delegate
                {
                    if (FeedbackHelper.PickImagePending) { SetStatus(2, "图片选择器已打开"); return; }
                    string err;
                    if (FeedbackHelper.BeginPickImage(Mod.LogDir, out err))
                        SetStatus(0, "请在弹窗中选择要附加的截图文件…");
                    else
                        SetStatus(3, "打开图片选择器失败：" + (err ?? ""));
                }, font, btnStyle);

            btnClearImg = UiKit.GhostButton(parent, "BtnClearImg",
                new Vector3(x0 + 40f + pickImgW + 8f * sf + clrImgW * 0.5f, y, 0f),
                clrImgW, 28, "清除", 14, new Color(0.68f, 0.28f, 0.26f, 0.9f), new Color(0.98f, 0.72f, 0.70f),
                delegate
                {
                    state.AttachedImagePath = "";
                    InvalidateResult();
                    RefreshDynamicControls();
                    SetStatus(0, "已清除附加图片");
                }, font, btnStyle);

            float imgNameX = x0 + 40f + pickImgW + 8f * sf + clrImgW + 10f * sf;
            lblImgName = Ngui.Label(Ngui.Node("ImgAttachedLbl", parent, new Vector3(imgNameX, y, 0f)),
                font, "", 13, new Color(0.45f, 0.92f, 0.52f), 5, "Left", "Left", false, 0);
            Ngui.Set(lblImgName, "mEncoding", false);
            Ngui.Set(lblImgName, "mWidth", Mathf.Max(80, Mathf.RoundToInt(x0 + colW - imgNameX)));
            Ngui.Set(lblImgName, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.MarkChanged(lblImgName);

            // 原始存档行 + 单槽位选择
            y -= 46f * sv;
            chkSave = BuildCheckOptionRow(parent, "OptSave", x0, y, colW, state.IncludeRawSave,
                "原始存档文件（.Save，含完整进度）[慎重]", "默认不勾选；勾选后优先可生成实时快捷快照（不覆盖槽位）或选单槽",
                out lblSizeSave, delegate
                {
                    state.IncludeRawSave = !state.IncludeRawSave;
                    if (state.IncludeRawSave && saveChoices.Count == 0) RefreshSaveChoices();
                    InvalidateResult();
                    RefreshDynamicControls();
                });

            y -= 40f * sv;
            savePickerBox = Ngui.Node("SavePickerRow", parent, new Vector3(x0 + 38f, y, 0f));
            float pickW = colW - 38f - 68f * sf;
            float saveDropCx = x0 + 38f + pickW * 0.5f;
            float saveDropY = y;
            BuildDropdownControl(savePickerBox.transform, "SaveSlotDrop", pickW * 0.5f, 0f, pickW, 34f * sv, out saveSlotLabel,
                delegate { OpenSaveDropdown(saveDropCx, saveDropY - 17f * sv, pickW); });
            UiKit.GhostButton(savePickerBox.transform, "BtnRefreshSaves", new Vector3(pickW + 34f * sf, 0f, 0f),
                Mathf.RoundToInt(60f * sf), 32, "刷新", 14, UiKit.Teal, Color.white,
                delegate
                {
                    RefreshSaveChoices();
                    InvalidateResult();
                    RefreshDynamicControls();
                    SetStatus(0, "已刷新可用存档槽列表（共 " + saveChoices.Count + " 项）");
                }, font, btnStyle);

            y -= 26f * sv;
            saveHintLabel = Ngui.Label(Ngui.Node("SaveHint", parent, new Vector3(x0 + 38f, y, 0f)),
                font, "", 13, new Color(0.70f, 0.78f, 0.76f), 5, "Left", "Left", false, 0);
            Ngui.Set(saveHintLabel, "mEncoding", false);
            Ngui.Set(saveHintLabel, "mWidth", Mathf.RoundToInt(colW - 44f));
            Ngui.Set(saveHintLabel, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.MarkChanged(saveHintLabel);

            // 分隔线
            y -= 18f * sv;
            UiKit.Solid(Ngui.Node("DivRightOpt", parent, new Vector3(x0 + colW * 0.5f, y, 0f)),
                new Color(0.08f, 0.42f, 0.48f, 0.35f), Mathf.RoundToInt(colW), 1, 4);

            // 脱敏开关
            y -= 26f * sv;
            chkRedact = UiKit.CheckBox(parent, "ChkRedact", new Vector3(x0 + 18f, y, 0f), state.RedactPrivacy, 6,
                delegate
                {
                    state.RedactPrivacy = !state.RedactPrivacy;
                    InvalidateResult();
                    RefreshDynamicControls();
                }, btnStyle, chkTex);
            chkRedact.transform.localScale = new Vector3(0.74f, 0.74f, 1f);
            Ngui.Label(Ngui.Node("RedactLbl", parent, new Vector3(x0 + 40f, y, 0f)),
                font, "自动脱敏 Windows 用户名、本机路径与 SteamID（推荐）", 15, new Color(0.86f, 0.92f, 0.90f),
                5, "Left", "Left", false, 0);

            // 预览清单按钮
            y -= 40f * sv;
            int prevBtnW = Mathf.RoundToInt(colW);
            btnPreviewObj = UiKit.GhostButton(parent, "BtnPreview", new Vector3(x0 + colW * 0.5f, y, 0f),
                prevBtnW, 34, "预览待打包文件清单…", 15, UiKit.TealBright, Color.white,
                delegate { OpenPreviewModal(); }, font, btnStyle);
            Transform pbl = btnPreviewObj.transform.Find("BtnPreviewLbl");
            if (pbl != null) lblPreviewBtn = pbl.GetComponent(Ngui.T("UILabel"));

            // 明确授权门控复选框
            y -= 44f * sv;
            UiKit.RoundSolid(parent, "AuthBg", new Vector3(x0 + colW * 0.5f, y, 0f),
                Mathf.RoundToInt(colW), 40, 8, new Color(0.05f, 0.14f, 0.16f, 0.80f), 4);
            UiKit.RoundFrame(parent, "AuthFr", new Vector3(x0 + colW * 0.5f, y, 0f),
                Mathf.RoundToInt(colW), 40, 8, 1, new Color(0.88f, 0.78f, 0.48f, 0.55f), 5);
            chkAuth = UiKit.CheckBox(parent, "ChkAuth", new Vector3(x0 + 20f, y, 0f), state.Authorized, 6,
                delegate
                {
                    state.Authorized = !state.Authorized;
                    RefreshDynamicControls();
                    SetStatus(state.Authorized ? 1 : 0,
                        state.Authorized ? "已确认授权，点击右下角「生成本地诊断包」即可打包。" : "未勾选授权确认，不会采集或生成诊断包。");
                }, btnStyle, chkTex);
            chkAuth.transform.localScale = new Vector3(0.76f, 0.76f, 1f);
            Ngui.Label(Ngui.Node("AuthLbl", parent, new Vector3(x0 + 44f, y, 0f)),
                font, "我已核对上述勾选内容，授权在本地生成诊断压缩包", 16, UiKit.Gold,
                5, "Left", "Left", false, 0);
        }

        static GameObject BuildCheckOptionRow(Transform parent, string name, float x0, float y, float colW,
            bool on, string title, string sub, out object sizeLabel, Action onToggle)
        {
            GameObject chk = UiKit.CheckBox(parent, name + "_Chk", new Vector3(x0 + 18f, y + 6f, 0f), on, 6,
                delegate { onToggle(); }, btnStyle, chkTex);
            chk.transform.localScale = new Vector3(0.76f, 0.76f, 1f);

            GameObject rowHit = Ngui.Node(name + "_Hit", parent, new Vector3(x0 + colW * 0.42f, y + 6f, 0f));
            Ngui.Box(rowHit, colW * 0.68f, 36f, btnStyle != null && btnStyle.Trigger);
            Ngui.Click(rowHit, delegate { onToggle(); });

            object titleLbl = Ngui.Label(Ngui.Node(name + "_T", parent, new Vector3(x0 + 40f, y + 8f, 0f)),
                font, title, 16, Color.white, 5, "Left", "Left", false, 0);
            Ngui.Set(titleLbl, "mEncoding", false);
            sizeLabel = Ngui.Label(Ngui.Node(name + "_Sz", parent, new Vector3(x0 + colW, y + 8f, 0f)),
                font, "", 14, new Color(0.68f, 0.78f, 0.76f), 5, "Right", "Right", false, 0);
            Ngui.Set(sizeLabel, "mEncoding", false);
            object subLbl = Ngui.Label(Ngui.Node(name + "_S", parent, new Vector3(x0 + 40f, y - 12f, 0f)),
                font, sub, 13, new Color(0.58f, 0.66f, 0.66f), 5, "Left", "Left", false, 0);
            Ngui.Set(subLbl, "mEncoding", false);
            Ngui.Set(subLbl, "mWidth", Mathf.RoundToInt(colW - 44f));
            Ngui.Set(subLbl, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.MarkChanged(subLbl);
            return chk;
        }

        static GameObject BuildDropdownControl(Transform parent, string name, float cx, float y, float totalW, float h,
            out object valLabel, Action onOpen)
        {
            int boxW = Mathf.Max(120, Mathf.RoundToInt(totalW));
            int boxH = Mathf.Max(28, Mathf.RoundToInt(h));
            GameObject box = Ngui.Node(name, parent, new Vector3(cx, y, 0f));
            Color bgNorm = new Color(0.03f, 0.08f, 0.11f, 0.80f);
            Color bgHov = new Color(0.08f, 0.24f, 0.29f, 0.92f);
            RoundRef bgRef = UiKit.RoundSolid(box.transform, "Bg", Vector3.zero, boxW, boxH, 8, bgNorm, 4);
            RoundRef frRef = UiKit.RoundFrame(box.transform, "Fr", Vector3.zero, boxW, boxH, 8, 2, UiKit.Teal, 5);
            Ngui.Box(box, boxW, boxH, btnStyle != null && btnStyle.Trigger);
            Ngui.Click(box, delegate
            {
                BlurInputs();
                if (onOpen != null) onOpen();
            });
            UiKit.AddRoundHover(box, bgRef, bgNorm, bgHov, frRef, UiKit.Teal, UiKit.TealBright);

            valLabel = Ngui.Label(Ngui.Node("Lbl", box.transform, new Vector3(-boxW * 0.5f + 14f, 0f, 0f)),
                font, "", 16, Color.white, 6, "Left", "Left", false, 0);
            Ngui.Set(valLabel, "mEncoding", false);
            Ngui.Set(valLabel, "mWidth", Math.Max(60, boxW - 44));
            Ngui.Set(valLabel, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.MarkChanged(valLabel);

            Ngui.Label(Ngui.Node("Arrow", box.transform, new Vector3(boxW * 0.5f - 18f, 0f, 0f)),
                font, "▼", 13, UiKit.Gold, 6, "Center", "Center", false, 0);
            return box;
        }

        static void OpenCategoryDropdown(float anchorCx, float anchorBottomY, float width)
        {
            List<DropdownItem> items = new List<DropdownItem>(BugReportCore.Categories.Length);
            for (int i = 0; i < BugReportCore.Categories.Length; i++)
            {
                BugCategoryDef c = BugReportCore.Categories[i];
                DropdownItem it = new DropdownItem();
                it.Text = c.DisplayName;
                it.Badge = c.GitHubLabel;
                it.BadgeColor = new Color(0.56f, 0.78f, 0.78f);
                items.Add(it);
            }
            OpenDropdownPopup("选择问题类型（共 " + items.Count + " 项）", anchorCx, anchorBottomY, width,
                items, state.CategoryIndex, delegate(int idx)
                {
                    state.CategoryIndex = idx;
                    InvalidateResult();
                    RefreshDynamicControls();
                });
        }

        static void OpenModDropdown(float anchorCx, float anchorBottomY, float width)
        {
            List<DropdownItem> items = new List<DropdownItem>(modChoices.Count);
            for (int i = 0; i < modChoices.Count; i++)
            {
                ModChoice c = modChoices[i];
                DropdownItem it = new DropdownItem();
                it.Text = c.DisplayName;
                if (c.IsCore)
                {
                    it.Badge = "核心 · " + c.StatusCn;
                    it.BadgeColor = UiKit.Gold;
                }
                else if (string.Equals(c.Origin, "third_party", StringComparison.OrdinalIgnoreCase))
                {
                    it.Badge = "三方 · " + c.StatusCn;
                    it.BadgeColor = UiKit.TealBright;
                }
                else if (c.StatusCn == "运行中" || c.StatusCn == "已链接")
                {
                    it.Badge = c.StatusCn;
                    it.BadgeColor = new Color(0.45f, 0.92f, 0.52f);
                }
                else
                {
                    it.Badge = c.StatusCn;
                    it.BadgeColor = new Color(0.60f, 0.66f, 0.66f);
                }
                items.Add(it);
            }
            OpenDropdownPopup("选择关联 Mod（共 " + items.Count + " 项 · 支持滚轮滑动）", anchorCx, anchorBottomY, width,
                items, modChoiceIdx, delegate(int idx)
                {
                    modChoiceIdx = idx;
                    ApplySelectedModChoice();
                    InvalidateResult();
                    RefreshDynamicControls();
                });
        }

        static void OpenSaveDropdown(float anchorCx, float anchorBottomY, float width)
        {
            if (saveChoices.Count == 0)
            {
                SetStatus(2, "未检测到可用存档槽，请先在游戏内保存或点击「刷新」");
                return;
            }
            List<DropdownItem> items = new List<DropdownItem>(saveChoices.Count);
            for (int i = 0; i < saveChoices.Count; i++)
            {
                SaveSlotEntry s = saveChoices[i];
                DropdownItem it = new DropdownItem();
                it.Text = string.IsNullOrEmpty(s.ShortLabel) ? s.DisplayLabel : s.ShortLabel;
                if (s.IsLiveSnapshot)
                {
                    it.Badge = !string.IsNullOrEmpty(s.RealTimeText) ? ("临时快照 · " + s.RealTimeText) : "临时快照";
                    it.BadgeColor = UiKit.Gold;
                }
                else
                {
                    it.Badge = (!string.IsNullOrEmpty(s.RealTimeText) ? (s.RealTimeText + " · ") : "") +
                        BugReportCore.FormatSize(s.EstimatedBytes);
                    it.BadgeColor = new Color(0.56f, 0.80f, 0.78f);
                }
                items.Add(it);
            }
            OpenDropdownPopup("选择原始存档槽（共 " + items.Count + " 项 · 含存档真实时间 · 支持滚轮）", anchorCx, anchorBottomY,
                Mathf.Max(width, 660f * F), items, saveChoiceIdx, delegate(int idx)
                {
                    saveChoiceIdx = idx;
                    ApplySelectedSaveChoice();
                    InvalidateResult();
                    RefreshDynamicControls();
                    if (!state.IncludeRawSave)
                        SetStatus(0, "已选定存档槽（勾选上方「原始存档文件」复选框后才纳入打包）。");
                });
        }

        static void OpenDropdownPopup(string title, float anchorCx, float anchorBottomY, float width,
            IList<DropdownItem> items, int selectedIdx, Action<int> onPick)
        {
            CloseDropdownModal();
            if (root == null || items == null || items.Count == 0) return;

            int prevOff = Ngui.DepthOffset;
            try
            {
                dropdownModal = Ngui.Node("FeedbackDropdown", root.transform, Vector3.zero);
                Ngui.Panel(dropdownModal, DepthBase + 38);
                Ngui.DepthOffset = DepthBase + 38;

                GameObject bg = Ngui.Node("Mask", dropdownModal.transform, Vector3.zero);
                UiKit.Solid(bg, new Color(0f, 0f, 0f, 0.36f), (int)Wd, (int)Hd, 0);
                Ngui.Box(bg, Wd, Hd, btnStyle != null && btnStyle.Trigger);
                Ngui.Click(bg, delegate { CloseDropdownModal(); });

                float rowH = 38f;
                float headerH = 36f;
                float padV = 10f;
                int visibleRows = Math.Min(items.Count, 9);
                int popW = Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(width, 420f * F)), 340, Mathf.RoundToInt(Wd - 48f));
                int popH = Mathf.Min(Mathf.RoundToInt(headerH + visibleRows * rowH + padV * 2f), Mathf.RoundToInt(Hd - 48f));

                float minCx = -Wd * 0.5f + 24f + popW * 0.5f;
                float maxCx = Wd * 0.5f - 24f - popW * 0.5f;
                float popCx = Mathf.Clamp(anchorCx, minCx, maxCx);

                float minCy = -Hd * 0.5f + 24f + popH * 0.5f;
                float maxCy = Hd * 0.5f - 24f - popH * 0.5f;
                float popCy = Mathf.Clamp(anchorBottomY - 4f - popH * 0.5f, minCy, maxCy);

                GameObject panel = Ngui.Node("Panel", dropdownModal.transform, new Vector3(popCx, popCy, 0f));
                UiKit.RoundSolid(panel.transform, "Fill", Vector3.zero, popW, popH, 12, new Color(0.03f, 0.065f, 0.085f, 0.98f), 1);
                UiKit.RoundFrame(panel.transform, "Fr", Vector3.zero, popW, popH, 12, 2, UiKit.TealBright, 3);

                // 吸收集体区域点击防误点背面遮罩关闭
                Ngui.Box(panel, popW, popH, btnStyle != null && btnStyle.Trigger);
                Ngui.Click(panel, delegate { });

                float headY = popH * 0.5f - headerH * 0.5f - 2f;
                UiKit.RoundSolid(panel.transform, "HeadBg", new Vector3(0f, headY, 0f), popW - 8, (int)headerH - 2, 9,
                    new Color(0.05f, 0.16f, 0.19f, 0.72f), 2);
                object headLbl = Ngui.Label(Ngui.Node("Title", panel.transform, new Vector3(-popW * 0.5f + 16f, headY, 0f)),
                    font, title, 15, UiKit.Gold, 5, "Left", "Left", false, 0);
                Ngui.Set(headLbl, "mEncoding", false);

                UiKit.GhostButton(panel.transform, "BtnDropCloseX", new Vector3(popW * 0.5f - 22f, headY, 0f),
                    26, 26, "×", 17, new Color(0.68f, 0.28f, 0.26f, 0.9f), Color.white,
                    delegate { CloseDropdownModal(); }, font, btnStyle);

                float areaW = popW - 14f;
                float areaH = popH - headerH - padV * 2f;
                GameObject scrollContent;
                GameObject area = UiKit.ScrollArea(panel.transform, "DropScroll", 0f, -headerH * 0.5f, areaW, areaH,
                    DepthBase + 39, btnStyle, out scrollContent);

                float maxY = 0f;
                ScrollBarRef sbar = UiKit.AttachScrollBar(area, scrollContent, areaW, areaH, btnStyle, delegate { return maxY; });
                Action<GameObject> wireRowScroll = delegate(GameObject targetNode)
                {
                    Ngui.DragWire(targetNode, delegate(GameObject g, Vector2 d)
                    {
                        UiKit.ScrollBy(scrollContent, d.y, maxY);
                        sbar.Sync(scrollContent.transform.localPosition.y, maxY);
                    });
                    Ngui.Scroll(targetNode, delegate(GameObject g, float d)
                    {
                        UiKit.ScrollBy(scrollContent, -d * 300f, maxY);
                        sbar.Sync(scrollContent.transform.localPosition.y, maxY);
                    });
                };
                wireRowScroll(area);

                float rowW = areaW - 34f;
                int maxBadgeLen = 0;
                for (int i = 0; i < items.Count; i++)
                    if (items[i].Badge != null && items[i].Badge.Length > maxBadgeLen)
                        maxBadgeLen = items[i].Badge.Length;
                int badgeReserve = maxBadgeLen == 0 ? 16 : Mathf.Clamp(maxBadgeLen * 9 + 26, 110, 250);

                float y = areaH * 0.5f - rowH * 0.5f;
                for (int i = 0; i < items.Count; i++)
                {
                    DropdownItem it = items[i];
                    bool isSel = (i == selectedIdx);
                    int captured = i;

                    GameObject row = Ngui.Node("Item" + i, scrollContent.transform, new Vector3(-8f, y, 0f));
                    Color rowBgNorm = isSel
                        ? new Color(0.11f, 0.34f, 0.38f, 0.68f)
                        : ((i & 1) == 0 ? new Color(0.03f, 0.08f, 0.11f, 0.42f) : new Color(0f, 0f, 0f, 0f));
                    Color rowBgHov = new Color(0.12f, 0.36f, 0.42f, 0.80f);

                    RoundRef rowBg = UiKit.RoundSolid(row.transform, "Bg", Vector3.zero, (int)rowW, (int)(rowH - 4f), 6, rowBgNorm, 1);
                    if (isSel)
                    {
                        UiKit.Solid(Ngui.Node("Accent", row.transform, new Vector3(-rowW * 0.5f + 3f, 0f, 0f)),
                            UiKit.Gold, 4, (int)(rowH - 10f), 2);
                    }

                    object lbl = Ngui.Label(Ngui.Node("Lbl", row.transform, new Vector3(-rowW * 0.5f + 16f, 0f, 0f)),
                        font, it.Text ?? "", 15, isSel ? UiKit.Gold : Color.white, 4, "Left", "Left", false, 0);
                    Ngui.Set(lbl, "mEncoding", false);
                    Ngui.Set(lbl, "mWidth", Mathf.Max(100, (int)(rowW - badgeReserve - 20f)));
                    Ngui.Set(lbl, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
                    Ngui.MarkChanged(lbl);

                    if (!string.IsNullOrEmpty(it.Badge))
                    {
                        object bLbl = Ngui.Label(Ngui.Node("Badge", row.transform, new Vector3(rowW * 0.5f - 12f, 0f, 0f)),
                            font, it.Badge, 13, it.BadgeColor, 4, "Right", "Right", false, 0);
                        Ngui.Set(bLbl, "mEncoding", false);
                    }

                    Ngui.Box(row, rowW, rowH - 2f, btnStyle != null && btnStyle.Trigger);
                    Ngui.Click(row, delegate
                    {
                        CloseDropdownModal();
                        if (onPick != null) onPick(captured);
                    });
                    UiKit.AddRoundHover(row, rowBg, rowBgNorm, rowBgHov, null, Color.clear, Color.clear);
                    wireRowScroll(row);

                    y -= rowH;
                }

                float totalH = items.Count * rowH + 6f;
                maxY = Mathf.Max(0f, totalH - areaH);
                float initY = Mathf.Clamp(selectedIdx * rowH - areaH * 0.35f, 0f, maxY);
                UiKit.SetScroll(scrollContent, initY, maxY);
                sbar.Sync(initY, maxY);

                Ngui.CleanHandlers();
            }
            finally
            {
                Ngui.DepthOffset = prevOff;
            }
        }

        static void CloseDropdownModal()
        {
            if (dropdownModal != null)
            {
                dropdownModal.SetActive(false);
                dropdownModal.transform.parent = null;
                UnityEngine.Object.Destroy(dropdownModal);
                dropdownModal = null;
                Ngui.CleanHandlers();
            }
        }

        static void BuildFooter(Transform parent, float leftEdge, float rightEdge, int dlgW, float divBotY, float sf, float sv)
        {
            float footY = divBotY - 38f * sv;

            statusDot = UiKit.Circle(Ngui.Node("FbDot", parent, new Vector3(leftEdge + 8f, footY, 0f)), UiKit.TealBright, 10, 5);
            statusLbl = Ngui.Label(Ngui.Node("FbLbl", parent, new Vector3(leftEdge + 24f, footY, 0f)),
                font, "", 15, new Color(0.92f, 0.90f, 0.74f), 5, "Left", "Left", false, 0);
            Ngui.Set(statusLbl, "mEncoding", false);
            Ngui.Set(statusLbl, "mWidth", Mathf.Max(220, Mathf.RoundToInt(dlgW * 0.44f)));
            Ngui.Set(statusLbl, "mHeight", 42);
            Ngui.Set(statusLbl, "mMaxLineCount", 2);
            Ngui.Set(statusLbl, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.MarkChanged(statusLbl);

            // 打包前操作组
            footerPreObj = Ngui.Node("FooterPre", parent, Vector3.zero);
            int clsW = Mathf.RoundToInt(92f * sf);
            int packW = Mathf.RoundToInt(180f * sf);
            int copyW = Mathf.RoundToInt(160f * sf);
            float curR = rightEdge;

            UiKit.GhostButton(footerPreObj.transform, "BtnFbClose", new Vector3(curR - clsW * 0.5f, footY, 0f),
                clsW, 40, "关闭", 17, UiKit.Teal, Color.white, delegate { if (!packingBusy) Close(); }, font, btnStyle);
            curR -= clsW + 10f * sf;

            btnPackActive = UiKit.GreenButton(footerPreObj.transform, "BtnPackGo", new Vector3(curR - packW * 0.5f, footY, 0f),
                packW, 40, "生成本地诊断包", 17, delegate { StartPack(); }, font, btnStyle);
            btnPackDisabled = UiKit.GhostButton(footerPreObj.transform, "BtnPackLocked", new Vector3(curR - packW * 0.5f, footY, 0f),
                packW, 40, "需先勾选授权", 16, new Color(0.28f, 0.32f, 0.32f, 0.7f), new Color(0.55f, 0.58f, 0.56f),
                delegate { SetStatus(2, "请先勾选右侧最下方的「授权在本地生成诊断压缩包」"); }, font, btnStyle);
            curR -= packW + 10f * sf;

            UiKit.GhostButton(footerPreObj.transform, "BtnCopyOnly", new Vector3(curR - copyW * 0.5f, footY, 0f),
                copyW, 40, "仅复制 Issue 模板", 16, UiKit.Teal, Color.white, delegate { CopyTemplateOnly(); }, font, btnStyle);

            // 打包成功 2 步引导操作组
            footerPostObj = Ngui.Node("FooterPost", parent, Vector3.zero);
            int pClsW = Mathf.RoundToInt(82f * sf);
            int pCopyW = Mathf.RoundToInt(136f * sf);
            int pDirW = Mathf.RoundToInt(160f * sf);
            int pGhW = Mathf.RoundToInt(208f * sf);
            float pR = rightEdge;

            UiKit.GhostButton(footerPostObj.transform, "BtnPostClose", new Vector3(pR - pClsW * 0.5f, footY, 0f),
                pClsW, 40, "关闭", 17, UiKit.Teal, Color.white, delegate { Close(); }, font, btnStyle);
            pR -= pClsW + 8f * sf;

            UiKit.GhostButton(footerPostObj.transform, "BtnPostRecopy", new Vector3(pR - pCopyW * 0.5f, footY, 0f),
                pCopyW, 40, "重新复制模板", 15, UiKit.Teal, Color.white,
                delegate
                {
                    if (lastResult != null && !string.IsNullOrEmpty(lastResult.IssueMarkdown))
                    {
                        bool ok = FeedbackHelper.SetClipboardText(lastResult.IssueMarkdown);
                        SetStatus(ok ? 1 : 3, ok ? "已重新复制完整 Issue Markdown 到剪贴板！" : "写入剪贴板失败");
                    }
                }, font, btnStyle);
            pR -= pCopyW + 8f * sf;

            UiKit.GhostButton(footerPostObj.transform, "BtnPostOpenDir", new Vector3(pR - pDirW * 0.5f, footY, 0f),
                pDirW, 40, "② 打开压缩包目录", 15, UiKit.TealBright, UiKit.Gold,
                delegate
                {
                    string err = null;
                    if (lastResult == null || !FeedbackHelper.RevealInExplorer(lastResult.ZipPath, out err))
                        SetStatus(3, "打开目录失败：" + (err ?? "未找到压缩包"));
                }, font, btnStyle);
            pR -= pDirW + 8f * sf;

            UiKit.GreenButton(footerPostObj.transform, "BtnPostGitHub", new Vector3(pR - pGhW * 0.5f, footY, 0f),
                pGhW, 40, "① 打开 GitHub 提交 ↗", 16,
                delegate
                {
                    if (lastResult == null) return;
                    FeedbackHelper.SetClipboardText(lastResult.IssueMarkdown ?? "");
                    string err;
                    if (!FeedbackHelper.OpenUrl(lastResult.GitHubUrl, true, out err))
                        SetStatus(3, "打开浏览器失败：" + (err ?? ""));
                    else
                        SetStatus(1, "已打开 GitHub 页面，按 Ctrl+V 粘贴剪贴板模板并拖入 .zip 即可。");
                }, font, btnStyle);
        }

        // ---------------------------------------------------------------- 状态刷新与输入同步

        static void RefreshDynamicControls()
        {
            if (root == null) return;

            BugCategoryDef cat = BugReportCore.GetCategory(state.CategoryIndex);
            if (catLabel != null) Ngui.SetText(catLabel, cat.DisplayName);
            if (modLabel != null) Ngui.SetText(modLabel, state.ModDisplayName ?? "全部 / 框架通用");

            bool isThird = string.Equals(state.ModOrigin, "third_party", StringComparison.OrdinalIgnoreCase);
            if (thirdPartyRow != null) thirdPartyRow.SetActive(isThird);
            if (isThird && thirdPartyLabel != null)
            {
                string au = string.IsNullOrEmpty(state.ModAuthor) ? "未知" : state.ModAuthor;
                Ngui.SetText(thirdPartyLabel, "当前为三方 Mod（作者：" + au + "），Mod 自身逻辑问题建议优先反馈给原作者");
                if (btnThirdPartyUrl != null)
                    btnThirdPartyUrl.SetActive(BugReportCore.IsSafeExternalUrl(state.ModHomepage, false));
            }

            UiKit.SetCheck(chkEnv, state.IncludeEnv);
            UiKit.SetCheck(chkCfg, state.IncludeConfigs);
            UiKit.SetCheck(chkLog, state.IncludeLogs);
            UiKit.SetCheck(chkState, state.IncludeStateSummary);
            UiKit.SetCheck(chkShot, state.IncludeScreenshot);
            UiKit.SetCheck(chkSave, state.IncludeRawSave);
            UiKit.SetCheck(chkRedact, state.RedactPrivacy);
            UiKit.SetCheck(chkAuth, state.Authorized);

            long szEnv = SumBytes("系统配置");
            long szCfg = SumBytes("Mod 配置");
            long szLog = SumBytes("运行日志");
            long szSt = SumBytes("存档状态摘要");
            long szShot = SumBytes("游戏截图") + SumBytes("附加图片");
            long szSave = SumBytes("原始存档(.Save)");

            SetSizeLabel(lblSizeEnv, state.IncludeEnv, szEnv);
            SetSizeLabel(lblSizeCfg, state.IncludeConfigs, szCfg);
            SetSizeLabel(lblSizeLog, state.IncludeLogs, szLog);
            SetSizeLabel(lblSizeState, state.IncludeStateSummary, szSt);
            SetSizeLabel(lblSizeShot, state.IncludeScreenshot, szShot);
            SetSizeLabel(lblSizeSave, state.IncludeRawSave, szSave);

            bool hasImg = !BugReportCore.IsBlank(state.AttachedImagePath) && File.Exists(state.AttachedImagePath);
            if (btnClearImg != null) btnClearImg.SetActive(hasImg);
            if (lblImgName != null)
            {
                Ngui.SetText(lblImgName, hasImg ? ("已附加：" + Path.GetFileName(state.AttachedImagePath)) : "");
            }

            if (saveSlotLabel != null) Ngui.SetText(saveSlotLabel, state.SelectedSaveLabel ?? "无可用存档");
            if (saveHintLabel != null)
            {
                string hint = liveSaveUnavailableReason == null
                    ? "当前可生成临时内存快照（仅写入诊断包，绝不修改或覆盖任何真实存档）"
                    : ("临时快照不可用（" + liveSaveUnavailableReason + "），当前从已有存档只读读取");
                Ngui.SetText(saveHintLabel, hint);
                Ngui.SetColor(saveHintLabel, liveSaveUnavailableReason == null
                    ? new Color(0.45f, 0.90f, 0.56f) : new Color(0.86f, 0.78f, 0.48f));
            }
            if (savePickerBox != null)
            {
                savePickerBox.transform.localScale = state.IncludeRawSave ? Vector3.one : new Vector3(0.98f, 0.98f, 1f);
            }

            UpdatePreviewButtonText();
            UpdateFooterMode();
        }

        static void UpdatePreviewButtonText()
        {
            if (lblPreviewBtn == null) return;
            long total = 0;
            for (int i = 0; i < previewSpecs.Count; i++) total += previewSpecs[i].EstimatedBytes;
            Ngui.SetText(lblPreviewBtn,
                "预览待打包文件清单（共 " + previewSpecs.Count + " 项 · 约 " + BugReportCore.FormatSize(total) + "）");
        }

        static void UpdateFooterMode()
        {
            bool packed = lastResult != null && lastResult.Ok;
            if (footerPreObj != null) footerPreObj.SetActive(!packed);
            if (footerPostObj != null) footerPostObj.SetActive(packed);
            if (!packed)
            {
                if (btnPackActive != null) btnPackActive.SetActive(state.Authorized);
                if (btnPackDisabled != null) btnPackDisabled.SetActive(!state.Authorized);
            }
        }

        static void SetSizeLabel(object lbl, bool on, long bytes)
        {
            if (lbl == null) return;
            Ngui.SetText(lbl, on ? ("~" + BugReportCore.FormatSize(bytes)) : "不打包");
            Ngui.SetColor(lbl, on ? new Color(0.46f, 0.88f, 0.78f) : new Color(0.50f, 0.54f, 0.54f));
        }

        static long SumBytes(string catCn)
        {
            long sum = 0;
            for (int i = 0; i < previewSpecs.Count; i++)
                if (previewSpecs[i].CategoryCn == catCn) sum += previewSpecs[i].EstimatedBytes;
            return sum;
        }

        static void SyncInputFields()
        {
            try
            {
                string tCur = (Ngui.Get(titleInput, "value") as string) ?? "";
                if (!string.Equals(tCur, state.Title, StringComparison.Ordinal))
                {
                    state.Title = tCur;
                    if (lastResult != null) InvalidateResult();
                }
                string dCur = (Ngui.Get(descInput, "value") as string) ?? "";
                if (!string.Equals(dCur, state.Description, StringComparison.Ordinal))
                {
                    state.Description = dCur;
                    if (lastResult != null) InvalidateResult();
                }
            }
            catch { }

            UpdatePlaceholder(titlePhLbl, state.Title, titleInput);
            UpdatePlaceholder(descPhLbl, state.Description, descInput);
        }

        static void SetInputStrings(string title, string desc)
        {
            state.Title = title ?? "";
            state.Description = desc ?? "";
            try
            {
                if (titleInput != null) Ngui.Set(titleInput, "value", state.Title);
                if (descInput != null) Ngui.Set(descInput, "value", state.Description);
                if (titleValLbl != null) Ngui.SetText(titleValLbl, state.Title);
                if (descValLbl != null) Ngui.SetText(descValLbl, state.Description);
            }
            catch { }
            UpdatePlaceholder(titlePhLbl, state.Title, titleInput);
            UpdatePlaceholder(descPhLbl, state.Description, descInput);
        }

        static void UpdatePlaceholder(object phLbl, string val, object inp)
        {
            Component c = phLbl as Component;
            if (c == null) return;
            bool focused = false;
            try
            {
                Type it = Ngui.T("UIInput");
                System.Reflection.FieldInfo sf = it != null ? it.GetField("selection",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static) : null;
                focused = sf != null && object.ReferenceEquals(sf.GetValue(null), inp);
            }
            catch { }
            bool show = string.IsNullOrEmpty(val) && !focused;
            if (c.gameObject.activeSelf != show) c.gameObject.SetActive(show);
        }

        static void BlurInputs()
        {
            try
            {
                if (titleInput != null) Ngui.Set(titleInput, "isSelected", false);
                if (descInput != null) Ngui.Set(descInput, "isSelected", false);
            }
            catch { }
        }

        static void SetStatus(int kind, string msg)
        {
            statusKind = kind;
            statusText = msg ?? "";
            if (statusLbl != null) Ngui.SetText(statusLbl, statusText);
            if (statusDot != null)
            {
                Color c = UiKit.TealBright;
                if (kind == 1) c = new Color(0.42f, 0.94f, 0.54f, 1f);
                else if (kind == 2) c = new Color(0.96f, 0.80f, 0.36f, 1f);
                else if (kind == 3) c = new Color(0.98f, 0.36f, 0.32f, 1f);
                Ngui.SetColor(statusDot, c);
            }
            if (statusLbl != null)
            {
                Color tc = new Color(0.90f, 0.90f, 0.76f);
                if (kind == 1) tc = new Color(0.76f, 0.96f, 0.82f);
                else if (kind == 2) tc = new Color(0.98f, 0.88f, 0.62f);
                else if (kind == 3) tc = new Color(0.98f, 0.72f, 0.70f);
                Ngui.SetColor(statusLbl, tc);
            }
        }

        // ---------------------------------------------------------------- 核心动作：直达 / 复制 / 打包

        static string BuildLightweightMarkdown()
        {
            SyncInputFields();
            string envBrief = state.IncludeEnv ? FeedbackCollector.BuildEnvBrief() : "";
            string modTbl = "";
            if (state.IncludeConfigs)
            {
                List<ModRecord> mods = ModRegistry.Scan();
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                sb.AppendLine("| 文件夹 | 名称 | 状态 | 优先级 |");
                sb.AppendLine("|---|---|---|---|");
                for (int i = 0; i < mods.Count; i++)
                {
                    if (!mods[i].Enabled && mods[i].Status != "missing") continue;
                    sb.Append("| `").Append(mods[i].Folder).Append("` | ").Append(mods[i].Name)
                      .Append(" | ").Append(mods[i].StatusCn).Append(" | ").Append(mods[i].Priority).AppendLine(" |");
                }
                modTbl = sb.ToString();
            }
            string gr = FeedbackCollector.GameRoot;
            string up = ""; try { up = Environment.GetEnvironmentVariable("USERPROFILE") ?? ""; } catch { }
            string un = ""; try { un = Environment.UserName ?? ""; } catch { }
            string md = BugReportCore.BuildIssueMarkdown(state, envBrief, modTbl, "", null, "", 0);
            if (state.RedactPrivacy) md = BugReportCore.RedactText(md, gr, up, un, "");
            return md;
        }

        static void DirectOpenGitHub()
        {
            string md = BuildLightweightMarkdown();
            FeedbackHelper.SetClipboardText(md);
            bool trunc;
            string url = BugReportCore.BuildGitHubIssueUrl(state, md, FeedbackCollector.BuildEnvBrief(), out trunc);
            string err;
            if (!FeedbackHelper.OpenUrl(url, true, out err))
                SetStatus(3, "打开 GitHub 失败：" + (err ?? ""));
            else
                SetStatus(1, "已打开 GitHub Issue 页面，标准模板已写入剪贴板。");
        }

        static void CopyTemplateOnly()
        {
            string md = BuildLightweightMarkdown();
            bool ok = FeedbackHelper.SetClipboardText(md);
            SetStatus(ok ? 1 : 3, ok ? "Issue 模板已复制到剪贴板！可直接粘贴到 GitHub Issue。" : "写入剪贴板失败");
        }

        static void StartPack()
        {
            if (packingBusy || FeedbackCaptureHost.IsBusy) return;
            SyncInputFields();
            if (!state.Authorized)
            {
                SetStatus(2, "请先勾选右侧下方的授权确认框");
                return;
            }
            BlurInputs();
            packingBusy = true;

            if (state.IncludeScreenshot)
            {
                SetStatus(0, "正在隐藏界面 1 帧并抓取游戏画面，同时生成诊断包…");
                bool started = FeedbackCaptureHost.StartCapture(
                    delegate { ManagerUI.SetVisibleForScreenshot(false); },
                    delegate { ManagerUI.SetVisibleForScreenshot(true); },
                    delegate(byte[] png, string capErr) { FinishPack(png, capErr); });
                if (!started)
                {
                    packingBusy = false;
                    SetStatus(2, "截屏任务忙，请稍候重试");
                }
            }
            else
            {
                FinishPack(null, null);
            }
        }

        static void FinishPack(byte[] png, string capErr)
        {
            packingBusy = false;
            if (root == null) return;

            BugPackResult res = FeedbackCollector.ExecutePack(state, png);
            if (!res.Ok)
            {
                SetStatus(3, "生成诊断包失败：" + (res.Error ?? "未知错误"));
                return;
            }

            lastResult = res;
            FeedbackHelper.SetClipboardText(res.IssueMarkdown ?? "");
            RefreshDynamicControls();

            string warnTxt = "";
            if (!string.IsNullOrEmpty(capErr)) warnTxt = "（截图异常：" + capErr + "）";
            else if (res.Warnings.Count > 0) warnTxt = "（" + res.Warnings[0] + "）";

            SetStatus(1, "✓ 已生成 " + Path.GetFileName(res.ZipPath) + " (" +
                BugReportCore.FormatSize(res.ZipBytes) + "，" + res.FileCount + " 项)，模板已复制！" + warnTxt);
            Log.Line("feedback bundle created: " + res.ZipPath + " (" + res.ZipBytes + " bytes, " + res.FileCount + " files)");
        }

        // ---------------------------------------------------------------- 待打包文件清单预览子弹窗

        static void OpenPreviewModal()
        {
            ClosePreviewModal();
            if (root == null) return;
            RefreshPreviewSpecs();

            int prevOff = Ngui.DepthOffset;
            try
            {
                previewModal = Ngui.Node("FeedbackPreviewModal", root.transform, Vector3.zero);
                Ngui.Panel(previewModal, DepthBase + 36);
                Ngui.DepthOffset = DepthBase + 36;

                GameObject bg = Ngui.Node("Bg", previewModal.transform, Vector3.zero);
                UiKit.Solid(bg, new Color(0f, 0f, 0f, 0.72f), (int)Wd, (int)Hd, 0);
                Ngui.Box(bg, Wd, Hd, btnStyle != null && btnStyle.Trigger);
                Ngui.Click(bg, delegate { ClosePreviewModal(); });

                int pw = Mathf.Clamp(Mathf.RoundToInt(980f * F), 620, Mathf.RoundToInt(Wd - 60f));
                int ph = Mathf.Clamp(Mathf.RoundToInt(680f * Hv), 440, Mathf.RoundToInt(Hd - 60f));
                GameObject box = Ngui.Node("Box", previewModal.transform, Vector3.zero);
                UiKit.RoundSolid(box.transform, "Fill", Vector3.zero, pw, ph, 14, UiKit.Ink, 1);
                UiKit.RoundFrame(box.transform, "Fr", Vector3.zero, pw, ph, 14, 2, UiKit.TealBright, 3);

                long totalEst = 0;
                for (int i = 0; i < previewSpecs.Count; i++) totalEst += previewSpecs[i].EstimatedBytes;

                UiKit.Shadow(Ngui.Label(Ngui.Node("Title", box.transform, new Vector3(0f, ph * 0.5f - 32f, 0f)),
                    font, "待打包文件清单预览（共 " + previewSpecs.Count + " 项 · 压缩前约 " + BugReportCore.FormatSize(totalEst) + "）",
                    21, UiKit.Gold, 5, "Center", "Center", false, 0));

                if (totalEst > 15L * 1024 * 1024)
                {
                    Ngui.Label(Ngui.Node("Warn", box.transform, new Vector3(0f, ph * 0.5f - 62f, 0f)),
                        font, "提示：体积接近或超过 15 MB（GitHub 单附件上限 25 MB），可取消部分大附件。",
                        15, new Color(0.98f, 0.65f, 0.45f), 5, "Center", "Center", false, 0);
                }

                float areaW = pw - 44f;
                float areaH = ph - 168f;
                GameObject scrollContent;
                GameObject area = UiKit.ScrollArea(box.transform, "PrevScroll", 0f, 2f, areaW, areaH, DepthBase + 37, btnStyle, out scrollContent);
                float maxY = 0f;
                float rowH = 32f;
                ScrollBarRef sbar = UiKit.AttachScrollBar(area, scrollContent, areaW, areaH, btnStyle, delegate { return maxY; });

                Ngui.DragWire(area, delegate(GameObject g, Vector2 d)
                {
                    UiKit.ScrollBy(scrollContent, d.y, maxY);
                    sbar.Sync(scrollContent.transform.localPosition.y, maxY);
                });
                Ngui.Scroll(area, delegate(GameObject g, float d)
                {
                    UiKit.ScrollBy(scrollContent, -d * 300f, maxY);
                    sbar.Sync(scrollContent.transform.localPosition.y, maxY);
                });
                float y = areaH * 0.5f - 18f;
                for (int i = 0; i < previewSpecs.Count; i++)
                {
                    BugFileSpec sp = previewSpecs[i];
                    GameObject row = Ngui.Node("Row" + i, scrollContent.transform, new Vector3(0f, y, 0f));
                    if ((i & 1) == 0)
                        UiKit.Solid(Ngui.Node("Bg", row.transform, Vector3.zero), new Color(0.03f, 0.08f, 0.11f, 0.42f), (int)(areaW - 26f), 28, 1);

                    object catLbl = Ngui.Label(Ngui.Node("Cat", row.transform, new Vector3(-areaW * 0.5f + 16f, 0f, 0f)),
                        font, "[" + sp.CategoryCn + "]", 14, UiKit.Gold, 3, "Left", "Left", false, 0);
                    Ngui.Set(catLbl, "mEncoding", false);

                    object pathLbl = Ngui.Label(Ngui.Node("Path", row.transform, new Vector3(-areaW * 0.5f + 136f, 0f, 0f)),
                        font, sp.ZipPath, 15, Color.white, 3, "Left", "Left", false, 0);
                    Ngui.Set(pathLbl, "mEncoding", false);
                    Ngui.Set(pathLbl, "mWidth", Mathf.Max(180, (int)(areaW - 390f)));
                    Ngui.Set(pathLbl, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
                    Ngui.MarkChanged(pathLbl);

                    string rightTxt = BugReportCore.FormatSize(sp.EstimatedBytes) +
                        (!string.IsNullOrEmpty(sp.TruncatedNote) ? " · " + sp.TruncatedNote : "");
                    object szLbl = Ngui.Label(Ngui.Node("Sz", row.transform, new Vector3(areaW * 0.5f - 32f, 0f, 0f)),
                        font, rightTxt, 14, new Color(0.68f, 0.80f, 0.78f), 3, "Right", "Right", false, 0);
                    Ngui.Set(szLbl, "mEncoding", false);

                    y -= rowH;
                }
                float totalH = previewSpecs.Count * rowH + 16f;
                maxY = Mathf.Max(0f, totalH - areaH);
                sbar.Sync(0f, maxY);

                UiKit.GhostButton(box.transform, "BtnPrevClose", new Vector3(0f, -ph * 0.5f + 32f, 0f),
                    136, 36, "关闭预览", 17, UiKit.Teal, Color.white, delegate { ClosePreviewModal(); }, font, btnStyle);
                Ngui.CleanHandlers();
            }
            finally
            {
                Ngui.DepthOffset = prevOff;
            }
        }

        static void ClosePreviewModal()
        {
            if (previewModal != null)
            {
                previewModal.SetActive(false);
                previewModal.transform.parent = null;
                UnityEngine.Object.Destroy(previewModal);
                previewModal = null;
                Ngui.CleanHandlers();
            }
        }
    }
}
