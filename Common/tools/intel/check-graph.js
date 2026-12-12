// Graph checks: orphan nodes / in-edges for specific groups.
// Usage: node check-graph.js 23000006:122,121,123  23000009:98,97,101
const fs = require('fs');
const path = require('path');
const ROOT = path.resolve(__dirname, '..', '..', '..');
const MOV = path.join(ROOT, 'Common', 'docs', 'intel', 'reverse', 'movies');

function pn(line) {
  const b = line.replace(/^\s*node\[\d+\]\s*/, '');
  const o = {};
  for (const p of b.split(/  (?=[A-Za-z]\w*=)/)) {
    const e = p.indexOf('='); if (e < 0) continue;
    const k = p.slice(0, e).trim();
    let v = p.slice(e + 1).trim();
    if (v === 'null') o[k] = null;
    else if (v.startsWith('"')) o[k] = v.slice(1, -1);
    else if (v === 'True') o[k] = true;
    else if (v === 'False') o[k] = false;
    else if (/^-?\d+$/.test(v)) o[k] = parseInt(v, 10);
    else o[k] = v;
  }
  return o;
}
const G = {};
for (const f of fs.readdirSync(MOV).filter(x => x.endsWith('.txt'))) {
  let cur = null;
  const flush = () => { if (cur && cur.id) G[cur.id] = G[cur.id] || cur; };
  for (const l of fs.readFileSync(path.join(MOV, f), 'utf8').split(/\n/).map(x => x.replace(/\r+$/, ''))) {
    if (l.startsWith('######## GROUP')) { flush(); cur = { nodes: [] }; continue; }
    if (!cur) continue;
    let m = l.match(/^\s+ID = (\d+)/); if (m) { cur.id = m[1]; continue; }
    if (/^\s+node\[\d+\]/.test(l)) cur.nodes.push(pn(l));
  }
  flush();
}
const LINK = ['NextNodeID', 'TriggerNodeID', 'iOption1', 'iOption2', 'iOption3', 'iOption4'];
for (const arg of process.argv.slice(2)) {
  const [gid, list] = arg.split(':');
  const g = G[gid];
  if (!g) { console.log(`== group ${gid}: NOT FOUND`); continue; }
  console.log(`== group ${gid} nodes=${g.nodes.length}`);
  for (const s of list.split(',')) {
    const nid = parseInt(s, 10);
    const n = g.nodes.find(x => x.NodeID === nid);
    const ins = g.nodes.filter(x => LINK.some(k => x[k] === nid));
    const ent = n ? n.bMovieStart === true : false;
    console.log(`  N${nid} ${n ? n.mEventnType : 'MISSING'} entry=${ent} reward=${n && n.iTextOrder ? n.iTextOrder : '-'} | 组内入边: ${ins.length ? ins.map(x => 'N' + x.NodeID + '/' + x.mEventnType).join(', ') : '无'}`);
  }
  const entries = g.nodes.filter(x => x.bMovieStart === true);
  console.log(`  入口(bMovieStart) 数量: ${entries.length}`);
}