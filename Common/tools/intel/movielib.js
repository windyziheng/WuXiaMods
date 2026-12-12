// movielib.js — robust loader for the movie-event dumps (reverse/movies/*.txt).
//
// 背景：QDump 输出节点时未转义字符串内的换行，导致含换行的对白把一条节点记录
// 拆成多行（续行以 `"` 开头）。这里按"下一条 node/组头/组字段"为界把记录拼回。
const fs = require('fs');
const path = require('path');

const ROOT = path.resolve(__dirname, '..', '..', '..');
const MOV = path.join(ROOT, 'Common', 'docs', 'intel', 'reverse', 'movies');
const ANALYSIS = path.join(ROOT, 'AnswerHighlight', 'analysis');

const NODE_START = /^\s*node\[\d+\]\s/;
const GROUP_START = /^########\s+GROUP/;
const GROUP_FIELD = /^\s{2}(ID|strDesc|movieEventNodeList)\s*[:=]/;

function parseFields(line) {
  const o = {};
  for (const p of line.split(/  (?=[A-Za-z_]\w*=)/)) {
    const e = p.indexOf('=');
    if (e < 0) continue;
    const k = p.slice(0, e).trim();
    let v = p.slice(e + 1).trim();
    if (v === 'null') o[k] = null;
    else if (v.startsWith('"')) o[k] = v.slice(1, -1);
    else if (v === 'True') o[k] = true;
    else if (v === 'False') o[k] = false;
    else if (/^-?\d+$/.test(v)) o[k] = parseInt(v, 10);
    else if (/^-?\d+\.\d+$/.test(v)) o[k] = parseFloat(v);
    else o[k] = v;
  }
  return o;
}

// 返回 { scenes: {scene: [group...]}, groups: {gid: [{scene,...}] } }
// group = { id, desc, scene, entries: [nid], nodes: [node] }
function loadMovies() {
  const scenes = {};
  const byId = {};
  if (!fs.existsSync(MOV)) return { scenes, byId };
  for (const f of fs.readdirSync(MOV).filter(x => x.endsWith('.txt'))) {
    const scene = f.replace(/\.txt$/, '');
    const raw = fs.readFileSync(path.join(MOV, f), 'utf8').split('\n').map(l => l.replace(/\r+$/, ''));
    const groups = [];
    let cur = null, buf = null;
    const flushNode = () => {
      if (buf && cur) cur.nodes.push(parseFields(buf));
      buf = null;
    };
    const flushGroup = () => {
      flushNode();
      if (cur && cur.id) {
        cur.entries = cur.nodes.filter(n => n.bMovieStart === true).map(n => n.NodeID);
        groups.push(cur);
        (byId[cur.id] = byId[cur.id] || []).push(cur);
      }
      cur = null;
    };
    for (const line of raw) {
      if (GROUP_START.test(line)) { flushGroup(); cur = { scene, nodes: [] }; continue; }
      if (!cur) continue;
      if (GROUP_FIELD.test(line)) { flushNode(); const m = line.match(/^\s{2}ID\s*=\s*(\d+)/); if (m) cur.id = m[1]; const d = line.match(/strDesc\s*=\s*"(.*)"/); if (d) cur.desc = d[1]; continue; }
      if (NODE_START.test(line)) { flushNode(); buf = line; continue; }
      if (buf) { buf += line; continue; }   // 续行：拼回被换行截断的字符串
    }
    flushGroup();
    scenes[scene] = groups;
  }
  return { scenes, byId };
}

// 读 analysis/textfile-*.txt（UTF-16 转出的 UTF-8，制表符分隔）
function readTsv(name) {
  const L = fs.readFileSync(path.join(ANALYSIS, name), 'utf8').split('\n').map(l => l.replace(/\r+$/, ''));
  return { hdr: (L[1] || '').replace(/^#/, '').split('\t'), rows: L.slice(2).filter(l => l.trim()).map(l => l.split('\t')) };
}

const LINK_FIELDS = ['NextNodeID', 'TriggerNodeID', 'iOption1', 'iOption2', 'iOption3', 'iOption4'];
function inEdges(group, nid) {
  return group.nodes.filter(x => LINK_FIELDS.some(k => x[k] === nid));
}
function orphanNodes(group) {
  return group.nodes.filter(n => !(n.bMovieStart === true) && inEdges(group, n.NodeID).length === 0);
}

module.exports = { ROOT, MOV, ANALYSIS, loadMovies, readTsv, parseFields, inEdges, orphanNodes, LINK_FIELDS };
