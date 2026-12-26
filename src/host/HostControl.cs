// ajie插件管理（ajie）· 纯文字 toolbar 宿主控件 v2  —— 2026-12-19
//  - 工具栏上是一排纯文字： 「ajie」 + 已导入的 JSON 插件名（依次排开）
//  - 点插件名 = 直接运行；点「ajie」= 打开设置窗口（勾选显示/隐藏 · 导入 JSON · 运行）
//  - 数据全部复用同目录复制来的 ajie.dll（反射调用它的内部静态类，不改它）
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Interop;
using corel = Corel.Interop.VGCore;
using Microsoft.Win32;

namespace AjieHost
{
    public class PluginInfo
    {
        public string Name;
        public string Path;
        public string File;
        public string Version;
    }

    /// <summary>对 ajie.dll 内部静态类的反射桥（ajie 1.43 实测存在）。</summary>
    internal static class AjieBridge
    {
        private static Assembly _qk;
        private static corel.Application _app;
        private static string _aiDir = "";
        private static readonly object _ioLock = new object();

        internal static void Init(Assembly qk, corel.Application app)
        {
            _qk = qk;
            _app = app;

            try
            {
                Type t = qk.GetType("ajie.allClass1");
                if (t != null && app != null)
                {
                    FieldInfo f = t.GetField("setApp", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    if (f != null) f.SetValue(null, app);
                }
            }
            catch { }

            try
            {
                Type cat = qk.GetType("ajie.AIPluginCatalog");
                PropertyInfo pi = cat.GetProperty("DirectoryPath", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (pi != null) _aiDir = (string)pi.GetValue(null, null);
            }
            catch { _aiDir = ""; }

            if (string.IsNullOrEmpty(_aiDir))
            {
                try { _aiDir = Path.Combine(Path.GetDirectoryName(qk.Location), "orc", "ai"); } catch { }
            }

            // 复刻运行时里有兼容壳 ajie.AIPluginWindow.OpenConfiguration → 把它的处理器设成「打开我们的设置窗」
            // （「插件导入」插件的「菜单设置」按钮会反射调它）
            try
            {
                Type w = qk.GetType("ajie.AIPluginWindow");
                if (w != null)
                {
                    FieldInfo hf = w.GetField("OpenHandler", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    if (hf != null)
                    {
                        Action<IntPtr> act = new Action<IntPtr>(OnOpenManagerFromPlugin);
                        hf.SetValue(null, act);
                    }
                }
            }
            catch { }

            // 薄 SDK 钩子：插件里 ajie.Ui.Say / ajie.Ui.Error → 阿杰风格非模态窗（不弹 MessageBox）
            try
            {
                Type hk = qk.GetType("ajie.Hooks");
                if (hk != null)
                {
                    FieldInfo fErr = hk.GetField("OnError", BindingFlags.Public | BindingFlags.Static);
                    if (fErr != null)
                    {
                        fErr.SetValue(null, new Action<Exception, string>(delegate(Exception ex, string title) { ErrGuard.Report(ex, title); }));
                    }
                    FieldInfo fSay = hk.GetField("OnSay", BindingFlags.Public | BindingFlags.Static);
                    if (fSay != null)
                    {
                        fSay.SetValue(null, new Action<string, bool>(delegate(string text, bool danger)
                        {
                            if (danger) AjieDialog.Error("阿杰", text, null);
                            else AjieDialog.Info("阿杰", text);
                        }));
                    }
                }
            }
            catch { }
        }

        internal static void OnOpenManagerFromPlugin(IntPtr owner)
        {
            try
            {
                HostControl hc = HostControl.Instance;
                if (hc != null) hc.ShowSettingsFromOutside();
            }
            catch { }
        }

        internal static string AiDir { get { return _aiDir; } }

        private static object Call(string typeName, string methodName, object[] args)
        {
            Type t = _qk.GetType(typeName);
            if (t == null) throw new InvalidOperationException("ajie.dll 里找不到类型：" + typeName);
            MethodInfo m = t.GetMethod(methodName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (m == null) throw new InvalidOperationException("ajie.dll 里找不到方法：" + typeName + "." + methodName);
            return m.Invoke(null, args);
        }

        internal static List<PluginInfo> LoadPlugins()
        {
            List<PluginInfo> res = new List<PluginInfo>();
            try { AjieVersion.EnsureAll(_aiDir); } catch { }   // 漏了版本号的插件自动补 1.0.0
            try
            {
                IEnumerable list = (IEnumerable)Call("ajie.AIPluginCatalog", "Load", null);
                if (list != null)
                {
                    foreach (object def in list)
                    {
                        Type dt = def.GetType();
                        PropertyInfo pn = dt.GetProperty("Name");
                        PropertyInfo pf = dt.GetProperty("FilePath");
                        string name = pn != null ? (string)pn.GetValue(def, null) : "";
                        string fp = pf != null ? (string)pf.GetValue(def, null) : "";
                        PluginInfo pi = new PluginInfo();
                        pi.Name = !string.IsNullOrEmpty(name) ? name : Path.GetFileNameWithoutExtension(fp);
                        pi.Path = fp;
                        pi.File = Path.GetFileName(fp);
                        pi.Version = AjieVersion.Read(fp);
                        res.Add(pi);
                    }
                }
            }
            catch (Exception ex)
            {
                LogError("读取插件列表失败", ex.Message, ex.ToString());
            }
            return res;
        }

        /// <summary>null = 没设置（全部显示）；非 null = 白名单（文件名）。</summary>
        internal static HashSet<string> LoadVisible()
        {
            try
            {
                object o = Call("ajie.AssemblyMenuSelection", "Read", null);
                if (o == null) return null;
                return (HashSet<string>)o;
            }
            catch (Exception ex)
            {
                LogError("读取显示配置失败", ex.Message, ex.ToString());
                return null;
            }
        }

        internal static bool SaveVisible(string[] files, out string error)
        {
            error = "";
            try
            {
                Call("ajie.AssemblyMenuSelection", "Save", new object[] { files });
                return true;
            }
            catch (Exception ex)
            {
                Exception inner = ex.InnerException != null ? ex.InnerException : ex;
                error = inner.Message;
                return false;
            }
        }

        /// <summary>把新导入 / 新建的插件补进「显示」白名单（白名单不存在 = 全部显示，不用动）。
        /// 之前导入只 NotifyChanged 不补白名单 → 新插件默认不显示，用户以为丢了（2026-12-25 修）。</summary>
        internal static void AddVisible(params string[] fileNames)
        {
            try
            {
                if (fileNames == null || fileNames.Length == 0) return;
                HashSet<string> vis = LoadVisible();
                if (vis == null) return;
                bool changed = false;
                for (int i = 0; i < fileNames.Length; i++)
                {
                    string f = fileNames[i];
                    if (!string.IsNullOrEmpty(f) && vis.Add(f)) changed = true;
                }
                if (!changed) return;
                string[] arr = new string[vis.Count];
                vis.CopyTo(arr);
                string err;
                SaveVisible(arr, out err);
            }
            catch { }
        }

        internal static void NotifyChanged()
        {
            try { Call("ajie.AIPluginCatalog", "NotifyChanged", null); } catch { }
        }

        /// <summary>用ajie自己的校验器（TryReadPluginMetadata）：名称/xaml/代码三字段齐全、名称≤80。</summary>
        internal static bool Validate(string path, out string name, out string error)
        {
            name = "";
            error = "";
            try
            {
                object[] args = new object[] { path, null, null };
                bool ok = (bool)Call("ajie.AIPluginRuntime", "TryReadPluginMetadata", args);
                error = args[2] as string;
                if (ok)
                {
                    object def = args[1];
                    if (def != null)
                    {
                        PropertyInfo pn = def.GetType().GetProperty("Name");
                        if (pn != null) name = (string)pn.GetValue(def, null);
                    }
                }
                return ok;
            }
            catch (Exception ex)
            {
                Exception inner = ex.InnerException != null ? ex.InnerException : ex;
                error = inner.Message;
                return false;
            }
        }

        /// <summary>完整校验（XAML 解析 + CodeDom 编译）：ajie.AIPluginRuntime.TryReadPluginFile(path, validateCode:true)。</summary>
        internal static bool ValidateFull(string path, out string name, out string error)
        {
            name = "";
            error = "";
            try
            {
                object[] args = new object[] { path, true, null, null };
                bool ok = (bool)Call("ajie.AIPluginRuntime", "TryReadPluginFile", args);
                error = args[3] as string;
                if (ok)
                {
                    object def = args[2];
                    if (def != null)
                    {
                        PropertyInfo pn = def.GetType().GetProperty("Name");
                        if (pn != null) name = (string)pn.GetValue(def, null);
                    }
                }
                return ok;
            }
            catch (Exception ex)
            {
                Exception inner = ex.InnerException != null ? ex.InnerException : ex;
                error = inner.Message;
                return false;
            }
        }

        /// <summary>轻校验（JSON 解析 + XAML 解析，不编译，UI 线程调用，毫秒级）：definition 返回给后台编译用。</summary>
        internal static bool ValidateLight(string path, out object definition, out string name, out string error)
        {
            definition = null;
            name = "";
            error = "";
            try
            {
                object[] args = new object[] { path, false, null, null };
                bool ok = (bool)Call("ajie.AIPluginRuntime", "TryReadPluginFile", args);
                error = args[3] as string;
                object def = args[2];
                if (ok && def != null)
                {
                    definition = def;
                    PropertyInfo pn = def.GetType().GetProperty("Name");
                    if (pn != null) name = (string)pn.GetValue(def, null);
                }
                return ok;
            }
            catch (Exception ex)
            {
                Exception inner = ex.InnerException != null ? ex.InnerException : ex;
                error = inner.Message;
                return false;
            }
        }

        /// <summary>后台线程编译插件 C# 代码（CodeDom，0.3~2s）：不碰 UI，成功后类型进运行时缓存。</summary>
        internal static bool CompileBehavior(string codeBehind, out string error)
        {
            error = "";
            try
            {
                object[] args = new object[] { codeBehind, null, null };
                bool ok = (bool)Call("ajie.AIPluginRuntime", "TryCompileBehavior", args);
                error = args[2] as string;
                return ok;
            }
            catch (Exception ex)
            {
                Exception inner = ex.InnerException != null ? ex.InnerException : ex;
                error = inner.Message;
                return false;
            }
        }

        /// <summary>把插件名转成合法的文件名片段（去掉图标/非法字符），用于「时间戳_插件名.json」。</summary>
        internal static string SafeFilePart(string name)
        {
            try
            {
                string s = (name ?? "").Trim();
                int sp = s.IndexOf(' ');
                if (sp > 0 && sp <= 2 && !char.IsLetterOrDigit(s[0])) s = s.Substring(sp + 1).Trim();  // 去掉开头图标
                char[] bad = new char[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' };
                for (int i = 0; i < bad.Length; i++) s = s.Replace(bad[i], '_');
                if (s.Length > 40) s = s.Substring(0, 40);
                return s.Trim();
            }
            catch { return ""; }
        }

        /// <summary>校验 → 复制成时间戳_插件名文件名装进 orc\ai → 补进白名单 → NotifyChanged。返回目标路径；失败返回 null。</summary>
        internal static string ImportPlugin(string srcPath, out string error)
        {
            error = "";
            string name;
            if (!Validate(srcPath, out name, out error))
            {
                return null;
            }
            try
            {
                if (string.IsNullOrEmpty(_aiDir)) throw new InvalidOperationException("找不到 orc\\ai 目录。");
                Directory.CreateDirectory(_aiDir);
                string suffix = SafeFilePart(name);
                if (suffix.Length == 0) suffix = "plugin";
                string dest;
                do
                {
                    dest = Path.Combine(_aiDir, DateTime.Now.ToString("yyyyMMdd_HHmmss_ffffff") + "_" + suffix + ".json");
                    if (File.Exists(dest)) System.Threading.Thread.Sleep(1);
                }
                while (File.Exists(dest));
                File.Copy(srcPath, dest, false);
                try { AjieVersion.Ensure(dest); } catch { }   // 导入的插件没版本号就自动补 1.0.0
                AddVisible(Path.GetFileName(dest));
                NotifyChanged();
                return dest;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        /// <summary>读 ajie.PluginState 的字段（运行时/SDK 写的运行态）。</summary>
        private static object PluginStateField(string name)
        {
            try
            {
                if (_qk == null) return null;
                Type t = _qk.GetType("ajie.PluginState");
                if (t == null) return null;
                FieldInfo f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                return f == null ? null : f.GetValue(null);
            }
            catch { return null; }
        }

        /// <summary>只读诊断（不改任何状态）：返回一段给人和 AI 看的文本。</summary>
        internal static string Diagnose()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("【阿杰 · 卡住诊断】");
            sb.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            List<string> issues = new List<string>();
            try
            {
                if (_app == null) { sb.AppendLine("CorelDRAW：未连上（app=null）"); return sb.ToString(); }
                dynamic app = _app;

                object docObj = null;
                try { docObj = app.ActiveDocument; } catch { }
                if (docObj == null) sb.AppendLine("文档：无（ActiveDocument = null）");
                else
                {
                    dynamic doc = docObj;
                    string dname = ""; string unit = ""; int pages = 0; int selN = 0;
                    try { dname = (string)doc.Name; } catch { }
                    try { unit = doc.Unit.ToString(); } catch { }
                    try { pages = (int)doc.Pages.Count; } catch { }
                    try { object sr = app.ActiveSelectionRange; if (sr != null) selN = (int)((dynamic)sr).Count; } catch { }
                    sb.AppendLine("文档：" + (string.IsNullOrEmpty(dname) ? "(无名)" : dname) + " · 页数 " + pages + " · Unit=" + unit + " · 选区 " + selN + " 个");
                }

                bool opt = false, ev = true;
                try { opt = (bool)app.Optimization; } catch { }
                try { ev = (bool)app.EventsEnabled; } catch { }
                sb.AppendLine("Optimization=" + opt + " · EventsEnabled=" + ev);
                if (opt) issues.Add("Optimization=true（界面不刷新、各种提示静默）");
                if (!ev) issues.Add("EventsEnabled=false（事件被关掉）");

                object depthObj = PluginStateField("CommandDepth");
                int depth = 0;
                try { if (depthObj != null) depth = (int)depthObj; } catch { }
                sb.AppendLine("命令组深度（SDK 统计）：" + depth);
                if (depth > 0) issues.Add("有命令组没闭合（BeginCommandGroup 后没 EndCommandGroup，深度 " + depth + "）→ 撤销栈坏、文档可能关不掉");

                bool editing = false;
                try
                {
                    object sh = app.ActiveShape;
                    if (sh != null) editing = (bool)((dynamic)sh).Text.IsEditing;
                }
                catch { }
                if (editing) issues.Add("停在文字编辑状态（先按 Esc 或点空白退出）");
                sb.AppendLine("文字编辑态：" + (editing ? "是" : "否"));

                string op = PluginStateField("Op") as string;
                string plugin = PluginStateField("Plugin") as string;
                object stObj = PluginStateField("StartUtc");
                double secs = 0;
                try { if (stObj is DateTime) secs = (DateTime.UtcNow - (DateTime)stObj).TotalSeconds; } catch { }
                sb.AppendLine("正在运行：插件「" + (plugin ?? "") + "」" + (string.IsNullOrEmpty(op) ? "" : " · 操作「" + op + "」") +
                              (secs > 0 && secs < 3600 ? " · 已 " + secs.ToString("0.0") + " 秒" : ""));
                if (!string.IsNullOrEmpty(op) && secs > 10) issues.Add("有个插件操作跑了 " + secs.ToString("0") + " 秒还没结束（可能卡在循环里）");

                sb.AppendLine("问题：" + (issues.Count == 0 ? "未发现" : ""));
                for (int i = 0; i < issues.Count; i++) sb.AppendLine("  " + (i + 1) + ") " + issues[i]);
            }
            catch (Exception ex)
            {
                sb.AppendLine("诊断异常：" + ex.Message);
            }
            return sb.ToString();
        }

        /// <summary>「修复卡住」：先诊断（只读），再只修有问题的那几项，最后把「诊断 + 已修」报告写进 info。</summary>
        internal static bool ResetStuck(out string info)
        {
            string diag = Diagnose();
            StringBuilder fix = new StringBuilder();
            try
            {
                if (_app == null) { info = diag + "\n连不上 CorelDRAW，没法修。"; return false; }
                dynamic app = _app;

                bool opt = false, ev = true;
                try { opt = (bool)app.Optimization; } catch { }
                try { ev = (bool)app.EventsEnabled; } catch { }
                if (opt) { try { app.Optimization = false; fix.Append("Optimization→false；"); } catch { } }
                if (!ev) { try { app.EventsEnabled = true; fix.Append("EventsEnabled→true；"); } catch { } }

                int depth = 0;
                object d = PluginStateField("CommandDepth");
                try { if (d != null) depth = (int)d; } catch { }
                if (depth > 0)
                {
                    object docObj = null;
                    try { docObj = app.ActiveDocument; } catch { }
                    if (docObj != null)
                    {
                        int done = 0;
                        for (int i = 0; i < depth; i++)
                        {
                            try { ((dynamic)docObj).EndCommandGroup(); done++; } catch { break; }
                        }
                        if (done > 0)
                        {
                            fix.Append("补 EndCommandGroup()×" + done + "；");
                            try
                            {
                                Type t = _qk.GetType("ajie.PluginState");
                                FieldInfo f = t.GetField("CommandDepth");
                                if (f != null) f.SetValue(null, Math.Max(0, depth - done));
                            }
                            catch { }
                        }
                    }
                }

                try { app.Refresh(); fix.Append("Refresh()；"); } catch { }

                string fixedTxt = fix.Length == 0 ? "没有发现需要恢复的状态（命令组没卡、优化模式没开）。" : fix.ToString();
                info = diag + (diag.EndsWith("\n") ? "" : "\n") + "已修：" + fixedTxt;
                return true;
            }
            catch (Exception ex)
            {
                Exception inner = ex.InnerException != null ? ex.InnerException : ex;
                info = diag + "\n修复出错：" + inner.Message;
                return false;
            }
        }

        internal static IntPtr OwnerHandle()
        {
            try
            {
                if (_app != null && _app.AppWindow != null)
                {
                    int h = _app.AppWindow.Handle;
                    if (h != 0) return new IntPtr(h);
                }
            }
            catch { }
            try { return Process.GetCurrentProcess().MainWindowHandle; } catch { }
            return IntPtr.Zero;
        }

        internal static bool IsDarkTheme()
        {
            try
            {
                if (_app != null)
                {
                    object v = _app.GetApplicationPreferenceValue("WindowScheme", "Colors");
                    string s = v == null ? "" : v.ToString().ToLowerInvariant();
                    if (s.IndexOf("dark") >= 0 || s.IndexOf("black") >= 0) return true;
                    if (s.Length > 0) return false;
                }
            }
            catch { }
            return true;
        }

        /// <summary>…/orc 目录（ai 的上一级）。</summary>
        internal static string OrcDir
        {
            get
            {
                try
                {
                    if (!string.IsNullOrEmpty(_aiDir)) return Path.GetDirectoryName(_aiDir);
                    if (_qk != null) return Path.Combine(Path.GetDirectoryName(_qk.Location), "orc");
                }
                catch { }
                return "";
            }
        }

        /// <summary>错误日志：追加写 orc\logs\error-YYYYMMDD.log（UTF-8）。永不抛异常。</summary>
        internal static void LogError(string title, string message, string detail)
        {
            try
            {
                string orc = OrcDir;
                if (string.IsNullOrEmpty(orc)) return;
                string dir = Path.Combine(orc, "logs");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "error-" + DateTime.Now.ToString("yyyyMMdd") + ".log");
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("==================================================");
                sb.AppendLine("[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + (title ?? ""));
                sb.AppendLine("消息：" + (message ?? ""));
                if (!string.IsNullOrEmpty(detail)) sb.AppendLine(detail);
                lock (_ioLock) { File.AppendAllText(file, sb.ToString(), new UTF8Encoding(false)); }
            }
            catch { }
        }

        // ── 简易 key=value 状态文件：orc\ajie-ui.ini（记窗口位置等） ──
        private static string UiStatePath
        {
            get
            {
                string orc = OrcDir;
                if (string.IsNullOrEmpty(orc)) return "";
                return Path.Combine(orc, "ajie-ui.ini");
            }
        }

        internal static string UiStateGet(string key)
        {
            try
            {
                string p = UiStatePath;
                if (p.Length == 0 || !File.Exists(p)) return "";
                string[] lines = File.ReadAllLines(p, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    int eq = lines[i].IndexOf('=');
                    if (eq > 0 && lines[i].Substring(0, eq).Trim() == key) return lines[i].Substring(eq + 1).Trim();
                }
            }
            catch { }
            return "";
        }

        internal static void UiStateSet(string key, string val)
        {
            try
            {
                string p = UiStatePath;
                if (p.Length == 0) return;
                lock (_ioLock)
                {
                    Dictionary<string, string> kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (File.Exists(p))
                    {
                        string[] lines = File.ReadAllLines(p, Encoding.UTF8);
                        for (int i = 0; i < lines.Length; i++)
                        {
                            int eq = lines[i].IndexOf('=');
                            if (eq > 0) kv[lines[i].Substring(0, eq).Trim()] = lines[i].Substring(eq + 1).Trim();
                        }
                    }
                    kv[key] = val ?? "";
                    List<string> outLines = new List<string>();
                    foreach (KeyValuePair<string, string> e in kv) outLines.Add(e.Key + "=" + e.Value);
                    string dir = Path.GetDirectoryName(p);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllLines(p, outLines.ToArray(), new UTF8Encoding(false));
                }
            }
            catch { }
        }

        internal static void ShowMessage(string text)
        {
            AjieDialog.Info("提示", text);
        }

        /// <summary>该异常是不是「插件被编译出来的代码」抛的（由 ajie.AIPluginRuntime.IsPluginException 判断）。</summary>
        internal static bool IsPluginException(Exception ex)
        {
            try
            {
                object r = Call("ajie.AIPluginRuntime", "IsPluginException", new object[] { ex });
                return (r is bool) && (bool)r;
            }
            catch { return false; }
        }

        /// <summary>改名：自己实现（AjieRename，照ajie SetPluginObjectName 的规则），不再调 ajie 的 TryRenamePluginFile
        /// —— 在 CorelDRAW 进程里它会在 JToken.ToString(Formatting) 上抛 MissingMethodException。</summary>
        internal static bool RenamePlugin(string filePath, string newName, out string error)
        {
            return AjieRename.RenamePlugin(filePath, newName, out error);
        }

        /// <summary>运行一个插件（ajie AIPluginLauncher.RunAsync）。</summary>
        internal static void Launch(string filePath, Window owner)
        {
            IntPtr hwnd = OwnerHandle();
            if (hwnd == IntPtr.Zero && owner != null)
            {
                try { hwnd = new System.Windows.Interop.WindowInteropHelper(owner).Handle; } catch { }
            }
            try
            {
                object r = Call("ajie.AIPluginLauncher", "RunAsync", new object[] { filePath, hwnd });
                Task t = r as Task;
                if (t != null)
                {
                    t.ContinueWith(delegate(Task tt)
                    {
                        if (tt.IsFaulted)
                        {
                            Exception ex = tt.Exception != null ? tt.Exception.GetBaseException() : null;
                            ErrGuard.Report(ex, "插件运行失败");
                        }
                    });
                }
            }
            catch (Exception ex)
            {
                Exception inner = ex.InnerException != null ? ex.InnerException : ex;
                ErrGuard.Report(inner, "插件运行失败");
            }
        }
    }

    public class HostControl : Border
    {
        internal static HostControl Instance;

        private readonly StackPanel _panel;
        // 工具栏条目：直接插件 或 二级菜单（名称 ▾）
        private sealed class ToolbarEntry
        {
            public bool IsMenu;
            public string MenuName;
            public List<PluginInfo> MenuItems;
            public TextBlock Block;
        }
        private readonly List<ToolbarEntry> _entries = new List<ToolbarEntry>();
        // 自动折叠：空间不够时末尾显示「＋N」，点开列出被折叠的插件
        private TextBlock _moreBlock;
        private bool _fitting;
        // 折叠状态缓存：状态没变时不重建「＋N」TextBlock，避免弹窗锚点失效导致乱跳
        private int _lastKeep = -1;
        private int _lastHidden = -1;
        private bool _lastCompact = false;
        private double _lastAvail = -1;
        private bool _overflowOpen = false;
        private bool _configPending = false;
        // 配置变更监视：白名单 / 二级菜单文件被外部改了（另一个 CDR 实例保存、手动编辑）→ 自动重建工具栏
        private DateTime _visStamp = DateTime.MinValue;
        private DateTime _menuStamp = DateTime.MinValue;
        private readonly Brush _fg;
        private readonly Brush _dim;
        private readonly Brush _hover;

        public HostControl(corel.Application app)
        {
            Instance = this;
            ErrGuard.Install();   // 护栏最先装：后面任何一步出错都有兜底（不闪退）

            // ① dll 加载单独兜底：失败也留一个可点的提示，绝不把异常抛给 CDR 插件加载器
            bool dark = true;
            bool loaded = false;
            Exception loadErr = null;
            try
            {
                string dir = Path.GetDirectoryName(typeof(HostControl).Assembly.Location);
                Assembly qk = Assembly.LoadFrom(Path.Combine(dir, "ajie.dll"));
                AjieBridge.Init(qk, app);
                dark = AjieBridge.IsDarkTheme();
                loaded = true;
            }
            catch (Exception ex) { loadErr = ex; }

            _fg = new SolidColorBrush(dark ? Color.FromRgb(0xF0, 0xF0, 0xF0) : Color.FromRgb(0x20, 0x20, 0x20));
            _dim = new SolidColorBrush(dark ? Color.FromRgb(0x9B, 0x9B, 0x9B) : Color.FromRgb(0x88, 0x88, 0x88));
            // 鼠标悬停：文字变色（深色主题 -> 亮青；浅色主题 -> 深青）
            _hover = new SolidColorBrush(dark ? Color.FromRgb(0x8F, 0xE3, 0xD3) : Color.FromRgb(0x0E, 0x7A, 0x6B));

            // 宿主(HwndSource) 的底是白的 —— 深色主题下铺成工具栏同色（实测 CDR 深色工具栏 #262626）
            // 浅色主题保持透明（白底上就是对的）
            if (dark) Background = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x26));
            else Background = Brushes.Transparent;
            _panel = new StackPanel();
            _panel.Orientation = Orientation.Horizontal;
            _panel.VerticalAlignment = VerticalAlignment.Center;
            Child = _panel;
            SizeChanged += delegate { try { ApplyAutoWidth(); FitToWidth(); } catch { } };
            Loaded += delegate { try { ApplyAutoWidth(); FitToWidth(); StartWidthWatch(); } catch { } };
            // ④ 卸载时置 null：下次 Loaded 才会重建定时器（否则宽度不再跟随窗口）
            Unloaded += delegate { try { if (_widthTimer != null) { _widthTimer.Stop(); _widthTimer = null; } } catch { } };

            if (!loaded)
            {
                // dll 加载失败：弹阿杰错误窗 + 工具栏留红色可点提示；不抛异常给 CDR
                try { ErrGuard.Report(loadErr, "阿杰插件加载失败"); } catch { }
                try { AjieBridge.LogError("阿杰插件加载失败", loadErr == null ? "" : loadErr.Message, loadErr == null ? "" : loadErr.ToString()); } catch { }
                TextBlock bad = new TextBlock();
                bad.Text = "阿杰（加载失败·点此看原因）";
                bad.Foreground = new SolidColorBrush(Colors.OrangeRed);
                bad.FontSize = 13;
                bad.Margin = new Thickness(7, 0, 7, 0);
                bad.Cursor = Cursors.Hand;
                bad.MouseLeftButtonUp += delegate { try { ErrGuard.Report(loadErr, "阿杰插件加载失败"); } catch { } };
                _panel.Children.Add(bad);
                return;
            }

            Rebuild();
            StartWidthWatch();
        }

        /// <summary>重建工具栏： 「阿杰」 + 二级菜单（名称 ▾）+ 可见插件依次排开（纯文字）。</summary>
        public void Rebuild()
        {
            try
            {
                _panel.Children.Clear();
                _entries.Clear();
                _moreBlock = null;
                _lastKeep = -1;
                _lastHidden = -1;
                _lastCompact = false;
                _lastAvail = -1;
                _visStamp = ConfigStamp("assembly-radial-menu.json");
                _menuStamp = ConfigStamp("ajie-menus.json");

                TextBlock head = MakeText("阿杰", true, delegate { OpenSettings(); });
                head.ToolTip = "插件管理：显示/隐藏 · 二级菜单 · 拖拽排序 · 导入 JSON · 运行";
                _panel.Children.Add(head);

                TextBlock sep = new TextBlock();
                sep.Text = "│";
                sep.Foreground = _dim;
                sep.FontSize = 15;
                sep.Margin = new Thickness(3, 0, 3, 0);
                sep.VerticalAlignment = VerticalAlignment.Center;
                _panel.Children.Add(sep);

                ToolbarConfig cfg = AjieMenus.Load();
                List<PluginInfo> list = AjieMenus.ApplyOrder(AjieBridge.LoadPlugins(), cfg.Order);
                HashSet<string> vis = AjieBridge.LoadVisible();

                // 1) 二级菜单（手动添加的）：先按菜单顺序摆；菜单里的插件顺序 = 菜单自己的 Items 顺序（拖拽定的）
                Dictionary<string, PluginInfo> byFile = new Dictionary<string, PluginInfo>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < list.Count; i++) byFile[list[i].File] = list[i];
                for (int m = 0; m < cfg.Menus.Count; m++)
                {
                    ToolMenu menu = cfg.Menus[m];
                    List<PluginInfo> items = new List<PluginInfo>();
                    for (int k = 0; k < menu.Items.Count; k++)
                    {
                        PluginInfo p;
                        if (!byFile.TryGetValue(menu.Items[k], out p)) continue;
                        if (vis != null && !vis.Contains(p.File)) continue;
                        items.Add(p);
                    }
                    AddMenuEntry(menu.Name, items);
                }

                // 2) 没被放进任何菜单的可见插件（按 Order 顺序）
                for (int i = 0; i < list.Count; i++)
                {
                    PluginInfo p = list[i];
                    if (vis != null && !vis.Contains(p.File)) continue;
                    if (AjieMenus.InAnyMenu(cfg, p.File)) continue;
                    string path = p.Path;
                    TextBlock tb = MakeText(p.Name, false, delegate { AjieBridge.Launch(path, null); });
                    tb.ToolTip = p.Name + "\n" + p.File;
                    tb.Tag = p;   // 折叠菜单里要知道是哪个插件
                    ToolbarEntry en = new ToolbarEntry();
                    en.IsMenu = false;
                    en.Block = tb;
                    _panel.Children.Add(tb);
                    _entries.Add(en);
                }

                if (_entries.Count == 0)
                {
                    TextBlock none = new TextBlock();
                    none.Text = "（未显示插件）";
                    none.Foreground = _dim;
                    none.FontSize = 13;
                    none.Margin = new Thickness(4, 0, 4, 0);
                    none.VerticalAlignment = VerticalAlignment.Center;
                    _panel.Children.Add(none);
                }
                try { Dispatcher.BeginInvoke(new Action(delegate { FitToWidth(); }), DispatcherPriority.Loaded); } catch { }
            }
            catch (Exception ex)
            {
                try { AjieBridge.LogError("重建工具栏失败", ex.Message, ex.ToString()); } catch { }
            }
        }

        /// <summary>往工具栏加一个二级菜单条目：显示为「菜单名 ▾」，点开是插件列表。</summary>
        private void AddMenuEntry(string menuName, List<PluginInfo> items)
        {
            ToolbarEntry en = new ToolbarEntry();
            en.IsMenu = true;
            en.MenuName = menuName;
            en.MenuItems = items;
            ToolbarEntry captured = en;
            TextBlock tb = MakeText(menuName + " ▾", true, delegate { ShowMenuDropdown(captured); });
            tb.ToolTip = "二级菜单「" + menuName + "」：" + (items == null ? 0 : items.Count) + " 个插件\n点击打开，选一个运行";
            en.Block = tb;
            _panel.Children.Add(tb);
            _entries.Add(en);
        }

        /// <summary>二级菜单点开的弹出列表：列出菜单里的插件，点名字直接运行。</summary>
        private void ShowMenuDropdown(ToolbarEntry en)
        {
            try
            {
                ContextMenu cm = BuildMenuDropdown(en);
                if (cm == null) return;
                cm.PlacementTarget = en.Block;
                cm.Placement = PlacementMode.Bottom;
                cm.IsOpen = true;
            }
            catch { }
        }


        // 深色菜单模板（2026-12-23 v1.23）：系统默认 ContextMenu 模板左侧带一条浅色「图标栏」矩形（#F1F1F1）
        // 只改 Background/Foreground 去不掉 → 整个 ControlTemplate 换掉，保证纯深色、无白块。
        private const string DarkMenuTemplateXaml =
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type ContextMenu}'>" +
            "<Border Background='#1A1F25' BorderBrush='#2A3038' BorderThickness='1' Padding='3' CornerRadius='6' SnapsToDevicePixels='True'>" +
            "<ScrollViewer VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled' Focusable='False'>" +
            "<StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>" +
            "</ScrollViewer></Border></ControlTemplate>";

        // 深色 MenuItem 模板：悬停深灰底 + 亮青字；带 Popup 支持二级子菜单（「＋N」折叠菜单里的二级菜单）。
        private const string DarkMenuItemTemplateXaml =
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type MenuItem}'>" +
            "<Grid><Border x:Name='Bd' Background='Transparent' CornerRadius='4' Padding='10,5,14,5' SnapsToDevicePixels='True'>" +
            "<Grid><Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>" +
            "<ContentPresenter ContentSource='Header' RecognizesAccessKey='True' VerticalAlignment='Center'/>" +
            "<TextBlock Grid.Column='1' Text='{TemplateBinding InputGestureText}' Foreground='#7E908D' Margin='18,0,0,0' VerticalAlignment='Center'/>" +
            "</Grid></Border>" +
            "<Popup x:Name='PART_Popup' Placement='Right' HorizontalOffset='-4' VerticalOffset='-4' IsOpen='{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}' AllowsTransparency='True' Focusable='False'>" +
            "<Border Background='#1A1F25' BorderBrush='#2A3038' BorderThickness='1' Padding='3' CornerRadius='6' Margin='6,0,0,4'>" +
            "<ScrollViewer VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled' Focusable='False'>" +
            "<StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>" +
            "</ScrollViewer></Border></Popup></Grid>" +
            "<ControlTemplate.Triggers>" +
            "<Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Bd' Property='Background' Value='#2A3038'/><Setter Property='Foreground' Value='#8FE3D3'/></Trigger>" +
            "<Trigger Property='IsEnabled' Value='False'><Setter Property='Foreground' Value='#7A8583'/></Trigger>" +
            "</ControlTemplate.Triggers></ControlTemplate>";

        /// <summary>深色 ContextMenu 样式：换掉系统模板（系统模板左侧自带浅色图标栏 → 白块），与阿杰深色主题一致。</summary>
        internal static Style BuildDarkMenuStyle()
        {
            Style st = new Style(typeof(ContextMenu));
            Setter bg = new Setter(ContextMenu.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0x1A, 0x1F, 0x25)));
            Setter bd = new Setter(ContextMenu.BorderBrushProperty, new SolidColorBrush(Color.FromRgb(0x2A, 0x30, 0x38)));
            Setter th = new Setter(ContextMenu.BorderThicknessProperty, new Thickness(1));
            Setter fg = new Setter(ContextMenu.ForegroundProperty, new SolidColorBrush(Color.FromRgb(0xED, 0xEF, 0xF2)));
            st.Setters.Add(bg); st.Setters.Add(bd); st.Setters.Add(th); st.Setters.Add(fg);
            try { st.Setters.Add(new Setter(Control.TemplateProperty, System.Windows.Markup.XamlReader.Parse(DarkMenuTemplateXaml))); } catch { }
            return st;
        }

        /// <summary>深色 MenuItem 样式（换模板：悬停深灰底 + 亮青字，不带系统浅色高亮）。</summary>
        internal static Style BuildDarkMenuItemStyle()
        {
            Style st = new Style(typeof(MenuItem));
            try { st.Setters.Add(new Setter(Control.TemplateProperty, System.Windows.Markup.XamlReader.Parse(DarkMenuItemTemplateXaml))); } catch { }
            return st;
        }

        /// <summary>给菜单挂上深色模板（MenuItem 请用 NewDarkMenuItem 建）。</summary>
        internal static void ApplyDarkMenuStyles(ContextMenu cm)
        {
            if (cm == null) return;
            try { cm.Style = BuildDarkMenuStyle(); } catch { }
        }

        /// <summary>深色分隔线（旧版：直接给 Border —— 放进 cm.Items 会被包进 MenuItem，多出空行且缩进错位，保留兼容）。</summary>
        internal static Border NewDarkSeparator()
        {
            Border line = new Border();
            line.Height = 1;
            line.Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x30, 0x38));
            line.Margin = new Thickness(6, 4, 6, 4);
            return line;
        }

        private const string DarkSeparatorTemplateXaml =
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type Separator}'>" +
            "<Border Height='1' Background='#2A3038' Margin='10,4,14,4' SnapsToDevicePixels='True'/></ControlTemplate>";

        /// <summary>真正的 Separator：MenuBase 不会把它再包进 MenuItem，因此不会多出一行空白；左右边距与 MenuItem 文字对齐。</summary>
        internal static Separator NewDarkMenuSeparator()
        {
            Separator sep = new Separator();
            try { sep.Template = System.Windows.Markup.XamlReader.Parse(DarkSeparatorTemplateXaml) as ControlTemplate; } catch { }
            return sep;
        }

        /// <summary>新建一个带深色模板的 MenuItem（不依赖 ItemContainerStyle，避免误套到 Separator 上）。</summary>
        internal static MenuItem NewDarkMenuItem()
        {
            MenuItem mi = new MenuItem();
            try { mi.Style = BuildDarkMenuItemStyle(); } catch { }
            return mi;
        }
        /// <summary>给二级菜单建一个 ContextMenu（测试也能用）。</summary>
        private ContextMenu BuildMenuDropdown(ToolbarEntry en)
        {
            try
            {
                ContextMenu cm = new ContextMenu();
                ApplyDarkMenuStyles(cm);
                if (en.MenuItems == null || en.MenuItems.Count == 0)
                {
                    MenuItem none = NewDarkMenuItem();
                    none.Header = "（菜单里还没有显示中的插件）";
                    none.IsEnabled = false;
                    cm.Items.Add(none);
                }
                else
                {
                    for (int i = 0; i < en.MenuItems.Count; i++)
                    {
                        PluginInfo p = en.MenuItems[i];
                        MenuItem mi = NewDarkMenuItem();
                        mi.Header = p.Name;
                        mi.ToolTip = p.File;
                        string path = p.Path;
                        mi.Click += delegate { AjieBridge.Launch(path, null); };
                        cm.Items.Add(mi);
                    }
                }
                return cm;
            }
            catch { return null; }
        }

        // ───── 自动撑满整行：工具栏宽度 = 我们控件的「期望宽度」─────
        // 实测：CorelDRAW 的 toolbar 宽度跟着 wpfhost 的 DesiredSize 走（小逸 1517px、ymxkDoc 3366px）。
        // 我们把 Width 设成主窗口宽度 - 48 → DesiredSize 变大 → CDR 把整条工具栏拉到整行宽。

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT r);

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);

        private DispatcherTimer _widthTimer;

        private static int WindowWidth(IntPtr h)
        {
            if (h == IntPtr.Zero) return 0;
            try
            {
                RECT r;
                if (!GetWindowRect(h, out r)) return 0;
                return r.Right - r.Left;
            }
            catch { return 0; }
        }

        /// <summary>工具栏可用宽度（DIP）：CorelDRAW 主窗口宽度（物理像素 → DIP）留 48 边距；量不到返回 ∞（退化为不折叠）。</summary>
        internal double AvailableWidth()
        {
            try
            {
                int w = WindowWidth(AjieBridge.OwnerHandle());
                if (w < 320)
                {
                    // 兜底：取不到 AppWindow 时，从自己的 HwndSource 向上找顶层窗口（也方便离屏测试）
                    HwndSource hs = PresentationSource.FromVisual(this) as HwndSource;
                    if (hs != null && hs.Handle != IntPtr.Zero)
                    {
                        IntPtr root = GetAncestor(hs.Handle, 2);   // GA_ROOT
                        if (root != IntPtr.Zero) w = WindowWidth(root);
                    }
                }
                if (w >= 320)
                {
                    double scale = DpiScale();
                    if (scale <= 0 || double.IsNaN(scale) || double.IsInfinity(scale)) scale = 1.0;
                    double avail = w / scale - 48;
                    if (avail >= 200) return avail;
                }
            }
            catch { }
            return double.PositiveInfinity;
        }

        /// <summary>宽度按内容自然展开（Width=NaN，不写死）；MaxWidth 只当作「主窗口可见宽度」上限：
        /// 装得下就保持自然宽，装不下由 FitToWidth 把末尾折成「＋N」——末尾不再被裁切。</summary>
        /// <summary>宽度完全按内容自适应（Width=NaN、MaxWidth=∞），不再人为设上限。
        /// 只有当插件多到真的超过 CorelDRAW 窗口宽度时，FitToWidth 才先压缩间距、再兜底折「＋N」防硬裁。</summary>
        internal void ApplyAutoWidth()
        {
            try
            {
                if (!double.IsNaN(Width)) Width = double.NaN;
                if (!double.IsPositiveInfinity(MaxWidth)) MaxWidth = double.PositiveInfinity;
            }
            catch { }
        }

        /// <summary>当前屏的物理像素/DIP 比例（100% 缩放 = 1.0；量不到按 1.0）。</summary>
        private double DpiScale()
        {
            try
            {
                HwndSource hs = PresentationSource.FromVisual(this) as HwndSource;
                if (hs != null && hs.CompositionTarget != null)
                {
                    double s = hs.CompositionTarget.TransformToDevice.M11;
                    if (s > 0 && !double.IsNaN(s) && !double.IsInfinity(s)) return s;
                }
            }
            catch { }
            try
            {
                double d = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                if (d > 0 && !double.IsNaN(d) && !double.IsInfinity(d)) return d;
            }
            catch { }
            return 1.0;
        }

        private void StartWidthWatch()
        {
            try
            {
                if (_widthTimer != null) return;
                _widthTimer = new DispatcherTimer();
                _widthTimer.Interval = TimeSpan.FromMilliseconds(1500);
                _widthTimer.Tick += delegate
                {
                    // 只在可用宽度真的变了时才重排；宽度不变就别碰「＋N」控件，否则弹窗锚点会被反复销毁重建
                    try
                    {
                        double a = AvailableWidth();
                        if (Math.Abs(a - _lastAvail) > 0.5)
                        {
                            _lastAvail = a;
                            ApplyAutoWidth();
                            FitToWidth();
                        }
                    }
                    catch { }
                    // 弹窗开着时暂缓重建，等菜单关了再补，避免菜单在眼前被抽掉
                    try { if (!_overflowOpen) CheckConfigChanged(); } catch { }
                };
                _widthTimer.Start();
            }
            catch { }
        }

        private static DateTime ConfigStamp(string fileName)
        {
            try
            {
                string orc = AjieBridge.OrcDir;
                if (string.IsNullOrEmpty(orc)) return DateTime.MinValue;
                string p = Path.Combine(orc, fileName);
                return File.Exists(p) ? File.GetLastWriteTimeUtc(p) : DateTime.MinValue;
            }
            catch { return DateTime.MinValue; }
        }

        /// <summary>白名单 / 二级菜单文件被外部改动（另一个 CDR 实例保存、手动编辑）→ 自动重建工具栏，避免停在旧状态。</summary>
        private void CheckConfigChanged()
        {
            try
            {
                DateTime v = ConfigStamp("assembly-radial-menu.json");
                DateTime m = ConfigStamp("ajie-menus.json");
                if (v == _visStamp && m == _menuStamp) return;
                if (_overflowOpen) { _configPending = true; return; }
                Rebuild();
            }
            catch { }
        }

        // ───── 宽度折叠：排不下时末尾显示「＋N」 ─────

        private static double MoreWidth(int count)
        {
            TextBlock t = new TextBlock();
            t.Text = "＋" + count;
            t.FontSize = 15;
            t.Margin = new Thickness(7, 0, 7, 0);
            t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return t.DesiredSize.Width;
        }

        /// <summary>统一设工具栏文字的字号与左右间距（compact=true 为紧凑自适应档）。</summary>
        private void ApplySpacing(bool compact)
        {
            double m = compact ? 4 : 7;
            double fs = compact ? 14 : 15;
            for (int i = 0; i < _panel.Children.Count; i++)
            {
                TextBlock tb = _panel.Children[i] as TextBlock;
                if (tb == null || tb.Text == "│") continue;
                tb.FontSize = fs;
                tb.Margin = new Thickness(m, 0, m, 0);
                tb.InvalidateMeasure();   // 强制重算 DesiredSize，否则 Measure(∞) 会用缓存旧宽度
            }
            _panel.InvalidateMeasure();
        }

        private double MeasuredPanelWidth()
        {
            _panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = 0;
            for (int i = 0; i < _panel.Children.Count; i++)
            {
                UIElement c = _panel.Children[i] as UIElement;
                if (c != null) w += c.DesiredSize.Width;
            }
            return w;
        }

        /// <summary>自适应：按内容自然宽全部显示；仅当真超过 CDR 主窗可用宽时，
        /// 先压缩间距/字号，仍装不下才兜底折末尾为「＋N」，绝不把末尾硬裁。</summary>
        internal void FitToWidth()
        {
            if (_fitting) return;
            double avail = AvailableWidth();
            if (double.IsNaN(avail) || avail <= 0 || _entries.Count == 0) return;
            _lastAvail = avail;
            _fitting = true;
            try
            {
                // 保留旧的「＋N」控件引用：若算出的折叠状态没变就原样放回去，绝不销毁重建
                TextBlock oldMore = _moreBlock;
                if (oldMore != null) { _panel.Children.Remove(oldMore); _moreBlock = null; }
                for (int i = 0; i < _entries.Count; i++)
                {
                    TextBlock eb = _entries[i].Block;
                    if (eb != null && !_panel.Children.Contains(eb)) _panel.Children.Add(eb);
                }
                ApplySpacing(false);
                if (MeasuredPanelWidth() <= avail + 0.5)   // 标准间距装得下 → 全部显示
                {
                    _lastKeep = _entries.Count; _lastHidden = 0; _lastCompact = false;
                    return;
                }

                ApplySpacing(true);                         // 紧凑档再试，尽量不折
                if (MeasuredPanelWidth() <= avail + 0.5)
                {
                    _lastKeep = _entries.Count; _lastHidden = 0; _lastCompact = true;
                    return;
                }

                // 实在装不下才折成「＋N」
                double baseW = 0;
                for (int i = 0; i < _panel.Children.Count && i < 2; i++)
                {
                    UIElement c = _panel.Children[i] as UIElement;
                    if (c != null) baseW += c.DesiredSize.Width;   // 「阿杰」+ 分隔符
                }
                int n = _entries.Count;
                double[] pref = new double[n + 1];
                for (int i = 0; i < n; i++) pref[i + 1] = pref[i] + _entries[i].Block.DesiredSize.Width;
                int keep = -1;
                for (int k = n; k >= 0; k--)
                {
                    double w = baseW + pref[k] + (k < n ? MoreWidth(n - k) : 0);
                    if (w <= avail + 0.5) { keep = k; break; }
                }
                if (keep < 0) keep = 0;
                if (keep == n)
                {
                    _lastKeep = n; _lastHidden = 0; _lastCompact = true;
                    return;          // 全部装得下 → 不用折叠
                }

                for (int i = n - 1; i >= keep; i--) { TextBlock eb = _entries[i].Block; if (eb != null) _panel.Children.Remove(eb); }
                int hidden = n - keep;
                TextBlock more = null;
                if (oldMore != null && _lastKeep == keep && _lastHidden == hidden && _lastCompact)
                {
                    // 状态没变 → 复用同一个 TextBlock（弹窗 PlacementTarget 保持稳定）
                    more = oldMore;
                }
                else
                {
                    more = MakeText("＋" + hidden, true, delegate { ShowOverflowMenu(more, keep, hidden); });
                    more.ToolTip = "还有 " + hidden + " 个插件没显示（工具栏位置不够）\n点这里看列表、直接运行";
                }
                _panel.Children.Add(more);
                ApplySpacing(true);
                _moreBlock = more;
                _lastKeep = keep; _lastHidden = hidden; _lastCompact = true;
            }
            catch { }
            finally { _fitting = false; }
        }

        /// <summary>「＋N」的弹出菜单：列出被折叠的插件/菜单，点名字直接运行。</summary>
        private void ShowOverflowMenu(TextBlock anchor, int start, int count)
        {
            try
            {
                ContextMenu cm = new ContextMenu();
                ApplyDarkMenuStyles(cm);
                for (int i = start; i < start + count && i < _entries.Count; i++)
                {
                    ToolbarEntry e = _entries[i];
                    if (e.IsMenu)
                    {
                        MenuItem mm = NewDarkMenuItem();
                        mm.Header = e.MenuName + " ▾";
                        if (e.MenuItems == null || e.MenuItems.Count == 0)
                        {
                            MenuItem none = NewDarkMenuItem();
                            none.Header = "（菜单里还没有显示中的插件）";
                            none.IsEnabled = false;
                            mm.Items.Add(none);
                        }
                        else
                        {
                            for (int k = 0; k < e.MenuItems.Count; k++)
                            {
                                PluginInfo p = e.MenuItems[k];
                                MenuItem sub = NewDarkMenuItem();
                                sub.Header = p.Name;
                                sub.ToolTip = p.File;
                                string path = p.Path;
                                sub.Click += delegate { AjieBridge.Launch(path, null); };
                                mm.Items.Add(sub);
                            }
                        }
                        cm.Items.Add(mm);
                    }
                    else
                    {
                        // 直接插件条目：从 _entries 里无法拿回 PluginInfo（只有 Block）→ 用 Block.ToolTip 第二行（文件名）找
                        // 这里用一个简单办法：直接触发 Block 的点击 = 用它的 OnClick 太绕；改由 Block 的 Tag 存 PluginInfo
                        PluginInfo p = e.Block == null ? null : e.Block.Tag as PluginInfo;
                        if (p == null) continue;
                        MenuItem mi = NewDarkMenuItem();
                        mi.Header = p.Name;
                        mi.ToolTip = p.File;
                        string path = p.Path;
                        mi.Click += delegate { AjieBridge.Launch(path, null); };
                        cm.Items.Add(mi);
                    }
                }
                cm.Items.Add(NewDarkMenuSeparator());
                MenuItem all = NewDarkMenuItem();
                all.Header = "打开插件管理…";
                all.Click += delegate { OpenSettings(); };
                cm.Items.Add(all);
                // 固定弹窗位置（AbsolutePoint + 屏幕工作区钳制），不交给 WPF 自动翻转，否则会在上下之间来回跳
                Point pt = anchor.PointToScreen(new Point(0, anchor.ActualHeight));
                double scale = DpiScale();
                double sx = pt.X / scale;
                double sy = pt.Y / scale;
                Rect work = SystemParameters.WorkArea;
                double estH = Math.Min(420, 30 * (count + 2) + 16);
                double estW = 220;
                double x = Math.Max(work.Left, Math.Min(sx, work.Right - estW));
                double y = sy + 4;
                if (y + estH > work.Bottom && sy - 4 - estH >= work.Top) y = sy - 4 - estH;
                cm.Placement = PlacementMode.AbsolutePoint;
                cm.PlacementRectangle = new Rect(x, y, 0, 0);
                cm.HorizontalOffset = 0;
                cm.VerticalOffset = 0;

                _overflowOpen = true;
                cm.Closed += delegate
                {
                    _overflowOpen = false;
                    if (_configPending)
                    {
                        _configPending = false;
                        try { CheckConfigChanged(); } catch { }
                    }
                };
                cm.IsOpen = true;
            }
            catch { }
        }

        private TextBlock MakeText(string text, bool bold, Action onClick)
        {
            TextBlock tb = new TextBlock();
            tb.Text = text;
            tb.FontSize = 15;
            tb.Foreground = _fg;
            tb.Background = Brushes.Transparent;
            tb.Margin = new Thickness(7, 0, 7, 0);
            tb.VerticalAlignment = VerticalAlignment.Center;
            tb.Cursor = Cursors.Hand;
            if (bold) tb.FontWeight = FontWeights.SemiBold;
            tb.MouseLeftButtonUp += delegate
            {
                try { onClick(); }
                catch (Exception ex)
                {
                    Exception inner = ex.InnerException != null ? ex.InnerException : ex;
                    AjieBridge.ShowMessage("出错：" + inner.Message);
                }
            };
            tb.MouseEnter += delegate
            {
                tb.TextDecorations = TextDecorations.Underline;
                tb.Foreground = _hover;
            };
            tb.MouseLeave += delegate
            {
                tb.TextDecorations = null;
                tb.Foreground = _fg;
            };
            return tb;
        }

        private static SettingsWindow _settings;

        /// <summary>插件（如「插件导入」的「菜单设置」按钮）通过 ajie.AIPluginWindow.OpenConfiguration 转进来的入口。</summary>
        public void ShowSettingsFromOutside()
        {
            if (Dispatcher.CheckAccess())
            {
                OpenSettings();
            }
            else
            {
                Dispatcher.BeginInvoke(new Action(OpenSettings));
            }
        }

        private void OpenSettings()
        {
            try
            {
                if (_settings != null && _settings.IsLoaded)
                {
                    _settings.Activate();
                    return;
                }
                _settings = new SettingsWindow();
                _settings.Closed += delegate { _settings = null; };
                _settings.Show();
            }
            catch (Exception ex)
            {
                try { ErrGuard.Report(ex, "打开插件管理失败"); } catch { }
            }
        }
    }
}
