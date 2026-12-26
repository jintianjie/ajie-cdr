// 「二级菜单」编辑窗（2026-12-21 v1.18）
//  两栏穿梭式操作：左「可用插件」→ 中间按钮 / 双击 → 右「菜单内插件」
//  - 顶部 chips 切换 / 新建菜单；名称 + 上移 / 下移 / 删除菜单
//  - 右栏成员用 ↑↓ 按钮调顺序（不再拖拽）
//  - 保存 → 写 orc\ajie-menus.json（AjieMenus.Save）
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace AjieHost
{
    internal sealed class MenuEditDialog : Window
    {
        private readonly UiTheme _th;
        private readonly List<PluginInfo> _plugins;
        private ToolbarConfig _cfg;
        private int _sel = -1;
        private bool _suppress;

        private readonly WrapPanel _chips = new WrapPanel();
        private readonly List<TextBlock> _chipTexts = new List<TextBlock>();
        private readonly TextBox _nameBox = new TextBox();
        private readonly TextBlock _status = new TextBlock();
        private readonly TextBlock _availCount = new TextBlock();
        private readonly TextBlock _memberCount = new TextBlock();
        private readonly StackPanel _availPanel = new StackPanel();
        private readonly StackPanel _memberPanel = new StackPanel();
        private readonly ScrollViewer _availScroll = new ScrollViewer();
        private readonly ScrollViewer _memberScroll = new ScrollViewer();
        private PluginInfo _availSel;
        private PluginInfo _memberSel;

        public MenuEditDialog(UiTheme th, List<PluginInfo> plugins)
        {
            _th = th;
            _cfg = AjieMenus.Load();
            // 按配置里的全局顺序（Order）排好再显示：左栏「可用插件」的顺序 = 主页 / 工具栏上直接显示按钮的顺序
            List<PluginInfo> src = plugins == null ? new List<PluginInfo>() : new List<PluginInfo>(plugins);
            _plugins = AjieMenus.ApplyOrder(src, _cfg.Order);

            Title = "二级菜单";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            Width = 640;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Topmost = true;   // v1.27：插件窗全部置顶后，二级菜单编辑窗也必须置顶
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            FontFamily = SystemFonts.MessageFontFamily;
            FontSize = 12.5;
            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { DialogResult = false; }
            };

            Style sb = SettingsWindow.BuildScrollBarStyle(Ui.A(_th.Sub, 110), Ui.A(_th.Sub, 170));
            if (sb != null) Resources.Add(typeof(ScrollBar), sb);

            Border card = new Border();
            card.CornerRadius = new CornerRadius(12);
            card.Background = Ui.B(_th.WinBg);
            card.BorderBrush = Ui.B(_th.WinBorder);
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
            card.Child = root;
            root.Children.Add(BuildHeader());

            StackPanel body = new StackPanel();
            body.Margin = new Thickness(18, 12, 18, 16);
            root.Children.Add(body);

            TextBlock hint = new TextBlock();
            hint.Text = "左栏是还没放进任何菜单的插件（已挂在某个菜单底下的不再显示），右栏是当前菜单里的。单击选中 → 点中间按钮移动，或直接双击插件。↑ / ↓：右栏（中间按钮）调菜单内顺序；左栏（标题旁 ↑↓）调主页 / 工具栏按钮顺序。点「保存并刷新」生效。";
            hint.FontSize = 11;
            hint.Foreground = Ui.B(_th.Hint);
            hint.TextWrapping = TextWrapping.Wrap;
            body.Children.Add(hint);

            // ── 菜单 chips ──
            _chips.Margin = new Thickness(0, 12, 0, 0);
            body.Children.Add(_chips);

            // ── 当前菜单：名称 + 上移 / 下移 / 删除 ──
            Grid editRow = new Grid();
            ColumnDefinition ec0 = new ColumnDefinition();
            ec0.Width = GridLength.Auto;
            editRow.ColumnDefinitions.Add(ec0);
            ColumnDefinition ec1 = new ColumnDefinition();
            editRow.ColumnDefinitions.Add(ec1);
            ColumnDefinition ec2 = new ColumnDefinition();
            ec2.Width = GridLength.Auto;
            editRow.ColumnDefinitions.Add(ec2);
            editRow.Margin = new Thickness(0, 10, 0, 0);

            TextBlock lbl = new TextBlock();
            lbl.Text = "菜单名称";
            lbl.FontSize = 12;
            lbl.Foreground = Ui.B(_th.Sub);
            lbl.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(lbl, 0);
            editRow.Children.Add(lbl);

            Border wrap = new Border();
            wrap.CornerRadius = new CornerRadius(7);
            wrap.Background = Ui.B(_th.RowBg);
            wrap.BorderBrush = Ui.B(_th.BtnBorder);
            wrap.BorderThickness = new Thickness(1);
            wrap.Margin = new Thickness(8, 0, 8, 0);
            Grid.SetColumn(wrap, 1);
            _nameBox.FontSize = 13;
            _nameBox.Padding = new Thickness(8, 4, 8, 4);
            _nameBox.BorderThickness = new Thickness(0);
            _nameBox.Background = Brushes.Transparent;
            _nameBox.Foreground = Ui.B(_th.Text);
            _nameBox.CaretBrush = Ui.B(_th.Text);
            _nameBox.MaxLength = 40;
            _nameBox.TextChanged += OnNameChanged;
            wrap.Child = _nameBox;
            editRow.Children.Add(wrap);

            StackPanel ops = new StackPanel();
            ops.Orientation = Orientation.Horizontal;
            ops.VerticalAlignment = VerticalAlignment.Center;
            Border up = Ui.Pill("↑", _th.Text, _th.RowBg, _th.RowHover, 12.5, false, delegate { MoveSel(-1); });
            up.CornerRadius = new CornerRadius(7);
            up.Padding = new Thickness(10, 4, 10, 4);
            up.BorderBrush = Ui.B(_th.BtnBorder);
            up.BorderThickness = new Thickness(1);
            up.ToolTip = "菜单往前挪";
            Border down = Ui.Pill("↓", _th.Text, _th.RowBg, _th.RowHover, 12.5, false, delegate { MoveSel(1); });
            down.CornerRadius = new CornerRadius(7);
            down.Padding = new Thickness(10, 4, 10, 4);
            down.BorderBrush = Ui.B(_th.BtnBorder);
            down.BorderThickness = new Thickness(1);
            down.Margin = new Thickness(5, 0, 0, 0);
            down.ToolTip = "菜单往后挪";
            Border del = Ui.Pill("删除", _th.Danger, Ui.A(_th.Danger, 24), Ui.A(_th.Danger, 56), 12, false, delegate { DeleteSel(); });
            del.CornerRadius = new CornerRadius(7);
            del.Padding = new Thickness(10, 4, 10, 4);
            del.Margin = new Thickness(5, 0, 0, 0);
            del.ToolTip = "删掉这个菜单（插件不受影响）";
            ops.Children.Add(up);
            ops.Children.Add(down);
            ops.Children.Add(del);
            Grid.SetColumn(ops, 2);
            editRow.Children.Add(ops);
            body.Children.Add(editRow);

            // ── 两栏穿梭框 ──
            body.Children.Add(BuildShuttle());

            // ── 底部 ──
            StackPanel btns = new StackPanel();
            btns.Orientation = Orientation.Horizontal;
            btns.Margin = new Thickness(0, 14, 0, 0);

            Border save = Ui.Grad("保存并刷新", _th.BarA, _th.BarB, 12.5, true, delegate { OnSave(); });
            save.Padding = new Thickness(16, 6, 16, 6);
            save.ToolTip = "保存到 orc\\ajie-menus.json，并立刻刷新工具栏";
            btns.Children.Add(save);

            Border cancel = Ui.Pill("取消", _th.Text, _th.RowBg, _th.RowHover, 12.5, false, delegate { DialogResult = false; });
            cancel.CornerRadius = new CornerRadius(8);
            cancel.Padding = new Thickness(14, 6, 14, 6);
            cancel.BorderBrush = Ui.B(_th.BtnBorder);
            cancel.BorderThickness = new Thickness(1);
            cancel.Margin = new Thickness(8, 0, 0, 0);
            btns.Children.Add(cancel);
            body.Children.Add(btns);

            _status.Foreground = Ui.B(_th.Sub);
            _status.FontSize = 11.5;
            _status.Margin = new Thickness(0, 9, 0, 0);
            _status.TextWrapping = TextWrapping.Wrap;
            body.Children.Add(_status);

            _sel = _cfg.Menus.Count > 0 ? 0 : -1;
            RebuildAll();
        }

        // ───────── 头部 ─────────

        private Border BuildHeader()
        {
            Border bar = new Border();
            bar.Height = 46;
            bar.CornerRadius = new CornerRadius(12, 12, 0, 0);
            LinearGradientBrush lg = new LinearGradientBrush();
            lg.StartPoint = new Point(0, 0);
            lg.EndPoint = new Point(1, 0);
            lg.GradientStops.Add(new GradientStop(_th.BarA, 0));
            lg.GradientStops.Add(new GradientStop(_th.BarB, 1));
            bar.Background = lg;
            bar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState != MouseButtonState.Pressed) return;
                DependencyObject d = e.OriginalSource as DependencyObject;
                while (d != null)
                {
                    FrameworkElement fe = d as FrameworkElement;
                    if (fe != null && fe.Name == "btnCloseX") return;
                    try { d = VisualTreeHelper.GetParent(d); } catch { break; }
                }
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

            TextBlock tt = new TextBlock();
            tt.Text = "二级菜单";
            tt.Foreground = Brushes.White;
            tt.FontSize = 14.5;
            tt.FontWeight = FontWeights.SemiBold;
            sp.Children.Add(tt);

            TextBlock sub = new TextBlock();
            sub.Text = "工具栏下拉菜单（手动添加）";
            sub.Foreground = new SolidColorBrush(Color.FromArgb(190, 255, 255, 255));
            sub.FontSize = 11;
            sub.Margin = new Thickness(10, 2, 0, 0);
            sub.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(sub);
            Grid.SetColumn(sp, 0);
            hg.Children.Add(sp);

            Border close = new Border();
            close.Width = 34;
            close.Height = 34;
            close.CornerRadius = new CornerRadius(9);
            close.Margin = new Thickness(0, 0, 10, 0);
            close.Background = Brushes.Transparent;
            close.VerticalAlignment = VerticalAlignment.Center;
            close.Cursor = Cursors.Hand;
            close.Name = "btnCloseX";
            TextBlock ctxt = new TextBlock();
            ctxt.Text = "✕";
            ctxt.Foreground = Brushes.White;
            ctxt.FontSize = 13.5;
            ctxt.HorizontalAlignment = HorizontalAlignment.Center;
            ctxt.VerticalAlignment = VerticalAlignment.Center;
            close.Child = ctxt;
            close.MouseEnter += delegate { close.Background = new SolidColorBrush(Color.FromArgb(52, 255, 255, 255)); };
            close.MouseLeave += delegate { close.Background = Brushes.Transparent; };
            close.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            close.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; DialogResult = false; };
            Grid.SetColumn(close, 1);
            hg.Children.Add(close);

            bar.Child = hg;
            return bar;
        }

        // ───────── 两栏穿梭框 ─────────

        private UIElement BuildShuttle()
        {
            Grid g = new Grid();
            ColumnDefinition c0 = new ColumnDefinition();
            c0.Width = new GridLength(1, GridUnitType.Star);
            ColumnDefinition c1 = new ColumnDefinition();
            c1.Width = GridLength.Auto;
            ColumnDefinition c2 = new ColumnDefinition();
            c2.Width = new GridLength(1, GridUnitType.Star);
            g.ColumnDefinitions.Add(c0);
            g.ColumnDefinitions.Add(c1);
            g.ColumnDefinitions.Add(c2);
            g.Margin = new Thickness(0, 12, 0, 0);

            // ─ 左栏：可用插件 ─
            Border left = new Border();
            left.CornerRadius = new CornerRadius(9);
            left.Background = Ui.B(_th.RowBg);
            left.BorderBrush = Ui.B(_th.RowBorder);
            left.BorderThickness = new Thickness(1);
            StackPanel leftSp = new StackPanel();
            left.Child = leftSp;

            Grid leftTitle = new Grid();
            leftTitle.Margin = new Thickness(12, 10, 12, 4);   // 标题离边框留白
            TextBlock lh = new TextBlock();
            lh.Text = "可用插件";
            lh.FontSize = 12;
            lh.FontWeight = FontWeights.SemiBold;
            lh.Foreground = Ui.B(_th.Sub);
            lh.VerticalAlignment = VerticalAlignment.Center;
            leftTitle.Children.Add(lh);

            // 左栏排序（v1.23）：↑ ↓ 调「可用插件」顺序 = 调主页 / 工具栏上直接显示的按钮顺序
            StackPanel leftBar = new StackPanel();
            leftBar.Orientation = Orientation.Horizontal;
            leftBar.HorizontalAlignment = HorizontalAlignment.Right;
            leftBar.VerticalAlignment = VerticalAlignment.Center;
            Border availUp = Ui.Pill("↑", _th.Text, _th.RowBg, _th.RowHover, 12, false, delegate { MoveAvail(-1); });
            availUp.CornerRadius = new CornerRadius(6);
            availUp.Padding = new Thickness(7, 1, 7, 1);
            availUp.BorderBrush = Ui.B(_th.BtnBorder);
            availUp.BorderThickness = new Thickness(1);
            availUp.ToolTip = "把左栏选中的插件往上挪（同时调整主页 / 工具栏按钮顺序）";
            Border availDown = Ui.Pill("↓", _th.Text, _th.RowBg, _th.RowHover, 12, false, delegate { MoveAvail(1); });
            availDown.CornerRadius = new CornerRadius(6);
            availDown.Padding = new Thickness(7, 1, 7, 1);
            availDown.BorderBrush = Ui.B(_th.BtnBorder);
            availDown.BorderThickness = new Thickness(1);
            availDown.Margin = new Thickness(4, 0, 0, 0);
            availDown.ToolTip = "把左栏选中的插件往下挪（同时调整主页 / 工具栏按钮顺序）";
            leftBar.Children.Add(availUp);
            leftBar.Children.Add(availDown);
            _availCount.FontSize = 11.5;
            _availCount.Foreground = Ui.B(_th.Hint);
            _availCount.VerticalAlignment = VerticalAlignment.Center;
            _availCount.Margin = new Thickness(7, 0, 0, 0);
            leftBar.Children.Add(_availCount);
            leftTitle.Children.Add(leftBar);
            leftSp.Children.Add(leftTitle);

            _availScroll.MaxHeight = 260;
            _availScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _availScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _availScroll.Margin = new Thickness(10, 4, 10, 12);
            _availScroll.Focusable = false;
            _availScroll.Content = _availPanel;
            leftSp.Children.Add(_availScroll);
            Grid.SetColumn(left, 0);
            g.Children.Add(left);

            // ─ 中间：操作按钮 ─
            StackPanel mid = new StackPanel();
            mid.Orientation = Orientation.Vertical;
            mid.VerticalAlignment = VerticalAlignment.Center;
            mid.Margin = new Thickness(8, 0, 8, 0);

            Border addBtn = Ui.Pill("加入 →", _th.TickFg, _th.Accent, Ui.A(_th.Accent, 210), 12, true, delegate { AddSel(); });
            addBtn.CornerRadius = new CornerRadius(7);
            addBtn.Padding = new Thickness(8, 6, 8, 6);
            addBtn.ToolTip = "把左栏选中的插件放进当前菜单（也可双击左栏插件）";
            mid.Children.Add(addBtn);

            Border removeBtn = Ui.Pill("← 移除", _th.Text, _th.RowBg, _th.RowHover, 12, false, delegate { RemoveSel(); });
            removeBtn.CornerRadius = new CornerRadius(7);
            removeBtn.Padding = new Thickness(8, 6, 8, 6);
            removeBtn.Margin = new Thickness(0, 8, 0, 0);
            removeBtn.BorderBrush = Ui.B(_th.BtnBorder);
            removeBtn.BorderThickness = new Thickness(1);
            removeBtn.ToolTip = "把右栏选中的插件移出当前菜单（也可双击右栏插件）";
            mid.Children.Add(removeBtn);

            Border moveUp = Ui.Pill("↑", _th.Text, _th.RowBg, _th.RowHover, 12.5, false, delegate { MoveMember(-1); });
            moveUp.CornerRadius = new CornerRadius(7);
            moveUp.Padding = new Thickness(8, 4, 8, 4);
            moveUp.Margin = new Thickness(0, 14, 0, 0);
            moveUp.BorderBrush = Ui.B(_th.BtnBorder);
            moveUp.BorderThickness = new Thickness(1);
            moveUp.ToolTip = "把右栏选中的插件在菜单里往上挪";
            mid.Children.Add(moveUp);

            Border moveDown = Ui.Pill("↓", _th.Text, _th.RowBg, _th.RowHover, 12.5, false, delegate { MoveMember(1); });
            moveDown.CornerRadius = new CornerRadius(7);
            moveDown.Padding = new Thickness(8, 4, 8, 4);
            moveDown.Margin = new Thickness(0, 5, 0, 0);
            moveDown.BorderBrush = Ui.B(_th.BtnBorder);
            moveDown.BorderThickness = new Thickness(1);
            moveDown.ToolTip = "把右栏选中的插件在菜单里往下挪";
            mid.Children.Add(moveDown);
            Grid.SetColumn(mid, 1);
            g.Children.Add(mid);

            // ─ 右栏：菜单内插件 ─
            Border right = new Border();
            right.CornerRadius = new CornerRadius(9);
            right.Background = Ui.B(_th.RowBg);
            right.BorderBrush = Ui.B(_th.RowBorder);
            right.BorderThickness = new Thickness(1);
            StackPanel rightSp = new StackPanel();
            right.Child = rightSp;

            Grid rightTitle = new Grid();
            rightTitle.Margin = new Thickness(12, 10, 12, 4);   // 标题离边框留白
            TextBlock rh = new TextBlock();
            rh.Text = "菜单内插件";
            rh.FontSize = 12;
            rh.FontWeight = FontWeights.SemiBold;
            rh.Foreground = Ui.B(_th.Sub);
            rh.VerticalAlignment = VerticalAlignment.Center;
            rightTitle.Children.Add(rh);
            _memberCount.FontSize = 11.5;
            _memberCount.Foreground = Ui.B(_th.Hint);
            _memberCount.HorizontalAlignment = HorizontalAlignment.Right;
            _memberCount.VerticalAlignment = VerticalAlignment.Center;
            rightTitle.Children.Add(_memberCount);
            rightSp.Children.Add(rightTitle);

            _memberScroll.MaxHeight = 260;
            _memberScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _memberScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _memberScroll.Margin = new Thickness(10, 4, 10, 12);
            _memberScroll.Focusable = false;
            _memberScroll.Content = _memberPanel;
            rightSp.Children.Add(_memberScroll);
            Grid.SetColumn(right, 2);
            g.Children.Add(right);

            return g;
        }

        // ───────── chips（选菜单 + 新建） ─────────

        private void RebuildChips()
        {
            _chips.Children.Clear();
            _chipTexts.Clear();
            for (int i = 0; i < _cfg.Menus.Count; i++)
            {
                int idx = i;
                ToolMenu m = _cfg.Menus[i];
                bool sel = i == _sel;
                Color fg = sel ? _th.TickFg : _th.Text;
                Color bg = sel ? _th.Accent : _th.RowBg;
                Color bgHover = sel ? _th.Accent : _th.RowHover;
                Border chip = Ui.Pill(m.Name + " ▾", fg, bg, bgHover, 12, sel, delegate { _sel = idx; _availSel = null; _memberSel = null; RebuildAll(); });
                chip.CornerRadius = new CornerRadius(7);
                chip.Padding = new Thickness(11, 4, 11, 4);
                chip.BorderBrush = Ui.B(_th.BtnBorder);
                chip.BorderThickness = new Thickness(1);
                chip.Margin = new Thickness(0, 0, 6, 6);
                chip.ToolTip = "点这里编辑这个菜单";
                _chips.Children.Add(chip);
                _chipTexts.Add(chip.Child as TextBlock);
            }
            Border add = Ui.Pill("＋ 新建菜单", _th.Accent, Ui.A(_th.Accent, 22), Ui.A(_th.Accent, 50), 12, false, delegate { AddMenu(); });
            add.CornerRadius = new CornerRadius(7);
            add.Padding = new Thickness(11, 4, 11, 4);
            add.BorderBrush = Ui.B(_th.Accent);
            add.BorderThickness = new Thickness(1);
            add.Margin = new Thickness(0, 0, 6, 6);
            add.ToolTip = "新建一个二级菜单（新菜单名在下面改）";
            _chips.Children.Add(add);
        }

        private void RebuildAll()
        {
            RebuildChips();
            _suppress = true;
            try
            {
                if (_sel >= 0 && _sel < _cfg.Menus.Count)
                {
                    _nameBox.Text = _cfg.Menus[_sel].Name;
                    _nameBox.IsEnabled = true;
                }
                else
                {
                    _nameBox.Text = "";
                    _nameBox.IsEnabled = false;
                }
            }
            catch { }
            finally { _suppress = false; }
            RebuildLists();
        }

        /// <summary>重建两栏列表。左栏 = 不在菜单里的插件；右栏 = 菜单里的插件（按 Items 顺序）。</summary>
        private void RebuildLists()
        {
            double avOff = 0, meOff = 0;
            try { avOff = _availScroll.VerticalOffset; meOff = _memberScroll.VerticalOffset; } catch { }

            _availPanel.Children.Clear();
            _memberPanel.Children.Clear();

            if (_sel < 0 || _sel >= _cfg.Menus.Count)
            {
                _availCount.Text = "";
                _memberCount.Text = "";
                TextBlock e0 = new TextBlock();
                e0.Text = "（先建一个菜单）";
                e0.Foreground = Ui.B(_th.Sub);
                e0.FontSize = 12;
                e0.Margin = new Thickness(4, 6, 0, 6);
                _availPanel.Children.Add(e0);
                return;
            }

            ToolMenu cur = _cfg.Menus[_sel];

            // 右栏：菜单成员，按 Items 顺序
            int memberN = 0;
            for (int k = 0; k < cur.Items.Count; k++)
            {
                PluginInfo p = FindPlugin(cur.Items[k]);
                if (p == null) continue;
                PluginInfo cap = p;
                int mk = k;
                bool selected = _memberSel != null && string.Equals(_memberSel.File, p.File, StringComparison.OrdinalIgnoreCase);
                Border row = MakePickRow(p, selected,
                    delegate { _memberSel = cap; _availSel = null; RebuildLists(); },
                    delegate { _memberSel = cap; _availSel = null; RemoveSel(); });
                _memberPanel.Children.Add(row);
                memberN++;
            }

            // 左栏：还没进任何二级菜单的插件（已挂在某个菜单底下的不再显示，避免重复加入）
            // 顺序 = 全局 Order（ApplyOrder 后的顺序）→ 和主页 / 工具栏按钮顺序一致
            int availN = 0;
            List<PluginInfo> availList = GetAvailList();
            for (int i = 0; i < availList.Count; i++)
            {
                PluginInfo p = availList[i];
                PluginInfo cap = p;
                bool selected = _availSel != null && string.Equals(_availSel.File, p.File, StringComparison.OrdinalIgnoreCase);
                Border row = MakePickRow(p, selected,
                    delegate { _availSel = cap; _memberSel = null; RebuildLists(); },
                    delegate { _availSel = cap; _memberSel = null; AddSel(); });
                _availPanel.Children.Add(row);
                availN++;
            }

            _availCount.Text = "(" + availN + ")";
            _memberCount.Text = "(" + memberN + ")";

            if (memberN == 0)
            {
                TextBlock e1 = new TextBlock();
                e1.Text = "（还没放插件进来）";
                e1.Foreground = Ui.B(_th.Sub);
                e1.FontSize = 11.5;
                e1.Margin = new Thickness(6, 6, 0, 6);
                _memberPanel.Children.Add(e1);
            }
            if (availN == 0)
            {
                TextBlock e2 = new TextBlock();
                e2.Text = "（没有可用插件）";
                e2.Foreground = Ui.B(_th.Sub);
                e2.FontSize = 11.5;
                e2.Margin = new Thickness(6, 6, 0, 6);
                _availPanel.Children.Add(e2);
            }

            try
            {
                _availScroll.ScrollToVerticalOffset(avOff);
                _memberScroll.ScrollToVerticalOffset(meOff);
            }
            catch { }
        }

        private PluginInfo FindPlugin(string file)
        {
            for (int i = 0; i < _plugins.Count; i++)
                if (string.Equals(_plugins[i].File, file, StringComparison.OrdinalIgnoreCase)) return _plugins[i];
            return null;
        }

        private static bool HasFile(List<string> list, string file)
        {
            if (list == null || file == null) return false;
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], file, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static int IndexOfFile(List<string> list, string file)
        {
            if (list == null || file == null) return -1;
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], file, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        /// <summary>左栏「可用插件」的显示顺序：按 _cfg.Order 排（不在任何菜单里的插件），与主页 / 工具栏一致。</summary>
        private List<PluginInfo> GetAvailList()
        {
            List<PluginInfo> ordered = AjieMenus.ApplyOrder(new List<PluginInfo>(_plugins), _cfg.Order);
            List<PluginInfo> res = new List<PluginInfo>();
            for (int i = 0; i < ordered.Count; i++)
            {
                if (AjieMenus.InAnyMenu(_cfg, ordered[i].File)) continue;
                res.Add(ordered[i]);
            }
            return res;
        }

        /// <summary>可选中的行：单击选中、双击执行移动。</summary>
        private Border MakePickRow(PluginInfo p, bool selected, Action onClick, Action onDouble)
        {
            Border row = new Border();
            row.Height = 34;
            row.CornerRadius = new CornerRadius(7);
            row.Background = selected ? Ui.B(Ui.A(_th.Accent, 52)) : Ui.B(_th.RowBg);
            row.BorderBrush = selected ? Ui.B(_th.Accent) : Ui.B(_th.RowBorder);
            row.BorderThickness = new Thickness(1);
            row.Margin = new Thickness(0, 0, 0, 5);
            row.Cursor = Cursors.Hand;
            row.Padding = new Thickness(9, 0, 7, 0);

            TextBlock nm = new TextBlock();
            nm.Text = p.Name;
            nm.FontSize = 12.5;
            nm.Foreground = selected ? Ui.B(_th.Text) : Ui.B(_th.Sub);
            nm.VerticalAlignment = VerticalAlignment.Center;
            nm.TextTrimming = TextTrimming.CharacterEllipsis;
            nm.IsHitTestVisible = false;
            row.Child = nm;

            row.MouseEnter += delegate
            {
                if (!selected) row.Background = Ui.B(_th.RowHover);
            };
            row.MouseLeave += delegate
            {
                if (!selected) row.Background = Ui.B(_th.RowBg);
            };
            row.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                try { if (e.ClickCount >= 2) onDouble(); else onClick(); } catch { }
            };
            return row;
        }

        // ───────── 穿梭操作 ─────────

        private ToolMenu CurMenu()
        {
            if (_sel < 0 || _sel >= _cfg.Menus.Count) return null;
            return _cfg.Menus[_sel];
        }

        private void AddSel()
        {
            ToolMenu cur = CurMenu();
            if (cur == null) return;
            if (_availSel == null) { _status.Text = "先在左栏点一个插件，再点「加入」（或直接双击左栏插件）。"; return; }
            try
            {
                if (!AjieMenus.HasItem(cur, _availSel.File)) cur.Items.Add(_availSel.File);
                PluginInfo moved = _availSel;
                _availSel = null;
                _memberSel = moved;
                _status.Text = "已加入「" + moved.Name + "」。";
                RebuildLists();
            }
            catch { }
        }

        private void RemoveSel()
        {
            ToolMenu cur = CurMenu();
            if (cur == null) return;
            if (_memberSel == null) { _status.Text = "先在右栏点一个插件，再点「移除」（或直接双击右栏插件）。"; return; }
            try
            {
                string f = _memberSel.File;
                for (int k = cur.Items.Count - 1; k >= 0; k--)
                    if (string.Equals(cur.Items[k], f, StringComparison.OrdinalIgnoreCase)) cur.Items.RemoveAt(k);
                PluginInfo moved = _memberSel;
                _memberSel = null;
                _availSel = moved;
                _status.Text = "已移出「" + moved.Name + "」。";
                RebuildLists();
            }
            catch { }
        }

        private void MoveMember(int dir)
        {
            ToolMenu cur = CurMenu();
            if (cur == null) return;
            if (_memberSel == null) { _status.Text = "先在右栏点一个插件，再点 ↑ / ↓ 调顺序。"; return; }
            try
            {
                int idx = -1;
                for (int k = 0; k < cur.Items.Count; k++)
                    if (string.Equals(cur.Items[k], _memberSel.File, StringComparison.OrdinalIgnoreCase)) { idx = k; break; }
                if (idx < 0) return;
                int to = idx + dir;
                if (to < 0 || to >= cur.Items.Count) return;
                string f = cur.Items[idx];
                cur.Items.RemoveAt(idx);
                cur.Items.Insert(to, f);
                RebuildLists();
            }
            catch { }
        }

        /// <summary>左栏「可用插件」上下挪（v1.23）：改全局 Order → 保存后主页 / 工具栏上直接显示的按钮跟着换顺序。</summary>
        private void MoveAvail(int dir)
        {
            if (CurMenu() == null) { _status.Text = "先在左栏点一个插件，再点左栏标题旁的 ↑ / ↓ 调顺序。"; return; }
            if (_availSel == null) { _status.Text = "先在左栏点一个插件，再点左栏标题旁的 ↑ / ↓ 调顺序（会同时调整主页 / 工具栏按钮顺序）。"; return; }
            try
            {
                List<PluginInfo> avail = GetAvailList();
                int idx = -1;
                for (int i = 0; i < avail.Count; i++)
                    if (string.Equals(avail[i].File, _availSel.File, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
                if (idx < 0) return;
                int to = idx + dir;
                if (to < 0 || to >= avail.Count) return;
                // 先保证 Order 收全所有插件（没写进来的补在末尾），再交换这两个文件在 Order 里的位置
                for (int i = 0; i < _plugins.Count; i++)
                    if (!HasFile(_cfg.Order, _plugins[i].File)) _cfg.Order.Add(_plugins[i].File);
                int ia = IndexOfFile(_cfg.Order, avail[idx].File);
                int ib = IndexOfFile(_cfg.Order, avail[to].File);
                if (ia < 0 || ib < 0) return;
                string tmp = _cfg.Order[ia];
                _cfg.Order[ia] = _cfg.Order[ib];
                _cfg.Order[ib] = tmp;
                _status.Text = "左栏顺序已调整：「" + avail[to].Name + "」" + (dir < 0 ? "上移" : "下移") + "。点「保存并刷新」后主页 / 工具栏按钮顺序生效。";
                RebuildLists();
            }
            catch { }
        }

        // ───────── 菜单操作 ─────────

        private void OnNameChanged(object sender, TextChangedEventArgs e)
        {
            try
            {
                if (_suppress || _sel < 0 || _sel >= _cfg.Menus.Count) return;
                _cfg.Menus[_sel].Name = (_nameBox.Text ?? "").Trim();
                if (_sel < _chipTexts.Count && _chipTexts[_sel] != null)
                {
                    _chipTexts[_sel].Text = (_cfg.Menus[_sel].Name.Length == 0 ? "（未命名）" : _cfg.Menus[_sel].Name) + " ▾";
                }
            }
            catch { }
        }

        private void AddMenu()
        {
            try
            {
                ToolMenu m = new ToolMenu();
                string baseName = "新菜单";
                int k = 1;
                string nm = baseName;
                while (true)
                {
                    bool dup = false;
                    for (int i = 0; i < _cfg.Menus.Count; i++) if (_cfg.Menus[i].Name == nm) dup = true;
                    if (!dup) break;
                    k++;
                    nm = baseName + k;
                }
                m.Name = nm;
                _cfg.Menus.Add(m);
                _sel = _cfg.Menus.Count - 1;
                _availSel = null;
                _memberSel = null;
                RebuildAll();
                try { _nameBox.Focus(); _nameBox.SelectAll(); } catch { }
            }
            catch { }
        }

        private void DeleteSel()
        {
            try
            {
                if (_sel < 0 || _sel >= _cfg.Menus.Count) return;
                _cfg.Menus.RemoveAt(_sel);
                _sel = Math.Min(_sel, _cfg.Menus.Count - 1);
                if (_cfg.Menus.Count == 0) _sel = -1;
                _availSel = null;
                _memberSel = null;
                RebuildAll();
            }
            catch { }
        }

        private void MoveSel(int dir)
        {
            try
            {
                if (_sel < 0 || _sel >= _cfg.Menus.Count) return;
                int to = _sel + dir;
                if (to < 0 || to >= _cfg.Menus.Count) return;
                ToolMenu m = _cfg.Menus[_sel];
                _cfg.Menus.RemoveAt(_sel);
                _cfg.Menus.Insert(to, m);
                _sel = to;
                RebuildAll();
            }
            catch { }
        }

        private void OnSave()
        {
            try
            {
                // 校验：名字不能空、不能重复
                for (int i = 0; i < _cfg.Menus.Count; i++)
                {
                    string nm = (_cfg.Menus[i].Name ?? "").Trim();
                    if (nm.Length == 0)
                    {
                        _sel = i;
                        RebuildAll();
                        _status.Text = "第 " + (i + 1) + " 个菜单名称是空的，请先起个名字。";
                        return;
                    }
                    for (int k = i + 1; k < _cfg.Menus.Count; k++)
                    {
                        if (string.Equals(nm, (_cfg.Menus[k].Name ?? "").Trim(), StringComparison.Ordinal))
                        {
                            _sel = i;
                            RebuildAll();
                            _status.Text = "菜单名称重复：「" + nm + "」。换一个名字。";
                            return;
                        }
                    }
                }

                // 清理：菜单里已不存在的插件文件删掉；保留 Items 自己的顺序
                HashSet<string> knowFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < _plugins.Count; i++) knowFiles.Add(_plugins[i].File);
                for (int m = 0; m < _cfg.Menus.Count; m++)
                {
                    ToolMenu mm = _cfg.Menus[m];
                    List<string> norm = new List<string>();
                    for (int k = 0; k < mm.Items.Count; k++)
                    {
                        if (knowFiles.Contains(mm.Items[k]) && !HasFile(norm, mm.Items[k])) norm.Add(mm.Items[k]);
                    }
                    mm.Items = norm;
                }

                // 清理 Order：已不存在的插件删掉；没写进 Order 的按当前 _plugins 顺序补在末尾（保证左栏顺序完整落盘）
                List<string> normOrder = new List<string>();
                for (int k = 0; k < _cfg.Order.Count; k++)
                {
                    string f = _cfg.Order[k];
                    if (knowFiles.Contains(f) && !HasFile(normOrder, f)) normOrder.Add(f);
                }
                for (int i = 0; i < _plugins.Count; i++)
                    if (!HasFile(normOrder, _plugins[i].File)) normOrder.Add(_plugins[i].File);
                _cfg.Order = normOrder;

                string err;
                if (!AjieMenus.Save(_cfg, out err))
                {
                    _status.Text = "保存失败：" + err;
                    return;
                }
                try { DialogResult = true; }
                catch { Close(); }
            }
            catch (Exception ex)
            {
                _status.Text = "保存失败：" + ex.Message;
            }
        }

        // 给测试用的小入口
        internal int MenuCount { get { return _cfg.Menus.Count; } }
        internal ToolbarConfig Config { get { return _cfg; } }
        internal void AddMenuForTest(string name)
        {
            ToolMenu m = new ToolMenu();
            m.Name = name;
            _cfg.Menus.Add(m);
            _sel = _cfg.Menus.Count - 1;
            RebuildAll();
        }
        internal void TogglePluginForTest(int pluginIndex)
        {
            if (_sel < 0 || _sel >= _cfg.Menus.Count) return;
            if (pluginIndex < 0 || pluginIndex >= _plugins.Count) return;
            ToolMenu cur = _cfg.Menus[_sel];
            string f = _plugins[pluginIndex].File;
            if (AjieMenus.HasItem(cur, f))
            {
                for (int k = cur.Items.Count - 1; k >= 0; k--) if (string.Equals(cur.Items[k], f, StringComparison.OrdinalIgnoreCase)) cur.Items.RemoveAt(k);
            }
            else cur.Items.Add(f);
            RebuildAll();
        }
        internal void SaveForTest() { OnSave(); }
    }
}
