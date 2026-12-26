// AjieRename —— 不依赖 Newtonsoft 的「插件改名」（纯文本级 JSON 改写）
// 背景：在 CorelDRAW 进程里调ajie TryRenamePluginFile 时，JToken.ToString(Formatting) 报 MissingMethodException
//       （13.0.0.0 的 dll 明明有这个重载）→ 改成自己解析/改写 JSON，逻辑照ajie 1.43 的：
//   1) 顶层有 json_data(对象) → 改它的 名称/name
//   2) 顶层本身就是插件对象（名称+ xaml + 代码 三键）→ 改顶层 名称/name
//   3) content / json_code / text 如果是字符串且里面是插件 JSON → 里层改名后再写回字符串
//   4) 改完用ajie的 TryReadPluginMetadata 再校验一次（只走 JObject.Parse，不走 ToString(Formatting)），名称必须一致
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AjieHost
{
    internal static class AjieRename
    {
        // ───────── 迷你 JSON 树（带原文位置，方便「外科手术」式替换）─────────
        internal sealed class Node
        {
            public char Kind;                 // o=对象 a=数组 s=字符串 n=数字 b=布尔 z=null
            public int Start = -1, End = -1;  // 值在原文里的 [Start, End)
            public string Text;               // 字符串=反转义后的内容；数字/布尔=原文
            public List<Member> Members;
        }
        internal sealed class Member
        {
            public string Key;
            public Node Value;
        }
        internal sealed class Edit
        {
            public int Start, End;
            public string NewText;
            public Edit(int s, int e, string t) { Start = s; End = e; NewText = t; }
        }

        // ───────── 入口 ─────────
        internal static bool RenamePlugin(string filePath, string newName, out string error)
        {
            error = "";
            try
            {
                if (newName == null) { error = "新名称为空。"; return false; }
                newName = newName.Trim();
                if (newName.Length == 0) { error = "插件名称不能为空。"; return false; }
                if (newName.Length > 80) { error = "插件名称不能超过 80 个字符。"; return false; }

                string text = File.ReadAllText(filePath, Encoding.UTF8);
                List<Edit> edits = new List<Edit>();

                Node root = ParseText(text);
                if (root == null || root.Kind != 'o') { error = "JSON 根节点不是对象。"; return false; }

                bool flag = false;

                Node jd = FindExact(root, "json_data");
                if (jd != null && jd.Kind == 'o')
                {
                    SetName(text, jd, newName, edits);
                    flag = true;
                }
                if (LooksDirect(root))
                {
                    SetName(text, root, newName, edits);
                    flag = true;
                }

                string[] holders = new string[] { "content", "json_code", "text" };
                for (int k = 0; k < holders.Length; k++)
                {
                    Node t = FindExact(root, holders[k]);
                    if (t == null || t.Kind != 's') continue;
                    Node inner;
                    try { inner = ParseText(t.Text); } catch { continue; }
                    if (inner == null || inner.Kind != 'o' || !LooksDirect(inner)) continue;

                    List<Edit> innerEdits = new List<Edit>();
                    SetName(t.Text, inner, newName, innerEdits);
                    string newInner = Apply(t.Text, innerEdits);
                    edits.Add(new Edit(t.Start, t.End, Quote(newInner)));
                    flag = true;
                }

                if (!flag) { error = "JSON 中没有找到可修改的插件名称字段。"; return false; }

                string outText = Apply(text, edits);
                // 先校验临时文件，通过才动原文件（校验不过原文件一个字节都不动）
                string tmp = filePath + ".rename-" + Guid.NewGuid().ToString("N") + ".tmp";
                string name2, verr;
                try
                {
                    File.WriteAllText(tmp, outText, new UTF8Encoding(false));
                    if (!AjieBridge.Validate(tmp, out name2, out verr))
                    {
                        error = "改名后的插件校验失败（原文件没有改动）：" + verr;
                        return false;
                    }
                    if (!string.Equals(name2, newName, StringComparison.Ordinal))
                    {
                        error = "插件名称写入后校验不一致（原文件没有改动）。";
                        return false;
                    }
                    try { File.Replace(tmp, filePath, null, true); }
                    catch { File.Copy(tmp, filePath, true); }
                }
                finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        // ───────── 改名逻辑（照ajie SetPluginObjectName）─────────
        private static void SetName(string text, Node obj, string newName, List<Edit> edits)
        {
            Member hit = null;
            for (int i = 0; i < obj.Members.Count; i++)
            {
                Member m = obj.Members[i];
                if (m.Key == "名称" || string.Equals(m.Key, "name", StringComparison.OrdinalIgnoreCase)) { hit = m; break; }
            }
            if (hit != null)
            {
                edits.Add(new Edit(hit.Value.Start, hit.Value.End, Quote(newName)));
                return;
            }
            // 没找到 → 给对象末尾补一个 "名称"
            int brace = obj.End - 1;                       // '}' 的位置
            if (obj.Members.Count == 0)
            {
                edits.Add(new Edit(brace, brace, "\"名称\": " + Quote(newName)));
                return;
            }
            Member last = obj.Members[obj.Members.Count - 1];
            int pos = last.Value.End;
            // 用最后一个成员所在行的缩进
            string indent = LineIndent(text, last.Value.Start);
            edits.Add(new Edit(pos, pos, ",\r\n" + indent + "\"名称\": " + Quote(newName)));
        }

        internal static string LineIndent(string text, int idx)
        {
            int ls = text.LastIndexOf('\n', Math.Max(0, idx - 1));
            int i = ls + 1;
            StringBuilder sb = new StringBuilder();
            while (i < text.Length && (text[i] == ' ' || text[i] == '\t')) { sb.Append(text[i]); i++; }
            return sb.ToString();
        }

        internal static bool LooksDirect(Node obj)
        {
            if (obj == null || obj.Kind != 'o') return false;
            bool n = FindExact(obj, "名称") != null || FindExact(obj, "name") != null || FindExact(obj, "Name") != null;
            bool x = FindExact(obj, "xaml代码") != null || FindExact(obj, "xaml") != null || FindExact(obj, "Xaml") != null;
            bool c = FindExact(obj, "xaml.cs代码") != null || FindExact(obj, "codeBehind") != null || FindExact(obj, "CodeBehind") != null;
            return n && x && c;
        }

        internal static Node FindExact(Node obj, string key)
        {
            if (obj == null || obj.Kind != 'o' || obj.Members == null) return null;
            for (int i = 0; i < obj.Members.Count; i++)
            {
                if (string.Equals(obj.Members[i].Key, key, StringComparison.Ordinal)) return obj.Members[i].Value;
            }
            return null;
        }

        internal static string Apply(string text, List<Edit> edits)
        {
            if (edits == null || edits.Count == 0) return text;
            List<Edit> sorted = new List<Edit>(edits);
            sorted.Sort(delegate(Edit a, Edit b) { return b.Start.CompareTo(a.Start); });
            string s = text;
            for (int i = 0; i < sorted.Count; i++)
            {
                Edit e = sorted[i];
                s = s.Substring(0, e.Start) + e.NewText + s.Substring(e.End);
            }
            return s;
        }

        // ───────── 字符串转义 ─────────
        internal static string Quote(string s)
        {
            StringBuilder sb = new StringBuilder(s.Length + 8);
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c == '\b') sb.Append("\\b");
                else if (c == '\f') sb.Append("\\f");
                else if (c < ' ') sb.Append("\\u" + ((int)c).ToString("x4"));
                else sb.Append(c);
            }
            sb.Append('"');
            return sb.ToString();
        }

        // ───────── 解析器 ─────────
        internal static Node ParseText(string s)
        {
            if (s == null) throw new FormatException("JSON 为空");
            int i = 0;
            if (s.Length > 0 && s[0] == '\uFEFF') i = 1;
            Parser p = new Parser(s);
            p.I = i;
            Node n = p.ParseRoot();
            return n;
        }

        internal sealed class Parser
        {
            public string S;
            public int I;
            public int Depth;
            public Parser(string s) { S = s; I = 0; }
            public Node ParseRoot()
            {
                SkipWs();
                Node n = Value();
                SkipWs();
                // 允许后面有空白/BOM
                while (I < S.Length && char.IsWhiteSpace(S[I])) I++;
                if (I != S.Length) throw new FormatException("JSON 末尾有多余内容 @ " + I);
                return n;
            }
            public void SkipWs()
            {
                while (I < S.Length)
                {
                    char c = S[I];
                    if (c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\uFEFF') I++;
                    else break;
                }
            }
            public Node Value()
            {
                SkipWs();
                if (I >= S.Length) throw new FormatException("JSON 提前结束");
                char c = S[I];
                if (c == '{') return Obj();
                if (c == '[') return Arr();
                if (c == '"')
                {
                    int st = I;
                    string v = Str();
                    Node n = new Node();
                    n.Kind = 's'; n.Text = v; n.Start = st; n.End = I;
                    return n;
                }
                if (c == 't' || c == 'f')
                {
                    int st = I;
                    if (string.CompareOrdinal(S, I, "true", 0, 4) == 0) { I += 4; }
                    else if (string.CompareOrdinal(S, I, "false", 0, 5) == 0) { I += 5; }
                    else throw new FormatException("非法字面量 @ " + I);
                    Node n = new Node();
                    n.Kind = 'b'; n.Text = S.Substring(st, I - st); n.Start = st; n.End = I;
                    return n;
                }
                if (c == 'n')
                {
                    if (string.CompareOrdinal(S, I, "null", 0, 4) != 0) throw new FormatException("非法字面量 @ " + I);
                    int st = I; I += 4;
                    Node n = new Node();
                    n.Kind = 'z'; n.Text = "null"; n.Start = st; n.End = I;
                    return n;
                }
                // 数字
                int s0 = I;
                while (I < S.Length && "+-0123456789.eE".IndexOf(S[I]) >= 0) I++;
                if (I == s0) throw new FormatException("非法字符 @ " + I);
                Node num = new Node();
                num.Kind = 'n'; num.Text = S.Substring(s0, I - s0); num.Start = s0; num.End = I;
                return num;
            }
            public Node Obj()
            {
                if (Depth >= 128) throw new FormatException("JSON 嵌套太深（超过 128 层）");
                Depth++;
                int st = I; I++;   // '{'
                Node n = new Node();
                n.Kind = 'o'; n.Members = new List<Member>(); n.Start = st;
                SkipWs();
                if (I < S.Length && S[I] == '}') { I++; n.End = I; Depth--; return n; }
                while (true)
                {
                    SkipWs();
                    if (I >= S.Length || S[I] != '"') throw new FormatException("对象键不是字符串 @ " + I);
                    string key = Str();
                    SkipWs();
                    if (I >= S.Length || S[I] != ':') throw new FormatException("缺少冒号 @ " + I);
                    I++;
                    Node v = Value();
                    Member m = new Member();
                    m.Key = key; m.Value = v;
                    n.Members.Add(m);
                    SkipWs();
                    if (I < S.Length && S[I] == ',') { I++; continue; }
                    if (I < S.Length && S[I] == '}') { I++; break; }
                    throw new FormatException("对象语法错误 @ " + I);
                }
                n.End = I;
                Depth--;
                return n;
            }
            public Node Arr()
            {
                if (Depth >= 128) throw new FormatException("JSON 嵌套太深（超过 128 层）");
                Depth++;
                int st = I; I++;   // '['
                Node n = new Node();
                n.Kind = 'a'; n.Members = new List<Member>(); n.Start = st;
                SkipWs();
                if (I < S.Length && S[I] == ']') { I++; n.End = I; Depth--; return n; }
                while (true)
                {
                    Node v = Value();
                    n.Members.Add(new Member());   // 数组元素用 Members 存（Key=null，Value=v）
                    n.Members[n.Members.Count - 1].Value = v;
                    SkipWs();
                    if (I < S.Length && S[I] == ',') { I++; continue; }
                    if (I < S.Length && S[I] == ']') { I++; break; }
                    throw new FormatException("数组语法错误 @ " + I);
                }
                n.End = I;
                Depth--;
                return n;
            }
            public string Str()
            {
                // 假设 S[I] == '"'
                int st = I; I++;
                StringBuilder sb = new StringBuilder();
                while (I < S.Length)
                {
                    char c = S[I];
                    if (c == '"') { I++; return sb.ToString(); }
                    if (c == '\\')
                    {
                        I++;
                        if (I >= S.Length) throw new FormatException("字符串转义未完");
                        char e = S[I];
                        if (e == '"') sb.Append('"');
                        else if (e == '\\') sb.Append('\\');
                        else if (e == '/') sb.Append('/');
                        else if (e == 'b') sb.Append('\b');
                        else if (e == 'f') sb.Append('\f');
                        else if (e == 'n') sb.Append('\n');
                        else if (e == 'r') sb.Append('\r');
                        else if (e == 't') sb.Append('\t');
                        else if (e == 'u')
                        {
                            if (I + 4 >= S.Length) throw new FormatException("\\u 转义不完整");
                            string hex = S.Substring(I + 1, 4);
                            int code = int.Parse(hex, System.Globalization.NumberStyles.HexNumber);
                            sb.Append((char)code);
                            I += 4;
                        }
                        else throw new FormatException("未知转义 \\" + e);
                        I++;
                        continue;
                    }
                    sb.Append(c);
                    I++;
                }
                throw new FormatException("字符串未闭合（起始 " + st + "）");
            }
        }
    }
}