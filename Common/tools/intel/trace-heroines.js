// Trace heroine flag quest chains backward through DevelopQuestData.sEndAdd.
const fs = require('fs');
const path = require('path');
const { escapeLiteralTildes } = require('./md-escape');
const ROOT = path.resolve(__dirname, '..', '..', '..');
const A = path.join(ROOT, 'AnswerHighlight', 'analysis');
function tsv(f) {
  const L = fs.readFileSync(path.join(A, f), 'utf8').split(/\n/).map(l => l.replace(/\r+$/, ''));
  const hdr = L[1].replace(/^#/, '').split('\t');
  return { hdr, rows: L.slice(2).filter(l => l.trim()).map(l => l.split('\t')) };
}
const dq = tsv('textfile-DevelopQuestData.txt');
// cols: 0 iID 1 iType 2 iCondition 3 iArg1 4 iArg2 5 iDevelopType 6 iArg3 7 sImage 8 sBackground 9 sMusic 10 sEndAdd 11 iPhy 12 iSaveQuestID
const byId = {};
const prec = {};
for (const r of dq.rows) {
  byId[r[0]] = r;
  if (r[10] && r[10] !== '0') (prec[r[10]] = prec[r[10]] || []).push(r[0]);
}
const talk = tsv('textfile-TalkManager.txt');
const talkFirst = {};
for (const r of talk.rows) if (!talkFirst[r[0]]) talkFirst[r[0]] = r;
const npc = tsv('textfile-NpcData.txt');
const npcName = {};
for (const r of npc.rows) npcName[r[0]] = r[5];
const COND = { 2: 'NPC好感', 6: '?6', 7: '日期', 9: '任务完成', 13: '收集' };
function fmtQuest(id, depth) {
  const r = byId[id];
  if (!r) return `${'  '.repeat(depth)}${id}: (不在DevelopQuestData)`;
  const conds = (r[2] || '0').split(',').map((c, i) => {
    const a1 = (r[3] || '').split(',')[i] || '';
    const a2 = (r[4] || '').split(',')[i] || '';
    const t = COND[c] || ('类型' + c);
    let desc = `${t}(${a1}${a2 ? ',' + a2 : ''})`;
    if (c === '2') desc = `好感${npcName[a1] || a1}≥${a2}`;
    if (c === '9') desc = `事件${a1}完成`;
    if (c === '13') desc = `收集${a1}`;
    if (c === '7') desc = `日期(${a1},${a2})`;
    return desc;
  }).join(' & ');
  const tk = talkFirst[r[6]];
  const txt = tk ? (tk[3] || '').replace(/<[^>]*>/g, '').slice(0, 60) : '';
  return `${'  '.repeat(depth)}${id} [iType${r[1]} 开发型${r[5]}] 条件:${conds || '无'} →下一:${r[10] || '-'} 存档标记:${r[12]} 对话${r[6]}:「${txt}」`;
}
const flags = ['9009543', '9009765', '8051204', '8054072', '9007005', '9009677', '9008518', '9101053', '3032009', '6002123', '6014034', '6014030', '10015003', '9008507', '10001047', '3032008', '7900003', '2073007', '7910058', '7920123', '7900129', '10007001', '4050001'];
let out = '# 女主攻略标记事件链（DevelopQuestData.sEndAdd 反向追溯）\n\n';
for (const f of flags) {
  out += `\n## 标记 ${f}\n`;
  out += fmtQuest(f, 0) + '\n';
  const seen = new Set([f]);
  let frontier = [f];
  for (let d = 1; d <= 7 && frontier.length; d++) {
    const next = [];
    for (const cur of frontier) {
      for (const p of (prec[cur] || [])) {
        if (seen.has(p)) continue;
        seen.add(p); next.push(p);
        out += fmtQuest(p, d) + '\n';
      }
    }
    frontier = next;
  }
}
fs.writeFileSync(path.join(ROOT, 'Common', 'docs', 'intel', 'reverse', 'heroine-chains.md'), escapeLiteralTildes(out));
console.log('wrote heroine-chains.md', out.length, 'chars');
