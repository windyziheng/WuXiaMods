#!/usr/bin/env node
/**
 * build-codex-pack.js
 * 将 Common/docs/intel/data/*.json + Common/docs/guides/*.md + 原版分析表
 * 编译为游戏内置百科 Mod（WuxiaCodex）专用的紧凑分片 .tsv 数据包（Mods/WuxiaCodex/data/）。
 *
 * 特点：
 * - 纯 UTF-8 制表符分隔（\t），零 JSON 依赖，C# 3.0 毫秒级懒加载；
 * - 全量预计算中文拼音首字母（支持简拼全局搜索，如 lm -> 六脉神剑）；
 * - 总磁盘体积严格控制在 < 700 KB，适配 Unity 4.6 32 位进程低内存预算。
 */
const fs = require('fs');
const path = require('path');

const MODS_ROOT = path.resolve(__dirname, '..', '..', '..');
const INTEL_DATA = path.join(MODS_ROOT, 'Common', 'docs', 'intel', 'data');
const ANALYSIS_DIR = path.join(MODS_ROOT, 'AnswerHighlight', 'analysis');
const OUT_DIR = path.join(MODS_ROOT, 'WuxiaCodex', 'data');

fs.mkdirSync(OUT_DIR, { recursive: true });

// ── 1. 中文转拼音首字母（利用 Node ICU zh-Hans-CN-u-co-pinyin 排序边界）─────────
const PY_BOUNDARIES = [
  ['a', '吖'], ['b', '八'], ['c', '嚓'], ['d', '哒'], ['e', '妸'], ['f', '发'],
  ['g', '旮'], ['h', '哈'], ['j', '丌'], ['k', '咔'], ['l', '垃'], ['m', '妈'],
  ['n', '拿'], ['o', '喔'], ['p', '趴'], ['q', '七'], ['r', '蚺'], ['s', '仨'],
  ['t', '他'], ['w', '挖'], ['x', '夕'], ['y', '丫'], ['z', '匝']
];
const PY_SPECIAL = {
  '逍': 'x', '遥': 'y', '诀': 'j', '剑': 'j', '辟': 'b', '邪': 'x', '脉': 'm',
  '凌': 'l', '波': 'b', '微': 'w', '步': 'b', '降': 'x', '龙': 'l', '掌': 'z',
  '独': 'd', '孤': 'g', '九': 'j', '如': 'r', '来': 'l', '棍': 'g', '刀': 'd',
  '拳': 'q', '指': 'z', '爪': 'z', '腿': 't', '琴': 'q', '暗': 'a', '器': 'q',
  '沈': 's', '澜': 'l', '湘': 'x', '芸': 'y', '吹': 'c', '雪': 'x', '红': 'h',
  '殇': 's', '蓝': 'l', '婷': 't', '纪': 'j', '玟': 'w', '史': 's', '燕': 'y',
  '齐': 'q', '丽': 'l', '赵': 'z', '雅': 'y', '儿': 'e', '任': 'r', '清': 'q',
  '璇': 'x', '王': 'w', '蓉': 'r', '夜': 'y', '叉': 'c', '薇': 'w', '霓': 'n',
  '仙': 'x', '音': 'y', '傅': 'f', '寒': 'h', '杨': 'y', '云': 'y', '巩': 'g',
  '光': 'g', '杰': 'j', '虚': 'x', '真': 'z', '古': 'g', '实': 's', '关': 'g',
  '伟': 'w', '夏': 'x', '侯': 'h', '非': 'f', '西': 'x', '门': 'm', '峰': 'f',
  '商': 's', '仲': 'z', '仁': 'r', '唐': 't', '冠': 'g', '南': 'n', '陆': 'l',
  '少': 's', '临': 'l', '燕': 'y', '宇': 'y', '萧': 'x', '孟': 'm', '尝': 'c',
  '冥': 'm', '洗': 'x', '髓': 's', '阳': 'y', '禅': 'c', '宗': 'z', '莲': 'l',
  '华': 'h', '毒': 'd', '焰': 'y', '残': 'c', '鉴': 'j', '洛': 'l', '苍': 'c',
  '啸': 'x', '雁': 'y', '无': 'w', '相': 'x', '傲': 'a', '天': 't', '玄': 'x',
  '铁': 't', '骨': 'g', '尺': 'c', '断': 'd', '肠': 'c', '潜': 'q', '蛟': 'j',
  '噬': 's', '日': 'r', '碎': 's', '宇': 'y', '幽': 'y', '冥': 'm', '五': 'w',
  '色': 's', '甲': 'j', '黑': 'h', '观': 'g', '鼎': 'd', '鹰': 'y', '冠': 'g',
  '饰': 's', '龟': 'g', '雕': 'd', '像': 'x', '骰': 't', '子': 'z', '杜': 'd',
  '康': 'k', '杭': 'h', '州': 'z', '成': 'c', '都': 'd', '忘': 'w', '忧': 'y',
  '谷': 'g', '盟': 'm', '主': 'z', '霸': 'b', '东': 'd', '厂': 'c', '忠': 'z',
  '圣': 's', '堂': 't', '情': 'q', '紫': 'z', '兮': 'x', '衣': 'y', '唯': 'w',
  '尊': 'z', '鲶': 'n', '鳄': 'e', '佬': 'l', '猴': 'h', '鸡': 'j', '麒': 'q',
  '麟': 'l', '凰': 'h', '凤': 'f', '蟾': 'c', '蜍': 'c', '蛤': 'h', '蟆': 'm',
  '醉': 'z', '橘': 'j', '叟': 's', '丹': 'd', '青': 'q', '瑕': 'x', '荆': 'j',
  '棘': 'j', '轩': 'x', '胡': 'h', '雯': 'w', '蓉': 'r', '剑': 'j', '圣': 's'
};
const collator = new Intl.Collator('zh-Hans-CN-u-co-pinyin');

function charPinyin(ch) {
  if (/[a-zA-Z0-9]/.test(ch)) return ch.toLowerCase();
  if (PY_SPECIAL[ch]) return PY_SPECIAL[ch];
  const code = ch.charCodeAt(0);
  if (code < 0x4E00 || code > 0x9FFF) return '';
  let letter = '';
  for (let i = 0; i < PY_BOUNDARIES.length; i++) {
    if (collator.compare(ch, PY_BOUNDARIES[i][1]) >= 0) letter = PY_BOUNDARIES[i][0];
    else break;
  }
  return letter;
}

function toPinyinInitials(str) {
  if (!str) return '';
  let out = '';
  for (let i = 0; i < str.length; i++) out += charPinyin(str[i]);
  return out;
}

// 繁体→简体映射（将原版 BattleCondition/ItemData 等表中的繁体字统一为简体中文）
const T2S_SRC = '內傷暈眩點穴斷筋氣血攻擊防禦閃躲閃避暴擊反擊移動格數行動等級持續減少損失視力難以擊中對方恐懼縛身破綻機率霸體無視對方兩次乾坤挪移彈傷害識破卸勁抵禦橫練噬氣回復恢復歸元震擊拉近霹靂心法斬個敵增加累積狂暴重傷化功清除負向狀態感化淨驅除匯百川劇毒續戰還以再打十定身連踢鎖鹹魚味絕不低頭暫時傲氣輸格世驕全面戰鬥掙扎矛盾恰北紅殤討厭別人說潑辣催眠青龍散並且絕對鬧肚舒服嗜血振奮邪正魔教受死吧硬了腸通通興極度發動目標側進無雙護週遭圍環繞劇烈極強靈活飄忽詭異陰險毒辣殘酷剛猛霸道綿長堅固鋒利銳氣破甲虛弱緩慢遲鈍混亂瘋狂沉睡燃燒灼熱冰凍凍結麻痺癱瘓失明致盲靜默封招禁錮束縛魅惑迷魂膽怯畏懼懼怕憤怒狂熱專注凝神會心致命貫穿穿透吸取吸血吸藍護盾護體金鐘罩鐵布衫無敵免疫淨化驅散解除重生復活隱身潛行迅捷疾走飛躍閃現召喚分身鏡像幻影反彈反震荊棘報復復仇處決斬殺終結絕殺必殺奧義秘技絕學神功心法經訣譜錄志傳記';
const T2S_DST = '内伤晕眩点穴断筋气血攻击防御闪躲闪避暴击反击移动格数行动等级持续减少损失视力难以击中对方恐惧缚身破绽机率霸体无视对方两次乾坤挪移弹伤害识破卸劲抵御横练噬气回复恢复归元震击拉近霹雳心法斩个敌增加累积狂暴重伤化功清除负向状态感化净驱除汇百川剧毒续战还以再打十定身连踢锁咸鱼味绝不低头暂时傲气输格世骄全面战斗挣扎矛盾恰北红殇讨厌别人说泼辣催眠青龙散并且绝对闹肚舒服嗜血振奋邪正魔教受死吧硬了肠通通兴极度发动目标侧进无双护周遭围环绕剧烈极强灵活飘忽诡异阴险毒辣残酷刚猛霸道绵长坚固锋利锐气破甲虚弱缓慢迟钝混乱疯狂沉睡燃烧灼热冰冻冻结麻痹瘫痪失明致盲静默封招禁锢束缚魅惑迷魂胆怯畏惧惧怕愤怒狂热专注凝神会心致命贯穿穿透吸取吸血吸蓝护盾护体金钟罩铁布衫无敌免疫净化驱散解除重生复活隐身潜行迅捷疾走飞跃闪现召唤分身镜像幻影反弹反震荆棘报复复仇处决斩杀终结绝杀必杀奥义秘技绝学神功心法经诀谱录志传记';
const T2S_MAP = new Map();
for (let i = 0; i < Math.min(T2S_SRC.length, T2S_DST.length); i++) {
  if (T2S_SRC[i] !== T2S_DST[i]) T2S_MAP.set(T2S_SRC[i], T2S_DST[i]);
}
const T2S_EXTRA = {
  '當':'当','與':'与','為':'为','於':'于','對':'对','從':'从','將':'将','讓':'让','給':'给','這':'这','個':'个','們':'们',
  '來':'来','過':'过','還':'还','進':'进','開':'开','關':'关','見':'见','視':'视','聽':'听','說':'说','話':'话','語':'语',
  '時':'时','間':'间','機':'机','會':'会','體':'体','氣':'气','內':'内','術':'术','劍':'剑','槍':'枪','棍':'棍','雙':'双',
  '無':'无','萬':'万','億':'亿','兩':'两','點':'点','頭':'头','臉':'脸','腳':'脚','軀':'躯','骨':'骨','脈':'脉','經':'经',
  '傷':'伤','痛':'痛','療':'疗','癒':'愈','藥':'药','醫':'医','毒':'毒','蟲':'虫','蠱':'蛊','風':'风','雲':'云','雷':'雷',
  '電':'电','火':'火','燒':'烧','凍':'冻','寒':'寒','熱':'热','陽':'阳','陰':'阴','龍':'龙','鳳':'凤','虎':'虎','鷹':'鹰',
  '獅':'狮','馬':'马','鳥':'鸟','魚':'鱼','龜':'龟','敵':'敌','戰':'战','鬥':'斗','勝':'胜','敗':'败','殺':'杀','擊':'击',
  '斬':'斩','砍':'砍','刺':'刺','射':'射','擲':'掷','彈':'弹','禦':'御','擋':'挡','護':'护','盾':'盾','鎧':'铠','甲':'甲',
  '寶':'宝','銀':'银','銅':'铜','鐵':'铁','鋼':'钢','銳':'锐','鋒':'锋','長':'长','短':'短','輕':'轻','重':'重','強':'强',
  '弱':'弱','高':'高','低':'低','遠':'远','近':'近','滿':'满','空':'空','實':'实','虛':'虚','真':'真','假':'假','正':'正',
  '負':'负','增':'增','減':'减','加':'加','倍':'倍','變':'变','化':'化','轉':'转','換':'换','移':'移','動':'动','靜':'静',
  '定':'定','亂':'乱','暈':'晕','昏':'昏','盲':'盲','啞':'哑','聾':'聋','斷':'断','裂':'裂','碎':'碎','毀':'毁','滅':'灭',
  '絕':'绝','亡':'亡','死':'死','活':'活','復':'复','甦':'苏','醒':'醒','睡':'睡','夢':'梦','魂':'魂','魄':'魄','靈':'灵',
  '神':'神','聖':'圣','魔':'魔','妖':'妖','鬼':'鬼','仙':'仙','佛':'佛','俠':'侠','義':'义','禮':'礼','智':'智','信':'信',
  '忠':'忠','孝':'孝','仁':'仁','愛':'爱','情':'情','恨':'恨','怒':'怒','懼':'惧','驚':'惊','嚇':'吓','喜':'喜','樂':'乐',
  '悲':'悲','哀':'哀','怨':'怨','愁':'愁','憂':'忧','煩':'烦','惱':'恼','惡':'恶','善':'善','美':'美','醜':'丑','華':'华',
  '麗':'丽','輝':'辉','耀':'耀','閃':'闪','爍':'烁','明':'明','暗':'暗','黑':'黑','紅':'红','藍':'蓝','綠':'绿','黃':'黄',
  '紫':'紫','白':'白','青':'青','蒼':'苍','玄':'玄','幽':'幽','冥':'冥','極':'极','巔':'巅','峰':'峰','嶺':'岭','嶽':'岳',
  '峽':'峡','谷':'谷','淵':'渊','潭':'潭','泉':'泉','澤':'泽','湖':'湖','江':'江','河':'河','海':'海','濤':'涛','浪':'浪',
  '潮':'潮','霧':'雾','霞':'霞','霓':'霓','虹':'虹','霜':'霜','雪':'雪','露':'露','雨':'雨','晴':'晴','晝':'昼',
  '夜':'夜','曉':'晓','晨':'晨','暮':'暮','歲':'岁','年':'年','節':'节','歷':'历','紀':'纪','錄':'录','冊':'册','卷':'卷',
  '圖':'图','畫':'画','書':'书','筆':'笔','墨':'墨','紙':'纸','硯':'砚','琴':'琴','棋':'棋','詩':'诗','詞':'词','賦':'赋',
  '歌':'歌','舞':'舞','曲':'曲','韻':'韵','聲':'声','響':'响','鳴':'鸣','嘯':'啸','吼':'吼','吟':'吟','唱':'唱','嘆':'叹',
  '笑':'笑','哭':'哭','泣':'泣','淚':'泪','汗':'汗','飲':'饮','食':'食','酒':'酒','茶':'茶','飯':'饭','麵':'面','菜':'菜',
  '肉':'肉','果':'果','花':'花','草':'草','木':'木','林':'林','森':'森','樹':'树','葉':'叶','根':'根','枝':'枝','幹':'干',
  '種':'种','農':'农','漁':'渔','獵':'猎','礦':'矿','鍛':'锻','鑄':'铸','煉':'炼','丹':'丹','爐':'炉',
  '門':'门','派':'派','幫':'帮','會':'会','教':'教','宗':'宗','宮':'宫','殿':'殿','堂':'堂','閣':'阁','樓':'楼','臺':'台',
  '莊':'庄','府':'府','院':'院','館':'馆','寺':'寺','廟':'庙','觀':'观','庵':'庵','寨':'寨','堡':'堡','城':'城','鎮':'镇',
  '村':'村','鄉':'乡','國':'国','朝':'朝','廷':'廷','軍':'军','師':'师','將':'将','帥':'帅','兵':'兵','卒':'卒','賊':'贼',
  '盜':'盗','匪':'匪','寇':'寇','士':'士','儒':'儒','僧':'僧','道':'道','尼':'尼','卜':'卜',
  '星':'星','相':'相','商':'商','賈':'贾','工':'工','匠':'匠','徒':'徒','弟':'弟','兄':'兄','姊':'姐','妹':'妹',
  '父':'父','母':'母','親':'亲','友':'友','伴':'伴','侶':'侣','妻':'妻','夫':'夫','兒':'儿','女':'女','孫':'孙','祖':'祖',
  '輩':'辈','代':'代','世':'世','界':'界','處':'处','所':'所','方':'方','向':'向','位':'位','置':'置','離':'离',
  '距':'距','圍':'围','範':'范','廣':'广','狹':'狭','深':'深','淺':'浅','厚':'厚','薄':'薄','粗':'粗','細':'细','密':'密',
  '疏':'疏','緊':'紧','鬆':'松','軟':'软','硬':'硬','剛':'刚','柔':'柔','快':'快','慢':'慢','遲':'迟','緩':'缓','急':'急',
  '驟':'骤','猛':'猛','烈':'烈','劇':'剧','微':'微','甚':'甚','最':'最','頗':'颇','稍':'稍',
  '略':'略','僅':'仅','獨':'独','單':'单','全':'全','總':'总','皆':'皆','均':'均','俱':'俱','盡':'尽','畢':'毕','終':'终',
  '始':'始','初':'初','末':'末','舊':'旧','新':'新','古':'古','今':'今','昔':'昔','現':'现','已':'已','必':'必',
  '須':'须','應':'应','該':'该','能':'能','願':'愿','欲':'欲','想':'想','思':'思','念':'念','憶':'忆',
  '忘':'忘','記':'记','知':'知','識':'识','懂':'懂','曉':'晓','悟':'悟','覺':'觉','察':'察','看':'看','望':'望',
  '瞧':'瞧','瞅':'瞅','盯':'盯','瞄':'瞄','尋':'寻','覓':'觅','找':'找','探':'探','查':'查','問':'问','詢':'询','答':'答',
  '談':'谈','聊':'聊','論':'论','議':'议','評':'评','判':'判','決':'决','選':'选','擇':'择','取':'取',
  '得':'得','獲':'获','失':'失','棄':'弃','捨':'舍','留':'留','存':'存','藏':'藏','隱':'隐','顯':'显','露':'露',
  '發':'发','生':'生','成':'成','就':'就','造':'造','製':'制','作':'作','辦':'办','理':'理','治':'治',
  '修':'修','練':'练','習':'习','學':'学','授':'授','傳':'传','承':'承','繼':'继','續':'续','延':'延','伸':'伸',
  '展':'展','張':'张','縮':'缩','收':'收','放':'放','釋':'释','解':'解','結':'结','縛':'缚','綁':'绑','鎖':'锁',
  '閉':'闭','封':'封','禁':'禁','止':'止','停':'停','歇':'歇','息':'息','休':'休','退':'退','攻':'攻','守':'守',
  '防':'防','備':'备','襲':'袭','突':'突','破':'破','衝':'冲','撞':'撞','推':'推','拉':'拉','扯':'扯','抓':'抓','握':'握',
  '持':'持','執':'执','舉':'举','提':'提','攜':'携','帶':'带','領':'领','率':'率','統':'统','御':'御','駕':'驾','乘':'乘',
  '騎':'骑','奔':'奔','跑':'跑','走':'走','行':'行','步':'步','踏':'踏','踩':'踩','躍':'跃','跳':'跳','飛':'飞','翔':'翔',
  '飄':'飘','蕩':'荡','浮':'浮','沉':'沉','墜':'坠','落':'落','降':'降','升':'升','漲':'涨','跌':'跌','傾':'倾','倒':'倒',
  '立':'立','坐':'坐','臥':'卧','躺':'躺','跪':'跪','拜':'拜','揖':'揖','拱':'拱','揮':'挥','舞':'舞','掃':'扫','劈':'劈',
  '削':'削','割':'割','切':'切','剝':'剥','撕':'撕','砸':'砸','敲':'敲','打':'打','拍':'拍','轟':'轰',
  '爆':'爆','炸':'炸','燃':'燃','焚':'焚','烤':'烤','煮':'煮','煎':'煎','炒':'炒','烹':'烹','調':'调','和':'和','合':'合',
  '併':'并','聚':'聚','集':'集','匯':'汇','散':'散','分':'分','別':'别','隔':'隔','阻':'阻','礙':'碍',
  '攔':'拦','截':'截','困':'困','陷':'陷','入':'入','出':'出','歸':'归','返':'返','回':'回',
  '去':'去','往':'往','赴':'赴','抵':'抵','達':'达','至':'至','臨':'临','登':'登','攀':'攀','越':'越','跨':'跨','穿':'穿',
  '透':'透','貫':'贯','通':'通','暢':'畅','順':'顺','逆':'逆','反':'反','偏':'偏','斜':'斜','直':'直','曲':'曲',
  '彎':'弯','繞':'绕','迴':'回','旋':'旋','翻':'翻','滾':'滚','震':'震','顫':'颤','抖':'抖','搖':'摇','晃':'晃',
  '擺':'摆','觸':'触','碰':'碰','摸':'摸','按':'按','壓':'压','擠':'挤','捏':'捏','揉':'揉','搓':'搓','擦':'擦',
  '抹':'抹','塗':'涂','染':'染','洗':'洗','滌':'涤','淨':'净','清':'清','潔':'洁','污':'污','濁':'浊','雜':'杂','純':'纯',
  '精':'精','粹':'粹','妙':'妙','奇':'奇','異':'异','怪':'怪','詭':'诡','詐':'诈','狡':'狡','猾':'猾','險':'险',
  '狠':'狠','辣':'辣','殘':'残','忍':'忍','暴':'暴','虐':'虐','兇':'凶','悍':'悍','勇':'勇','敢':'敢',
  '威':'威','武':'武','雄':'雄','壯':'壮','豪':'豪','邁':'迈','爽':'爽','朗':'朗','豁':'豁','瀟':'潇','灑':'洒',
  '逸':'逸','俊':'俊','雅':'雅','秀':'秀','嬌':'娇','媚':'媚','艷':'艳','倫':'伦','群':'群',
  '眾':'众','多':'多','寡':'寡','少':'少','稀':'稀','罕':'罕','珍':'珍','貴':'贵','賤':'贱','貧':'贫','富':'富','饒':'饶',
  '豐':'丰','盛':'盛','衰':'衰','興':'兴','旺':'旺','昌':'昌','隆':'隆','榮':'荣','譽':'誉','名':'名',
  '勢':'势','權':'权','利':'利','益':'益','害':'害','禍':'祸','福':'福','吉':'吉','祥':'祥','瑞':'瑞',
  '災':'灾','劫':'劫','難':'难','厄':'厄','運':'运','命':'命','緣':'缘','份':'份','數':'数','算':'算','計':'计','謀':'谋',
  '策':'策','陣':'阵','法':'法','式':'式','招':'招','套':'套','路':'路','訣':'诀','要':'要',
  '理':'理','操':'操','節':'节','膽':'胆','量':'量','度':'度',
  '胸':'胸','懷':'怀','志':'志','期':'期','待':'待','盼':'盼','求':'求','索':'索',
  '爭':'争','奪':'夺','搶':'抢','佔':'占','據':'据','霸':'霸','稱':'称','尊':'尊','敬':'敬','崇':'崇','仰':'仰','慕':'慕',
  '欽':'钦','佩':'佩','服':'服','讚':'赞','嘆':'叹','賞':'赏','賜':'赐','贈':'赠','送':'送','奉':'奉','獻':'献','報':'报',
  '酬':'酬','謝':'谢','恩':'恩','惠':'惠','慈':'慈','悲':'悲','憐':'怜','憫':'悯','惜':'惜',
  '救':'救','援':'援','助':'助','幫':'帮','扶':'扶','濟':'济','賑':'赈','施':'施','佈':'布','懲':'惩',
  '罰':'罚','戒':'戒','警':'警','告':'告','誡':'诫','訓':'训','斥':'斥','責':'责','罵':'骂','譏':'讥','諷':'讽','嘲':'嘲',
  '戲':'戏','弄':'弄','欺':'欺','騙':'骗','瞞':'瞒','誘':'诱','惑':'惑','挑':'挑','撥':'拨','煽':'煽',
  '脅':'胁','迫':'迫','逼':'逼','榨':'榨','剝':'剥','削':'削','掠':'掠','擄':'掳','囚':'囚',
  '押':'押','審':'审','訊':'讯','刑':'刑','戮':'戮','屠':'屠','誅':'诛','討':'讨','伐':'伐',
  '征':'征','剿':'剿','平':'平','安':'安','寧':'宁','穩':'稳','固':'固','保':'保','衛':'卫','鎮':'镇',
  '駐':'驻','紮':'扎','營':'营','壘':'垒','隘':'隘','樞':'枢','紐':'纽','核':'核','心':'心',
  '臟':'脏','腑':'腑','筋':'筋','絡':'络','穴':'穴','竅':'窍','丹':'丹','田':'田','海':'海','任':'任','督':'督',
  '帶':'带','蹺':'跷','維':'维','勁':'劲','力':'力','功':'功',
  '境':'境','層':'层','次':'次','級':'级','階':'阶','品':'品','等':'等',
  '榜':'榜','首':'首','冠':'冠','魁':'魁','元':'元','亞':'亚','季':'季','尾':'尾','餘':'余','剩':'剩','欠':'欠',
  '缺':'缺','損':'损','耗':'耗','費':'费','消':'消','補':'补','充':'充','盈':'盈','溢':'溢','飆':'飙',
  '竄':'窜','騰':'腾','疊':'叠','累':'累','積':'积','重':'重',
  '複':'复','參':'参','錯':'错','誤':'误','差':'差','敗':'败',
  '效':'效','果':'果','驗':'验','證':'证','據':'据','跡':'迹','象':'象','徵':'征','兆':'兆','候':'候',
  '巧':'巧','逢':'逢','遇':'遇','聚':'聚',
  '裏':'里','麼':'么','誰':'谁','哪':'哪','條':'条','把':'把','件':'件','隻':'只','匹':'匹','尾':'尾','顆':'颗','粒':'粒',
  '塊':'块','片':'片','段':'段','節':'节','篇':'篇','章':'章','場':'场','番':'番','輪':'轮',
  '遍':'遍','趟':'趟','遭':'遭','分':'分','寸':'寸','尺':'尺','丈':'丈','里':'里','格':'格',
  '錢':'钱','文':'文','貫':'贯','千':'千','百':'百','零':'零','壹':'一','貳':'二',
  '糲':'粝','陜':'陕'
};
for (const [k, v] of Object.entries(T2S_EXTRA)) if (k.length === 1 && k !== v) T2S_MAP.set(k, v);

function toSimplified(str) {
  if (!str) return '';
  let out = '';
  for (let i = 0; i < str.length; i++) {
    const ch = str[i];
    out += T2S_MAP.get(ch) || ch;
  }
  return out;
}

function stripGameTags(s) {
  if (s === null || s === undefined) return '';
  return String(s)
    .replace(/\[[0-9A-Fa-f]{6}\]/g, '')
    .replace(/\[-\]/g, '')
    .replace(/【右键点击装备】/g, '')
    .replace(/<N#>/g, '主角')
    .replace(/<br\s*\/?>/gi, ' ')
    .replace(/︻/g, '【')
    .replace(/︼/g, '】');
}

function clean(s) {
  if (s === null || s === undefined) return '';
  return String(s).replace(/[\t\r\n]+/g, ' ').replace(/\s{2,}/g, ' ').trim();
}

function cleanRich(s) {
  return toSimplified(clean(stripGameTags(s)));
}

function writeTsv(filename, header, rows) {
  const lines = ['#' + header.join('\t')];
  for (const r of rows) {
    lines.push(r.map(clean).join('\t'));
  }
  const dest = path.join(OUT_DIR, filename);
  fs.writeFileSync(dest, lines.join('\n') + '\n', 'utf8');
  const kb = (fs.statSync(dest).size / 1024).toFixed(1);
  console.log(`  [PACK] ${filename.padEnd(24)} ${String(rows.length).padStart(4)} rows  (${kb} KB)`);
  return dest;
}

function readJson(name) {
  return JSON.parse(fs.readFileSync(path.join(INTEL_DATA, name), 'utf8'));
}

function readRawTsv(filename) {
  const full = path.join(ANALYSIS_DIR, filename);
  if (!fs.existsSync(full)) return [];
  const raw = fs.readFileSync(full, 'utf8').replace(/^\uFEFF/, '');
  return raw.split(/\r?\n/).filter(l => l.trim() && !l.startsWith('#')).map(l => l.split('\t'));
}

// ── 2. 格式化获取来源（面向真实玩家可读摘要）────────────────────────────────────
const wanderJsonForLookup = readJson('wander-events.json');
const wanderTitleMap = new Map();
for (const w of wanderJsonForLookup.items) {
  wanderTitleMap.set(w.id, `${w.location}·${w.title}${w.window ? '(' + w.window + ')' : ''}`);
}

function formatSources(sources, maxItems = 4) {
  if (!Array.isArray(sources) || sources.length === 0) return '剧情/初始/特殊事件习得';
  const out = [];
  const seen = new Set();
  for (const s of sources) {
    let text = '';
    if (s.type === 'default') {
      text = s.note || '开局默认获得';
    } else if (s.type === 'store') {
      const storeLabel = s.storeLabel || s.storeName || s.mapName || ('商店' + s.storeId);
      text = `商店购买：${storeLabel}` + (s.price ? `(${s.price}钱)` : '');
    } else if (s.type === 'chest_direct') {
      text = `宝箱直出：${s.mapName || s.map}(${s.boxId})`;
    } else if (s.type === 'mining_box') {
      text = `挖矿宝箱：${s.boxName}(连击≥${s.minCombo || 0}，鉴定≥${s.needAppraisal || 0})`;
    } else if (s.type === 'appraisal_box') {
      text = `古董鉴定：${s.boxName || '待鉴定木箱'}(鉴定≥${s.needAppraisal || 0})`;
    } else if (s.type === 'blacksmith') {
      text = `打铁锻造(配方${s.recipeId || ''}${s.needLevel ? '，打铁≥' + s.needLevel : ''})`;
    } else if (s.type === 'secret_manual') {
      const mName = s.name || s.manualName || s.itemName || '秘籍';
      const innerList = s.itemSources || s.manualSources || [];
      const inner = Array.isArray(innerList) && innerList.length > 0
        ? formatSources(innerList, 2)
        : '';
      text = `秘籍《${mName}》` + (inner ? `[${inner}]` : '');
    } else if (s.type === 'develop_talk') {
      const roots = Array.isArray(s.roots) ? s.roots : [];
      if (roots.length > 0) {
        const r = roots[0];
        if (wanderTitleMap.has(r.eventId)) {
          text = `养成闲逛：${wanderTitleMap.get(r.eventId)}`;
        } else if (r.entryType === 'plot_auto') {
          text = `养成主线自动剧情(${r.date || ('第' + r.round + '回合')})`;
        } else {
          const pool = r.pool ? r.pool + '·' : '';
          const dt = r.date ? `(${r.date})` : (r.window ? `(${r.window})` : '');
          const cond = Array.isArray(r.conditions) && r.conditions.length ? ` [${r.conditions.slice(0, 2).join('，')}]` : '';
          text = `养成剧情：${pool}${r.title || ('事件' + (r.eventId || s.talkGroup))}${dt}${cond}`;
        }
      } else {
        const loc = s.location ? `${s.location}·` : '';
        text = `养成事件：${loc}${s.title || ('事件' + (s.eventId || s.talkGroup || ''))}`;
      }
    } else if (s.type === 'reward') {
      const callers = Array.isArray(s.callers) ? s.callers : [];
      if (callers.length > 0) {
        const c = callers[0];
        if (c.type === 'quest') text = `任务奖励：${c.map ? c.map + '·' : ''}${c.name || c.questId}`;
        else if (c.type === 'chest') text = `宝箱奖励：${c.mapName || c.map || ''}(${c.boxId})`;
        else if (c.type === 'movie') text = `剧情奖励：${c.sceneName || c.scene || ''}·${c.groupName || c.groupId}`;
        else if (c.type === 'develop') text = `养成奖励：${wanderTitleMap.get(c.eventId) || c.title || ('事件' + c.eventId)}`;
        else if (c.type === 'battle') text = `战斗奖励：${c.battleName || ('战斗' + c.battleId)}`;
        else if (c.type === 'map_talk') text = `大地图对话奖励(${c.npc && c.npc !== '0' ? c.npc : '剧情NPC'})`;
        else text = `剧情奖励(#${s.rewardId})`;
      } else {
        text = `剧情/战斗奖励(#${s.rewardId})`;
      }
    } else if (s.label || s.desc || s.name) {
      text = s.label || s.desc || s.name;
    }
    text = clean(text);
    if (text && !seen.has(text)) {
      seen.add(text);
      out.push(text);
      if (out.length >= maxItems) break;
    }
  }
  return out.length > 0 ? toSimplified(out.join('；')) : '剧情/事件获取';
}

// ── 2.5 预索引原版图标与写实立绘映射（供全部分片共享，零重复 IO）─────────────────
const earlyItemIconById = new Map();
const earlyItemIconByName = new Map();
for (const r of readRawTsv('textfile-ItemData.txt')) {
  const id = parseInt(r[0], 10);
  const nm = clean(r[1]);
  const ic = clean(r[4]);
  if (!ic || ic === '0') continue;
  if (!isNaN(id)) earlyItemIconById.set(id, ic);
  if (nm && !earlyItemIconByName.has(nm)) earlyItemIconByName.set(nm, ic);
}
const earlyRoutineIconById = new Map();
for (const r of readRawTsv('textfile-RoutineData.txt')) {
  const id = parseInt(r[0], 10);
  const ic = clean(r[10]);
  if (!isNaN(id) && ic && ic !== '0') earlyRoutineIconById.set(id, ic);
}
const earlyNeigongIconById = new Map();
for (const r of readRawTsv('textfile-BattleNeigong.txt')) {
  const id = parseInt(r[0], 10);
  const ic = clean(r[5]);
  if (!isNaN(id) && ic && ic !== '0') earlyNeigongIconById.set(id, ic);
}
const earlyCondIconById = new Map();
for (const r of readRawTsv('textfile-BattleCondition.txt')) {
  const id = parseInt(r[0], 10);
  const ic = clean(r[3]);
  if (!isNaN(id) && ic && ic !== '0') earlyCondIconById.set(id, ic);
}
const earlyNpcPortById = new Map();
const earlyNpcPortByName = new Map();
for (const r of readRawTsv('textfile-NpcData.txt')) {
  const id = parseInt(r[0], 10);
  const big = clean(r[2]);
  const mapH = clean(r[3]);
  const nm = clean(r[5]);
  const port = (big && big !== '0') ? big : ((mapH && mapH !== '0') ? mapH : '');
  if (!port) continue;
  if (!isNaN(id) && !earlyNpcPortById.has(id)) earlyNpcPortById.set(id, port);
  if (nm && !earlyNpcPortByName.has(nm)) earlyNpcPortByName.set(nm, port);
}

// ── 3. 武功 60 门（martial_arts.tsv）───────────────────────────────────────────
const MA_PROGRESS_LINK = {
  70012: 'codex://progress/art/70012', // 六脉神剑
  70052: 'codex://progress/art/70052', // 辟邪剑法
  70007: 'codex://progress/art/70007', // 降龙十八掌
  10709: 'codex://progress/art/10709', // 无敌极限流
  70013: 'codex://progress/art/70013', // 情意七剑
  70002: 'codex://progress/art/70002'  // 野球拳
};

const maJson = readJson('martial-arts.json');
const maRows = maJson.items.map(m => {
  const sp = m.specialAdd ? `${m.specialAdd.propName}+${m.specialAdd.percent}%` : '无隐藏加成';
  const skills = (m.skills || []).map(sk => {
    const conds = (sk.conditions || []).map(c => c.name).filter(Boolean).slice(0, 3).join('/');
    return `${sk.name}(Lv${sk.learnLevel},伤${sk.minDamage}-${sk.maxDamage},耗${sk.mpCost},CD${sk.cd}${conds ? ',' + conds : ''})`;
  }).join(' | ');
  const srcText = formatSources(m.sources, 3);
  const manualHint = m.secretManual && m.secretManual.useLimit && m.secretManual.useLimit.length
    ? `【学习门槛：${m.secretManual.useLimit.join('、')}】` : '';
  return [
    m.id, m.name, toPinyinInitials(m.name), m.category, m.wearWeaponName || m.category,
    sp, m.expTier || 1, skills, manualHint + srcText, MA_PROGRESS_LINK[m.id] || '',
    earlyRoutineIconById.get(m.id) || ''
  ];
});
writeTsv('martial_arts.tsv',
  ['id', 'name', 'pinyin', 'category', 'weapon', 'specialAdd', 'expTier', 'skills', 'sources', 'linkProgress', 'icon'],
  maRows);

// ── 4. 内功 14 本（neigong.tsv）───────────────────────────────────────────────
const NG_PROGRESS_LINK = {
  60013: 'codex://progress/art/60013', // 凌波微步
  60010: 'codex://progress/art/60010', // 小无相功
  60002: 'codex://progress/art/60010', // 日月神功(同组对比)
  60014: 'codex://progress/art/60014', // 九阳神功
  60011: 'codex://progress/art/60014', // 北冥神功
  60012: 'codex://progress/art/60014'  // 洗髓经
};
function formatPerTrainGain(p) {
  p = p || {};
  const parts = [];
  if (p.hp) parts.push(`气血+${p.hp}`);
  if (p.mp) parts.push(`内力+${p.mp}`);
  if (p.atk) parts.push(`攻击+${p.atk}`);
  if (p.def) parts.push(`防御+${p.def}`);
  if (p.lightExp) parts.push(`轻功经验+${p.lightExp}`);
  if (p.poison) parts.push(`毒术+${p.poison}`);
  return parts.join(' ');
}
const ngJson = readJson('neigong.json');
const ngRows = ngJson.items.map(n => {
  const p = n.perLevel || {};
  const gainStr = formatPerTrainGain(p);
  const perStr = `${p.hp || 0}/${p.mp || 0}/${p.atk || 0}/${p.def || 0}/${p.lightExp || 0}/${p.poison || 0}`;
  return [
    n.id, n.name, toPinyinInitials(n.name), n.expTier || 1, gainStr, perStr,
    n.desc || '', formatSources(n.sources, 3), NG_PROGRESS_LINK[n.id] || '',
    earlyNeigongIconById.get(n.id) || ''
  ];
});
writeTsv('neigong.tsv',
  ['id', 'name', 'pinyin', 'expTier', 'trainGain', 'perLevel', 'desc', 'sources', 'linkProgress', 'icon'],
  ngRows);

// ── 5. 神兵装备 209 件（equipment.tsv）────────────────────────────────────────
const eqJson = readJson('equipment.json');
// 标记可作为进阶打铁胚子的装备 ID
const baseBlankIds = new Set();
for (const r of (eqJson.forgeRecipes || [])) {
  for (const mat of (r.materials || [])) {
    if (mat.itemId) baseBlankIds.add(mat.itemId);
  }
}
const SLOT_CN = { weapon: '武器', armor: '防具', accessory: '饰品' };
const eqRows = eqJson.items.map(e => {
  const st = e.stats || {};
  const parts = [];
  if (st.atk) parts.push(`攻+${st.atk}`);
  if (st.def) parts.push(`防+${st.def}`);
  if (st.crit) parts.push(`暴+${st.crit}%`);
  if (st.dodge) parts.push(`闪+${st.dodge}%`);
  if (st.counter) parts.push(`反+${st.counter}%`);
  if (st.antiCrit) parts.push(`防暴+${st.antiCrit}%`);
  if (st.antiCounter) parts.push(`防反+${st.antiCounter}%`);
  for (const bp of (st.baseProps || [])) parts.push(`${bp.prop || bp.name || ''}${bp.value >= 0 ? '+' : ''}${bp.value}`);
  for (const cd of (st.conditions || [])) parts.push(`[${cd.name}]${cd.desc ? ':' + cd.desc : ''}`);
  const statsStr = cleanRich(parts.join('、')) || '特殊功能装备';

  let recipeId = 0;
  let matsStr = '';
  if (Array.isArray(e.craftRecipes) && e.craftRecipes.length > 0) {
    const cr = e.craftRecipes[0];
    recipeId = cr.recipeId || 0;
    matsStr = (cr.materials || []).map(m => `${m.name}×${m.count || m.amount || 1}`).join('+');
  }
  const isBlank = baseBlankIds.has(e.id) ? 1 : 0;
  const cat = e.slot === 'weapon' ? (e.weaponCategory || '武器') : (SLOT_CN[e.slot] || e.slot);

  // 自动匹配关联城市攻略链接
  let linkScene = '';
  for (const s of (e.sources || [])) {
    if (s.map === 'M0005') { linkScene = 'codex://guide/scene/dukang'; break; }
    if (s.map === 'M0001' || s.map === 'M0003') { linkScene = 'codex://guide/scene/luoyang'; break; }
    if (s.map === 'M0013') { linkScene = 'codex://guide/scene/hangzhou'; break; }
    if (s.map === 'M0019') { linkScene = 'codex://guide/scene/chengdu'; break; }
  }
  return [
    e.id, e.name, toPinyinInitials(e.name), e.slot, cat, e.buyPrice || 0,
    statsStr, recipeId, matsStr, isBlank, formatSources(e.sources, 3), linkScene,
    earlyItemIconById.get(e.id) || ''
  ];
});
writeTsv('equipment.tsv',
  ['id', 'name', 'pinyin', 'slot', 'category', 'buyPrice', 'stats', 'recipeId', 'materials', 'isBlank', 'sources', 'linkScene', 'icon'],
  eqRows);

// ── 6. 十四天书策略（tactics.tsv）─────────────────────────────────────────────
// 直接对齐游戏原版 DevelopQuestData 6000301..6001601 & tactics.json（技能组/索引、关联好友与互斥标志）
const TACTIC_META = {
  12001: { sg: 2, si: 3, sn: 100, sName: '剑法', npcs: '100037,100072,100299', nNeed: 60, nText: '方云华/西门峰/燕宇≥60', win: '140~170', conflict: '' },
  12002: { sg: 2, si: 4, sn: 100, sName: '刀法', npcs: '100085,100089,100297', nNeed: 60, nText: '夏侯非/商仲仁/陆少临≥60', win: '140~170', conflict: '' },
  12003: { sg: 2, si: 0, sn: 100, sName: '拳掌', npcs: '100036,100075', nNeed: 60, nText: '古实/江瑜≥60', win: '140~170', conflict: '' },
  12004: { sg: 2, si: 5, sn: 100, sName: '棍法', npcs: '100066,100043', nNeed: 60, nText: '史义/虚真≥60', win: '140~170', conflict: '' },
  12005: { sg: 2, si: 7, sn: 100, sName: '暗器', npcs: '100081,100082', nNeed: 60, nText: '唐冠南/唐中慧≥60', win: '140~170', conflict: '' },
  12006: { sg: 3, si: 6, sn: 100, sName: '鉴定', npcs: '100059,100055', nNeed: 60, nText: '史燕/赵雅儿≥60', win: '140~170', conflict: '' },
  12007: { sg: 3, si: 8, sn: 100, sName: '厨艺', npcs: '100098,100021', nNeed: 60, nText: '萧遥/王蓉≥60', win: '140~170', conflict: '' },
  12008: { sg: 3, si: 1, sn: 100, sName: '打猎', npcs: '100078,100056', nNeed: 60, nText: '关伟/纪玟≥60', win: '135~170', conflict: '' },
  12009: { sg: 3, si: 0, sn: 100, sName: '挖矿', npcs: '100019,100057', nNeed: 60, nText: '老胡/秦红殇≥60（另需打铁≥100）', win: '140~170', conflict: '' },
  12010: { sg: 3, si: 2, sn: 100, sName: '钓鱼', npcs: '100419,100026', nNeed: 60, nText: '花痴/醉仙≥60', win: '140~170', conflict: '' },
  12011: { sg: 4, si: 0, sn: 100, sName: '乐理', npcs: '100027,100029,100030,100031', nNeed: 60, nText: '琴棋书画全≥100，橘叟/仙音/书生/丹青≥60', win: '140~170', conflict: '' },
  12012: { sg: 3, si: 3, sn: 100, sName: '采药', npcs: '100035,100028', nNeed: 60, nText: '采药/炼丹/医术全≥100，沈湘芸/神医≥60', win: '100~170', conflict: '' },
  12013: { sg: 4, si: 2, sn: 100, sName: '毒术', npcs: '100058', nNeed: 60, nText: '蓝婷≥60（注意：与沈澜五毒宝典 7910001 互斥）', win: '128~158', conflict: '7910001' },
  12014: { sg: 4, si: 6, sn: 100, sName: '酒艺', npcs: '100092,100091,100094', nNeed: 60, nText: '酒艺≥100，傅剑寒/杨云/任剑南≥60（原版未挂入紧急池）', win: '140~170', conflict: '' }
};
const TACTIC_WEAPON_ICON = { 4: 'routine:RoutinImage04', 5: 'routine:RoutinImage05', 1: 'routine:RoutinImage01', 6: 'routine:RoutinImage06', 8: 'routine:RoutinImage08' };
const tacJson = readJson('tactics.json');
const tacRows = tacJson.items.filter(t => t.id >= 12001 && t.id <= 12014).map(t => {
  const u = t.unlock || {};
  const m = TACTIC_META[t.id] || { sg: -1, si: -1, sn: 0, sName: '', npcs: '', nNeed: 0, nText: '', win: '', conflict: '' };
  const extraUnmounted = (t.id === 12014) ? '【原版异常】v1.0.3.1 DevelopQuestData 中 6002114/6001601 误设为 iType=0（未挂入紧急池，纯原版常规不可刷出）；理论条件：酒艺≥100、傅剑寒/杨云/任剑南≥60' : '';
  const condText = cleanRich(extraUnmounted || ((u.unlockConditions || []).join('；') + (u.note ? `（${u.note}）` : '')));
  let tIcon = 'sprite:UI_fight_tactic01';
  if (t.targetWeapon && TACTIC_WEAPON_ICON[t.targetWeapon]) {
    tIcon = TACTIC_WEAPON_ICON[t.targetWeapon];
  } else if (Array.isArray(t.conditions) && t.conditions.length === 1) {
    const ci = earlyCondIconById.get(t.conditions[0].id);
    if (ci) tIcon = 'sprite:' + ci;
  }
  return [
    t.id, t.name, toPinyinInitials(t.name), t.cost || 0, t.desc || '',
    u.preludeEventId || 0, u.unlockEventId || 0, m.sg, m.si, m.sn, m.sName,
    m.npcs, m.nNeed, m.nText, m.conflict, condText, tIcon
  ];
});
writeTsv('tactics.tsv',
  ['id', 'name', 'pinyin', 'cost', 'desc', 'preludeId', 'unlockId', 'skillGroup', 'skillIdx', 'skillNeed', 'skillName', 'npcIds', 'npcNeed', 'npcText', 'conflictFlag', 'unlockText', 'icon'],
  tacRows);

// ── 7. 全 25 天赋（talents.tsv）───────────────────────────────────────────────
const talJson = readJson('talents.json');
const talRows = talJson.items.map(t => [
  t.id, t.groupName, t.name, toPinyinInitials(t.name), t.isDefault ? 1 : 0,
  t.unlockType || 0, t.unlockValue || 0, t.unlockText || '初始可用', t.desc || ''
]);
writeTsv('talents.tsv',
  ['id', 'groupName', 'name', 'pinyin', 'isDefault', 'unlockType', 'unlockValue', 'unlockText', 'desc'],
  talRows);

// ── 8. 全 111 宝箱（chests.tsv）───────────────────────────────────────────────
const HIGH_VALUE_RE = /剑|刀|棍|甲|图|秘籍|宝典|雕像|通鉴|冠饰|指|掌|枪|弓|佛珠|天堂|帖|经|谱|丹|丸/;
const chJson = readJson('chests.json');
const chRows = chJson.items.map(c => {
  const rew = (c.rewards || []).join('、');
  const hv = HIGH_VALUE_RE.test(rew) ? 1 : 0;
  const typeCn = c.boxType === 0 ? '直接开' : (c.boxType === 1 ? '钥匙/任务' : '推箱子');
  const keyText = (c.keyItem && typeof c.keyItem === 'object')
    ? (c.keyItem.name || String(c.keyItem.itemId || ''))
    : (c.keyItem || '');
  const questText = (c.needQuest && typeof c.needQuest === 'object')
    ? (c.needQuest.name || String(c.needQuest.questId || ''))
    : (c.needQuest || '');
  const req = keyText || questText || (c.boxType === 2 ? `限${c.moveCount || 0}步` : '无门槛');
  let chestIcon = 'i00420';
  for (const rw of (c.rewards || [])) {
    const cleanNm = String(rw).replace(/[×xX\*]\d+.*$/, '').replace(/[（(].*$/, '').trim();
    if (earlyItemIconByName.has(cleanNm)) { chestIcon = earlyItemIconByName.get(cleanNm); break; }
  }
  let mapLabel = c.mapName || c.map || '';
  if (mapLabel === 'M0035') mapLabel = '唐府密室(M0035)';
  return [c.boxId, c.map, mapLabel, typeCn, req, rew, hv, chestIcon];
});
writeTsv('chests.tsv',
  ['boxId', 'mapCode', 'mapName', 'boxType', 'req', 'rewards', 'isHighValue', 'icon'],
  chRows);

// ── 9. 全 42 称号（titles.tsv）────────────────────────────────────────────────
const tiJson = readJson('titles.json');
const tiRows = tiJson.items.map(t => {
  const src = formatSources(t.sources, 2);
  const isMaster = (t.desc || '').includes('100') || (t.name || '').includes('宗师') || (t.name || '').includes('神') || (t.id >= 10014) ? 1 : 0;
  return [t.id, t.name, toPinyinInitials(t.name), isMaster, t.desc || '', src];
});
writeTsv('titles.tsv', ['id', 'name', 'pinyin', 'isMaster', 'desc', 'sources'], tiRows);

// ── 10. 208 闲逛事件时间窗（wander_deadlines.tsv）─────────────────────────────
const wJson = readJson('wander-events.json');
const wRows = wJson.items.map(w => {
  const tags = (w.tags || []).join(',');
  // 提取关键前置标记（形如 前置事件xxxx已完成 / 收集xxxx）
  const reqFlags = [];
  for (const c of (w.conditions || [])) {
    const m = String(c).match(/(?:前置事件|已完成|收集)([A-Za-z0-9_]{5,})/);
    if (m) reqFlags.push(m[1]);
  }
  return [
    w.id, w.location, w.title, toPinyinInitials(w.title),
    w.roundStart || 1, w.roundEnd || 180, w.isPermanent ? 1 : 0,
    w.window || '', tags, w.primaryNpc || '', w.summary || '',
    (w.conditions || []).slice(0, 4).join('；'), reqFlags.join(',')
  ];
});
writeTsv('wander_deadlines.tsv',
  ['id', 'location', 'title', 'pinyin', 'roundStart', 'roundEnd', 'isPerm', 'window', 'tags', 'primaryNpc', 'summary', 'conditions', 'reqFlags'],
  wRows);

// ── 11. 商店 10 期轮换 + 精选大地图黑市（stores.tsv）──────────────────────────
const stJson = readJson('stores.json');
const stRows = [];
function pickStoreIcon(items) {
  if (!Array.isArray(items) || items.length === 0) return 'i00420';
  let best = items[0];
  for (const it of items) {
    if ((it.buyPrice || 0) > (best.buyPrice || 0)) best = it;
  }
  return (best.itemId && earlyItemIconById.get(best.itemId)) || earlyItemIconByName.get(best.name) || 'i00420';
}
for (const s of (stJson.developStores || [])) {
  const topItems = (s.items || []).map(it => `${it.name}(${it.buyPrice}钱${it.limit && it.limit < 99 ? ',限' + it.limit : ''})`).join('、');
  stRows.push([s.id, 'develop', s.label || ('养成商店' + s.id), (s.rounds || []).join(','), s.dateRange || '', topItems, pickStoreIcon(s.items)]);
}
for (const s of (stJson.worldStores || [])) {
  if (!s.items || s.items.length === 0) continue;
  const topItems = s.items.slice(0, 14).map(it => `${it.name}(${it.buyPrice}钱)`).join('、');
  stRows.push([s.id, 'world', `${s.mapName || ''}·${s.npcName || s.label || ('商店' + s.id)}`, '', s.mapName || '', topItems, pickStoreIcon(s.items)]);
}
writeTsv('stores.tsv', ['storeId', 'kind', 'name', 'rounds', 'dateRange', 'itemsSummary', 'icon'], stRows);

// ── 12. 46 NPC 高好感礼物速查（gifts_top.tsv）──────────────────────────────────
const NPC_QHEAD = {
  100059: '100059_01', 100058: '100058_01', 100056: '100056_01', 100035: '100035_01',
  100060: '100060_02', 100057: '100057_01', 100061: '100061_02', 100055: '100055_01',
  100054: '100054_02', 100021: '100021_02', 100011: '100011_01', 100033: '100033_01',
  990031: '990031_03', 100029: '100029_01',
  100091: '100091_01', 100092: '100092_01', 100094: '100094_01', 100098: '100098_01',
  100297: '100275_01', 100299: '100299_01', 100072: '100072_01', 100085: '100085_01',
  100078: '100078_01', 100036: '100036_01', 100043: '100043_02', 100089: '100089_01',
  100081: '100081_01', 100096: '100096_02', 100066: '100066_01',
  100015: '100015_01', 100016: '100016_01', 100017: '100017_01', 100019: '100019_01',
  100026: '100026_01', 100027: '100027_01', 100028: '100028_01', 100030: '100030_01',
  100031: '100031_01'
};
const HEROINES = new Set([100059,100058,100056,100035,100060,100057,100061,100055,100054,100021,100011,100033,990031,100029]);
const MENGCHANG = new Set([100091,100092,100094,100098,100297,100299,100072,100085,100078,100036,100043,100089,100081,100096,100066]);

const npcRowsRaw = readRawTsv('textfile-NpcData.txt');
const npcNameById = new Map();
const trackedNpcIds = [];
for (const r of npcRowsRaw) {
  const id = parseInt(r[0], 10);
  if (!id) continue;
  const name = clean(r[5]);
  if (name) npcNameById.set(id, name);
  if (r[4] === '1') trackedNpcIds.push(id);
}
// 补充夜叉（100011）即使 iFriendly=0 也方便展示
if (!trackedNpcIds.includes(100011)) trackedNpcIds.push(100011);

const itemRowsRaw = readRawTsv('textfile-ItemData.txt');
const giftLikes = new Map(); // npcId -> [{name, val}]
for (const r of itemRowsRaw) {
  const itemName = clean(r[1]);
  const sLike = clean(r[28]);
  if (!itemName || !sLike || sLike === '0') continue;
  const seenNpc = new Set(); // 首匹配规则
  const matches = sLike.matchAll(/\((-?\d+),(-?\d+)\)/g);
  for (const m of matches) {
    const nid = parseInt(m[1], 10);
    const val = parseInt(m[2], 10);
    if (seenNpc.has(nid)) continue;
    seenNpc.add(nid);
    if (!giftLikes.has(nid)) giftLikes.set(nid, []);
    giftLikes.get(nid).push({ name: itemName, val });
  }
}

const giftRows = [];
for (const nid of trackedNpcIds) {
  const name = npcNameById.get(nid) || String(nid);
  const arr = giftLikes.get(nid) || [];
  const pos = arr.filter(x => x.val > 0).sort((a, b) => b.val - a.val);
  const neg = arr.filter(x => x.val < 0).sort((a, b) => a.val - b.val);
  const defaultGiftNote = nid === 100011 ? '游戏内无好感栏，靠专属闲逛与天王/龙王线事件推进' : '暂无专属高好感礼（写信+10）';
  const topStr = pos.slice(0, 8).map(x => `${x.name}(+${x.val})`).join('、') || defaultGiftNote;
  const badStr = neg.slice(0, 4).map(x => `${x.name}(${x.val})`).join('、') || '无特殊雷区';
  const grp = HEROINES.has(nid) ? '红颜' : (MENGCHANG.has(nid) ? '孟尝好友' : '江湖侠友');
  const sigGift = pos.find(x => x.name !== '鸳鸯五珍烩' && earlyItemIconByName.has(x.name)) || pos[0];
  const topIcon = sigGift ? (earlyItemIconByName.get(sigGift.name) || '') : '';
  giftRows.push([nid, name, toPinyinInitials(name), grp, NPC_QHEAD[nid] || `${nid}_01`, topStr, badStr, topIcon]);
}
writeTsv('gifts_top.tsv', ['npcId', 'npcName', 'pinyin', 'group', 'qhead', 'topGifts', 'avoidGifts', 'topGiftIcon'], giftRows);

// ── 13. 终局大地图可入队同伴与 5 只动物伙伴（companions.tsv）─────────────────
// 仅保留终局大地图中可正式加入队伍、且在「状态栏 → 队伍」显示并可出战的 36 名同伴（5 只动物 + 31 名江湖同伴）；
// 剔除 10001401(主角)、10006603(黑风寨临时史义)、10029902(青城派过场旧燕宇)。
const wqJson = readJson('world-quests.json');
const EXCLUDE_TEMP_COMPANIONS = new Set([10001401, 10006603, 10029902]);
const COMPANION_META = {
  // 隐藏动物伙伴 (5, order 0)
  91000402: { isAnimal: 1, cat: '隐藏动物伙伴', order: 0, guide: '铸剑山庄右上角，携带巨兔肉×1与饲养员及鳄鱼对话入队（5000血超级肉盾）' },
  91000701: { isAnimal: 1, cat: '隐藏动物伙伴', order: 0, guide: '大地图打狼任务时队伍中带纪玟对话收服（3600血）' },
  91000601: { isAnimal: 1, cat: '隐藏动物伙伴', order: 0, guide: '大地图打狼任务时队伍中带纪玟对话收服（2500血）' },
  36003201: { isAnimal: 1, cat: '隐藏动物伙伴', order: 0, guide: '忘忧谷曾以醉生梦死触发阿猴挽仙桃后，大地图回忘忧悬崖反复对话入队' },
  91001202: { isAnimal: 1, cat: '隐藏动物伙伴', order: 0, guide: '杜康村曾习得杜康鸡神功后，大地图回杜康村与母鸡/鸡师傅对话入队' },

  // 红颜同伴 (12, order 1)
  10002104: { isAnimal: 0, cat: '红颜同伴', order: 1, guide: '盟主/天王线 · 好感100于逍遥谷谷口对话入队' },
  10003503: { isAnimal: 0, cat: '红颜同伴', order: 1, guide: '盟主/天王线 · 好感100于忘忧谷神医居对话入队（主力群奶）' },
  10005403: { isAnimal: 0, cat: '红颜同伴', order: 1, guide: '盟主/天王线 · 好感100于剑庐西侧对话入队' },
  10005502: { isAnimal: 0, cat: '红颜同伴', order: 1, guide: '盟主/天王线 · 好感≥10于忘忧谷仙音居对话入队' },
  10005603: { isAnimal: 0, cat: '红颜同伴', order: 1, guide: '盟主/天王(好感100)或龙王线(好感≥10) · 成都兽皮店外对话入队' },
  10005703: { isAnimal: 0, cat: '红颜同伴', order: 1, guide: '盟主(好感100)/天王线 · 杭州霹雳堂大厅对话入队' },
  10005803: { isAnimal: 0, cat: '红颜同伴', order: 1, guide: '盟主(好感100)/天王线 · 毒龙教大厅对话入队' },
  10005902: { isAnimal: 0, cat: '红颜同伴', order: 1, guide: '盟主/天王线 · 好感100于逍遥谷入口西侧对话入队' },
  10006003: { isAnimal: 0, cat: '红颜同伴', order: 1, guide: '盟主/天王线 · 好感100于洛阳野拳门对话入队' },
  10006103: { isAnimal: 0, cat: '红颜同伴', order: 1, guide: '正/邪线皆可 · 好感≥10于忘忧谷竹林道对话入队' },
  10002903: { isAnimal: 0, cat: '红颜同伴', order: 1, guide: '天王线专属 · 完成西域与蜀锦情订支线(M99000166)后于忘忧谷对话入队' },
  10003303: { isAnimal: 0, cat: '红颜同伴', order: 1, guide: '天王线专属 · 好感100于北丑居/忘忧谷对话入队' },

  // 正派侠友 (13, order 2)
  10009204: { isAnimal: 0, cat: '正派侠友', order: 2, guide: '盟主/天王线 · 好感100于杜康村河边码头对话入队' },
  10009103: { isAnimal: 0, cat: '正派侠友', order: 2, guide: '盟主/天王线 · 好感100于杜康村/大地图对话入队' },
  10009403: { isAnimal: 0, cat: '正派侠友', order: 2, guide: '盟主(好感100)或龙王线威逼 · 铸剑山庄对话入队' },
  10003604: { isAnimal: 0, cat: '正派侠友', order: 2, guide: '盟主(好感100)/天王线 · 武当/天山冰湖对话入队' },
  10004304: { isAnimal: 0, cat: '正派侠友', order: 2, guide: '盟主(好感100)/天王线 · 少林寺大殿对话入队' },
  10009803: { isAnimal: 0, cat: '正派侠友', order: 2, guide: '盟主(好感100)/天王线 · 杭州/北丑居对话入队' },
  10029703: { isAnimal: 0, cat: '正派侠友', order: 2, guide: '盟主(好感100)/天王线 · 杭州/金风镖局对话入队' },
  10029903: { isAnimal: 0, cat: '正派侠友', order: 2, guide: '盟主(好感100)/天王线 · 青城派对话入队' },
  10007203: { isAnimal: 0, cat: '正派侠友', order: 2, guide: '盟主(好感100)或龙王线威逼 · 洛阳天剑门对话入队' },
  10008503: { isAnimal: 0, cat: '正派侠友', order: 2, guide: '盟主(好感100)或龙王线威逼 · 成都绝刀门对话入队' },
  10007803: { isAnimal: 0, cat: '正派侠友', order: 2, guide: '盟主(好感100)或龙王线威逼 · 洛阳长虹镖局对话入队' },
  10008202: { isAnimal: 0, cat: '正派侠友', order: 2, guide: '盟主/天王线 · 好感100于成都唐门大院对话入队' },
  10041903: { isAnimal: 0, cat: '正派侠友', order: 2, guide: '盟主/天王线 · 好感100于忘忧谷花圃对话入队' },

  // 邪派/龙王同伴 (6, order 3)
  10009603: { isAnimal: 0, cat: '邪派/龙王同伴', order: 3, guide: '三线皆可 · 盟主(好感100)/天王/龙王线于成都百草门对话入队' },
  10008103: { isAnimal: 0, cat: '邪派/龙王同伴', order: 3, guide: '龙王线专属 · 收服成都唐门后命令入队' },
  10008903: { isAnimal: 0, cat: '邪派/龙王同伴', order: 3, guide: '龙王线专属 · 收服八卦门/江府后命令入队' },
  10004802: { isAnimal: 0, cat: '邪派/龙王同伴', order: 3, guide: '龙王线专属 · 洛阳地下格斗场对话入队' },
  10010903: { isAnimal: 0, cat: '邪派/龙王同伴', order: 3, guide: '龙王线专属 · 天龙教入队' },
  10011003: { isAnimal: 0, cat: '邪派/龙王同伴', order: 3, guide: '龙王线专属 · 天龙教入队' }
};
const compSeen = new Set();
const compEntries = [];
for (const c of (wqJson.companions || [])) {
  const cid = c.charId || c.npcId || c.id;
  if (!cid || EXCLUDE_TEMP_COMPANIONS.has(cid) || compSeen.has(cid)) continue;
  const meta = COMPANION_META[cid];
  if (!meta) continue;
  compSeen.add(cid);
  const name = c.name || npcNameById.get(Math.floor(cid / 100)) || ('同伴#' + cid);
  const statInfo = (c.hp || c.mp) ? `[${c.rank || '侠'}级 · 血${c.hp || 0}/蓝${c.mp || 0}] ` : '';
  const guide = statInfo + meta.guide;
  const baseNpc = Math.floor(cid / 100);
  const compPort = earlyNpcPortById.get(baseNpc) || earlyNpcPortById.get(cid) || earlyNpcPortByName.get(name) || '';
  compEntries.push({
    order: meta.order,
    cid,
    row: [cid, name, toPinyinInitials(name), meta.isAnimal, meta.cat, guide, compPort]
  });
}
compEntries.sort((a, b) => (a.order - b.order) || (a.cid - b.cid));
const compRows = compEntries.map(x => x.row);
writeTsv('companions.tsv', ['charId', 'name', 'pinyin', 'isAnimal', 'category', 'guide', 'portrait'], compRows);

// ── 14. 全 164 成就与 32 江湖历练（achievements.tsv）──────────────────────────
const achiRaw = readRawTsv('textfile-AchievementData.txt');
const ACHI_TYPE_CN = { 0: '武林通鉴', 1: '侠客风云', 2: '江湖历练' };
const achiRows = achiRaw.map(r => {
  const t = parseInt(r[0], 10);
  const id = parseInt(r[1], 10);
  const name = clean(r[2]);
  const exp = cleanRich(r[3]);
  const img = clean(r[4]);
  const cnt = parseInt(r[8], 10) || 1;
  return [id, t, ACHI_TYPE_CN[t] || '成就', name, toPinyinInitials(name), exp, cnt, img && img !== '0' ? img : ''];
});
writeTsv('achievements.tsv', ['id', 'iType', 'typeName', 'name', 'pinyin', 'explain', 'count', 'image'], achiRows);

// ── 14.5 第一部分「武林通鉴」原典数据：武功排名 + 神兵谱 + 门派志 + 人物录 ────
// 严格取材自游戏原版徐子易台词（MapTalk N10023702/N10023703/130000030~35/10521001/210082~85）
// 与原版数据表（KofuRankData / NpcData / ItemData / String_table），全员统一采用游戏写实立绘（BigHead/MapHead）。

function clipText(str, maxLen) {
  const s = clean(str);
  if (!s || s.length <= maxLen) return s;
  // 优先在句号/分号/逗号处截断，避免断在半词
  const sub = s.slice(0, maxLen);
  const p = Math.max(sub.lastIndexOf('。'), sub.lastIndexOf('！'), sub.lastIndexOf('；'));
  if (p >= Math.floor(maxLen * 0.55)) return sub.slice(0, p + 1);
  return sub.slice(0, maxLen - 1) + '…';
}

// 读取原版 String_table 门派名称（130001..130030 -> sectId 0..29）
const SECT_NAME_BY_ID = new Map();
for (const r of readRawTsv('textfile-String_table.txt')) {
  const sid = parseInt(r[0], 10);
  if (sid >= 130001 && sid <= 130030) SECT_NAME_BY_ID.set(sid - 130001, clean(r[2]));
}

// 统一索引全部原版 NpcData（优先带写实 BigHead/MapHead 且有生平的条目）
const npcRichByName = new Map();
const npcRichById = new Map();
for (const r of npcRowsRaw) {
  const id = parseInt(r[0], 10);
  const bigHead = clean(r[2]);
  const mapHead = clean(r[3]);
  const name = clean(r[5]);
  const intro = clean(r[6]);
  const sectId = parseInt(r[10], 10);
  const title = clean(r[11]);
  if (!name || isNaN(id)) continue;
  const portrait = (bigHead && bigHead !== '0') ? bigHead : ((mapHead && mapHead !== '0') ? mapHead : '');
  const sectName = SECT_NAME_BY_ID.get(sectId) || '';
  const rec = {
    npcId: id, name, portrait, mapHead: (mapHead && mapHead !== '0') ? mapHead : '',
    sectId: isNaN(sectId) ? 0 : sectId, sectName,
    title: (title && title !== '0') ? title : '',
    intro: (intro && intro !== '0') ? intro : ''
  };
  npcRichById.set(id, rec);
  const prev = npcRichByName.get(name);
  const scoreRec = (x) => (x.portrait ? 4 : 0) + (x.intro.length > 8 ? 2 : 0) + (x.npcId < 200000 ? 1 : 0);
  if (!prev || scoreRec(rec) > scoreRec(prev)) {
    npcRichByName.set(name, rec);
  }
}

const KOFU_ALIAS = { '无因': '无因方丈', '陈崇英': '陈公公' };
const kofuRaw = readRawTsv('textfile-KofuRankData.txt');
const rankByName = new Map();
const kofuRows = kofuRaw.map(r => {
  const rank = parseInt(r[0], 10);
  const score = parseInt(r[1], 10);
  const name = clean(r[2]);
  rankByName.set(name, { rank, score });
  const meta = npcRichByName.get(name) || npcRichByName.get(KOFU_ALIAS[name] || '') ||
    { npcId: 0, portrait: '', sectName: '', title: '', intro: '' };
  if (KOFU_ALIAS[name]) rankByName.set(KOFU_ALIAS[name], { rank, score });
  // 门派/称号徽章避免与人物名重复
  let badge = meta.sectName && meta.sectName !== '游侠' ? meta.sectName : meta.title;
  if (badge === name) badge = meta.sectName && meta.sectName !== name ? meta.sectName : '';
  return [rank, score, name, toPinyinInitials(name), meta.npcId, meta.portrait, badge, clipText(meta.intro, 68)];
});
writeTsv('kofu_rank.tsv', ['rank', 'score', 'name', 'pinyin', 'npcId', 'qhead', 'sect', 'intro'], kofuRows);

// 繁体→简体映射已在文件顶部定义（toSimplified / cleanRich）

// ── 14.6 「神兵利器谱」（tongjian_weapons.tsv，徐子易兵器篇典故 + 全部 209 装备 + 原生道具图标 + 主角可用标注）──
const rawItemMeta = new Map();
for (const r of readRawTsv('textfile-ItemData.txt')) {
  const id = parseInt(r[0], 10);
  if (!isNaN(id)) rawItemMeta.set(id, { icon: clean(r[4]), desc: cleanRich(r[5]) });
}
const eqById = new Map();
for (const e of eqJson.items) eqById.set(e.id, e);

function formatEqStatsCompact(e) {
  if (!e || !e.stats) return '';
  const st = e.stats;
  const parts = [];
  if (st.atk) parts.push(`攻+${st.atk}`);
  if (st.def) parts.push(`防+${st.def}`);
  if (st.crit) parts.push(`暴+${st.crit}%`);
  if (st.dodge) parts.push(`闪+${st.dodge}%`);
  if (st.counter) parts.push(`反+${st.counter}%`);
  if (st.antiCrit) parts.push(`防暴+${st.antiCrit}%`);
  if (st.antiCounter) parts.push(`防反+${st.antiCounter}%`);
  for (const bp of (st.baseProps || [])) parts.push(`${toSimplified(bp.prop || bp.name || '')}${bp.value >= 0 ? '+' : ''}${bp.value}`);
  for (const cd of (st.conditions || [])) parts.push(`[${toSimplified(cd.name)}]`);
  return parts.join(' · ');
}

const XU_WEAPONS_LEGEND = [
  // [id, name, iconOverride, slot, category, tier, playerUsable, owner, statText, xuComment, sourcesOverride, linkUri]
  [0, '天下第一兵器之谜', 'i00344', 'legend', '传奇', '徐氏点名', 0, '悬念未破 · 非铸剑所出', '武林悬案 · 榜首秘闻',
    '徐子易洛阳茶馆亲述：「榜上有名的兵器大多是铸剑山庄的手笔……然而这天下第一兵器，却并非出自铸剑山庄之手。江湖上的许多事，若是这么早便说破了，又有什么值得去追寻的呢？」',
    '徐子易《武林通鉴·兵器篇》悬念典故（江湖多推演为玄铁神兵或上古太虚遗剑）', ''],
  [600025, '幽冥剑', 'i00673', 'weapon', '剑', '徐氏点名', 1, '任浩然（铸剑庄主）', '',
    '徐子易《兵器篇》亲口点名名剑！铸剑山庄庄主任浩然随身佩剑，削铁如泥、隐带幽寒煞气，乃铸剑山庄世代镇庄手笔。',
    '', 'codex://tongjian/sects/铸剑山庄'],
  [0, '白华剑', 'i00342', 'legend', '剑', '徐氏点名', 0, '何未峰（天山掌门）', 'NPC 专属名剑 · 铸剑名作',
    '徐子易《兵器篇》亲口点名名剑！出自铸剑山庄之手，为天山派掌门何未峰佩剑，清冷如雪岭霜华，削铁如泥。',
    '天山派掌门何未峰专属佩剑（主角不可装备，记于徐子易《兵器篇》）', 'codex://tongjian/sects/天山派'],
  [0, '松竹剑', 'i00343', 'legend', '剑', '徐氏点名', 0, '青霞子（青城掌门）', 'NPC 专属名剑 · 铸剑名作',
    '徐子易《兵器篇》亲口点名名剑！出自铸剑山庄之手，为青城派青霞子长老佩剑，劲节如松竹，清越无双。',
    '青城派长老青霞子专属佩剑（主角不可装备，记于徐子易《兵器篇》）', 'codex://tongjian/sects/青城派'],
  [0, '佛剑 · 魔刀', 'i00363', 'legend', '双绝', '徐氏点名', 0, '乐山大佛异人双绝', '阴阳磁石所铸 · 乐山秘宝',
    '徐子易杭州茶楼亲述江湖热闻：四十年前铸剑山庄前庄主以阴阳磁石所铸。佛剑「封喉未见血，已登极乐天」；魔刀「手一持刀便成魔，半时辰了结贼山百三十二命」，后于乐山大佛重现江湖。',
    '养成/成都乐山大佛剧情典故（与二师兄荆棘乐山夺宝主线密切相关）', 'codex://guide/scene/chengdu'],
  [680010, '武林通鉴', 'i00532', 'accessory', '饰品', '徐氏点名', 1, '徐子易亲著赠品', '武学常识 +100',
    '徐子易毕生心血所著奇书，含人物、武学、美人、兵器、风云五大章节，尽录当今武林值得记载之人与事。杭州茶楼听书切磋连胜后由徐子易亲赠！',
    '', 'codex://guide/scene/hangzhou'],
  [600024, '傲天神剑', 'i00344', 'weapon', '剑', '绝世神兵', 1, '铸剑山庄巅峰图纸', '',
    '当世剑谱攻击第一神兵！少年英雄会魁首可得图纸，以蓝晶矿、绝龙骨、钛金属倾力锻造，自带睥睨天下灵光，堪称人世神匠极境。',
    '', 'codex://collect/eq/600024'],
  [600121, '太皇', 'i00365', 'weapon', '刀', '绝世神兵', 1, '刀道至尊名器', '',
    '当世刀谱攻击之冠！刀身厚重霸道，锋芒所指无坚不摧，反手破敌自带太古之皇霸体护身，乃刀客梦寐以求的终极神兵。',
    '', 'codex://collect/eq/600121'],
  [600032, '玄铁剑', 'i00700', 'weapon', '剑', '玄铁奇兵', 1, '天外玄铁重铸（需内力7000）', '',
    '重剑无锋，大巧不工！以稀有天外玄铁石经铸剑高炉锻打而成（需内力 7000），挥动间自带天火之威与晕眩震慑（另有玄铁刀/棍/双剑/笔/手套全系）。',
    '', 'codex://collect/eq/600032'],
  [600023, '太虚剑', 'i00343', 'weapon', '剑', '绝世神兵', 1, '上古道家神剑', '',
    '剑出太虚、以静制动，反击率冠绝全剑谱！配合反击流心法招招后发先至，实为深藏玄机的道门古剑。',
    '', 'codex://collect/eq/600023'],
  [600118, '噬日刀', 'i00362', 'weapon', '刀', '绝世神兵', 1, '魔道饮血名刀', '',
    '挥斩如烈焰吞日，出刀自带噬气吸纳内力之效，久战不竭，乃刀法连斩流的绝配神兵。',
    '', 'codex://collect/eq/600118'],
  [600022, '龙渊剑', 'i00342', 'weapon', '剑', '上古名兵', 1, '欧冶子遗风', '',
    '上古名剑遗韵，登高而望如临深渊，俯视巨龙盘卧；前期挖矿绝品宝藏即有奇缘得见真容。',
    '', 'codex://collect/eq/600022'],
  [660011, '五色甲', 'i00397', 'armor', '护甲', '绝世宝甲', 1, '江湖第一宝甲', '',
    '奇珍异材织就的五彩宝甲，轻柔贴身而水火不侵，兼顾顶级防御与暴击加成，与「黑天」并称江湖双绝宝甲。',
    '', 'codex://collect/eq/660011'],
  [660012, '黑天', 'i00398', 'armor', '护甲', '绝世宝甲', 1, '江湖双绝宝甲', '',
    '漆黑如夜的玄奇战甲，防御高达两百八十点并增反击，与五色甲齐名，皆可于前期挖矿绝品木箱中偶得。',
    '', 'codex://collect/eq/660012']
];

const seenWeaponIds = new Set(XU_WEAPONS_LEGEND.filter(x => x[0] > 0).map(x => x[0]));
const weaponRows = XU_WEAPONS_LEGEND.map(w => {
  const eq = w[0] > 0 ? eqById.get(w[0]) : null;
  const meta = w[0] > 0 ? rawItemMeta.get(w[0]) : null;
  const icon = (meta && meta.icon) || w[2] || '';
  const liveStats = eq ? formatEqStatsCompact(eq) : '';
  const statText = w[8] || liveStats || '特殊功能装备';
  let src = w[10] || '';
  if (!src && eq) {
    src = formatSources(eq.sources, 3);
    if (eq.craftRecipes && eq.craftRecipes.length > 0) {
      const mats = (eq.craftRecipes[0].materials || []).map(m => `${m.name}×${m.count || m.amount || 1}`).join('+');
      if (mats) src = `打铁(${mats}) | ${src}`;
    }
  }
  return [w[0], w[1], toPinyinInitials(w[1]), icon, w[3], w[4], w[5], w[6], w[7], statText, cleanRich(w[9]), cleanRich(src), w[11]];
});

// 收录游戏全部其余 200+ 件主角可用兵器/防具/饰品（按攻击/防御排序，一举覆盖原装备图鉴消除重复）
const restEq = eqJson.items
  .filter(e => !seenWeaponIds.has(e.id))
  .sort((a, b) => {
    const slotOrder = { weapon: 0, armor: 1, accessory: 2 };
    const sa = ((a.stats && a.stats.atk) || 0) * 2 + ((a.stats && a.stats.def) || 0) + ((a.stats && a.stats.conditions && a.stats.conditions.length) ? 60 : 0);
    const sb = ((b.stats && b.stats.atk) || 0) * 2 + ((b.stats && b.stats.def) || 0) + ((b.stats && b.stats.conditions && b.stats.conditions.length) ? 60 : 0);
    if (sb !== sa) return sb - sa;
    return (slotOrder[a.slot] || 9) - (slotOrder[b.slot] || 9);
  });

for (const e of restEq) {
  const st = e.stats || {};
  const meta = rawItemMeta.get(e.id) || { icon: '', desc: '' };
  const parts = [];
  if (st.atk) parts.push(`攻+${st.atk}`);
  if (st.def) parts.push(`防+${st.def}`);
  if (st.crit) parts.push(`暴+${st.crit}%`);
  if (st.dodge) parts.push(`闪+${st.dodge}%`);
  if (st.counter) parts.push(`反+${st.counter}%`);
  if (st.antiCrit) parts.push(`防暴+${st.antiCrit}%`);
  if (st.antiCounter) parts.push(`防反+${st.antiCounter}%`);
  for (const bp of (st.baseProps || [])) parts.push(`${bp.prop || bp.name || ''}${bp.value >= 0 ? '+' : ''}${bp.value}`);
  for (const cd of (st.conditions || [])) parts.push(`[${toSimplified(cd.name)}]`);

  const cat = e.slot === 'weapon' ? (e.weaponCategory || '兵器') : (e.slot === 'armor' ? '护甲' : '饰品');
  const isHigh = (st.atk || 0) >= 85 || (st.def || 0) >= 200 || (st.conditions && st.conditions.length > 0);
  const tier = isHigh ? '名家神兵' : (((st.atk || 0) >= 45 || (st.def || 0) >= 120) ? '江湖名器' : '常规装备');
  let src = formatSources(e.sources, 3);
  if (e.craftRecipes && e.craftRecipes.length > 0) {
    const mats = (e.craftRecipes[0].materials || []).map(m => `${m.name}×${m.count || m.amount || 1}`).join('+');
    if (mats) src = `打铁(${mats}) | ${src}`;
  }
  const owner = (e.craftRecipes && e.craftRecipes.length > 0) ? '打铁锻造' : (e.buyPrice > 0 ? `${e.buyPrice}钱购得` : '宝箱/剧情/奇遇');
  weaponRows.push([
    e.id, toSimplified(e.name), toPinyinInitials(e.name), meta.icon || '', e.slot, cat, tier, 1,
    cleanRich(owner), cleanRich(parts.join(' · ') || '特殊功能装备'),
    clipText(cleanRich(meta.desc || src), 76), cleanRich(src), 'codex://collect/eq/' + e.id
  ]);
}
writeTsv('tongjian_weapons.tsv',
  ['itemId', 'name', 'pinyin', 'icon', 'slot', 'category', 'tier', 'playerUsable', 'owner', 'stats', 'comment', 'sources', 'linkUri'],
  weaponRows);

// ── 14.62 解析原版 AbilityBookData.txt（人物状态页：373 卷技艺书 + 228 卷武艺书）──
function cleanBookTip(rawStr, keepNewline) {
  if (!rawStr) return '';
  let s = String(rawStr)
    .replace(/\[[0-9A-Fa-f]{6}\]/g, '')
    .replace(/\[-\]/g, '')
    .replace(/︻/g, '【')
    .replace(/︼/g, '】')
    .replace(/\t/g, ' ')
    .replace(/\r/g, '');
  if (keepNewline) {
    s = s.replace(/\s*<br>\s*/gi, '\\n');
  } else {
    s = s.replace(/\s*<br>\s*/gi, '；');
  }
  return toSimplified(s.replace(/\s+/g, ' ').trim());
}

const ABILITY_CAT_META = {
  1:  { name: '挖矿', group: '营生百工', order: 1 },
  2:  { name: '打猎', group: '营生百工', order: 2 },
  3:  { name: '钓鱼', group: '营生百工', order: 3 },
  4:  { name: '采药', group: '营生百工', order: 4 },
  5:  { name: '炼丹', group: '营生百工', order: 5 },
  6:  { name: '打铁', group: '营生百工', order: 6 },
  7:  { name: '鉴定', group: '营生百工', order: 7 },
  8:  { name: '厨艺', group: '营生百工', order: 8 },
  28: { name: '策略', group: '营生百工', order: 9 },
  9:  { name: '乐理', group: '雅艺风流', order: 10 },
  10: { name: '棋艺', group: '雅艺风流', order: 11 },
  11: { name: '毒术', group: '雅艺风流', order: 12 },
  12: { name: '医术', group: '雅艺风流', order: 13 },
  13: { name: '绘画', group: '雅艺风流', order: 14 },
  14: { name: '书法', group: '雅艺风流', order: 15 },
  15: { name: '酒艺', group: '雅艺风流', order: 16 },
  16: { name: '花卉', group: '雅艺风流', order: 17 },
  17: { name: '茶道', group: '雅艺风流', order: 18 }
};

// 反查原版 ItemData 名称 → itemId，用于技艺书展示背包实时持有数量
const itemIdByCleanName = new Map();
for (const r of readRawTsv('textfile-ItemData.txt')) {
  const id = parseInt(r[0], 10);
  const nm = toSimplified(clean(r[1]));
  if (!isNaN(id) && nm && !itemIdByCleanName.has(nm)) itemIdByCleanName.set(nm, id);
}
// 反查打铁图纸 / 兵器名 → 神兵装备 ID，用于技艺书直跳神兵利器谱
const equipIdByRecipeId = new Map();
const equipIdByName = new Map();
for (const e of eqJson.items) {
  equipIdByName.set(toSimplified(clean(e.name)), e.id);
  for (const cr of (e.craftRecipes || [])) {
    if (cr.abilityId) equipIdByRecipeId.set(cr.abilityId, e.id);
  }
}
const tacticIconMap = new Map(tacRows.map(r => [r[0], r[16]]));

const abilityBookRaw = readRawTsv('textfile-AbilityBookData.txt');
const martialBookIntroByLink = new Map(); // linkId(int) -> { bookId, intro }
const moveBookLoreByKey = new Map();      // `${linkId}|${moveName}` -> { bookId, lore }
const abilityBookRows = [];

for (const r of abilityBookRaw) {
  const id = parseInt(r[0], 10);
  const catId = parseInt(r[1], 10);
  if (isNaN(id) || isNaN(catId)) continue;
  const name = toSimplified(clean(r[2]));
  const rawTip = r[3] || '';
  const rawImg = clean(r[4]);
  const link = clean(r[5]);

  if (id >= 20000 && id < 30000) {
    // Kind 2: 武艺书（内功总纲 + 套路总纲 + 逐式式解）
    const lkId = parseInt(link, 10);
    if (isNaN(lkId)) continue;
    const isMoveEntry = /<br>\s*范[围圍]：|<br>\s*範圍：|范围：/i.test(rawTip);
    if (lkId >= 60000 && lkId < 70000) {
      martialBookIntroByLink.set(lkId, { bookId: id, intro: cleanBookTip(rawTip, false) });
    } else if (!isMoveEntry) {
      if (!martialBookIntroByLink.has(lkId)) {
        martialBookIntroByLink.set(lkId, { bookId: id, intro: cleanBookTip(rawTip, false) });
      }
    } else {
      const pre = (rawTip.split(/<br>/i)[0] || '').trim();
      const lore = (/^范[围圍]：|^範圍：/.test(pre)) ? '' : cleanBookTip(pre, false);
      moveBookLoreByKey.set(`${lkId}|${name}`, { bookId: id, lore });
    }
  } else if (id >= 10000 && id < 20000) {
    // Kind 1: 技艺书（373 卷，18 大技艺门类）
    const cm = ABILITY_CAT_META[catId] || { name: '技艺', group: '营生百工', order: 99 };
    const lkParts = link.split(',');
    const propGroup = lkParts.length >= 2 ? (parseInt(lkParts[0], 10) || -1) : -1;
    const propIdx = lkParts.length >= 2 ? (parseInt(lkParts[1], 10) >= 0 ? parseInt(lkParts[1], 10) : -1) : -1;

    let iconSpec = '';
    if (catId === 28 && tacticIconMap.has(id)) {
      iconSpec = tacticIconMap.get(id);
    } else if (id === 12015) {
      iconSpec = 'book:i10151';
    } else if (id === 12016) {
      iconSpec = 'neigong:NeigongImage02';
    } else if (id === 10115) {
      iconSpec = 'book:i10010';
    } else if (rawImg && /^DevelopQ_001[012]$/i.test(rawImg)) {
      iconSpec = 'book:i10058';
    } else if (rawImg && rawImg !== '0') {
      iconSpec = 'book:' + rawImg;
    }

    let linkUri = '';
    if (catId === 28 && id >= 12001 && id <= 12014) {
      linkUri = 'codex://progress/tactic/' + id;
    } else if (catId === 6) {
      const eqId = equipIdByRecipeId.get(id) || equipIdByName.get(name.replace(/图$/, ''));
      if (eqId) linkUri = 'codex://tongjian/weapons/' + eqId;
    }

    const itemId = itemIdByCleanName.get(name) || itemIdByCleanName.get(name.replace(/图$/, '')) || 0;
    abilityBookRows.push({
      order: cm.order, id,
      row: [
        id, catId, cm.name, cm.group, name, toPinyinInitials(name),
        iconSpec, propGroup, propIdx, itemId, cleanBookTip(rawTip, true), linkUri
      ]
    });
  }
}

abilityBookRows.sort((a, b) => (a.order - b.order) || (a.id - b.id));
writeTsv('ability_books.tsv',
  ['id', 'catId', 'catName', 'group', 'name', 'pinyin', 'icon', 'propGroup', 'propIdx', 'itemId', 'desc', 'linkUri'],
  abilityBookRows.map(x => x.row));

// ── 14.65 战斗状态 Buff/Debuff 全量表（conditions.tsv）+ 武学绝艺录（tongjian_routines.tsv / tongjian_neigongs.tsv）──
const condRaw = readRawTsv('textfile-BattleCondition.txt');
const condById = new Map();
for (const r of condRaw) {
  const id = parseInt(r[0], 10);
  if (isNaN(id)) continue;
  const name = toSimplified(clean(r[1]));
  const desc = toSimplified(clean((r[2] || '').replace(/([。；，、：！？])\s*<br>/gi, '$1').replace(/<br>/gi, '')));
  const icon = clean(r[3]);
  const ctype = parseInt(r[4], 10);
  const minT = parseInt(r[6], 10) || 0;
  const maxT = parseInt(r[7], 10) || 0;
  condById.set(id, { id, name, desc, icon, ctype, minT, maxT });
}

const babRaw = readRawTsv('textfile-BattleAbility.txt');
const babById = new Map();
const condTriggerMap = new Map(); // condName -> Set(routine/source names)

function formatSkillRange(sel, skType, tgt, area, rng, aoe) {
  const pfx = skType === 1 ? '治疗/增益·' : '';
  if (sel === 0) return pfx + (aoe > 0 ? `自身周围${aoe}格` : '自身生效');
  if (area === 1) return pfx + `直线${rng}格`;
  if (area === 2) return pfx + `弧扫${rng}格`;
  if (area === 3) return pfx + `扇形${rng}格`;
  if (aoe > 0) return pfx + `溅射${aoe}格(距${rng})`;
  return pfx + `单体${rng}格`;
}

for (const r of babRaw) {
  const id = parseInt(r[0], 10);
  if (isNaN(id)) continue;
  const name = toSimplified(clean(r[1]));
  const sel = parseInt(r[2], 10) || 0;
  const skType = parseInt(r[3], 10) || 0;
  const tgt = parseInt(r[4], 10) || 0;
  const area = parseInt(r[5], 10) || 0;
  const rng = parseInt(r[6], 10) || 0;
  const aoe = parseInt(r[7], 10) || 0;
  const minD = parseInt(r[8], 10) || 0;
  const maxD = parseInt(r[9], 10) || 0;
  const ap = parseInt(r[10], 10) || 0;
  const cd = parseInt(r[11], 10) || 0;
  const condStr = clean(r[13]);
  const condIds = condStr && condStr !== '0' ? condStr.split(',').map(x => parseInt(x, 10)).filter(x => !isNaN(x) && x > 0) : [];
  const condNames = [];
  for (const cid of condIds) {
    const co = condById.get(cid);
    if (co && co.name && co.name !== '0' && !condNames.includes(co.name)) condNames.push(co.name);
  }
  babById.set(id, {
    id, name,
    dmg: `${minD}~${maxD}`,
    ap, cd,
    rangeText: formatSkillRange(sel, skType, tgt, area, rng, aoe),
    condNames,
    icon: clean(r[15])
  });
}

// 读取 BattleCharacterData 反查每个招式/内功的 NPC 使用者
const bcdRaw = readRawTsv('textfile-BattleCharacterData.txt');
const routineUsers = new Map();
const neigongUsers = new Map();
const bcdByName = new Map();
for (const r of bcdRaw) {
  const charId = parseInt(r[0], 10);
  const name = toSimplified(clean(r[1]));
  const rankTier = clean(r[2]);
  const ngId = parseInt(r[3], 10) || 0;
  const hp = parseInt(r[4], 10) || 0;
  const sp = parseInt(r[5], 10) || 0;
  const crit = parseInt(r[6], 10) || 0;
  const dodge = parseInt(r[7], 10) || 0;
  const counter = parseInt(r[8], 10) || 0;
  const move = parseInt(r[9], 10) || 2;
  const def = parseInt(r[10], 10) || 0;
  const rIds = clean(r[11]).split(',').map(x => parseInt(x, 10)).filter(x => !isNaN(x) && x > 0);
  if (!name) continue;
  if (ngId > 0) {
    if (!neigongUsers.has(ngId)) neigongUsers.set(ngId, new Set());
    if (neigongUsers.get(ngId).size < 4 && !/门人|弟子|帮众|喽啰|兵|杀手/.test(name)) neigongUsers.get(ngId).add(name);
  }
  for (const rid of rIds) {
    if (!routineUsers.has(rid)) routineUsers.set(rid, new Set());
    if (routineUsers.get(rid).size < 4 && !/门人|弟子|帮众|喽啰|兵|杀手/.test(name)) routineUsers.get(rid).add(name);
  }
  const rec = { charId, name, rankTier, ngId, hp, sp, crit, dodge, counter, move, def, rIds };
  const prev = bcdByName.get(name);
  // 同一人物有多个阶段战斗模板时，保留气血/综合实力最具代表性的核心战斗版本
  if (!prev || (rec.hp + rec.def * 10 + rec.rIds.length * 1000) > (prev.hp + prev.def * 10 + prev.rIds.length * 1000)) {
    bcdByName.set(name, rec);
  }
}

// 构造「武学绝艺录 · 招式篇」（tongjian_routines.tsv：60主角可学 + 全去重NPC专属绝技）
const WEAPON_TYPE_CN = { 1: '拳掌', 2: '指爪', 3: '腿法', 4: '剑法', 5: '刀法', 6: '棍法', 7: '短柄', 8: '暗器', 9: '琴功', 10: '鞭法', 14: '双武' };
const maJsonById = new Map(maJson.items.map(m => [m.id, m]));
const rtdRaw = readRawTsv('textfile-RoutineData.txt');
const rtdById = new Map();
const routineRows = [];
const seenNpcRoutineNames = new Set();

function packRoutineMoves(r, routineId) {
  const sids = [parseInt(r[4], 10), parseInt(r[5], 10), parseInt(r[7], 10)].filter(x => !isNaN(x) && x > 0);
  const parts = [];
  for (const sid of sids) {
    const sk = babById.get(sid);
    if (!sk || !sk.name) continue;
    const eff = sk.condNames.length > 0 ? sk.condNames.join('、') : '纯伤直击';
    const mb = moveBookLoreByKey.get(`${routineId}|${sk.name}`);
    const lore = mb ? mb.lore.replace(/[\^|]/g, ' ') : '';
    const mbId = mb ? mb.bookId : 0;
    parts.push(`${sk.name}^${sk.dmg}^${sk.ap}^${sk.cd}^${sk.rangeText}^${eff}^${sk.icon || ''}^${lore}^${mbId}`);
  }
  return parts.join('||');
}

for (const r of rtdRaw) {
  const id = parseInt(r[0], 10);
  if (isNaN(id) || id === 70000) continue;
  const name = toSimplified(clean(r[1]));
  if (!name) continue;
  const wType = WEAPON_TYPE_CN[parseInt(r[3], 10)] || '绝技';
  const icon = clean(r[10]);
  const moves = packRoutineMoves(r, id);
  rtdById.set(id, { id, name, wType, icon, moves, raw: r });

  // 反查状态触发关系
  const sids = [parseInt(r[4], 10), parseInt(r[5], 10), parseInt(r[7], 10)].filter(x => !isNaN(x) && x > 0);
  for (const sid of sids) {
    const sk = babById.get(sid);
    if (!sk) continue;
    for (const cn of sk.condNames) {
      if (!condTriggerMap.has(cn)) condTriggerMap.set(cn, new Set());
      if (condTriggerMap.get(cn).size < 6) condTriggerMap.get(cn).add(name);
    }
  }
}

// 先放 60 门主角可学武功（按 maJson 权威顺序）
const playerMaIds = new Set();
for (const m of maJson.items) {
  playerMaIds.add(m.id);
  const rd = rtdById.get(m.id);
  const icon = (rd && rd.icon) || '';
  const moves = (rd && rd.moves) || (m.moves || []).map(mv => `${mv.name}^-^-^-^-^${(mv.effects || []).join('、') || '见详情'}`).join('||');
  const scaling = m.specialAdd ? `${m.specialAdd.propName}+${m.specialAdd.percent}%` : '无隐藏加成';
  const mb = martialBookIntroByLink.get(m.id);
  routineRows.push([
    m.id, m.name, toPinyinInitials(m.name), icon, m.category || (rd && rd.wType) || '拳掌',
    1, scaling, moves, formatSources(m.sources, 3), MA_PROGRESS_LINK[m.id] || ('codex://collect/ma/' + m.id),
    mb ? mb.intro : '', mb ? mb.bookId : 0
  ]);
}
// 再放全部去重后的 NPC 专属武功套路（如 霸秦九龙破、大天自在掌、修罗无情刀、太极剑法 等）
const npcRoutineCandidates = [];
for (const rd of rtdById.values()) {
  if (playerMaIds.has(rd.id)) continue;
  if (/测试|空手|普通|小兵|喽啰|挥剑/.test(rd.name)) continue;
  const users = routineUsers.get(rd.id);
  const effectiveMoves = rd.moves || '未配置战斗技能^0~0^0^0^单体1格^原版数据表未实装具体招式^^0';
  const moveCnt = rd.moves ? rd.moves.split('||').length : 0;
  npcRoutineCandidates.push({
    rd: Object.assign({}, rd, { moves: effectiveMoves }),
    users: users ? Array.from(users) : [],
    score: (users ? users.size * 10 : 0) + moveCnt * 3
  });
}
npcRoutineCandidates.sort((a, b) => b.score - a.score);
for (const c of npcRoutineCandidates) {
  if (seenNpcRoutineNames.has(c.rd.name) || playerMaIds.has(c.rd.id)) continue;
  // 若同名武功主角已有，仅在 NPC 版本有明显代表人物时加「(NPC版)」区分，避免杂乱重复
  const playerHasSameName = maJson.items.some(m => m.name === c.rd.name);
  if (playerHasSameName) continue;
  seenNpcRoutineNames.add(c.rd.name);
  const src = c.users.length > 0 ? ('NPC 专属 · 使用者：' + c.users.join('、')) : 'NPC 专属武学';
  const mb = martialBookIntroByLink.get(c.rd.id);
  routineRows.push([
    c.rd.id, c.rd.name, toPinyinInitials(c.rd.name), c.rd.icon, c.rd.wType,
    0, 'NPC 专属武学', c.rd.moves, src, '',
    mb ? mb.intro : '', mb ? mb.bookId : 0
  ]);
}
writeTsv('tongjian_routines.tsv',
  ['id', 'name', 'pinyin', 'icon', 'weaponType', 'playerUsable', 'scaling', 'moves', 'sources', 'linkUri', 'bookIntro', 'bookId'],
  routineRows);

// 构造「武学绝艺录 · 内功篇」（tongjian_neigongs.tsv：14主角可学 + 全去重NPC专属功体）
const bngRaw = readRawTsv('textfile-BattleNeigong.txt');
const bngById = new Map();
for (const r of bngRaw) {
  const id = parseInt(r[0], 10);
  if (isNaN(id)) continue;
  const name = toSimplified(clean(r[1]));
  const desc = toSimplified(clean((r[2] || '').replace(/<br>/gi, '；')));
  const icon = clean(r[5]);
  bngById.set(id, { id, name, desc, icon, expTier: parseInt(r[3], 10) || 1 });
}

const ngRowsFull = [];
const playerNgIds = new Set();
const seenNgNames = new Set();
for (const n of ngJson.items) {
  playerNgIds.add(n.id);
  seenNgNames.add(n.name);
  const bn = bngById.get(n.id);
  const gainStr = formatPerTrainGain(n.perLevel);
  const eff = (bn && bn.desc) ? cleanRich(bn.desc) : cleanRich(n.desc || '');
  const mb = martialBookIntroByLink.get(n.id);
  ngRowsFull.push([
    n.id, toSimplified(n.name), toPinyinInitials(n.name), (bn && bn.icon) || '', 1,
    n.expTier || 1, gainStr, eff, cleanRich(formatSources(n.sources, 3)), NG_PROGRESS_LINK[n.id] || ('codex://collect/ng/' + n.id),
    mb ? cleanRich(mb.intro) : '', mb ? mb.bookId : 0
  ]);
}
for (const bn of bngById.values()) {
  if (playerNgIds.has(bn.id) || !bn.name || !bn.desc || bn.desc === '0') continue;
  if (seenNgNames.has(bn.name)) continue;
  seenNgNames.add(bn.name);
  const users = neigongUsers.get(bn.id);
  const src = (users && users.size > 0) ? ('NPC 专属功体 · 代表：' + Array.from(users).join('、')) : 'NPC 专属功体';
  const mb = martialBookIntroByLink.get(bn.id);
  ngRowsFull.push([
    bn.id, bn.name, toPinyinInitials(bn.name), bn.icon, 0,
    bn.expTier, 'NPC 专属功体', cleanRich(bn.desc), cleanRich(src), '',
    mb ? cleanRich(mb.intro) : '', mb ? mb.bookId : 0
  ]);
}
writeTsv('tongjian_neigongs.tsv',
  ['id', 'name', 'pinyin', 'icon', 'playerUsable', 'expTier', 'trainGain', 'effects', 'sources', 'linkUri', 'bookIntro', 'bookId'],
  ngRowsFull);

// 构造「状态效果（Buff/Debuff）情报」（conditions.tsv，第二部分攻略情报专用）
const COND_KIND_MAP = { 0: '增益', 1: '减益', 2: '特效', 3: '特效', 4: '功体', 5: '功体' };
const condSeenNames = new Set();
const condRows = [];
// 优先收录核心战斗机制状态（500000~500199 + 400001~400006 + 900xxx 强力特色状态）
const condSorted = Array.from(condById.values())
  .filter(c => c.name && c.name !== '0' && c.desc && c.desc !== '0' && c.desc.length >= 3)
  .sort((a, b) => {
    const prio = x => (x.id >= 500000 && x.id <= 500075) ? 0 : ((x.id >= 400001 && x.id <= 400010) ? 1 : (x.id >= 500076 && x.id < 600000 ? 2 : 3));
    const pa = prio(a), pb = prio(b);
    if (pa !== pb) return pa - pb;
    return a.id - b.id;
  });

for (const c of condSorted) {
  if (condSeenNames.has(c.name)) continue;
  if (/测试|未命名|空白/.test(c.name)) continue;
  condSeenNames.add(c.name);
  const kind = (c.id >= 400001 && c.id <= 400010) ? '站位' : (COND_KIND_MAP[c.ctype] || '特效');
  const turns = (c.maxT >= 99) ? '常驻/战局' : (c.maxT > 0 ? (c.minT === c.maxT ? `${c.maxT}回合` : `${c.minT}~${c.maxT}回合`) : '即时生效');
  const trig = condTriggerMap.get(c.name);
  const related = trig && trig.size > 0 ? Array.from(trig).slice(0, 5).join('、') : '';
  condRows.push([c.id, c.name, toPinyinInitials(c.name), c.icon || 'c00001', kind, turns, cleanRich(c.desc), related]);
}
writeTsv('conditions.tsv',
  ['id', 'name', 'pinyin', 'icon', 'kind', 'turns', 'desc', 'related'],
  condRows);

// ── 14.7 「天下门派志」（tongjian_sects.tsv，徐子易 N10023702 格局 + 原版 30 门派实录）──
const SECT_DEFS = [
  // [sectId, name, camp, region, leaderName, xuComment, linkUri]
  [4, '少林寺', '中原四大柱石', '河南嵩山', '无因方丈',
    '徐子易评述：中原四大中流砥柱之首，禅武双修，达摩祖师传法圣地。现任方丈无因乃少林三神僧之长，十年前曾联络正道群雄击败天龙教；寺内珍藏《易筋经》《洗髓经》等镇寺神功。',
    'codex://progress/ending/mengzhu'],
  [3, '武当派', '中原四大柱石', '湖北武当山', '卓人清',
    '徐子易评述：中原四大正道柱石，张三丰祖师开山，以内功绵长、太极拳剑闻名天下。掌门卓人清号真武道人，太极剑法出神入化，江湖常将其与华山曹岱之夺命三仙剑并论高下。',
    'codex://progress/ending/mengzhu'],
  [23, '华山派', '中原四大柱石', '陕西华山', '曹岱',
    '徐子易评述：中原四大正道柱石，剑气凌厉、极重正邪之别。掌门曹岱人称「君子剑」，夺命三仙剑跻身当世剑法前三，主持六年一度的少年英雄会（本人更是《武林通鉴》忠实书迷！）。',
    'codex://guide/scene/luoyang'],
  [19, '丐帮', '中原四大柱石', '遍布天下', '柯降龙',
    '徐子易评述：中原四大柱石、天下第一大帮，弟子遍布大江南北、最重热血侠义。帮主柯降龙外号「飞天神龙」，一身刚猛无俦的《降龙十八掌》与神龙腿法威震江湖，唯闻叫化鸡便走不动路。',
    'codex://guide/scene/hangzhou'],
  [2, '逍遥谷', '江湖隐世', '隐世幽谷', '无瑕子',
    '徐子易亲评：主角师门，一脉单传却卧虎藏龙！谷主无瑕子位列当世武功第八，琴棋书画医皆通；大弟子谷月轩「逍遥拳不平」乃上届英雄会魁首；二弟子荆棘刀剑十杀惊艳徐州；三弟子东方未明初露锋芒。',
    'codex://progress/art'],
  [29, '忘忧谷', '江湖隐世', '洛阳城外', '醉仙',
    '隐世风雅奇人聚居之所，忘忧七贤各精一艺——醉仙品酒、橘叟弈棋、神医悬壶、仙音抚琴、书生挥毫、丹青泼墨、花痴爱花。看似不问世事，实则藏有《凌波微步》与诸多上古奇学。',
    'codex://guide/scene/wangyou'],
  [1, '天龙教', '西域与奇门', '西域天都峰', '龙王',
    '徐子易评述：凌驾中原各派之上的庞大势力！二十余年前由厉苍天（天王）、厉苍龙（龙王）兄弟于西域天都峰所创，麾下「天龙八部」高手如云。十年前天王于圣堂之役被囚，如今龙王重整教众、野心称霸武林。',
    'codex://progress/ending/tianwang'],
  [10, '天意城', '暗影与朝廷', '行踪成谜', '天意城主',
    '江湖闻之色变的神秘杀手暗网，城主真身与来历无人知晓，更有「城主不止一人」之传说。麾下设狂、毒、浪、缺（玄漓公）等绝顶刺客，暗中操控朝堂与江湖数十年风云。',
    'codex://progress/heroine/100061'],
  [18, '铸剑山庄', '名门与世家', '江南苏杭', '任浩然',
    '徐子易《兵器篇》盛赞：「榜上有名的兵器大多是铸剑山庄的手笔！」庄主任浩然执「幽冥剑」，先祖更铸就乐山「佛剑魔刀」与「傲天神剑」绝学图纸，乃当世铸兵第一圣地。',
    'codex://tongjian/weapons'],
  [22, '青城派', '名门与世家', '川蜀青城山', '青霞子',
    '徐子易评述：川蜀名门，以紫青双剑与道门剑法立足江湖。长老青霞子佩剑「松竹」名列《武林通鉴·兵器篇》；然掌门继承大典暗潮涌动，紫阳子与天龙教过从甚密，风波一触即发。',
    'codex://guide/scene/chengdu'],
  [16, '八卦门', '名门与世家', '山东', '商鹤鸣',
    '徐子易点名之山东名门，擅使刀法与八卦游身掌，与长虹镖局、绝刀门交往甚密。门主商鹤鸣「银髯金刀」，与绝刀门夏侯城同为武林中坚宿老。',
    'codex://progress/mengchang'],
  [12, '天剑门', '名门与世家', '中原洛阳', '西门玄',
    '徐子易点名之洛阳名门，与成都绝刀门本为一脉所分，数代刀剑相争不断。门主西门玄「一剑擎天」，少门主西门峰以「狂风快剑」驰名新生代。',
    'codex://guide/scene/luoyang'],
  [15, '绝刀门', '名门与世家', '川蜀成都', '夏侯城',
    '徐子易点名之成都名门，以刚猛霸道的刀法称雄巴蜀，与洛阳天剑门世为宿敌。门主夏侯城「绝命一刀」，少门主夏侯非忠厚稳重，擅阴阳刀法。',
    'codex://guide/scene/chengdu'],
  [21, '天山派', '名门与世家', '西域天山', '何未峰',
    '雄踞天山雪岭的剑道名门，掌门何未峰佩剑「白华」名列徐子易《兵器篇》。长老萧潇人称「白发魔女」，被徐子易评为「天下三绝艳」之一，与逍遥谷双雄有一段尘封往事。',
    'codex://tongjian/persons'],
  [14, '唐门', '名门与世家', '川蜀成都', '唐飞',
    '川蜀世家，以淬毒暗器与机关闻名天下，亦正亦邪、行事莫测。门主唐飞「笑里藏刀」，少主唐冠南「万里毒行」，城中唐门毒尸案更牵扯诸多江湖隐秘。',
    'codex://guide/scene/chengdu'],
  [8, '毒龙教', '西域与奇门', '南疆苗疆', '蓝婷',
    '徐子易点名之边疆奇门异派，以苗疆奇蛊与使毒著称。现任教主蓝婷风情万种、重情重义，手握剑湖宫与《六脉神剑》的惊世机缘。',
    'codex://progress/heroine/100058'],
  [7, '霹雳堂', '西域与奇门', '西域与江南', '秦斯龙',
    '徐子易点名之塞外奇门异派，以独门火器「霹雳雷火弹」威震武林。十年前因保管圣堂之钥惨遭纵火劫难；现任护法秦红殇英气飒爽，志在荡平海鲨帮倭寇。',
    'codex://progress/heroine/100057'],
  [5, '修罗宫', '西域与奇门', '隐秘山谷', '阿修罗',
    '由天龙八部之阿修罗（樊未离）另立的女子奇门，门人尽皆冷艳凌厉、痛恨负心薄幸之辈。门下任清璇「姚黄仙子」却清雅出尘，精通情意七剑与洛阳花艺。',
    'codex://progress/heroine/100054'],
  [6, '兽王庄', '西域与奇门', '川蜀林野', '纪玟',
    '驯兽奇门世家，庄中弟子精擅驯化猛兽与狩猎暗器。少庄主纪玟外号「河东狮」，性情豪爽敢爱敢恨，携白狼、黑狼驰骋大地图战阵。',
    'codex://progress/heroine/100056'],
  [17, '百草门', '名门与世家', '川蜀成都', '巩光杰',
    '以采药炼丹与药材商贸起家的川蜀门派，门主巩光杰精明逐利、野心勃勃，为夺珍稀药材不惜与毒龙教、天龙教周旋博弈。',
    'codex://guide/scene/chengdu'],
  [13, '长虹镖局', '名门与世家', '洛阳中原', '关长虹',
    '中原颇负盛名的老牌镖局，总镖头关长虹人称「云龙无际」，少镖头关伟使一口碧海刀，行侠仗义、护送四方商旅。',
    'codex://guide/scene/luoyang'],
  [20, '东厂', '暗影与朝廷', '京师与杭州', '陈公公',
    '大明朝廷特务机构，厂督陈崇英（陈公公）位列武林第六，手段阴狠、借囚禁戚将军一案布网捕杀江湖义士；另有西厂统领玄漓公暗通天意城，权倾朝野。',
    'codex://progress/ending/court'],
  [24, '海鲨帮', '暗影与朝廷', '东南沿海', '熊天霸',
    '盘踞杭州港口一带的海上枭雄帮派，帮主熊天霸凶悍暴戾，暗中勾结东瀛浪人贩卖人口，与丐帮、霹雳堂势成水火。',
    'codex://guide/scene/hangzhou'],
  [28, '大轮寺', '西域与奇门', '西域吐蕃', '利空法王',
    '西域密宗古刹，吐蕃国师利空法王与师弟利多仁波切武功奇诡凌厉，屡次东来觊觎中原武学秘典与圣堂之秘。',
    'codex://tongjian/rank']
];

const sectMembersMap = new Map();
for (const rec of npcRichByName.values()) {
  if (!rec.sectId || rec.intro.length < 4) continue;
  if (/门人|帮众|弟子|喽啰|官兵|士兵|杀手|镖师|教众|卫甲|卫乙/.test(rec.name)) continue;
  if (!sectMembersMap.has(rec.sectId)) sectMembersMap.set(rec.sectId, []);
  sectMembersMap.get(rec.sectId).push(rec);
}

const sectRows = SECT_DEFS.map(sd => {
  const [sectId, name, camp, region, leaderName, xuComment, linkUri] = sd;
  const leaderRec = npcRichByName.get(leaderName) || { portrait: '', npcId: 0 };
  const members = (sectMembersMap.get(sectId) || [])
    .slice()
    .sort((a, b) => {
      const ra = (rankByName.get(a.name) && rankByName.get(a.name).rank) || 999;
      const rb = (rankByName.get(b.name) && rankByName.get(b.name).rank) || 999;
      return ra - rb;
    })
    .slice(0, 6)
    .map(m => {
      const rk = rankByName.get(m.name);
      return rk ? `${m.name}(#${rk.rank})` : m.name;
    });
  return [
    sectId, name, toPinyinInitials(name), camp, region,
    leaderName, leaderRec.portrait || '',
    xuComment, members.join(' · ') || leaderName, linkUri
  ];
});
writeTsv('tongjian_sects.tsv',
  ['sectId', 'name', 'pinyin', 'camp', 'region', 'leader', 'portrait', 'comment', 'notables', 'linkUri'],
  sectRows);

// ── 14.8 「人物篇与美人篇 · 武林人物录」（tongjian_persons.tsv）──────────────────
// 融合徐子易亲口列传（四豪杰 / 逍遥四杰 / 天下第一剑悬念 / 天下三绝艳 / 作者兄弟）与原版全群侠传记
const XU_PERSON_NOTES = {
  '徐子易': {
    cat: '百晓生与奇人',
    note: '《武林通鉴》作者！云游四海的江湖说书人，自言「只记值得记载之事，只记值得记载之人」，精于茶道四字诀与「三看三闻三品三回味」，武功深藏不露（连卓人清亦赞其修为不在己下！）。',
    link: 'codex://tongjian/rank'
  },
  '徐子骐': {
    cat: '百晓生与奇人',
    note: '徐子易之弟，人称「十全少年」，志在撰写《徐氏游记》，洛阳城外传主角《金雁功》，兄弟俩皆为身怀奇艺的神秘奇人。',
    link: 'codex://guide/scene/luoyang'
  },
  '龙王': {
    cat: '徐氏亲评',
    note: '【徐子易杭州茶楼亲评 · 榜首 #1】本名厉苍龙，天龙教现任教主。行事较兄长更加霸道乖戾、手段狠毒，唯一目标便是称霸武林，昔日神捕大力神鹰等无数高手皆折损其手。',
    link: 'codex://progress/ending/longwang'
  },
  '天王': {
    cat: '徐氏亲评',
    note: '【徐子易杭州茶楼亲评 · 探花 #3】本名厉苍天，天龙教创教者。世人多视其为魔头，却鲜有人知他心怀宏图，欲于遥远西方建立没有纷争的理想国。',
    link: 'codex://progress/ending/tianwang'
  },
  '柯降龙': {
    cat: '徐氏亲评',
    note: '【徐子易杭州茶楼亲评 · 前十 #7】外号「飞天神龙」，以刚猛无俦的《降龙十八掌》威震江湖、热血侠义；平生唯一弱点便是嗜吃如命，一闻叫化鸡便走不动路！',
    link: 'codex://progress/art'
  },
  '谷云飞': {
    cat: '徐氏亲评',
    note: '【徐子易杭州茶楼亲评】外号「辽东大侠」，谷月轩生父。为人极重义气、端正君子，早年曾单身击退恶名昭彰的南山贼罗轰与北山贼陈铁刀，拳掌造诣深厚。',
    link: 'codex://progress/mengchang'
  },
  '剑圣': {
    cat: '徐氏亲评',
    note: '【徐子易兵器与武学篇隐笔 · 前十 #4】徐子易洛阳茶馆直言：「真正的天下第一剑既非武当卓人清，亦非华山曹岱！」——所指正是隐居剑庐十年、剑法出神入化的前辈剑圣。',
    link: 'codex://guide/scene/wangyou'
  },
  '无瑕子': {
    cat: '徐氏亲评',
    note: '【徐子易洛阳茶馆亲评 · 前十 #8】逍遥谷第三代掌门，当世武功名列前十；不仅武学通玄，妙手回春、琴棋书画、诸般杂技亦皆专精。',
    link: 'codex://tongjian/sects'
  },
  '谷月轩': {
    cat: '徐氏亲评',
    note: '【徐子易洛阳茶馆亲评】逍遥谷大弟子，人称「逍遥拳不平」，上届少年英雄会魁首；曾拳败贼首仇霸、独力擒拿陕北十三雁，深得徐子易期许。',
    link: 'codex://progress/mengchang'
  },
  '荆棘': {
    cat: '徐氏亲评',
    note: '【徐子易洛阳茶馆亲评】逍遥谷二弟子，自创双武绝技「刀剑十杀」，曾于徐州孤身斩杀淮河四霸；性格傲骨不羁，听到徐子易道破其旧事亦叹「半句不差」。',
    link: 'codex://progress/mengchang'
  },
  '东方未明': {
    cat: '徐氏亲评',
    note: '【徐子易亲许「大侠列传」主角】无瑕子关门弟子。初出杜康即因满腔凌云壮志被徐子易记名，随后智勇双全勇夺少年英雄会魁首，终将亲手改写整部《武林通鉴》！',
    link: 'codex://tongjian/rank'
  },
  '夜叉': {
    cat: '天下三绝艳',
    note: '【徐子易《美人篇》· 天下三绝艳】本名姬无双，天龙教第一战将，红衣绝艳、轻功冠绝。徐子易赞其与干达婆、萧潇并列「天下三绝艳」，实为风华绝代之奇女子。',
    link: 'codex://progress/heroine/100011'
  },
  '干达婆': {
    cat: '天下三绝艳',
    note: '【徐子易《美人篇》· 天下三绝艳】小名香儿，天龙八部护法，亦为江南第一名妓，卖艺不卖身、琴韵绝世。入天王线的必见关键人物（须杭州琴棋书画全≥40）。',
    link: 'codex://guide/scene/hangzhou'
  },
  '萧潇': {
    cat: '天下三绝艳',
    note: '【徐子易《美人篇》· 天下三绝艳】天山派长老「白发魔女」，虽已两鬓飞雪却风姿犹存。荆棘戏言其为老婆婆，徐子易却笑曰「亲眼得见必有同感」；与无瑕子、玄冥子藏有半生情仇。',
    link: 'codex://tongjian/sects'
  },
  '卓人清': {
    cat: '正道名宿',
    note: '【徐子易武学篇点名】武当掌门「真武道人」，太极剑法名动天下，与华山曹岱并称中原正道剑法双璧；对当年圣堂旧事深藏心结。',
    link: 'codex://tongjian/sects'
  },
  '曹岱': {
    cat: '正道名宿',
    note: '【徐子易亲评 · 当世剑法第三】华山掌门「君子剑」，夺命三仙剑凌厉无匹。极重正邪之别，却也是徐子易《武林通鉴》头号书迷，在英雄会上急忙求签名！',
    link: 'codex://tongjian/sects'
  },
  '天意城主': {
    cat: '天龙天意',
    note: '【武林榜眼 #2】神秘杀手组织天意城首领，真身与来历皆谜，连城中资深杀手亦鲜少见其真容，乃潜伏于中原武林与朝堂背后的幕后黑手。',
    link: 'codex://tongjian/sects'
  },
  '玄漓公': {
    cat: '天龙天意',
    note: '【武林前十 #5】西厂统领，练就奇功《天残神功》，精于易容、老谋深算，在天意城杀手代号为「缺」，为天王线终局强敌之一。',
    link: 'codex://progress/ending/tianwang'
  }
};

const HEROINE_NAMES = new Set(['秦红殇', '沈湘芸', '风吹雪', '蓝婷', '齐丽', '任清璇', '史燕', '纪玟', '赵雅儿', '王蓉', '夜叉', '仙音', '沈澜', '薇霓公主']);
const XIAOYAO_SECTS = new Set([2, 29]);
const ORTHODOX_SECTS = new Set([3, 4, 12, 13, 15, 16, 18, 19, 21, 22, 23]);
const DARK_SECTS = new Set([1, 10, 20, 24, 28]);

// 先收徐氏亲评 & 天下三绝艳 & 红颜，再收全部上榜及有立绘的江湖人物（去重）
const personPriorityNames = [
  '徐子易', '徐子骐', '东方未明', '龙王', '天意城主', '天王', '剑圣', '柯降龙', '无瑕子',
  '谷云飞', '谷月轩', '荆棘', '夜叉', '干达婆', '萧潇', '卓人清', '曹岱', '玄漓公',
  ...Array.from(HEROINE_NAMES)
];
const addedPersons = new Set();
const addedNpcIds = new Set();
const personRows = [];

function pushPerson(rec, forceName) {
  const displayName = forceName || rec.name;
  if (!displayName || addedPersons.has(displayName) || addedNpcIds.has(rec.npcId)) return;
  if (/门人|帮众|弟子|喽啰|官兵|士兵|杀手|镖师|教众|卫甲|卫乙|村民|路人|山贼|猪八戒|唐僧|幻影|伪香儿/.test(displayName)) return;
  addedPersons.add(displayName);
  addedNpcIds.add(rec.npcId);

  const xu = XU_PERSON_NOTES[displayName];
  const rkObj = rankByName.get(displayName) || rankByName.get(rec.name);
  const rank = rkObj ? rkObj.rank : 0;

  let cat = xu ? xu.cat : '江湖群侠';
  if (!xu) {
    if (HEROINE_NAMES.has(displayName)) cat = '红颜知己';
    else if (XIAOYAO_SECTS.has(rec.sectId)) cat = '逍遥忘忧';
    else if (ORTHODOX_SECTS.has(rec.sectId)) cat = '正道名宿';
    else if (DARK_SECTS.has(rec.sectId)) cat = '天龙天意';
  }
  const sectLabel = (rec.sectName && rec.sectName !== '游侠') ? rec.sectName : (rec.title || '江湖游侠');
  const note = xu ? cleanRich(xu.note) : '';
  const bio = clipText(cleanRich(rec.intro || note || '江湖知名人物。'), 100);
  const link = xu ? xu.link : (HEROINE_NAMES.has(displayName) ? ('codex://progress/heroine/' + rec.npcId) : (rank > 0 ? ('codex://tongjian/rank/' + displayName) : ''));

  personRows.push([
    rec.npcId, displayName, toPinyinInitials(displayName), rec.portrait || '',
    cleanRich(rec.title || ''), sectLabel, rank, cat, note, bio, link
  ]);
}

for (const nm of personPriorityNames) {
  const rec = npcRichByName.get(nm) || npcRichByName.get(KOFU_ALIAS[nm] || '');
  if (rec) pushPerson(rec, nm);
}
// 按武功排名补全全部 113 位上榜高手
for (const r of kofuRaw) {
  const nm = clean(r[2]);
  const rec = npcRichByName.get(nm) || npcRichByName.get(KOFU_ALIAS[nm] || '');
  if (rec) pushPerson(rec, nm);
}
// 补全其余有写实立绘与完整生平的江湖人物（如忘忧七贤、江天雄等）
for (const rec of npcRichByName.values()) {
  if (rec.portrait && rec.intro.length >= 16 && rec.npcId < 200000) pushPerson(rec, rec.name);
}
writeTsv('tongjian_persons.tsv',
  ['npcId', 'name', 'pinyin', 'portrait', 'title', 'sect', 'rank', 'category', 'xuNote', 'bio', 'linkUri'],
  personRows);

// ── 14.9 「江湖人物志 · 战斗档案」（person_battle.tsv，为人物详情页提供战斗属性、功体与全招式效果）──
const personBattleRows = [];
for (const p of personRows) {
  const npcId = p[0];
  const nm = p[1];
  const aliasNm = KOFU_ALIAS[nm] || (nm === '干达婆' ? '香儿' : (nm === '无因方丈' ? '无因' : (nm === '陈公公' ? '陈崇英' : '')));
  const bc = bcdByName.get(nm) || (aliasNm ? bcdByName.get(aliasNm) : null);
  if (!bc) continue;
  const ng = bngById.get(bc.ngId);
  const ngName = ng ? ng.name : '';
  const ngEff = ng ? cleanRich(ng.desc) : '';
  const rBlocks = [];
  for (const rid of bc.rIds) {
    const rd = rtdById.get(rid);
    if (!rd || !rd.moves) continue;
    rBlocks.push(`${rd.name}#${rd.wType}#${rd.moves}#${rd.icon || ''}`);
  }
  personBattleRows.push([
    npcId, bc.charId, bc.rankTier || '人', bc.hp, bc.sp, bc.def,
    bc.crit, bc.dodge, bc.counter, bc.move,
    bc.ngId, ngName, ngEff, rBlocks.join('@@')
  ]);
}
writeTsv('person_battle.tsv',
  ['npcId', 'charId', 'rankTier', 'hp', 'sp', 'def', 'crit', 'dodge', 'counter', 'move', 'neigongId', 'neigongName', 'neigongEffects', 'routinesPacked'],
  personBattleRows);

// ── 15. Part 1 大场景与终局大地图攻略（scenes.tsv + scene_steps.tsv）──────────
const SCENES = [
  {
    id: 'dukang', group: '前期四城', name: '杜康村', timing: '开局限时 · 申时出发洛阳',
    maps: 'M0005', spoiler: 0,
    overview: '进村牢记两件事：留3500钱给老乞丐洪日庆；挖矿/打猎刷铁矿×5、虎鞭×1、熊掌×1、鸡肉/山猪肉/草鱼各1份。',
    steps: [
      ['老乞丐洪日庆', '必做', 'M00051010', '', '村左上分3次给500→1000→2000钱（共3500），四选一：独孤九剑/如来神掌/打狗棍法秘籍 或 悟性+20！', 'codex://guide/ma/70016'],
      ['杜康鸡神功', '绝学', '', '', '开局轻功<30，村口抓鸡打3场：前2场压血<30%对话胜，第3场撑10回合→习杜康鸡神功（100%悟性加成，洛阳无敌极限流&鸡师傅唯一前置）', 'codex://progress/art/10709'],
      ['重伤的萧凯', '分支', 'M00051040', '', '东北山洞旁发现萧凯：郎中买千年何首乌(5000钱)救治→老旧含光剑（可留着重铸或找铁匠换百炼刀/少林棍）；告密则得江湖历练「抓靶子」', 'codex://collect/eq/600006'],
      ['虎鞭换百鸟朝凤', '红颜', 'M00051017', '', '打猎得虎鞭×1交村中妇人→百鸟朝凤曲+乐理+5（仙音线与任剑南玄铁石双必备，绝不可卖！）', 'codex://progress/heroine/100029'],
      ['布施和尚无颠', '神装', 'M00051020', '', '熊掌×1+杜康酒×1给河边和尚→金刚经（洛阳江府换顶级饰品龟的雕像，或直接吃+4悟性）', 'codex://collect/eq/990015'],
      ['铁匠、钓叟与阿成哑谜', '支线', 'M00051003', '', '交铁匠5铁矿得600钱打铁+5；河边钓叟送即墨老酒得木钓竿；阿成哑谜依次找算命→无颠→阿仁；数酒选37坛', ''],
      ['土地公、鲤鱼与郭达买药', '支线', 'M00051006', '', '土地社交草鱼+鸡肉+山猪肉祈福；面贩交5鲤鱼得2000钱；郭达买药给1000钱（正派别拿砒霜）；阿仁交酸梅', ''],
      ['杜康村 4 宝箱', '宝箱', '', 'M000501', '村内与山洞周边共4箱：铁箱钥匙×11、双冲饮、侠客天堂、4000钱（点右侧跳宝箱收集核对）', 'codex://collect/chest/M0005']
    ]
  },
  {
    id: 'luoyang', group: '前期四城', name: '洛阳城', timing: '2年2月底 · 酉时赴江府寿宴',
    maps: 'M0001,M0003', spoiler: 0,
    overview: '进洛阳前备好：熊掌×1、冬虫夏草×1、貂皮×3、黄晶矿×1、虹鲤×2、金刚经，以及2~3万钱扫当铺木箱。',
    steps: [
      ['当铺扫箱', '神装', '', '', '买光待鉴定箱开出龙泉青釉壶（古玩店三选一：升龙棍图/泼墨仙人图换华山剑经+50攻/玉鱼龙换武当拳经+100防）与远宦帖（镖局换漏景刀）', 'codex://collect/eq/600106'],
      ['城外徐子骐 · 金雁功', '内功', 'M00030001', '', '出城找徐子骐免费习得《金雁功》（轻功闪避心法），城外顺手挖矿打猎', 'codex://collect/ng/60006'],
      ['白马寺烧香与夜明珠', '属性', 'M00010018', '', '香烛店买檀木香烧香（推智慧+20悟性或体魄+400血200蓝）；买释迦牟尼像给王虔得奇异珠子→鉴定60开夜明珠(+20悟性)；顺买黄纸送男好友', ''],
      ['天山门人 · 逍遥棍法', '限时', 'M00010032', '', '第一时间在香烛店门口交3张貂皮换逍遥棍法秘籍，去晚人会消失！', 'codex://guide/ma/70022'],
      ['格斗场 · 无敌极限流与金线弓', '绝学', '', '', '已学杜康鸡神功且悟性=100时单挑赢无戒→习《无敌极限流》！地下接猎户任务城外给2000钱得金线弓', 'codex://progress/art/10709'],
      ['全城顺手奖励与对联答案', '支线', '', '', '猪肉铺熊掌→莲花剑图；药店冬虫夏草→圆月弯刀图；矿工黄晶矿→九环刀；2虹鲤→芦竹钓竿；李微之对联3-4-1-3-2-4-1；江府金刚经→龟的雕像；河洛酒楼打吃叫小二拿历练', 'codex://collect/chest/M0001']
    ]
  },
  {
    id: 'hangzhou', group: '前期四城', name: '杭州城', timing: '2年11月中旬 · 四大路线分水岭',
    maps: 'M0013,M0025,M0028', spoiler: 0,
    overview: '行前准备：鉴定≥70、琴棋书画全≥40、白晶矿×5+黄晶矿×5、蛇肉×3、金钱3万+。本站决定天王/东厂/大忠走向。',
    steps: [
      ['怡春院见香儿', '路线', 'M00130501', '', '必须琴棋书画全≥40才能见到香儿本体，错过直接锁死天王归来线！', 'codex://progress/ending/tianwang'],
      ['丐帮分舵：海鲨帮 vs 灵隐寺', '路线', '10013004', '', '帮海鲨帮→后续东厂/大忠双选且结识萧遥学降龙十八掌；帮灵隐寺→后续仅大忠线，断东厂线', 'codex://progress/ending/court'],
      ['蓝婷金发簪', '红颜', 'M00130301', '', '桥头找蓝婷→明月楼五岳四龙→当铺花10000钱+鉴定≥70赎回真发簪归还（蓝婷线&六脉关键）', 'codex://progress/heroine/100058'],
      ['茶楼徐子易 · 武林通鉴', '神装', '', '', '茶楼左找大徐选末项连打4场赢≥3场→顶级饰品《武林通鉴》（直接+100武学常识！）', 'codex://collect/eq/680010'],
      ['史燕鹰形金冠饰', '神装', '', 'M001313', '大徐打听→史燕选仅此一次→怡春院右上箱拿鹰形金冠饰（自留攻+200！还史燕换七彩琉璃珠+唐家霸王枪）', 'codex://collect/eq/200328'],
      ['虚真送矿与衙门凶杀案', '神装', '', '', '满城找虚真交黄晶×5+白晶×5→观音明心鼎(暴+10%)；收齐7线索破衙门凶杀案→阴阳棍+通天神探称号', 'codex://collect/eq/680005'],
      ['杭州黑市与 19 宝箱', '宝箱', '', 'M001301', '古玩店禅地玉册送秦红殇得10雷火弹；字痴答案2-4-1-4-4-1-1-3；送6坛酒得百年金古无双；码头黑市买承影/催眠/青冥剑；扫19箱拿子母剑/斩魄/噬日/村正图', 'codex://collect/chest/M0013']
    ]
  },
  {
    id: 'chengdu', group: '前期四城', name: '成都城', timing: '3年5月初 · 五食材与毒尸案',
    maps: 'M0019', spoiler: 0,
    overview: '先拜访绝刀/唐门/百草回芙蓉坊，再顺路采五食材。唐门毒尸案务必打赢，输了直接进乞丐结局。',
    steps: [
      ['唐门毒尸案', '警示', '', '', '进唐门触发→找捕快→回侧房打唐冠南，必须打赢！（战败直接触发「有妹子的乞丐」游戏结束！）', ''],
      ['五食材采集', '主线', '', '', '野熊肉(城外纪玟战)；稻香米(米店)；土红椒(当铺右民房2000钱买，别试吃会永久扣血！)；月兰草(百草门或破庙史燕偷)；百里香(破庙打公孙坚)', ''],
      ['成都 11 宝箱', '宝箱', '', 'M001901', '重点拿骨尺剑（后期重铸断肠剑胚子！）与百草门外齐天棍（后期重铸大圣棍胚子！）', 'codex://collect/chest/M0019'],
      ['绝刀门说书人', '支线', '', '', '药膳店买冬虫夏草肉粥（对话3次）交说书人得属性与奖励', '']
    ]
  },
  {
    id: 'wangyou', group: '前期四城', name: '忘忧谷', timing: '养成常驻 · 每次耗 3 体力',
    maps: 'M0031', spoiler: 0,
    overview: '忘忧七贤既涨艺能又送多门绝学心法，且七贤进阶链直接决定顶级身法《凌波微步》。',
    steps: [
      ['丹青拼图 · 天龙八部功', '内功', '', '', '坚持上绘画拼图课至出师→免费习得万金油顶级内功《天龙八部功》', 'codex://collect/ng/60005'],
      ['神医针灸与炼丹', '答案', '', '', '实测穴位：大妈·肩井穴 → 花痴·中脘穴 → 二师兄·膻中穴 → 小弟弟·大横穴 → 猎户·曲泽穴；出师解锁含九转还魂丹在内的全部丹方', ''],
      ['怪医试毒 · 五毒赤焰功', '内功', '', '', '坚持找怪医试毒做完五毒链→习得《五毒赤焰功》（清毒+周身毒雾，沈澜线核心前置）', 'codex://progress/heroine/100033'],
      ['醉仙、橘叟、书生与仙音', '绝学', '', '', '醉仙酒艺&好感100闲逛学《醉拳》，首胜且酒艺45得醉生梦死喂猴学阿猴挽仙桃；橘叟满学《满天流星》；书生满学《房玄龄碑》；仙音教三琴功', 'codex://progress/art/60013']
    ]
  },
  {
    id: 'end_mengzhu', group: '终局大地图', name: '终局 · 盟主线', timing: '4年8月底后大地图 · 正派王道',
    maps: 'M0006,M0007,M0012,M0018,M0022,M0026', spoiler: 1,
    overview: '串联少林/武当/华山/青城/铸剑/天山共抗天龙教，拿毕业心法《九阳神功》，冲华山大会与天龙决战。',
    steps: [
      ['驰援正道各派', '主线', 'M00066001', '', '依次解围少林(收虚真)、揭穿武当方云华、助华山/剑庐刀剑合一、青城抓妖人(收燕宇)、保卫铸剑山庄', 'codex://progress/ending/mengzhu'],
      ['天山九阳神功与 3 条历练', '绝学', 'M00225006', '', '天山破冰存档分选1(铁头功)/2(太阳之手)；轻功未满冰面滑倒4次得溜冰达人；帮阿忠交怪鲶鱼(M00225006)习得《九阳神功》！', 'codex://progress/art/60014'],
      ['天龙决战 · 救荆棘三门槛', '门槛', '', '', '决战中必须 轻功≥100 且 荆棘好感≥100 才拉得住荆棘；救活需再满足 医术≥100！', 'codex://progress/ending/mengzhu'],
      ['逍遥掌门与圣堂红蓝球', '结局', '', '', '回谷道德≥100+无瑕子≥90可任逍遥掌门(结局9)；名声≥500北丑授圣堂之钥→蓝球时空旅者/红球隐藏难度（注意：圣堂不播红颜子结局！）', 'codex://progress/temple']
    ]
  },
  {
    id: 'end_tianwang', group: '终局大地图', name: '终局 · 天王线', timing: '4年8月底后大地图 · 安国侯真结局',
    maps: 'M0033,M0027,M0020', spoiler: 1,
    overview: '地牢救出天王、揭开父母真相、免费拿《洗髓经》与《北冥神功》，双天决战封安国侯，完整兼容情圣与全红颜结局。',
    steps: [
      ['疯人院与洛阳地牢救天王', '主线', 'M99000079', '', '携辣椒查疯人院→潜入洛阳地下迷宫击败看守救出天王厉苍天，揭晓东方曦往事', 'codex://progress/ending/tianwang'],
      ['化解正邪与全明星队友', '主线', 'M99000111', '', '助铸剑山庄(M99000111)、助萧遥(M99000112)、抓方云华(M99000102)、少林还易筋经(M99000121)；可收怪医沈澜/古实/巩光杰等全明星队友', 'codex://collect/comp/all'],
      ['双毕业心法：洗髓经与北冥神功', '内功', '', '', '少林归还易筋经方丈链习得《洗髓经》；回逍遥谷触发传承习得《北冥神功》！', 'codex://progress/art/60014'],
      ['仙音西域盲眼问答', '答案', 'M99000166', '', '须乐理100+百鸟朝凤+零其他红颜！西域盲眼女子四题实测答案：3 - 1 - 3 - 2 → 蜀锦链写入M99000166解锁结局31琴瑟和鸣', 'codex://progress/heroine/100029'],
      ['双天决战 · 安国侯', '结局', '', '', '联手天王与正道破龙王&玄漓公→封安国侯，支持播放情圣及全部已攻略红颜子结局！', 'codex://progress/heroine/summary']
    ]
  },
  {
    id: 'end_longwang', group: '终局大地图', name: '终局 · 龙王线', timing: '4年8月底后大地图 · 霸主反派',
    maps: 'M0020', spoiler: 1,
    overview: '入天龙教横扫各大门派，配合玄冥子谋反再反杀登顶。源码实测：最终名声≥500进天下霸图，<500进武林霸主。',
    steps: [
      ['入教与收服各派', '主线', 'M00202006', '', '完成M00202006入教后依次收服：江府、天剑门、长虹镖局、绝刀门、唐门、青城、铸剑、毒龙教(拿蛊王)、海鲨帮', 'codex://progress/ending/longwang'],
      ['扫平少林华山与谋反杀龙王', '主线', 'M00202021', '', '横扫正道门派后联手玄冥子杀龙王(M00202021)，随后反杀玄冥子进入FINAL决战(210067)', ''],
      ['500 名声分界与隐藏分支', '结局', '', '', '源码实测：名声≥500→结局2「天下霸图」，名声<500→结局6「武林霸主」（注意：不播常规红颜子结局）；中途反悔战210029胜→浪子回头；沈澜大漠分支→北风其凉', 'codex://progress/ending/longwang']
    ]
  },
  {
    id: 'end_court', group: '终局大地图', name: '终局 · 朝廷线', timing: '4年8月底后大地图 · 东厂与大忠',
    maps: 'M0008,M0028,M0030,M0039', spoiler: 1,
    overview: '东厂联手诚王、大忠联手柯降龙，登宝藏岛后二选一：归隐做「宝藏王」或入朝进豹房冲「开国功臣/入朝为相/紫兮衣兮」。',
    steps: [
      ['海鲨帮、灵隐寺与洛阳暗线', '主线', 'M00080001', '', '东厂扫平海鲨帮(M00080001~5)；大忠破庙合柯降龙(M00131006)反攻；顺手清洛阳豆浆小白/白马寺民生任务', 'codex://progress/ending/court'],
      ['宝藏岛决战与二选一', '分支', '', 'M003001', '扫光宝藏岛宝箱并击败强敌后：选放弃当官→结局7「宝藏王」(播红颜子结局)；选入朝→进入豹房终战(战败直接变乞丐！)', 'codex://collect/chest/M0030'],
      ['豹房四选一：薇霓 vs 沈澜', '结局', 'M99000168', '', '有薇霓(M99000169)→西域使节(并记黄沙紫衣)；无薇霓+独追沈澜(7910058)+零其他11女主→四选项必选①「因为我是个傻蛋」→独占结局17「紫兮衣兮」！', 'codex://progress/heroine/100033']
    ]
  },
  {
    id: 'end_animals', group: '终局大地图', name: '动物伙伴', timing: '大地图自由探索阶段通用',
    maps: 'M0000,M0010,M0031,M0005', spoiler: 0,
    overview: '除了正邪群侠队友，大地图还能收编 5 只隐藏动物伙伴当免费肉盾奇兵，顺路即可全部收齐。',
    steps: [
      ['鳄鱼「佬二」', '动物', '', '', '5000血超级肉盾！携带 巨兔肉×1 前往铸剑山庄右上角，依次与饲养员和鳄鱼对话即可入队！', 'codex://collect/comp/all'],
      ['白狼与小黑狼', '动物', '', '', '3600血白狼 + 2500血小黑狼！队伍中编入纪玟，大地图触发打狼相关剧情对话即可收服两匹战狼！', 'codex://progress/heroine/100056'],
      ['小猴子', '动物', '', '', '2300血！前期忘忧谷喂醉生梦死学过阿猴挽仙桃后，大地图回忘忧谷悬崖边对小猴子反复对话多次直至入队', ''],
      ['鸡师傅', '动物', '', '', '1800血！前期杜康村拜鸡师傅学过杜康鸡神功后，大地图回杜康村找母鸡/鸡师傅对话触发入队', 'codex://progress/art/10709']
    ]
  }
];

const sceneRows = [];
const stepRows = [];
for (const sc of SCENES) {
  sceneRows.push([sc.id, sc.group, sc.name, toPinyinInitials(sc.name), sc.timing, sc.maps, sc.spoiler, sc.overview]);
  sc.steps.forEach((st, idx) => {
    stepRows.push([sc.id, idx + 1, st[0], st[1], st[2], st[3], st[4], st[5]]);
  });
}
writeTsv('scenes.tsv', ['sceneId', 'group', 'name', 'pinyin', 'timing', 'mapCodes', 'spoiler', 'overview'], sceneRows);
writeTsv('scene_steps.tsv', ['sceneId', 'stepIdx', 'title', 'tag', 'flagId', 'boxId', 'detail', 'linkUri'], stepRows);

// ── 16. Part 1 专题速查与问答答案（guides_ref.tsv）────────────────────────────
const REF_SECTIONS = [
  ['novice', '新手必看 5 条铁律', 'xsbk',
    '1. 牢记 3 个光棍节（第12/72/132回合，即1/2/3年11月上旬）：商店仅上架1回合！1年买《东方宝典》(2000钱)、2年买《万年何首乌》(20000钱)、3年买《残花宝鉴》(50000钱)。||2. 杜康村留3500钱给老乞丐；杭州琴棋书画全≥40见香儿+鉴定70&1万钱帮蓝婷赎金发簪。||3. 前期挖矿20连击直出五色甲/黑天/龙渊剑/碎宇刀/灌铅骰子，卖矿瞬间暴富。||4. 两大互斥红线：沈澜五毒宝典(7910001) 与 毒天书「唯我毒尊」互斥；独追仙音或沈澜紫兮衣兮须零其他红颜。||5. 搭配本百科「关键进度预览」与「临期雷达」，关键回合零漏项！'],
  ['timeline', '养成 180 回合必做节点', 'yc180',
    '【1年11月上旬 · 第12回合】光棍节商店买《东方宝典》(2000钱)！||【2年2月底 · 第30回合】洛阳城之行（提前备熊掌/虫草/3貂皮/黄晶/2虹鲤/金刚经+2万钱）。||【2年5月上旬 · 第42回合】传授心法分水岭：眼耳软硬轻五项基本功全≥60学《小无相功》（凌波微步硬前置！），否则学《日月神功》。||【2年11月上旬 · 第72回合】光棍节买《万年何首乌》(20000钱)。||【2年11月中旬 · 第73回合】杭州城（琴棋书画≥40见香儿、鉴定70帮蓝婷、海鲨帮vs灵隐寺站队）。||【3年5月初 · 第101回合】成都城（五食材+必赢唐门毒尸案+拿骨尺剑/齐天棍）。||【3年8月底~4年4月中 · 120~158回合】闲逛逍遥谷蓝婷邀约剑湖宫→基本功全100习《六脉神剑》！||【3年11月上旬 · 第132回合】光棍节买《残花宝鉴》(50000钱，连斩神功！)。||【3年12月初~12月底 · 第136/140回合】少年英雄会选拔与华山文试（125题随机抽10题，全对文试第1武试仅打1场决赛，夺冠四选一神装绝学）。||【4年1月初~4年6月底 · 141~170回合】七艺前置齐全后闲逛逍遥谷→习《凌波微步》；天书夺宝集中收尾。||【4年7月上旬 · 第172回合】七夕抉择（任清璇情意七剑 / 齐丽赠《野球拳谱》 / 铸剑辟邪剑法须零13项红颜）。||【4年8月上旬~下旬 · 176~180回合】天王/东厂/大忠/龙王/盟主终极路线锁死，强烈建议手动分槽备份！'],
  ['qa_answers', '全游戏问答与文考答案速查', 'wdda',
    '【洛阳·李微之对对联（7题）】依次选：3 - 4 - 1 - 3 - 2 - 4 - 1（悟性+3并开自叙帖任务）。||【杭州·字痴答题（8题）】依次选：2 - 4 - 1 - 4 - 4 - 1 - 1 - 3（得倪宽传赞）。||【忘忧谷·神医针灸（5穴位）】大妈→肩井穴 ｜ 花痴→中脘穴 ｜ 二师兄→膻中穴 ｜ 小弟弟→大横穴 ｜ 猎户→曲泽穴。||【杜康村·酒馆数酒】选：37 坛（得500钱+悟性）。||【天王线·西域盲眼女子（4题，仙音线）】依次选：3 - 1 - 3 - 2。||【少年英雄会文考】3年12月底华山（R140）从现行125题库抽10题；全对文试第1武试仅打1场决赛（冠军四选一：金蚕宝衣/傲天神剑图/飞瀑连环指/醉棍）。全部125道原题、四选项、正解与解析请点左侧【英雄会文考】或按 / 直接搜题！'],
  ['builds', '毕业流派与内功神装搭配', 'bylp',
    '【清杂割草王】《残花宝鉴》（连斩）+ 范围招式（六脉神剑 / 降龙十八掌 / 情意七剑 / 幽冥十三式）+ 五色甲 + 灌铅骰子/武林通鉴。||【Boss单挑天花板】《天龙八部功》或《九阳神功》/《北冥神功》/《禅宗莲华功》+ 辟邪剑法(连击连斩辟邪) / 野球拳2招秒杀 / 独孤九剑破甲无视防御。||【极速无脑流】开局「搏击大师」+ 六脉神剑/降龙十八掌；或「武器大师」+ 傲天神剑/太皇/幽冥剑。||【防误卖胚子清单】古剑→玄铁重铸系、老旧含光剑→含光、骨尺剑→断肠剑、齐天棍→大圣棍、百鸟朝凤曲→仙音线&玄铁石，千万别手滑卖掉！'],
  ['minigames', '小游戏与赚钱冲属性窍门', 'xyx',
    '【挖矿（前期暴富第一神技）】连击20+出绝品木箱：直出五色甲、黑天、龙渊剑、碎宇刀、修罗刀、太刀、灌铅骰子！多余矿石卖店轻松攒够5万买残花宝鉴。||【打猎】优先买好弓（木弓→黄桦弓→神臂弓→金线弓/克敌弓），攒虎鞭×1(杜康)、熊掌×2(杜康+洛阳)、貂皮×3(洛阳)、蛇肉×3(杭州)、巨兔肉×1(大地图鳄鱼)。||【钓鱼】虹鲤×2(洛阳换芦竹钓竿)、鲤鱼×5(杜康)、怪鲶鱼(天山换九阳神功)。||【打铁】多陪老胡闲逛解锁高阶图纸，用挖矿攒的钛金属/玄铁/绝龙骨打造傲天神剑、太皇、噬日刀等终极兵器。']
];
writeTsv('guides_ref.tsv', ['refId', 'title', 'pinyin', 'body'], REF_SECTIONS);

// ── 17. 少年英雄会文考 125 题原创索引与解析（hero_quiz.tsv，运行时合璧游戏 QuestionData 1200002）──
const heroQuizNotes = require('./hero-quiz-notes');
const qDataRaw = readRawTsv('textfile-QuestionData.txt');
const q1200002Live = [];
for (const r of qDataRaw) {
  if (r[0] !== '1200002') continue;
  const opts = [];
  for (let i = 2; i + 1 < r.length; i += 2) {
    opts.push({ text: clean(r[i]), type: parseInt(r[i + 1], 10) || 0 });
  }
  const cor = opts.find(o => o.type === 1);
  q1200002Live.push({ q: clean(r[1]), ans: cor ? cor.text : '' });
}
if (q1200002Live.length > 0) {
  if (heroQuizNotes.length !== q1200002Live.length) {
    throw new Error(`hero_quiz_notes count=${heroQuizNotes.length} != 1200002 live count=${q1200002Live.length}`);
  }
  for (let i = 0; i < heroQuizNotes.length; i++) {
    const n = heroQuizNotes[i];
    if (n.qindex !== i) throw new Error(`hero-quiz-notes qindex mismatch at ${i}: got ${n.qindex}`);
    const live = q1200002Live[i];
    const hint = clean(n.answerHint);
    if (!hint || live.ans !== hint) {
      throw new Error(`hero-quiz-notes[${i}] answerHint="${hint}" != live="${live.ans}"`);
    }
  }
  console.log(`  [VERIFY] hero_quiz-notes matched 125/125 live answers in group 1200002`);
}

const quizRows = heroQuizNotes.map(n => [
  n.qindex + 1, 1200002, n.qindex, n.category, n.topic,
  toPinyinInitials(n.topic + n.answerHint + n.category),
  n.answerHint, n.analysis, n.linkUri || ''
]);
writeTsv('hero_quiz.tsv',
  ['id', 'groupId', 'qindex', 'category', 'topic', 'pinyin', 'answerHint', 'analysis', 'linkUri'],
  quizRows);

// ── 18. 全 14 红颜关键事件链（heroine_events.tsv：起止回合 / 前置 / 冲突点 / 断链判定）──
const HEROINE_EVENTS = [
  // 1. 史燕 (100059)
  [100059, 1, '9009810', '森林初遇·助史燕夺药', '森林闲逛', 41, 120, '9009820', '9009815;9009810!9009820', '10031001', '', '9009815', '须先忘忧谷打嫖获胜(10031001)，森林选「站在史燕这边」并战胜(200067)；选巩/旁观/战败即断链', 0],
  [100059, 2, '9009501', '城镇被捕·替史燕求情', '城镇闲逛', 50, 135, '9009506', '9009501!9009506', '9009820', '', '', '必选「二、请史捕头放过她吧」(战史刚胜负皆可)；选「自作自受」即永久断链', 0],
  [100059, 3, '9009520', '森林探地宫·鉴定破局与告白', '森林闲逛', 136, 180, '9009530', '9009531;9009532;9009520!9009530', '9009506', 'flagor:7800020|prop:3:6:50:鉴定≥50(或已完成夜叉7800020)', '9009531,9009532', '选「上前查探」→需鉴定≥50并胜夜叉(200068，若已完成夜叉7800020则免鉴定免战)→必选「一、我养妳呀！！」；放弃/无言/战败即断链', 0],
  [100059, 4, '9009540', '善良的史燕·孤儿院定情', '森林闲逛', 136, 180, '9009543', '9009540!9009543', '9009530', '', '', '必选「一、跟上去看看」写入终章标记 9009543；选「随她去吧」即断链', 0],

  // 2. 蓝婷 (100058)
  [100058, 1, '1100010', '森林寻莽牯朱蛤', '森林闲逛', 73, 120, '1100019', '1100010!1100019', '', 'aff:100058:10:蓝婷好感≥10,anyprop:3:3:50/3:2:50/3:0:50:采药/钓鱼/挖矿任一≥50', '', '须先杭州赎金发簪或送礼使好感≥10；必选帮忙，灌木(采药≥50)/河边(钓鱼≥50)/矿地(挖矿≥50)任一达标，拒绝或未达标即断链', 0],
  [100058, 2, '1100021', '市集·百草门与毒龙教之争', '市集闲逛', 73, 120, '1100022', '1100021!1100022', '1100019', 'aff:100058:30:蓝婷好感≥30', '', '必选「一、帮蓝婷说话」写1100022；帮巩光杰或闲事莫管直接断链', 0],
  [100058, 3, '1100030', '逍遥谷·剑湖宫之约（兼学六脉）', '逍遥谷闲逛', 120, 158, '1100031', '1100030!1100031', '1100022', 'aff:100058:80:蓝婷好感≥80', '', '必选「一、答应蓝婷邀约」写1100031；拒绝即断链（六项基本功全100顺学六脉神剑，注意R153前完成以接对歌！）', 0],
  [100058, 4, '1100040', '养成自动·蓝婷对歌邀约（告白前置）', '养成自动', 153, 153, '1100041', '', '1100031', 'aff:100058:100:蓝婷好感≥100', '', '4年3月中旬(R153)自动触发，须先完成1100031且好感满100才写1100041；逾期则毒龙教告白必被拒！', 0],
  [100058, 5, '4050090', '毒龙教之战·战后向蓝婷告白', '养成自动·大地图', 159, 159, '10015003', '', '1100041', 'aff:100058:30:蓝婷好感≥30', '', 'R157若巩光杰来邀攻毒龙教，选拒绝巩光杰(9009899)走守城线；R159战胜夜叉后必选「和蓝婷告白」写入收集10015003（选发好人卡即失败）', 0],

  // 3. 纪玟 (100056)
  [100056, 1, '9009700', '森林初遇·为纪玟解毒战巨蟒', '森林闲逛', 30, 71, '9109715', '9009700!9109715', '', 'anyprop:4:2:30/1:5:30/4:3:30:毒术/内功/医术任一≥30', '', '按所选方式需对应毒术/内功/医术≥30，选「当然」并战胜巨蟒(210021)写9109715；失败即断链', 0],
  [100056, 2, '9009701', '茶馆品茗·结识蓝婷与纪玟', '茶馆闲逛', 30, 71, '9009706', '9009701!9009706', '9109715', '', '', '【顺序红线】须先完成森林救纪玟(9109715)再去茶馆，且选「上前打招呼」写9009706；提前逛茶馆直接断链！', 0],
  [100056, 3, '9009708', '茶馆再遇·纪玟赠麻背弓', '茶馆闲逛', 46, 86, '9009708', '', '9009706', '', '', '无分支陷阱，完成后开启森林史义杀豹事件', 0],
  [100056, 4, '9009710', '森林解围·史义杀豹助纪玟', '森林闲逛', 46, 86, '9009722', '9009710!9009722', '9009708', '', '', '选「上前关心」→必选「二、帮纪玟说话」并战胜史义(210003/700011)写9009722；帮史义或战败即断链', 0],
  [100056, 5, '9009730', '茶馆偶遇·同游森林或酒馆', '茶馆闲逛', 91, 150, '9009735,9009737', '9009730!9009735|9009737', '9009722', '', '', '选「森林」须战胜(210004)得9009735，选「酒馆」免战直接得9009737；森林战败则断链', 0],
  [100056, 6, '9009738', '森林打猎·联手护雏鸟', '森林闲逛', 121, 180, '9009742', '9009738!9009742;9009739!9009742', '9009735|9009737', 'prop:3:1:50:打猎≥50', '', '须打猎≥50并战胜(210005)写9009742；战败即断链，且务于 R147 前完成以赶上 R148 招亲邀约！', 0],
  [100056, 7, '9009744', '森林美人出浴·智退唐商', '森林闲逛', 121, 180, '9009747', '9009744!9009747', '9009742', '', '', '须战胜唐冠南/商仲仁(210006)写9009747；战败即断链。虽窗口至R180但R148自动邀约，须于R147前完成！', 0],
  [100056, 8, '9009750', '养成自动·纪玟邀参加打猎招亲', '养成自动', 148, 148, '9009751', '', '9009747', 'aff:100056:80:纪玟好感≥80', '', '4年2月中旬(R148)自动触发，须已完成9009747且好感≥80，必选「一、我要参加打猎招亲」写9009751；拒绝即断链', 0],
  [100056, 9, '9009754', '养成自动·兽王庄打猎招亲终战', '养成自动', 156, 156, '9009765', '9009758!9009765', '9009751', '', '', '4年4月初(R156)自动赴兽王庄：打猎≥80直接认可写9009765；不足80须战胜巩光杰(210007)写9009765，战败即断链', 0],

  // 4. 沈湘芸 (100035)
  [100035, 1, '8051101', '忘忧谷·天龙喽啰与湘芸救伤', '忘忧谷闲逛', 70, 100, '8051101', '', '', 'aff:100035:50:沈湘芸好感≥50', '', '须好感≥50触发；软功≥30进战斗200056(胜负皆可)，不足30跳过战斗但仍写8051101', 0],
  [100035, 2, '8051201', '忘忧谷·小病童宛儿（一）', '忘忧谷闲逛', 100, 180, '8051201', '', '8051101', '', '', '无分支陷阱，完成后开启宛儿读信', 0],
  [100035, 3, '8051202', '忘忧谷·宛儿读信（二）', '忘忧谷闲逛', 100, 180, '8051202', '', '8051201', '', '', '无分支陷阱，顺次在忘忧谷触发', 0],
  [100035, 4, '8051203', '市集·顺风驿站寄礼予宛儿（三）', '市集闲逛', 100, 180, '8051203', '', '8051202', '', '', '【易漏地点】本步在「市集」闲逛触发，不在忘忧谷！', 0],
  [100035, 5, '8051204', '忘忧谷·宛儿康复与湘芸告白（四）', '忘忧谷闲逛', 100, 180, '8051204', '', '8051203', '', '', '触发即直接写入攻略终章标记 8051204', 0],

  // 5. 齐丽 (100060)
  [100060, 1, '9009401', '市集·西门峰强买地（护齐丽父女）', '市集闲逛', 50, 72, '9009407', '9009403;9009401!9009407', '', '', '9009403', '【极早截止 R72！】必选「一、帮齐丽父女说话」并战胜西门峰(200061)写9009407；劝屈服(9009403)或战败直接断链！', 0],
  [100060, 2, '8054051', '市集·代父卖艺胸口碎大石', '市集闲逛', 73, 180, '8054055', '8054051!8054055', '', 'aff:100060:30:齐丽好感≥30,prop:1:3:50:硬功≥50', '', '必选「一、代替齐师傅」且触发时硬功≥50才写8054055；拒绝或硬功不足即永久断链！', 0],
  [100060, 3, '8054091', '市集·帮齐丽卖艺（一）', '市集闲逛', 78, 180, '8054092', '8054091!8054092', '8054055', '', '', '必选「一、请齐师傅多多指教」写8054092；选有事要忙即断链', 0],
  [100060, 4, '8054101', '市集·帮齐丽卖艺（二）', '市集闲逛', 83, 180, '8054101', '', '8054092', '', '', '碎大石(硬功50)/软骨功(软功50)/跳百索(轻功50)达标获高好感，无论成败均写8054101', 0],
  [100060, 5, '8054201', '市集·帮齐丽卖艺（三）', '市集闲逛', 88, 180, '8054201', '', '8054101', '', '', '对应硬/软/轻功达60拿满好感，完成后开启第4次卖艺', 0],
  [100060, 6, '8054301', '市集·帮齐丽卖艺（四）', '市集闲逛', 93, 180, '8054301', '', '8054201', '', '', '对应硬/软/轻功达70拿满好感，为齐丽熬粥探病(7900093)的硬前置', 0],
  [100060, 7, '7900093', '市集·齐丽熬粥探病', '市集闲逛', 121, 180, '7900097', '7900093!7900097', '9009407,8054301', 'aff:100060:80:齐丽好感≥80', '', '须齐丽好感≥80且必选「一、阿丽，谢谢你」喝下写7900097；好感不足或选二/三均永久断链！', 0],
  [100060, 8, '9009936', '湖畔·李微之私奔学一阳指（救父前置）', '湖畔闲逛', 88, 180, '9009946', '9009945;9009936!9009946', '', 'anyprop:1:4:50/4:2:50:轻功或毒术≥50', '9009945', '【跨线头号雷区！】湖畔4连遇李微之(9009901→20→35→36)夜潜救金灵芝得9009946。务必在风吹雪「金员外护卫(9009632→9009641)」完成后再学一阳指，否则风吹雪永久断链！', 0],
  [100060, 9, '8054061', '市集·齐老旧伤复发→一阳指救治终章', '市集闲逛', 103, 180, '8054072', '', '7900097', 'prop:4:3:60:医术≥60', '9009215', '【关伟冲突】城镇遇关伟(9009201→郊外)绝不可选「对阿丽没感情」(9009215直接锁死齐丽线！)；若此时尚未学一阳指(9009946)会写8054067，学完后R113+再逛市集(8054071)即可救活写8054072', 0],

  // 6. 秦红殇 (100057)
  [100057, 1, '9001001', '城镇初遇·助秦红殇擒汉奸', '城镇闲逛', 30, 110, '9001005', '9001001!9001005', '', '', '', '必选「一、可恶的汉奸，算我一份！」并战胜(200036)写9001005；旁观或战败即断链', 0],
  [100057, 2, '9002001', '湖畔吹笛·猜对春之曲', '湖畔闲逛', 40, 110, '9002002', '9002001!9002002', '9001005', '', '', '必选「一、百花齐放，为春之曲」写9002002；选夏/秋/冬即永久断链！', 0],
  [100057, 3, '9003001', '酒馆风波·助秦红殇战唐冠南', '酒馆闲逛', 50, 121, '9003015', '9003001!9003015', '9002002', '', '', '必选「一、帮助秦红殇」并战胜唐冠南(200037)写9003015（脱衣或抱住皆可）；帮唐/旁观/战败即断链', 0],
  [100057, 4, '9004001', '湖畔比试闭气', '湖畔闲逛', 81, 151, '9004007', '', '9003015', '', '', '内功≥60可胜并触发「天生一对」加好感；内功不足虽败但仍写入 9004007 不断链', 0],
  [100057, 5, '9006001', '酒馆拼酒·湖边散步吐真情', '酒馆闲逛', 81, 151, '9006009', '9006001!9006009', '9004007', 'aff:100057:60:秦红殇好感≥60,prop:4:6:50:酒艺≥50', '', '【双重陷阱】须酒艺≥50(否则喝吐断链)且必选「三、到湖边去走走如何」才写9006009；选市集/城中/回谷均永久断链！', 0],
  [100057, 6, '9007001', '湖畔出海抗倭·决战倭寇', '湖畔闲逛', 151, 180, '9007005', '9007001!9007005', '9006009', '', '', '必选「一、我怎么能让妳一个人冒险？」并战胜倭寇(200039)写入终章标记 9007005；祝福离开或战败即断链！', 0],

  // 7. 风吹雪 (100061)
  [100061, 1, '8011001', '城镇·高利贷初遇江瑜', '城镇闲逛', 30, 135, '8011003', '', '', '', '', '江瑜引荐风吹雪的必经前置，触发即写 8011003', 0],
  [100061, 2, '8011011', '城镇·江瑜引荐初识风吹雪', '城镇闲逛', 60, 135, '8011011', '', '8011003', '', '', '【绝对顺序红线！】务必先去「城镇」触发8011011，再去「酒馆」(9009601)！先逛酒馆则永久断链！', 0],
  [100061, 3, '9009601', '酒馆·与风吹雪品酒论道', '酒馆闲逛', 60, 135, '9009604', '9009601!9009604', '8011011', '', '', '须先完成城镇8011011，且必选「一、答应邀约」写9009604；提前逛酒馆或拒绝邀约均永久断链！', 0],
  [100061, 4, '9009610', '城镇·洛阳佳丽大会再遇吹雪', '城镇闲逛', 90, 150, '9009612', '9009610!9009612', '9009604', '', '', '【顺序红线】须完成酒馆9009604后再逛城镇触发9009610才写9009612；提前触发永久断链！', 0],
  [100061, 5, '9009620', '湖畔·偶听百花楼秘闻', '湖畔闲逛', 100, 150, '9009622', '9009620!9009622', '9009612', 'prop:4:0:50:乐理≥50', '', '触发时须乐理≥50才能听出端倪写入9009622；乐理不足直接永久断链！', 0],
  [100061, 6, '9009624', '忘忧谷·仙音谈百花楼往事', '忘忧谷闲逛', 110, 150, '9009625', '', '9009622', '', '', '无分支陷阱，完成后写入 9009625', 0],
  [100061, 7, '9009626', '森林·天龙教截杀救风吹雪', '森林闲逛', 120, 170, '9009631', '9009626!9009631', '9009625', '', '', '必选「一、出手相助」并战胜天龙教众(210001)写9009631；莫管闲事或战败即断链', 0],
  [100061, 8, '9009632', '逍遥谷·金员外护卫（放走采花贼）', '逍遥谷闲逛', 130, 170, '9009641', '9009632!9009641', '9009631', '', '9009945,9009946', '【全游头号跨线冲突！】触发前绝不可完成湖畔李微之救金灵芝/一阳指(9009945/9009946)，否则直接跳过护卫永久断链！战后必选「一、我觉得我可以认同」得9009641', 0],
  [100061, 9, '9009650', '茶馆·刺杀卓人清救吹雪', '茶馆闲逛', 130, 154, '9009662', '9009650!9009662', '9009641', '', '', '【较早截止 R154！】追上吹雪→救援吹雪→战胜(200076)写9009662；喝茶/袖手旁观/战败即断链', 0],
  [100061, 10, '9009670', '森林·天意城终战与告白', '森林闲逛', 130, 170, '9009677', '9009678;9009670!9009677', '9009662', '', '9009678', '须战胜(200078)并必选「一、但愿执子之手，与子偕老」写9009677！选「结拜义兄妹」(9009678)虽通天王线但无风吹雪CG与情圣！', 0],

  // 8. 赵雅儿 (100055)
  [100055, 1, '8000000', '湖畔·初识傅剑寒（上游前置）', '湖畔闲逛', 31, 90, '8000000', '', '', '', '', '酒馆遇傅剑寒谈姑妈(9009003→9009004)的必经前置', 0],
  [100055, 2, '9009003', '酒馆·与傅剑寒两次饮酒', '酒馆闲逛', 30, 100, '9009004', '', '8000000', '', '', '须于酒馆连续完成 9009003(R30~90) 与 9009004(R30~100)', 0],
  [100055, 3, '9008001', '城镇·姑妈认亲骗局（信任姑妈）', '城镇闲逛', 30, 100, '9008002', '9008001!9008002', '9009004', '', '', '必选「一、真...真的是姑妈！？」写9008002；选不相信即断链，且须于R100前完成以接R100自动事件！', 0],
  [100055, 4, '9008101', '养成自动·三次表妹剧情（备3000钱）', '养成自动', 100, 117, '9008301', '', '9008002', 'money:2000:R100给1000钱+R108给2000钱', '', 'R100给1000钱(9008102)→R108给2000钱(9008204)→R117切磋写9008301；任一次没钱或不给即永久断链！', 0],
  [100055, 5, '9009005', '城镇·识破姑妈骗局', '城镇闲逛', 99, 149, '9009005', '', '9008301', '', '', '完成 R117 自动事件(9008301)后逛城镇触发，开启西门峰被骗', 0],
  [100055, 6, '9008401', '城镇·西门峰被骗（救助女骗子）', '城镇闲逛', 99, 149, '9008403', '9008402;9008401!9008403', '9009005', '', '9008402', '必选「二、帮助女骗子」写9008403；帮西门峰(9008402)或两不相助即断链！', 0],
  [100055, 7, '9008501', '森林·雅儿遭追杀（务必战胜！）', '森林闲逛', 99, 149, '9008508', '9008507;9008501!9008508', '9008403', '', '9008507', '【剑侠情缘互斥！】必选「一、先帮再说」并战胜(200043)写9008508；若战败(9008507)则转傅剑寒「剑侠情缘」，永久关闭赵雅儿线！', 0],
  [100055, 8, '9008511', '忘忧谷·听琴与邀游庙会', '忘忧谷闲逛', 100, 180, '9008516', '9008513!9008516', '9008508', '', '', '忘忧谷先听琴(9008511)→再邀游庙会(9008513)必选「一、那敢情好啊！」写9008516；拒绝即断链', 0],
  [100055, 9, '9008518', '忘忧谷·抚琴定情（赵雅儿终章）', '忘忧谷闲逛', 100, 180, '9008518', '', '9008516', 'prop:4:0:70:乐理≥70', '', '须乐理≥70在忘忧谷触发，直接写入攻略终章标记 9008518', 0],

  // 9. 任清璇 (100054)
  [100054, 1, '9101001', '湖畔·姚黄仙子初见任清璇', '湖畔闲逛', 50, 95, '9101001', '', '', 'prop:4:7:50:花卉≥50', '', '须于3年3月底(R95)洛阳花会前完成，触发需花卉≥50', 0],
  [100054, 2, '9101009', '森林·拯救岚儿再遇任清璇', '森林闲逛', 50, 95, '9101015', '9101016;9101009!9101015', '9101001', '', '9101016', '连战两场(210023→210024)，须战胜第二战写9101015！战败写9101016将导致后期无法触发醉芙蓉(7900123)而断链！', 0],
  [100054, 3, '9101005', '忘忧谷·花痴授牡丹嫁接之术', '忘忧谷闲逛', 60, 95, '9101005', '', '9101009', '', '', '洛阳花会相见前置；请提前在养成花卉种出牡丹花(210001)备战R96清明花会', 0],
  [100054, 4, '9101020', '清明自动·洛阳花会得醉芙蓉花种', '养成自动·清明', 96, 96, '9101033', '', '9101005', 'item:210001:1:背包持有牡丹花', '', '3年4月初(R96)自动触发，须持牡丹花且已完成9101005才遇任清璇写9101033并获醉芙蓉花种', 0],
  [100054, 5, '7900123', '逍遥谷·培育醉芙蓉赴忘忧谷', '逍遥谷闲逛', 121, 171, '7900125', '7900123!7900125', '9101015', 'aff:100054:80:任清璇好感≥80,item:210006:1:种出醉芙蓉', '', '须先种出醉芙蓉(210006)且好感≥80，逛逍遥谷必选「找花痴前辈」写7900125；须于七夕R172前完成！', 0],
  [100054, 6, '9101040', '七夕自动·赴修罗宫终章定情', '养成自动·七夕', 172, 172, '9101053', '', '7900125', 'aff:100054:100:任清璇好感≥100', '', '【七夕互斥】必选「二、当然要去！」写入终章9101053(兼得情意七剑)；选「再想想」退回常规七夕即放弃任清璇！与七夕辟邪剑法互斥', 0],

  // 10. 王蓉 (100021)
  [100021, 1, '3013001', '逍遥谷·小师妹习武（一）', '逍遥谷闲逛', 83, 95, '3013001', '', '', '', '', '【仅13回合超紧窗口！】3年1月上旬入谷后立刻连续闲逛逍遥谷', 0],
  [100021, 2, '3016001', '逍遥谷·小师妹习武（二）送药探病', '逍遥谷闲逛', 83, 95, '3016001', '', '3013001', '', '', '荒山救蓉(6002120)与习武三(3023001)的共同前置，须R95前完成', 0],
  [100021, 3, '3023001', '逍遥谷·小师妹习武（三）', '逍遥谷闲逛', 83, 95, '3023001', '', '3016001', '', '', '小师妹采菇(7900084)前置，须在 R95 前完成', 0],
  [100021, 4, '6002120', '逍遥谷·荒山救蓉（情圣硬条件！）', '逍遥谷闲逛', 83, 95, '6002123', '6002120!6002123', '3016001', '', '', '【情圣必备硬标记 6002123！】须战胜野狼(210099)写6002123；战败或逾期(R95后)不仅断王蓉且直接阻断情圣结局！', 0],
  [100021, 5, '7900084', '逍遥谷·小师妹采菇（眼轻双60）', '逍遥谷闲逛', 86, 97, '7900090', '7900084!7900090', '3023001', 'prop:1:0:60:眼功≥60,prop:1:4:60:轻功≥60', '', '【极易踩坑】必选「二、还是去找找看好了」且触发时眼功≥60、轻功≥60才写7900090；不满足则R98自动转欢喜冤家(3032008)断王蓉线！', 0],
  [100021, 6, '3032001', '养成自动·小师妹返家与厨房临别', '养成自动', 98, 98, '3032009', '3032008', '6002123,7900090', '', '3032008', '3年4月中旬(R98)自动触发，必选「一、去说些临别的话吧！」写入终章3032009；选「徒增感伤」或缺前置则写3032008(欢喜冤家)断王蓉线！', 0],

  // 11. 夜叉 (100011 · 特殊红颜)
  [100011, 1, '7800001', '森林初遇·力战黑熊护夜叉', '森林闲逛', 25, 29, '7800003', '7800001!7800003', '', '', '', '【仅5回合超短硬前置！】须战胜黑熊(700001)写7800003，洛阳才出现不伤夜叉分支', 0],
  [100011, 2, '10001001', '洛阳江府寿宴·不伤夜叉', '大地图·洛阳', 30, 30, '10001001', '', '7800003', '', '', '2年2月底洛阳之行必获收集 10001001，否则 R36~49 森林夜叉遇袭不会触发', 0],
  [100011, 3, '7800005', '森林遇袭·救夜叉并应地宫之约', '森林闲逛', 36, 49, '7800009', '7800005!7800009', '10001001', '', '', '须战胜(700002)并必选「一、接受」写7800009；拒绝或战败即断链', 0],
  [100011, 4, '7800011', '养成自动·首次地宫幽会（须去杭州）', '养成自动', 74, 74, '7800024', '7800019;7800011!7800024', '7800009,2111003', '', '7800019', 'R72须选「带我一起去杭州」(2111003)，R74才写7800024；未去杭州则走7800019直接断链！', 0],
  [100011, 5, '7800020', '养成自动·二次地宫幽会（须去成都）', '养成自动', 103, 103, '7800020', '7800019', '7800024,4041007', '', '7800019', 'R101须选「替师父去成都」(4041007)，R103才写7800020；未去成都则R104断链！注：兼走天王线须R126~155森林完成7800027救香儿(勿进沈澜7910027)', 0],
  [100011, 6, '7800033', '养成自动·三次地宫定情与终战', '养成自动', 174, 174, '7800041', '7800033!7800041', '7800020', '', '', '【主线互斥！】必选「一、我不在乎！」并胜(700004，败即GameOver)写7800041；攻略夜叉将阻断龙王线，且CG需配天王线(6014034)结算！', 0],

  // 12. 沈澜 (100033 · 特殊红颜)
  [100033, 1, '2073003', '忘忧谷·怪医试毒五连（习五毒赤焰功）', '忘忧谷闲逛', 46, 68, '2073099', '', '', '', '', 'R46自动中毒后于R46~R68在忘忧谷连续触发5次(2073003→07→2073099)，逾期毒发断链！', 0],
  [100033, 2, '7910001', '森林·七彩蛊王（阻止蓝婷救沈澜）', '森林闲逛', 73, 100, '7910019', '7910008;7910001!7910019', '2073099', 'aff:100058:10:蓝婷好感≥10', '6002112,7910008,ab:12013', '【两大互斥！】①须早于蓝婷紧急求救(6002112/学唯我毒尊12013)触发！②必选救沈澜并胜写7910019（帮蓝婷写7910008拿五毒宝典即永久断沈澜线！）', 0],
  [100033, 3, '7910025', '养成自动·忘忧谷探望沈澜（一）', '养成自动', 110, 110, '7910025', '', '7910019', '', '', '3年6月底(R110)自动触发，写入 7910025', 0],
  [100033, 4, '7910027', '养成自动·忘忧谷再探（阻断天王线！）', '养成自动', 124, 124, '7910042', '', '7910025', '', '', '【路线冲突！】3年9月下旬(R124)自动触发并战夜叉(胜负皆写7910042)；写入7910027后将锁死森林救香儿(9100001/7800027)，不可进天王线！', 0],
  [100033, 5, '7910043', '养成自动·医术70救治沈澜', '养成自动', 145, 145, '7910043', '7910049', '7910042', 'prop:4:3:70:医术≥70', '7910049', '【硬门槛】4年1月底(R145)前医术须≥70！否则跳过并在R152走7910049永久断链！', 0],
  [100033, 6, '7910051', '养成自动·习蛊血神弹→离谷追澜', '养成自动', 162, 171, '7910058', '', '7910043', '', '', 'R162自动7910051→R171自动写入终章标记7910058（盟主线配6014030得盟主黄沙紫衣；朝廷线冲紫兮衣兮）', 0],
  [100033, 7, 'M99000168', '终局大地图·朝廷线豹房抉择（紫兮衣兮）', '终局大地图·朝廷线', 181, 999, 'M99000168', '', '7910058', '', '7900083,M99000169,anyother:7910058', '【独追红线！】朝廷线「紫兮衣兮」(结局17)须未追薇霓(7900083/M99000169)+零其他11位红颜+豹房选①「因为我是个傻蛋」；有其他红颜或选②③④则记黄沙紫衣M99000168', 0],

  // 13. 薇霓公主 (990031 · 特殊红颜)
  [990031, 1, '7900049', '城镇初遇·解围五岳四龙识薇霓', '城镇闲逛', 31, 71, '7900055', '7900049!7900055', '', '', '', '选「一、立刻出手阻止」直接成功得7900055；若选「观望」须名声≥50才得7900055，否则断链！', 0],
  [990031, 2, '7900056', '茶馆再遇·徐子骐同行（立刻查看！）', '茶馆闲逛', 75, 100, '7900058', '7900056!7900058', '7900055', 'aff:100135:50:徐子骐好感≥50', '', '须徐子骐(100135)好感≥50，且必选「二、我立刻去看看」写7900058(战700012胜负皆可)；选「继续闲聊」即断链！', 0],
  [990031, 3, '7900065', '逍遥谷·湖边纸鸢传情', '逍遥谷闲逛', 113, 139, '7900065', '', '7900058', '', '', '推荐选「二、这根本不对」加好感，完成即保留 7900065 前置', 0],
  [990031, 4, '7900070', '城镇·萧遥相助营救薇霓', '城镇闲逛', 160, 171, '7900073', '7900070!7900073', '7900065', 'aff:100098:80:萧遥好感≥80', '', '须萧遥好感≥80并战胜(700013)写7900073；战败即断链', 0],
  [990031, 5, '7900075', '养成自动·告别抉择（跟我走好吗？）', '养成自动', 175, 175, '7900083', '7900079;7900078!7900083', '7900073', '', '7900079', '4年7月底(R175)自动触发，须战胜(700014)且必选「二、跟我走好吗？」写感情标记7900083；选沉默或战败即断链！', 0],
  [990031, 6, 'M99000169', '终局大地图·朝廷线西域使节/乘鹰快婿', '终局大地图·朝廷线', 181, 999, 'M99000169', '', '7900083', '', '', '走大忠/东厂朝廷线（3年9月放丁泓9010101）推进至大漠/豹房写入收集M99000169；注意与沈澜「紫兮衣兮」互斥（有薇霓将覆盖沈澜）', 0],

  // 14. 仙音 (100029 · 特殊红颜)
  [100029, 1, '仙音筹备', '养成筹备·好感100+乐理100+留百鸟朝凤', '养成全程筹备', 1, 180, 'M99000166', '7900047', '', 'aff:100029:100:仙音好感≥100,prop:4:0:100:乐理≥100,item:220382:1:背包留存百鸟朝凤曲', '7900047,anyother:', '【两大死线！】①逍遥谷7900046切勿把百鸟朝凤送任剑南(7900047)导致缺谱！②绝不可完成任何其他13位红颜攻略标记(含夜叉/沈澜/薇霓)，否则告白必被拒！', 0],
  [100029, 2, '6002117', '养成终期·助香儿开启天王线', '养成自动', 176, 176, '6002117', '', '9100005,9009682', '', 'anyother:', '仙音情订任务仅在天王线大地图触发！注意风吹雪终战(9009675)务必选「二、结拜义兄妹」(9009678)而非告白(9009677)，否则触发其他红颜锁死仙音！', 0],
  [100029, 3, 'M99000158', '终局大地图·成都蜀锦→杭州花玖瑟→回报', '终局大地图·天王线', 181, 999, 'M99000161', '', '6002117', '', 'anyother:', '天王线大地图完成成都蜀锦(M99000158)→杭州送花玖瑟(M99000159)→携任天翔过往(M99000157)回报得蜀道难与再生雄鹰曲(M99000161)', 0],
  [100029, 4, 'M99000162', '终局大地图·忘忧谷情订仙音（琴瑟和鸣）', '终局大地图·天王线', 181, 999, 'M99000166', '', 'M99000161', 'aff:100029:100:仙音好感≥100,prop:4:0:100:乐理≥100,item:220382:1:持百鸟朝凤曲', 'anyother:', '满足四条件(好感100+乐理100+百鸟朝凤+M99000161)且零其他13红颜，于忘忧谷触发29981003(对白3-1-3-2)写入收集 M99000166', 0]
];
writeTsv('heroine_events.tsv',
  ['heroineNpcId', 'seq', 'stepId', 'title', 'mode', 'roundStart', 'roundEnd', 'doneFlags', 'failFlags', 'reqFlags', 'reqStats', 'conflictFlags', 'conflictText', 'isOptional'],
  HEROINE_EVENTS);

console.log('\nCodex data pack built successfully in:', OUT_DIR);
