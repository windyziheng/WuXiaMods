// Toast.cs - 屏幕提示（最小 NGUI 构件）：顶部居中标签，~2s 后销毁，新提示替换旧提示。
//
// 深度取当前 UIRoot UIPanel 最大 widget 深度 +20（ModManager 同款算法），保证盖过游戏 UI。
// 字体用游戏自带 ChnieseFont（游戏内拼写如此）。不引入 UiKit 面板。
using System;
using System.Collections.Generic;
using UnityEngine;
using WuxiaMod;

namespace QuickSave
{
    public static class Toast
    {
        public enum Kind { Ok, Fail, Info }

        class Item
        {
            public GameObject Go;
            public float DieAt;
        }

        static readonly List<Item> items = new List<Item>();
        const float Life = 2.2f;

        public static void Show(string text, Kind kind)
        {
            if (!Config.Toast) return;
            try
            {
                GameObject uiRoot = GameObject.Find("UI Root");
                if (uiRoot == null) return;
                object font = Ngui.FindUIFont("ChnieseFont");
                if (font == null) return;

                // 替换旧提示，避免堆叠
                ClearAll();

                Color c = kind == Kind.Ok ? new Color(0.55f, 0.95f, 0.55f)
                        : kind == Kind.Fail ? new Color(1f, 0.45f, 0.4f)
                        : new Color(0.85f, 0.87f, 0.8f);

                GameObject go = Ngui.Node("QuickSaveToast", uiRoot.transform, new Vector3(0f, 400f, 0f));
                object label = Ngui.Label(go, font, text, 30, c, MaxWidgetDepth(uiRoot) + 20,
                                          "Center", "Center", false, 0);
                if (label == null) { UnityEngine.Object.Destroy(go); return; }
                items.Add(new Item { Go = go, DieAt = Time.realtimeSinceStartup + Life });
            }
            catch (Exception e) { Errors.Record("toast", e); }
        }

        public static void Tick()
        {
            if (items.Count == 0) return;
            float now = Time.realtimeSinceStartup;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (items[i].Go == null || now >= items[i].DieAt)
                {
                    if (items[i].Go != null) UnityEngine.Object.Destroy(items[i].Go);
                    items.RemoveAt(i);
                }
            }
        }

        static void ClearAll()
        {
            foreach (Item it in items)
                if (it.Go != null) UnityEngine.Object.Destroy(it.Go);
            items.Clear();
        }

        // 游戏所有表单共用 UIRoot 上一个 UIPanel，按 widget 深度排序；取最大值保证提示在最上层。
        static int MaxWidgetDepth(GameObject uiRoot)
        {
            int max = 0;
            try
            {
                Type pt = Ngui.T("UIPanel");
                if (pt == null) return 40;
                Component rp = uiRoot.GetComponent(pt);
                System.Collections.IEnumerable ws = rp != null ? Ngui.Get(rp, "widgets") as System.Collections.IEnumerable : null;
                if (ws != null)
                    foreach (object w in ws)
                    {
                        object d = Ngui.Get(w, "mDepth");
                        if (d is int && (int)d > max) max = (int)d;
                    }
            }
            catch { }
            return max > 0 ? max : 40;
        }
    }
}
