# GiftAffinity（送礼好感显示）

为《侠客风云传》v1.0.3.1 驿站送礼界面（`UIRelay` / `cFormRelay`）提供精准直观的好感度变化标注：在挑选礼物时，直接在有好感度变化的礼物竹简下方挂出圆角数值签牌，无需翻表试错即可一眼看出最优礼物与雷区礼物。

## 核心特性

- **精准计算，原版一致**：严格复刻游戏 `UIRelay.BtnGiftsOnClick` 首匹配规则（`ItemDataNode.m_strNpcLikeList` 首个 `m_iNpcID == 目标NPC`）与 `NpcDataManager.SetNpcFriendly` 性别系天赋缩放（`Mathf.RoundToInt((1 + GetTalentPercentValue(26 + gender)) * raw)`，完整支持风流倜傥、臭味相投、前世情缘、人见人爱、双手情人等天赋）。
- **无变化零干扰，有变化分级醒目**：对受礼侠客好感无变化的礼物不显示任何标签；有变化的礼物在对应竹简底端挂出圆角签牌：
  - **极喜（`≥ +50`）**：鎏金签牌
  - **喜爱（`+1 ~ +49`）**：青玉签牌
  - **厌恶（`< 0`）**：朱红警示签牌
- **悬停明细与主界面同步**：悬停礼物时在下方说明纸页右上角展示受礼侠客名、实际增减值、天赋倍率明细与当前好感度；返回驿站主界面后，在已选礼物下方同步显示好感变化，且切换受礼侠客即时刷新。
- **战斗安全隔离与 F9 热停用**：自动排除战斗内复用的 `UIRelay` 道具选择（`m_bBattle == true`）与寄信模式（`m_iRelayType != 0`）；支持 F9 管理器即时切换开关，停用后自动销毁全部注入控件，零残留。

## 构建与调试

```powershell
# 编译负载
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\GiftAffinity\build.ps1

# REPL 调试命令
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\GiftAffinity\tools\Send-Cmd.ps1 "gift status"
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\GiftAffinity\tools\Send-Cmd.ps1 "gift list"
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\GiftAffinity\tools\Send-Cmd.ps1 "gift selftest"
```
