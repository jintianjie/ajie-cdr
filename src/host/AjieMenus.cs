// AjieMenus —— 二级菜单 + 工具栏顺序配置（orc\ajie-menus.json）
// 2026-12-21（v1.14）
//   {"Order": ["a.json", ...],                    ← 工具栏 / 设置列表的显示顺序（设置窗拖拽排序产生）
//    "Menus": [{"Name": "常用", "Items": ["a.json", "b.json"]}]}   ← 手动添加的二级菜单
// 只读写 orc\ajie-menus.json，读不到/坏文件 → 空配置（不抛异常）；复用 AjieRename 的迷你 JSON 解析器
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AjieHost
{
    internal sealed class ToolMenu
    {
        public string Name = "";
        public List<string> Items = new List<string>();   // 插件文件名（不含路径）
    }

    internal sealed class ToolbarConfig
    {
        public List<string> Order = new List<string>();
        public List<ToolMenu> Menus = new List<ToolMenu>();
    }

    internal static class AjieMenus
    {
        private const string FileName = "ajie-menus.json";

        internal static string FilePath
        {
            get
            {
                try
                {
                    string orc = AjieBridge.OrcDir;
                    if (string.IsNullOrEmpty(orc)) return "";
                    return Path.Combine(orc, FileName);
                }
                catch { return ""; }
            }
        }

        internal static bool HasItem(ToolMenu m, string file)
        {
            if (m == null || file == null) return false;
            for (int i = 0; i < m.Items.Count; i++)
            {
                if (string.Equals(m.Items[i], file, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        internal static bool InAnyMenu(ToolbarConfig cfg, string file)
        {
            if (cfg == null || file == null) return false;
            for (int i = 0; i < cfg.Menus.Count; i++)
            {
                if (HasItem(cfg.Menus[i], file)) return true;
            }
            return false;
        }

        internal static string MenuNameOf(ToolbarConfig cfg, string file)
        {
            if (cfg == null || file == null) return null;
            for (int i = 0; i < cfg.Menus.Count; i++)
            {
                if (HasItem(cfg.Menus[i], file)) return cfg.Menus[i].Name;
            }
            return null;
        }

        /// <summary>按 Order 排插件（Order 里没写的 / 已删的，按原顺序接在后面）。</summary>
        internal static List<PluginInfo> ApplyOrder(List<PluginInfo> list, List<string> order)
        {
            if (list == null) return new List<PluginInfo>();
            if (order == null || order.Count == 0) return list;
            List<PluginInfo> res = new List<PluginInfo>(list.Count);
            bool[] used = new bool[list.Count];
            for (int i = 0; i < order.Count; i++)
            {
                string f = order[i];
                if (string.IsNullOrEmpty(f)) continue;
                for (int k = 0; k < list.Count; k++)
                {
                    if (used[k]) continue;
                    if (string.Equals(list[k].File, f, StringComparison.OrdinalIgnoreCase))
                    {
                        res.Add(list[k]);
                        used[k] = true;
                        break;
                    }
                }
            }
            for (int k = 0; k < list.Count; k++) if (!used[k]) res.Add(list[k]);
            return res;
        }

        internal static ToolbarConfig Load()
        {
            ToolbarConfig cfg = new ToolbarConfig();
            try
            {
                string p = FilePath;
                if (p.Length == 0 || !File.Exists(p)) return cfg;
                string text = File.ReadAllText(p, Encoding.UTF8);
                AjieRename.Node root = AjieRename.ParseText(text);
                if (root == null || root.Kind != 'o') return cfg;

                AjieRename.Node ord = AjieRename.FindExact(root, "Order");
                if (ord != null && ord.Kind == 'a')
                {
                    for (int i = 0; i < ord.Members.Count; i++)
                    {
                        AjieRename.Node v = ord.Members[i].Value;
                        if (v != null && v.Kind == 's' && !string.IsNullOrEmpty(v.Text)) cfg.Order.Add(v.Text);
                    }
                }
                AjieRename.Node ms = AjieRename.FindExact(root, "Menus");
                if (ms != null && ms.Kind == 'a')
                {
                    for (int i = 0; i < ms.Members.Count; i++)
                    {
                        AjieRename.Node mo = ms.Members[i].Value;
                        if (mo == null || mo.Kind != 'o') continue;
                        ToolMenu m = new ToolMenu();
                        AjieRename.Node nm = AjieRename.FindExact(mo, "Name");
                        if (nm != null && nm.Kind == 's' && nm.Text != null) m.Name = nm.Text.Trim();
                        AjieRename.Node it = AjieRename.FindExact(mo, "Items");
                        if (it != null && it.Kind == 'a')
                        {
                            for (int k = 0; k < it.Members.Count; k++)
                            {
                                AjieRename.Node v = it.Members[k].Value;
                                if (v != null && v.Kind == 's' && !string.IsNullOrEmpty(v.Text) && !HasItem(m, v.Text))
                                    m.Items.Add(v.Text);
                            }
                        }
                        if (m.Name.Length > 0) cfg.Menus.Add(m);
                    }
                }
            }
            catch (Exception ex)
            {
                try { AjieBridge.LogError("读取二级菜单配置失败", ex.Message, ex.ToString()); } catch { }
            }
            return cfg;
        }

        internal static bool Save(ToolbarConfig cfg, out string error)
        {
            error = "";
            try
            {
                string p = FilePath;
                if (p.Length == 0) { error = "找不到 orc 目录。"; return false; }
                if (cfg == null) cfg = new ToolbarConfig();

                StringBuilder sb = new StringBuilder();
                sb.Append("{\r\n");
                sb.Append("  \"Order\": [");
                for (int i = 0; i < cfg.Order.Count; i++)
                {
                    sb.Append(i == 0 ? "\r\n    " : ",\r\n    ");
                    sb.Append(AjieRename.Quote(cfg.Order[i] ?? ""));
                }
                sb.Append(cfg.Order.Count == 0 ? "]" : "\r\n  ]");
                sb.Append(",\r\n  \"Menus\": [");
                for (int m = 0; m < cfg.Menus.Count; m++)
                {
                    ToolMenu mm = cfg.Menus[m];
                    sb.Append(m == 0 ? "\r\n    {" : ",\r\n    {");
                    sb.Append("\r\n      \"Name\": " + AjieRename.Quote(mm.Name ?? ""));
                    sb.Append(",\r\n      \"Items\": [");
                    for (int k = 0; k < mm.Items.Count; k++)
                    {
                        sb.Append(k == 0 ? "\r\n        " : ",\r\n        ");
                        sb.Append(AjieRename.Quote(mm.Items[k] ?? ""));
                    }
                    sb.Append(mm.Items.Count == 0 ? "]" : "\r\n      ]");
                    sb.Append("\r\n    }");
                }
                sb.Append(cfg.Menus.Count == 0 ? "]" : "\r\n  ]");
                sb.Append("\r\n}\r\n");

                string dir = Path.GetDirectoryName(p);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = p + ".tmp_" + Guid.NewGuid().ToString("N");
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                try
                {
                    try
                    {
                        if (File.Exists(p)) File.Replace(tmp, p, null, true);
                        else File.Move(tmp, p);
                    }
                    catch
                    {
                        File.Copy(tmp, p, true);   // 兜底：目标被占用时用复制覆盖
                    }
                    return true;
                }
                finally
                {
                    // 无论成功失败都清理临时文件（原来 Copy 抛异常时会残留 .tmp_xxx）
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}