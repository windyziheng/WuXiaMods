// build-map-pack.js - 为《江湖舆图》（WuxiaMap）编译轻量精简 TSV 元数据包。
// 零重复手抄：直接复用 Common/docs/intel/data/*.json 与原版 TextFiles，输出至 Mods/WuxiaMap/data/。
// 用法：node Mods/Common/tools/intel/build-map-pack.js
'use strict';

const fs = require('fs');
const path = require('path');

const MODS_ROOT = path.resolve(__dirname, '..', '..', '..');
const INTEL_DATA = path.join(MODS_ROOT, 'Common', 'docs', 'intel', 'data');
const RAW_DIR = path.join(MODS_ROOT, 'AnswerHighlight', 'analysis');
const OUT_DIR = path.join(MODS_ROOT, 'WuxiaMap', 'data');

fs.mkdirSync(OUT_DIR, { recursive: true });

function readJson(name) {
  return JSON.parse(fs.readFileSync(path.join(INTEL_DATA, name), 'utf8'));
}

function readRawTsv(file) {
  const full = path.join(RAW_DIR, file);
  if (!fs.existsSync(full)) return [];
  return fs.readFileSync(full, 'utf8')
    .split(/\r?\n/)
    .filter(l => l.trim() && !l.startsWith('#') && !l.startsWith('\uFEFF#'))
    .map(l => l.split('\t'));
}

function clean(s) {
  return String(s == null ? '' : s).replace(/[\r\n\t]+/g, ' ').replace(/\s+/g, ' ').trim();
}

function writeTsv(file, headers, rows) {
  const out = ['#' + headers.join('\t')];
  for (const r of rows) out.push(r.map(v => clean(v)).join('\t'));
  const full = path.join(OUT_DIR, file);
  fs.writeFileSync(full, '\uFEFF' + out.join('\n') + '\n', 'utf8');
  const kb = (fs.statSync(full).size / 1024).toFixed(1);
  console.log(`  [MAP-PACK] ${file.padEnd(20)} ${String(rows.length).padStart(4)} rows  (${kb} KB)`);
}

// 1. 场景总表（scenes_map.tsv）
const GUIDE_URI_BY_MAP = {
  M0005: 'codex://guide/scene/dukang',
  M0001: 'codex://guide/scene/luoyang',
  M0003: 'codex://guide/scene/luoyang',
  M0013: 'codex://guide/scene/hangzhou',
  M0025: 'codex://guide/scene/hangzhou',
  M0028: 'codex://guide/scene/hangzhou',
  M0019: 'codex://guide/scene/chengdu',
  M0031: 'codex://guide/scene/wangyou',
  M0000: 'codex://guide/scene/end_mengzhu'
};

const chestsJson = readJson('chests.json');
const chestCountByMap = new Map();
for (const c of (chestsJson.items || [])) {
  const bid = String(c.boxId || c.id || '');
  const mc = String(c.map || c.mapCode || bid.slice(0, 5));
  if (mc) chestCountByMap.set(mc, (chestCountByMap.get(mc) || 0) + 1);
}

const sceneRows = [];
for (const r of readRawTsv('textfile-MapID.txt')) {
  const code = clean(r[0]);
  const name = clean(r[1]);
  if (!code || code === 'Develop') continue;
  sceneRows.push([code, name, chestCountByMap.get(code) || 0, GUIDE_URI_BY_MAP[code] || '']);
}
writeTsv('scenes_map.tsv', ['mapCode', 'mapName', 'chestCount', 'guideUri'], sceneRows);

// 2. 全 111 宝箱精简表（chests_map.tsv）
const LOCK_CN = { 0: '无锁木箱', 1: '上锁铁箱', 2: '推箱机关' };
const chestRows = (chestsJson.items || []).map(c => {
  const bid = String(c.boxId || c.id || '');
  const mc = String(c.map || c.mapCode || bid.slice(0, 5));
  const btype = Number(c.boxType || 0);
  let lockStr = LOCK_CN[btype] || '宝箱';
  const keyName = c.keyItem && (typeof c.keyItem === 'string' ? clean(c.keyItem) : clean(c.keyItem.name || ''));
  if (keyName) lockStr += '(需' + keyName + ')';
  else if (btype === 1 || btype === 2) lockStr += '(需钥匙)';
  const rewParts = [];
  for (const rw of (c.rewards || [])) {
    const t = typeof rw === 'string' ? clean(rw) : clean(rw && (rw.text || (rw.name ? `${rw.name}×${rw.count || 1}` : '')));
    if (t && !rewParts.includes(t)) rewParts.push(t);
  }
  const rewStr = rewParts.join('、') || '宝箱物资';
  const isHigh = /图|秘籍|剑|刀|棍|甲|冠|雕像|宝典|帖子|贴|帖|诗|诀|经|指|掌|枪|扇|鞭|环|弓/.test(rewStr) ? 1 : 0;
  const moralWarn = /道德-/.test(rewStr) || mc === 'M0006' ? 1 : 0;
  return [bid, mc, btype, lockStr, isHigh, moralWarn, rewStr];
});
writeTsv('chests_map.tsv', ['boxId', 'mapCode', 'boxType', 'lockDesc', 'isHigh', 'moralWarn', 'rewards'], chestRows);

// 3. 大地图 57 处商店精简表（stores_map.tsv）
const storesJson = readJson('stores.json');
function inferShopHint(items) {
  const names = (items || []).map(it => it.name || '').join(' ');
  if (/鉴定|木箱|古玩|玉|字画|帖/.test(names)) return '当铺/古玩';
  if (/剑|刀|棍|护甲|软甲|弓|箭|铁矿|锄|铲/.test(names)) return '兵甲/铁匠铺';
  if (/千年|何首乌|丹|散|药|草|虫草|人参/.test(names)) return '药铺';
  if (/杜康|老酒|汾酒|女儿红|竹叶青|酒/.test(names)) return '酒馆/酒铺';
  if (/茶|龙井|普洱|毛尖/.test(names)) return '茶馆/茶铺';
  if (/鱼|鲤|鲑|鳗|虹鲤|钓竿|蚯蚓/.test(names)) return '鱼铺/渔具';
  if (/肉|鸡|熊|猪|鸭/.test(names)) return '肉铺';
  if (/面|汤|豆浆|包子|粥|菜|米|辣椒/.test(names)) return '食肆/粮铺';
  if (/香|烛|佛|画/.test(names)) return '香烛/杂货';
  return '商铺';
}
const storeRows = (storesJson.worldStores || []).map(s => {
  const items = (s.items || []).slice().sort((a, b) => (b.buyPrice || 0) - (a.buyPrice || 0));
  const topItems = items.slice(0, 5).map(it => `${it.name}(${it.buyPrice}钱)`).join('、');
  const firstNpc = Array.isArray(s.npcs) && s.npcs.length > 0 && s.npcs[0] !== '0' ? clean(s.npcs[0]) : '';
  const rawLabel = clean(s.label || '');
  const label = (!rawLabel || /^大地图商店\(0\)$/.test(rawLabel)) ? inferShopHint(items) : rawLabel;
  return [s.id, '', firstNpc, '', label, topItems];
});
writeTsv('stores_map.tsv', ['storeId', 'mapCode', 'npcId', 'npcName', 'label', 'featuredItems'], storeRows);

// 4. 四城与大地图核心关键任务 NPC 清单（quest_npcs.tsv）
// priority: 1=必做高奖/路线分歧核心NPC, 2=重要支线NPC
// 字段：mapCode, npcId(0=按名匹配), npcName, priority, questTitle, summary, reward, doneFlag
const QUEST_NPCS = [
  // ── 杜康村 M0005 ──
  ['M0005', 0, '乞丐', 1, '洪日庆三选一（必做）', '分三次给钱 500→1000→2000（共3500钱）', '独孤九剑/如来神掌/打狗棍法秘籍 或 悟性+20', 'M00051018'],
  ['M0005', 0, '洪日庆', 1, '洪日庆三选一（必做）', '分三次给钱 500→1000→2000（共3500钱）', '独孤九剑/如来神掌/打狗棍法秘籍 或 悟性+20', 'M00051018'],
  ['M0005', 0, '萧凯', 1, '重伤的萧凯', '山洞旁倒地剑客：买千年何首乌救治 或 告密', '老旧的含光剑（可留重铸或换百炼刀/少林棍）', 'M00051024'],
  ['M0005', 0, '铁匠', 1, '铁匠要铁矿 / 含光剑换兵', '交 5 块铁矿石；持含光剑可换百炼刀/少林棍', '600钱+打铁+5；百炼刀或少林棍', 'M00051011'],
  ['M0005', 0, '妇人', 1, '虎鞭壮阳（仙音线必备）', '交付打猎获得的虎鞭 ×1', '百鸟朝凤曲（仙音/玄铁石必备）+乐理+5', 'M00051014'],
  ['M0005', 0, '无颠', 1, '布施酒肉和尚', '交付熊掌 ×1 + 杜康酒 ×1', '金刚经（洛阳换龟的雕像 或 吃掉悟性+4）', 'M00051019'],
  ['M0005', 0, '道士', 2, '土地公三牲祭拜 / 郭达分支', '提交草鱼+鸡肉+山猪肉祈福', '气血/内力/悟性大幅加成', 'M00051008'],
  ['M0005', 0, '郭达', 2, '郭达买药', '给 1000 钱后去郎中处抓药（可选加砒霜）', '正派加道德 / 邪派得毒药', 'M00051010'],
  ['M0005', 0, '阿成', 2, '阿成的哑谜', '依次对话算命先生→无颠→阿仁后回禀', '悟性+道德+道具', 'M00051021'],
  ['M0005', 0, '钓叟', 2, '钓叟即墨老酒', '酒馆买即墨老酒 ×1 送他', '钓鱼技能提升+木制钓竿+蚯蚓', 'M00051001'],
  ['M0005', 0, '阿仁', 2, '围棋阿仁要酸梅', '捉迷藏找小狗子得酸梅交给阿仁', '棋艺+悟性提升', 'M00051016'],
  ['M0005', 0, '面贩', 2, '面贩 5 条鲤鱼', '交付钓鱼获得的鲤鱼 ×5', '2000 钱', 'M00051012'],
  ['M0005', 0, '猎人', 2, '猎人鲁大送熊掌', '帮猎人将熊掌转交杜鹃', '好感/金钱奖励', 'M00051009'],
  ['M0005', 0, '花农', 2, '村中花农', '对话赏花交流', '花卉技能 +5', 'M00051015'],
  ['M0005', 0, '算命先生', 2, '算命先生（哑谜+问答）', '给钱算命/选奖励，也是阿成哑谜目标之一', '道德/悟性/火红仙丹等', 'M00051017'],
  ['M0005', 0, '母鸡', 1, '杜康鸡神功（隐藏神技）', '轻功<30 抓鸡连战 3 场（前两场残血触发对话）', '习得杜康鸡神功（无敌极限流唯一前置）', ''],

  // ── 洛阳城 M0001 & 城外 M0003 ──
  ['M0001', 0, '当铺老板', 1, '当铺扫箱（第一优先）', '买光全部待鉴定木箱开极品古玩字画', '龙泉青釉壶 / 远宦帖 / 般若心经', ''],
  ['M0001', 0, '古玩店老板', 1, '龙泉青釉壶三选一', '交付鉴定出的龙泉青釉壶', '升龙棍图 / 泼墨仙人图(换华山剑经) / 玉鱼龙(换武当拳经)', ''],
  ['M0001', 0, '天山门人', 1, '天山门人貂皮（易超时！）', '香烛店门口第一时间交 3 张貂皮', '逍遥棍法秘籍', ''],
  ['M0001', 0, '无戒', 1, '地下格斗场单挑（无敌极限流）', '已学杜康鸡神功且悟性100时单挑胜无戒', '习得无敌极限流', ''],
  ['M0001', 0, '关长虹', 1, '长虹镖局远宦帖', '交付当铺开出的远宦帖', '漏景刀（防反+50%）', ''],
  ['M0001', 0, '王虔', 1, '白马寺老奶奶画像', '香烛店买释迦牟尼画像交给王虔', '奇异的珠子（鉴定60开夜明珠悟性+20）', ''],
  ['M0001', 0, '李微之', 2, '李微之对对联', '答案 3-4-1-3-2-4-1，顺带送自叙帖去江府', '悟性+3 + 名声+50', ''],
  ['M0001', 0, '江天雄', 1, '江府寿宴（主线节点）', '酉时赴宴；场内交无因金刚经换龟的雕像', '推进主线 / 龟的雕像（防100防暴50%）', ''],
  ['M0001', 0, '无因方丈', 1, '金刚经换龟的雕像', '江府内将杜康村获得的金刚经交少林方丈', '顶级防御饰品：龟的雕像', ''],
  ['M0001', 0, '曹岱', 1, '泼墨仙人图换剑经', '交付古玩店选得的泼墨仙人图', '华山剑经（攻击 +50）', ''],
  ['M0001', 0, '卓人清', 1, '玉鱼龙换拳经', '先找天剑门再交武当掌门玉鱼龙', '武当拳经（防御 +100）', ''],
  ['M0001', 0, '猪肉铺老板', 2, '熊掌换莲花剑图', '交付熊掌 ×1', '莲花剑锻造图纸', ''],
  ['M0001', 0, '巩光杰', 2, '药店冬虫夏草', '交付冬虫夏草 ×1', '圆月弯刀锻造图纸', ''],
  ['M0001', 0, '卖鱼女', 2, '2 条虹鲤换钓竿', '渔夫家接任务后交 2 条虹鲤', '芦竹钓竿组', ''],
  ['M0001', 0, '小白', 2, '小白鸡汤送母亲', '帮小白给母亲送鸡汤', '名声 +1 / 道德加成', ''],
  ['M0001', 0, '徐子易', 2, '洛阳茶馆论武林', '茶馆对话论兵器/门派/人物，鉴定100喝茶', '悟性 +10 / 武林通鉴背景剧情', ''],
  ['M0003', 0, '徐子骐', 1, '城外徐子骐传功（必做）', '洛阳城外找到小徐对话切磋', '习得《金雁功》心法', ''],
  ['M0003', 0, '猎户', 2, '城外猎户金线弓', '格斗场接任务后交 2000 钱给城外猎户', '金线弓', ''],

  // ── 杭州城 M0013 ──
  ['M0013', 0, '香儿', 1, '怡春院见香儿（天王线核心！）', '琴棋书画全 ≥40 方可见到本体', '开启天王归来真结局线硬前置', ''],
  ['M0013', 0, '蓝婷', 1, '蓝婷金发簪破案（蓝婷/天王线）', '桥头接案→明月楼五岳四龙→当铺花1万(鉴定≥70)赎真簪', '青龙散/好感 + 天王与蓝婷线关键旗标', ''],
  ['M0013', 0, '徐子易', 1, '茶楼听书切磋 4 场（必做）', '选最后一项连战 4 场赢 ≥3 场', '顶级饰品《武林通鉴》（武学常识 +100）', ''],
  ['M0013', 0, '史燕', 1, '史燕偷鹰形金冠饰', '大徐处打听后找史燕→怡春院右上宝箱取饰品', '自留攻+200神饰 或 还史燕换唐家霸王枪+七彩琉璃珠', ''],
  ['M0013', 0, '虚真', 1, '虚真送矿换神饰（移动NPC）', '全城巡逻，交黄晶矿×5 + 白晶矿×5', '观音明心鼎（暴击+10%）+ 虚真好感+30', ''],
  ['M0013', 0, '史刚', 1, '衙门凶杀案推理', '集齐 7 线索回报史捕头破案', '阴阳棍 + 称号「通天神探」', ''],
  ['M0013', 0, '陆少临', 1, '丐帮分舵站队（东厂/大忠分水岭）', '选帮海鲨帮（通东厂/大忠+识萧遥）或灵隐寺（仅大忠）', '决定朝廷东厂/大忠线分支与降龙十八掌前置', ''],
  ['M0013', 0, '秦红殇', 1, '禅地玉册赠秦红殇', '古玩店买禅地玉册赠太白楼门口秦红殇', '霹雳雷火弹×10 + 大量好感', ''],
  ['M0013', 0, '徐子骐', 2, '临水芙蓉图换呕血谱（移动NPC）', '唐伯虎猜诗得画后交给移动中的小徐', '呕血谱（暗器/棋艺珍品）', ''],
  ['M0013', 0, '唐伯虎', 2, '唐伯虎猜诗题画', '答对唐伯虎诗题', '临水芙蓉图', ''],
  ['M0013', 0, '字痴', 2, '字痴八题问答', '答案：2-4-1-4-4-1-1-3', '倪宽传赞（书法珍品）', ''],
  ['M0013', 0, '店小二', 2, '太白楼送 6 坛名酒', '按酒名分别送铁匠/鱼叟/卖伞/卖菜/卖扇/卖鱼', '一百年金古无双（+200内力）', ''],
  ['M0013', 0, '黑市商人', 1, '杭州码头黑市', '码头售卖承影剑/催眠剑/莲花剑/青冥剑等珍品', '前期高攻神兵直购', ''],

  // ── 成都城 M0019 ──
  ['M0019', 0, '年芙蓉', 1, '芙蓉坊主线：寻五食材', '拜访三门派后收集熊肉/稻香米/土红椒/月兰草/百里香', '推进成都主线 + 大量厨艺/好感', ''],
  ['M0019', 0, '唐冠南', 1, '唐门毒尸案（绝不可战败！）', '进唐门触发→找捕快→侧房战唐冠南', '战败直接触发乞丐结局结束游戏！', ''],
  ['M0019', 0, '纪玟', 1, '城外打熊拿野熊肉', '先问肉贩再出城找纪玟（好感高并肩，低则敌对）', '野熊肉（五食材之一）', ''],
  ['M0019', 0, '史燕', 1, '破庙百里香 / 偷月兰草', '百草门拿不到月兰草时史燕帮忙；破庙触发公孙坚战', '月兰草 / 百里香', ''],
  ['M0019', 0, '夏侯非', 2, '绝刀门拜访', '主线三门派拜访之一', '推进成都主线', ''],
  ['M0019', 0, '巩光杰', 2, '百草门拜访 & 月兰草', '好感高直接白送月兰草', '月兰草 + 推进成都主线', ''],

  // ── 大地图特殊动物伙伴 ──
  ['M0010', 0, '鳄鱼', 1, '隐藏动物伙伴：鳄鱼「佬二」', '铸剑山庄右上角携巨兔肉对话饲养员与鳄鱼', '5000 血强力动物队友「佬二」入队', ''],
  ['M0031', 0, '小猴子', 1, '隐藏动物伙伴：小猴子', '悬崖边反复对话多次（需前期触发阿猴挽仙桃）', '动物队友「小猴子」入队', '']
];
writeTsv('quest_npcs.tsv', ['mapCode', 'npcId', 'npcName', 'priority', 'questTitle', 'summary', 'reward', 'doneFlag'], QUEST_NPCS);

// 5. 精选地标表（landmarks.tsv，先内置空骨架，阶段二按实机扫描坐标自动精校填充）
const landmarksPath = path.join(OUT_DIR, 'landmarks.tsv');
if (!fs.existsSync(landmarksPath)) {
  writeTsv('landmarks.tsv', ['mapCode', 'name', 'tier', 'x', 'z', 'hint'], []);
} else {
  console.log('  [MAP-PACK] landmarks.tsv        preserved existing calibrated file');
}

console.log('Map data pack built successfully in:', OUT_DIR);
