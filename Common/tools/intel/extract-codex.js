// extract-codex.js
// Extracts structured, factual v1.0.3.1 game data from local TextFiles dumps
// (Mods/AnswerHighlight/analysis/textfile-*.txt) and movie dumps
// (Mods/Common/docs/intel/reverse/movies/*.txt) into Mods/Common/docs/intel/data/*.json.
//
// Copyright policy:
//   Outputs ONLY structured factual metadata (IDs, names, numeric stats, conditions,
//   decoded acquisition chains) — NEVER raw dialogue scripts or copyrighted story text.
//
// Usage:
//   node Common/tools/intel/extract-codex.js
//   node Common/tools/intel/extract-codex.js --audit-xlsx "<path-to-xlsx-tsv-dir>"

'use strict';

const fs = require('fs');
const path = require('path');

const ROOT = path.resolve(__dirname, '..', '..', '..'); // Mods/
const ANALYSIS = path.join(ROOT, 'AnswerHighlight', 'analysis');
const MOVIES_DIR = path.join(ROOT, 'Common', 'docs', 'intel', 'reverse', 'movies');
const OUT_DIR = path.join(ROOT, 'Common', 'docs', 'intel', 'data');
const REVERSE_DIR = path.join(ROOT, 'Common', 'docs', 'intel', 'reverse');

const { loadMovies } = require('./movielib');
const { escapeLiteralTildes } = require('./md-escape');

fs.mkdirSync(OUT_DIR, { recursive: true });

// ── Helpers ──────────────────────────────────────────────────────────────────

function readTsv(filename) {
  const full = path.join(ANALYSIS, filename);
  const lines = fs.readFileSync(full, 'utf8').split(/\r?\n/);
  const hdr = (lines[1] || '').replace(/^#/, '').split('\t').map(s => s.trim());
  const rows = [];
  for (let i = 2; i < lines.length; i++) {
    if (!lines[i] || !lines[i].trim()) continue;
    rows.push(lines[i].split('\t').map(s => s.trim()));
  }
  return { hdr, rows };
}

function stripColorTags(s) {
  if (!s) return '';
  return s
    .replace(/\[[0-9A-Fa-f]{6}\]/g, '')
    .replace(/\[-\]/g, '')
    .replace(/<br\s*\/?>/gi, ' / ')
    .replace(/\s+/g, ' ')
    .trim();
}

const INTERVALS = ['初', '上旬', '中旬', '下旬', '底'];
function roundToDate(r) {
  const n = parseInt(r, 10);
  if (!Number.isFinite(n) || n < 1) return '';
  if (n > 180) return `第${n}回合(养成末后)`;
  const idx = n - 1;
  const monthOff = Math.floor(idx / 5);
  const iv = idx % 5;
  const absMonth = 8 + monthOff; // 0-based: 8 = Sep
  const year = 1 + Math.floor(absMonth / 12);
  const month = (absMonth % 12) + 1;
  return `${year}年${month}月${INTERVALS[iv]}`;
}

const PROP_NAMES = [
  ['实战', '武学', '道德', '名声', '悟性', '气血', '内力'],
  ['眼功', '耳功', '软功', '硬功', '轻功', '内功'],
  ['拳掌', '指爪', '腿法', '剑法', '刀法', '棍法', '短柄', '暗器', '琴功', '双武'],
  ['挖矿', '打猎', '钓鱼', '采药', '炼丹', '打铁', '鉴定', '捉毒', '厨艺'],
  ['乐理', '棋艺', '毒术', '医术', '绘画', '书法', '酒艺', '花卉', '茶道']
];
function propName(g, i) {
  return (PROP_NAMES[g] && PROP_NAMES[g][i]) || `属性(${g},${i})`;
}

const WEAPON_TYPE_NAMES = {
  0: '无限制/特殊',
  1: '拳套',
  2: '指爪',
  3: '腿法',
  4: '剑',
  5: '刀',
  6: '棍',
  7: '短柄',
  8: '暗器',
  9: '琴',
  14: '双武'
};

const ROUTINE_CATEGORY_NAMES = {
  1: '拳掌',
  2: '指爪',
  3: '腿法',
  4: '剑法',
  5: '刀法',
  6: '棍法',
  7: '短柄',
  8: '暗器',
  9: '琴功',
  14: '双武'
};

const POOL_NAMES = {
  0: '主线/链式',
  3: '条件路由',
  4: '闲逛·逍遥谷',
  5: '闲逛·森林',
  6: '闲逛·湖畔',
  7: '闲逛·忘忧谷',
  8: '闲逛·城镇',
  9: '闲逛·市集',
  10: '闲逛·酒馆',
  11: '闲逛·茶馆',
  12: '闲逛·比武场',
  99: '紧急事件'
};

// ── Load Core Tables ─────────────────────────────────────────────────────────

const itemTsv = readTsv('textfile-ItemData.txt');
const routineTsv = readTsv('textfile-RoutineData.txt');
const abilityTsv = readTsv('textfile-BattleAbility.txt');
const neigongTsv = readTsv('textfile-BattleNeigong.txt');
const neigongUpTsv = readTsv('textfile-NeigongUpValue.txt');
const condTsv = readTsv('textfile-BattleCondition.txt');
const tacticTsv = readTsv('textfile-BattleTactic.txt');
const storeTsv = readTsv('textfile-StoreData.txt');
const boxTsv = readTsv('textfile-TreasureBox.txt');
const miningTsv = readTsv('textfile-MiningData.txt');
const abilityBookTsv = readTsv('textfile-AbilityBookData.txt');
const alchemyProdTsv = readTsv('textfile-AlchemyProduceData.txt');
const alchemySceneTsv = readTsv('textfile-AlchemyScene.txt');
const blacksmithTsv = readTsv('textfile-BlacksmithData.txt');
const talentTsv = readTsv('textfile-TalentData.txt');
const titleTsv = readTsv('textfile-TitleData.txt');
const dqTsv = readTsv('textfile-DevelopQuestData.txt');
const plotTsv = readTsv('textfile-PlotData.txt');
const talkTsv = readTsv('textfile-TalkManager.txt');
const mapTalkTsv = readTsv('textfile-MapTalkManager.txt');
const rewardTsv = readTsv('textfile-RewardData.txt');
const questTsv = readTsv('textfile-QuestDataManager.txt');
const battleAreaTsv = readTsv('textfile-BattleAreaData.txt');
const battleCharTsv = readTsv('textfile-BattleCharacterData.txt');
const npcTsv = readTsv('textfile-NpcData.txt');
const mapIdTsv = readTsv('textfile-MapID.txt');
const strTableTsv = readTsv('textfile-String_table.txt');
const gotoMapTsv = readTsv('textfile-GoToMapData.txt');
const devBtnTsv = readTsv('textfile-DevelopBtnData.txt');

const itemById = Object.create(null);
for (const r of itemTsv.rows) itemById[r[0]] = r;

const npcName = Object.create(null);
for (const r of npcTsv.rows) npcName[r[0]] = r[5] || r[1] || r[0];

const mapName = Object.create(null);
for (const r of mapIdTsv.rows) mapName[r[0]] = r[1];

const strTable = Object.create(null);
for (const r of strTableTsv.rows) strTable[r[0]] = r[1];

const condById = Object.create(null);
for (const r of condTsv.rows) {
  condById[r[0]] = {
    id: +r[0],
    name: r[1],
    desc: stripColorTags(r[2])
  };
}

const abilityById = Object.create(null);
for (const r of abilityTsv.rows) abilityById[r[0]] = r;

const routineById = Object.create(null);
for (const r of routineTsv.rows) routineById[r[0]] = r;

const neigongById = Object.create(null);
for (const r of neigongTsv.rows) neigongById[r[0]] = r;

const abilityBookById = Object.create(null);
for (const r of abilityBookTsv.rows) abilityBookById[r[0]] = r;

const battleAreaById = Object.create(null);
for (const r of battleAreaTsv.rows) battleAreaById[r[0]] = r;

const battleCharById = Object.create(null);
for (const r of battleCharTsv.rows) battleCharById[r[0]] = r;

const dqById = Object.create(null);
for (const r of dqTsv.rows) dqById[r[0]] = r;

const questById = Object.create(null);
for (const r of questTsv.rows) questById[r[0]] = r;

const gotoMapById = Object.create(null);
for (const r of gotoMapTsv.rows) gotoMapById[r[0]] = r;

const devBtnById = Object.create(null);
for (const r of devBtnTsv.rows) devBtnById[r[0]] = r;

// ── Decode DevelopQuestData Conditions ───────────────────────────────────────

function decodeDqConditions(r) {
  const cs = (r[2] || '0').split(',');
  if (cs.length === 1 && (cs[0] === '0' || cs[0] === '')) {
    return { list: [], roundStart: null, roundEnd: null };
  }
  const a1s = (r[3] || '').split(',');
  const a2s = (r[4] || '').split(',');
  const list = [];
  let roundStart = null;
  let roundEnd = null;
  for (let i = 0; i < cs.length; i++) {
    const c = cs[i];
    const a1 = a1s[i] || '';
    const a2 = a2s[i] || '';
    if (c === '0' || c === '1' || !c) continue;
    let text;
    switch (c) {
      case '2': text = `${npcName[a1] || a1}好感≥${a2}`; break;
      case '102': text = `${npcName[a1] || a1}好感≤${a2}`; break;
      case '3': text = `${propName(1, +a1)}≥${a2}`; break;
      case '103': text = `${propName(1, +a1)}≤${a2}`; break;
      case '4': text = `${propName(2, +a1)}≥${a2}`; break;
      case '104': text = `${propName(2, +a1)}≤${a2}`; break;
      case '5': text = `${propName(3, +a1)}≥${a2}`; break;
      case '105': text = `${propName(3, +a1)}≤${a2}`; break;
      case '6': text = `${propName(4, +a1)}≥${a2}`; break;
      case '106': text = `${propName(4, +a1)}≤${a2}`; break;
      case '7': {
        const s = +a1, e = +a2;
        if (roundStart === null || s > roundStart) roundStart = s;
        if (roundEnd === null || e < roundEnd) roundEnd = e;
        text = `回合${s}~${e}(${roundToDate(s)}~${e >= 180 ? '养成末' : roundToDate(e)})`;
        break;
      }
      case '107': text = `回合不在(${a1},${a2})`; break;
      case '8': text = `心情${a1}~${a2}`; break;
      case '108': text = `心情不在(${a1},${a2})`; break;
      case '9': case '114': text = `前置事件${a1}已完成`; break;
      case '14': case '109': text = `事件${a1}未完成`; break;
      case '10': text = `金钱≥${a2}`; break;
      case '110': text = `金钱≤${a2}`; break;
      case '11': text = `持有${(itemById[a1] && itemById[a1][1]) || a1}×${a2}`; break;
      case '111': text = `持有${(itemById[a1] && itemById[a1][1]) || a1}≤${a2}`; break;
      case '12': text = `任务${a1}进行中`; break;
      case '112': text = `任务${a1}未在进行`; break;
      case '13': {
        const qn = questById[a1];
        text = `已完成收集${a1}${qn ? `(${qn[1]})` : ''}`;
        break;
      }
      case '113': {
        const qn = questById[a1];
        text = `未完成收集${a1}${qn ? `(${qn[1]})` : ''}`;
        break;
      }
      case '15': text = `${propName(0, +a1)}≥${a2}`; break;
      case '115': text = `${propName(0, +a1)}≤${a2}`; break;
      case '16': text = `拥有天赋${a1}`; break;
      case '116': text = `无天赋${a1}`; break;
      default: text = `条件${c}(${a1},${a2})`;
    }
    list.push({ code: +c, arg1: a1, arg2: a2, text });
  }
  return { list, roundStart, roundEnd };
}

function decodeQuestOpenConditions(str) {
  if (!str || str === '0') return [];
  const out = [];
  for (const m of str.matchAll(/\((\d+),([^,]+),([^)]+)\)/g)) {
    const c = +m[1], g = m[2].trim(), a = +m[3];
    let text;
    switch (c) {
      case 1: text = `${propName(0, +g)}≥${a}`; break;
      case 2: text = `${propName(1, +g)}≥${a}`; break;
      case 3: text = `套路${(routineById[g] && routineById[g][1]) || g}≥${a}级`; break;
      case 4: text = `${propName(3, +g)}≥${a}`; break;
      case 5: text = `${propName(4, +g)}≥${a}`; break;
      case 6: text = `${npcName[g] || g}好感≥${a}`; break;
      case 7: text = `持有${(itemById[g] && itemById[g][1]) || g}×${a}`; break;
      case 9: text = `已完成${g}${questById[g] ? `(${questById[g][1]})` : ''}`; break;
      case 10: text = `未完成${g}`; break;
      case 11: text = `金钱≥${a}`; break;
      case 12: text = `${propName(2, +g)}≥${a}`; break;
      default: text = `条件${c}(${g},${a})`;
    }
    out.push({ code: c, arg: g, amount: a, text });
  }
  return out;
}

function decodeQuestFinishConditions(str) {
  if (!str || str === '0') return [];
  const out = [];
  for (const m of str.matchAll(/\((\d+),([^,]+),([^)]+)\)/g)) {
    const c = +m[1], g = m[2].trim(), a = +m[3];
    let text;
    switch (c) {
      case 1: text = '对话即完成'; break;
      case 2: text = `交付${(itemById[g] && itemById[g][1]) || g}×${a}`; break;
      case 3: text = `支付${a}钱`; break;
      case 6: text = `限时到达(${g})`; break;
      case 8: text = `指定时辰(${a})`; break;
      case 9: text = `需完成${g}${questById[g] ? `(${questById[g][1]})` : ''}`; break;
      default: text = `完成码${c}(${g},${a})`;
    }
    out.push({ code: c, arg: g, amount: a, text });
  }
  return out;
}

function decodeUseLimit(s) {
  if (!s || s === '0') return [];
  const out = [];
  for (const m of s.matchAll(/\((\d+),(\d+),(\d+)\)/g)) {
    const t = +m[1], idx = +m[2], val = +m[3];
    // ItemData sUseLimit: (type, idx, val): 0=baseProp, 1=basic, 2=routine, 3=prod, 4=art
    out.push({ type: t, index: idx, value: val, text: `${propName(t, idx)}≥${val}` });
  }
  return out;
}

// ── Build Reverse Indexes (Event Graph, Reward Graph, Store Graph, Movie Graph) ──

// 1. PlotData schedule index
const plotByEvent = Object.create(null);
const plotStoreRounds = Object.create(null);
plotTsv.rows.forEach((r, i) => {
  const round = i + 1;
  if (r[0] === '0' && r[1] && r[1] !== '0') {
    (plotByEvent[r[1]] = plotByEvent[r[1]] || []).push({ round, date: roundToDate(round), role: 'main' });
  }
  if (r[2] && r[2] !== '0') {
    (plotByEvent[r[2]] = plotByEvent[r[2]] || []).push({ round, date: roundToDate(round), role: 'fallback' });
  }
  if (r[3] && r[3] !== '0') {
    (plotStoreRounds[r[3]] = plotStoreRounds[r[3]] || []).push(round);
  }
});

// 2. DevelopQuest parent edges (sEndAdd, type5 iArg3, minigame win/lose, TalkManager button 3/5, Lotus bInFields=2, Battle reward type21)
const dqParents = Object.create(null); // childDqId -> [{ from, via }]
function addDqParent(child, from, via) {
  if (!child || child === '0') return;
  (dqParents[child] = dqParents[child] || []).push({ from, via });
}

const dqByTalkGroup = Object.create(null);
for (const r of dqTsv.rows) {
  const id = r[0], iType = r[1], dt = r[5], a3 = r[6], endAdd = r[10];
  if (dt === '0' && a3 && a3 !== '0') {
    (dqByTalkGroup[a3] = dqByTalkGroup[a3] || []).push(id);
  }
  if (endAdd && endAdd !== '0') addDqParent(endAdd, id, iType === '3' ? 'route_fail' : 'chain');
  if (iType === '3' && dt === '5' && a3 && a3 !== '0') addDqParent(a3, id, 'route_pass');
  if (dt === '1' || dt === '9') {
    if (r[3] && r[3] !== '0') addDqParent(r[3], id, 'minigame_win');
    if (r[4] && r[4] !== '0') addDqParent(r[4], id, 'minigame_lose');
  }
}

// Parse RewardData tuples
const rewardTuples = Object.create(null);
for (const r of rewardTsv.rows) {
  const rid = r[0];
  const list = [];
  for (const m of (r[1] || '').matchAll(/\((\d+),([^,]+),([^,]+),([^)]+)\)/g)) {
    list.push({ type: +m[1], arg: m[2].trim(), amount: +m[3], msgId: +m[4] });
  }
  rewardTuples[rid] = list;
}

// BattleAreaData -> rewardId -> Battle -> DQ
const battleToDq = Object.create(null);
for (const r of dqTsv.rows) {
  if (r[5] === '3' && r[6] && r[6] !== '0') {
    (battleToDq[r[6]] = battleToDq[r[6]] || []).push(r[0]);
  }
}

const rewardCallers = Object.create(null); // rewardId -> [{ kind, id, detail }]
function addRewardCaller(rid, entry) {
  if (!rid || rid === '0') return;
  (rewardCallers[rid] = rewardCallers[rid] || []).push(entry);
}

for (const r of battleAreaTsv.rows) {
  const bid = r[0], area = r[1], winRew = r[6], loseRew = r[7];
  if (winRew && winRew !== '0') {
    addRewardCaller(winRew, { kind: 'battle_win', id: bid, area });
    for (const t of (rewardTuples[winRew] || [])) {
      if (t.type === 21) addDqParent(String(t.amount), `battle:${bid}`, 'battle_win');
    }
  }
  if (loseRew && loseRew !== '0' && loseRew !== winRew) {
    addRewardCaller(loseRew, { kind: 'battle_lose', id: bid, area });
    for (const t of (rewardTuples[loseRew] || [])) {
      if (t.type === 21) addDqParent(String(t.amount), `battle:${bid}`, 'battle_lose');
    }
  }
}

// QuestDataManager -> rewardId
for (const r of questTsv.rows) {
  if (r[11] && r[11] !== '0') {
    addRewardCaller(r[11], { kind: 'quest', id: r[0], name: r[1], tip: r[3] });
  }
}

// TreasureBox -> rewardId AND direct iItem (col 7)
const itemChestSources = Object.create(null);
for (const r of boxTsv.rows) {
  const mapCode = r[0].slice(0, 5);
  const mName = mapName[mapCode] || mapCode;
  if (r[6] && r[6] !== '0') {
    addRewardCaller(r[6], { kind: 'chest', id: r[0], map: mapCode, mapName: mName });
  }
  if (r[7] && r[7] !== '0') {
    (itemChestSources[r[7]] = itemChestSources[r[7]] || []).push({
      type: 'chest_direct',
      boxId: r[0],
      map: mapCode,
      mapName: mName,
      level: +r[5]
    });
  }
}

// MapTalkManager -> rewardId & store openers
const storeOpeners = Object.create(null); // storeId -> [{ groupId, npcId, npcName, mapHint }]
const mapTalkRewardCallers = Object.create(null);
for (const r of mapTalkTsv.rows) {
  const gid = r[0], npcId = r[2], giftId = r[22];
  if (giftId && giftId !== '0') {
    addRewardCaller(giftId, { kind: 'map_talk', id: gid, npcId, npc: npcName[npcId] || npcId });
  }
  for (const idx of [9, 12, 15, 18]) {
    if (r[idx] === '3' && r[idx + 1] && r[idx + 1] !== '0') {
      const sid = r[idx + 1];
      (storeOpeners[sid] = storeOpeners[sid] || []).push({
        groupId: gid,
        npcId,
        npc: npcName[npcId] || npcId
      });
    }
  }
}

// Movie dumps -> SetRewardIndex & PlayStartBattle
{
  const { scenes } = loadMovies();
  for (const [sceneId, groups] of Object.entries(scenes)) {
    for (const g of groups) {
      for (const n of g.nodes) {
        if (n.mEventnType === 'SetRewardIndex' && n.iTextOrder && n.iTextOrder !== 0) {
          addRewardCaller(String(n.iTextOrder), {
            kind: 'movie',
            scene: sceneId,
            sceneName: mapName[sceneId] || sceneId,
            groupId: g.id,
            groupName: g.desc || String(g.id)
          });
        }
      }
    }
  }
}

// TalkManager -> buttons (type 3/5), lotus nextQuest (bInFields=2), and GType rewards (7,13,16,17,19)
const talkGrants = {
  item: Object.create(null),     // itemId -> [{ talkGroup, amount }]
  routine: Object.create(null),  // routineId -> [{ talkGroup }]
  neigong: Object.create(null),  // neigongId -> [{ talkGroup }]
  ability: Object.create(null),  // abilityId -> [{ talkGroup }]
  title: Object.create(null)     // titleId -> [{ talkGroup }]
};

const lotusQuestOwner = Object.create(null); // dqId -> lotusBtnId
for (const r of talkTsv.rows) {
  const gid = r[0];
  // Lotus nextQuest装填 (bInFields == 2 -> col7 = m_iNextQuestID, col10 = m_iNextBtnID)
  if (r[5] === '2' && r[7] && r[7] !== '0') {
    lotusQuestOwner[r[7]] = r[10];
    addDqParent(r[7], `talk:${gid}`, `lotus_btn:${r[10]}`);
  }
  // Buttons (type 3 or 5 -> DevelopQuest)
  for (const [tIdx, aIdx] of [[7, 8], [10, 11], [13, 14], [16, 17]]) {
    const bt = r[tIdx], ba = r[aIdx];
    if ((bt === '3' || bt === '5') && ba && ba !== '0') {
      for (const tid of ba.split('|')) {
        if (tid && tid !== '0') addDqParent(tid.trim(), `talk:${gid}`, 'talk_choice');
      }
    }
  }
  // Rewards (3 slots: 18..21, 22..25, 26..29)
  for (const b of [18, 22, 26]) {
    const gt = r[b], ga = r[b + 1], amt = +(r[b + 2] || 0);
    if (!gt || gt === '0') continue;
    if (gt === '7' && amt > 0) (talkGrants.item[ga] = talkGrants.item[ga] || []).push({ talkGroup: gid, amount: amt });
    else if (gt === '16') (talkGrants.routine[ga] = talkGrants.routine[ga] || []).push({ talkGroup: gid });
    else if (gt === '17') (talkGrants.neigong[ga] = talkGrants.neigong[ga] || []).push({ talkGroup: gid });
    else if (gt === '19') (talkGrants.ability[ga] = talkGrants.ability[ga] || []).push({ talkGroup: gid });
    else if (gt === '13') (talkGrants.title[ga] = talkGrants.title[ga] || []).push({ talkGroup: gid });
  }
}

// RewardData reverse indexes
const rewardGrants = {
  item: Object.create(null),
  routine: Object.create(null),
  neigong: Object.create(null),
  ability: Object.create(null),
  title: Object.create(null),
  companion: Object.create(null)
};
for (const [rid, list] of Object.entries(rewardTuples)) {
  for (const t of list) {
    if (t.type === 7 && t.amount > 0) (rewardGrants.item[t.arg] = rewardGrants.item[t.arg] || []).push({ rewardId: rid, amount: t.amount });
    else if (t.type === 16) (rewardGrants.routine[t.arg] = rewardGrants.routine[t.arg] || []).push({ rewardId: rid });
    else if (t.type === 17) (rewardGrants.neigong[t.arg] = rewardGrants.neigong[t.arg] || []).push({ rewardId: rid });
    else if (t.type === 19) (rewardGrants.ability[t.arg] = rewardGrants.ability[t.arg] || []).push({ rewardId: rid });
    else if (t.type === 13) (rewardGrants.title[t.arg] = rewardGrants.title[t.arg] || []).push({ rewardId: rid });
    else if (t.type === 40 && t.arg !== '0') (rewardGrants.companion[String(t.amount)] = rewardGrants.companion[String(t.amount)] || []).push({ rewardId: rid });
  }
}

// Helper: walk up DQ graph to find root entry point(s) (PlotData round / Wander pool / Emergency / Lotus)
function traceDqRoots(startDqId) {
  const roots = [];
  const visited = new Set();
  const queue = [{ id: startDqId, depth: 0 }];
  while (queue.length > 0) {
    const cur = queue.shift();
    if (visited.has(cur.id) || cur.depth > 8) continue;
    visited.add(cur.id);
    if (cur.id.startsWith('battle:')) {
      const bid = cur.id.slice(7);
      for (const d of (battleToDq[bid] || [])) queue.push({ id: d, depth: cur.depth + 1 });
      continue;
    }
    if (cur.id.startsWith('talk:')) {
      const tg = cur.id.slice(5);
      for (const d of (dqByTalkGroup[tg] || [])) queue.push({ id: d, depth: cur.depth + 1 });
      continue;
    }
    const r = dqById[cur.id];
    if (!r) continue;
    const iType = +r[1];
    const cond = decodeDqConditions(r);
    if (plotByEvent[cur.id]) {
      for (const p of plotByEvent[cur.id]) {
        roots.push({
          entryType: 'plot_auto',
          eventId: +cur.id,
          round: p.round,
          date: p.date,
          role: p.role,
          conditions: cond.list.map(c => c.text)
        });
      }
      continue;
    }
    if ((iType >= 4 && iType <= 12) || iType === 99) {
      roots.push({
        entryType: iType === 99 ? 'emergency' : 'wander',
        pool: POOL_NAMES[iType] || `池${iType}`,
        eventId: +cur.id,
        roundStart: cond.roundStart,
        roundEnd: cond.roundEnd,
        window: cond.roundStart ? `${roundToDate(cond.roundStart)}~${cond.roundEnd >= 180 ? '养成末' : roundToDate(cond.roundEnd)}` : '长期',
        conditions: cond.list.filter(c => c.code !== 7).map(c => c.text)
      });
      continue;
    }
    if (lotusQuestOwner[cur.id]) {
      const btn = devBtnById[lotusQuestOwner[cur.id]];
      roots.push({
        entryType: 'lotus_course',
        btnId: +lotusQuestOwner[cur.id],
        btnName: btn ? btn[1] : lotusQuestOwner[cur.id],
        eventId: +cur.id,
        conditions: cond.list.map(c => c.text)
      });
      continue;
    }
    const pars = dqParents[cur.id] || [];
    if (pars.length === 0) {
      roots.push({
        entryType: 'event_node',
        pool: POOL_NAMES[iType] || `类型${iType}`,
        eventId: +cur.id,
        conditions: cond.list.map(c => c.text)
      });
    } else {
      for (const p of pars) queue.push({ id: p.from, depth: cur.depth + 1 });
    }
  }
  // Deduplicate by entryType+eventId+round
  const seen = new Set();
  return roots.filter(x => {
    const k = `${x.entryType}:${x.eventId}:${x.round || ''}`;
    if (seen.has(k)) return false;
    seen.add(k);
    return true;
  }).slice(0, 6);
}

function summarizeRewardCallers(rid) {
  const callers = rewardCallers[rid] || [];
  const out = [];
  const seen = new Set();
  for (const c of callers) {
    let key, desc;
    if (c.kind === 'quest') {
      const q = questById[c.id];
      const mapCode = c.id.startsWith('M00') ? c.id.slice(0, 5) : '';
      const mName = mapName[mapCode] || '';
      key = `quest:${c.id}`;
      desc = {
        type: 'quest',
        questId: c.id,
        name: c.name,
        map: mName || undefined,
        openConditions: q ? decodeQuestOpenConditions(q[6]).filter(x => x.code !== 10).map(x => x.text) : [],
        finishConditions: q ? decodeQuestFinishConditions(q[7]).filter(x => x.code !== 1).map(x => x.text) : []
      };
    } else if (c.kind === 'chest') {
      key = `chest:${c.id}`;
      desc = { type: 'chest', boxId: c.id, map: c.map, mapName: c.mapName };
    } else if (c.kind === 'battle_win' || c.kind === 'battle_lose') {
      key = `${c.kind}:${c.id}`;
      const dqs = battleToDq[c.id] || [];
      const roots = dqs.length ? dqs.flatMap(d => traceDqRoots(d)).slice(0, 3) : [];
      desc = { type: c.kind, battleId: +c.id, area: c.area, eventRoots: roots.length ? roots : undefined };
    } else if (c.kind === 'movie') {
      key = `movie:${c.scene}:${c.groupId}`;
      desc = { type: 'movie', scene: c.scene, sceneName: c.sceneName, groupId: +c.groupId, groupName: c.groupName };
    } else if (c.kind === 'map_talk') {
      key = `map_talk:${c.id}`;
      desc = { type: 'map_talk', talkGroup: c.id, npc: c.npc };
    }
    if (key && !seen.has(key)) {
      seen.add(key);
      out.push(desc);
    }
  }
  return out.length ? out : [{ type: 'reward_id', rewardId: +rid }];
}

function traceTalkGroupSources(talkGroupId) {
  const dqs = dqByTalkGroup[talkGroupId] || [];
  if (dqs.length === 0) return [{ entryType: 'talk_group', talkGroup: +talkGroupId }];
  const roots = dqs.flatMap(d => traceDqRoots(d));
  const seen = new Set();
  return roots.filter(x => {
    const k = JSON.stringify(x);
    if (seen.has(k)) return false;
    seen.add(k);
    return true;
  }).slice(0, 6);
}

// ── Build Store, Mining, Appraisal Box, and Crafting Indexes ─────────────────

// Stores index
const storesById = Object.create(null);
const itemStoreSources = Object.create(null);
for (const r of storeTsv.rows) {
  const sid = r[0];
  if (!storesById[sid]) {
    const rounds = plotStoreRounds[sid] || null;
    const openers = storeOpeners[sid] || [];
    const uniqOpeners = [];
    const seenOp = new Set();
    for (const o of openers) {
      const k = `${o.npcId}:${o.npc}`;
      if (!seenOp.has(k)) { seenOp.add(k); uniqOpeners.push(o.npc); }
    }
    let label = '';
    if (rounds) {
      const minR = Math.min(...rounds), maxR = Math.max(...rounds);
      label = rounds.length === 1
        ? `养成商店·光棍节(${roundToDate(minR)})`
        : `养成商店(${roundToDate(minR)}~${roundToDate(maxR)},共${rounds.length}回合)`;
    } else if (uniqOpeners.length) {
      label = `大地图商店(${uniqOpeners.join('/')})`;
    } else {
      label = `商店#${sid}`;
    }
    storesById[sid] = {
      id: +sid,
      kind: rounds ? 'develop' : 'world',
      label,
      rounds: rounds || undefined,
      dateRange: rounds ? `${roundToDate(Math.min(...rounds))}~${roundToDate(Math.max(...rounds))}` : undefined,
      npcs: uniqOpeners.length ? uniqOpeners : undefined,
      items: []
    };
  }
  const iid = r[5];
  const it = itemById[iid];
  storesById[sid].items.push({
    itemId: +iid,
    name: it ? it[1] : iid,
    buyPrice: it ? parseInt(it[6], 10) || 0 : 0,
    limit: parseInt(r[6], 10) || 0
  });
  (itemStoreSources[iid] = itemStoreSources[iid] || []).push({
    type: 'store',
    storeId: +sid,
    storeLabel: storesById[sid].label,
    rounds: storesById[sid].rounds,
    price: it ? parseInt(it[6], 10) || 0 : 0
  });
}

// MiningData index
const miningBoxByItem = Object.create(null);
for (const r of miningTsv.rows) {
  miningBoxByItem[r[1]] = { combo: +r[6], kind: +r[4], qty: +r[2] };
}

// Appraisal boxes (iRecover == 7) -> target item
const appraisalSourcesByItem = Object.create(null);
for (const r of itemTsv.rows) {
  for (const idx of [13, 17, 21]) {
    if (r[idx] === '7' && r[idx + 1] && r[idx + 1] !== '0') {
      const boxId = r[0];
      const outItemId = r[idx + 1];
      const needApp = +r[idx + 2];
      // Exclude secret manuals (9200xx -> 9200xx精要) from appraisal boxes
      if (boxId.startsWith('920')) continue;
      const mine = miningBoxByItem[boxId];
      (appraisalSourcesByItem[outItemId] = appraisalSourcesByItem[outItemId] || []).push({
        type: mine ? 'mining_box' : 'appraisal_box',
        boxId: +boxId,
        boxName: r[1],
        needAppraisal: needApp,
        minCombo: mine ? mine.combo : undefined
      });
    }
  }
}

// Forging / Alchemy / Cooking recipe mapping (AlchemyScene.iSuccessItemID + AlchemyProduceData)
const recipeOutputById = Object.create(null);
for (const r of alchemySceneTsv.rows) {
  if (r[0] && r[5] && r[5] !== '0' && !recipeOutputById[r[0]]) {
    recipeOutputById[r[0]] = r[5];
  }
}
// Also supplement with BlacksmithData (19 rows)
for (const r of blacksmithTsv.rows) {
  if (r[0] && r[2] && r[2] !== '0' && !recipeOutputById[r[0]]) {
    recipeOutputById[r[0]] = r[2];
  }
}

// Blueprint items (iTtemType == 4, iRecover == 19 -> recipeId)
const blueprintByRecipeId = Object.create(null);
for (const r of itemTsv.rows) {
  if (r[2] === '1' && r[3] === '4') {
    for (const idx of [13, 17, 21]) {
      if (r[idx] === '19' && r[idx + 2] && r[idx + 2] !== '0') {
        blueprintByRecipeId[r[idx + 2]] = { itemId: +r[0], name: r[1] };
      }
    }
  }
}

// Build crafting recipe map by output item ID
const craftRecipesByOutput = Object.create(null);
const allForgeRecipes = [];
for (const r of alchemyProdTsv.rows) {
  const rid = r[0];
  const pType = +r[1]; // 0=炼丹, 1=厨艺, 2=打铁
  const outId = recipeOutputById[rid];
  const ab = abilityBookById[rid];
  const mats = [];
  for (let i = 2; i <= 10; i += 2) {
    if (r[i] && r[i] !== '0') {
      const mIt = itemById[r[i]];
      mats.push({ itemId: +r[i], name: mIt ? mIt[1] : r[i], count: +r[i + 1] });
    }
  }
  const bp = blueprintByRecipeId[rid] || null;
  const rec = {
    recipeId: +rid,
    category: pType === 2 ? 'blacksmith' : pType === 0 ? 'alchemy' : 'cooking',
    name: ab ? ab[2] : (outId && itemById[outId] ? itemById[outId][1] : rid),
    outputItemId: outId ? +outId : null,
    outputItemName: outId && itemById[outId] ? itemById[outId][1] : null,
    needLevel: +r[12],
    materials: mats,
    blueprintItemId: bp ? bp.itemId : null,
    blueprintName: bp ? bp.name : null
  };
  if (outId) {
    (craftRecipesByOutput[outId] = craftRecipesByOutput[outId] || []).push(rec);
  }
  if (pType === 2) allForgeRecipes.push(rec);
}

// Helper: trace ALL sources of any itemId (with depth limit to trace boxes -> box sources)
function traceItemSources(itemId, depth = 0) {
  const sid = String(itemId);
  const sources = [];
  // 1. Stores
  for (const s of (itemStoreSources[sid] || [])) sources.push(s);
  // 1b. Direct chest items (TreasureBox.iItem col 7)
  for (const c of (itemChestSources[sid] || [])) sources.push(c);
  // 2. TalkManager direct grant
  for (const g of (talkGrants.item[sid] || [])) {
    sources.push({
      type: 'develop_talk',
      talkGroup: +g.talkGroup,
      amount: g.amount,
      roots: traceTalkGroupSources(g.talkGroup)
    });
  }
  // 3. RewardData grant (quests, chests, battles, movies, map talk)
  for (const g of (rewardGrants.item[sid] || [])) {
    sources.push({
      type: 'reward',
      rewardId: +g.rewardId,
      amount: g.amount,
      callers: summarizeRewardCallers(g.rewardId)
    });
  }
  // 4. Mining / Appraisal boxes
  for (const b of (appraisalSourcesByItem[sid] || [])) {
    const entry = { ...b };
    if (b.type === 'appraisal_box' && depth < 1) {
      entry.boxSources = traceItemSources(b.boxId, depth + 1);
    }
    sources.push(entry);
  }
  // 5. Crafting (Blacksmith / Alchemy)
  for (const c of (craftRecipesByOutput[sid] || [])) {
    const entry = {
      type: c.category,
      recipeId: c.recipeId,
      needLevel: c.needLevel,
      materials: c.materials
    };
    if (c.blueprintItemId) {
      entry.blueprintItemId = c.blueprintItemId;
      entry.blueprintName = c.blueprintName;
    }
    sources.push(entry);
  }
  return sources;
}

// Helper: trace AbilityBook unlock sources (for recipes / blueprints unlocked directly by GType=19 / Reward 19)
function traceAbilitySources(abilityId) {
  const aid = String(abilityId);
  const sources = [];
  for (const g of (talkGrants.ability[aid] || [])) {
    sources.push({ type: 'develop_talk', talkGroup: +g.talkGroup, roots: traceTalkGroupSources(g.talkGroup) });
  }
  for (const g of (rewardGrants.ability[aid] || [])) {
    sources.push({ type: 'reward', rewardId: +g.rewardId, callers: summarizeRewardCallers(g.rewardId) });
  }
  if (blueprintByRecipeId[aid]) {
    const bp = blueprintByRecipeId[aid];
    sources.push({
      type: 'blueprint_item',
      itemId: bp.itemId,
      name: bp.name,
      itemSources: traceItemSources(bp.itemId, 1)
    });
  }
  return sources;
}

// ── 1. MARTIAL ARTS (Routines) ───────────────────────────────────────────────

const manualByRoutine = Object.create(null);
const manualByNeigong = Object.create(null);
for (const r of itemTsv.rows) {
  for (const idx of [13, 17, 21]) {
    if (r[idx] === '20' && r[idx + 2] && r[idx + 2] !== '0') {
      manualByRoutine[r[idx + 2]] = {
        itemId: +r[0],
        name: r[1],
        useLimit: decodeUseLimit(r[29]),
        tip: stripColorTags(r[5])
      };
    }
    if (r[idx] === '23' && r[idx + 2] && r[idx + 2] !== '0') {
      manualByNeigong[r[idx + 2]] = {
        itemId: +r[0],
        name: r[1],
        useLimit: decodeUseLimit(r[29]),
        tip: stripColorTags(r[5])
      };
    }
  }
}

const playerRoutineIds = new Set();
for (const k of Object.keys(talkGrants.routine)) playerRoutineIds.add(k);
for (const k of Object.keys(rewardGrants.routine)) playerRoutineIds.add(k);
for (const k of Object.keys(manualByRoutine)) playerRoutineIds.add(k);
// Verify starting routine or 70xxx
const unused70 = [];
for (const r of routineTsv.rows) {
  if (r[0].startsWith('70') && !playerRoutineIds.has(r[0])) {
    unused70.push({ id: +r[0], name: r[1] });
  }
}

function parseSkill(skillId, learnLv) {
  const s = abilityById[skillId];
  if (!s) return null;
  const condIds = (s[13] || '').split(',').map(x => x.trim()).filter(x => x && x !== '0');
  const conditions = condIds.map(cid => condById[cid] || { id: +cid, name: cid, desc: '' });
  return {
    skillId: +skillId,
    name: s[1],
    learnLevel: learnLv,
    minDamage: +s[8],
    maxDamage: +s[9],
    mpCost: +s[10],
    cd: +s[11],
    range: +s[6],
    aoe: +s[7],
    targetArea: +s[5], // 0=单体/溅射, 1=直线, 2=扇形, 3=自身周围
    targetType: +s[4],
    afterMove: s[12] === '1',
    conditions
  };
}

const martialArts = [...playerRoutineIds]
  .sort((a, b) => +a - +b)
  .map(rid => {
    const r = routineById[rid];
    if (!r) return null;
    const skills = [];
    if (r[4] && r[4] !== '0') skills.push(parseSkill(r[4], 1));
    if (r[5] && r[5] !== '0') skills.push(parseSkill(r[5], +r[6] || 1));
    if (r[7] && r[7] !== '0') skills.push(parseSkill(r[7], +r[8] || 1));

    const sources = [];
    for (const g of (talkGrants.routine[rid] || [])) {
      sources.push({ type: 'develop_talk', talkGroup: +g.talkGroup, roots: traceTalkGroupSources(g.talkGroup) });
    }
    for (const g of (rewardGrants.routine[rid] || [])) {
      sources.push({ type: 'reward', rewardId: +g.rewardId, callers: summarizeRewardCallers(g.rewardId) });
    }
    const manual = manualByRoutine[rid] || null;
    if (manual) {
      sources.push({
        type: 'secret_manual',
        itemId: manual.itemId,
        name: manual.name,
        useLimit: manual.useLimit.map(u => u.text),
        itemSources: traceItemSources(manual.itemId)
      });
    }

    const rType = +r[11];
    const wearType = +r[3];
    const specParts = (r[12] || '0,0').split(',').map(Number);
    const specPct = +(r[13] || 0);
    const specialAdd = (specPct > 0 && !(specParts[0] === 0 && specParts[1] === 0))
      ? { propGroup: specParts[0], propIndex: specParts[1], propName: propName(specParts[0], specParts[1]), percent: specPct }
      : (specPct > 0 ? { propGroup: 0, propIndex: 0, propName: propName(0, 0), percent: specPct } : null);
    return {
      id: +rid,
      name: r[1],
      category: ROUTINE_CATEGORY_NAMES[wearType] || WEAPON_TYPE_NAMES[wearType] || `类型${wearType}`,
      wearWeaponType: wearType,
      wearWeaponName: WEAPON_TYPE_NAMES[wearType] || `类型${wearType}`,
      routineType: rType,
      specialAdd,
      expTier: +r[9],
      skills: skills.filter(Boolean),
      secretManual: manual ? { itemId: manual.itemId, name: manual.name, useLimit: manual.useLimit.map(u => u.text) } : null,
      sources
    };
  })
  .filter(Boolean);

// ── 2. NEIGONG (14 Protagonist Inner Kungfu) ─────────────────────────────────

const neigongList = neigongUpTsv.rows.map(ur => {
  const nid = ur[0];
  const bn = neigongById[nid];
  const lv1 = (ur[1] || '0,0,0,0,0,0').split(',').map(Number);
  // Sum across Lv1..Lv10 (upgrades happen Lv1->2..Lv9->10 = 9 steps; Lv10 column is 0,0,0,0,0,0)
  const total = [0, 0, 0, 0, 0, 0];
  for (let lv = 1; lv <= 10; lv++) {
    const parts = (ur[lv] || '0,0,0,0,0,0').split(',').map(Number);
    for (let j = 0; j < 6; j++) total[j] += (parts[j] || 0);
  }
  // Parse BattleNeigong passive effect tuples (col 7+, stride 6)
  const rawEffects = [];
  if (bn) {
    for (let i = 7; i + 5 < bn.length; i += 6) {
      if (bn[i] === '' && bn[i + 1] === '') break;
      const et = +bn[i], acc = +bn[i + 1], pct = +bn[i + 2], v1 = +bn[i + 3], v2 = +bn[i + 4], lim = +bn[i + 5];
      if (et === 0 && acc === 0 && pct === 0 && v1 === 0 && v2 === 0 && lim === 0) continue;
      rawEffects.push({
        effectType: et,
        accumulate: acc,
        percent: pct,
        value1: v1,
        value2: v2,
        valueLimit: lim,
        condName: condById[String(v2)] ? condById[String(v2)].name : (condById[String(v1)] ? condById[String(v1)].name : undefined)
      });
    }
  }
  const sources = [];
  for (const g of (talkGrants.neigong[nid] || [])) {
    sources.push({ type: 'develop_talk', talkGroup: +g.talkGroup, roots: traceTalkGroupSources(g.talkGroup) });
  }
  for (const g of (rewardGrants.neigong[nid] || [])) {
    sources.push({ type: 'reward', rewardId: +g.rewardId, callers: summarizeRewardCallers(g.rewardId) });
  }
  const manual = manualByNeigong[nid] || null;
  if (manual) {
    sources.push({
      type: 'secret_manual',
      itemId: manual.itemId,
      name: manual.name,
      useLimit: manual.useLimit.map(u => u.text),
      itemSources: traceItemSources(manual.itemId)
    });
  }
  return {
    id: +nid,
    name: bn ? bn[1] : nid,
    expTier: bn ? +bn[3] : 0,
    desc: bn ? stripColorTags(bn[2]) : '',
    perLevel: { atk: lv1[0], def: lv1[1], hp: lv1[2], mp: lv1[3], lightExp: lv1[4], poison: lv1[5] },
    maxTotalGain: { atk: total[0], def: total[1], hp: total[2], mp: total[3], lightExp: total[4], poison: total[5] },
    hasZhenYuanHuTi: rawEffects.some(e => e.value2 === 700009),
    rawEffects,
    secretManual: manual ? { itemId: manual.itemId, name: manual.name, useLimit: manual.useLimit.map(u => u.text) } : null,
    sources
  };
});

// ── 3. EQUIPMENT & BLUEPRINTS ────────────────────────────────────────────────

function decodeEquipStats(r) {
  const stats = {};
  const conditions = [];
  const baseProps = [];
  for (const idx of [13, 17, 21]) {
    const code = +r[idx];
    const arg = +r[idx + 1];
    const val = +r[idx + 2];
    if (!code) continue;
    switch (code) {
      case 1: baseProps.push({ prop: propName(0, arg), value: val }); break;
      case 10: stats.crit = (stats.crit || 0) + val; break;
      case 11: stats.dodge = (stats.dodge || 0) + val; break;
      case 12: stats.counter = (stats.counter || 0) + val; break;
      case 13: stats.atk = (stats.atk || 0) + val; break;
      case 14: stats.def = (stats.def || 0) + val; break;
      case 15: {
        const cid = arg || val;
        if (cid) {
          const c = condById[String(cid)];
          conditions.push(c ? { id: cid, name: c.name, desc: c.desc } : { id: cid, name: String(cid), desc: '' });
        }
        break;
      }
      case 21: stats.antiCrit = (stats.antiCrit || 0) + val; break;
      case 22: stats.antiCounter = (stats.antiCounter || 0) + val; break;
      default: stats[`code_${code}`] = { arg, val };
    }
  }
  if (baseProps.length) stats.baseProps = baseProps;
  if (conditions.length) stats.conditions = conditions;
  return stats;
}

const equipmentItems = [];
const blueprintItems = [];
for (const r of itemTsv.rows) {
  if (r[2] !== '1') continue;
  const tType = +r[3]; // 1=武器, 2=防具, 3=饰品, 4=打铁图纸
  if (tType === 4) {
    const recipeId = +(r[15] || 0);
    const outId = recipeOutputById[String(recipeId)];
    blueprintItems.push({
      id: +r[0],
      name: r[1],
      recipeId,
      outputItemId: outId ? +outId : null,
      outputItemName: outId && itemById[outId] ? itemById[outId][1] : null,
      buyPrice: parseInt(r[6], 10) || 0,
      sources: traceItemSources(r[0])
    });
    continue;
  }
  const slot = tType === 1 ? 'weapon' : tType === 2 ? 'armor' : 'accessory';
  const armsType = +r[27];
  const craftList = craftRecipesByOutput[r[0]] || [];
  const craftInfo = craftList.map(c => ({
    recipeId: c.recipeId,
    needLevel: c.needLevel,
    materials: c.materials,
    blueprintItemId: c.blueprintItemId,
    blueprintName: c.blueprintName,
    recipeUnlockSources: traceAbilitySources(c.recipeId)
  }));
  equipmentItems.push({
    id: +r[0],
    name: r[1],
    slot,
    weaponType: slot === 'weapon' ? armsType : null,
    weaponCategory: slot === 'weapon' ? (WEAPON_TYPE_NAMES[armsType] || `类型${armsType}`) : null,
    buyPrice: parseInt(r[6], 10) || 0,
    sellPrice: parseInt(r[7], 10) || 0,
    useLimit: decodeUseLimit(r[29]).map(u => u.text),
    stats: decodeEquipStats(r),
    sources: traceItemSources(r[0]),
    craftRecipes: craftInfo.length ? craftInfo : undefined
  });
}

// ── 4. TACTICS (14天书 + 2基础策略) ───────────────────────────────────────────

const tacticUnlockMap = {
  12001: { prelude: '6002101', main: '6000301', battle: '900011', winTalk: '6000303' },
  12002: { prelude: '6002102', main: '6000401', battle: '900012', winTalk: '6000403' },
  12003: { prelude: '6002103', main: '6000501', battle: '900013', winTalk: '6000503' },
  12004: { prelude: '6002104', main: '6000601', battle: '900014', winTalk: '6000603' },
  12005: { prelude: '6002105', main: '6000701', battle: '900015', winTalk: '6000703' },
  12006: { prelude: '6002106', main: '6000801', battle: '900016', winTalk: '6000803' },
  12007: { prelude: '6002107', main: '6000901', battle: '900017', winTalk: '6000903' },
  12008: { prelude: '6002108', main: '6001001', battle: '900018', winTalk: '6001003' },
  12009: { prelude: '6002109', main: '6001101', battle: '900019', winTalk: '6001103' },
  12010: { prelude: '6002110', main: '6001201', battle: '900020', winTalk: '6001203' },
  12011: { prelude: '6002111', main: '6001301', battle: '900021', winTalk: '6001303' },
  12012: { prelude: '6002113', main: '6001501', battle: '900023', winTalk: '6001503' },
  12013: { prelude: '6002112', main: '6001401', battle: '900022', winTalk: '6001403' },
  12014: { prelude: '6002114', main: '6001601', battle: '900024', winTalk: '6001603' }
};

const tactics = tacticTsv.rows.map(r => {
  const tid = +r[0];
  const condIds = (r[8] || '').split(',').map(x => x.trim()).filter(x => x && x !== '0');
  const m = tacticUnlockMap[tid];
  let unlock = null;
  if (m) {
    const preDq = dqById[m.prelude];
    const mainDq = dqById[m.main];
    const preCond = preDq ? decodeDqConditions(preDq) : null;
    const mainCond = mainDq ? decodeDqConditions(mainDq) : null;
    unlock = {
      preludeEventId: +m.prelude,
      preludePool: preDq ? POOL_NAMES[+preDq[1]] : null,
      preludeConditions: preCond ? preCond.list.map(c => c.text) : [],
      unlockEventId: +m.main,
      unlockPool: mainDq ? POOL_NAMES[+mainDq[1]] : null,
      unlockConditions: mainCond ? mainCond.list.map(c => c.text) : [],
      battleId: +m.battle,
      note: tid === 12014
        ? 'v1.0.3.1中6002114/6001601在DevelopQuestData为iType=0且无Plot/闲逛入口（未接入紧急池，需核对实际触发入口或确认原版是否遗漏）'
        : undefined
    };
  } else if (tid === 12015) {
    unlock = { note: '早期教学对话(Talk 2022001)解锁' };
  } else if (tid === 12016) {
    unlock = { note: '默认内置基础策略' };
  }
  return {
    id: tid,
    name: r[1],
    desc: stripColorTags(r[2]),
    cost: +r[4],
    targetFaction: +r[5],
    targetType: +r[6],
    targetWeapon: +r[7],
    targetWeaponName: +r[7] ? (WEAPON_TYPE_NAMES[+r[7]] || String(r[7])) : '全体/通用',
    conditions: condIds.map(cid => condById[cid] || { id: +cid, name: cid, desc: '' }),
    unlock
  };
});

// ── 5. TALENTS (All 25) ──────────────────────────────────────────────────────

const TALENT_GROUP_NAMES = { 1: '工作型', 2: '武学型', 3: '性格型' };
const TALENT_UNLOCK_TEXT = {
  '0,0': '开局自带',
  '1,1': '通关任意主线结局1次',
  '2,31047': '解锁成就31047「左拥右抱」(观看电影20000037)',
  '3,1': '解锁成就10007「宝藏王」或20007「富甲天下」(金钱≥50万)',
  '4,1': '解锁成就21012「情圣」(后宫子结局68)',
  '5,1': '携带「天生废柴」通关1次',
  '6,1': '成就31022「乞丐中的霸主」进度≥1(任意1个乞丐结局即可)'
};

const talents = talentTsv.rows.map(r => {
  const openRaw = r[2];
  const [ot, ov] = openRaw.split(',').map(Number);
  const effects = [];
  for (let i = 5; i + 2 < r.length; i += 3) {
    if (!r[i] || r[i] === '0') continue;
    effects.push({ type: +r[i], op: +r[i + 1], value: +r[i + 2] });
  }
  return {
    id: +r[0],
    group: +r[1],
    groupName: TALENT_GROUP_NAMES[+r[1]] || String(r[1]),
    name: r[3],
    desc: stripColorTags(r[4]),
    isDefault: ot === 0,
    unlockType: ot,
    unlockValue: ov,
    unlockText: TALENT_UNLOCK_TEXT[openRaw] || openRaw,
    effects
  };
});

// ── 6. CHESTS (All 111 TreasureBox) ──────────────────────────────────────────

function decodeRewardSummary(rid) {
  const list = rewardTuples[String(rid)] || [];
  return list.map(t => {
    switch (t.type) {
      case 1: return `${propName(0, +t.arg)}+${t.amount}`;
      case 2: return `${propName(1, +t.arg)}+${t.amount}`;
      case 3: return `${propName(2, +t.arg)}+${t.amount}`;
      case 4: return `${propName(3, +t.arg)}+${t.amount}`;
      case 5: return `${propName(4, +t.arg)}+${t.amount}`;
      case 6: return `${npcName[t.arg] || t.arg}好感${t.amount >= 0 ? '+' : ''}${t.amount}`;
      case 7: return `${(itemById[t.arg] && itemById[t.arg][1]) || t.arg}×${t.amount}`;
      case 13: return `称号#${t.arg}`;
      case 14: return `金钱${t.amount >= 0 ? '+' : ''}${t.amount}`;
      case 16: return `武功:${(routineById[t.arg] && routineById[t.arg][1]) || t.arg}`;
      case 17: return `心法:${(neigongById[t.arg] && neigongById[t.arg][1]) || t.arg}`;
      case 19: return `图鉴/配方:${(abilityBookById[t.arg] && abilityBookById[t.arg][2]) || t.arg}`;
      case 27: return `攻击+${t.amount}`;
      case 28: return `防御+${t.amount}`;
      case 40: return t.arg === '0' ? `离队:${(battleCharById[String(t.amount)] && battleCharById[String(t.amount)][1]) || t.amount}` : `入队:${(battleCharById[String(t.amount)] && battleCharById[String(t.amount)][1]) || t.amount}`;
      default: return `(${t.type},${t.arg},${t.amount})`;
    }
  });
}

const chests = boxTsv.rows.map(r => {
  const mapCode = r[0].slice(0, 5);
  const directItem = r[7] && r[7] !== '0' ? itemById[r[7]] : null;
  const keyItem = r[3] && r[3] !== '0' ? itemById[r[3]] : null;
  const rewards = decodeRewardSummary(r[6]);
  if (directItem) rewards.push(`${directItem[1]}×1(直发)`);
  return {
    boxId: r[0],
    map: mapCode,
    mapName: mapName[mapCode] || mapCode,
    boxType: +r[1], // 0=直接开, 1=需要钥匙/任务, 2=推箱子小游戏
    needQuest: r[2] !== '0' ? r[2] : null,
    keyItem: keyItem ? { itemId: +r[3], name: keyItem[1] } : null,
    moveCount: +r[4],
    level: +r[5],
    rewardId: +r[6],
    rewards
  };
});

// ── 7. TITLES (All 42) ───────────────────────────────────────────────────────

const titles = titleTsv.rows.map(r => {
  const tid = r[0];
  const sources = [];
  if (tid === '10001') sources.push({ type: 'default', note: '开局默认称号' });
  for (const g of (talkGrants.title[tid] || [])) {
    sources.push({ type: 'develop_talk', talkGroup: +g.talkGroup, roots: traceTalkGroupSources(g.talkGroup) });
  }
  for (const g of (rewardGrants.title[tid] || [])) {
    sources.push({ type: 'reward', rewardId: +g.rewardId, callers: summarizeRewardCallers(g.rewardId) });
  }
  return {
    id: +tid,
    name: r[1],
    desc: stripColorTags(r[2]),
    sources
  };
});

// ── 8. WANDER EVENTS (All 208 iType 4..12) ───────────────────────────────────

// Load WanderPicker's curated events.txt (208 wander events: EventID|标题|头像|标签|简述|主人物名)
const wpEventsPath = path.join(ROOT, 'WanderPicker', 'events.txt');
const wpMeta = Object.create(null);
if (fs.existsSync(wpEventsPath)) {
  const lines = fs.readFileSync(wpEventsPath, 'utf8').split(/\r?\n/);
  for (const raw of lines) {
    const line = raw.trim();
    if (!line || line.startsWith('#')) continue;
    const p = line.split('|');
    if (p.length < 2) continue;
    wpMeta[p[0].trim()] = {
      title: (p[1] || '').trim(),
      avatars: (p[2] || '').split(',').map(s => s.trim()).filter(Boolean),
      tags: (p[3] || '').split(',').map(s => s.trim()).filter(Boolean),
      summary: (p[4] || '').trim(),
      primaryNpc: (p[5] || '').trim() || null
    };
  }
}

// Collect key rewards granted along a wander event's chain (depth<=4)
function collectEventChainRewards(startId) {
  const found = new Set();
  const seen = new Set();
  const q = [{ id: startId, d: 0 }];
  while (q.length) {
    const cur = q.shift();
    if (seen.has(cur.id) || cur.d > 4) continue;
    seen.add(cur.id);
    const r = dqById[cur.id];
    if (!r) continue;
    const talkG = r[5] === '0' ? r[6] : null;
    if (talkG && talkG !== '0') {
      // check talk grants
      for (const [rid, arr] of Object.entries(talkGrants.routine)) {
        if (arr.some(x => x.talkGroup === talkG)) found.add(`武功:${(routineById[rid] && routineById[rid][1]) || rid}`);
      }
      for (const [nid, arr] of Object.entries(talkGrants.neigong)) {
        if (arr.some(x => x.talkGroup === talkG)) found.add(`心法:${(neigongById[nid] && neigongById[nid][1]) || nid}`);
      }
      for (const [iid, arr] of Object.entries(talkGrants.item)) {
        if (arr.some(x => x.talkGroup === talkG)) {
          const it = itemById[iid];
          if (it && (it[2] === '1' || iid.startsWith('920'))) found.add(`物品:${it[1]}`);
        }
      }
    }
    if (r[10] && r[10] !== '0') q.push({ id: r[10], d: cur.d + 1 });
    if (r[1] === '3' && r[5] === '5' && r[6] && r[6] !== '0') q.push({ id: r[6], d: cur.d + 1 });
  }
  return [...found];
}

const wanderEvents = dqTsv.rows
  .filter(r => +r[1] >= 4 && +r[1] <= 12)
  .map(r => {
    const cond = decodeDqConditions(r);
    const meta = wpMeta[r[0]] || null;
    const isPermanent = cond.roundEnd === null || cond.roundEnd >= 180;
    return {
      id: +r[0],
      poolType: +r[1],
      location: POOL_NAMES[+r[1]].replace(/^闲逛·/, ''),
      title: meta ? meta.title : null,
      summary: meta ? meta.summary : null,
      tags: meta ? meta.tags : [],
      primaryNpc: meta ? meta.primaryNpc : null,
      avatars: meta ? meta.avatars : [],
      roundStart: cond.roundStart,
      roundEnd: cond.roundEnd,
      isPermanent,
      window: cond.roundStart
        ? `${roundToDate(cond.roundStart)}~${isPermanent ? '养成末' : roundToDate(cond.roundEnd)}`
        : '长期有效',
      conditions: cond.list.filter(c => c.code !== 7).map(c => c.text),
      endEventType: +r[5],
      chainNext: r[10] && r[10] !== '0' ? +r[10] : null,
      saveFlag: r[12] === '1',
      keyRewards: collectEventChainRewards(r[0])
    };
  });

// ── 9. WORLD QUESTS (Dukang / Luoyang / Hangzhou / Chengdu / Wangyou / Companions) ──

function extractMapQuests(prefixes) {
  const arr = Array.isArray(prefixes) ? prefixes : [prefixes];
  return questTsv.rows
    .filter(r => arr.some(p => r[0].startsWith(p)))
    .map(r => ({
      id: r[0],
      name: r[1],
      tip: r[3],
      openConditions: decodeQuestOpenConditions(r[6]).filter(c => c.code !== 10).map(c => c.text),
      finishConditions: decodeQuestFinishConditions(r[7]).filter(c => c.code !== 1).map(c => c.text),
      rewardId: r[11] !== '0' ? +r[11] : null,
      rewards: r[11] !== '0' ? decodeRewardSummary(r[11]) : [],
      repeatable: r[12] === '1'
    }));
}

// Lotus courses (忘忧谷七艺 50001..50008 -> 7000xxx..7700xxx)
const lotusBtns = devBtnTsv.rows
  .filter(r => +r[0] >= 50001 && +r[0] <= 50008)
  .map(r => ({ btnId: +r[0], name: r[1], phyCost: +r[19] }));

// Companions (RewardData type=40)
const companions = Object.entries(rewardGrants.companion)
  .map(([charId, arr]) => {
    const ch = battleCharById[charId];
    return {
      charId: +charId,
      name: ch ? ch[1] : charId,
      rank: ch ? ch[2] : '',
      hp: ch ? +ch[4] : 0,
      mp: ch ? +ch[5] : 0,
      sources: arr.map(x => ({ rewardId: +x.rewardId, callers: summarizeRewardCallers(x.rewardId) }))
    };
  })
  .sort((a, b) => a.charId - b.charId);

const worldQuests = {
  dukang: extractMapQuests('M0005'),
  luoyang: extractMapQuests(['M0001', 'M0003']),
  hangzhou: extractMapQuests(['M0013', 'M0025', 'M0028']),
  chengdu: extractMapQuests('M0019'),
  leshan: extractMapQuests('M0016'),
  lotusButtons: lotusBtns,
  companions
};

// ── Write All JSON Outputs ───────────────────────────────────────────────────

const META = {
  gameVersion: '1.0.3.1',
  source: 'Tale of Wuxia vanilla TextFiles + 33 scene movie dumps',
  generator: 'Common/tools/intel/extract-codex.js',
  generatedAt: new Date().toISOString().slice(0, 10)
};

function writeJson(name, payload) {
  const out = path.join(OUT_DIR, name);
  fs.writeFileSync(out, JSON.stringify({ _meta: META, ...payload }, null, 2) + '\n', 'utf8');
  console.log(`Wrote ${name} (${(fs.statSync(out).size / 1024).toFixed(1)} KB)`);
}

writeJson('martial-arts.json', { count: martialArts.length, unused70xxx: unused70, items: martialArts });
writeJson('neigong.json', { count: neigongList.length, items: neigongList });
writeJson('equipment.json', {
  counts: {
    weapons: equipmentItems.filter(e => e.slot === 'weapon').length,
    armors: equipmentItems.filter(e => e.slot === 'armor').length,
    accessories: equipmentItems.filter(e => e.slot === 'accessory').length,
    blueprints: blueprintItems.length,
    forgeRecipes: allForgeRecipes.length
  },
  items: equipmentItems,
  blueprints: blueprintItems,
  forgeRecipes: allForgeRecipes
});
writeJson('tactics.json', { count: tactics.length, items: tactics });
writeJson('talents.json', { count: talents.length, items: talents });
writeJson('stores.json', {
  count: Object.keys(storesById).length,
  developStores: Object.values(storesById).filter(s => s.kind === 'develop').sort((a, b) => a.id - b.id),
  worldStores: Object.values(storesById).filter(s => s.kind === 'world').sort((a, b) => a.id - b.id)
});
writeJson('chests.json', { count: chests.length, items: chests });
writeJson('titles.json', { count: titles.length, items: titles });
writeJson('wander-events.json', { count: wanderEvents.length, items: wanderEvents });
writeJson('world-quests.json', worldQuests);

// ── Optional Cross-Audit Against Community Excel TSVs ────────────────────────

const auditIdx = process.argv.indexOf('--audit-xlsx');
if (auditIdx !== -1 && process.argv[auditIdx + 1]) {
  const xDir = process.argv[auditIdx + 1];
  const lines = [];
  lines.push('# 侠客风云传攻略整合 V1.5 vs 游戏实测 v1.0.3.1 交叉核对报告');
  lines.push('');
  lines.push(`生成日期：${META.generatedAt}`);
  lines.push('');

  // 1. Equipment audit
  const eqTsv = fs.readFileSync(path.join(xDir, '03_装备大全.tsv'), 'utf8').split(/\r?\n/).filter(x => x.trim());
  const xlsxEquipNames = new Set();
  for (let i = 2; i < eqTsv.length; i++) {
    const col0 = eqTsv[i].split('\t')[0].trim();
    if (col0 && !/^(剑|刀|棍|拳套|暗器|短柄|琴|双武|防具|饰品)$/.test(col0)) {
      xlsxEquipNames.add(col0);
    }
  }
  const gameEquipNames = new Set(equipmentItems.map(e => e.name));
  const inGameNotXlsxEq = equipmentItems.filter(e => !xlsxEquipNames.has(e.name));
  const inXlsxNotGameEq = [...xlsxEquipNames].filter(n => !gameEquipNames.has(n));

  lines.push('## 一、装备大全核对');
  lines.push(`- 游戏实测装备数（武器+防具+饰品）：**${equipmentItems.length}**（武器 ${equipmentItems.filter(e=>e.slot==='weapon').length} / 防具 ${equipmentItems.filter(e=>e.slot==='armor').length} / 饰品 ${equipmentItems.filter(e=>e.slot==='accessory').length}）`);
  lines.push(`- 攻略表格列出装备名数：**${xlsxEquipNames.size}**`);
  lines.push(`- 游戏存在但攻略表未列出（含未投放/NPC专用/变体，**${inGameNotXlsxEq.length}** 件）：`);
  for (const e of inGameNotXlsxEq) {
    lines.push(`  - \`${e.id}\` ${e.name}（${e.weaponCategory || e.slot}，来源数=${e.sources.length}）`);
  }
  lines.push(`- 攻略表列出但游戏表无精确同名（别名/繁体/笔误，**${inXlsxNotGameEq.length}** 件）：`);
  for (const n of inXlsxNotGameEq) lines.push(`  - ${n}`);
  lines.push('');

  // 2. Martial arts & Neigong audit (strip Excel parenthetical scaling hints like "（软功）")
  const maTsv = fs.readFileSync(path.join(xDir, '04_武学大全.tsv'), 'utf8').split(/\r?\n/).filter(x => x.trim());
  const xlsxMaNames = new Set();
  for (let i = 2; i < maTsv.length; i++) {
    const cols = maTsv[i].split('\t');
    const nm = (cols[1] || '').replace(/\s*[（(][^）)]*[）)]\s*$/g, '').trim();
    if (nm) xlsxMaNames.add(nm);
  }
  const gameMaNames = new Set([...martialArts.map(m => m.name), ...neigongList.map(n => n.name)]);
  const missingMa = [...gameMaNames].filter(n => !xlsxMaNames.has(n));
  const extraMa = [...xlsxMaNames].filter(n => !gameMaNames.has(n));
  lines.push('## 二、武功与内功核对');
  lines.push(`- 游戏实测玩家可习武功：**${martialArts.length}** 门 + 内功：**${neigongList.length}** 本 = **${martialArts.length + neigongList.length}**`);
  lines.push(`- 攻略表格列出名称数：**${xlsxMaNames.size}**`);
  lines.push(`- 游戏可习但攻略表无精确同名（**${missingMa.length}**）：${missingMa.join('、') || '无'}`);
  lines.push(`- 攻略表列出但游戏无精确同名（别名/笔误，**${extraMa.length}**）：${extraMa.join('、') || '无'}`);
  lines.push('');

  // 3. Talents audit
  const talTsv = fs.readFileSync(path.join(xDir, '07_天赋.tsv'), 'utf8').split(/\r?\n/).filter(x => x.trim());
  const xlsxTalNames = new Set(talTsv.map(l => (l.split('\t')[1] || l.split('\t')[0] || '').trim()).filter(Boolean));
  lines.push('## 三、天赋核对');
  lines.push(`- 游戏实测天赋总计：**${talents.length}**（开局自带 16 + 可解锁 9）`);
  lines.push(`- 关键纠偏点：`);
  lines.push('  - 「天生废柴」(216) 实际解锁条件为成就 31022 进度≥1（即**任意 1 个乞丐结局即可**，无需集齐 5 种）。');
  lines.push('  - 「多愁善感」(207) / 「技艺高手」(208) 表格常漏写隐藏效果：艺能/生产上限均 +20（封顶 120）。');
  lines.push('  - 「武器大师」(211) 包含双武修炼经验 +50% 及双武上限 120（`(49,2,50)`、`(99,0,20)`）。');
  lines.push('');

  // 4. Special findings
  lines.push('## 四、核心实测勘误与补漏');
  lines.push('- **杜康村支线任务**：攻略 Excel 第 9 页仅贴图无文字，已从 `QuestDataManager`（M0005*）+ `RewardData` + `TreasureBox` 全量还原结构化数据。');
  lines.push('- **送礼一览表**：攻略 Excel 第 18 页仅含外链，本仓 `intel/gifts.md` 已完整收录 421 件礼物 × 46 NPC 实测表。');
  lines.push('- **日月神功(60002)**：每回合累进攻防并非固定+40，实测表 `BattleNeigong` 为每回合随机 `40~60`，上限 `400`。');
  lines.push('- **全 14 本内功隐藏通用词条**：实测 `BattleNeigong` 全 14 本均挂有「气血>80% 触发 700009 真元护体（内伤免疫）」。');
  lines.push('- **14 天书·唯我毒尊(12013)**：前置 6002112 与正式事件 6001401 均带有隐藏互斥条件 `cond 14: 7910001未完成`（触发五毒宝典/沈澜线后即关闭！），攻略需重点预警。');
  lines.push('- **14 天书·惺惺相惜(12014)**：在 v1.0.3.1 原版 `DevelopQuestData` 中 `6002114` 与 `6001601` 均为 `iType=0` 且无 `PlotData` / 紧急池入口——待专项实测复核是否存在场景触发或原版遗漏。');
  lines.push('- **养成历法**：每月精确为 **5 回合**（初/上旬/中旬/下旬/底），全养成共 **180 回合**（1年9月初 ~ 4年8月底）；光棍节商店精确落在第 12 / 72 / 132 回合。');

  fs.mkdirSync(REVERSE_DIR, { recursive: true });
  const auditPath = path.join(REVERSE_DIR, 'xlsx-audit.md');
  fs.writeFileSync(auditPath, escapeLiteralTildes(lines.join('\n') + '\n'), 'utf8');
  console.log(`Wrote audit report -> ${auditPath}`);
}
