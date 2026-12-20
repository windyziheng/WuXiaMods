// Analyze movie-event graphs for ending triggers & conditions.
// Usage: node Mods/Common/tools/intel/analyze-movies.js
const fs = require('fs');
const path = require('path');
const { escapeLiteralTildes } = require('./md-escape');
const ROOT = path.resolve(__dirname, '..', '..', '..');
const A = path.join(ROOT, 'AnswerHighlight', 'analysis');
const MOV = path.join(ROOT, 'Common', 'docs', 'intel', 'reverse', 'movies');

function readTsv(file) {
  const lines = fs.readFileSync(file, 'utf8').split(/\n/).map(l => l.replace(/\r+$/, ''));
  const header = lines[1].replace(/^#/, '').split('\t');
  const rows = [];
  for (let i = 2; i < lines.length; i++) {
    if (!lines[i].trim()) continue;
    rows.push(lines[i].split('\t'));
  }
  return { header, rows };
}

// ---- RewardData: rid -> [type, a, b, c]
const reward = {};
for (const r of readTsv(path.join(A, 'textfile-RewardData.txt')).rows) {
  const m = (r[1] || '').match(/^\(([^)]*)\)/);
  if (m) reward[r[0]] = m[1].split(',').map(s => s.trim());
}
const endByReward = {}; // rewardID -> endID (type 35)
for (const [rid, t] of Object.entries(reward)) if (t[0] === '35') endByReward[rid] = t[1];

// ---- MapTalkManager: groupID -> rows
const mapTalk = {};
{
  const { header, rows } = readTsv(path.join(A, 'textfile-MapTalkManager.txt'));
  const gi = header.indexOf('iGiftID');
  for (const r of rows) {
    const g = r[0];
    (mapTalk[g] = mapTalk[g] || []).push({ order: r[1], npc: r[2], text: r[6], gifts: r[gi], next: r[20], btns: [r[8], r[9], r[10], r[11], r[12], r[13], r[14], r[15], r[16], r[17], r[18], r[19]] });
  }
}

// ---- TalkManager: groupID -> rows ; sEndMovie index
const talk = {};
let talkEndMovieIdx = 31;
{
  const { header, rows } = readTsv(path.join(A, 'textfile-TalkManager.txt'));
  talkEndMovieIdx = header.indexOf('sEndMovie');
  for (const r of rows) {
    const g = r[0];
    (talk[g] = talk[g] || []).push(r);
  }
}
const talkByEndMovie = {}; // movieGroupID -> [{talkGroup, order, text}]
for (const [g, rows] of Object.entries(talk)) {
  for (const r of rows) {
    const em = r[talkEndMovieIdx];
    if (em && em !== '0') (talkByEndMovie[em] = talkByEndMovie[em] || []).push({ g, order: r[1], text: r[3] });
  }
}

// ---- NpcData names
const npcName = {};
{
  const { header, rows } = readTsv(path.join(A, 'textfile-NpcData.txt'));
  const ni = header.indexOf('sNpcName');
  for (const r of rows) npcName[r[0]] = r[ni];
}

// ---- DevelopQuestData (for flag sources)
const develop = {};
{
  const { header, rows } = readTsv(path.join(A, 'textfile-DevelopQuestData.txt'));
  for (const r of rows) develop[r[0]] = r;
}

const PROP = [
  ['实战', '武学', '道德', '名声', '悟性', '气血', '内力'],
  ['眼功', '耳功', '软功', '硬功', '轻功', '内功'],
  ['拳掌', '指爪', '腿法', '剑法', '刀法', '棍法', '短柄', '暗器', '琴功', '双武'],
  ['挖矿', '打猎', '钓鱼', '采药', '炼丹', '打铁', '鉴定', '捉毒', '厨艺'],
  ['乐理', '棋艺', '毒术', '医术', '绘画', '书法', '酒艺', '花卉', '茶道'],
];
function propName(g, i) { return (PROP[g] && PROP[g][i]) || `g${g}i${i}`; }

// ---- parse movie dumps
function parseNodeLine(line) {
  const body = line.replace(/^\s*node\[\d+\]\s*/, '');
  const parts = body.split(/  (?=[A-Za-z]\w*=)/);
  const o = {};
  for (const p of parts) {
    const eq = p.indexOf('=');
    if (eq < 0) continue;
    const k = p.slice(0, eq).trim();
    let v = p.slice(eq + 1).trim();
    if (v === 'null') o[k] = null;
    else if (v.startsWith('"')) o[k] = v.slice(1, -1);
    else if (/^-?\d+$/.test(v)) o[k] = parseInt(v, 10);
    else if (/^-?\d+\.\d+$/.test(v)) o[k] = parseFloat(v);
    else if (v === 'True') o[k] = true;
    else if (v === 'False') o[k] = false;
    else o[k] = v;
  }
  return o;
}
// 用 movielib 的健壮解析（对白含换行会把节点记录拆行，必须拼回）
const { loadMovies } = require('./movielib');
const scenes = {};
{
  const { scenes: s } = loadMovies();
  for (const [scene, groups] of Object.entries(s)) {
    scenes[scene] = groups.map(g => ({ id: String(g.id), desc: g.desc, nodes: g.nodes }));
  }
}

// ---- node semantics
function targets(n) {
  const t = [];
  for (const k of ['TriggerNodeID', 'NextNodeID', 'iOption1', 'iOption2', 'iOption3', 'iOption4']) {
    if (typeof n[k] === 'number' && n[k] >= 0) t.push([k, n[k]]);
  }
  return t;
}
function decode(n) {
  const t = n.mEventnType;
  const opt = k => (typeof n[k] === 'number' && n[k] >= 0) ? n[k] : '-';
  switch (t) {
    // IL bgt stack order: threshold pushed BEFORE value → branch(iOption4) when value < threshold.
    case 'CheckPropert': return `条件:${propName(n.iTextOrder, n.iOption1)}≥${n.iOption2} →${opt('iOption3')} ; <→${opt('iOption4')}`;
    case 'CheckFriendly': return `条件:${npcName[n.iOption1] || n.iOption1}好感≥${n.iOption2} →${opt('iOption3')} ; <→${opt('iOption4')}`;
    case 'CheckQuest': {
      const mode = n.iTextOrder;
      const what = mode === 0 ? `任务${n.strAnimationClipName}` : mode === 1 ? `收集${n.strAnimationClipName}` : mode === 2 ? `养成事件${n.iAniLayer}已完成` : mode === 3 ? `电影标记${n.iAniLayer}已看` : `?mode${mode}`;
      return `条件:${what} 真→${opt('iOption1')} 假→${opt('iOption2')}`;
    }
    case 'CheckMoney': return `条件:金钱≥${n.iOption1} →${opt('iOption3')} ; <→${opt('iOption4')}`;
    case 'CheckItemAmount': return `条件:物品${n.iOption1}数量≥${n.iOption2} →${opt('iOption3')} ; <→${opt('iOption4')}`;
    case 'CheckParty': return `条件:${npcName[n.iOption1] || n.iOption1}在队 →${opt('iOption3')} ; 不在→${opt('iOption4')}`;
    case 'CheckAchievement': return `条件:成就${n.iOption1}已解锁 →${opt('iOption3')} ; 未→${opt('iOption4')}`;
    case 'CheckTalent': return `条件:天赋${n.iOption1}持有 →${opt('iOption3')} ; 无→${opt('iOption4')}`;
    case 'TextOutOption': return `选项:1→${opt('iOption1')} 2→${opt('iOption2')} 3→${opt('iOption3')} 4→${opt('iOption4')}`;
    case 'SetQuest': return `${n.bCrossFade ? '移除' : '添加'}任务${n.strScenesName}`;
    case 'SetCollection': return `${n.bCrossFade ? '移除' : '添加'}收集${n.strScenesName}`;
    case 'SetMovieEvent': return `${n.bCrossFade ? '移除' : '添加'}电影标记${n.iAniLayer}`;
    case 'SetRewardIndex': return `奖励${n.iTextOrder}` + (endByReward[n.iTextOrder] ? `=结局${endByReward[n.iTextOrder]}` : '');
    case 'SetReward': return `奖励(本组MapTalk iGiftID)`;
    case 'PlayNextMovie': return `播放电影组${n.iTextOrder}`;
    case 'PlayStartBattle': return `战斗${n.iTextOrder}`;
    case 'Transfer': return `传送${n.strScenesName || ''}`;
    case 'ChangeScenes': return `换场景${n.strScenesName || ''}`;
    case 'SetQuestion': return `问答${n.strEventName || ''}`;
    case 'TextOut': return `对白${n.strEventName ? ':' + n.strEventName : ''}`;
    default: return t;
  }
}

// ---- find endings
const findings = []; // {end, scene, group, node, how}
for (const [scene, groups] of Object.entries(scenes)) {
  for (const g of groups) {
    for (const n of g.nodes) {
      if (n.mEventnType === 'SetRewardIndex' && endByReward[n.iTextOrder]) {
        findings.push({ end: endByReward[n.iTextOrder], scene, group: g, node: n, how: `SetRewardIndex(${n.iTextOrder})` });
      }
      if (n.mEventnType === 'SetReward') {
        const mt = mapTalk[g.id] || [];
        for (const row of mt) {
          if (row.gifts && endByReward[row.gifts]) findings.push({ end: endByReward[row.gifts], scene, group: g, node: n, how: `SetReward→MapTalk[${g.id}].iGiftID=${row.gifts}` });
        }
      }
    }
  }
}
// MapTalk-only ending gifts (no movie SetReward in same group)
const movieGroupIds = new Set();
for (const groups of Object.values(scenes)) for (const g of groups) movieGroupIds.add(g.id);
const mapTalkOnly = [];
for (const [gid, rows] of Object.entries(mapTalk)) {
  for (const row of rows) {
    if (row.gifts && endByReward[row.gifts] && !movieGroupIds.has(gid)) {
      mapTalkOnly.push({ end: endByReward[row.gifts], gid, row });
    }
  }
}

// ---- backward reachable subgraph per finding
function analyze(f) {
  const g = f.group;
  const byId = {};
  for (const n of g.nodes) byId[n.NodeID] = n;
  const rev = {};
  for (const n of g.nodes) for (const [k, t] of targets(n)) (rev[t] = rev[t] || []).push([n.NodeID, k]);
  const seen = new Set([f.node.NodeID]);
  const stack = [f.node.NodeID];
  while (stack.length) {
    const cur = stack.pop();
    for (const [from] of (rev[cur] || [])) if (!seen.has(from)) { seen.add(from); stack.push(from); }
  }
  return { byId, seen };
}

// ---- flag source index
const flagSetters = {}; // flag -> [{scene, group, node, kind}]
for (const [scene, groups] of Object.entries(scenes)) {
  for (const g of groups) for (const n of g.nodes) {
    let kind = null, flag = null;
    if (n.mEventnType === 'SetQuest') { kind = '任务'; flag = n.strScenesName; }
    else if (n.mEventnType === 'SetCollection') { kind = '收集'; flag = n.strScenesName; }
    else if (n.mEventnType === 'SetMovieEvent') { kind = '电影标记'; flag = String(n.iAniLayer); }
    if (kind && flag && !n.bCrossFade) (flagSetters[kind + flag] = flagSetters[kind + flag] || []).push({ scene, gid: g.id, desc: g.desc, nid: n.NodeID });
  }
}

// ---- MapTalk button graph: group -> [{to, label}] ; reverse
const mtEdges = {}; // from -> [{to,label,order,text}]
const mtRev = {}; // to -> [{from,label,order,text}]
for (const [gid, rows] of Object.entries(mapTalk)) {
  for (const r of rows) {
    for (let b = 0; b < 4; b++) {
      const ui = r.btns[b * 3 + 1], arg = r.btns[b * 3 + 2], label = r.btns[b * 3];
      if (ui === '2' && arg && arg !== '0') {
        (mtEdges[gid] = mtEdges[gid] || []).push({ to: arg, label, order: r.order, text: r.text });
        (mtRev[arg] = mtRev[arg] || []).push({ from: gid, label, order: r.order, text: r.text });
      }
    }
  }
}
// ---- PlayNextMovie edges between movie groups
const pmEdges = {}; // fromGroup -> [{to, scene, nid}]
const pmRev = {};
for (const [scene, groups] of Object.entries(scenes)) {
  for (const g of groups) for (const n of g.nodes) {
    if (n.mEventnType === 'PlayNextMovie' && typeof n.iTextOrder === 'number' && n.iTextOrder > 0) {
      const to = String(n.iTextOrder);
      (pmEdges[g.id] = pmEdges[g.id] || []).push({ to, scene, nid: n.NodeID });
      (pmRev[to] = pmRev[to] || []).push({ from: g.id, scene, nid: n.NodeID, desc: g.desc });
    }
  }
}
// ---- BattleAreaData: battle -> win/lose rewards
const battleEnd = []; // {battle, area, win, lose, winEnd, loseEnd}
const battleById = {};
{
  const { rows } = readTsv(path.join(A, 'textfile-BattleAreaData.txt'));
  for (const r of rows) {
    const b = { battle: r[0], area: r[1], win: r[6], lose: r[7], winEnd: endByReward[r[6]], loseEnd: endByReward[r[7]] };
    battleById[r[0]] = b;
    if (b.winEnd || b.loseEnd) battleEnd.push(b);
  }
}
// who starts each battle (movie PlayStartBattle)
const battleStarters = {};
for (const [scene, groups] of Object.entries(scenes)) {
  for (const g of groups) for (const n of g.nodes) {
    if (n.mEventnType === 'PlayStartBattle') (battleStarters[String(n.iTextOrder)] = battleStarters[String(n.iTextOrder)] || []).push({ scene, gid: g.id, desc: g.desc, nid: n.NodeID });
  }
}
// ---- group lookup
const groupById = {};
for (const [scene, groups] of Object.entries(scenes)) for (const g of groups) (groupById[g.id] = groupById[g.id] || []).push({ scene, g });

// upward group chain (MapTalk buttons + PlayNextMovie), depth-limited
function upChain(gid, depth) {
  const lines = [];
  const seen = new Set([gid]);
  let frontier = [gid];
  for (let d = 0; d < depth && frontier.length; d++) {
    const next = [];
    for (const cur of frontier) {
      for (const e of (mtRev[cur] || [])) {
        if (seen.has(e.from)) continue; seen.add(e.from); next.push(e.from);
        const gd = groupById[e.from];
        lines.push(`${'  '.repeat(d + 1)}←对话组${e.from}${gd ? '(' + gd.map(x => x.scene).join('/') + '「' + (gd[0].g.desc || '') + '」)' : ''} 选项「${e.label}」 (序${e.order}: ${(e.text || '').slice(0, 60)})`);
      }
      for (const e of (pmRev[cur] || [])) {
        if (seen.has(e.from)) continue; seen.add(e.from); next.push(e.from);
        lines.push(`${'  '.repeat(d + 1)}←电影组${e.from} ${e.scene}「${e.desc || ''}」N${e.nid} PlayNextMovie`);
      }
    }
    frontier = next;
  }
  return lines;
}

// ---- output
let out = '# 结局触发电影图分析\n\n';
out += `电影组总数: ${Object.values(scenes).reduce((a, g) => a + g.length, 0)}; 结局触发点: ${findings.length}; 仅MapTalk触发: ${mapTalkOnly.length}\n\n`;
const byEnd = {};
for (const f of findings) (byEnd[f.end] = byEnd[f.end] || []).push(f);
const ends = Object.keys(byEnd).sort((a, b) => parseInt(a) - parseInt(b));
for (const end of ends) {
  out += `\n## 结局 ${end}\n`;
  for (const f of byEnd[end]) {
    const g = f.group;
    out += `\n### 场景${f.scene} 组${g.id}「${g.desc || ''}」 触发:${f.how} 节点${f.node.NodeID}${f.node.strEventName ? '「' + f.node.strEventName + '」' : ''}\n`;
    // external starters
    const starters = talkByEndMovie[g.id] || [];
    if (starters.length) {
      out += `- 对话触发(TalkManager.sEndMovie=${g.id}):\n`;
      for (const s of starters.slice(0, 8)) out += `  - 对话组${s.g} 序${s.order}: ${(s.text || '').slice(0, 80)}\n`;
    }
    const mt = mapTalk[g.id] || [];
    if (mt.length) {
      out += `- MapTalk组${g.id} (${mt.length}行):\n`;
      for (const r of mt.slice(0, 6)) out += `  - 序${r.order} NPC${r.npc}(${npcName[r.npc] || ''}): ${(r.text || '').slice(0, 90)} [gift=${r.gifts}]\n`;
      const withBtns = mt.filter(r => r.btns.some((v, i) => i % 3 === 1 && v === '2'));
      if (withBtns.length) {
        out += `- 本组对话选项行:\n`;
        for (const r of withBtns) {
          const bs = [];
          for (let b = 0; b < 4; b++) if (r.btns[b * 3 + 1] === '2') bs.push(`「${r.btns[b * 3]}」→组${r.btns[b * 3 + 2]}`);
          out += `  - 序${r.order}: ${(r.text || '').slice(0, 70)} || ${bs.join(' ')}\n`;
        }
      }
    }
    const chain = upChain(g.id, 4);
    if (chain.length) out += `- 上游触发链(对话选项/电影跳转, 深度4):\n` + chain.join('\n') + '\n';
    const { byId, seen } = analyze(f);
    const nodes = g.nodes.filter(n => seen.has(n.NodeID)).sort((a, b) => a.NodeID - b.NodeID);
    out += `- 可达子图(${nodes.length}节点, 入口=bMovieStart):\n`;
    for (const n of nodes) {
      const entry = n.bMovieStart ? ' [入口]' : '';
      const tg = targets(n).map(([k, t]) => `${k}→${t}`).join(' ');
      let extra = '';
      if (n.mEventnType === 'TextOutOption') {
        const row = (mapTalk[g.id] || [])[n.iTextOrder];
        if (row) extra = ' 选项文本: ' + [0, 1, 2, 3].map(b => (row.btns[b * 3] && row.btns[b * 3] !== '0') ? `${b + 1}「${row.btns[b * 3]}」` : '').filter(Boolean).join(' ');
      }
      if (n.mEventnType === 'TextOut' && n.strEventName) extra = '';
      out += `  - N${n.NodeID}${entry} ${decode(n)}${n.strEventName && n.mEventnType !== 'TextOut' ? ' «' + n.strEventName + '»' : ''}${extra} (${tg})\n`;
    }
    // flags referenced
    const flags = new Set();
    for (const n of nodes) {
      if (n.mEventnType === 'CheckQuest') {
        if (n.iTextOrder === 0) flags.add('任务' + n.strAnimationClipName);
        else if (n.iTextOrder === 1) flags.add('收集' + n.strAnimationClipName);
        else if (n.iTextOrder === 2) flags.add('养成' + n.iAniLayer);
        else if (n.iTextOrder === 3) flags.add('电影标记' + n.iAniLayer);
      }
      if (['SetQuest', 'SetCollection'].includes(n.mEventnType)) flags.add((n.mEventnType === 'SetQuest' ? '任务' : '收集') + n.strScenesName);
      if (n.mEventnType === 'SetMovieEvent') flags.add('电影标记' + n.iAniLayer);
    }
    if (flags.size) {
      out += `- 涉及标记来源:\n`;
      for (const fl of flags) {
        const src = flagSetters[fl] || [];
        const dv = fl.startsWith('养成') ? develop[fl.slice(2)] : null;
        out += `  - ${fl}: ` + (src.length ? src.map(s => `${s.scene}/${s.gid}「${s.desc || ''}」N${s.nid}`).join('; ') : '(电影内无设置点)') + (dv ? ` | DevelopQuest行存在` : '') + '\n';
      }
    }
  }
}
if (mapTalkOnly.length) {
  out += '\n## 仅MapTalk触发的结局奖励\n';
  for (const m of mapTalkOnly) out += `- 结局${m.end}: MapTalk组${m.gid} 序${m.row.order} NPC${m.row.npc}(${npcName[m.row.npc] || ''}): ${(m.row.text || '').slice(0, 100)}\n`;
}
out += '\n## 战斗胜负触发的结局 (BattleAreaData sReward列)\n';
for (const b of battleEnd) {
  const st = battleStarters[b.battle] || [];
  out += `- 战斗${b.battle} 区域${b.area}: 胜→${b.win}${b.winEnd ? '=结局' + b.winEnd : ''} 败→${b.lose}${b.loseEnd ? '=结局' + b.loseEnd : ''}`;
  if (st.length) out += ` | 发起: ` + st.map(s => `${s.scene}/${s.gid}「${s.desc || ''}」N${s.nid}`).join('; ');
  out += '\n';
}
fs.writeFileSync(path.join(ROOT, 'Common', 'docs', 'intel', 'reverse', 'ending-analysis.md'), escapeLiteralTildes(out));
console.log('endings found:', ends.join(','));
console.log('findings:', findings.length, 'mapTalkOnly:', mapTalkOnly.length);
console.log('wrote reverse/ending-analysis.md', out.length, 'chars');
