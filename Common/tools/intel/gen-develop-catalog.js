// Generate classified develop-event catalog (appendix).
const fs = require('fs');
const path = require('path');
const { escapeLiteralTildes } = require('./md-escape');
const ROOT = path.resolve(__dirname, '..', '..', '..');
const A = path.join(ROOT, 'AnswerHighlight', 'analysis');
// --clean: 不含任何对白/选项原文（可入库）；默认：带首句代称（仅本地，reverse/）
const CLEAN = process.argv.includes('--clean');
function tsv(f) {
  const L = fs.readFileSync(path.join(A, f), 'utf8').split(/\n/).map(l => l.replace(/\r+$/, ''));
  return { hdr: L[1].replace(/^#/, '').split('\t'), rows: L.slice(2).filter(l => l.trim()).map(l => l.split('\t')) };
}
const dq = tsv('textfile-DevelopQuestData.txt');
const talk = tsv('textfile-TalkManager.txt');
const talkFirst = {};
for (const r of talk.rows) if (!talkFirst[r[0]]) talkFirst[r[0]] = r;
const npc = tsv('textfile-NpcData.txt');
const npcName = {}; for (const r of npc.rows) npcName[r[0]] = r[5];
const ba = tsv('textfile-BattleAreaData.txt');
const battleArea = {}; for (const r of ba.rows) battleArea[r[0]] = r[1];
const plot = tsv('textfile-PlotData.txt');
const brq = tsv('textfile-DevelopBtnRandomQuest.txt');
const btn = tsv('textfile-DevelopBtnData.txt');
const btnName = {}; for (const r of btn.rows) btnName[r[0]] = r[1];
const PROP = [['实战','武学','道德','名声','悟性','气血','内力'],['眼功','耳功','软功','硬功','轻功','内功'],['拳掌','指爪','腿法','剑法','刀法','棍法','短柄','暗器','琴功','双武'],['挖矿','打猎','钓鱼','采药','炼丹','打铁','鉴定','捉毒','厨艺'],['乐理','棋艺','毒术','医术','绘画','书法','酒艺','花卉','茶道']];
const pn = (g, i) => (PROP[g] && PROP[g][i]) || `g${g}i${i}`;
function conds(r) {
  const cs = (r[2] || '0').split(',');
  if (cs[0] === '0' && cs.length === 1) return '无条件';
  return cs.map((c, i) => {
    const a1 = (r[3] || '').split(',')[i] || '', a2 = (r[4] || '').split(',')[i] || '';
    switch (c) {
      case '2': return `${npcName[a1] || a1}好感≥${a2}`;
      case '102': return `${npcName[a1] || a1}好感≤${a2}`;
      case '3': return `${pn(1, +a1)}≥${a2}`;
      case '4': return `${pn(2, +a1)}≥${a2}`;
      case '5': return `${pn(3, +a1)}≥${a2}`;
      case '6': return `${pn(4, +a1)}≥${a2}`;
      case '103': return `${pn(1, +a1)}≤${a2}`;
      case '104': return `${pn(2, +a1)}≤${a2}`;
      case '105': return `${pn(3, +a1)}≤${a2}`;
      case '106': return `${pn(4, +a1)}≤${a2}`;
      case '7': return `回合${a1}~${a2}`;
      case '107': return `回合不在(${a1},${a2})`;
      case '8': return `心情${a1}~${a2}`;
      case '108': return `心情区间反(${a1},${a2})`;
      case '9': case '114': return `事件${a1}已完成`;
      case '14': case '109': return `事件${a1}未完成`;
      case '10': return `金钱≥${a2}`;
      case '110': return `金钱≤${a2}`;
      case '11': return `物品${a1}≥${a2}`;
      case '111': return `物品${a1}≤${a2}`;
      case '12': return `任务${a1}`;
      case '112': return `任务${a1}未达成`;
      case '13': return `收集${a1}`;
      case '113': return `收集${a1}未完成`;
      case '15': return `${pn(0, +a1)}≥${a2}`;
      case '115': return `${pn(0, +a1)}≤${a2}`;
      case '16': return `天赋${a1}`;
      case '116': return `无天赋${a1}`;
      default: return `?${c}(${a1},${a2})`;
    }
  }).join(' 且 ');
}
function label(r) {
  const dt = r[5];
  if (dt === '3') return `战斗${r[6]}(${battleArea[r[6]] || '?'})`;
  if (dt === '8') return `去地图${r[6]}`;
  if (dt === '1') return `拼图${r[6]}(胜→${r[3]}/败→${r[4]})`;
  if (dt === '9') return `饮酒${r[6]}(胜→${r[3]}/败→${r[4]})`;
  if (dt === '2') return '游戏结束';
  if (CLEAN) return `对话组${r[6]}`;
  const tk = talkFirst[r[6]];
  let t = tk ? (tk[3] || '').replace(/<[^>]*>/g, '').replace(/\[FF[0-9A-F]+\]|\[-\]/g, '') : '';
  return `对话${r[6]}:「${t.slice(0, 40)}」`;
}
function row(r) {
  const chain = r[10] && r[10] !== '0' ? ` →链${r[10]}` : '';
  const save = r[12] === '1' ? ' ★记' : '';
  return `| ${r[0]} | ${conds(r)} | ${label(r)}${chain}${save} |`;
}
const byId = {}; for (const r of dq.rows) byId[r[0]] = r;
let out = '# 养成事件分类总表（附录，v1.0.3.1 原版 DevelopQuestData 2091 行）\n\n';
out += '说明：★记=iSaveQuestID=1（开场写入完成标记m_DevelopQuestList）；→链=sEndAdd链式下一事件；条件解码见 [develop-mechanics.md](develop-mechanics.md)。'
    + (CLEAN ? '本表不含对白原文，事件以对话组 ID 标识（游戏内可查）。\n\n' : '事件名以对话组首句代称。\n\n');
// 1. PlotData schedule
out += '## 一、回合日程（PlotData 180回合，行序=回合）\n\n| 回合 | 类型 | 事件/说明 | 条件失败后备 | 商店 |\n|---|---|---|---|---|\n';
plot.rows.forEach((r, i) => {
  const t = r[0] === '0' ? '自动' : r[0] === '1' ? '紧急' : '自由';
  let ev = '';
  if (r[0] === '0') { const q = byId[r[1]]; ev = q ? `${r[1]} ${label(q)}` : r[1]; }
  out += `| ${i + 1} | ${t} | ${ev} | ${r[2] !== '0' ? r[2] : ''} | ${r[3]} |\n`;
});
// 2. emergency
out += '\n## 二、紧急事件池（iType=99，60条；紧急回合由UIEmergency抽取）\n\n| ID | 条件 | 演出 |\n|---|---|---|\n';
for (const r of dq.rows.filter(r => r[1] === '99')) out += row(r) + '\n';
// 3. wander pools
const pools = { 4: '逍遥谷', 5: '森林', 6: '湖畔', 7: '忘忧谷', 8: '城镇', 9: '市集', 10: '酒馆', 11: '茶馆', 12: '比武场' };
out += '\n## 三、闲逛事件池（iType4–12，208条；均匀随机，扣体力6、无瑕子好感-1）\n';
for (const [t, name] of Object.entries(pools)) {
  const rows = dq.rows.filter(r => r[1] === t);
  out += `\n### ${name}（按钮3000${Object.keys(pools).indexOf(t) + 1}，${rows.length}条）\n\n| ID | 条件 | 演出 |\n|---|---|---|\n`;
  for (const r of rows) out += row(r) + '\n';
}
// 4. button random
out += '\n## 四、训练按钮随机事件（DevelopBtnRandomQuest 54条；消费者待确认）\n\n| 按钮 | 概率 | 事件 | 对话 | 战斗 | 记 |\n|---|---|---|---|---|---|\n';
for (const r of brq.rows) out += `| ${r[0]}${btnName[r[0]] || ''} | ${r[2]}% | ${r[3]} | ${r[4]} | ${r[7]} | ${r[8]} |\n`;
// 5. routing nodes
out += '\n## 五、条件路由节点（iType=3，155条；成功走iDevelopType5目标，失败走sEndAdd）\n\n| ID | 条件 | 成功→ | 失败→ |\n|---|---|---|---|\n';
for (const r of dq.rows.filter(r => r[1] === '3')) out += `| ${r[0]} | ${conds(r)} | ${r[6]} | ${r[10]} |\n`;
// 6. battle events
out += '\n## 六、战斗类事件（iDevelopType=3，184条）\n\n| ID | 条件 | 战斗 | 链 |\n|---|---|---|---|\n';
for (const r of dq.rows.filter(r => r[5] === '3')) out += `| ${r[0]} | ${conds(r)} | ${r[6]}(${battleArea[r[6]] || '?'}) | ${r[10] !== '0' ? r[10] : ''} |\n`;
// 7. minigame / map / end
out += '\n## 七、小游戏/去地图/结局类事件\n\n| ID | 类型 | 条件 | 演出 |\n|---|---|---|---|\n';
for (const r of dq.rows.filter(r => ['1', '2', '8', '9'].includes(r[5]))) out += `| ${r[0]} | ${r[5]} | ${conds(r)} | ${label(r)} |\n`;
const outPath = CLEAN
  ? path.join(ROOT, 'Common', 'docs', 'intel', 'events-catalog.md')
  : path.join(ROOT, 'Common', 'docs', 'intel', 'reverse', 'develop-catalog.md');
out = escapeLiteralTildes(out);
fs.writeFileSync(outPath, out);
console.log('wrote', outPath, out.length, 'chars');
