// AjieProgress —— 阿杰内置进度窗（独立 STA 线程 + 自己的 Dispatcher）＋ 看门狗（自动模式）
// 用法： using (var p = ajie.Ui.Progress.Start("批量排版", total)) { ... p.SetValue(i+1); if (p.Cancelled) break; }
// 特点：所有更新非阻塞、thread-safe；进度窗在独立线程 → CorelDRAW 忙的时候窗口照样刷新、取消按钮照样能点。
using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ajie
{
    /// <summary>进度句柄：全成员 thread-safe、非阻塞。Dispose 自动关窗。</summary>
    public sealed class ProgressHandle : IDisposable
    {
        internal ProgressState S;
        internal ProgressHandle(ProgressState s) { S = s; }

        /// <summary>用户点了「取消」→ 循环里自己检查并 break（杀不了死循环，只能请求）。</summary>
        public bool Cancelled { get { return S != null && S.Cancelled; } }
        /// <summary>同 Cancelled 的别名（习惯写法）。</summary>
        public bool IsCancelled { get { return Cancelled; } }
        /// <summary>主动请求取消。</summary>
        public void Cancel() { if (S != null) S.Cancelled = true; }

        public int Total { get { return S == null ? 0 : S.Total; } set { if (S != null) S.Total = value > 0 ? value : 1; } }
        public int Value { get { return S == null ? 0 : S.Value; } set { if (S != null) S.Value = value; } }

        /// <summary>进度文字（「第 3 / 100 项」之类）。</summary>
        public void Step(string text) { if (S != null) S.Text = text == null ? "" : text; }
        public void SetText(string text) { Step(text); }
        /// <summary>完成：填满进度条 + 改文字。</summary>
        public void Done(string text) { if (S != null) { S.Value = S.Total; if (text != null) S.Text = text; S.Done = true; } }
        /// <summary>完成并关闭（= Dispose）。</summary>
        public void Close() { if (S != null) S.Close(); }
        public void Dispose() { Close(); }
    }

    internal sealed class ProgressState
    {
        public int Total = 1;
        public int Value;
        public bool Indeterminate;
        public bool Auto;
        public volatile bool Cancelled;
        public volatile bool Closed;
        public bool Done;
        public string Title = "阿杰";
        public volatile string Text = "";
        public string Plugin = "";
        public DateTime StartUtc = DateTime.UtcNow;
        public volatile ProgressWindow Win;

        public void Close()
        {
            if (Closed) return;
            Closed = true;
            ProgressWindow w = Win;
            if (w != null) { try { w.CloseFromAnyThread(); } catch { } }
        }
    }

    internal sealed class ProgressWindow
    {
        private ProgressState _s;
        private Dispatcher _d;
        private Window _win;
        private TextBlock _txtTitle, _txtText, _txtElapsed;
        private Border _track, _fill;
        private Button _btnCancel;
        private int _phase;
        private DateTime _shownUtc;

        public static void StartThread(ProgressState s)
        {
            Thread t = new Thread(delegate () { Run(s); });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Name = "ajie-progress";
            t.Start();
        }

        private static void Run(ProgressState s)
        {
            try
            {
                ProgressWindow pw = new ProgressWindow();
                pw._s = s;
                pw._d = Dispatcher.CurrentDispatcher;
                pw.Build();
                s.Win = pw;
                pw._shownUtc = DateTime.UtcNow;
                pw._win.Show();
                Dispatcher.Run();
            }
            catch { }
        }

        private static SolidColorBrush B(byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(Color.FromRgb(r, g, b));
            br.Freeze();
            return br;
        }

        private void Build()
        {
            _win = new Window();
            _win.WindowStyle = WindowStyle.None;
            _win.AllowsTransparency = true;
            _win.Background = Brushes.Transparent;
            _win.ResizeMode = ResizeMode.NoResize;
            _win.SizeToContent = SizeToContent.Height;
            _win.Width = 400;
            _win.Topmost = true;
            _win.ShowInTaskbar = false;
            try { _win.ShowActivated = false; } catch { }
            _win.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            _win.Title = string.IsNullOrEmpty(_s.Title) ? "阿杰" : _s.Title;

            Border card = new Border();
            card.CornerRadius = new CornerRadius(10);
            card.Background = B(0x23, 0x28, 0x2A);
            card.BorderBrush = B(0x3C, 0x44, 0x47);
            card.BorderThickness = new Thickness(1);
            card.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed) { try { _win.DragMove(); } catch { } }
            };

            StackPanel sp = new StackPanel();
            sp.Margin = new Thickness(16, 12, 16, 14);

            Grid head = new Grid();
            ColumnDefinition c0 = new ColumnDefinition();
            head.ColumnDefinitions.Add(c0);
            ColumnDefinition c1 = new ColumnDefinition();
            c1.Width = GridLength.Auto;
            head.ColumnDefinitions.Add(c1);

            _txtTitle = new TextBlock();
            _txtTitle.Text = "阿杰 · 正在处理…";
            _txtTitle.Foreground = B(0x69, 0xD3, 0xBF);
            _txtTitle.FontSize = 13.5;
            _txtTitle.FontWeight = FontWeights.SemiBold;
            _txtTitle.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(_txtTitle);

            _btnCancel = new Button();
            _btnCancel.Content = "取消";
            _btnCancel.Width = 56;
            _btnCancel.Height = 24;
            _btnCancel.FontSize = 12;
            _btnCancel.Background = B(0x33, 0x3A, 0x3C);
            _btnCancel.Foreground = B(0xD7, 0xDE, 0xDC);
            _btnCancel.BorderBrush = B(0x4A, 0x54, 0x57);
            _btnCancel.BorderThickness = new Thickness(1);
            _btnCancel.IsEnabled = _s.Auto ? false : true;
            if (_s.Auto) _btnCancel.Visibility = Visibility.Collapsed;
            _btnCancel.Click += delegate (object s2, RoutedEventArgs e2) { _s.Cancelled = true; _btnCancel.Content = "正在取消…"; };
            Grid.SetColumn(_btnCancel, 1);
            head.Children.Add(_btnCancel);

            sp.Children.Add(head);

            _txtText = new TextBlock();
            _txtText.Text = "";
            _txtText.Foreground = B(0xE7, 0xEC, 0xEB);
            _txtText.FontSize = 12.5;
            _txtText.TextWrapping = TextWrapping.Wrap;
            _txtText.Margin = new Thickness(0, 7, 0, 9);
            _txtText.MinHeight = 16;
            sp.Children.Add(_txtText);

            _track = new Border();
            _track.Height = 8;
            _track.CornerRadius = new CornerRadius(4);
            _track.Background = B(0x3C, 0x44, 0x47);
            _track.ClipToBounds = true;

            _fill = new Border();
            _fill.Height = 8;
            _fill.CornerRadius = new CornerRadius(4);
            LinearGradientBrush lg = new LinearGradientBrush();
            lg.StartPoint = new Point(0, 0);
            lg.EndPoint = new Point(1, 0);
            lg.GradientStops.Add(new GradientStop(Color.FromRgb(0x62, 0xD2, 0xBD), 0));
            lg.GradientStops.Add(new GradientStop(Color.FromRgb(0x8A, 0xD0, 0xC4), 1));
            lg.Freeze();
            _fill.Background = lg;
            _fill.HorizontalAlignment = HorizontalAlignment.Left;
            _fill.Width = 0;
            _track.Child = _fill;
            sp.Children.Add(_track);

            _txtElapsed = new TextBlock();
            _txtElapsed.Text = "";
            _txtElapsed.Foreground = B(0x97, 0xA6, 0xA3);
            _txtElapsed.FontSize = 11;
            _txtElapsed.Margin = new Thickness(0, 6, 0, 0);
            sp.Children.Add(_txtElapsed);

            card.Child = sp;
            _win.Content = card;
            _win.Closed += delegate
            {
                try { _d.BeginInvokeShutdown(DispatcherPriority.Background); } catch { }
            };

            DispatcherTimer tm = new DispatcherTimer(DispatcherPriority.Background, _d);
            tm.Interval = TimeSpan.FromMilliseconds(80);
            tm.Tick += delegate { Tick(tm); };
            tm.Start();
        }

        private void Tick(DispatcherTimer tm)
        {
            try
            {
                ProgressState s = _s;
                if (s == null || s.Closed) { CloseNow(); return; }

                _txtTitle.Text = string.IsNullOrEmpty(s.Title) ? "阿杰" : s.Title;
                if (_win.Title != _txtTitle.Text) _win.Title = _txtTitle.Text;
                string txt = s.Text ?? "";
                if (s.Cancelled && _btnCancel.Visibility == Visibility.Visible && (string)_btnCancel.Content == "取消")
                {
                    _btnCancel.Content = "正在取消…";
                }
                if (_txtText.Text != txt) _txtText.Text = txt;

                double w = _track.ActualWidth;
                if (w <= 0) w = 360;
                if (s.Indeterminate)
                {
                    double seg = w * 0.3;
                    _phase = (_phase + 6) % (int)(w + seg);
                    double left = _phase - seg;
                    if (left < 0) left = 0;
                    double right = _phase;
                    if (right > w) right = w;
                    _fill.Width = Math.Max(0, right - left);
                    _fill.Margin = new Thickness(left, 0, 0, 0);
                }
                else
                {
                    double pct = s.Total > 0 ? (double)s.Value / s.Total : 0;
                    if (pct < 0) pct = 0;
                    if (pct > 1) pct = 1;
                    _fill.Margin = new Thickness(0);
                    _fill.Width = w * pct;
                }

                double elapsed = (DateTime.UtcNow - _shownUtc).TotalSeconds;
                string el = "已 " + elapsed.ToString("0.0") + " 秒";
                if (s.Total > 0 && !s.Indeterminate) el += " · " + s.Value + " / " + s.Total;
                if (!string.IsNullOrEmpty(s.Plugin)) el += " · 插件：" + s.Plugin;
                if (_txtElapsed.Text != el) _txtElapsed.Text = el;
            }
            catch { }
        }

        private void CloseNow()
        {
            try { _win.Close(); } catch { }
        }

        public void CloseFromAnyThread()
        {
            try { _d.BeginInvoke(new Action(delegate { try { _win.Close(); } catch { } })); }
            catch { }
        }
    }

    public static partial class Ui
    {
        /// <summary>阿杰内置进度窗（独立线程，CDR 忙时也能刷新）。别再用 MessageBox.Show。</summary>
        public static class Progress
        {
            private static readonly object L = new object();
            internal static ProgressState Current;

            private static ProgressState NewState(string title, int total, bool indeterminate, bool auto, string plugin)
            {
                ProgressState s = new ProgressState();
                s.Title = string.IsNullOrEmpty(title) ? (auto ? "阿杰 · 正在处理…" : "阿杰 · 正在处理") : title;
                s.Total = total > 0 ? total : 1;
                s.Indeterminate = indeterminate;
                s.Auto = auto;
                s.Plugin = plugin ?? "";
                return s;
            }

            private static ProgressHandle Open(string title, int total, bool indeterminate)
            {
                lock (L)
                {
                    ProgressState cur = Current;
                    if (cur != null && !cur.Closed)
                    {
                        // 单例：已有一个进度窗 → 复用（改标题/总数）
                        cur.Title = string.IsNullOrEmpty(title) ? cur.Title : title;
                        if (total > 0) cur.Total = total;
                        cur.Indeterminate = indeterminate;
                        cur.Done = false;
                        return new ProgressHandle(cur);
                    }
                    ProgressState s = NewState(title, total, indeterminate, false, "");
                    s.StartUtc = DateTime.UtcNow;
                    Current = s;
                    ProgressWindow.StartThread(s);
                    return new ProgressHandle(s);
                }
            }

            /// <summary>有总数的进度条：using (var p = Ui.Progress.Start("批量排版", total)) { ... }</summary>
            public static ProgressHandle Start(string title, int total) { return Open(title, total, false); }
            /// <summary>不知道总数（流动条）。</summary>
            public static ProgressHandle Indeterminate(string title) { return Open(title, 0, true); }
            /// <summary>最短写法（等价 Indeterminate）。</summary>
            public static ProgressHandle Begin(string title) { return Open(title, 0, true); }
            /// <summary>当前是否开着进度窗。</summary>
            public static bool IsOpen { get { ProgressState c = Current; return c != null && !c.Closed; } }

            // ───────── 看门狗（自动模式） ─────────
            private static readonly object Wl = new object();
            private static Dispatcher _ui;
            private static string _plugin = "";
            private static volatile int _ack;
            private static bool _started;
            private static ProgressState _auto;
            private static bool _autoSlow;

            /// <summary>运行时在插件窗口 Show 之后调用：开始盯 UI 线程是否卡住。</summary>
            internal static void Watch(Dispatcher uiDisp, string plugin)
            {
                lock (Wl)
                {
                    if (uiDisp != null) _ui = uiDisp;
                    _plugin = plugin ?? "";
                    _ack = Environment.TickCount;
                    if (_started) return;
                    _started = true;
                    Thread t = new Thread(WatchLoop);
                    t.IsBackground = true;
                    t.Name = "ajie-watchdog";
                    t.Start();
                }
            }

            private static void WatchLoop()
            {
                while (true)
                {
                    Thread.Sleep(500);
                    try
                    {
                        Dispatcher d = _ui;
                        if (d == null) continue;
                        if (d.HasShutdownStarted) { _started = false; return; }

                        d.BeginInvoke(DispatcherPriority.Normal, new Action(delegate { _ack = Environment.TickCount; }));

                        int ms = unchecked(Environment.TickCount - _ack);
                        bool manual = false;
                        ProgressState c = Current;
                        if (c != null && !c.Closed && !c.Auto) manual = true;

                        if (ms > 1500 && PluginState.OpenCount > 0 && !manual)
                        {
                            // UI 线程被占 → 弹自动进度窗（独立线程，所以能显示）
                            if (_auto == null)
                            {
                                ProgressState a = NewState("阿杰 · 正在处理…", 0, true, true, _plugin);
                                a.StartUtc = DateTime.UtcNow;
                                lock (L) { Current = a; }
                                ProgressWindow.StartThread(a);
                                _auto = a;
                                _autoSlow = false;
                            }
                            else
                            {
                                if (!_autoSlow && ms > 20000)
                                {
                                    _autoSlow = true;
                                    _auto.Title = "阿杰 · 可能卡住了";
                                    _auto.Text = "已超过 20 秒没有响应（插件：" + _plugin + "）。如果一直不动，请在任务管理器结束 CorelDRAW，或等它完成。";
                                }
                            }
                        }
                        else if (_auto != null && ms < 600)
                        {
                            // UI 恢复了 → 自动关
                            ProgressState a = _auto;
                            _auto = null;
                            _autoSlow = false;
                            lock (L) { if (object.ReferenceEquals(Current, a)) Current = null; }
                            a.Close();
                        }
                    }
                    catch { }
                }
            }
        }
    }
}