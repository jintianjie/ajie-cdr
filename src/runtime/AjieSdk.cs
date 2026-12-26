// AjieSdk —— 给插件作者（AI）用的薄 SDK：把「事务 / 单位 / 判空 / 防连点 / 报错 / 配置 / 线程」封成函数。
// 用法（照 AI 投喂卡）： ajie.PluginHost.Attach(context, "撤销名", DoWork);
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ajie
{
    /// <summary>宿主启动时注入的钩子（AjieHost）。没设 → 退回系统 MessageBox。</summary>
    public static class Hooks
    {
        public static Action<Exception, string> OnError;
        public static Action<string, bool> OnSay;
    }

    /// <summary>插件运行态（诊断 / 看门狗用）：当前插件、当前操作、命令组深度、打开着的插件窗口数。</summary>
    public static class PluginState
    {
        public static string Plugin = "";
        public static string Op = "";
        public static DateTime StartUtc = DateTime.MinValue;
        public static int CommandDepth = 0;
        public static int OpenCount = 0;
    }

    /// <summary>插件薄 SDK：一个 Attach 接完所有，业务只写「做什么」。</summary>
    public static class PluginHost
    {
        private static readonly object BusyLock = new object();
        private static bool _busy;
        private static readonly HashSet<Window> Wired = new HashSet<Window>();

        /// <summary>当前正在跑的操作（诊断/看门狗用）。</summary>
        public static string CurrentOp { get; private set; }
        public static DateTime CurrentOpStart { get; private set; }

        /// <summary>单按钮模板：接好 btnRun → body；btnClose / btnToggle / 窗口拖动 / 防连点。</summary>
        public static void Attach(AiPluginContext ctx, string undoName, Action<dynamic> body)
        {
            if (ctx == null) return;
            Button run = Find<Button>(ctx.Window, "btnRun");
            if (run != null)
            {
                run.Click += delegate { Run(ctx.Window, undoName, body); };
            }
            WireCommon(ctx);
        }

        /// <summary>多按钮模板：把一个按钮接到「Run」（名字 = XAML 的 x:Name）。</summary>
        public static void On(AiPluginContext ctx, string buttonName, string undoName, Action<dynamic> body)
        {
            if (ctx == null) return;
            Button b = Find<Button>(ctx.Window, buttonName);
            if (b != null)
            {
                b.Click += delegate { Run(ctx.Window, undoName, body); };
            }
            WireCommon(ctx);
        }

        private static void WireCommon(AiPluginContext ctx)
        {
            Window win = ctx.Window;
            if (win == null) return;
            lock (Wired)
            {
                if (Wired.Contains(win)) return;
                Wired.Add(win);
            }
            try
            {
                Button close = Find<Button>(win, "btnClose");
                if (close != null) close.Click += delegate { try { ctx.Close(); } catch { } };

                Button tg = Find<Button>(win, "btnToggle");
                if (tg != null) tg.Click += delegate { Toggle(win); };

                win.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    if (e.ButtonState == MouseButtonState.Pressed)
                    {
                        try { win.DragMove(); } catch { }
                    }
                };
                win.Closed += delegate
                {
                    lock (Wired) { try { Wired.Remove(win); } catch { } }
                };
            }
            catch { }
        }

        private static void Toggle(Window win)
        {
            try
            {
                FrameworkElement main = Find<FrameworkElement>(win, "MainContent");
                System.Windows.Shapes.Path icon = Find<System.Windows.Shapes.Path>(win, "ToggleIcon");
                if (main == null) return;
                bool vis = main.Visibility == Visibility.Visible;
                main.Visibility = vis ? Visibility.Collapsed : Visibility.Visible;
                if (icon != null) icon.Data = Geometry.Parse(vis ? "M2,4 L14,4 M2,9 L14,9" : "M2,6 L14,6");
            }
            catch { }
        }

        /// <summary>跑业务：判文档 → BeginCommandGroup → 毫米 → body(app) → 出错 Undo + 阿杰错误窗 → 还原 Unit / End / 关 Optimization。</summary>
        public static void Run(Window win, string undoName, Action<dynamic> body)
        {
            if (body == null) return;
            lock (BusyLock)
            {
                if (_busy) return;      // 防连点
                _busy = true;
            }
            try
            {
                object o = allClass1.setApp;
                if (o == null) { Ui.Say(win, "还没连上 CorelDRAW，请重启 CorelDRAW 再试。"); return; }

                dynamic app = o;
                object docObj = null;
                try { docObj = app.ActiveDocument; } catch { }
                if (docObj == null) { Ui.Say(win, "请先打开或新建一个文档。"); return; }
                dynamic doc = docObj;

                object prevUnit = null;
                try { prevUnit = doc.Unit; } catch { }

                bool began = false;
                try
                {
                    try { doc.BeginCommandGroup(string.IsNullOrEmpty(undoName) ? "阿杰插件" : undoName); began = true; try { PluginState.CommandDepth++; } catch { } } catch { }
                    try { doc.Unit = 3; } catch { }          // 3 = 毫米
                    CurrentOp = string.IsNullOrEmpty(undoName) ? "阿杰插件" : undoName;
                    CurrentOpStart = DateTime.Now;
                    try { PluginState.Op = CurrentOp; PluginState.StartUtc = DateTime.UtcNow; } catch { }
                    body((dynamic)app);
                }
                catch (Exception ex)
                {
                    try { if (began) doc.Undo(); } catch { }
                    try { Ui.Error(win, ex, string.IsNullOrEmpty(undoName) ? "插件出错" : undoName); } catch { }
                }
                finally
                {
                    CurrentOp = null;
                    try { if (prevUnit != null) doc.Unit = prevUnit; } catch { }
                    try { if (began) doc.EndCommandGroup(); } catch { }
                    try { if (began) { PluginState.CommandDepth--; if (PluginState.CommandDepth < 0) PluginState.CommandDepth = 0; } } catch { }
                    try { PluginState.Op = ""; } catch { }
                    try { if (app.Optimization) app.Optimization = false; } catch { }
                }
            }
            catch (Exception ex)
            {
                try { Ui.Error(win, ex, "插件出错"); } catch { }
            }
            finally
            {
                lock (BusyLock) { _busy = false; }
            }
        }

        /// <summary>后台线程跑 body（异常自动上报）。body 里不要碰界面；要改界面用它 → 用 Ui(win, delegate { ... }) 封送。</summary>
        public static void Bg(Window win, Action body)
        {
            if (body == null) return;
            try
            {
                System.Threading.Thread t = new System.Threading.Thread(delegate()
                {
                    try { body(); }
                    catch (Exception ex) { try { Ui.Error(win, ex, "后台任务出错"); } catch { } }
                });
                t.IsBackground = true;
                t.Start();
            }
            catch (Exception ex) { try { Ui.Error(win, ex, "后台任务出错"); } catch { } }
        }

        /// <summary>把一段界面操作封送回 UI 线程（在后台线程里必须用它）。</summary>
        public static void OnUi(Window win, Action body)
        {
            if (body == null) return;
            try
            {
                if (win == null || win.Dispatcher == null) { body(); return; }
                win.Dispatcher.BeginInvoke(new Action(delegate { try { body(); } catch { } }));
            }
            catch { }
        }

        /// <summary>改状态文字（txtStatus）。</summary>
        public static void Status(Window win, string text)
        {
            try
            {
                TextBlock tb = Find<TextBlock>(win, "txtStatus");
                if (tb != null) tb.Text = text == null ? "" : text;
            }
            catch { }
        }

        public static T Find<T>(Window win, string name) where T : class
        {
            if (win == null || string.IsNullOrEmpty(name)) return null;
            try
            {
                object o = win.FindName(name);
                if (o is T) return (T)o;
                return FindInTree(win, name) as T;
            }
            catch { return null; }
        }

        private static object FindInTree(DependencyObject root, string name)
        {
            if (root == null) return null;
            FrameworkElement fe = root as FrameworkElement;
            if (fe != null && fe.Name == name) return fe;
            int n = 0;
            try { n = VisualTreeHelper.GetChildrenCount(root); } catch { n = 0; }
            for (int i = 0; i < n; i++)
            {
                object o = FindInTree(VisualTreeHelper.GetChild(root, i), name);
                if (o != null) return o;
            }
            try
            {
                foreach (object c in LogicalTreeHelper.GetChildren(root))
                {
                    DependencyObject d = c as DependencyObject;
                    if (d != null) { object o2 = FindInTree(d, name); if (o2 != null) return o2; }
                }
            }
            catch { }
            return null;
        }
    }

    /// <summary>非模态提示 / 错误 / 读输入框 —— 别再用 MessageBox.Show。</summary>
    public static partial class Ui
    {
        /// <summary>提示（非模态）。</summary>
        public static void Say(Window win, string text)
        {
            try
            {
                string t = text == null ? "" : text;
                Action<string, bool> h = Hooks.OnSay;
                if (h != null) { h(t, false); return; }
                MessageBox.Show(t, "阿杰");
            }
            catch { }
        }

        /// <summary>报错（写日志 + 阿杰错误窗 + 自动复制报错报告给 AI）。</summary>
        public static void Error(Window win, Exception ex)
        {
            Error(win, ex, "插件出错");
        }

        public static void Error(Window win, Exception ex, string title)
        {
            try
            {
                string tt = string.IsNullOrEmpty(title) ? "插件出错" : title;
                Action<Exception, string> h = Hooks.OnError;
                if (h != null) { h(ex, tt); return; }
                Exception b = ex;
                while (b != null && b.InnerException != null) b = b.InnerException;
                MessageBox.Show(b == null ? "未知错误" : b.Message, tt);
            }
            catch { }
        }

        /// <summary>读输入框（数字，空/非法 → def）。</summary>
        public static double Num(Window win, string name, double def)
        {
            try
            {
                TextBox tb = PluginHost.Find<TextBox>(win, name);
                if (tb == null || string.IsNullOrWhiteSpace(tb.Text)) return def;
                double v;
                return double.TryParse(tb.Text.Trim(), out v) ? v : def;
            }
            catch { return def; }
        }

        public static int Int(Window win, string name, int def)
        {
            try
            {
                TextBox tb = PluginHost.Find<TextBox>(win, name);
                if (tb == null || string.IsNullOrWhiteSpace(tb.Text)) return def;
                int v;
                return int.TryParse(tb.Text.Trim(), out v) ? v : def;
            }
            catch { return def; }
        }

        public static string Text(Window win, string name)
        {
            try
            {
                TextBox tb = PluginHost.Find<TextBox>(win, name);
                return tb == null ? "" : (tb.Text ?? "");
            }
            catch { return ""; }
        }

    /// <summary>非模态「是/否」确认：不阻塞、不卡 CDR。answer(true/false) 回调。</summary>
    public static void Ask(Window win, string text, Action<bool> answer)
    {
        try
        {
            Window dlg = new Window();
            dlg.Title = "阿杰";
            dlg.WindowStyle = WindowStyle.None;
            dlg.AllowsTransparency = true;
            dlg.Background = Brushes.Transparent;
            dlg.ResizeMode = ResizeMode.NoResize;
            dlg.SizeToContent = SizeToContent.Height;
            dlg.Width = 400;
            dlg.ShowInTaskbar = false;
            dlg.Topmost = win != null && win.Topmost;
            dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;

            Border card = new Border();
            card.CornerRadius = new CornerRadius(10);
            card.Background = new SolidColorBrush(Color.FromRgb(0x23, 0x28, 0x2A));
            card.BorderBrush = new SolidColorBrush(Color.FromRgb(0x3C, 0x44, 0x47));
            card.BorderThickness = new Thickness(1);
            StackPanel sp = new StackPanel();
            sp.Margin = new Thickness(16, 12, 16, 14);
            TextBlock tb = new TextBlock();
            tb.Text = "阿杰 · 请确认";
            tb.Foreground = new SolidColorBrush(Color.FromRgb(0x69, 0xD3, 0xBF));
            tb.FontSize = 13.5;
            tb.FontWeight = FontWeights.SemiBold;
            sp.Children.Add(tb);
            TextBlock tt = new TextBlock();
            tt.Text = text ?? "";
            tt.Foreground = new SolidColorBrush(Color.FromRgb(0xE7, 0xEC, 0xEB));
            tt.FontSize = 12.5;
            tt.TextWrapping = TextWrapping.Wrap;
            tt.Margin = new Thickness(0, 8, 0, 12);
            sp.Children.Add(tt);

            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            row.HorizontalAlignment = HorizontalAlignment.Right;
            Button ok = new Button();
            ok.Content = "确定";
            ok.Width = 76;
            ok.Height = 28;
            ok.Margin = new Thickness(0, 0, 8, 0);
            ok.Background = new SolidColorBrush(Color.FromRgb(0x62, 0xD2, 0xBD));
            ok.Foreground = new SolidColorBrush(Color.FromRgb(0x20, 0x28, 0x28));
            ok.BorderThickness = new Thickness(0);
            Button no = new Button();
            no.Content = "取消";
            no.Width = 76;
            no.Height = 28;
            no.Background = new SolidColorBrush(Color.FromRgb(0x33, 0x3A, 0x3C));
            no.Foreground = new SolidColorBrush(Color.FromRgb(0xD7, 0xDE, 0xDC));
            no.BorderThickness = new Thickness(0);
            row.Children.Add(ok);
            row.Children.Add(no);
            sp.Children.Add(row);
            card.Child = sp;
            dlg.Content = card;

            bool answered = false;
            ok.Click += delegate
            {
                if (answered) return;
                answered = true;
                try { dlg.Close(); } catch { }
                try { if (answer != null) answer(true); } catch { }
            };
            no.Click += delegate
            {
                if (answered) return;
                answered = true;
                try { dlg.Close(); } catch { }
                try { if (answer != null) answer(false); } catch { }
            };
            dlg.Closed += delegate
            {
                if (answered) return;
                answered = true;
                try { if (answer != null) answer(false); } catch { }
            };
            dlg.Show();
        }
        catch (Exception ex)
        {
            try { Error(win, ex, "提示窗出错"); } catch { }
            try { if (answer != null) answer(false); } catch { }
        }
    }

    /// <summary>想让插件窗口「总在最前」时主动调（默认：不 Topmost，不挡 CDR）。</summary>
    public static void KeepAbove(Window win)
    {
        try { if (win != null) win.Topmost = true; } catch { }
    }

    /// <summary>把插件窗口提到最前并激活（插件自己调，比如处理完操作后把窗口唤回）。</summary>
    public static void BringToFront(Window win)
    {
        try { AIPluginRuntime.BringToFront(win); } catch { }
    }
    }

    /// <summary>配置（key=value 文本，存 orc\ai\&lt;插件名&gt;_config.txt）。</summary>
    public static class Cfg
    {
        private static string FileOf(AiPluginContext ctx)
        {
            try
            {
                if (ctx == null || string.IsNullOrEmpty(ctx.SourceFile)) return null;
                string dir = System.IO.Path.GetDirectoryName(ctx.SourceFile);
                if (string.IsNullOrEmpty(dir)) return null;
                string name = ctx.Name;
                if (string.IsNullOrEmpty(name)) name = "plugin";
                char[] bad = System.IO.Path.GetInvalidFileNameChars();
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < name.Length; i++) sb.Append(Array.IndexOf(bad, name[i]) >= 0 ? '_' : name[i]);
                name = sb.ToString().Trim();
                if (name.Length == 0) name = "plugin";
                return System.IO.Path.Combine(dir, name + "_config.txt");
            }
            catch { return null; }
        }

        public static Dictionary<string, string> Read(AiPluginContext ctx)
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            try
            {
                string f = FileOf(ctx);
                if (f == null || !File.Exists(f)) return d;
                foreach (string line in File.ReadAllLines(f))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    d[line.Substring(0, eq)] = line.Substring(eq + 1);
                }
            }
            catch { }
            return d;
        }

        public static void Write(AiPluginContext ctx, Dictionary<string, string> values)
        {
            try
            {
                string f = FileOf(ctx);
                if (f == null) return;
                List<string> lines = new List<string>();
                if (values != null)
                {
                    foreach (KeyValuePair<string, string> kv in values) lines.Add(kv.Key + "=" + (kv.Value ?? ""));
                }
                File.WriteAllLines(f, lines.ToArray());
            }
            catch { }
        }

        /// <summary>读一个值（不存在 → def）。</summary>
        public static string Get(AiPluginContext ctx, string key, string def)
        {
            Dictionary<string, string> d = Read(ctx);
            string v;
            if (d.TryGetValue(key, out v)) return v;
            return def;
        }

        /// <summary>存一个值（读旧表 → 改 → 写回）。</summary>
        public static void Set(AiPluginContext ctx, string key, string value)
        {
            Dictionary<string, string> d = Read(ctx);
            d[key] = value ?? "";
            Write(ctx, d);
        }
    }

    /// <summary>插件日志 → orc\logs\plugin-YYYYMMDD.log。</summary>
    public static class Log
    {
        public static void Write(string text)
        {
            try
            {
                string dir = System.IO.Path.Combine(AppPaths.WorkingDir, "logs");
                Directory.CreateDirectory(dir);
                string f = System.IO.Path.Combine(dir, "plugin-" + DateTime.Now.ToString("yyyyMMdd") + ".log");
                lock (typeof(Log))
                {
                    File.AppendAllText(f, "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + (text == null ? "" : text) + "\r\n", Encoding.UTF8);
                }
            }
            catch { }
        }
    }
}