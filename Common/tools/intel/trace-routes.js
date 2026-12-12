// Trace route-entry: who starts a given movie group / who sets a given flag.
// Usage: node trace-routes.js [--group <id>] [--flag <id>] [--all]
const fs = require('fs');
const path = require('path');
const ROOT = path.resolve(__dirname, '..', '..', '..');
const A = path.join(ROOT, 'AnswerHighlight', 'analysis');
const MOV = path.join(ROOT, 'Common', 'docs', 'intel', 'reverse', 'movies');

function tsv(f) {
  const L = fs.readFileSync(path.join(A, f), 'utf8').split(/\n/).map(l => l.replace(/\r+$/, ''));
  return { hdr: L[1].replace(/^#/, '').split('\t'), rows: L.slice(2).filter(l => l.trim()).map(l => l.split('\t')) };
}
function parseNode(line) {
  const body = line.replace(/^\s*node\[\d+\]\s*/, '');
  const o = {};
  for (const p of body.split(/  (?=[A-Za-z]\w*=)/)) {
    const eq = p.indexOf('='); if (eq < 0) continue;
    const k = p.slice(0, eq).trim(); let v = p.slice(eq + 1).trim();
    if (v === 'null') o[k] = null;
    else if (v.startsWith('"')) o[k] = v.slice(1, -1);
    else if (v === 'True') o[k] = true;
    else if (v === 'False') o[k] = false;
    else if (/^-?\d+$/.test(v)) o[k] = parseInt(v, 10);
    else o[k] = v;
  }
  return o;
}
// ---- load movie groups
const groups = {}; // gid -> {id,desc,scene,nodes}
for (const f of fs.readdirSync(MOV).filter(f => f.endsWith('.txt'))) {
  const scene = f.replace(/\.txt$/, '');
  let cur = null;
  const flush = () => { if (cur && cur.id) groups[cur.id] = cur; };
  for (const line of fs.readFileSync(path.join(MOV, f), 'utf8').split(/\n/).map(l => l.replace(/\r+$/, ''))) {
    if (line.startsWith('######## GROUP')) { flush(); cur = { scene, nodes: [] }; continue; }
    if (!cur) continue;
    let m = line.match(/^\s+ID = (\d+)/); if (m) { cur.id = m[1]; continue; }
    m = line.match(/^\s+strDesc = "(.*)"/); if (m) { cur.desc = m[1]; continue; }
    if (/^\s+node\[\d+\]/.test(line)) cur.nodes.push(parseNode(line));
  }
  flush();
}
// ---- external references
const mapTalk = tsv('textfile-MapTalkManager.txt');
const talk = tsv('textfile-TalkManager.txt');
const reward = {};
for (const r of tsv('textfile-RewardData.txt').rows) {
  const m = (r[1] || '').match(/^\(([^)]*)\)/);
  if (m) reward[r[0]] = m[1].split(',').map(s => s.trim());
}
const talkEndIdx = talk.hdr.indexOf('sEndMovie');
// ---- build indexes
const inEdge = {}; // gid -> [{kind, from, detail, nodes}]
const addIn = (gid, e) => (inEdge[gid] = inEdge[gid] || []).push(e);
for (const g of Object.values(groups)) {
  for (const n of g.nodes) {
    if (n.mEventnType === 'PlayNextMovie' && typeof n.iTextOrder === 'number' && n.iTextOrder > 0) {
      addIn(String(n.iTextOrder), { kind: 'PlayNextMovie', from: g.id, scene: g.scene, desc: g.desc, nid: n.NodeID });
    }
  }
}
for (const [rid, t] of Object.entries(reward)) {
  if (t[0] === '20' && t[1]) addIn(t[1], { kind: 'Reward20', from: rid, detail: 'CheckMovieAndPlay' });
}
for (const r of talk.rows) {
  const em = r[talkEndIdx];
  if (em && em !== '0') addIn(em, { kind: 'Talk.sEndMovie', from: r[0], detail: (r[3] || '').slice(0, 60) });
}
// MapTalk: group id == movie group id (dialogue for that group) — not an entry, but note buttons
const mapTalkByGroup = {};
for (const r of mapTalk.rows) (mapTalkByGroup[r[0]] = mapTalkByGroup[r[0]] || []).push(r);
// flag setters
const flagSet = {};
for (const g of Object.values(groups)) {
  for (const n of g.nodes) {
    let kind = null, flag = null;
    if (n.mEventnType === 'SetQuest') { kind = '任务'; flag = n.strScenesName; }
    else if (n.mEventnType === 'SetCollection') { kind = '收集'; flag = n.strScenesName; }
    if (kind && flag && !n.bCrossFade) (flagSet[flag] = flagSet[flag] || []).push({ kind, scene: g.scene, gid: g.id, desc: g.desc, nid: n.NodeID });
  }
}
// ---- reporting helpers
function optText(gid, iTextOrder) {
  const rows = mapTalkByGroup[gid] || [];
  const r = rows[iTextOrder];
  if (!r) return '';
  const out = [];
  for (let b = 0; b < 4; b++) { const v = r[8 + b * 3]; if (v && v !== '0') out.push(`${b + 1}「${v}」`); }
  return out.join(' ');
}
function showGroup(gid) {
  const g = groups[gid];
  if (!g) { console.log(`\n## ${gid} —— 该组不在已转储的 33 个场景中`); }
  else {
    console.log(`\n## ${gid} [${g.scene}]「${g.desc || ''}」 nodes=${g.nodes.length}`);
    console.log(`入口(bMovieStart): ${g.nodes.filter(n => n.bMovieStart).map(n => 'N' + n.NodeID).join(',') || '(无)'}`);
    const checks = g.nodes.filter(n => /^Check/.test(String(n.mEventnType)) || n.mEventnType === 'TextOutOption');
    for (const n of checks) {
      let extra = '';
      if (n.mEventnType === 'CheckQuest') extra = `iTextOrder=${n.iTextOrder} str=${n.strAnimationClipName || ''} iAniLayer=${n.iAniLayer}`;
      if (n.mEventnType === 'CheckPropert') extra = `组${n.iTextOrder}[${n.iOption1}] ≥${n.iOption2}`;
      if (n.mEventnType === 'CheckFriendly') extra = `NPC${n.iOption1} ≥${n.iOption2}`;
      if (n.mEventnType === 'TextOutOption') extra = optText(gid, n.iTextOrder);
      console.log(`  N${n.NodeID} ${n.mEventnType} ${extra}  →o1=${n.iOption1} o2=${n.iOption2} o3=${n.iOption3} o4=${n.iOption4}`);
    }
    const sets = g.nodes.filter(n => ['SetQuest', 'SetCollection', 'SetMovieEvent'].includes(n.mEventnType));
    for (const n of sets) console.log(`  N${n.NodeID} ${n.mEventnType} ${n.bCrossFade ? 'REMOVE' : 'ADD'} ${n.strScenesName || n.iAniLayer}`);
  }
  const ins = inEdge[gid] || [];
  console.log(`上游入边 (${ins.length}):`);
  for (const e of ins) console.log(`  ← ${e.kind} from ${e.from} ${e.scene ? '[' + e.scene + ']' : ''}「${e.desc || e.detail || ''}」`);
}
const argv = process.argv.slice(2);
const targets = [];
for (let i = 0; i < argv.length; i++) {
  if (argv[i] === '--group') targets.push({ t: 'g', v: argv[++i] });
  if (argv[i] === '--flag') targets.push({ t: 'f', v: argv[++i] });
}
if (targets.length === 0) {
  // default: six-route entry groups
  ['22020006', '22080001', '23000006', '23000009', '22040001', '22620001'].forEach(v => targets.push({ t: 'g', v }));
}
for (const { t, v } of targets) {
  if (t === 'g') showGroup(v);
  else {
    console.log(`\n## 旗标 ${v} 设置点`);
    for (const s of (flagSet[v] || [])) console.log(`  ${s.kind} by ${s.gid} [${s.scene}]「${s.desc}」 N${s.nid}`);
    if (!flagSet[v]) console.log('  (无设置点)');
  }
}
