# UI 构建 playbook：用户验收清单 + NGUI 踩坑手册（Common 共享）

> 来源：ModManager 内嵌管理器多轮 UI 迭代（2026-12，含 v6 圆润水墨化与交互重构）的用户反馈与实机排查实证。
> 配套共享代码：`Common\src\Ngui.cs`（反射 widget 工厂）、`Common\src\UiKit.cs`（通用圆角/原生/交互构件）。
> 风格基线见 `intel\ui-style.md`；管理器具体布局见 `Mods\ModManager\docs\design.md` §4。
> 证据截图：`Mods\ModManager\analysis\`（ui* / res* / f* / align2* / kit-* 系列；**本地-only 不入库**，见 §5）。

---

## 1. 复用方式

- `Ngui.cs` / `UiKit.cs` 位于 `Common\src`，**随每个 Mod 的 payload 一起编译**（命名空间 `WuxiaMod`），
  任何 UI Mod 直接 `using WuxiaMod;` 后调用，无需复制代码。
- `Ngui`：Type 缓存、Node/Sprite/Label/Texture/Box/Click/Press/Input、动态切图（`SetSprite`）、样式提取
  （`ReadButtonStyle`/`FindAtlas`/`FindUIFont`/`FindSettingsTexture`）、深度偏移 `DepthOffset`、
  事件 wiring（Click/Hover/Drag/Scroll）、`FindUnder`/`Forget`/`CleanHandlers`。
- `UiKit`：调色板（Teal/TealBright/Blue/Gold/Ink/CardBg/GreenOuter/GreenInner，像素采样自原设置页）、
  单白图缓存 `Solid`、`Circle`、无失真 9 宫格 SDF 圆角 `RoundSolid`/`RoundFrame`/`RoundRef`、
  96×96 超采样平滑朱砂红勾 `CheckBox`/`LockedCheckBox`/`SetCheck`、原生 `UISettingAtlas` 滑条与发光确定钮
  （`NativeSliderTrack`/`NativeConfirmButton`）、圆角 `GreenButton`/`GhostButton`、悬停辅助
  （`AddHoverTint`/`AddRoundHover`）、`Shadow`/`Crop`/`ScrollArea`/`AttachScrollBar`/`ScrollBy`/`SetScroll`/`WireScroll`/`LoadPng`。
- 新 Mod 做设置页风格界面时的最小骨架：
  1. `TryBuild` 里测设计空间（§3 P12）→ `DepthBase = 游戏最大 widget depth + 10`；
  2. 根节点挂**自己的 UIPanel**(depth=DepthBase)；背景用 `UiKit.Crop` 重组原设置纹理；
  3. 内容区 `UiKit.ScrollArea`（子面板 depth=DepthBase+2/+3），行 widget `DepthOffset=DepthBase`；
  4. 关闭 = `Object.Destroy(root)`（P10）；打开 = 重建；分辨率变化 = 销毁+原地重建（P12）。

## 2. 用户验收清单（每轮反馈沉淀，做 UI 先对着自查）

1. **入口融入原菜单**：与原菜单同一滑入动画（补间参数一致）、字体样式一致（字号/阴影/渐变/溢出）、
   槽位顺序合理（如"系统设定之下"），不得静态弹出或字体突兀。
2. **打开新界面要关闭原菜单**，走游戏自己的关闭路径（状态一致），不得叠在原菜单上。
3. **主界面参考原设置页的逻辑与布局**，并**充满窗口**（不是居中小窗）。
4. **控件间隔合理、互不重叠**（底栏按钮、反馈文本、标题与控件之间都要留隙）。
5. **标题行距**：分区标题距顶线半行；标题与首行内容之间不留宽空带；首行与邻列对应行平齐。
6. **列表/配置内容区可滑动**（拖拽+滚轮），为以后新增 Mod/配置键扩容，不做死分页。
7. **对齐与分区**：列内控件逐行同列；左右分区明确；介绍文本该换行就换行，不挤行。
8. **悬停/选中态与游戏一致**：选中圈跟随槽位（含插入档板），微移手感一致。
9. **多分辨率正常**：16:9 各档 + 5:4 / 16:10 / 4:3 / 21:9 均满屏、控件可达、无出屏。
10. **左对齐文本共用一条左缘**（元数据/键名/日志），不出现竖直空条；首字不被裁剪淡出。
11. **初入默认选中首项**并加载对应内容页（含高亮）。
12. **日志左对齐**、整段可滚动（超长日志必须分块防 65k 顶点空白，且打开自动滚至最新行，操作钮固定在滚动区外）。
13. **圆润柔和、告别生硬直角与锯齿位图**：卡片、按钮、行高亮、徽章、输入框、弹窗统一用 `UiKit.RoundSolid`/`RoundFrame` 圆角体系，状态/脏值点用 `UiKit.Circle`；小图标（如复选框红勾）用 2.4x 超采样 SDF 绘制，兼顾水墨朱砂质感与抗锯齿清晰度。
14. **清晰的信息层级与上下文显隐**：分隔横线置于标题与工具钮下方（绝不穿字压钮）；左右双栏用中缝细竖线区分；多视图用顶部 Tab 切换；按对象类型隐藏无意义按钮；受保护核心项前后端同步锁定，UI 明确呈锁定不可点态（不留假按钮再弹报错）。
15. **完整交互反馈与滚动连续性**：一切可点控件均有 Hover 提亮，列表支持整行点击与强选中指示（底衬 + 左侧金色胶囊竖条）；可滚动区必带可视可拖拽滚动条；改配置/调顺序优先**原地刷新**或保位重建，绝不每次点击弹回顶部；偏离默认值的配置用脏值圆点与重置按钮高/低对比态一眼区分。
16. **控件自解释与树状层级**：子选项（`└` 前缀）渲染层自动缩进并配细竖引导线；枚举项带 `◀ ▶` 双向切；数值滑条支持直接点击与拖拽定位；颜色项旁附实时色块预览。

## 3. 踩坑手册（现象 → 根因 → 正解）

**P1 深度排序**：游戏所有 form 共用 UI Root 的单一 UIPanel，按 widget `mDepth` 排序；
独立 panel/renderQueue 技巧无效。正解：`Ngui.DepthOffset = 全场最大 mDepth + 10`。
但管理器根级 widget **不要**挂进游戏共享 panel（旧几何会残留进共享 batch）——根挂自己的
UIPanel，draw call 随根销毁。子面板（滚动区）depth=DepthBase+2/+3。

**P2 transform ≠ 渲染位置**：widget 渲染位置 = transform + 自身 UIRect anchors/pivot 偏移
（游戏木牌靠 pivot 错落排布）。读 localPosition/补间 mid 值都不可靠。正解：插入槽位时复制
锚点 widget 的 `mPivot/mWidth/mHeight/四锚点` 与 SelectLbl 偏移，在补间 `to` 空间定位；
碰撞体中心按 pivot 补偿（Left→+w/2 等）。

**P3 worldCorners 陷阱**：`worldCorners` 是世界单位（UI Root 带 \~0.0018 微缩放）；
`TransformDirection` **忽略 scale**。正解：先 `InverseTransformPoint` 转 local 再按设计单位步进；
未处理 widget 的 corners 为零，boot 期（Group inactive）不要取值。

**P4 补间同步**：菜单滑入 = TweenPosition(from y=257, delay 0.2, duration 0.6, Linear, Once,
ignoreTimeScale)；`SystemOpen` 只重置游戏自己的按钮。自定义入口需要在 Group 激活边沿自行
`ResetToBeginning()+PlayForward()`，否则不同步或静态弹出。

**P5 悬停选中圈**：`UISystem.BtnSystemBaseOnHover` 按每个 SelectLogo **自身的
SelectBtn.m_iIndex** 匹配固定槽位（并给悬停木牌 ±5x 微移）；`Control.GameObject` 是**属性**不是字段。
木牌下移后必须把 index≥3 的标记同步下移；自定义档板克隆**对应槽位**的标记（各槽 pivot 不同，
克隆 index0 会偏左上半行），接 onHover 显隐+微移。REPL `mgr hover entry|game<N> 0|1` 可无鼠标验证。
**克隆标记的复位坑**：UICamera 在 Group 失活时**不补发 hover-leave**，clone 的 activeSelf=true
会保留到下次 SystemOpen（游戏只重置自己的 SelectLogo 列表，IL 逐个 SetActive(false)）→
红圈常显。正解：① Open() 里立即隐藏 clone；② Group 每次 inactive→active 边沿（SyncEntryTween）
再隐藏一次，镜像 SystemOpen 的复位语义。实证：hover2-01（重开无圈）/hover2-02（悬停有圈）。

**P6 Clipping 枚举位置**：本 NGUI build 的 Clipping 枚举挂在 **UIDrawCall** 下（非 UIPanel 嵌套）。
正解：从 `mClipping` 字段的 FieldType 解析枚举；直接设字段不触发重建，走 `clipping` 属性 setter。

**P7 软裁剪吃首字**：SoftClip 的 mClipSoftness 会在裁剪边缘淡出贴边文本。正解：软边 12、
文本内边距 ≥40；同列所有左对齐文本统一左缘 = 区域左+40（键名/日志/元数据一致，消除空条）。

**P8 滚动三坑**：① 偏移符号/钳制：s∈[0, max(0, 内容高-区高)]，**s 正=向下滚**（写反则永远滚不到底）；
② 拖拽 onDrag 同向、滚轮 onScroll 反向×300；③ UICamera 把 drag/scroll 发给**指针下的碰撞体**——
行控件必须 `UiKit.WireScroll` 转发到所属滚动区，否则"指针在控件上就滚不动"。边界变化后重新钳制当前位置。

**P9 UILabel**：原始文本（日志/反馈）设 `mEncoding=false`，否则 `[00FF00]` 等被当内联颜色码；
多行左对齐用 **TopLeft pivot + Left**（Center pivot 会居中）；长文本 ShrinkContent 防越界；
原生观感复制 `UiKit.Shadow`（Shadow(2,3) + 白→(0.82,0.796,0.678) 渐变）。

**P10  teardown**：关闭 = `Object.Destroy(活跃根)`，NGUI 原生 OnDisable/OnDestroy 清理 widget 与
draw call。`SetActive(false)` 会留旧几何；**手动 kill draw call / strip widget /
RebuildAllDrawCalls 全游戏面板会干扰游戏电影/淡入状态**（片头重播、快照残留、游戏文本消失）——已验证有害，禁止。

**P11 FormClose 时机**：仅在系统菜单确实打开（Group.activeSelf）时调 `UISystem.FormClose`；
从标题空跑会触发游戏过场淡入并阻塞输入。

**P12 分辨率**：UIRoot=Constrained(1920×1080, minH1080, maxH1536, fit both) → 非 16:9 露出更多设计单位
（1280×1024→1920×1536；1024×768→1920×1440；2560×1080→2560×1080）。正解：用 UI 相机
`ppu = Screen.height/(2*orthoSize)`、`dpp = 1/(ppu*root.lossyScale.x)` 实测 Wd/Hd；布局参数化
F=Wd/1920、K=ClipW/920、Hv=Hd/1080；分辨率变化 → Destroy+**原地重建（保持打开）**。
游戏侧：切分辨率可能重播片头电影覆盖层（盖住一切 UI，按键跳过）——属游戏行为，文档告知即可。

**P13 draw call 归属**：UIDrawCall 的 GameObject 挂在**场景根**（parent=null），不随 panel 节点隐藏；
排查残留用 `mgr dcdump`（active/renderQueue/verts/chain）而不是猜。

**P14 截图时机**：游戏淡入/过场持续数秒，+2s 截图可能拍到覆盖层而非界面；等 settle（+3\~6s）或多拍几张再下结论。

**P15 编译约束**：payload 用 csc v3.5（C# 3.0：无插值串、无 `?.`、无可选参数；`??` 可用，Common 源码已在用）；只引用 UnityEngine；
NGUI 全反射（`Ngui.T/Set/Get`）。Common 源码改动后**所有 Mod payload 都要重编**。

**P16 验证通道**：合成点击受前台抢占不可靠 → REPL `mgr uiclick <路径>`、`call <Layer> <Method>`；
构件状态 `mgr uidbg <名>[#occ] [depth]`；分辨率 `mgr res/uiinfo`；滚动 `mgr scroll`；悬停 `mgr hover`；
世界暂停/门控 `mgr world`（m_bCFormOpen + 表单名列表 + WorldTime 时钟）。

**P17 世界暂停与点击透传（大地图必读）**：游戏世界时钟 `TOD_Time.Update` 与地图点击
`NpcCollider.ClickToMove` 都在 `GameGlobal.m_bCFormOpen==true` 时早退——这就是"设置打开时
时间暂停、点击不透传"的全部机制（IL：ilall-TOD_Time Update IL_002D、ilall-NpcCollider
ClickToMove IL_0015）。原生表单打开时置 true 并把自身名字注册进
`PlayerStatus.m_Instance.m_strcFormName`（ESC 的 `EscCloseOneForm` 按名字 dispatch），
关闭时置 false 并除名。**Mod 全屏面板必须遵守同一契约**：
- Open：`m_bCFormOpen=true` + 注册名字（若先关原菜单，注意 FormClose 会清 flag，须在其后再置 true）；
- Close：除名 + 按"列表是否仍非空"决定 flag（别无条件 false，避免关掉别人开的表单的暂停）；
- 打开期间每帧 self-heal（原生 FormClose / 场景加载可能清 flag 或列表）；
- ESC 自己关自己，且**延迟一帧**执行：同帧 PlayerStatus.Update 也响应 ESC，若名字先被移除
  它会走"列表空→开系统菜单"分支；注册名字本身让 EscCloseOneForm 对未知名字 no-op，
  从而 ESC 不会穿透去开系统菜单；
- 只设 flag 不注册名字 → ESC 会穿透开菜单；只注册名字不设 flag → 时间不暂停、点击透传。
实证：大地图读档后 open 期间 hour 冻结（8.612856→8.612856）、close 后恢复走动；
截图 `ModManager\analysis\pause-02/03-bigmap-panel.png`。

**P18 父节点 `alpha=0` 透传致子文本隐身**：给按钮/Tab 父节点直接挂 `Color(0,0,0,0)` 的 `UITexture`
做透明 Hover 底时，子 `UILabel` 会完全隐身。根因：NGUI 按层级累乘 `finalAlpha = parent.finalAlpha * mColor.a`。
正解：透明/可变色底衬必须挂在**同级独立子节点 `Bg`** 上，绝不挂在文字的父节点上。

**P19 单 `UILabel` 超 Unity 65,535 顶点硬上限导致整页空白**：200 行长日志（\~3 万字）塞进一个
`UILabel` 时，右侧整页渲染空白且无任何 C# 异常。根因：每字 4 顶点，Unity 4.6 单 `Mesh` 上限 65,535 顶点
（约 1.6 万字符），超限后 `UIDrawCall` 网格被静默丢弃。正解：长文本按**每块 ≤ 18\~20 行且 ≤ 2200 字符**
拆为多个 `UILabel`，每帧由 `mHeight` 顺次动态排布并更新 `maxY`。

**P20 `UISprite` / `UITexture` 动态切图必须走属性 setter**：
- `UISprite` 直接 `Ngui.Set(spr, "mSpriteName", ...)` 只写私有字段，不清空 `mSprite` 缓存，画面不更新；须走 **`Ngui.SetSprite(spr, name)`**（`spriteName` 属性 setter）。
- `UITexture` 直接 `Ngui.Set(tex, "mTexture", ...)` + `MarkChanged` 同样只写私有字段，不会触发 `RemoveFromPanel()` 从原 `UIDrawCall` 拆批，已合批控件（如复选框）会一直停留在旧纹理！须走 **`Ngui.SetTexture(tex, newTex)`**（先判 `ReferenceEquals` 防轮询空转，再走 `mainTexture` 属性 setter 触发拆批重绘）。

**P21 原生 `UISettingAtlas` 图元辨识**：运行时 `Ngui.FindAtlas("UISettingAtlas")` 可直接复用游戏自带
美术资产（零资产分发风险）：`UI_install_04`（確定常态）、`UI_install_05`（確定青玉悬停发光）、
`UI_install_06`（墨迹黑底槽）、**`UI_fight_031`**（高光蓝玉进度填充条，拉伸高度至 10\~12px；注意
`UI_fight_027` 是暗灰底帽，不是蓝条！）。

**P22 无失真圆角与超采样抗锯齿**：
- 任意尺寸圆角框禁止直接拉伸单张圆角图（四角会变椭圆）；使用 `UiKit.RoundSolid`/`RoundFrame`
  单张 64×64 SDF 纹理切 9/8 宫格 `uvRect`，四角恒为正圆且全部合批为 1 个 Draw Call；
- 内部自动将 `w/h` 偶对齐（`w & ~1`），彻底消除奇数尺寸半像素导致的 1px 接缝；
- 小尺寸图形（如 40×40 复选框红勾）用 **96×96（2.4x 超采样）SDF + `FilterMode.Bilinear`** 预生成并缓存，
  边沿丝滑无锯齿。

**P23 纹理缓存防泄漏、指针反算与滚动条宿主**：
- `UiKit.Solid` 必须复用单张 `HideAndDontSave` 2×2 纯白纹理 + `mColor` 着色，禁止每次 `new Texture2D`；
- 滑条与滚动条的点击/拖拽定位统一走 `uiCam.ScreenToWorldPoint(Input.mousePosition)` →
  `track.InverseTransformPoint(wp)`，天然兼容所有分辨率、滚动偏移与 `WindowScale` letterbox；
- 滚动条直接挂在 `ScrollArea`（非 `content`）下、`x = ClipW/2 - 18`（避开 SoftClip 12px 软边）、
  `depth = 10/11`（高于行控件），零额外 `UIPanel`、随区自动销毁。

**P24 `UILabel` 多行枢轴、中文断行与子项缩进**：
- 多行简介必用 **`TopLeft` 枢轴** + `mMaxLineCount`（`Left` 枢轴会向上下双向扩张撞上标题/作者行）；
- 中文列表段首避免 `"• "`（符号+空格），否则 NGUI 英文分词换行器遇到后方无空格长中文串会在空格后提前折行，
  改用 `"【标题】"` 等无空格前缀；
- `ConfigSchema.Read` 会 `.Trim()` 掉标签前导空格，树状子选项应在 UI 渲染层识别 `└`/`├` 前缀主动缩进并画竖引导线。
- 实机验收铁律：**不要依据旧截图下结论**，UI 改动前后必须抓当期实机截图逐像素核对（能直接抓出如 P18/P19/P21 这类静态代码看不出的问题）。

## 4. 配方速查

```csharp
// 入口木牌（插入系统设定之下，同步滑入）——完整实现见 ModManager ManagerUI.EnsureEntry
style = Ngui.ReadButtonStyle(gameBtn);            // 图集/字体/字号/trigger 模式
Ngui.DepthOffset = 0;                             // 入口处于游戏深度空间
Ngui.Sprite(entry, style.Atlas, "set-paper", w, h, style.Depth);
// 复制锚点 pivot/anchors/label 偏移（P2），挂 TweenPosition 并在 Group 边沿播放（P4）

// 全屏背景重组（不透明底 + 原设置纹理裁剪）
UiKit.Solid(bg, UiKit.Ink, (int)Wd, (int)Hd, 0);
UiKit.Crop(bgTex, body, new Rect(0f, 0.1204f, 1f, 0.5463f), (int)Wd, (int)Hd, 0, Vector3.zero);
// 标题带四段连续裁剪避开烘焙字：uv x 0/.3125/.5521/.6875，宽 .3125/.1875/.1875/.3125 * Wd

// 圆角卡片 + 圆角悬停按钮 + 平滑红勾复选框 + 原生蓝玉滑条
RoundRef cardBg = UiKit.RoundSolid(root.transform, "CardBg", pos, w, h, 12, UiKit.CardBg, 2);
RoundRef cardFr = UiKit.RoundFrame(root.transform, "CardFr", pos, w, h, 12, 1, UiKit.Teal, 3);
UiKit.GreenButton(parent, "BtnOk", pos, 140, 38, "确定", 18, onClick, uiFont, style);
UiKit.GhostButton(parent, "BtnSub", pos, 120, 34, "重置", 17, UiKit.Teal, Color.white, onClick, uiFont, style);
GameObject ck = UiKit.CheckBox(parent, "Toggle", pos, isOn, 4, onToggle, style, null);
// 新版圆润水墨滑条推荐 UiKit.InkSlider；旧版原生蓝玉条封装仍保留兼容：
SliderRef inkSlider = UiKit.InkSlider(parent, "Slider", pos, 166, 4);
// 旧版兼容：object fillW; GameObject slider = UiKit.NativeSliderTrack(parent, "Strip", pos, 166, 20, 4, out fillW);

// 滚动内容区 + 胶囊滚动条 + 行转发（操作后保位用 UiKit.SetScroll）
GameObject content;
GameObject area = UiKit.ScrollArea(root.transform, "ModScroll", LX, CY, ClipW, H, DepthBase + 2, style, out content);
ScrollBarRef sb = UiKit.AttachScrollBar(area, content, ClipW, H, style, delegate { return maxY; });
UiKit.WireScroll(rowColliderNode, content, delegate { return maxY; });
// 每帧同步滚动条：sb.Sync(content.transform.localPosition.y, maxY);
```

## 5. 证据索引

> 以下截图均为**本地-only 证据**（被 `.gitignore` 排除，公开仓库不含）；复现：游戏运行时 `GameTools.exe shot` / `mgr` 截图流程。

- 入口动画/字体/槽位：`ui8-01-mid-tween.png`、`ui9-01-menu.png`
- 悬停圈：`ui17-01-hover-load.png`、`ui18-01-hover-entry.png`、`ui18-02-hover-save.png`
- 全屏/分区/间距：`ui14-01-initial.png`、`ui15-01-tight.png`
- 滚动到底/日志左对齐：`ui14-02-config-bottom.png`、`ui14-03-log-left.png`
- 分辨率：`f7-panel-1280x1024.png`、`f7-panel-1024x768.png`、`res-2560x1080.png`、`f8-menu-1024.png`
- 左缘统一：`align2-01-config.png`、`align2-02-log.png`
- 共享构件回归：`kit-01-panel.png`