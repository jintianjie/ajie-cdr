// 阿杰风格小弹窗（非模态） + 全局异常护栏（插件报错 → 阿杰弹窗，不闪退不卡死）
using System;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace AjieHost
{
    /// <summary>「阿杰」风格提示/错误窗：非模态（Show 而不是 ShowDialog），不阻塞 CorelDRAW。</summary>
    internal sealed class AjieDialog : Window
    {
        private static AjieDialog _current;
        private string _copyReport = "";

        private AjieDialog(string titleText, string message, string detail, bool danger)
        {
            UiTheme th = UiTheme.Load();

            Title = string.IsNullOrEmpty(titleText) ? "阿杰" : titleText;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            Width = 470;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = false;
            Topmost = true;   // v1.27：所有插件窗都置顶了，提示窗也必须置顶，否则 Ui.Say / 报错窗会被插件窗挡在后面
            FontFamily = SystemFonts.MessageFontFamily;
            FontSize = 12.5;
            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) Close();
            };

            Border card = new Border();
            card.CornerRadius = new CornerRadius(12);
            card.Background = Ui.B(th.WinBg);
            card.BorderBrush = Ui.B(danger ? Ui.A(th.Danger, 150) : th.WinBorder);
            card.BorderThickness = new Thickness(1);
            DropShadowEffect sh = new DropShadowEffect();
            sh.BlurRadius = 20;
            sh.ShadowDepth = 4;
            sh.Direction = 270;
            sh.Opacity = 0.30;
            sh.Color = Colors.Black;
            card.Effect = sh;
            Content = card;

            StackPanel root = new StackPanel();
            root.Margin = new Thickness(20, 16, 20, 16);
            card.Child = root;

            // ── 标题行 ──
            Grid head = new Grid();
            ColumnDefinition hc0 = new ColumnDefinition();
            head.ColumnDefinitions.Add(hc0);
            ColumnDefinition hc1 = new ColumnDefinition();
            hc1.Width = GridLength.Auto;
            head.ColumnDefinitions.Add(hc1);

            StackPanel ht = new StackPanel();
            ht.Orientation = Orientation.Horizontal;
            ht.VerticalAlignment = VerticalAlignment.Center;

            Color badge = danger ? th.Danger : th.Accent;
            Border ic = new Border();
            ic.Width = 24;
            ic.Height = 24;
            ic.CornerRadius = new CornerRadius(12);
            ic.Background = Ui.B(Ui.A(badge, 42));
            TextBlock icx = new TextBlock();
            icx.Text = danger ? "!" : "i";
            icx.FontSize = 13;
            icx.FontWeight = FontWeights.Bold;
            icx.Foreground = Ui.B(badge);
            icx.HorizontalAlignment = HorizontalAlignment.Center;
            icx.VerticalAlignment = VerticalAlignment.Center;
            ic.Child = icx;
            ht.Children.Add(ic);

            TextBlock tt = new TextBlock();
            tt.Text = Title;
            tt.FontSize = 15;
            tt.FontWeight = FontWeights.SemiBold;
            tt.Foreground = Ui.B(danger ? th.Danger : th.Text);
            tt.VerticalAlignment = VerticalAlignment.Center;
            tt.Margin = new Thickness(9, 0, 0, 0);
            ht.Children.Add(tt);
            // 只让「标题文字」可以拖窗：别挂在整个卡片上——那样按「知道了/复制/✕」（都是 Border/TextBlock）也会进 DragMove，鼠标抬起被吞 → 按了没反应关不掉
            tt.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed) { try { DragMove(); } catch { } }
            };
            Grid.SetColumn(ht, 0);
            head.Children.Add(ht);

            TextBlock xbtn = new TextBlock();
            xbtn.Text = "✕";
            xbtn.FontSize = 12.5;
            xbtn.Foreground = Ui.B(th.Sub);
            xbtn.VerticalAlignment = VerticalAlignment.Center;
            xbtn.Cursor = Cursors.Hand;
            xbtn.Margin = new Thickness(8, 0, 0, 0);
            xbtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Close(); };
            Grid.SetColumn(xbtn, 1);
            head.Children.Add(xbtn);
            root.Children.Add(head);

            // ── 正文 ──
            TextBlock mt = new TextBlock();
            mt.Text = message ?? "";
            mt.FontSize = 12.5;
            mt.Foreground = Ui.B(th.Text);
            mt.TextWrapping = TextWrapping.Wrap;
            mt.Margin = new Thickness(0, 12, 0, 0);
            root.Children.Add(mt);

            // ── 细节（异常栈等，可选） ──
            if (!string.IsNullOrEmpty(detail))
            {
                Border db = new Border();
                db.CornerRadius = new CornerRadius(8);
                db.Background = Ui.B(th.RowBg);
                db.BorderBrush = Ui.B(th.BtnBorder);
                db.BorderThickness = new Thickness(1);
                db.Margin = new Thickness(0, 10, 0, 0);
                TextBox tb = new TextBox();
                tb.IsReadOnly = true;
                tb.Text = detail;
                tb.FontSize = 11;
                tb.Foreground = Ui.B(th.Sub);
                tb.Background = Brushes.Transparent;
                tb.BorderThickness = new Thickness(0);
                tb.Padding = new Thickness(8, 6, 8, 6);
                tb.TextWrapping = TextWrapping.Wrap;
                tb.MaxHeight = 140;
                tb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                db.Child = tb;
                root.Children.Add(db);
            }

            _copyReport = BuildReport(Title, message, detail);

            // ── 按钮 ──
            StackPanel btns = new StackPanel();
            btns.Orientation = Orientation.Horizontal;
            btns.HorizontalAlignment = HorizontalAlignment.Right;
            btns.Margin = new Thickness(0, 14, 0, 0);

            Border copy = null;
            copy = Ui.Pill("复制错误信息", th.Text, th.RowBg, th.RowHover, 12.5, false, delegate { CopyToClipboard(copy); });
            copy.CornerRadius = new CornerRadius(8);
            copy.Padding = new Thickness(14, 6, 14, 6);
            copy.BorderBrush = Ui.B(th.BtnBorder);
            copy.BorderThickness = new Thickness(1);
            copy.Margin = new Thickness(0, 0, 8, 0);
            copy.ToolTip = "把标题、错误消息和完整异常栈复制到剪贴板（可直接发给 AI 分析）";
            btns.Children.Add(copy);

            Color okBg = danger ? th.Danger : th.BarA;
            Color okBgHover = danger ? Ui.A(th.Danger, 200) : th.BarB;
            Border ok = Ui.Pill("知道了", Colors.White, Ui.A(okBg, 235), okBgHover, 12.5, true, delegate { Close(); });
            ok.CornerRadius = new CornerRadius(8);
            ok.Padding = new Thickness(18, 6, 18, 6);
            btns.Children.Add(ok);
            root.Children.Add(btns);

            // 错误窗一出来就自动把报错报告复制到剪贴板：后台线程/进程级异常时窗口可能点不了（甚至来不及点），
            // 用户直接 Ctrl+V 就能把错误信息发给 AI。普通提示窗（Info）不自动复制，免得冲掉剪贴板。
            if (danger)
            {
                try { CopyToClipboard(copy); } catch { }
            }
        }

        // ───────── 复制报告 ─────────

        private static string BuildReport(string title, string message, string detail)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("【阿杰 · 插件报错报告】");
            try { sb.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")); } catch { }
            sb.AppendLine("标题：" + (title ?? ""));
            sb.AppendLine("消息：" + (message ?? ""));
            if (!string.IsNullOrEmpty(detail))
            {
                sb.AppendLine("---- 详细信息 ----");
                sb.AppendLine(detail);
            }
            sb.AppendLine("---- 环境 ----");
            try
            {
                sb.AppendLine("系统：" + Environment.OSVersion.VersionString + "（" + (Environment.Is64BitProcess ? "64位" : "32位") + "）");
                sb.AppendLine("阿杰版本：1.27 / 运行时 ajie.dll");
            }
            catch { }
            sb.AppendLine("（以上内容可直接发给 AI 让它分析并修插件）");
            return sb.ToString();
        }

        private void CopyToClipboard(Border btn)
        {
            try
            {
                try { Clipboard.SetText(_copyReport); }
                catch { Clipboard.SetDataObject(_copyReport, true); }
                TextBlock t = btn == null ? null : (btn.Child as TextBlock);
                if (t != null)
                {
                    t.Text = "已复制 ✓";
                    DispatcherTimer tm = new DispatcherTimer();
                    tm.Interval = TimeSpan.FromSeconds(1.6);
                    tm.Tick += delegate { tm.Stop(); t.Text = "复制错误信息"; };
                    tm.Start();
                }
            }
            catch { }
        }

        // ───────── 静态入口（任何线程都能调） ─────────

        internal static void Error(string title, string message, string detail)
        {
            try { AjieBridge.LogError(title, message, detail); } catch { }
            ShowOnUi(title, message, detail, true);
        }

        internal static void Info(string title, string message)
        {
            ShowOnUi(title, message, null, false);
        }

        private static void ShowOnUi(string title, string message, string detail, bool danger)
        {
            try
            {
                Dispatcher disp = null;
                HostControl hc = HostControl.Instance;
                if (hc != null) disp = hc.Dispatcher;
                if (disp == null && Application.Current != null) disp = Application.Current.Dispatcher;
                if (disp == null) return;
                if (!disp.CheckAccess())
                {
                    disp.BeginInvoke(new Action(delegate { ShowOnUi(title, message, detail, danger); }));
                    return;
                }
                if (_current != null && _current.IsLoaded)
                {
                    try { _current.Topmost = true; } catch { }
                    _current.Activate();
                    return;   // 只留一个弹窗，不叠一屏
                }
                AjieDialog dlg = new AjieDialog(title, message, detail, danger);
                _current = dlg;
                dlg.Closed += delegate { if (_current == dlg) _current = null; };
                dlg.Show();   // 非模态：不卡 CorelDRAW
            }
            catch { }
        }
    }

    /// <summary>全局「插件异常护栏」：插件代码抛出的异常 → 阿杰错误窗；不出 CDR 崩溃对话框、不闪退。</summary>
    internal static class ErrGuard
    {
        private static bool _installed;

        internal static void Install()
        {
            if (_installed) return;
            _installed = true;
            try
            {
                Application cur = Application.Current;
                if (cur != null)
                {
                    cur.DispatcherUnhandledException += OnDispatcherUnhandled;
                }
                TaskScheduler.UnobservedTaskException += OnUnobservedTask;
                AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandled;
            }
            catch { }
        }

        private static void OnDispatcherUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            try
            {
                if (AjieBridge.IsPluginException(e.Exception))
                {
                    e.Handled = true;   // 拦下来 → 进程不崩
                    Report(e.Exception, "插件运行时出错");
                }
                else
                {
                    // 宿主自身的异常：不拦（拦了可能带病运行），但一定留日志便于排查
                    try { AjieBridge.LogError("宿主未处理异常（未拦截，交给 CDR）", e.Exception.Message, e.Exception.ToString()); } catch { }
                }
            }
            catch { }
        }

        private static void OnUnobservedTask(object sender, UnobservedTaskExceptionEventArgs e)
        {
            try
            {
                if (AjieBridge.IsPluginException(e.Exception))
                {
                    e.SetObserved();
                    Report(e.Exception, "插件异步任务出错");
                }
                else
                {
                    try { AjieBridge.LogError("异步任务未观察异常（非插件）", e.Exception.Message, e.Exception.ToString()); } catch { }
                }
            }
            catch { }
        }

        private static void OnDomainUnhandled(object sender, UnhandledExceptionEventArgs e)
        {
            try
            {
                Exception ex = e.ExceptionObject as Exception;
                if (ex != null)
                {
                    bool plugin = false;
                    try { plugin = AjieBridge.IsPluginException(ex); } catch { }
                    try { AjieBridge.LogError(plugin ? "插件出现未处理异常（进程即将终止）" : "进程级未处理异常", ex.Message, ex.ToString()); } catch { }
                    if (plugin)
                    {
                        Report(ex, "插件出现未处理异常");
                    }
                }
            }
            catch { }
        }

        /// <summary>把异常翻成「阿杰」错误弹窗：主消息 = 最内层异常 Message，细节 = 完整 ToString()（可滚动）。</summary>
        internal static void Report(Exception ex, string title)
        {
            try
            {
                if (ex == null) { AjieDialog.Error(title, "未知错误。", null); return; }
                Exception baseEx = ex;
                while (baseEx.InnerException != null) baseEx = baseEx.InnerException;
                string msg = baseEx.Message;
                if (string.IsNullOrEmpty(msg)) msg = ex.Message;
                string detail = null;
                try { detail = ex.ToString(); } catch { }
                AjieDialog.Error(title, msg, detail);
            }
            catch { }
        }
    }
}