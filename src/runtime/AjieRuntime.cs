// QkRuntime —— 自研复刻版「秋裤 AI 插件运行时」（替代原秋裤 ajie.dll 中我们用到的那些成员）
// 2026-12-20 ｜ 不复用秋裤的任何程序集：按反编译学习所得的行为重写
// 对外的占位成员（QkAsmHost 反射调用 / 插件源码里引用）与原 ajie.dll 同名同签名：
//   ajie.IAiPluginBehavior · ajie.AiPluginContext · ajie.AIPluginDefinition
//   ajie.AIPluginCatalog { DirectoryPath, Load(), NotifyChanged(), Changed }
//   ajie.AIPluginRuntime { TryReadPluginMetadata, TryReadPluginFile, TryRunPlugin, TryCompileBehavior, TryRunCompiledPlugin }
//   ajie.AIPluginLauncher { GetNativeOwner, RunAsync }
//   ajie.AssemblyMenuSelection { Read, Save, LoadVisible }
//   ajie.allClass1.setApp
// 编译：csc.exe (.NET 4.x 的 C# 5 编译器) -target:library -out:ajie.dll ...
using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Dynamic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Runtime.Serialization;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Xml.Linq;
using Microsoft.CSharp;
using Microsoft.CSharp.RuntimeBinder;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

[assembly: AssemblyTitle("ajie runtime (rebuilt)")]
[assembly: AssemblyVersion("1.43.0.0")]
[assembly: AssemblyFileVersion("1.43.0.0")]

namespace ajie
{
    // ===== 插件契约 =====

    public interface IAiPluginBehavior
    {
        void Attach(AiPluginContext context);
    }

    /// <summary>秋裤原版这里是个 internal 类、字段类型是 Corel.Interop.VGCore.Application；
    /// 我们改成 object：宿主本来就 object 传进来，插件也是 dynamic 取，少一层对 Corel 互操作程序集的依赖。</summary>
    public sealed class allClass1
    {
        public static object setApp;
    }

    public sealed class AiPluginContext
    {
        public string Name { get; private set; }
        public Window Window { get; private set; }
        public string SourceFile { get; private set; }

        public object CorelApp { get { return allClass1.setApp; } }

        public AiPluginContext(string name, Window window, string sourceFile)
        {
            Name = name;
            Window = window;
            SourceFile = sourceFile;
        }

        public T Find<T>(string name) where T : class
        {
            if (Window == null || string.IsNullOrWhiteSpace(name))
            {
                return null;
            }
            T r = Window.FindName(name) as T;
            if (r != null)
            {
                return r;
            }
            return FindByName(Window, name) as T;
        }

        public void Close()
        {
            if (Window != null)
            {
                Window.Close();
            }
        }

        private static object FindByName(DependencyObject root, string name)
        {
            if (root == null)
            {
                return null;
            }
            FrameworkElement fe = root as FrameworkElement;
            if (fe != null && fe.Name == name)
            {
                return fe;
            }
            int n = 0;
            try { n = VisualTreeHelper.GetChildrenCount(root); }
            catch { n = 0; }
            for (int i = 0; i < n; i++)
            {
                object o = FindByName(VisualTreeHelper.GetChild(root, i), name);
                if (o != null)
                {
                    return o;
                }
            }
            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                DependencyObject d = child as DependencyObject;
                if (d != null)
                {
                    object o2 = FindByName(d, name);
                    if (o2 != null)
                    {
                        return o2;
                    }
                }
            }
            return null;
        }
    }

    public sealed class AIPluginDefinition
    {
        public string Name { get; set; }
        public string Xaml { get; set; }
        public string CodeBehind { get; set; }
        public string FilePath { get; set; }
    }

    // ===== 路径 =====

    internal static class AppPaths
    {
        public static string BaseDir
        {
            get
            {
                string d = null;
                try { d = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location); } catch { }
                if (!string.IsNullOrEmpty(d))
                {
                    return d;
                }
                return AppDomain.CurrentDomain.BaseDirectory;
            }
        }

        public static string WorkingDir
        {
            get { return Path.Combine(BaseDir, "orc"); }
        }

        public static string PathInOrc(params string[] parts)
        {
            string t = WorkingDir;
            if (parts != null)
            {
                for (int i = 0; i < parts.Length; i++)
                {
                    t = Path.Combine(t, parts[i]);
                }
            }
            return t;
        }
    }

    // ===== 插件目录 =====

    public static class AIPluginCatalog
    {
        // 元数据缓存（key=完整路径；按「最后写时间 + 长度」失效）—— 避免每次 Load 都重新解析 11 个大 JSON
        private sealed class MetaEntry
        {
            public DateTime WriteUtc;
            public long Length;
            public AIPluginDefinition Def;
        }
        private static readonly object MetaLock = new object();
        private static readonly Dictionary<string, MetaEntry> MetaCache = new Dictionary<string, MetaEntry>(StringComparer.OrdinalIgnoreCase);

        // 允许「时间戳.json」或「时间戳_插件名.json」（2026-12-25：文件名带插件名，方便在资源管理器里分辨）
        private static readonly Regex InstalledFile =
            new Regex("^\\d{8}_\\d{6}_\\d{6}(?:_[^\\\\/:*?\"<>|]+)?\\.json$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

        public static string DirectoryPath
        {
            get { return AppPaths.PathInOrc("ai"); }
        }

        public static event EventHandler Changed;

        public static void NotifyChanged()
        {
            EventHandler h = Changed;
            if (h != null)
            {
                h(null, EventArgs.Empty);
            }
        }

        public static List<AIPluginDefinition> Load()
        {
            string dir = DirectoryPath;
            Directory.CreateDirectory(dir);
            List<AIPluginDefinition> list = new List<AIPluginDefinition>();
            string[] files = Directory.GetFiles(dir, "*.json");
            Array.Sort(files, delegate(string a, string b)
            {
                return string.CompareOrdinal(Path.GetFileName(b), Path.GetFileName(a));
            });
            for (int i = 0; i < files.Length; i++)
            {
                string p = files[i];
                if (!InstalledFile.IsMatch(Path.GetFileName(p)))
                {
                    continue;
                }
                AIPluginDefinition plugin = LoadOneCached(p);
                if (plugin != null)
                {
                    list.Add(plugin);
                }
            }
            PruneCacheIfNeeded();
            return list;
        }

        private static AIPluginDefinition LoadOneCached(string filePath)
        {
            DateTime wt;
            long len;
            try
            {
                FileInfo fi = new FileInfo(filePath);
                if (!fi.Exists) return null;
                wt = fi.LastWriteTimeUtc;
                len = fi.Length;
            }
            catch { return null; }

            lock (MetaLock)
            {
                MetaEntry hit;
                if (MetaCache.TryGetValue(filePath, out hit) && hit.WriteUtc == wt && hit.Length == len)
                {
                    return hit.Def;
                }
            }

            AIPluginDefinition plugin;
            string err;
            if (!AIPluginRuntime.TryReadPluginMetadata(filePath, out plugin, out err))
            {
                lock (MetaLock) { MetaCache.Remove(filePath); }
                return null;
            }
            lock (MetaLock)
            {
                MetaEntry e = new MetaEntry();
                e.WriteUtc = wt;
                e.Length = len;
                e.Def = plugin;
                MetaCache[filePath] = e;
            }
            return plugin;
        }

        private static void PruneCacheIfNeeded()
        {
            lock (MetaLock)
            {
                if (MetaCache.Count <= 256) return;
                List<string> dead = new List<string>();
                foreach (KeyValuePair<string, MetaEntry> kv in MetaCache)
                {
                    if (!File.Exists(kv.Key)) dead.Add(kv.Key);
                }
                for (int i = 0; i < dead.Count; i++) MetaCache.Remove(dead[i]);
                if (MetaCache.Count > 256) MetaCache.Clear();
            }
        }
    }

    // ===== 读 / 校验 / 编译 / 跑 =====

    public static class AIPluginRuntime
    {
        private static readonly Regex XClassRegex =
            new Regex("\\s+x:Class\\s*=\\s*\"[^\"]*\"", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(2));
        private static readonly Assembly HostAssembly = typeof(IAiPluginBehavior).Assembly;
        private static readonly Dictionary<Window, IAiPluginBehavior> RunningPlugins =
            new Dictionary<Window, IAiPluginBehavior>();

        // 编译缓存：源码 SHA1 -> 已编译出来的 [实现 IAiPluginBehavior 的 Type]
        // 同一份代码第二次运行直接 Activator.CreateInstance（省掉 CodeDom 编译，通常 0.3~2s -> 几 ms）。
        // 注意：缓存命中时 Type 相同 -> 插件类的静态字段跨运行保持（与原版"每次重编译=全新静态"不同；现有插件已确认无影响）。
        private static readonly object CacheLock = new object();
        private static readonly Dictionary<string, Type> CompiledTypes = new Dictionary<string, Type>();
        private const int MaxCompiledTypes = 32;
        // 已编译出来的「插件程序集」集合：宿主用它判断某个异常是不是插件代码抛的（是→弹阿杰错误窗、不崩 CDR）
        private static readonly HashSet<Assembly> PluginAssemblies = new HashSet<Assembly>();
        // 同插件防多开：插件文件完整路径 -> 已打开的窗口（窗口关闭时移除）
        private static readonly Dictionary<string, Window> OpenWindows = new Dictionary<string, Window>(StringComparer.OrdinalIgnoreCase);
        private static string[] _cachedReferences;
        private const long MaxPluginFileBytes = 32L * 1024 * 1024;

        static AIPluginRuntime()
        {
            AppDomain.CurrentDomain.AssemblyResolve += ResolvePluginAssembly;
        }

        // ===== 预检：AI 写插件最常踩的坑（编译前的静态检查） =====

        private static int SkipQuoted(string src, int i)
        {
            // src[i] == '"' 普通字符串 → 返回结束引号之后的位置
            int n = src.Length, j = i + 1;
            while (j < n)
            {
                if (src[j] == '\\') { j += 2; continue; }
                if (src[j] == '"') return j + 1;
                j++;
            }
            return n;
        }

        private static int SkipVerbatim(string src, int i)
        {
            // src[i] == '"' 逐字字符串 @"..." → 结束位置
            int n = src.Length, j = i + 1;
            while (j < n)
            {
                if (src[j] == '"')
                {
                    if (j + 1 < n && src[j + 1] == '"') { j += 2; continue; }
                    return j + 1;
                }
                j++;
            }
            return n;
        }

        /// <summary>把 C# 源码里的字符串字面量、字符字面量、注释抹掉（只留代码骨架）；顺带报「有没有 $ 插值」。</summary>
        private static string StripCode(string src, out bool hasInterp)
        {
            hasInterp = false;
            if (src == null) return "";
            StringBuilder sb = new StringBuilder();
            int i = 0, n = src.Length;
            while (i < n)
            {
                char c = src[i];
                if (c == '/' && i + 1 < n && src[i + 1] == '/')
                {
                    int k = src.IndexOf('\n', i);
                    i = (k < 0) ? n : k + 1;
                    continue;
                }
                if (c == '/' && i + 1 < n && src[i + 1] == '*')
                {
                    int k = src.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    i = (k < 0) ? n : k + 2;
                    continue;
                }
                if (c == '$' && i + 1 < n && src[i + 1] == '"')
                {
                    hasInterp = true;
                    i = SkipQuoted(src, i + 1);
                    sb.Append("\"\"");
                    continue;
                }
                if (c == '@' && i + 2 < n && src[i + 1] == '$' && src[i + 2] == '"')
                {
                    hasInterp = true;
                    i = SkipVerbatim(src, i + 2);
                    sb.Append("\"\"");
                    continue;
                }
                if (c == '$' && i + 2 < n && src[i + 1] == '@' && src[i + 2] == '"')
                {
                    hasInterp = true;
                    i = SkipVerbatim(src, i + 2);
                    sb.Append("\"\"");
                    continue;
                }
                if (c == '@' && i + 1 < n && src[i + 1] == '"')
                {
                    i = SkipVerbatim(src, i + 1);
                    sb.Append("\"\"");
                    continue;
                }
                if (c == '"')
                {
                    i = SkipQuoted(src, i);
                    sb.Append("\"\"");
                    continue;
                }
                if (c == '\'')
                {
                    int j = i + 1;
                    if (j < n && src[j] == '\\') j += 2; else j++;
                    if (j < n && src[j] == '\'') { i = j + 1; sb.Append("''"); continue; }
                    sb.Append(c);
                    i++;
                    continue;
                }
                sb.Append(c);
                i++;
            }
            return sb.ToString();
        }

        private static int CountOf(string s, string sub)
        {
            if (string.IsNullOrEmpty(s) || string.IsNullOrEmpty(sub)) return 0;
            int n = 0, i = 0;
            while (true)
            {
                int k = s.IndexOf(sub, i, StringComparison.Ordinal);
                if (k < 0) break;
                n++; i = k + sub.Length;
            }
            return n;
        }

        /// <summary>预检。返回空串=没问题；否则每行前缀「[阻止]」或「[建议]」。</summary>
        public static string Precheck(string code, string xaml)
        {
            List<string> lines = new List<string>();
            bool hasInterp = false;
            string c = StripCode(code, out hasInterp);
            string x = xaml ?? "";

            // ---- 阻止：一定会出事的写法 ----
            if (hasInterp)
                lines.Add("[阻止] 用了 C# 6 字符串插值 $\"...\"（CodeDom 只支持 C# 5）→ 改成 \"文字\" + 变量");
            if (c.IndexOf("?.", StringComparison.Ordinal) >= 0)
                lines.Add("[阻止] 用了 C# 6 的 ?. 空条件 → 改成 if (x != null) ... ");
            if (c.IndexOf("nameof(", StringComparison.Ordinal) >= 0)
                lines.Add("[阻止] 用了 C# 6 的 nameof( ) → 直接写字符串名字");
            if (Regex.IsMatch(c, @"\bout\s+var\b"))
                lines.Add("[阻止] 用了 C# 7 的 out var → 先声明变量：int n; int.TryParse(s, out n)");

            int nb = CountOf(c, "BeginCommandGroup");
            int ne = CountOf(c, "EndCommandGroup");
            if (nb > ne)
                lines.Add("[阻止] 命令组没配平（Begin " + nb + " 次 / End " + ne + " 次）→ 用 ajie.PluginHost.Attach(context, \"撤销名\", DoWork) 或 PluginHost.On(...)，它会替你 Begin/End + 出错 Undo；若自己写必须 try/finally 里 EndCommandGroup");
            else if (ne > nb)
                lines.Add("[建议] EndCommandGroup 比 Begin 多（" + ne + " / " + nb + "）→ 确认每条分支只走一次");

            if (Regex.IsMatch(c, @"\.Text\.Align\b"))
                lines.Add("[阻止] Text.Align 不存在 → 居中用 shape.CenterX/CenterY；段落对齐用 shape.Text.Story.Alignment = 3");
            if (c.IndexOf("cdrColorType", StringComparison.Ordinal) >= 0)
                lines.Add("[阻止] 不要用 cdrColorType 枚举重载 → 用 app.CreateRGBColor(r,g,b) / app.CreateCMYKColor(c,m,y,k)");
            if (c.IndexOf("cdrAlignType", StringComparison.Ordinal) >= 0)
                lines.Add("[阻止] cdrAlignType 不存在 → 见上（Text.Story.Alignment = 3）");
            if (c.IndexOf("cdrFountainFillBlendType", StringComparison.Ordinal) >= 0)
                lines.Add("[阻止] 渐变第 3 个参数直接写整数 1（不要枚举名）");
            if (c.IndexOf("System.Windows.Forms", StringComparison.Ordinal) >= 0)
                lines.Add("[阻止] 不要用 System.Windows.Forms → 文件对话框用 Microsoft.Win32.OpenFileDialog");

            // ---- XAML ----
            if (x.Length > 0)
            {
                if (x.IndexOf("xmlns:x", StringComparison.Ordinal) < 0)
                    lines.Add("[阻止] XAML 缺 xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"（照抄骨架）");
                if (Regex.IsMatch(x, @"\bx:Class\s*="))
                    lines.Add("[阻止] XAML 不要写 x:Class");
                if (Regex.IsMatch(x, @"\b(Click|Loaded)\s*="))
                    lines.Add("[阻止] XAML 里不要写事件属性（Click= 等）→ 在 C# 里 btn.Click += ...");
                string[] meta = { "btnToggle", "ToggleIcon", "btnClose", "MainContent" };
                for (int i = 0; i < meta.Length; i++)
                {
                    if (x.IndexOf("x:Name=\"" + meta[i] + "\"", StringComparison.Ordinal) < 0)
                        lines.Add("[建议] XAML 缺元控件 x:Name=\"" + meta[i] + "\"（照抄骨架四件套）");
                }
                if (x.IndexOf("Topmost=\"True\"", StringComparison.Ordinal) >= 0)
                    lines.Add("[建议] 去掉 Topmost=\"True\"：它会把你的提示框挡在窗口后面（像卡死）→ 删掉它；窗口被挡时点工具栏插件名可唤回");
            }

            // ---- 建议 ----
            if (c.IndexOf("MessageBox.Show(", StringComparison.Ordinal) >= 0)
                lines.Add("[建议] 用 ajie.Ui.Say(window, \"文字\") / ajie.Ui.Error(window, ex) 代替 MessageBox.Show（它是模态框，会卡住 CorelDRAW）");
            if (c.IndexOf("ShowDialog(", StringComparison.Ordinal) >= 0)
                lines.Add("[建议] ShowDialog 是模态：会禁用 CorelDRAW 主窗 → 用 .Show() 非模态");
            if (Regex.IsMatch(c, @"Range\s*\(\s*1\s*,\s*1\s*\)"))
                lines.Add("[建议] Range(1,1) 是空范围（不是第 1 个字符，.Font 会给默认 Arial）→ 逐字符用 Range(i, i+1)");
            if (c.IndexOf("ExportBitmap", StringComparison.Ordinal) >= 0 && c.IndexOf("IVGDocument", StringComparison.Ordinal) < 0)
                lines.Add("[建议] dynamic 调 ExportBitmap 易报「未能将调用的参数 1 转换」→ 强类型 corel.IVGDocument + 真对象/省略尾部参数 + Finish()");
            bool hasThread = c.IndexOf("ThreadPool", StringComparison.Ordinal) >= 0
                          || c.IndexOf("new Thread", StringComparison.Ordinal) >= 0
                          || c.IndexOf("QueueUserWorkItem", StringComparison.Ordinal) >= 0
                          || c.IndexOf("Task.Run", StringComparison.Ordinal) >= 0;
            if (hasThread && (c.IndexOf(".Find<", StringComparison.Ordinal) >= 0 || c.IndexOf("Find<Button>", StringComparison.Ordinal) >= 0))
                lines.Add("[建议] 用了后台线程又用了 Find<T>：后台线程里别碰界面 → 用 ajie.PluginHost.OnUi(window, delegate { ... }) 封送；后台入口整体 try/catch");
            if (c.IndexOf("while (true)", StringComparison.Ordinal) >= 0)
                lines.Add("[建议] 有 while (true) 循环 → 确认有退出条件，且循环里别卡住 UI 线程");

            if (lines.Count == 0) return "";
            return string.Join(Environment.NewLine, lines.ToArray());
        }

        public static bool TryReadPluginFile(string filePath, bool validateCode, out AIPluginDefinition plugin, out string error)
        {
            if (!TryReadPluginMetadata(filePath, out plugin, out error))
            {
                return false;
            }
            Window window = null;
            try
            {
                if (!TryCreateWindow(plugin, null, out window, out error))
                {
                    return false;
                }
                if (window != null)
                {
                    window.Content = null;
                }
                if (validateCode)
                {
                    string preText = Precheck(plugin.CodeBehind, plugin.Xaml);
                    if (preText.IndexOf("[阻止]", StringComparison.Ordinal) >= 0)
                    {
                        error = "预检没通过（按提示改完再编译）：" + Environment.NewLine + preText;
                        return false;
                    }
                    IAiPluginBehavior _;
                    if (!TryCompileBehavior(plugin.CodeBehind, out _, out error))
                    {
                        return false;
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "JSON 格式错误：" + ex.Message;
                return false;
            }
            finally
            {
                // 校验用的临时窗口用完就关（否则每校验一次就在 Application.Windows 里留一个空窗口）
                if (window != null)
                {
                    try { window.Content = null; window.Close(); } catch { }
                }
            }
        }

        /// <summary>共享读（允许别处正在写这个文件时也能读），自动识别 UTF-8 BOM。</summary>
        private static string ReadAllTextShared(string filePath)
        {
            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (StreamReader sr = new StreamReader(fs, Encoding.UTF8, true))
            {
                return sr.ReadToEnd();
            }
        }

        public static bool TryReadPluginMetadata(string filePath, out AIPluginDefinition plugin, out string error)
        {
            plugin = null;
            error = "";
            try
            {
                if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                {
                    error = "文件不存在。";
                    return false;
                }
                FileInfo fiMeta = new FileInfo(filePath);
                if (fiMeta.Length > MaxPluginFileBytes)
                {
                    error = "插件文件过大（超过 32 MB）。";
                    return false;
                }
                JObject pluginObject;
                if (!TryGetPluginObject(JObject.Parse(ReadAllTextShared(filePath)), out pluginObject, out error))
                {
                    return false;
                }
                AIPluginDefinition def = new AIPluginDefinition();
                def.Name = ReadString(pluginObject, new string[] { "name", "Name", "名称" });
                def.Xaml = ReadString(pluginObject, new string[] { "xaml", "Xaml", "xamlCode", "XamlCode", "xaml代码", "XAML代码" });
                def.CodeBehind = ReadString(pluginObject, new string[] { "codeBehind", "CodeBehind", "xamlCs", "XamlCs", "xaml.cs", "xaml.cs代码", "XAML.CS代码" });
                def.FilePath = filePath;
                plugin = def;
                if (string.IsNullOrWhiteSpace(def.Name))
                {
                    error = "缺少插件名称字段：name 或 名称。";
                    return false;
                }
                if (string.IsNullOrWhiteSpace(def.Xaml))
                {
                    error = "缺少 XAML 字段：xaml 或 xaml代码。";
                    return false;
                }
                if (string.IsNullOrWhiteSpace(def.CodeBehind))
                {
                    error = "缺少 xaml.cs 字段：codeBehind 或 xaml.cs代码。";
                    return false;
                }
                if (def.Name.Length > 80)
                {
                    error = "插件名称不能超过 80 个字符。";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "JSON 格式错误：" + ex.Message;
                return false;
            }
        }

        public static bool TryRunPlugin(AIPluginDefinition plugin, Window owner, out string error)
        {
            IAiPluginBehavior behavior;
            if (!TryCompilePluginBehavior(plugin, out behavior, out error))
            {
                return false;
            }
            return TryRunCompiledPlugin(plugin, behavior, owner, out error, IntPtr.Zero);
        }

        public static bool TryCompilePluginBehavior(AIPluginDefinition plugin, out IAiPluginBehavior behavior, out string error)
        {
            behavior = null;
            error = "";
            if (plugin == null)
            {
                error = "插件为空。";
                return false;
            }
            return TryCompileBehavior(plugin.CodeBehind, out behavior, out error);
        }

        // ── 把插件窗口提到最前（前置显示，不永久 Topmost）──
        // 为什么不用「永久 Topmost」：Topmost 窗会把插件自己的 MessageBox / 提示框挡在后面（看不见的模态框 → CDR 冻结）。
        // 做法：临时 HWND_TOPMOST 脉冲 + 抢前台（AttachThreadInput 绕过前台锁）→ 350ms 后恢复 HWND_NOTOPMOST。
        // 结果：窗口已经在前台、z-order 在最上，但不再是 Topmost 属性，后续提示框能正常盖在它上面。
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        private const int GWLP_HWNDPARENT = -8;

        /// <summary>
        /// 把插件窗口挂成 CorelDRAW 主窗口的「owned window」（Win32 native owner）：
        /// 点 CDR 主窗时插件仍浮在主窗之上（不再躲到后面），但不像永久 Topmost 那样：
        ///  - 不会盖住其他应用（CDR 退到后台，插件跟着退）；
        ///  - 不会挡插件自己的提示框/MessageBox（提示框激活时仍显示在其上）；
        ///  - CDR 最小化时插件一并最小化/恢复。
        /// </summary>
        public static void BindNativeOwner(Window w, IntPtr ownerHwnd)
        {
            if (w == null || ownerHwnd == IntPtr.Zero) return;
            try
            {
                IntPtr h = IntPtr.Zero;
                try { h = new WindowInteropHelper(w).Handle; } catch { }
                if (h == IntPtr.Zero)
                {
                    try { h = new WindowInteropHelper(w).EnsureHandle(); } catch { }
                }
                if (h == IntPtr.Zero || h == ownerHwnd) return;
                if (IntPtr.Size == 8) SetWindowLongPtr64(h, GWLP_HWNDPARENT, ownerHwnd);
                else SetWindowLong32(h, GWLP_HWNDPARENT, ownerHwnd.ToInt32());
            }
            catch { }
        }

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;

        /// <summary>把插件窗口提到最前并激活（临时脉冲置顶，之后恢复普通层级；不动 WPF Topmost 属性）。</summary>
        public static void BringToFront(Window w)
        {
            if (w == null) return;
            try
            {
                if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
                IntPtr h = IntPtr.Zero;
                try { h = new WindowInteropHelper(w).Handle; } catch { }
                bool keep = w.Topmost;
                if (h != IntPtr.Zero)
                {
                    try { SetWindowPos(h, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW | SWP_NOACTIVATE); } catch { }
                }
                try { w.Activate(); } catch { }
                if (h != IntPtr.Zero)
                {
                    try
                    {
                        IntPtr fg = GetForegroundWindow();
                        if (fg != IntPtr.Zero && fg != h)
                        {
                            uint pid;
                            uint fgTh = GetWindowThreadProcessId(fg, out pid);
                            uint me = GetCurrentThreadId();
                            if (fgTh != 0 && fgTh != me && AttachThreadInput(me, fgTh, true))
                            {
                                BringWindowToTop(h);
                                SetForegroundWindow(h);
                                try { w.Activate(); } catch { }
                                AttachThreadInput(me, fgTh, false);
                            }
                            else
                            {
                                BringWindowToTop(h);
                                SetForegroundWindow(h);
                            }
                        }
                        else
                        {
                            SetForegroundWindow(h);
                        }
                    }
                    catch { }
                }
                if (!keep && h != IntPtr.Zero && !w.Topmost)
                {
                    System.Windows.Threading.DispatcherTimer t = new System.Windows.Threading.DispatcherTimer();
                    t.Interval = TimeSpan.FromMilliseconds(350);
                    t.Tick += delegate
                    {
                        try
                        {
                            t.Stop();
                            if (!w.Topmost) SetWindowPos(h, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                        }
                        catch { }
                    };
                    t.Start();
                }
            }
            catch { }
        }

        public static bool TryRunCompiledPlugin(AIPluginDefinition plugin, IAiPluginBehavior behavior, Window owner, out string error, IntPtr nativeOwner = default(IntPtr))
        {
            error = "";
            if (plugin == null || behavior == null)
            {
                error = "插件或已编译行为为空。";
                return false;
            }
            // 宿主没传 nativeOwner 时（旧调用方 / 其他入口）兜底取当前进程主窗口（CorelDRAW 主窗）句柄
            if (nativeOwner == IntPtr.Zero)
            {
                try { nativeOwner = Process.GetCurrentProcess().MainWindowHandle; } catch { }
            }
            // WPF 窗口必须在 UI 线程建：若当前不在 Application.Current 的 Dispatcher 线程 -> 转过去执行
            System.Windows.Application curApp = System.Windows.Application.Current;
            if (curApp != null && !curApp.Dispatcher.CheckAccess())
            {
                bool okM = false;
                string errM = "";
                AIPluginDefinition pM = plugin;
                IAiPluginBehavior bM = behavior;
                Window oM = owner;
                IntPtr nM = nativeOwner;
                try
                {
                    curApp.Dispatcher.Invoke(new Action(delegate
                    {
                        string innerErr;
                        bool okI = TryRunCompiledPlugin(pM, bM, oM, out innerErr, nM);
                        okM = okI;
                        errM = innerErr;
                    }));
                }
                catch (Exception exM)
                {
                    errM = "运行插件失败：" + exM.Message;
                    okM = false;
                }
                error = errM;
                return okM;
            }
            // ── 同插件防多开：这个插件文件已经有窗口开着 → 激活旧窗，不再新建 ──
            string openKey = null;
            try
            {
                if (!string.IsNullOrEmpty(plugin.FilePath)) openKey = Path.GetFullPath(plugin.FilePath);
            }
            catch { openKey = null; }
            if (!string.IsNullOrEmpty(openKey))
            {
                Window existing = null;
                lock (CacheLock) { OpenWindows.TryGetValue(openKey, out existing); }
                if (existing != null)
                {
                    try
                    {
                        if (existing.IsLoaded)
                        {
                            // v1.27：所有插件窗口统一置顶 —— 再次点开同一插件时确保仍在最前
                            try { existing.Topmost = true; } catch { }
                            BringToFront(existing);
                            return true;
                        }
                    }
                    catch { }
                    lock (CacheLock) { OpenWindows.Remove(openKey); }
                }
            }
            Window window = null;
            try
            {
                if (!TryCreateWindow(plugin, owner, out window, out error))
                {
                    return false;
                }
                // ── 注意：不设 WPF Owner（WPF 不能跨进程设 Owner）。由 nativeOwner（CDR 主窗口句柄）
                //     在 Show 后用 BindNativeOwner 设 Win32 owned window（GWLP_HWNDPARENT）：
                //     插件浮在 CDR 主窗之上，但不盖其他应用，也不挡自己的提示框。
                if (owner != null && window.Owner == null)
                {
                    try { window.Owner = owner; } catch { }
                }
                if (window.Owner == null && window.WindowStartupLocation == WindowStartupLocation.CenterOwner)
                {
                    window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                }
                // ── 所有插件窗口统一置顶（v1.27 用户要求：不是只色彩补偿助手，是全部插件都在最前面）──
                //    1) Topmost=true：常规窗口（含 CorelDRAW 主窗）都盖不住插件；
                //       实测 WPF MessageBox 会自动把活动窗口（本插件窗）设为 owner → 提示框同样置顶，不会看不见。
                //    2) 另外仍用 nativeOwner 挂成 CDR 主窗的 Win32 owned window：CDR 最小化/关闭时插件跟随。
                try { window.Topmost = true; } catch { }
                lock (CacheLock)
                {
                    if (!RunningPlugins.ContainsKey(window))
                    {
                        RunningPlugins.Add(window, behavior);
                    }
                }
                window.Closed += PluginWindow_Closed;
                AiPluginContext context = new AiPluginContext(plugin.Name, window, plugin.FilePath);
                behavior.Attach(context);
                window.Show();
                // Show 之后再钉一次 Topmost：个别插件在 Loaded/Attach 里改过窗口属性，统一拉回置顶
                try { window.Topmost = true; } catch { }
                // 挂成 CDR 主窗口的 owned window：CDR 最小化/关闭时插件跟随（不改变置顶）
                if (nativeOwner != IntPtr.Zero)
                {
                    try { BindNativeOwner(window, nativeOwner); } catch { }
                }
                // 新窗口 Show 后强制提到最前：CorelDRAW 常把焦点抢回去，插件会「躲在主窗口后面」
                try { BringToFront(window); } catch { }
                // OpenCount 放到 Show() 成功之后再 ++：Show 抛异常时不会多计一个"打开的插件窗口"（否则看门狗/诊断一直以为有插件开着）
                try { PluginState.Plugin = plugin.Name; PluginState.Op = ""; PluginState.StartUtc = DateTime.UtcNow; PluginState.OpenCount++; } catch { }
                try { Ui.Progress.Watch(window.Dispatcher, plugin.Name); } catch { }
                if (!string.IsNullOrEmpty(openKey))
                {
                    lock (CacheLock) { OpenWindows[openKey] = window; }
                }
                return true;
            }
            catch (Exception ex)
            {
                if (window != null)
                {
                    lock (CacheLock)
                    {
                        RunningPlugins.Remove(window);
                        if (openKey != null && OpenWindows.ContainsKey(openKey) && object.ReferenceEquals(OpenWindows[openKey], window))
                        {
                            OpenWindows.Remove(openKey);
                        }
                    }
                    try { window.Close(); } catch { }
                }
                error = "运行插件失败：" + ex.Message;
                return false;
            }
        }

        private static void PluginWindow_Closed(object sender, EventArgs e)
        {
            Window window = (Window)sender;
            window.Closed -= PluginWindow_Closed;
            try
            {
                PluginState.OpenCount--;
                if (PluginState.OpenCount < 0) PluginState.OpenCount = 0;
                if (PluginState.OpenCount == 0) { PluginState.Plugin = ""; PluginState.Op = ""; }
            }
            catch { }
            lock (CacheLock)
            {
                RunningPlugins.Remove(window);
                string dead = null;
                foreach (KeyValuePair<string, Window> kv in OpenWindows)
                {
                    if (object.ReferenceEquals(kv.Value, window)) { dead = kv.Key; break; }
                }
                if (dead != null) OpenWindows.Remove(dead);
            }
        }

        private static bool TryCreateWindow(AIPluginDefinition plugin, Window owner, out Window window, out string error)
        {
            window = null;
            error = "";
            try
            {
                object obj = System.Windows.Markup.XamlReader.Parse(PrepareXaml(plugin.Xaml));
                Window w = obj as Window;
                if (w == null)
                {
                    FrameworkElement content = obj as FrameworkElement;
                    if (content == null)
                    {
                        error = "XAML 根节点必须是 Window 或 FrameworkElement。";
                        return false;
                    }
                    w = new Window();
                    w.Title = plugin.Name;
                    w.Content = content;
                    w.SizeToContent = SizeToContent.WidthAndHeight;
                    w.ResizeMode = ResizeMode.NoResize;
                    w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                }
                if (string.IsNullOrWhiteSpace(w.Title))
                {
                    w.Title = plugin.Name;
                }
                if (owner != null && owner.IsLoaded)
                {
                    w.Owner = owner;
                    if (w.WindowStartupLocation == WindowStartupLocation.Manual)
                    {
                        w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                    }
                }
                window = w;
                return true;
            }
            catch (Exception ex)
            {
                error = "XAML 校验失败：" + ex.Message;
                return false;
            }
        }

        private static bool TryCompileBehavior(string source, out IAiPluginBehavior behavior, out string error)
        {
            behavior = null;
            error = "";
            try
            {
                string cacheKey = HashSource(source ?? "");
                Type cached = null;
                lock (CacheLock)
                {
                    CompiledTypes.TryGetValue(cacheKey, out cached);
                }
                if (cached != null)
                {
                    behavior = (IAiPluginBehavior)Activator.CreateInstance(cached);
                    return true;
                }
                using (CSharpCodeProvider provider = new CSharpCodeProvider())
                {
                    CompilerParameters cp = new CompilerParameters();
                    cp.GenerateExecutable = false;
                    cp.GenerateInMemory = true;
                    cp.IncludeDebugInformation = false;
                    cp.TreatWarningsAsErrors = false;
                    cp.CompilerOptions = "/target:library";
                    foreach (string referencePath in GetReferencePaths())
                    {
                        cp.ReferencedAssemblies.Add(referencePath);
                    }
                    CompilerResults results = provider.CompileAssemblyFromSource(cp, source);
                    if (results.Errors.HasErrors)
                    {
                        error = BuildCompilerError(results.Errors);
                        return false;
                    }
                    string loadErr;
                    Type[] types = GetLoadableTypes(results.CompiledAssembly, out loadErr);
                    Type type = null;
                    for (int i = 0; i < types.Length; i++)
                    {
                        Type t = types[i];
                        if (typeof(IAiPluginBehavior).IsAssignableFrom(t) && !t.IsAbstract && t.GetConstructor(Type.EmptyTypes) != null)
                        {
                            type = t;
                            break;
                        }
                    }
                    if (type == null && !string.IsNullOrWhiteSpace(loadErr))
                    {
                        error = "xaml.cs 类型加载失败：" + loadErr;
                        return false;
                    }
                    if (type == null)
                    {
                        error = "xaml.cs 中必须包含一个实现 ajie.IAiPluginBehavior 且带无参构造函数的类。";
                        return false;
                    }
                    behavior = (IAiPluginBehavior)Activator.CreateInstance(type);
                    lock (CacheLock)
                    {
                        if (CompiledTypes.Count >= MaxCompiledTypes)
                        {
                            CompiledTypes.Clear();
                        }
                        try { PluginAssemblies.Add(type.Assembly); } catch { }
                        CompiledTypes[cacheKey] = type;
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = "xaml.cs 编译失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>源码 SHA1（作编译缓存 key）。</summary>
        private static string HashSource(string text)
        {
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                using (SHA1 sha = SHA1.Create())
                {
                    byte[] h = sha.ComputeHash(bytes);
                    StringBuilder sb = new StringBuilder(h.Length * 2);
                    for (int i = 0; i < h.Length; i++)
                    {
                        sb.Append(h[i].ToString("x2"));
                    }
                    return sb.ToString();
                }
            }
            catch
            {
                return "len" + text.Length;
            }
        }

        /// <summary>异常（或其内层 / AggregateException 子项）的调用栈里，有没有「插件被编译出来的程序集」的帧。
        /// 宿主用它决定：拦下异常弹「阿杰」错误窗（e.Handled = true），而不是让 CorelDRAW 闪退。</summary>
        public static bool IsPluginException(Exception ex)
        {
            return IsPluginExceptionInner(ex, 0);
        }

        private static bool IsPluginExceptionInner(Exception ex, int depth)
        {
            if (ex == null || depth > 6)
            {
                return false;
            }
            try
            {
                StackTrace st = new StackTrace(ex, false);
                StackFrame[] frames = st.GetFrames();
                if (frames != null)
                {
                    for (int i = 0; i < frames.Length; i++)
                    {
                        MethodBase mb = null;
                        try { mb = frames[i].GetMethod(); } catch { }
                        if (mb == null)
                        {
                            continue;
                        }
                        Type dt = mb.DeclaringType;
                        if (dt == null)
                        {
                            continue;
                        }
                        Assembly asm = dt.Assembly;
                        if (asm == null)
                        {
                            continue;
                        }
                        lock (CacheLock)
                        {
                            if (PluginAssemblies.Contains(asm))
                            {
                                return true;
                            }
                        }
                    }
                }
            }
            catch { }
            AggregateException agg = ex as AggregateException;
            if (agg != null)
            {
                for (int i = 0; i < agg.InnerExceptions.Count; i++)
                {
                    if (IsPluginExceptionInner(agg.InnerExceptions[i], depth + 1))
                    {
                        return true;
                    }
                }
            }
            return IsPluginExceptionInner(ex.InnerException, depth + 1);
        }

        private static Type[] GetLoadableTypes(Assembly assembly, out string error)
        {
            error = "";
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                List<Type> list = new List<Type>();
                if (ex.Types != null)
                {
                    for (int i = 0; i < ex.Types.Length; i++)
                    {
                        if (ex.Types[i] != null)
                        {
                            list.Add(ex.Types[i]);
                        }
                    }
                }
                error = BuildLoaderExceptionMessage(ex);
                return list.ToArray();
            }
        }

        private static string BuildLoaderExceptionMessage(ReflectionTypeLoadException ex)
        {
            List<string> list = new List<string>();
            if (ex.LoaderExceptions != null)
            {
                for (int i = 0; i < ex.LoaderExceptions.Length; i++)
                {
                    Exception e2 = ex.LoaderExceptions[i];
                    if (e2 != null && !string.IsNullOrWhiteSpace(e2.Message) && !list.Contains(e2.Message))
                    {
                        list.Add(e2.Message);
                    }
                }
            }
            if (list.Count == 0 && !string.IsNullOrWhiteSpace(ex.Message))
            {
                list.Add(ex.Message);
            }
            return string.Join(Environment.NewLine, list.ToArray());
        }

        private static Assembly ResolvePluginAssembly(object sender, ResolveEventArgs args)
        {
            try
            {
                AssemblyName assemblyName = new AssemblyName(args.Name);
                AssemblyName name = HostAssembly.GetName();
                if (string.Equals(assemblyName.Name, name.Name, StringComparison.OrdinalIgnoreCase))
                {
                    return HostAssembly;
                }
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    try
                    {
                        Assembly a = assemblies[i];
                        if (!a.IsDynamic)
                        {
                            AssemblyName n2 = a.GetName();
                            if (string.Equals(assemblyName.Name, n2.Name, StringComparison.OrdinalIgnoreCase))
                            {
                                return a;
                            }
                        }
                    }
                    catch { }
                }
                string simpleName = assemblyName.Name;
                if (string.IsNullOrEmpty(simpleName) || simpleName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                {
                    return null;
                }
                string directoryName = null;
                try { directoryName = Path.GetDirectoryName(HostAssembly.Location); } catch { }
                if (!string.IsNullOrWhiteSpace(directoryName))
                {
                    string text = Path.Combine(directoryName, simpleName + ".dll");
                    if (File.Exists(text))
                    {
                        return Assembly.LoadFrom(text);
                    }
                }
            }
            catch { }
            return null;
        }

        private static string PrepareXaml(string xaml)
        {
            return XClassRegex.Replace(xaml ?? "", "");
        }

        private static bool TryGetPluginObject(JObject root, out JObject pluginObject, out string error)
        {
            pluginObject = null;
            error = "";
            if (root == null)
            {
                error = "JSON 内容为空。";
                return false;
            }
            if (LooksLikePluginObject(root))
            {
                pluginObject = root;
                return true;
            }
            JToken jt = root["success"];
            if (jt != null && jt.Type == JTokenType.Boolean && !jt.Value<bool>())
            {
                error = ReadString(root, new string[] { "json_error", "error", "message" });
                if (string.IsNullOrWhiteSpace(error))
                {
                    error = "生成结果标记为失败。";
                }
                return false;
            }
            JToken jv = root["json_valid"];
            if (jv != null && jv.Type == JTokenType.Boolean && !jv.Value<bool>())
            {
                error = ReadString(root, new string[] { "json_error", "error", "message" });
                if (string.IsNullOrWhiteSpace(error))
                {
                    error = "生成结果中的 JSON 未通过校验。";
                }
                return false;
            }
            JObject jObject = root["json_data"] as JObject;
            if (LooksLikePluginObject(jObject))
            {
                pluginObject = jObject;
                return true;
            }
            string[] wrappers = new string[] { "content", "json_code", "text" };
            for (int i = 0; i < wrappers.Length; i++)
            {
                JObject obj;
                if (TryParseEmbeddedObject(ReadString(root, new string[] { wrappers[i] }), out obj) && LooksLikePluginObject(obj))
                {
                    pluginObject = obj;
                    return true;
                }
            }
            error = "JSON 中未找到有效的插件名称、XAML 和 xaml.cs 字段。";
            return false;
        }

        private static bool LooksLikePluginObject(JObject obj)
        {
            if (obj == null)
            {
                return false;
            }
            string name = ReadString(obj, new string[] { "name", "Name", "名称" });
            string xaml = ReadString(obj, new string[] { "xaml", "Xaml", "xamlCode", "XamlCode", "xaml代码", "XAML代码" });
            string code = ReadString(obj, new string[] { "codeBehind", "CodeBehind", "xamlCs", "XamlCs", "xaml.cs", "xaml.cs代码", "XAML.CS代码" });
            if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(xaml))
            {
                return !string.IsNullOrWhiteSpace(code);
            }
            return false;
        }

        private static bool TryParseEmbeddedObject(string text, out JObject obj)
        {
            obj = null;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }
            string t = text.Trim();
            if (t.StartsWith("```", StringComparison.Ordinal))
            {
                int n1 = t.IndexOf('\n');
                int n2 = t.LastIndexOf("```", StringComparison.Ordinal);
                if (n1 >= 0 && n2 > n1)
                {
                    t = t.Substring(n1 + 1, n2 - n1 - 1).Trim();
                }
            }
            try
            {
                obj = JObject.Parse(t);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string ReadString(JObject obj, params string[] keys)
        {
            if (obj == null)
            {
                return "";
            }
            for (int i = 0; i < keys.Length; i++)
            {
                JToken t = obj[keys[i]];
                if (t != null && t.Type == JTokenType.String)
                {
                    return t.Value<string>();
                }
            }
            return "";
        }

        private static IEnumerable<string> GetReferencePaths()
        {
            if (_cachedReferences == null)
            {
                lock (CacheLock)
                {
                    if (_cachedReferences == null)
                    {
                        _cachedReferences = new List<string>(BuildReferencePaths()).ToArray();
                    }
                }
            }
            return _cachedReferences;
        }

        private static IEnumerable<string> BuildReferencePaths()
        {
            List<string> list = new List<string>();
            HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddAssemblyReference(typeof(object).Assembly, list, paths);
            AddAssemblyReference(typeof(Uri).Assembly, list, paths);
            AddAssemblyReference(typeof(Enumerable).Assembly, list, paths);
            AddAssemblyReference(typeof(Window).Assembly, list, paths);
            AddAssemblyReference(typeof(DependencyObject).Assembly, list, paths);
            AddAssemblyReference(typeof(System.Windows.Media.Brush).Assembly, list, paths);
            AddAssemblyReference(typeof(System.Xaml.XamlReader).Assembly, list, paths);
            AddAssemblyReference(typeof(Bitmap).Assembly, list, paths);
            AddAssemblyReference(typeof(Form).Assembly, list, paths);
            AddAssemblyReference(typeof(HttpClient).Assembly, list, paths);
            AddAssemblyReference(typeof(DataContractAttribute).Assembly, list, paths);
            AddAssemblyReference(typeof(XDocument).Assembly, list, paths);
            AddAssemblyReference(typeof(System.Data.DataTable).Assembly, list, paths);
            AddAssemblyReference(typeof(DynamicObject).Assembly, list, paths);
            AddAssemblyReference(typeof(Microsoft.CSharp.RuntimeBinder.Binder).Assembly, list, paths);
            AddAssemblyReference(typeof(JObject).Assembly, list, paths);
            // Newtonsoft 可能被别的 addon 以「内存加载」先占用（Assembly.Location 为空）→ 补上我们自己 addon 目录里那份
            try
            {
                string njPath = Path.Combine(AppPaths.BaseDir, "Newtonsoft.Json.dll");
                if (File.Exists(njPath) && paths.Add(njPath)) list.Add(njPath);
            }
            catch { }
            AddAssemblyReference(typeof(IAiPluginBehavior).Assembly, list, paths);
            // 同理兜底：自身运行时程序集（万一也是内存加载）
            try
            {
                string selfPath = Path.Combine(AppPaths.BaseDir, "ajie.dll");
                if (File.Exists(selfPath) && paths.Add(selfPath)) list.Add(selfPath);
            }
            catch { }
            AddCorelInteropReference(list, paths);
            AddFrameworkFacadeReferences(list, paths);
            string location = null;
            try { location = Assembly.GetExecutingAssembly().Location; } catch { }
            if (!string.IsNullOrWhiteSpace(location) && File.Exists(location) && paths.Add(location))
            {
                list.Add(location);
            }
            return DeduplicateAssemblyReferences(list);
        }

        private static void AddCorelInteropReference(List<string> references, HashSet<string> paths)
        {
            List<string> cands = new List<string>();
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                try
                {
                    Assembly a = assemblies[i];
                    if (a != null && !a.IsDynamic && a.GetName().Name.Equals("Corel.Interop.VGCore", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(a.Location))
                    {
                        cands.Add(a.Location);
                    }
                }
                catch { }
            }
            try
            {
                string baseDir = AppPaths.BaseDir;
                if (!string.IsNullOrWhiteSpace(baseDir))
                {
                    cands.Add(Path.Combine(baseDir, "Corel.Interop.VGCore.dll"));
                    DirectoryInfo di = new DirectoryInfo(baseDir);
                    DirectoryInfo up = di.Parent != null ? di.Parent.Parent : null;
                    if (up != null)
                    {
                        cands.Add(Path.Combine(up.FullName, "Assemblies", "Corel.Interop.VGCore.dll"));
                    }
                }
            }
            catch { }
            try
            {
                string exe = "";
                using (Process p = Process.GetCurrentProcess())
                {
                    if (p.MainModule != null)
                    {
                        exe = p.MainModule.FileName;
                    }
                }
                string exeDir = string.IsNullOrWhiteSpace(exe) ? "" : Path.GetDirectoryName(exe);
                if (!string.IsNullOrWhiteSpace(exeDir))
                {
                    cands.Add(Path.Combine(exeDir, "Assemblies", "Corel.Interop.VGCore.dll"));
                    cands.Add(Path.Combine(exeDir, "Corel.Interop.VGCore.dll"));
                }
            }
            catch { }
            string hit = null;
            for (int i = 0; i < cands.Count; i++)
            {
                if (File.Exists(cands[i]))
                {
                    hit = cands[i];
                    break;
                }
            }
            if (!string.IsNullOrWhiteSpace(hit) && paths.Add(hit))
            {
                references.Add(hit);
            }
        }

        private static IEnumerable<string> DeduplicateAssemblyReferences(IEnumerable<string> references)
        {
            List<string> list = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string reference in references)
            {
                string key;
                try { key = AssemblyName.GetAssemblyName(reference).FullName; }
                catch
                {
                    try { key = Path.GetFullPath(reference); }
                    catch { key = reference; }
                }
                if (seen.Add(key))
                {
                    list.Add(reference);
                }
            }
            return list;
        }

        private static void AddFrameworkFacadeReferences(List<string> references, HashSet<string> paths)
        {
            List<string> dirs = new List<string>();
            try
            {
                string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
                if (!string.IsNullOrWhiteSpace(pf86))
                {
                    string root = Path.Combine(pf86, "Reference Assemblies", "Microsoft", "Framework", ".NETFramework");
                    dirs.Add(Path.Combine(root, "v4.7.2", "Facades"));
                    dirs.Add(Path.Combine(root, "v4.8", "Facades"));
                }
            }
            catch { }
            try
            {
                string rt = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
                if (!string.IsNullOrWhiteSpace(rt))
                {
                    dirs.Add(Path.Combine(rt, "Facades"));
                }
            }
            catch { }
            string dir = null;
            for (int i = 0; i < dirs.Count; i++)
            {
                if (Directory.Exists(dirs[i]))
                {
                    dir = dirs[i];
                    break;
                }
            }
            if (string.IsNullOrWhiteSpace(dir))
            {
                return;
            }
            string[] files = Directory.GetFiles(dir, "*.dll");
            for (int i = 0; i < files.Length; i++)
            {
                if (paths.Add(files[i]))
                {
                    references.Add(files[i]);
                }
            }
        }

        private static void AddAssemblyReference(Assembly assembly, List<string> references, HashSet<string> paths)
        {
            try
            {
                if (assembly == null || assembly.IsDynamic)
                {
                    return;
                }
                string loc = assembly.Location;
                if (!string.IsNullOrWhiteSpace(loc) && File.Exists(loc) && paths.Add(loc))
                {
                    references.Add(loc);
                }
            }
            catch { }
        }

        private static string BuildCompilerError(CompilerErrorCollection errors)
        {
            List<string> list = new List<string>();
            foreach (CompilerError error in errors)
            {
                if (!error.IsWarning)
                {
                    list.Add("第 " + error.Line + " 行：" + error.ErrorText);
                }
            }
            if (list.Count != 0)
            {
                return string.Join(Environment.NewLine, list.ToArray());
            }
            return "xaml.cs 编译失败。";
        }
    }

    // ===== 启动器 =====

    public static class AIPluginLauncher
    {
        private static readonly HashSet<string> Preparing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly object LaunchLock = new object();

        public static IntPtr GetNativeOwner(Window window)
        {
            if (window == null)
            {
                return IntPtr.Zero;
            }
            return new WindowInteropHelper(window).Owner;
        }

        public static async System.Threading.Tasks.Task RunAsync(string filePath, IntPtr corelOwner)
        {
            string key = Path.GetFullPath(filePath);
            lock (LaunchLock)
            {
                if (!Preparing.Add(key))
                {
                    return;
                }
            }
            try
            {
                AIPluginDefinition definition = null;
                IAiPluginBehavior behavior = null;
                string error = null;
                bool ok = await System.Threading.Tasks.Task.Run(delegate
                {
                    if (!AIPluginRuntime.TryReadPluginMetadata(key, out definition, out error))
                    {
                        return false;
                    }
                    return AIPluginRuntime.TryCompilePluginBehavior(definition, out behavior, out error);
                });
                if (!ok || !AIPluginRuntime.TryRunCompiledPlugin(definition, behavior, null, out error, corelOwner))
                {
                    throw new InvalidOperationException(error ?? "插件校验失败。");
                }
            }
            finally
            {
                lock (LaunchLock) { Preparing.Remove(key); }
            }
        }
    }

    // ===== 兼容壳：原版「组装铺配置」窗口的入口 =====
    // 「插件导入」这个插件里有个「菜单设置」按钮，会反射调 ajie.AIPluginWindow.OpenConfiguration(IntPtr)。
    // 原版是秋裤自己的窗口；我们已不再带那个窗口 —— 改成转交给宿主注册的处理器（QkAsmHost 用它打开自己的设置窗）。
    public static class AIPluginWindow
    {
        public static Action<IntPtr> OpenHandler;

        public static void OpenConfiguration(IntPtr corelOwner)
        {
            Action<IntPtr> h = OpenHandler;
            if (h != null)
            {
                h(corelOwner);
            }
        }
    }

    // ===== 悬浮菜单「显示 / 隐藏」选择 =====

    public static class AssemblyMenuSelection
    {
        private static string SettingsPath
        {
            get { return AppPaths.PathInOrc("assembly-radial-menu.json"); }
        }

        public static EventHandler Changed;

        public static HashSet<string> Read()
        {
            try
            {
                string path = SettingsPath;
                if (!File.Exists(path))
                {
                    return null;
                }
                JObject root = JObject.Parse(File.ReadAllText(path, Encoding.UTF8));
                if (root == null)
                {
                    return null;
                }
                JObject target = null;
                foreach (JProperty pr in root.Properties())
                {
                    if (string.Equals(pr.Name, "VisiblePlugins", StringComparison.OrdinalIgnoreCase))
                    {
                        target = root;
                        break;
                    }
                }
                if (target == null)
                {
                    return null;
                }
                JToken tok = null;
                foreach (JProperty pr in target.Properties())
                {
                    if (string.Equals(pr.Name, "VisiblePlugins", StringComparison.OrdinalIgnoreCase))
                    {
                        tok = pr.Value;
                        break;
                    }
                }
                if (tok == null || tok.Type != JTokenType.Array)
                {
                    return null;
                }
                List<string> arr = new List<string>();
                for (int i = 0; i < tok.Count(); i++)
                {
                    JToken it = tok.ElementAt(i);
                    if (it != null && it.Type == JTokenType.String)
                    {
                        arr.Add(it.Value<string>());
                    }
                }
                return new HashSet<string>(arr, StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                return null;
            }
        }

        public static void Save(IEnumerable<string> fileNames)
        {
            List<string> arr = new List<string>();
            if (fileNames != null)
            {
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string s in fileNames)
                {
                    if (s != null && seen.Add(s))
                    {
                        arr.Add(s);
                    }
                }
            }
            string path = SettingsPath;
            string json = JsonSerializeVisible(arr);
            byte[] bytes = new UTF8Encoding(false).GetBytes(json);
            WriteBytesAtomic(path, bytes);
            EventHandler h = Changed;
            if (h != null)
            {
                h(null, EventArgs.Empty);
            }
        }

        private static string JsonSerializeVisible(List<string> arr)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"VisiblePlugins\":[");
            for (int i = 0; i < arr.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append(",");
                }
                sb.Append(JsonEscape(arr[i]));
            }
            sb.Append("]}");
            return sb.ToString();
        }

        private static string JsonEscape(string s)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u").Append(((int)c).ToString("x4"));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        private static void WriteBytesAtomic(string path, byte[] bytes)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }
            string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (FileStream fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
                if (File.Exists(path))
                {
                    File.Replace(tmp, path, null);
                }
                else
                {
                    File.Move(tmp, path);
                }
            }
            finally
            {
                if (File.Exists(tmp))
                {
                    File.Delete(tmp);
                }
            }
        }

        public static List<AIPluginDefinition> LoadVisible()
        {
            HashSet<string> sel = Read();
            List<AIPluginDefinition> all = AIPluginCatalog.Load();
            if (sel == null)
            {
                return all;
            }
            List<AIPluginDefinition> res = new List<AIPluginDefinition>();
            for (int i = 0; i < all.Count; i++)
            {
                if (sel.Contains(Path.GetFileName(all[i].FilePath)))
                {
                    res.Add(all[i]);
                }
            }
            return res;
        }
    }
}