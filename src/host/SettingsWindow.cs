// 「阿杰」插件管理窗口 v2（重新设计）—— 2026-12-20
//  - 可见文案全部用「阿杰」；命名空间/文件名/路径等内部标识仍用 ajie
//  - 功能不变：勾选显示/隐藏 · 运行 · 改名 · 删除 · 刷新 · 导入 JSON · 打开目录
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Microsoft.Win32;

namespace AjieHost
{
    internal sealed class UiTheme
    {
        public bool Dark;
        public Color WinBg, WinBorder, Text, Sub, Hint, RowBg, RowHover, RowBorder, Divider;
        public Color Accent, TickFg, Rename, Danger, BtnBorder, BarA, BarB;

        /// <summary>测试/预览用：不设时走 AjieBridge.IsDarkTheme()。</summary>
        public static bool? ForceDark { get; set; }

        public static UiTheme Load()
        {
            UiTheme t = new UiTheme();
            t.Dark = ForceDark.HasValue ? ForceDark.Value : AjieBridge.IsDarkTheme();
            if (t.Dark)
            {
                t.WinBg = Ui.C(0x20, 0x24, 0x26);
                t.WinBorder = Ui.C(0x33, 0x3D, 0x40);
                t.Text = Ui.C(0xEA, 0xEF, 0xEE);
                t.Sub = Ui.C(0x94, 0xA7, 0xA3);
                t.Hint = Ui.C(0x7E, 0x90, 0x8D);
                t.RowBg = Ui.C(0x28, 0x2E, 0x31);
                t.RowHover = Ui.C(0x30, 0x38, 0x3B);
                t.RowBorder = Ui.C(0x35, 0x3E, 0x42);
                t.Divider = Ui.C(0x30, 0x38, 0x3B);
                t.Accent = Ui.C(0x4B, 0xD8, 0xC0);
                t.TickFg = Ui.C(0x06, 0x23, 0x1E);
                t.Rename = Ui.C(0xB3, 0xC3, 0xC0);
                t.Danger = Ui.C(0xF2, 0x85, 0x7C);
                t.BtnBorder = Ui.C(0x3E, 0x49, 0x4C);
                t.BarA = Ui.C(0x0F, 0x74, 0x68);
                t.BarB = Ui.C(0x2F, 0xB8, 0xA0);
            }
            else
            {
                t.WinBg = Colors.White;
                t.WinBorder = Ui.C(0xD8, 0xE7, 0xE4);
                t.Text = Ui.C(0x17, 0x27, 0x22);
                t.Sub = Ui.C(0x6D, 0x81, 0x7C);
                t.Hint = Ui.C(0x82, 0x95, 0x8F);
                t.RowBg = Ui.C(0xF5, 0xFA, 0xF9);
                t.RowHover = Ui.C(0xEB, 0xF6, 0xF3);
                t.RowBorder = Ui.C(0xDC, 0xEC, 0xE8);
                t.Divider = Ui.C(0xE2, 0xEF, 0xEC);
                t.Accent = Ui.C(0x13, 0x8A, 0x76);
                t.TickFg = Ui.C(0xFF, 0xFF, 0xFF);
                t.Rename = Ui.C(0x4E, 0x60, 0x6A);
                t.Danger = Ui.C(0xC8, 0x50, 0x48);
                t.BtnBorder = Ui.C(0xC7, 0xD7, 0xD3);
                t.BarA = Ui.C(0x16, 0x79, 0x6D);
                t.BarB = Ui.C(0x3D, 0xB4, 0x9D);
            }
            return t;
        }
    }

    internal static class Ui
    {
        public static Color C(int r, int g, int b)
        {
            return Color.FromRgb((byte)r, (byte)g, (byte)b);
        }

        public static Color A(Color c, byte a)
        {
            return Color.FromArgb(a, c.R, c.G, c.B);
        }

        public static SolidColorBrush B(Color c)
        {
            return new SolidColorBrush(c);
        }

        public static Border Pill(string text, Color fg, Color bg, Color bgHover, double fontSize, bool bold, Action onClick)
        {
            Border b = new Border();
            b.CornerRadius = new CornerRadius(7);
            b.Padding = new Thickness(11, 4, 11, 4);
            b.Background = B(bg);
            b.Cursor = Cursors.Hand;
            TextBlock t = new TextBlock();
            t.Text = text;
            t.FontSize = fontSize;
            t.Foreground = B(fg);
            t.VerticalAlignment = VerticalAlignment.Center;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            if (bold) t.FontWeight = FontWeights.SemiBold;
            b.Child = t;
            b.MouseEnter += delegate { b.Background = B(bgHover); };
            b.MouseLeave += delegate { b.Background = B(bg); };
            b.MouseLeftButtonUp += delegate
            {
                try { onClick(); } catch { }
            };
            return b;
        }

        /// <summary>渐变底主按钮（悬停只改透明度，不破坏渐变）。</summary>
        public static Border Grad(string text, Color a, Color b, double fontSize, bool bold, Action onClick)
        {
            Border btn = new Border();
            btn.CornerRadius = new CornerRadius(8);
            btn.Padding = new Thickness(16, 6, 16, 6);
            LinearGradientBrush lg = new LinearGradientBrush();
            lg.StartPoint = new Point(0, 0);
            lg.EndPoint = new Point(1, 0);
            lg.GradientStops.Add(new GradientStop(a, 0));
            lg.GradientStops.Add(new GradientStop(b, 1));
            btn.Background = lg;
            btn.Cursor = Cursors.Hand;
            TextBlock t = new TextBlock();
            t.Text = text;
            t.FontSize = fontSize;
            t.Foreground = Brushes.White;
            if (bold) t.FontWeight = FontWeights.SemiBold;
            t.VerticalAlignment = VerticalAlignment.Center;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            btn.Child = t;
            btn.MouseEnter += delegate { btn.Opacity = 0.86; };
            btn.MouseLeave += delegate { btn.Opacity = 1.0; };
            btn.MouseLeftButtonUp += delegate
            {
                try { onClick(); } catch { }
            };
            return btn;
        }
    }

    /// <summary>「阿杰」插件管理窗口。</summary>
    internal sealed class SettingsWindow : Window
    {
        private sealed class RowUi
        {
            public PluginInfo Info;
            public bool Checked;
            public Border Row;
            public Border Box;
            public TextBlock Tick;
            public TextBlock NameText;
        }

        private readonly UiTheme _th;
        private readonly StackPanel _listPanel = new StackPanel();
        private readonly TextBlock _countText = new TextBlock();
        private readonly TextBlock _headerSub = new TextBlock();
        private readonly TextBlock _status = new TextBlock();
        private List<PluginInfo> _plugins = new List<PluginInfo>();
        private readonly List<RowUi> _rows = new List<RowUi>();

        // 拖拽排序状态（按住一行上下拖 → 改工具栏顺序）
        private ScrollViewer _scroll;
        private int _dragIndex = -1;
        private Point _dragDown;
        private bool _dragActive;
        private ToolbarConfig _cfg = new ToolbarConfig();

        // 列表层级拖拽：每行一个 DragItem（菜单行 / 菜单内成员 / 直接插件）
        private sealed class DragItem
        {
            public string Group;        // "menu" · "sub:<菜单序号>" · "top"
            public int Kind;            // 0=直接插件 1=菜单 2=菜单里的成员
            public PluginInfo Info;     // 0 / 2
            public RowUi PluginRow;     // 0 / 2
            public Border Row;
            public int MenuIdx;         // 1 / 2
        }
        private readonly List<DragItem> _items = new List<DragItem>();
        private double _lastDragY;

        // 菜单折叠状态：key=菜单名（菜单索引会变，名字更稳）。折叠后成员行不进列表/拖拽集合。
        private readonly HashSet<string> _collapsed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool IsCollapsed(string menuName)
        {
            return menuName != null && _collapsed.Contains(menuName);
        }
        private void ToggleCollapse(string menuName)
        {
            if (menuName == null) return;
            if (!_collapsed.Add(menuName)) _collapsed.Remove(menuName);
            BuildList();
        }

        public SettingsWindow()
        {
            _th = UiTheme.Load();

            Title = "阿杰 · 插件管理";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            Width = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = false;
            Topmost = true;   // v1.27：插件窗全部置顶后，宿主管理窗也必须置顶，否则会被插件窗盖住
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            FontFamily = SystemFonts.MessageFontFamily;
            FontSize = 12.5;
            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) Close();
            };
            try { RestorePosition(); } catch { }
            Closing += delegate { try { SavePosition(); } catch { } };

            Style sb = BuildScrollBarStyle(Ui.A(_th.Sub, 110), Ui.A(_th.Sub, 170));
            if (sb != null) Resources.Add(typeof(ScrollBar), sb);

            Border card = new Border();
            card.CornerRadius = new CornerRadius(14);
            card.Background = Ui.B(_th.WinBg);
            card.BorderBrush = Ui.B(_th.WinBorder);
            card.BorderThickness = new Thickness(1);
            DropShadowEffect sh = new DropShadowEffect();
            sh.BlurRadius = 22;
            sh.ShadowDepth = 5;
            sh.Direction = 270;
            sh.Opacity = 0.30;
            sh.Color = Colors.Black;
            card.Effect = sh;
            Content = card;

            Grid root = new Grid();
            RowDefinition r0 = new RowDefinition();
            r0.Height = GridLength.Auto;
            root.RowDefinitions.Add(r0);
            RowDefinition r1 = new RowDefinition();
            r1.Height = GridLength.Auto;
            root.RowDefinitions.Add(r1);
            card.Child = root;

            root.Children.Add(BuildHeader());

            StackPanel body = new StackPanel();
            body.Margin = new Thickness(18, 12, 18, 16);
            Grid.SetRow(body, 1);
            root.Children.Add(body);

            // ── 顶部：显示计数 + 全选/全不选 ──
            Grid top = new Grid();
            ColumnDefinition tc0 = new ColumnDefinition();
            top.ColumnDefinitions.Add(tc0);
            ColumnDefinition tc1 = new ColumnDefinition();
            tc1.Width = GridLength.Auto;
            top.ColumnDefinitions.Add(tc1);

            _countText.Foreground = Ui.B(_th.Sub);
            _countText.FontSize = 12.5;
            _countText.VerticalAlignment = VerticalAlignment.Center;
            _countText.Text = "已显示 0 / 0";
            Grid.SetColumn(_countText, 0);
            top.Children.Add(_countText);

            StackPanel toplinks = new StackPanel();
            toplinks.Orientation = Orientation.Horizontal;
            toplinks.VerticalAlignment = VerticalAlignment.Center;

            Border allOn = Ui.Pill("全选", _th.Accent, Ui.A(_th.Accent, 26), Ui.A(_th.Accent, 52), 11.5, false, delegate { SetAll(true); });
            Border allOff = Ui.Pill("全不选", _th.Sub, Ui.A(_th.Sub, 22), Ui.A(_th.Sub, 44), 11.5, false, delegate { SetAll(false); });
            allOff.Margin = new Thickness(6, 0, 0, 0);
            allOn.ToolTip = "全部显示在工具栏上";
            allOff.ToolTip = "全部隐藏（仍保留插件）";
            toplinks.Children.Add(allOn);
            toplinks.Children.Add(allOff);
            Grid.SetColumn(toplinks, 1);
            top.Children.Add(toplinks);
            body.Children.Add(top);

            TextBlock hint = new TextBlock();
            hint.Text = "勾选的插件会显示在 CorelDRAW 工具栏上，点名字可直接运行。「二级菜单…」= 建 / 编辑工具栏下拉菜单，显示与成员都在那里设置。Shift 点「改名」= 编辑插件代码，普通点「改名」= 只改名字。";
            hint.FontSize = 11;
            hint.Foreground = Ui.B(_th.Hint);
            hint.Margin = new Thickness(0, 6, 0, 0);
            hint.TextWrapping = TextWrapping.Wrap;
            body.Children.Add(hint);

            // ── 列表 ──
            ScrollViewer sv = new ScrollViewer();
            sv.MaxHeight = 412;
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            sv.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            sv.Margin = new Thickness(0, 10, 0, 0);
            sv.Padding = new Thickness(0, 0, 2, 0);
            sv.Focusable = false;
            sv.Content = _listPanel;
            body.Children.Add(sv);

            // 拖拽排序：按下在行上（PreviewMouseDown），拖动在列表层（PreviewMouseMove/Up）
            _scroll = sv;
            _listPanel.PreviewMouseMove += OnListMouseMove;
            _listPanel.PreviewMouseLeftButtonUp += OnListMouseUp;
            _listPanel.LostMouseCapture += delegate { try { if (_dragActive) FinishDrag(); } catch { } };

            // ── 底部按钮 ──
            StackPanel btns = new StackPanel();
            btns.Orientation = Orientation.Horizontal;
            btns.Margin = new Thickness(0, 14, 0, 0);

            Border imp = Ui.Grad("导入插件", _th.BarA, _th.BarB, 12.5, true, delegate { OnImport(); });
            Border newBtn = Ui.Pill("新建插件", _th.Accent, Ui.A(_th.Accent, 26), Ui.A(_th.Accent, 54), 12.5, true, delegate { OnNewPlugin(); });
            imp.Padding = new Thickness(16, 7, 16, 7);
            imp.ToolTip = "选一个或多个插件 JSON 文件导入（自动校验）";
            btns.Children.Add(imp);
            newBtn.Margin = new Thickness(8, 0, 0, 0);
            btns.Children.Add(newBtn);

            Border refresh = Ui.Pill("刷新", _th.Text, _th.RowBg, _th.RowHover, 12.5, false, delegate
            {
                BuildList();
                SetStatus("已刷新。");
            });
            refresh.CornerRadius = new CornerRadius(8);
            refresh.Padding = new Thickness(14, 7, 14, 7);
            refresh.BorderBrush = Ui.B(_th.BtnBorder);
            refresh.BorderThickness = new Thickness(1);
            refresh.Margin = new Thickness(8, 0, 0, 0);
            refresh.ToolTip = "重新读取插件目录";
            btns.Children.Add(refresh);

            Border unstuck = Ui.Pill("修复卡住", _th.Accent, Ui.A(_th.Accent, 26), Ui.A(_th.Accent, 54), 12.5, false, delegate { Unstuck(); });
            unstuck.CornerRadius = new CornerRadius(8);
            unstuck.Padding = new Thickness(14, 7, 14, 7);
            unstuck.BorderBrush = Ui.B(_th.BtnBorder);
            unstuck.BorderThickness = new Thickness(1);
            unstuck.Margin = new Thickness(8, 0, 0, 0);
            unstuck.ToolTip = "插件操作后 CorelDRAW 关不掉文档 / 无响应时点一下：结束没闭合的命令组 · 关掉优化模式 · 刷新";
            btns.Children.Add(unstuck);

            Border openDir = Ui.Pill("打开目录", _th.Text, _th.RowBg, _th.RowHover, 12.5, false, delegate { OpenDir(); });
            openDir.CornerRadius = new CornerRadius(8);
            openDir.Padding = new Thickness(14, 7, 14, 7);
            openDir.BorderBrush = Ui.B(_th.BtnBorder);
            openDir.BorderThickness = new Thickness(1);
            openDir.Margin = new Thickness(8, 0, 0, 0);
            openDir.ToolTip = "在资源管理器里打开插件目录";
            btns.Children.Add(openDir);

            Border menuBtn = Ui.Pill("二级菜单…", _th.Text, _th.RowBg, _th.RowHover, 12.5, false, delegate { OnMenus(); });
            menuBtn.CornerRadius = new CornerRadius(8);
            menuBtn.Padding = new Thickness(14, 7, 14, 7);
            menuBtn.BorderBrush = Ui.B(_th.BtnBorder);
            menuBtn.BorderThickness = new Thickness(1);
            menuBtn.Margin = new Thickness(8, 0, 0, 0);
            menuBtn.ToolTip = "手动添加二级菜单：工具栏上显示为「菜单名 ▾」的下拉，点开选插件运行";
            btns.Children.Add(menuBtn);
            body.Children.Add(btns);

            _status.Foreground = Ui.B(_th.Sub);
            _status.FontSize = 11.5;
            _status.Margin = new Thickness(0, 9, 0, 0);
            _status.TextWrapping = TextWrapping.Wrap;
            _status.Text = "";
            body.Children.Add(_status);

            BuildList();
        }

        // ───────── 窗口位置记忆（orc\ajie-ui.ini） ─────────

        private void RestorePosition()
        {
            string l = AjieBridge.UiStateGet("SettingsLeft");
            string t = AjieBridge.UiStateGet("SettingsTop");
            double left, top;
            if (double.TryParse(l, out left) && double.TryParse(t, out top))
            {
                double vw = SystemParameters.VirtualScreenWidth;
                double vh = SystemParameters.VirtualScreenHeight;
                double vx = SystemParameters.VirtualScreenLeft;
                double vy = SystemParameters.VirtualScreenTop;
                if (left >= vx - 20 && top >= vy - 20 && left < vx + vw - 100 && top < vy + vh - 80)
                {
                    WindowStartupLocation = WindowStartupLocation.Manual;
                    Left = left;
                    Top = top;
                }
            }
        }

        private void SavePosition()
        {
            try
            {
                if (double.IsNaN(Left) || double.IsNaN(Top)) return;
                if (WindowState != WindowState.Normal) return;
                AjieBridge.UiStateSet("SettingsLeft", ((int)Math.Round(Left)).ToString());
                AjieBridge.UiStateSet("SettingsTop", ((int)Math.Round(Top)).ToString());
            }
            catch { }
        }

        // ───────── 主题小工具 ─────────

        private static Brush Gradient(Color a, Color b)
        {
            LinearGradientBrush lg = new LinearGradientBrush();
            lg.StartPoint = new Point(0, 0);
            lg.EndPoint = new Point(1, 0);
            lg.GradientStops.Add(new GradientStop(a, 0));
            lg.GradientStops.Add(new GradientStop(b, 1));
            return lg;
        }

        internal static Style BuildScrollBarStyle(Color thumb, Color thumbHover)
        {
            try
            {
                string col = "#" + thumb.R.ToString("X2") + thumb.G.ToString("X2") + thumb.B.ToString("X2");
                string xaml =
                    "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type ScrollBar}'>" +
                    "<Setter Property='Width' Value='10'/><Setter Property='MinWidth' Value='10'/><Setter Property='Background' Value='Transparent'/>" +
                    "<Setter Property='Template'><Setter.Value>" +
                    "<ControlTemplate TargetType='{x:Type ScrollBar}'><Grid Background='Transparent'>" +
                    "<Track x:Name='PART_Track' IsDirectionReversed='True' Orientation='{TemplateBinding Orientation}'>" +
                    "<Track.DecreaseRepeatButton><RepeatButton Command='{x:Static ScrollBar.PageUpCommand}' IsTabStop='False' Focusable='False'>" +
                    "<RepeatButton.Template><ControlTemplate TargetType='{x:Type RepeatButton}'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>" +
                    "<Track.IncreaseRepeatButton><RepeatButton Command='{x:Static ScrollBar.PageDownCommand}' IsTabStop='False' Focusable='False'>" +
                    "<RepeatButton.Template><ControlTemplate TargetType='{x:Type RepeatButton}'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>" +
                    "<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='{x:Type Thumb}'>" +
                    "<Border CornerRadius='5' Background='" + col + "' Margin='2,1,2,1'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
                    "</Track></Grid></ControlTemplate></Setter.Value></Setter></Style>";
                return (Style)System.Windows.Markup.XamlReader.Parse(xaml);
            }
            catch { return null; }
        }

        private static Exception Inner(Exception ex)
        {
            return ex.InnerException != null ? ex.InnerException : ex;
        }

        // ───────── 头部 ─────────

        private static UIElement FindCloseButtonSrc(DependencyObject src)
        {
            DependencyObject d = src;
            while (d != null)
            {
                FrameworkElement fe = d as FrameworkElement;
                if (fe != null && fe.Name == "btnCloseX") return fe;
                try { d = VisualTreeHelper.GetParent(d); }
                catch { break; }
            }
            return null;
        }

        private Border BuildHeader()
        {
            Border bar = new Border();
            bar.Height = 66;
            bar.CornerRadius = new CornerRadius(14, 14, 0, 0);
            bar.Background = Gradient(_th.BarA, _th.BarB);
            bar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState != MouseButtonState.Pressed) return;
                // 点到的不是可拖动区域（比如关闭按钮）就不要拖：否则 DragMove 会吞掉鼠标事件，✕ 点不掉
                DependencyObject src = e.OriginalSource as DependencyObject;
                if (FindCloseButtonSrc(src) != null) return;
                try { DragMove(); } catch { }
            };

            Grid hg = new Grid();
            ColumnDefinition c0 = new ColumnDefinition();
            hg.ColumnDefinitions.Add(c0);
            ColumnDefinition c1 = new ColumnDefinition();
            c1.Width = GridLength.Auto;
            hg.ColumnDefinitions.Add(c1);

            StackPanel sp = new StackPanel();
            sp.Orientation = Orientation.Horizontal;
            sp.VerticalAlignment = VerticalAlignment.Center;
            sp.Margin = new Thickness(16, 0, 0, 0);

            // 圆角方形徽标「杰」
            Border logo = new Border();
            logo.Width = 38;
            logo.Height = 38;
            logo.CornerRadius = new CornerRadius(10);
            logo.Background = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255));
            TextBlock lj = new TextBlock();
            lj.Text = "杰";
            lj.FontSize = 18;
            lj.FontWeight = FontWeights.Bold;
            lj.Foreground = Brushes.White;
            lj.HorizontalAlignment = HorizontalAlignment.Center;
            lj.VerticalAlignment = VerticalAlignment.Center;
            logo.Child = lj;
            sp.Children.Add(logo);

            StackPanel tv = new StackPanel();
            tv.VerticalAlignment = VerticalAlignment.Center;
            tv.Margin = new Thickness(11, 0, 0, 0);

            TextBlock tt = new TextBlock();
            tt.Text = "阿杰 · 插件管理";
            tt.Foreground = Brushes.White;
            tt.FontSize = 15.5;
            tt.FontWeight = FontWeights.SemiBold;
            tv.Children.Add(tt);

            _headerSub.Text = "已安装 0 个插件";
            _headerSub.Foreground = new SolidColorBrush(Color.FromArgb(178, 255, 255, 255));
            _headerSub.FontSize = 11;
            _headerSub.Margin = new Thickness(0, 2, 0, 0);
            tv.Children.Add(_headerSub);

            sp.Children.Add(tv);
            Grid.SetColumn(sp, 0);
            hg.Children.Add(sp);

            Border close = new Border();
            close.Width = 34;
            close.Height = 34;
            close.CornerRadius = new CornerRadius(9);
            close.Margin = new Thickness(0, 0, 12, 0);
            close.Background = Brushes.Transparent;
            close.VerticalAlignment = VerticalAlignment.Center;
            close.Cursor = Cursors.Hand;
            TextBlock ctxt = new TextBlock();
            ctxt.Text = "✕";
            ctxt.Foreground = Brushes.White;
            ctxt.FontSize = 13.5;
            ctxt.VerticalAlignment = VerticalAlignment.Center;
            ctxt.HorizontalAlignment = HorizontalAlignment.Center;
            close.Child = ctxt;
            close.MouseEnter += delegate { close.Background = new SolidColorBrush(Color.FromArgb(52, 255, 255, 255)); };
            close.MouseLeave += delegate { close.Background = Brushes.Transparent; };
            close.Name = "btnCloseX";
            close.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;   // 阻止冒泡到标题栏触发 DragMove（否则点 ✕ 会变成拖窗 → 关不掉）
            };
            close.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                Close();
            };
            Grid.SetColumn(close, 1);
            hg.Children.Add(close);

            bar.Child = hg;
            return bar;
        }

        private void SetStatus(string msg)
        {
            _status.Text = msg;
        }

        // ───────── 列表 ─────────

        private void BuildList()
        {
            _listPanel.Children.Clear();
            _rows.Clear();
            _items.Clear();
            _dragIndex = -1;
            _dragActive = false;
            _cfg = AjieMenus.Load();
            _plugins = AjieMenus.ApplyOrder(AjieBridge.LoadPlugins(), _cfg.Order);
            HashSet<string> vis = AjieBridge.LoadVisible();

            Dictionary<string, PluginInfo> byFile = new Dictionary<string, PluginInfo>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _plugins.Count; i++) byFile[_plugins[i].File] = _plugins[i];

            // ── 一级：二级菜单（它下面的成员缩进 + 「└」）──
            for (int m = 0; m < _cfg.Menus.Count; m++)
            {
                ToolMenu menu = _cfg.Menus[m];
                Border mrow = BuildMenuRow(menu);
                _listPanel.Children.Add(mrow);
                DragItem dm = new DragItem();
                dm.Group = "menu"; dm.Kind = 1; dm.Row = mrow; dm.MenuIdx = m;
                _items.Add(dm);

                // 折叠：成员行照样进 _rows（保证全选/全不选/计数按全量算），只是不显示、不进拖拽集合
                bool folded = IsCollapsed(menu.Name);

                for (int k = 0; k < menu.Items.Count; k++)
                {
                    PluginInfo p;
                    if (!byFile.TryGetValue(menu.Items[k], out p)) continue;
                    RowUi r = BuildPluginRow(p, vis, m);
                    if (!folded) _listPanel.Children.Add(r.Row);
                    _rows.Add(r);
                    if (!folded)
                    {
                        DragItem di = new DragItem();
                        di.Group = "sub:" + m; di.Kind = 2; di.Info = p; di.PluginRow = r; di.Row = r.Row; di.MenuIdx = m;
                        _items.Add(di);
                    }
                }
            }

            // ── 不在任何菜单里的插件：一级，直接显示 ──
            for (int i = 0; i < _plugins.Count; i++)
            {
                PluginInfo p = _plugins[i];
                if (AjieMenus.InAnyMenu(_cfg, p.File)) continue;
                RowUi r = BuildPluginRow(p, vis, -1);
                _listPanel.Children.Add(r.Row);
                _rows.Add(r);
                DragItem di = new DragItem();
                di.Group = "top"; di.Kind = 0; di.Info = p; di.PluginRow = r; di.Row = r.Row;
                _items.Add(di);
            }

            if (_plugins.Count == 0 && _cfg.Menus.Count == 0)
            {
                TextBlock empty = new TextBlock();
                empty.Text = "还没有插件。点下面的「导入插件」或「新建插件」添加一个。";
                empty.Foreground = Ui.B(_th.Sub);
                empty.FontSize = 12.5;
                empty.Margin = new Thickness(4, 10, 0, 10);
                _listPanel.Children.Add(empty);
            }
            UpdateCount();
        }

        /// <summary>拖动手柄「≡」。</summary>
        private static TextBlock MakeHandle(UiTheme th, string tip)
        {
            TextBlock hd = new TextBlock();
            hd.Text = "≡";
            hd.FontSize = 15;
            hd.FontWeight = FontWeights.Bold;
            hd.Foreground = Ui.B(th.Sub);
            hd.Margin = new Thickness(9, 0, 2, 0);
            hd.VerticalAlignment = VerticalAlignment.Center;
            hd.Cursor = Cursors.SizeNS;
            hd.ToolTip = tip;
            return hd;
        }

        /// <summary>一级的菜单行：箭头 ▾/▸ 可点折叠成员（编辑入口在底部「二级菜单…」）。</summary>
        private Border BuildMenuRow(ToolMenu menu)
        {
            Border row = new Border();
            row.CornerRadius = new CornerRadius(10);
            row.Background = Ui.B(Ui.A(_th.Accent, 26));
            row.BorderBrush = Ui.B(Ui.A(_th.Accent, 90));
            row.BorderThickness = new Thickness(1);
            row.Height = 42;
            row.Margin = new Thickness(0, 0, 0, 6);
            row.Cursor = Cursors.Hand;

            Grid g = new Grid();
            ColumnDefinition c0 = new ColumnDefinition();
            c0.Width = GridLength.Auto;
            g.ColumnDefinitions.Add(c0);
            ColumnDefinition c1 = new ColumnDefinition();
            g.ColumnDefinitions.Add(c1);
            ColumnDefinition c2 = new ColumnDefinition();
            c2.Width = GridLength.Auto;
            g.ColumnDefinitions.Add(c2);
            row.Child = g;

            StackPanel left = new StackPanel();
            left.Orientation = Orientation.Horizontal;
            left.VerticalAlignment = VerticalAlignment.Center;

            bool folded = IsCollapsed(menu.Name);
            string mname = menu.Name;
            TextBlock nm = new TextBlock();
            nm.Text = (folded ? "▸  " : "▾  ") + menu.Name;
            nm.FontSize = 13.5;
            nm.FontWeight = FontWeights.SemiBold;
            nm.Foreground = Ui.B(_th.Accent);
            nm.VerticalAlignment = VerticalAlignment.Center;
            nm.Margin = new Thickness(10, 0, 0, 0);   // 不贴边：菜单名左缩进
            left.Children.Add(nm);

            TextBlock cnt = new TextBlock();
            cnt.Text = "  " + menu.Items.Count + " 个";
            cnt.FontSize = 10.5;
            cnt.Foreground = Ui.B(_th.Sub);
            cnt.VerticalAlignment = VerticalAlignment.Center;
            left.Children.Add(cnt);
            Grid.SetColumn(left, 0);
            g.Children.Add(left);

            row.ToolTip = folded ? "点开折叠：显示这个菜单里的插件" : "点一下折叠：收起这个菜单里的插件";
            row.MouseEnter += delegate { row.Background = Ui.B(Ui.A(_th.Accent, 44)); };
            row.MouseLeave += delegate { row.Background = Ui.B(Ui.A(_th.Accent, 26)); };
            // 单击折叠/展开；拖动排序由 OnDragMouseDown / OnListMouseUp 处理，拖动过就不触发这里
            row.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (_dragActive) return;
                ToggleCollapse(mname);
            };

            // v1.17：主页不再显示「编辑菜单…」按钮；编辑入口统一在底部「二级菜单…」/ 二级设置窗
            return row;
        }

        /// <summary>一个插件行。menuIdx >= 0 = 菜单里的二级行：缩进表示层级。</summary>
        private RowUi BuildPluginRow(PluginInfo p, HashSet<string> vis, int menuIdx)
        {
            bool child = menuIdx >= 0;
            RowUi r = new RowUi();
            r.Info = p;
            r.Checked = vis == null || vis.Contains(p.File);

            Border row = new Border();
            row.CornerRadius = new CornerRadius(10);
            row.Background = Ui.B(_th.RowBg);
            row.BorderBrush = Ui.B(_th.RowBorder);
            row.BorderThickness = new Thickness(1);
            row.Height = 44;
            row.Margin = child ? new Thickness(26, 0, 0, 6) : new Thickness(0, 0, 0, 6);
            r.Row = row;

            Grid g = new Grid();
            ColumnDefinition c0 = new ColumnDefinition();
            c0.Width = GridLength.Auto;
            g.ColumnDefinitions.Add(c0);
            ColumnDefinition c1 = new ColumnDefinition();
            g.ColumnDefinitions.Add(c1);
            ColumnDefinition c2 = new ColumnDefinition();
            c2.Width = GridLength.Auto;
            g.ColumnDefinitions.Add(c2);
            row.Child = g;

            // 左：勾选框
            StackPanel left = new StackPanel();
            left.Orientation = Orientation.Horizontal;
            left.VerticalAlignment = VerticalAlignment.Center;

            Border chk = new Border();
            chk.Width = 26;
            chk.Height = 26;
            chk.Background = Brushes.Transparent;
            chk.Margin = new Thickness(0, 0, 4, 0);
            chk.Cursor = Cursors.Hand;
            chk.VerticalAlignment = VerticalAlignment.Center;
            chk.ToolTip = "勾选 = 显示在工具栏（或菜单）里";
            Grid cg = new Grid();
            Border box = new Border();
            box.Width = 18;
            box.Height = 18;
            box.CornerRadius = new CornerRadius(5);
            box.BorderThickness = new Thickness(1.5);
            box.HorizontalAlignment = HorizontalAlignment.Center;
            box.VerticalAlignment = VerticalAlignment.Center;
            TextBlock tick = new TextBlock();
            tick.Text = "✓";
            tick.FontSize = 12;
            tick.FontWeight = FontWeights.Bold;
            tick.Foreground = Ui.B(_th.TickFg);
            tick.HorizontalAlignment = HorizontalAlignment.Center;
            tick.VerticalAlignment = VerticalAlignment.Center;
            tick.Margin = new Thickness(0, -1, 0, 0);
            tick.IsHitTestVisible = false;
            cg.Children.Add(box);
            cg.Children.Add(tick);
            chk.Child = cg;
            r.Box = box;
            r.Tick = tick;
            left.Children.Add(chk);
            Grid.SetColumn(left, 0);
            g.Children.Add(left);

            string ver = string.IsNullOrEmpty(p.Version) ? "" : p.Version.Trim();
            TextBlock nm = new TextBlock();
            nm.Inlines.Add(new System.Windows.Documents.Run(p.Name));
            if (ver.Length > 0)
            {
                System.Windows.Documents.Run vr = new System.Windows.Documents.Run("  v" + ver);
                vr.FontSize = 11;
                vr.Foreground = Ui.B(_th.Sub);
                nm.Inlines.Add(vr);
            }
            nm.FontSize = 13.5;
            nm.VerticalAlignment = VerticalAlignment.Center;
            nm.TextTrimming = TextTrimming.CharacterEllipsis;
            nm.Cursor = Cursors.Hand;
            nm.ToolTip = p.Name + (ver.Length > 0 ? "\n版本 v" + ver : "\n版本 未标") + "\n" + p.File + "\n点击切换 显示 / 隐藏";
            r.NameText = nm;
            Grid.SetColumn(nm, 1);
            g.Children.Add(nm);

            // 右侧操作按钮（药丸形）
            StackPanel acts = new StackPanel();
            acts.Orientation = Orientation.Horizontal;
            acts.VerticalAlignment = VerticalAlignment.Center;
            acts.Margin = new Thickness(0, 0, 9, 0);

            string path = p.Path;
            PluginInfo info = p;
            RowUi rowRef = r;

            Border bRun = Ui.Pill("运行", _th.Accent, Ui.A(_th.Accent, 30), Ui.A(_th.Accent, 62), 12, false,
                delegate { AjieBridge.Launch(path, this); });
            bRun.ToolTip = "运行这个插件";
            Border bRen = Ui.Pill("改名", _th.Rename, Ui.A(_th.Sub, 20), Ui.A(_th.Sub, 44), 12, false,
                delegate
                {
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift) OnEditPlugin(info);
                    else OnRename(info);
                });
            bRen.Margin = new Thickness(6, 0, 0, 0);
            bRen.ToolTip = "修改插件名称\n按住 Shift 点 = 编辑插件代码（保存时自动校验并刷新）";
            Border bDel = Ui.Pill("删除", _th.Danger, Ui.A(_th.Danger, 24), Ui.A(_th.Danger, 56), 12, false,
                delegate { OnDelete(info); });
            bDel.Margin = new Thickness(6, 0, 0, 0);
            bDel.ToolTip = "删除这个插件文件";
            bRun.Tag = "act";
            bRen.Tag = "act";
            bDel.Tag = "act";
            acts.Children.Add(bRun);
            acts.Children.Add(bRen);
            acts.Children.Add(bDel);
            Grid.SetColumn(acts, 2);
            g.Children.Add(acts);

            chk.MouseLeftButtonUp += delegate { ToggleRow(rowRef, !rowRef.Checked); };
            nm.MouseLeftButtonUp += delegate { ToggleRow(rowRef, !rowRef.Checked); };

            row.MouseEnter += delegate { row.Background = Ui.B(_th.RowHover); };
            row.MouseLeave += delegate { row.Background = Ui.B(_th.RowBg); };

            ApplyRowVisual(r);
            return r;
        }

        private void ApplyRowVisual(RowUi r)
        {
            if (r.Checked)
            {
                r.Box.Background = Ui.B(_th.Accent);
                r.Box.BorderBrush = Ui.B(_th.Accent);
                r.Tick.Visibility = Visibility.Visible;
                r.NameText.Foreground = Ui.B(_th.Text);
            }
            else
            {
                r.Box.Background = Brushes.Transparent;
                r.Box.BorderBrush = Ui.B(_th.Sub);
                r.Tick.Visibility = Visibility.Hidden;
                r.NameText.Foreground = Ui.B(_th.Sub);
            }
        }

        private void UpdateCount()
        {
            int shown = 0;
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Checked) shown++;
            }
            _countText.Text = "已显示 " + shown + " / " + _rows.Count;
            _headerSub.Text = "已安装 " + _rows.Count + " 个插件 · 已显示 " + shown + " 个";
        }

        private void ToggleRow(RowUi r, bool on)
        {
            if (r.Checked == on) return;
            r.Checked = on;
            ApplyRowVisual(r);
            SaveFromChecks();
        }

        private void SaveFromChecks()
        {
            List<string> files = new List<string>();
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Checked) files.Add(_rows[i].Info.File);
            }
            string err;
            bool ok = AjieBridge.SaveVisible(files.ToArray(), out err);
            if (!ok)
            {
                SetStatus("保存显示设置失败：" + err);
                return;
            }
            SetStatus("已保存：显示 " + files.Count + " 个插件。");
            UpdateCount();
            if (HostControl.Instance != null) HostControl.Instance.Rebuild();
        }

        private void SetAll(bool on)
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                _rows[i].Checked = on;
                ApplyRowVisual(_rows[i]);
            }
            SaveFromChecks();
        }

        // ───────── 拖拽排序（拖「≡」手柄上下拖：菜单之间 / 菜单成员之间 / 直接插件之间）─────────

        private static DependencyObject UpParent(DependencyObject d)
        {
            try
            {
                if (d is Visual || d is System.Windows.Media.Media3D.Visual3D) return VisualTreeHelper.GetParent(d);
                FrameworkContentElement fce = d as FrameworkContentElement;
                if (fce != null) return fce.Parent;
            }
            catch { }
            return null;
        }

        private static bool IsActionSource(DependencyObject d)
        {
            int guard = 0;
            while (d != null && guard++ < 64)
            {
                FrameworkElement fe = d as FrameworkElement;
                if (fe != null && fe.Tag is string && (string)fe.Tag == "act") return true;
                d = UpParent(d);
            }
            return false;
        }

        private void OnDragMouseDown(DragItem di, MouseButtonEventArgs e)
        {
            try
            {
                _dragIndex = -1;
                _dragActive = false;
                if (IsActionSource(e.OriginalSource as DependencyObject)) return;
                _dragIndex = _items.IndexOf(di);
                _dragDown = e.GetPosition(_listPanel);
            }
            catch { _dragIndex = -1; }
        }

        private void OnListMouseMove(object sender, MouseEventArgs e)
        {
            try
            {
                if (_dragIndex < 0 || _dragIndex >= _items.Count) return;
                if (e.LeftButton != MouseButtonState.Pressed)
                {
                    if (_dragActive) FinishDrag();
                    _dragIndex = -1;
                    return;
                }
                Point pt = e.GetPosition(_listPanel);
                if (!_dragActive)
                {
                    double dx = Math.Abs(pt.X - _dragDown.X), dy = Math.Abs(pt.Y - _dragDown.Y);
                    if (dx < 6 && dy < 6) return;
                    _dragActive = true;
                    try { _items[_dragIndex].Row.Opacity = 0.5; } catch { }
                    try { _listPanel.CaptureMouse(); } catch { }
                }
                _lastDragY = pt.Y;

                // 自动滚动（拖到列表上下边缘时）
                try
                {
                    if (_scroll != null)
                    {
                        Point ps = e.GetPosition(_scroll);
                        if (ps.Y < 0) _scroll.ScrollToVerticalOffset(Math.Max(0, _scroll.VerticalOffset - 12));
                        else if (ps.Y > _scroll.ActualHeight) _scroll.ScrollToVerticalOffset(_scroll.VerticalOffset + 12);
                    }
                }
                catch { }

                DragItem cur = _items[_dragIndex];
                if (cur.Kind == 1) return;              // 菜单整块：松开时再算（不动画面）
                MoveDragToY(pt.Y);
            }
            catch { }
        }

        /// <summary>同组内按 Y 位置换位（Kind 0 = 直接插件，Kind 2 = 同一菜单的成员）。</summary>
        private void MoveDragToY(double y)
        {
            DragItem cur = _items[_dragIndex];
            string grp = cur.Group;

            int rank = 0, count = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Group != grp) continue;
                if (i < _dragIndex) rank++;
                count++;
            }
            if (count <= 1) return;

            int target = count - 1;
            int seen = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                if (i == _dragIndex) continue;
                if (_items[i].Group != grp) continue;
                try
                {
                    Border b = _items[i].Row;
                    Point p0 = b.TranslatePoint(new Point(0, 0), _listPanel);
                    if (y < p0.Y + b.ActualHeight / 2.0) { target = seen; break; }
                }
                catch { }
                seen++;
            }
            if (target == rank) return;

            // 把 cur 从 _items / 布局里拿掉
            _items.RemoveAt(_dragIndex);
            try { _listPanel.Children.Remove(cur.Row); } catch { }

            // 找插入点：剩下同组里的第 target 个
            int insertAt = _items.Count;
            int k2 = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Group != grp) continue;
                if (k2 == target) { insertAt = i; break; }
                k2++;
            }
            _items.Insert(insertAt, cur);
            try
            {
                int childInsert = _listPanel.Children.Count;
                if (insertAt + 1 < _items.Count)
                {
                    int ci = _listPanel.Children.IndexOf(_items[insertAt + 1].Row);
                    if (ci >= 0) childInsert = ci;
                }
                _listPanel.Children.Insert(childInsert, cur.Row);
            }
            catch { }
            _dragIndex = insertAt;
        }

        private void OnListMouseUp(object sender, MouseButtonEventArgs e)
        {
            try
            {
                if (!_dragActive) { _dragIndex = -1; return; }
                FinishDrag();
            }
            catch { }
        }

        private void FinishDrag()
        {
            DragItem cur = (_dragIndex >= 0 && _dragIndex < _items.Count) ? _items[_dragIndex] : null;
            try
            {
                if (cur != null) cur.Row.Opacity = 1.0;
            }
            catch { }
            _dragActive = false;
            _dragIndex = -1;
            try { _listPanel.ReleaseMouseCapture(); } catch { }
            if (cur != null) ApplyDrop(cur);
        }

        private static bool HasFile(List<string> list, string file)
        {
            for (int i = 0; i < list.Count; i++) if (string.Equals(list[i], file, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private DragItem FindMenuDragItem(int menuIdx)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Kind == 1 && _items[i].MenuIdx == menuIdx) return _items[i];
            }
            return null;
        }

        /// <summary>松开鼠标：把新顺序写回配置并刷新（菜单顺序 / 菜单成员顺序 / 直接插件顺序）。</summary>
        private void ApplyDrop(DragItem cur)
        {
            try
            {
                if (cur.Kind == 0)
                {
                    List<string> order = new List<string>();
                    for (int i = 0; i < _items.Count; i++)
                    {
                        if (_items[i].Kind == 0 && _items[i].Info != null) order.Add(_items[i].Info.File);
                    }
                    for (int i = 0; i < _plugins.Count; i++)
                        if (!HasFile(order, _plugins[i].File)) order.Add(_plugins[i].File);
                    _cfg.Order = order;
                }
                else if (cur.Kind == 2)
                {
                    int m = cur.MenuIdx;
                    if (m >= 0 && m < _cfg.Menus.Count)
                    {
                        List<string> items = new List<string>();
                        for (int i = 0; i < _items.Count; i++)
                        {
                            if (_items[i].Kind == 2 && _items[i].MenuIdx == m && _items[i].Info != null) items.Add(_items[i].Info.File);
                        }
                        if (items.Count > 0) _cfg.Menus[m].Items = items;
                    }
                }
                else if (cur.Kind == 1)
                {
                    int count = _cfg.Menus.Count;
                    if (count > 1)
                    {
                        int from = cur.MenuIdx;
                        int to = 0;
                        for (int i = 0; i < count; i++)
                        {
                            if (i == from) continue;
                            DragItem di = FindMenuDragItem(i);
                            if (di == null) continue;
                            try
                            {
                                Point p0 = di.Row.TranslatePoint(new Point(0, 0), _listPanel);
                                if (_lastDragY > p0.Y + di.Row.ActualHeight / 2.0) to++;
                            }
                            catch { }
                        }
                        if (to != from && to >= 0 && to < count)
                        {
                            ToolMenu mm = _cfg.Menus[from];
                            _cfg.Menus.RemoveAt(from);
                            _cfg.Menus.Insert(to, mm);
                        }
                    }
                }

                string err;
                if (!AjieMenus.Save(_cfg, out err))
                {
                    SetStatus("保存顺序失败：" + err);
                    return;
                }
                BuildList();
                if (HostControl.Instance != null) HostControl.Instance.Rebuild();
                SetStatus("已保存顺序（菜单 / 成员 / 工具栏一起刷新）。");
            }
            catch (Exception ex)
            {
                SetStatus("保存顺序失败：" + Inner(ex).Message);
            }
        }

        // ───────── 二级菜单（手动添加：工具栏上的「名称 ▾」下拉） ─────────

        private void OnMenus()
        {
            try
            {
                MenuEditDialog dlg = new MenuEditDialog(_th, _plugins);
                dlg.Owner = this;
                if (dlg.ShowDialog() == true)
                {
                    BuildList();
                    if (HostControl.Instance != null) HostControl.Instance.Rebuild();
                    SetStatus("二级菜单已保存。");
                }
            }
            catch (Exception ex)
            {
                SetStatus("打开二级菜单设置失败：" + Inner(ex).Message);
            }
        }

        // ───────── 改名 ─────────

        private void OnRename(PluginInfo p)
        {
            RenameDialog dlg = new RenameDialog(_th, p.Name);
            dlg.Owner = this;
            if (dlg.ShowDialog() != true || dlg.Result == null) return;
            string newName = dlg.Result;

            byte[] original = null;
            try { original = File.ReadAllBytes(p.Path); } catch { }

            string err;
            bool ok = AjieBridge.RenamePlugin(p.Path, newName, out err);
            if (!ok)
            {
                if (original != null)
                {
                    try { File.WriteAllBytes(p.Path, original); } catch { }
                }
                SetStatus("修改插件名称失败：" + err);
                AjieDialog.Error("修改插件名称失败", err, null);
                BuildList();
                return;
            }
            AjieBridge.NotifyChanged();
            BuildList();
            if (HostControl.Instance != null) HostControl.Instance.Rebuild();
            SetStatus("已改名为「" + newName + "」。");
        }

        // ───────── 编辑插件代码（按住 Shift 点「改名」 进这里） ─────────

        private void OnEditPlugin(PluginInfo p)
        {
            if (p == null) return;
            if (!File.Exists(p.Path)) { SetStatus("找不到插件文件：" + p.File); return; }
            PluginEditorWindow dlg = new PluginEditorWindow(_th, p);
            dlg.Owner = this;
            try { dlg.ShowDialog(); }
            catch (Exception ex) { SetStatus("打开编辑器失败：" + Inner(ex).Message); return; }
            if (dlg.Saved)
            {
                BuildList();
                SetStatus("已保存并刷新插件：「" + dlg.FinalName + "」。");
                if (HostControl.Instance != null) HostControl.Instance.Rebuild();
            }
        }

        /// <summary>测试/外部用：打开第 index 个插件的编辑器。</summary>
        internal void EditPluginAt(int index)
        {
            if (index < 0 || index >= _rows.Count) return;
            OnEditPlugin(_rows[index].Info);
        }

        // ───────── 修复卡住（插件操作后 CDR 关不掉文档） ─────────

        private void Unstuck()
        {
            string info;
            bool ok = AjieBridge.ResetStuck(out info);
            try { Clipboard.SetText(info); } catch { }
            string flat = (info ?? "").Replace("\r", "").Replace("\n", " / ");
            string head = ok ? "已诊断并修复（完整报告已复制到剪贴板，可直接粘贴给 AI）：" : "诊断完成（报告已复制）：";
            SetStatus(head + flat);
        }

        // ───────── 删除 ─────────

        private void OnDelete(PluginInfo p)
        {
            ConfirmDialog dlg = new ConfirmDialog(_th, "删除插件",
                "确定删除插件「" + p.Name + "」吗？\n" + p.File, "删除", true);
            dlg.Owner = this;
            if (dlg.ShowDialog() != true) return;
            try
            {
                if (File.Exists(p.Path))
                {
                    // 删除前先备份到 orc\ai\backup\deleted\（操作手册写了「删除会备份」；之前直接删、没备份）
                    try
                    {
                        string orc = AjieBridge.OrcDir;
                        if (!string.IsNullOrEmpty(orc))
                        {
                            string bk = Path.Combine(orc, "ai", "backup", "deleted");
                            Directory.CreateDirectory(bk);
                            string bkFile = Path.Combine(bk, Path.GetFileNameWithoutExtension(p.Path) + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".json");
                            File.Copy(p.Path, bkFile, true);
                        }
                    }
                    catch { }
                    File.Delete(p.Path);
                }
                AjieBridge.NotifyChanged();
                BuildList();
                if (HostControl.Instance != null) HostControl.Instance.Rebuild();
                SetStatus("已删除「" + p.Name + "」。");
            }
            catch (Exception ex)
            {
                SetStatus("删除失败：" + ex.Message);
            }
        }

        // ───────── 导入 / 目录 ─────────

        /// <summary>新建插件：打开插件编辑器（空模板），保存时写新的时间戳 json。</summary>
        private void OnNewPlugin()
        {
            try
            {
                PluginEditorWindow ed = new PluginEditorWindow(_th, null);
                ed.Owner = this;
                ed.ShowDialog();
                BuildList();
                if (HostControl.Instance != null) HostControl.Instance.Rebuild();
            }
            catch (Exception ex)
            {
                SetStatus("打开新建插件失败：" + Inner(ex).Message);
            }
        }

        private void OnImport()
        {
            OpenFileDialog dlg = new OpenFileDialog();
            dlg.Title = "导入插件 JSON";
            dlg.Filter = "插件 JSON (*.json)|*.json|所有文件 (*.*)|*.*";
            dlg.Multiselect = true;
            if (dlg.ShowDialog(this) != true) return;

            int okCount = 0;
            List<string> errs = new List<string>();
            for (int i = 0; i < dlg.FileNames.Length; i++)
            {
                string src = dlg.FileNames[i];
                string err;
                string dest = AjieBridge.ImportPlugin(src, out err);
                if (dest != null) okCount++;
                else errs.Add(Path.GetFileName(src) + "：" + err);
            }
            BuildList();
            if (HostControl.Instance != null) HostControl.Instance.Rebuild();
            string msg = "已导入 " + okCount + " 个。";
            if (errs.Count > 0) msg = msg + " 失败 " + errs.Count + " 个：" + string.Join("；", errs.ToArray());
            SetStatus(msg);
        }

        private void OpenDir()
        {
            string dir = AjieBridge.AiDir;
            if (string.IsNullOrEmpty(dir)) return;
            try { Directory.CreateDirectory(dir); } catch { }
            Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
        }

        // ───────── 给测试/外部用的小入口 ─────────

        internal int RowCount { get { return _rows.Count; } }
        internal bool GetRowChecked(int index) { return index >= 0 && index < _rows.Count && _rows[index].Checked; }
        internal string CountLabel { get { return _countText.Text; } }
        internal void SetRowChecked(int index, bool on)
        {
            if (index < 0 || index >= _rows.Count) return;
            ToggleRow(_rows[index], on);
        }
        internal void SetAllRows(bool on) { SetAll(on); }
    }

    /// <summary>「修改插件名称」小对话框。</summary>
    internal sealed class RenameDialog : Window
    {
        private readonly UiTheme _th;
        private readonly string _old;
        private readonly TextBox _box = new TextBox();
        private readonly TextBlock _hint = new TextBlock();

        public string Result;

        public RenameDialog(UiTheme th, string oldName)
        {
            _th = th;
            _old = oldName ?? "";

            Title = "修改名称";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            Width = 380;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Topmost = true;   // v1.27：宿主小对话框同样置顶
            FontFamily = SystemFonts.MessageFontFamily;
            FontSize = 12.5;

            Border card = new Border();
            card.CornerRadius = new CornerRadius(12);
            card.Background = Ui.B(_th.WinBg);
            card.BorderBrush = Ui.B(_th.WinBorder);
            card.BorderThickness = new Thickness(1);
            DropShadowEffect sh = new DropShadowEffect();
            sh.BlurRadius = 18;
            sh.ShadowDepth = 4;
            sh.Direction = 270;
            sh.Opacity = 0.30;
            sh.Color = Colors.Black;
            card.Effect = sh;
            Content = card;

            StackPanel root = new StackPanel();
            root.Margin = new Thickness(20, 16, 20, 16);
            card.Child = root;

            TextBlock title = new TextBlock();
            title.Text = "修改插件名称";
            title.FontSize = 15;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = Ui.B(_th.Text);
            root.Children.Add(title);

            TextBlock sub = new TextBlock();
            sub.Text = "输入新的名称，最多 80 个字符。";
            sub.FontSize = 11;
            sub.Foreground = Ui.B(_th.Hint);
            sub.Margin = new Thickness(0, 4, 0, 0);
            root.Children.Add(sub);

            Border wrap = new Border();
            wrap.CornerRadius = new CornerRadius(8);
            wrap.Background = Ui.B(_th.RowBg);
            wrap.BorderBrush = Ui.B(_th.BtnBorder);
            wrap.BorderThickness = new Thickness(1);
            wrap.Margin = new Thickness(0, 12, 0, 0);
            root.Children.Add(wrap);

            _box.Text = _old;
            _box.FontSize = 13.5;
            _box.Padding = new Thickness(9, 6, 9, 6);
            _box.BorderThickness = new Thickness(0);
            _box.Background = Brushes.Transparent;
            _box.Foreground = Ui.B(_th.Text);
            _box.CaretBrush = Ui.B(_th.Text);
            _box.MaxLength = 200;
            wrap.Child = _box;
            _box.Loaded += delegate { _box.Focus(); _box.SelectAll(); };

            _hint.Text = " ";
            _hint.FontSize = 11;
            _hint.Foreground = Ui.B(_th.Hint);
            _hint.Margin = new Thickness(0, 6, 0, 0);
            root.Children.Add(_hint);

            StackPanel btns = new StackPanel();
            btns.Orientation = Orientation.Horizontal;
            btns.HorizontalAlignment = HorizontalAlignment.Right;
            btns.Margin = new Thickness(0, 14, 0, 0);

            Border cancel = Ui.Pill("取消", _th.Text, _th.RowBg, _th.RowHover, 12.5, false, delegate { Result = null; Close(); });
            cancel.CornerRadius = new CornerRadius(8);
            cancel.Padding = new Thickness(16, 6, 16, 6);
            cancel.BorderBrush = Ui.B(_th.BtnBorder);
            cancel.BorderThickness = new Thickness(1);
            btns.Children.Add(cancel);

            Border ok = Ui.Grad("确定", _th.BarA, _th.BarB, 12.5, true, delegate { Confirm(); });
            ok.Margin = new Thickness(8, 0, 0, 0);
            btns.Children.Add(ok);
            root.Children.Add(btns);

            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { Result = null; Close(); }
                else if (e.Key == Key.Enter) { Confirm(); e.Handled = true; }
            };
        }

        private static Brush Gradient(Color a, Color b)
        {
            LinearGradientBrush lg = new LinearGradientBrush();
            lg.StartPoint = new Point(0, 0);
            lg.EndPoint = new Point(1, 0);
            lg.GradientStops.Add(new GradientStop(a, 0));
            lg.GradientStops.Add(new GradientStop(b, 1));
            return lg;
        }

        private void Confirm()
        {
            string name = (_box.Text ?? "").Trim();
            if (name.Length == 0)
            {
                _hint.Text = "名称不能为空。";
                _hint.Foreground = Ui.B(_th.Danger);
                return;
            }
            if (name.Length > 80)
            {
                _hint.Text = "名称不能超过 80 个字符（现在 " + name.Length + " 个）。";
                _hint.Foreground = Ui.B(_th.Danger);
                return;
            }
            if (name == _old)
            {
                Result = null;
                Close();
                return;
            }
            Result = name;
            // 注意：ShowDialog() 在只调用 Close() 时返回 false（不是 true）→ 必须显式设 DialogResult 才认成功
            DialogResult = true;
        }
    }

    /// <summary>确认小对话框（删除等）。</summary>
    internal sealed class ConfirmDialog : Window
    {
        public ConfirmDialog(UiTheme th, string titleText, string message, string okText, bool danger)
        {
            Title = titleText;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            Width = 380;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Topmost = true;   // v1.27：宿主小对话框同样置顶
            FontFamily = SystemFonts.MessageFontFamily;
            FontSize = 12.5;

            Border card = new Border();
            card.CornerRadius = new CornerRadius(12);
            card.Background = Ui.B(th.WinBg);
            card.BorderBrush = Ui.B(th.WinBorder);
            card.BorderThickness = new Thickness(1);
            DropShadowEffect sh = new DropShadowEffect();
            sh.BlurRadius = 18;
            sh.ShadowDepth = 4;
            sh.Direction = 270;
            sh.Opacity = 0.30;
            sh.Color = Colors.Black;
            card.Effect = sh;
            Content = card;

            StackPanel root = new StackPanel();
            root.Margin = new Thickness(20, 16, 20, 16);
            card.Child = root;

            TextBlock title = new TextBlock();
            title.Text = titleText;
            title.FontSize = 15;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = Ui.B(th.Text);
            root.Children.Add(title);

            TextBlock msg = new TextBlock();
            msg.Text = message;
            msg.FontSize = 12.5;
            msg.Foreground = Ui.B(th.Sub);
            msg.TextWrapping = TextWrapping.Wrap;
            msg.Margin = new Thickness(0, 10, 0, 0);
            root.Children.Add(msg);

            StackPanel btns = new StackPanel();
            btns.Orientation = Orientation.Horizontal;
            btns.HorizontalAlignment = HorizontalAlignment.Right;
            btns.Margin = new Thickness(0, 16, 0, 0);

            Border cancel = Ui.Pill("取消", th.Text, th.RowBg, th.RowHover, 12.5, false, delegate { DialogResult = false; });
            cancel.CornerRadius = new CornerRadius(8);
            cancel.Padding = new Thickness(16, 6, 16, 6);
            cancel.BorderBrush = Ui.B(th.BtnBorder);
            cancel.BorderThickness = new Thickness(1);
            btns.Children.Add(cancel);

            Color okBg = danger ? th.Danger : th.Accent;
            Border ok = Ui.Pill(okText, danger ? Colors.White : th.TickFg, Ui.A(okBg, 235), okBg, 12.5, true,
                delegate { DialogResult = true; });
            ok.CornerRadius = new CornerRadius(8);
            ok.Padding = new Thickness(16, 6, 16, 6);
            ok.Margin = new Thickness(8, 0, 0, 0);
            btns.Children.Add(ok);
            root.Children.Add(btns);

            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { DialogResult = false; }
                else if (e.Key == Key.Enter) { DialogResult = true; }
            };
        }
    }
}