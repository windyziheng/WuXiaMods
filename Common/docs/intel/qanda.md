# 问答系统梳理与题库（侠客风云传）

本文件梳理游戏内**所有问答形式的对话**及其正确答案判据，供 `AnswerHighlight` Mod 高亮使用。

**题库交付件：**
- [`catalog.txt`](catalog.txt) / [`catalog.tsv`](catalog.tsv) — **文考问答 275 题**（`UIQuestion`，逐题题干+选项+正确标记）。（本地-only 不入库；`catalog` 命令可再生）
- [`talk-qa-catalog.txt`](talk-qa-catalog.txt) — **对话类问答 237 题**（养成 `UIDevelop` + 大地图 `UITalk`，逐题标注正确项与判据）。（本地-only 不入库；由扫描结果整理）
- [`qa-scan-full.txt`](qa-scan-full.txt) — 全量扫描原始记录（含未判为问答的导航/送礼对话，供复核）。（本地-only 不入库；`scanqa` 命令可再生）

> 重要：题库里的选项顺序是**数据原始顺序**。**游戏内每次出题会随机打乱选项**，
> 所以 Mod 不靠位置/写死答案，而是运行时读取判据，无论怎么洗牌、随机曲目都自动标对。

合计 **512 题**（275 文考 + 237 对话）。全量扫描覆盖 `TalkManager` 2022 组 + `MapTalkManager` 4875 组，
共 1266 个多选项节点，其中 237 个判为问答并全部给出正确答案；其余为导航/送礼/角色扮演对话（无明确对错），**不**高亮。

---

## 一、文考问答 `UIQuestion`（3 组 275 题，每题 1 正确答案）

数据：`QuestionDataManager` → `QuestionGroupNode` → `QuestionNode { m_strQuestionMsg, m_QuestionBtnList }`
→ `QuestionBtnNode { m_strBtnName, m_iAnswerType }`，`m_iAnswerType==1` 为正确。
界面 `SetQuestionData()` 随机打乱选项并拷贝 `m_iAnswerType`；`BtnAnswerOnClick`/`ShowAnswer` 以 `==1` 判对。
→ **Mod 读运行时 `m_iAnswerType==1` 染绿（文字颜色码）。**

| 组 ID | 题数 | 内容 |
|---|---|---|
| 1200001 | 140 | 历史 / 上古传说（伏羲、神农、黄帝、大禹、史记、朝代…） |
| 1200002 | 125 | 武侠 / 金庸小说（韦小宝、独孤九剑、降龙十八掌…） |
| 1200003 | 10 | 佛教 / 诗词（菩提本无树、心经、菩萨、西游记…） |

> 大地图电影事件问答（`MovieEventMap.SetQuestion`）也走 `UIQuestion`，同样覆盖。

---

## 二、对话类问答 `UIDevelop` / `UITalk`（237 题）

数据：`TalkNode.m_TalkButtonNodeList` / `MapTalkNode.m_MapTalkButtonNodeList`
→ 按钮 `{ m_strButtonName, m_iButtonType, m_strBArg }`，`m_strBArg` 是点击后跳转的对话组/任务 ID。
Mod 用**两条判据**自动识别正确项（`TalkHighlight.Detect`）：

### 判据 A：唯一分支（unique-arg，225 题）
问答里**错误选项共用同一个失败分支，正确选项独占一个成功分支**。
→ “`m_strBArg` 唯一（与众不同）的选项”即正确。涵盖：
- **大地图对对子**（洛阳/杭州等，如 春风/夏花/**秋月**/冬雪、唐三藏/猪八戒/沙悟能/**祖冲之**、**绿水长流**/山清水秀…），正确项回应“对得好！”。
- **忘忧谷仙音乐曲问答**（日/月/星/辰之曲、风/雨/雷/电之曲，随机播放，正确项独占“很好，你果然有些天份”分支）。
- 酒考（“哪一种酒不是果子酒”→桂酒；“何者不是药酒”→马奶酒）、棋考（围棋吃白子）等。

### 判据 B：肯定/纠正回应（success-response，12 题）
每个选项跳转**不同**回应：**正确项的回应是肯定/表扬，错误项是纠正/否定**。
→ 唯一“肯定回应”的选项即正确（且须存在至少一个“纠正回应”，以排除纯导航对话）。涵盖：
- **节日问答**（元宵节由来→汉文帝扫除诸吕之日；正确回应“不错，西汉时期…”，错误“那是端午节/过年的由来！”）。
- **音考**（宫商角征羽，“这是什么音”，随机播放，正确“很好，你果然有天份”）。
- **灯谜**（“很久以前，射一武林人物”→古实；正确“答对了！第四题…”，错误“很抱歉，您答错了！”）。
- **赌奇偶**（“赌奇数还是偶数”→偶数；正确“答案是…偶数”，错误“你猜错了”）。
- 琴棋花考验、粥味道（酸酸甜甜）、蚕宝宝（龙井村）等。

> 渲染：对话选项标签不吃文字颜色码，Mod 直接染 `UILabel.color`，并保存/恢复原色（关闭/换题不残留）。
> 防误标：弱 marker（不错/那是/很好）只在回应**开头**生效，强 marker（答对/答错/答案是/可惜…）才全局生效；
> 且要求“恰好一个肯定 + 至少一个纠正”，纯导航对话（如问村民“杜鹃…生意还算不错”）不会被误标。

---

## 三、覆盖范围与边界

- ✅ 文考 275 题（两模式通用，含电影事件问答）。
- ✅ 对话问答 237 题：大地图各场景对对子（杜康村/洛阳/杭州等）、忘忧谷七贤（琴棋书画酒茶花音）、节日问答、灯谜、赌奇偶等。
- ✅ 动态答案（仙音随机曲目、音考随机音、灯谜随机题）均运行时跟随。
- ⚠️ 导航/送礼/角色扮演对话（无明确对错，如“要不要送二师兄春宫图”“问村民杜鹃”）**不**高亮。
- ⚠️ 大地图电影事件里以 `iOption1..4` 直接分支、且不符合上述两条判据的特殊选项暂未覆盖；
  可用 `dumpmovie`/`dumptalk`/`scanqa` 导出复核后补充。

---

## 四、逆向与扫描依据（analysis\）

> 表中数据导出（catalog.*、qa-scan.txt、qa-unclassified.txt、talkgroup-*.txt）均为**本地-only** 不入库，可用 `catalog`/`scanqa`/`dumptalk`/`talkgroup` 复跑再生；IL dump 在库内。

| 文件 | 内容 |
|---|---|
| `catalog.txt` / `catalog.tsv` | 275 文考题库 |
| `qa-scan.txt` | 全量扫描（1266 多选项节点，237 问答判对） |
| `qa-unclassified.txt` | 未判为问答的节点（导航/送礼，供复核） |
| `il-UIQuestion.txt` / `il-UIDevelop.txt` / `il-UITalk.txt` | 界面 IL |
| `talk-live.txt` / `talkgroup-*.txt` | 实时问答状态、成功/失败分支文本核对 |

判据经游戏内 IL 反汇编 + 全量数据扫描 + 运行时实测确认（见 README“实测验证”）。
扫描命令：`..\tools\Send-Cmd.ps1 "scanqa"`（可复跑）。
