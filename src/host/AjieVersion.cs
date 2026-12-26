// AjieVersion —— 插件 JSON 版本号自动维护（纯文本级，复用 AjieRename 迷你 JSON 树）
// 规则：
//   1) 顶层写 "版本": "1.0.0"（同时兼容读 version / Version），ajie.dll 只读三键，不影响加载；
//   2) 导入 / 新建 / 扫描到没版本的插件 → 自动补 1.0.0，写代码和知识库都不用管；
//   3) 编辑器保存且源码（名称 / xaml / 代码）真有变化 → 自动 patch +1（1.0.0 → 1.0.1）；内容没变不动版本；
//   4) 绝不整文件 JObject.ToString() 重写（CorelDRAW 进程里 Newtonsoft 会 MissingMethodException）。
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace AjieHost
{
    internal static class AjieVersion
    {
        internal const string Initial = "1.0.0";
        private static readonly string[] VerKeys = new string[] { "版本", "version", "Version" };
        private static readonly string[] NameKeys = new string[] { "名称", "name", "Name" };
        private static readonly string[] XamlKeys = new string[] { "xaml代码", "XAML代码", "xaml", "Xaml", "xamlCode", "XamlCode" };
        private static readonly string[] CodeKeys = new string[] { "xaml.cs代码", "XAML.CS代码", "codeBehind", "CodeBehind", "xamlCs", "XamlCs", "xaml.cs" };
        private static DateTime _lastScan = DateTime.MinValue;

        private static AjieRename.Node FindKey(AjieRename.Node obj, string[] keys)
        {
            if (obj == null || obj.Kind != 'o' || obj.Members == null) return null;
            for (int k = 0; k < keys.Length; k++)
            {
                for (int i = 0; i < obj.Members.Count; i++)
                {
                    if (string.Equals(obj.Members[i].Key, keys[k], StringComparison.Ordinal))
                        return obj.Members[i].Value;
                }
            }
            return null;
        }

        private static AjieRename.Member FindMember(AjieRename.Node obj, string[] keys)
        {
            if (obj == null || obj.Kind != 'o' || obj.Members == null) return null;
            for (int k = 0; k < keys.Length; k++)
            {
                for (int i = 0; i < obj.Members.Count; i++)
                {
                    if (string.Equals(obj.Members[i].Key, keys[k], StringComparison.Ordinal))
                        return obj.Members[i];
                }
            }
            return null;
        }

        private static AjieRename.Node PluginObject(AjieRename.Node root)
        {
            if (root == null || root.Kind != 'o') return null;
            AjieRename.Node jd = AjieRename.FindExact(root, "json_data");
            if (jd != null && jd.Kind == 'o' && AjieRename.LooksDirect(jd)) return jd;
            if (AjieRename.LooksDirect(root)) return root;
            return null;
        }

        private static string StrOf(AjieRename.Node n)
        {
            if (n == null || n.Kind != 's') return "";
            return n.Text ?? "";
        }

        /// <summary>读文件顶层版本号；没有返回 ""。</summary>
        internal static string Read(string filePath)
        {
            try
            {
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return "";
                return ReadFromText(File.ReadAllText(filePath, Encoding.UTF8));
            }
            catch { return ""; }
        }

        /// <summary>读 JSON 文本的顶层版本号；没有返回 ""。</summary>
        internal static string ReadFromText(string text)
        {
            try
            {
                AjieRename.Node root = AjieRename.ParseText(text);
                AjieRename.Member m = FindMember(root, VerKeys);
                if (m == null || m.Value == null || m.Value.Kind != 's') return "";
                return (m.Value.Text ?? "").Trim();
            }
            catch { return ""; }
        }

        /// <summary>名称 + xaml + 代码 的内容指纹，用于判断一次保存是否真的改了源码。</summary>
        internal static string ContentKey(string text)
        {
            try
            {
                AjieRename.Node root = AjieRename.ParseText(text);
                AjieRename.Node obj = PluginObject(root);
                if (obj == null) return "";
                string s = StrOf(FindKey(obj, NameKeys)) + "\u0001"
                         + StrOf(FindKey(obj, XamlKeys)) + "\u0001"
                         + StrOf(FindKey(obj, CodeKeys));
                byte[] hash = MD5.Create().ComputeHash(Encoding.UTF8.GetBytes(s));
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
            catch { return ""; }
        }

        /// <summary>patch 位 +1：1.0.0 → 1.0.1；格式不规范则回退到 1.0.0。</summary>
        private static string BumpPatch(string v)
        {
            try
            {
                string s = (v ?? "").Trim();
                if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
                string[] parts = s.Split('.');
                if (parts.Length < 3) return Initial;
                int a, b, c;
                if (!int.TryParse(parts[0], out a) || !int.TryParse(parts[1], out b) || !int.TryParse(parts[2], out c))
                    return Initial;
                return a + "." + b + "." + (c + 1);
            }
            catch { return Initial; }
        }

        /// <summary>纯文本级补版本 / 递增版本，返回 (新文本, 版本号)。不改任何其它键或源码。</summary>
        internal static string ApplyToText(string text, bool bump, out string version)
        {
            version = "";
            try
            {
                AjieRename.Node root = AjieRename.ParseText(text);
                if (root == null || root.Kind != 'o') return text;
                string nl = text.IndexOf("\r\n") >= 0 ? "\r\n" : "\n";
                AjieRename.Member ver = FindMember(root, VerKeys);
                string cur = ver != null && ver.Value != null && ver.Value.Kind == 's' ? (ver.Value.Text ?? "").Trim() : "";
                if (cur.Length > 0 && !bump) { version = cur; return text; }

                string next = cur.Length == 0 ? Initial : BumpPatch(cur);
                List<AjieRename.Edit> edits = new List<AjieRename.Edit>();
                if (ver != null && ver.Value != null)
                {
                    edits.Add(new AjieRename.Edit(ver.Value.Start, ver.Value.End, AjieRename.Quote(next)));
                }
                else
                {
                    AjieRename.Member nm = FindMember(root, NameKeys);
                    if (nm != null && nm.Value != null && root.Members.Count > 0)
                    {
                        int pos = nm.Value.End;
                        string indent = AjieRename.LineIndent(text, nm.Value.Start);
                        edits.Add(new AjieRename.Edit(pos, pos, "," + nl + indent + "\"版本\": " + AjieRename.Quote(next)));
                    }
                    else if (root.Members.Count > 0)
                    {
                        AjieRename.Member last = root.Members[root.Members.Count - 1];
                        int pos = last.Value.End;
                        string indent = AjieRename.LineIndent(text, last.Value.Start);
                        edits.Add(new AjieRename.Edit(pos, pos, "," + nl + indent + "\"版本\": " + AjieRename.Quote(next)));
                    }
                    else
                    {
                        int brace = root.End - 1;
                        edits.Add(new AjieRename.Edit(brace, brace, "\"版本\": " + AjieRename.Quote(next)));
                    }
                }
                version = next;
                return AjieRename.Apply(text, edits);
            }
            catch { return text; }
        }

        /// <summary>给单个文件补版本（有版本不动）。返回版本号；失败返回 ""。</summary>
        internal static string Ensure(string filePath)
        {
            try
            {
                string text = File.ReadAllText(filePath, Encoding.UTF8);
                string ver;
                string outText = ApplyToText(text, false, out ver);
                if (outText == text || ver.Length == 0) return ver;
                return WriteChecked(filePath, outText) ? ver : "";
            }
            catch { return ""; }
        }

        /// <summary>扫 orc\ai 给漏掉版本号的插件补齐（有版本一律不动，不改白名单不触发 Rebuild）。</summary>
        internal static void EnsureAll(string dir)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                if ((DateTime.Now - _lastScan).TotalSeconds < 5.0) return;   // 节流，避免重复扫盘
                _lastScan = DateTime.Now;
                string[] files = Directory.GetFiles(dir, "*.json", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < files.Length; i++)
                {
                    try { Ensure(files[i]); }
                    catch { }
                }
            }
            catch { }
        }

        private static bool WriteChecked(string filePath, string outText)
        {
            string tmp = filePath + ".ver-" + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                // 纯文本校验（不依赖反射 / ajie.dll）：JSON 可解析、插件三键仍在、版本键已存在
                AjieRename.Node root = AjieRename.ParseText(outText);
                AjieRename.Node obj = PluginObject(root);
                if (obj == null || FindKey(obj, NameKeys) == null || FindKey(obj, XamlKeys) == null || FindKey(obj, CodeKeys) == null)
                    return false;
                if (ReadFromText(outText).Length == 0) return false;
                File.WriteAllText(tmp, outText, new UTF8Encoding(false));
                try { File.Replace(tmp, filePath, null, true); }
                catch { File.Copy(tmp, filePath, true); }
                return true;
            }
            catch { return false; }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }
    }
}
