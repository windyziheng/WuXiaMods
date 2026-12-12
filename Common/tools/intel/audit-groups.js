// Audit groups: duplicates across scenes, entry nodes, orphan nodes (uses movielib).
// Usage: node audit-groups.js [gid ...]
const { loadMovies, orphanNodes, inEdges } = require('./movielib');

const { byId } = loadMovies();
const all = Object.keys(byId);
const dup = all.filter(k => byId[k].length > 1);
console.log(`groups total=${all.length}  跨场景重复ID=${dup.length}`);

const targets = process.argv.slice(2);
for (const g of targets) {
  const occ = byId[g];
  if (!occ) { console.log(` ${g} MISSING`); continue; }
  for (const o of occ) {
    console.log(` ${g} @${o.scene}「${o.desc || ''}」 nodes=${o.nodes.length} entries=[${o.entries.join(',')}]`);
    const orph = orphanNodes(o);
    if (orph.length) console.log(`   孤儿(无入边且非入口) ${orph.length}: ` + orph.slice(0, 20).map(n => `N${n.NodeID}/${n.mEventnType}`).join(', '));
    const bad = o.nodes.filter(n => !n.mEventnType);
    if (bad.length) console.log(`   ⚠ 解析异常节点 ${bad.length}: ` + bad.slice(0, 8).map(n => 'N' + n.NodeID).join(','));
  }
}