// validate-intel.js
// Automated integrity & compliance validator for the dual-track knowledge base:
//   Track 1 (AI Agent): Mods/Common/docs/intel/ + data/*.json
//   Track 2 (Players) : Mods/Common/docs/guides/
//
// Checks:
//   1. JSON syntax, _meta contract, expected counts & zero null/broken required fields
//   2. Cross-dataset referential integrity (e.g., blueprints -> output items, tactics -> events)
//   3. Copyright hygiene (no raw dialogue markers like <Z#1> or NGUI color dumps leaked into data/*.json)
//   4. All relative Markdown links across intel/, guides/, Common/README.md, Mods/README.md resolve to existing files
//
// Usage: node Mods/Common/tools/intel/validate-intel.js

'use strict';

const fs = require('fs');
const path = require('path');

const ROOT = path.resolve(__dirname, '..', '..', '..'); // Mods/
const DOCS = path.join(ROOT, 'Common', 'docs');
const INTEL = path.join(DOCS, 'intel');
const DATA = path.join(INTEL, 'data');
const GUIDES = path.join(DOCS, 'guides');

let pass = 0, warn = 0, fail = 0;

function ok(msg) { pass++; console.log(`  [PASS] ${msg}`); }
function wr(msg) { warn++; console.log(`  [WARN] ${msg}`); }
function ng(msg) { fail++; console.log(`  [FAIL] ${msg}`); }

console.log('=== WuXiaMods Dual-Track Knowledge Base Validator ===\n');

// ── 1. Validate all 10 JSON datasets ─────────────────────────────────────────
const expectedJson = [
  ['martial-arts.json', d => d.count === 60 && Array.isArray(d.items) && d.items.length === 60 && d.items.every(x => x.id && x.name && x.category && x.sources.length > 0)],
  ['neigong.json', d => d.count === 14 && Array.isArray(d.items) && d.items.length === 14 && d.items.every(x => x.id >= 60001 && x.id <= 60014 && x.hasZhenYuanHuTi === true && x.sources.length > 0)],
  ['equipment.json', d => d.counts && d.counts.weapons === 161 && d.counts.armors === 22 && d.counts.accessories === 26 && d.counts.forgeRecipes === 96 && d.items.filter(x => x.sources.length === 0).length <= 1],
  ['tactics.json', d => d.count === 16 && Array.isArray(d.items) && d.items.length === 16 && d.items.every(x => x.id >= 12001 && x.id <= 12016)],
  ['talents.json', d => d.count === 25 && Array.isArray(d.items) && d.items.filter(x => x.isDefault).length === 16 && d.items.filter(x => !x.isDefault).length === 9],
  ['stores.json', d => d.count === 67 && d.developStores.length === 10 && d.worldStores.length === 57],
  ['chests.json', d => d.count === 111 && d.items.length === 111],
  ['titles.json', d => d.count === 42 && d.items.length === 42],
  ['wander-events.json', d => d.count === 208 && d.items.length === 208 && d.items.every(x => x.title && x.location)],
  ['world-quests.json', d => d.dukang.length > 50 && d.luoyang.length > 50 && d.hangzhou.length > 50 && d.chengdu.length > 20 && d.companions.length > 10]
];

const loaded = {};
for (const [fname, checkFn] of expectedJson) {
  const full = path.join(DATA, fname);
  if (!fs.existsSync(full)) { ng(`Missing JSON dataset: ${fname}`); continue; }
  try {
    const raw = fs.readFileSync(full, 'utf8');
    const obj = JSON.parse(raw);
    loaded[fname] = obj;
    if (!obj._meta || obj._meta.gameVersion !== '1.0.3.1') {
      ng(`${fname}: missing or wrong _meta.gameVersion`);
      continue;
    }
    if (checkFn(obj)) ok(`JSON schema & counts: ${fname} (${(raw.length / 1024).toFixed(1)} KB)`);
    else ng(`JSON invariant failed: ${fname}`);

    // Copyright hygiene: no raw dialogue placeholder <Z#1> or NGUI [FFxxxx] codes
    if (/<Z#\d+>/.test(raw)) ng(`${fname}: raw dialogue placeholder <Z#...> leaked!`);
    else if (/\[[0-9A-Fa-f]{6}\]/.test(raw)) ng(`${fname}: unstripped NGUI color tag leaked!`);
    else ok(`Copyright & cleanliness: ${fname}`);
  } catch (e) {
    ng(`${fname}: JSON parse error - ${e.message}`);
  }
}

// ── 2. Cross-dataset referential integrity ───────────────────────────────────
if (loaded['martial-arts.json']) {
  const cats = new Set(loaded['martial-arts.json'].items.map(x => x.category));
  if (cats.size === 10) ok(`Martial arts 10 categories complete (${[...cats].join('/')})`);
  else ng(`Expected 10 martial arts categories, got ${cats.size}`);
  // Spot-check known ground truth
  const liumai = loaded['martial-arts.json'].items.find(x => x.id === 70012);
  const bixie = loaded['martial-arts.json'].items.find(x => x.id === 70052);
  const ji = loaded['martial-arts.json'].items.find(x => x.id === 10708);
  if (liumai && liumai.category === '指爪' && bixie && bixie.category === '剑法' && ji && ji.specialAdd && ji.specialAdd.percent === 100) {
    ok('Spot-check routines (六脉=指爪, 辟邪=剑法, 杜康鸡神功=悟性100%)');
  } else {
    ng('Spot-check routines failed!');
  }
}

if (loaded['equipment.json']) {
  const eq = loaded['equipment.json'];
  const eqIds = new Set(eq.items.map(x => x.id));
  const badBp = eq.blueprints.filter(b => b.outputItemId && !eqIds.has(b.outputItemId));
  if (badBp.length === 0) ok(`Equipment blueprint references valid (${eq.blueprints.length} blueprints)`);
  else wr(`${badBp.length} blueprints reference non-equipment items (e.g. consumables): ${badBp.slice(0, 3).map(x => x.name).join(', ')}`);

  // Spot check direct-chest items (骨尺剑 600010, 潜蛟 600116, 齐天棍 600309)
  const mustHave = [600010, 600116, 600309];
  const okDirect = mustHave.every(id => {
    const it = eq.items.find(x => x.id === id);
    return it && it.sources.some(s => s.type === 'chest_direct');
  });
  if (okDirect) ok('Direct chest items tracked (骨尺剑/潜蛟/齐天棍)');
  else ng('Missing direct chest source for 骨尺剑/潜蛟/齐天棍');
}

if (loaded['stores.json']) {
  const singles = [9000008, 9000009, 9000010];
  const rounds = singles.map(id => {
    const s = loaded['stores.json'].developStores.find(x => x.id === id);
    return s && s.rounds && s.rounds.length === 1 ? s.rounds[0] : -1;
  });
  if (rounds[0] === 12 && rounds[1] === 72 && rounds[2] === 132) ok('Singles Day store rounds verified (12 / 72 / 132)');
  else ng(`Singles Day store rounds mismatch: ${rounds.join(', ')}`);
}

// ── 3. Verify all player guides (01..09 + README) & roadmap exist ────────────
const expectedGuides = [
  'README.md',
  '01-新人开局与天赋指南.md',
  '02-武功招式获取与流派指南.md',
  '03-内功心法获取与搭配指南.md',
  '04-武器防具饰品与图纸获取大全.md',
  '05-天书策略与称号收集指南.md',
  '06-养成时间轴与闲逛防错过攻略.md',
  '07-大地图四城支线与忘忧谷攻略.md',
  '08-商店宝箱送礼与小游戏速查.md',
  '09-全结局路线与江湖历练指南.md',
  '10-终局大地图全五线流程攻略.md'
];
const missingGuides = expectedGuides.filter(f => !fs.existsSync(path.join(GUIDES, f)));
if (missingGuides.length === 0) ok(`All ${expectedGuides.length} player guide files present`);
else ng(`Missing player guide files: ${missingGuides.join(', ')}`);

const planPath = path.join(DOCS, 'codex-mod-design.md');
if (fs.existsSync(planPath)) ok('Optional roadmap doc present (codex-mod-design.md)');

// ── 4. Validate ALL relative Markdown links ──────────────────────────────────
const mdFiles = [
  path.join(ROOT, 'README.md'),
  path.join(ROOT, 'Common', 'README.md'),
  ...(fs.existsSync(planPath) ? [planPath] : []),
  ...fs.readdirSync(INTEL).filter(f => f.endsWith('.md')).map(f => path.join(INTEL, f)),
  ...(fs.existsSync(path.join(DATA, 'schema.md')) ? [path.join(DATA, 'schema.md')] : []),
  ...fs.readdirSync(GUIDES).filter(f => f.endsWith('.md')).map(f => path.join(GUIDES, f))
];

let linksChecked = 0;
const brokenLinks = [];
const linkRe = /!?\[[^\]]*\]\(([^)]+)\)/g;
for (const mf of mdFiles) {
  const txt = fs.readFileSync(mf, 'utf8');
  // Strip fenced code blocks before scanning links
  const stripped = txt.replace(/```[\s\S]*?```/g, '');
  let m;
  while ((m = linkRe.exec(stripped)) !== null) {
    let target = m[1].trim();
    if (!target || /^(https?:|mailto:|#|file:)/i.test(target)) continue;
    target = target.split('#')[0];
    if (!target) continue;
    linksChecked++;
    const resolved = path.resolve(path.dirname(mf), target);
    if (!fs.existsSync(resolved)) {
      brokenLinks.push(`${path.relative(ROOT, mf)} -> ${m[1]}`);
    }
  }
}

if (brokenLinks.length === 0) ok(`All ${linksChecked} relative Markdown links valid across ${mdFiles.length} docs`);
else {
  for (const bl of brokenLinks) ng(`Broken Markdown link: ${bl}`);
}

console.log(`\nSummary: ${pass} pass, ${warn} warn, ${fail} fail`);
process.exit(fail > 0 ? 2 : 0);
