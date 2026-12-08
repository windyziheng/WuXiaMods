// Names.cs - 原版 DevelopBtnData 行动目录（显示名/分类/原版消耗）。
// 来源：活体 `call Game ExtractTextFile DevelopBtnData` 提取的原版表 xRemark/iPhy/iBtnType 列
// （证据 analysis\vanilla-costs.txt，2026-12-08，游戏 v1.0.3.1，全部数据 Mod 停用）。
// 繁→简转换仅用于显示；引擎按节点实例工作，不依赖本表（数据 Mod 新增行同样可调）。
using System.Collections.Generic;

namespace PhysicalTune
{
    public static class Names
    {
        public sealed class Entry
        {
            public int Id;
            public string Cat;
            public string Name;
            public int Vanilla;
            public Entry(int id, string cat, string name, int vanilla)
            { Id = id; Cat = cat; Name = name; Vanilla = vanilla; }
        }

        // 顺序 = F9 配置面板顺序（按分类分组）。商店 80009 与纯菜单按钮 80001-80006/80008 不列入。
        public static readonly Entry[] Catalog =
        {
            new Entry(10001, "daza", "打扫", 2),
            new Entry(10002, "daza", "挑水", 2),
            new Entry(10003, "daza", "砍柴", 2),
            new Entry(10004, "daza", "洗衣", 2),
            new Entry(10005, "daza", "泡茶", 2),
            new Entry(10006, "daza", "磨墨", 2),
            new Entry(20001, "basic", "眼功", 5),
            new Entry(20002, "basic", "耳功", 5),
            new Entry(20003, "basic", "软功", 5),
            new Entry(20004, "basic", "硬功", 5),
            new Entry(20005, "basic", "轻功", 5),
            new Entry(20006, "basic", "内功", 5),
            new Entry(30001, "wander", "逍遥谷", 6),
            new Entry(30002, "wander", "森林", 6),
            new Entry(30003, "wander", "湖畔", 6),
            new Entry(30004, "wander", "忘忧谷", 6),
            new Entry(30005, "wander", "城镇", 6),
            new Entry(30006, "wander", "市集", 6),
            new Entry(30007, "wander", "酒馆", 6),
            new Entry(30008, "wander", "茶馆", 6),
            new Entry(30009, "wander", "格斗场", 6),
            new Entry(40001, "output", "挖矿", 3),
            new Entry(40002, "output", "打猎", 3),
            new Entry(40003, "output", "钓鱼", 3),
            new Entry(40004, "output", "采药", 3),
            new Entry(40005, "output", "炼丹", 3),
            new Entry(40006, "output", "打铁", 3),
            new Entry(40007, "output", "捉毒", 3),
            new Entry(40008, "output", "下厨", 3),
            new Entry(40009, "output", "花卉", 3),
            new Entry(50001, "art", "乐理", 3),
            new Entry(50002, "art", "棋艺", 3),
            new Entry(50003, "art", "毒术", 3),
            new Entry(50004, "art", "医术", 3),
            new Entry(50005, "art", "绘画", 3),
            new Entry(50006, "art", "书法", 3),
            new Entry(50007, "art", "酒艺", 3),
            new Entry(50008, "art", "花卉", 3),
            new Entry(60001, "neigong", "逍遥心法", 5),
            new Entry(60002, "neigong", "日月神功", 5),
            new Entry(60003, "neigong", "东方宝典", 5),
            new Entry(60004, "neigong", "残花宝鉴", 5),
            new Entry(60005, "neigong", "河洛苍龙录", 5),
            new Entry(60006, "neigong", "金雁功", 5),
            new Entry(60007, "neigong", "虎啸功", 5),
            new Entry(60008, "neigong", "五毒赤焰功", 5),
            new Entry(60009, "neigong", "禅宗莲华功", 5),
            new Entry(60010, "neigong", "小无相功", 5),
            new Entry(60011, "neigong", "北冥神功", 5),
            new Entry(60012, "neigong", "洗髓经", 5),
            new Entry(60013, "neigong", "凌波微步", 5),
            new Entry(60014, "neigong", "九阳神功", 5),
            new Entry(70001, "routine", "拳掌", 5),
            new Entry(70002, "routine", "指爪", 5),
            new Entry(70003, "routine", "腿法", 5),
            new Entry(70004, "routine", "剑法", 5),
            new Entry(70005, "routine", "刀法", 5),
            new Entry(70006, "routine", "棍法", 5),
            new Entry(70007, "routine", "短柄", 5),
            new Entry(70008, "routine", "暗器", 5),
            new Entry(70009, "routine", "琴功", 5),
            new Entry(70014, "routine", "双武", 5),
            new Entry(80007, "relay", "驿站", 4),
        };

        public static readonly Dictionary<string, string> CatNames = new Dictionary<string, string>
        {
            { "daza", "打杂" }, { "basic", "基本功" }, { "wander", "闲逛" },
            { "output", "生产" }, { "art", "技艺" }, { "neigong", "内功" },
            { "routine", "武艺" }, { "relay", "驿站" }, { "store", "商店" }, { "other", "其他" },
        };

        static readonly Dictionary<int, Entry> byId = BuildIndex();
        static Dictionary<int, Entry> BuildIndex()
        {
            Dictionary<int, Entry> d = new Dictionary<int, Entry>();
            foreach (Entry e in Catalog) d[e.Id] = e;
            return d;
        }

        public static Entry Find(int id)
        {
            Entry e;
            return byId.TryGetValue(id, out e) ? e : null;
        }

        public static string Display(int id)
        {
            Entry e = Find(id);
            if (e == null) return "ID" + id;
            string cat;
            CatNames.TryGetValue(e.Cat, out cat);
            return (cat ?? e.Cat) + "·" + e.Name;
        }
    }
}
