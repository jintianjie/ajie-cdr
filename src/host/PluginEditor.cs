// 阿杰 · 插件编辑器（2026-12-20）
//  - 直接改插件的 名称 / xaml代码 / xaml.cs代码
//  - 「保存并刷新」：自动校验（XAML 解析 + C# CodeDom 编译，走 ajie.AIPluginRuntime.TryReadPluginFile(validateCode:true)）
//      通过 → 备份原文件到 orc\ai\backup\edits\ → 写回 → NotifyChanged → 刷新列表/工具栏
//      不通过 → 原文件一个字节都不动，错误原文显示在窗口里
//  - 入口：设置窗里「按住 Shift 点『改名』」= 编辑插件代码；普通点「改名」= 只改名字
//  - 入口2：文件名：「新增直接编辑插件」 = 设置窗底部「编辑当前…」? 见 SettingsWindow.OnEditPlugin
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace AjieHost
{
    /// <summary>插件 JSON 字段的读取 / 写回（纯文本级 JSON 手术，不依赖 Newtonsoft）。</summary>
    internal static class PluginJsonEdit
    {
        private static readonly string[] NameKeys = new string[] { "名称", "name", "Name" };
        private static readonly string[] XamlKeys = new string[] { "xaml代码", "XAML代码", "xaml", "Xaml", "xamlCode", "XamlCode" };
        private static readonly string[] CodeKeys = new string[] { "xaml.cs代码", "XAML.CS代码", "codeBehind", "CodeBehind", "xamlCs", "XamlCs", "xaml.cs" };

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

        private static string StrOf(AjieRename.Node n)
        {
            if (n == null || n.Kind != 's') return null;
            return n.Text ?? "";
        }

        private static AjieRename.Node PluginObject(AjieRename.Node root)
        {
            if (root == null || root.Kind != 'o') return null;
            AjieRename.Node jd = AjieRename.FindExact(root, "json_data");
            if (jd != null && jd.Kind == 'o' && AjieRename.LooksDirect(jd)) return jd;
            if (AjieRename.LooksDirect(root)) return root;
            return null;
        }

        /// <summary>从插件 JSON 原文读出 名称 / xaml / 代码（读不到返回 null 字段）。</summary>
        internal static bool ReadFields(string fileText, out string name, out string xaml, out string code, out string error)
        {
            name = null; xaml = null; code = null; error = "";
            try
            {
                AjieRename.Node root = AjieRename.ParseText(fileText);
                AjieRename.Node obj = PluginObject(root);
                if (obj == null) { error = "JSON 里没有找到插件对象（三键本体或 json_data）。"; return false; }
                name = StrOf(FindKey(obj, NameKeys));
                xaml = StrOf(FindKey(obj, XamlKeys));
                code = StrOf(FindKey(obj, CodeKeys));
                return name != null || xaml != null || code != null;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool PatchTriple(string text, AjieRename.Node obj, string name, string xaml, string code, List<AjieRename.Edit> edits)
        {
            AjieRename.Node n1 = FindKey(obj, NameKeys);
            AjieRename.Node n2 = FindKey(obj, XamlKeys);
            AjieRename.Node n3 = FindKey(obj, CodeKeys);
            if (n1 == null || n2 == null || n3 == null) return false;
            edits.Add(new AjieRename.Edit(n1.Start, n1.End, AjieRename.Quote(name)));
            edits.Add(new AjieRename.Edit(n2.Start, n2.End, AjieRename.Quote(xaml)));
            edits.Add(new AjieRename.Edit(n3.Start, n3.End, AjieRename.Quote(code)));
            return true;
        }

        /// <summary>按新的 名称/xaml/代码 生成整份插件 JSON 文本（外层格式、其它键、json_data 包装都保持）。失败返回 null。</summary>
        internal static string BuildNewText(string fileText, string newName, string newXaml, string newCode, out string error)
        {
            error = "";
            try
            {
                AjieRename.Node root = AjieRename.ParseText(fileText);
                if (root == null || root.Kind != 'o') { error = "JSON 根节点不是对象。"; return null; }

                List<AjieRename.Edit> edits = new List<AjieRename.Edit>();
                bool patched = false;

                AjieRename.Node jd = AjieRename.FindExact(root, "json_data");
                if (jd != null && jd.Kind == 'o')
                {
                    if (PatchTriple(fileText, jd, newName, newXaml, newCode, edits)) patched = true;
                }
                if (AjieRename.LooksDirect(root))
                {
                    if (PatchTriple(fileText, root, newName, newXaml, newCode, edits)) patched = true;
                }
                if (!patched) { error = "JSON 里没有找到 名称 / xaml / 代码 三组字段。"; return null; }

                // 包装形态的 content / json_code / text：里面也是一份插件 JSON → 同样改掉再整体写回字符串
                string[] holders = new string[] { "content", "json_code", "text" };
                for (int k = 0; k < holders.Length; k++)
                {
                    AjieRename.Node t = AjieRename.FindExact(root, holders[k]);
                    if (t == null || t.Kind != 's') continue;
                    AjieRename.Node inner = null;
                    try { inner = AjieRename.ParseText(t.Text); } catch { continue; }
                    if (inner == null || inner.Kind != 'o' || !AjieRename.LooksDirect(inner)) continue;
                    List<AjieRename.Edit> ie = new List<AjieRename.Edit>();
                    if (!PatchTriple(t.Text, inner, newName, newXaml, newCode, ie)) continue;
                    string ni = AjieRename.Apply(t.Text, ie);
                    edits.Add(new AjieRename.Edit(t.Start, t.End, AjieRename.Quote(ni)));
                }

                return AjieRename.Apply(fileText, edits);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }
    }

    /// <summary>「阿杰 · 编辑插件」窗口（模态，Owner = 设置窗）。</summary>
    internal sealed class PluginEditorWindow : Window
    {
        private const int TabCode = 0;
        private const int TabXaml = 1;

        // 「新建插件」默认模板（照知识库 §2.1 骨架 + §2.2 Attach/Toggle 接线；C# 5 语法，能过预检 + 编译）
        private const string NewPluginXaml =
            "<Window xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"\r\n" +
            "        xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"\r\n" +
            "        WindowStyle=\"None\" AllowsTransparency=\"True\" Background=\"Transparent\"\r\n" +
            "        ResizeMode=\"NoResize\" SizeToContent=\"WidthAndHeight\" ShowInTaskbar=\"False\">\r\n" +
            "  <Border BorderBrush=\"#6db6ab\" BorderThickness=\"1\" CornerRadius=\"10\" Background=\"#f7faf9\">\r\n" +
            "    <Grid>\r\n" +
            "      <Grid.RowDefinitions>\r\n" +
            "        <RowDefinition Height=\"32\"/>\r\n" +
            "        <RowDefinition Height=\"*\"/>\r\n" +
            "      </Grid.RowDefinitions>\r\n" +
            "      <Grid Grid.Row=\"0\" Background=\"#6db6ab\">\r\n" +
            "        <TextBlock Text=\"新插件\" Foreground=\"White\" VerticalAlignment=\"Center\" Margin=\"10,0\"/>\r\n" +
            "        <StackPanel Orientation=\"Horizontal\" HorizontalAlignment=\"Right\">\r\n" +
            "          <Button x:Name=\"btnToggle\" Width=\"28\" Height=\"28\" Background=\"Transparent\" BorderThickness=\"0\">\r\n" +
            "            <Path x:Name=\"ToggleIcon\" Data=\"M2,6 L14,6\" Stroke=\"White\" StrokeThickness=\"2\"/>\r\n" +
            "          </Button>\r\n" +
            "          <Button x:Name=\"btnClose\" Width=\"28\" Height=\"28\" Background=\"Transparent\"\r\n" +
            "                  BorderThickness=\"0\" Foreground=\"White\" Content=\"✕\"/>\r\n" +
            "        </StackPanel>\r\n" +
            "      </Grid>\r\n" +
            "      <StackPanel x:Name=\"MainContent\" Grid.Row=\"1\" Margin=\"12\" Width=\"240\">\r\n" +
            "        <TextBlock x:Name=\"txtStatus\" Text=\"点下面的按钮试试。\" TextWrapping=\"Wrap\" Margin=\"0,0,0,8\"/>\r\n" +
            "        <Button x:Name=\"btnRun\" Content=\"运行\" Height=\"30\"/>\r\n" +
            "      </StackPanel>\r\n" +
            "    </Grid>\r\n" +
            "  </Border>\r\n" +
            "</Window>";

        private const string NewPluginCode =
            "using System;\r\n" +
            "using System.Windows;\r\n" +
            "using System.Windows.Controls;\r\n" +
            "using System.Windows.Input;\r\n" +
            "using corel = Corel.Interop.VGCore;\r\n" +
            "\r\n" +
            "public class NewPluginTemplate : ajie.IAiPluginBehavior\r\n" +
            "{\r\n" +
            "    private ajie.AiPluginContext _context;\r\n" +
            "\r\n" +
            "    public void Attach(ajie.AiPluginContext context)\r\n" +
            "    {\r\n" +
            "        _context = context;\r\n" +
            "        var btnRun = _context.Find<Button>(\"btnRun\");\r\n" +
            "        if (btnRun != null) btnRun.Click += delegate { Run(); };\r\n" +
            "        var btnClose = _context.Find<Button>(\"btnClose\");\r\n" +
            "        if (btnClose != null) btnClose.Click += delegate { _context.Close(); };\r\n" +
            "        var btnToggle = _context.Find<Button>(\"btnToggle\");\r\n" +
            "        if (btnToggle != null) btnToggle.Click += delegate { Toggle(); };\r\n" +
            "        if (context.Window != null)\r\n" +
            "        {\r\n" +
            "            context.Window.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)\r\n" +
            "            {\r\n" +
            "                if (e.ButtonState == MouseButtonState.Pressed)\r\n" +
            "                {\r\n" +
            "                    try { _context.Window.DragMove(); } catch { }\r\n" +
            "                }\r\n" +
            "            };\r\n" +
            "        }\r\n" +
            "    }\r\n" +
            "\r\n" +
            "    private void Run()\r\n" +
            "    {\r\n" +
            "        var txtStatus = _context.Find<TextBlock>(\"txtStatus\");\r\n" +
            "        // 在这里写你的业务：dynamic app = _context.CorelApp;\r\n" +
            "        if (txtStatus != null) txtStatus.Text = \"运行成功。\";\r\n" +
            "    }\r\n" +
            "\r\n" +
            "    private void Toggle()\r\n" +
            "    {\r\n" +
            "        var main = _context.Find<StackPanel>(\"MainContent\");\r\n" +
            "        var icon = _context.Find<System.Windows.Shapes.Path>(\"ToggleIcon\");\r\n" +
            "        if (main == null) return;\r\n" +
            "        bool vis = main.Visibility == Visibility.Visible;\r\n" +
            "        main.Visibility = vis ? Visibility.Collapsed : Visibility.Visible;\r\n" +
            "        if (icon != null) icon.Data = System.Windows.Media.Geometry.Parse(vis ? \"M2,4 L14,4 M2,9 L14,9\" : \"M2,6 L14,6\");\r\n" +
            "    }\r\n" +
            "}\r\n";

        private readonly UiTheme _th;
        private PluginInfo _p;
        private int _tab = TabCode;

        private TextBox _tbName;
        private TextBox _tbCode;
        private TextBox _tbXaml;
        private TextBlock _txtStatus;
        private TextBlock _txtSub;
        private TextBlock _txtFileLabel;
        private TextBlock _tabCodeText;
        private TextBlock _tabXamlText;
        // 校验报错 -> AI 报告
        private Border _btnCopyErr;
        private TextBlock _btnCopyErrText;
        private string _lastErrReport = "";
        private Border _tabCodeBtn;
        private Border _tabXamlBtn;

        // 基线（打开/上次保存时的值），用来判断「有没有改动」
        private string _baseName = "";
        private string _baseXaml = "";
        private string _baseCode = "";
        private bool _busy;

        /// <summary>本次编辑期间是否成功保存过（供设置窗刷新用）。</summary>
        public bool Saved;
        public string FinalName = "";

        /// <summary>新建保存成功后，把窗口切换为"编辑这个新插件"。</summary>
        private void SetPluginInfo(PluginInfo np)
        {
            _p = np;
        }

        public PluginEditorWindow(UiTheme th, PluginInfo p)
        {
            _th = th;
            _p = p;

            Title = "阿杰 · 编辑插件";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            Width = 900;
            Height = 690;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Topmost = true;   // v1.27：插件窗全部置顶后，插件编辑窗也必须置顶
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            FontFamily = SystemFonts.MessageFontFamily;
            FontSize = 12.5;

            string fileText = "";
            if (p != null) { try { fileText = File.ReadAllText(p.Path, Encoding.UTF8); } catch { fileText = ""; } }

            string n, x = "", c = "", rerr = "";
            if (p == null)
            {
                // 新建插件（v1.23 修复）：_p == null 时以前直接 p.Name → NullReferenceException「未将对象引用设置到对象的实例」
                // 给一份最小可用模板（XAML 骨架 + Attach/Toggle 接线），保存时按三个字段生成新的时间戳 JSON
                n = "新插件";
                x = NewPluginXaml;
                c = NewPluginCode;
            }
            else
            {
                n = p.Name;
                PluginJsonEdit.ReadFields(fileText, out n, out x, out c, out rerr);
                if (n == null) n = p.Name;
                if (x == null) x = "";
                if (c == null) c = "";
            }
            _baseName = n; _baseXaml = x; _baseCode = c;
            FinalName = n;

            Style sb = SettingsWindow.BuildScrollBarStyle(Ui.A(_th.Sub, 110), Ui.A(_th.Sub, 170));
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
            RowDefinition rr0 = new RowDefinition();
            rr0.Height = GridLength.Auto;
            root.RowDefinitions.Add(rr0);
            RowDefinition rr1 = new RowDefinition();
            rr1.Height = new GridLength(1, GridUnitType.Star);
            root.RowDefinitions.Add(rr1);
            card.Child = root;

            root.Children.Add(BuildHeader());

            Grid body = new Grid();
            body.Margin = new Thickness(18, 10, 18, 14);
            Grid.SetRow(body, 1);
            root.Children.Add(body);

            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                          // 0 名称
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                          // 1 tab
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });    // 2 编辑器
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                          // 3 状态
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                          // 4 按钮

            // ── 0) 名称 ──
            Grid nameRow = new Grid();
            ColumnDefinition nc0 = new ColumnDefinition();
            nc0.Width = GridLength.Auto;
            nameRow.ColumnDefinitions.Add(nc0);
            ColumnDefinition nc1 = new ColumnDefinition();
            nc1.Width = GridLength.Auto;
            nameRow.ColumnDefinitions.Add(nc1);
            ColumnDefinition nc2 = new ColumnDefinition();
            nameRow.ColumnDefinitions.Add(nc2);

            TextBlock nl = new TextBlock();
            nl.Text = "名称";
            nl.Foreground = Ui.B(_th.Sub);
            nl.VerticalAlignment = VerticalAlignment.Center;
            nameRow.Children.Add(nl);

            _tbName = new TextBox();
            _tbName.Text = n;
            _tbName.Width = 320;
            _tbName.Height = 28;
            _tbName.FontSize = 12.5;
            _tbName.Padding = new Thickness(7, 3, 7, 3);
            _tbName.Background = Ui.B(_th.RowBg);
            _tbName.Foreground = Ui.B(_th.Text);
            _tbName.BorderBrush = Ui.B(_th.BtnBorder);
            _tbName.BorderThickness = new Thickness(1);
            _tbName.CaretBrush = Ui.B(_th.Accent);
            _tbName.VerticalContentAlignment = VerticalAlignment.Center;
            _tbName.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(_tbName, 1);
            nameRow.Children.Add(_tbName);

            _txtFileLabel = new TextBlock();
            _txtFileLabel.Text = "文件名 " + (p != null ? p.File : "（保存后自动生成）");
            _txtFileLabel.Foreground = Ui.B(_th.Hint);
            _txtFileLabel.FontSize = 11;
            _txtFileLabel.VerticalAlignment = VerticalAlignment.Center;
            _txtFileLabel.HorizontalAlignment = HorizontalAlignment.Right;
            _txtFileLabel.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid.SetColumn(_txtFileLabel, 2);
            nameRow.Children.Add(_txtFileLabel);

            body.Children.Add(Place(nameRow, 0));

            // ── 1) tab 行 ──
            Grid tabRow = new Grid();
            ColumnDefinition tc0 = new ColumnDefinition();
            tabRow.ColumnDefinitions.Add(tc0);
            ColumnDefinition tc1 = new ColumnDefinition();
            tc1.Width = GridLength.Auto;
            tabRow.ColumnDefinitions.Add(tc1);

            StackPanel tabs = new StackPanel();
            tabs.Orientation = Orientation.Horizontal;
            tabs.Margin = new Thickness(0, 10, 0, 0);

            _tabCodeBtn = MakeTab("代码  xaml.cs代码", TabCode, out _tabCodeText);
            _tabXamlBtn = MakeTab("界面  xaml代码", TabXaml, out _tabXamlText);
            _tabXamlBtn.Margin = new Thickness(6, 0, 0, 0);
            tabs.Children.Add(_tabCodeBtn);
            tabs.Children.Add(_tabXamlBtn);

            Border pasteBtn = Ui.Pill("粘贴 JSON", _th.Accent, Ui.A(_th.Accent, 26), Ui.A(_th.Accent, 54), 12, true, PasteJsonFromClipboard);
            pasteBtn.CornerRadius = new CornerRadius(8);
            pasteBtn.Padding = new Thickness(12, 5, 12, 5);
            pasteBtn.BorderBrush = Ui.B(_th.BtnBorder);
            pasteBtn.BorderThickness = new Thickness(1);
            pasteBtn.Margin = new Thickness(18, 0, 0, 0);
            pasteBtn.ToolTip = "从剪贴板粘贴插件 JSON（名称 / xaml代码 / xaml.cs代码）→ 自动解析填进编辑器";
            tabs.Children.Add(pasteBtn);
            tabRow.Children.Add(tabs);

            TextBlock tip = new TextBlock();
            tip.Text = "Ctrl+S 保存并刷新 · Esc 关闭";
            tip.Foreground = Ui.B(_th.Hint);
            tip.FontSize = 11;
            tip.VerticalAlignment = VerticalAlignment.Bottom;
            tip.HorizontalAlignment = HorizontalAlignment.Right;
            tip.Margin = new Thickness(0, 0, 0, 4);
            Grid.SetColumn(tip, 1);
            tabRow.Children.Add(tip);

            body.Children.Add(Place(tabRow, 1));

            // ── 2) 编辑器 ──
            Border edFrame = new Border();
            edFrame.CornerRadius = new CornerRadius(10);
            edFrame.Background = Ui.B(_th.RowBg);
            edFrame.BorderBrush = Ui.B(_th.RowBorder);
            edFrame.BorderThickness = new Thickness(1);
            edFrame.Margin = new Thickness(0, 8, 0, 0);

            Grid edGrid = new Grid();
            _tbCode = MakeEditor(c);
            _tbXaml = MakeEditor(x);
            edGrid.Children.Add(_tbCode);
            edGrid.Children.Add(_tbXaml);
            edFrame.Child = edGrid;
            body.Children.Add(Place(edFrame, 2));

            // ── 3) 状态 ──
            _txtStatus = new TextBlock();
            _txtStatus.TextWrapping = TextWrapping.Wrap;
            _txtStatus.FontSize = 11.5;
            _txtStatus.Foreground = Ui.B(_th.Sub);
            _txtStatus.Margin = new Thickness(0, 8, 0, 0);
            _txtStatus.Text = "改完点「保存并刷新」：会先自动校验（XAML 解析 + C# 编译），通过才写入并刷新插件。";
            body.Children.Add(Place(_txtStatus, 3));

            // ── 4) 按钮 ──
            Grid btnRow = new Grid();
            ColumnDefinition bc0 = new ColumnDefinition();
            btnRow.ColumnDefinitions.Add(bc0);
            ColumnDefinition bc1 = new ColumnDefinition();
            bc1.Width = GridLength.Auto;
            btnRow.ColumnDefinitions.Add(bc1);

            StackPanel left = new StackPanel();
            left.Orientation = Orientation.Horizontal;
            left.Margin = new Thickness(0, 12, 0, 0);

            Border save = Ui.Grad("保存并刷新", _th.BarA, _th.BarB, 12.5, true, DoSave);
            save.Padding = new Thickness(18, 7, 18, 7);
            save.ToolTip = "校验 → 备份 → 写回 → 刷新插件（Ctrl+S）";
            left.Children.Add(save);

            Border chk = Ui.Pill("校验", _th.Accent, Ui.A(_th.Accent, 26), Ui.A(_th.Accent, 54), 12.5, false, DoValidateOnly);
            chk.CornerRadius = new CornerRadius(8);
            chk.Padding = new Thickness(15, 7, 15, 7);
            chk.BorderBrush = Ui.B(_th.BtnBorder);
            chk.BorderThickness = new Thickness(1);
            chk.Margin = new Thickness(8, 0, 0, 0);
            chk.ToolTip = "只校验，不保存";
            left.Children.Add(chk);

            Border reset = Ui.Pill("还原", _th.Text, _th.RowBg, _th.RowHover, 12.5, false, RestoreToBase);
            reset.CornerRadius = new CornerRadius(8);
            reset.Padding = new Thickness(15, 7, 15, 7);
            reset.BorderBrush = Ui.B(_th.BtnBorder);
            reset.BorderThickness = new Thickness(1);
            reset.Margin = new Thickness(8, 0, 0, 0);
            reset.ToolTip = "放弃这次改动，恢复到打开（或上次保存）时的内容";
            left.Children.Add(reset);

            _btnCopyErr = Ui.Pill("复制报错给 AI", _th.Accent, Ui.A(_th.Accent, 30), Ui.A(_th.Accent, 60), 12.5, true, CopyErrReport);
            _btnCopyErr.CornerRadius = new CornerRadius(8);
            _btnCopyErr.Padding = new Thickness(14, 7, 14, 7);
            _btnCopyErr.BorderBrush = Ui.B(_th.Accent);
            _btnCopyErr.BorderThickness = new Thickness(1);
            _btnCopyErr.Margin = new Thickness(8, 0, 0, 0);
            _btnCopyErr.ToolTip = "把校验报错整理成 AI 看得懂的文本（报错原文 + 出错行代码 + 环境），复制到剪贴板";
            _btnCopyErr.Visibility = Visibility.Collapsed;
            _btnCopyErrText = _btnCopyErr.Child as TextBlock;
            left.Children.Add(_btnCopyErr);
            btnRow.Children.Add(left);

            Border close = Ui.Pill("关闭", _th.Text, _th.RowBg, _th.RowHover, 12.5, false, delegate { TryClose(); });
            close.CornerRadius = new CornerRadius(8);
            close.Padding = new Thickness(15, 7, 15, 7);
            close.BorderBrush = Ui.B(_th.BtnBorder);
            close.BorderThickness = new Thickness(1);
            close.Margin = new Thickness(0, 12, 0, 0);
            close.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(close, 1);
            btnRow.Children.Add(close);

            body.Children.Add(Place(btnRow, 4));

            SetTab(TabCode);

            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                {
                    e.Handled = true;
                    DoSave();
                }
                else if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    TryClose();
                }
            };
        }

        private static UIElement Place(UIElement el, int row)
        {
            Grid.SetRow(el, row);
            return el;
        }

        // ───────── 头部 ─────────

        private Border BuildHeader()
        {
            Border bar = new Border();
            bar.Height = 56;
            bar.CornerRadius = new CornerRadius(14, 14, 0, 0);
            LinearGradientBrush lg = new LinearGradientBrush();
            lg.StartPoint = new Point(0, 0);
            lg.EndPoint = new Point(1, 0);
            lg.GradientStops.Add(new GradientStop(_th.BarA, 0));
            lg.GradientStops.Add(new GradientStop(_th.BarB, 1));
            bar.Background = lg;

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
            tt.Text = _p == null ? "新建插件" : "编辑插件";
            tt.Foreground = Brushes.White;
            tt.FontSize = 15.5;
            tt.FontWeight = FontWeights.SemiBold;
            tt.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(tt);

            StackPanel tv = new StackPanel();
            tv.VerticalAlignment = VerticalAlignment.Center;
            tv.Margin = new Thickness(12, 0, 0, 0);
            _txtSub = new TextBlock();
            _txtSub.Text = _p == null ? "保存后自动生成时间戳文件名并写入 orc\\ai\\" : (_p.Name + "  ·  " + _p.File);
            _txtSub.Foreground = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255));
            _txtSub.FontSize = 11;
            _txtSub.TextTrimming = TextTrimming.CharacterEllipsis;
            _txtSub.MaxWidth = 640;
            tv.Children.Add(_txtSub);
            sp.Children.Add(tv);

            Grid.SetColumn(sp, 0);
            hg.Children.Add(sp);

            Border close = new Border();
            close.Name = "BtnCloseArea";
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
            close.MouseEnter += delegate { close.Background = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)); };
            close.MouseLeave += delegate { close.Background = Brushes.Transparent; };
            close.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            close.MouseLeftButtonUp += delegate { TryClose(); };
            Grid.SetColumn(close, 1);
            hg.Children.Add(close);

            bar.Child = hg;

            bar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState != MouseButtonState.Pressed) return;
                DependencyObject src = e.OriginalSource as DependencyObject;
                while (src != null)
                {
                    FrameworkElement fe = src as FrameworkElement;
                    if (fe != null && fe.Name == "BtnCloseArea") return;
                    try { src = VisualTreeHelper.GetParent(src); } catch { break; }
                }
                try { DragMove(); } catch { }
            };

            return bar;
        }

        // ───────── 控件工厂 ─────────

        private Border MakeTab(string text, int idx, out TextBlock label)
        {
            Border b = new Border();
            b.CornerRadius = new CornerRadius(8);
            b.Padding = new Thickness(12, 5, 12, 5);
            b.Cursor = Cursors.Hand;
            b.BorderThickness = new Thickness(1);
            TextBlock t = new TextBlock();
            t.Text = text;
            t.FontSize = 12;
            t.FontWeight = FontWeights.SemiBold;
            t.VerticalAlignment = VerticalAlignment.Center;
            b.Child = t;
            label = t;
            b.MouseLeftButtonUp += delegate { SetTab(idx); };
            return b;
        }

        private TextBox MakeEditor(string text)
        {
            TextBox tb = new TextBox();
            tb.Text = text ?? "";
            tb.AcceptsReturn = true;
            tb.AcceptsTab = true;
            tb.FontFamily = new FontFamily("Consolas");
            tb.FontSize = 12.5;
            tb.TextWrapping = TextWrapping.NoWrap;
            tb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            tb.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            tb.Background = Brushes.Transparent;
            tb.Foreground = Ui.B(_th.Text);
            tb.CaretBrush = Ui.B(_th.Accent);
            tb.SelectionBrush = Ui.B(Ui.A(_th.Accent, 110));
            tb.BorderThickness = new Thickness(0);
            tb.Padding = new Thickness(9, 7, 9, 7);
            tb.Visibility = Visibility.Collapsed;
            return tb;
        }

        private void SetTab(int t)
        {
            _tab = t;
            bool code = t == TabCode;
            _tbCode.Visibility = code ? Visibility.Visible : Visibility.Collapsed;
            _tbXaml.Visibility = code ? Visibility.Collapsed : Visibility.Visible;

            _tabCodeBtn.Background = Ui.B(code ? _th.Accent : Ui.A(_th.Sub, 22));
            _tabCodeBtn.BorderBrush = Ui.B(code ? _th.Accent : _th.BtnBorder);
            _tabCodeText.Foreground = Ui.B(code ? _th.TickFg : _th.Text);

            _tabXamlBtn.Background = Ui.B(!code ? _th.Accent : Ui.A(_th.Sub, 22));
            _tabXamlBtn.BorderBrush = Ui.B(!code ? _th.Accent : _th.BtnBorder);
            _tabXamlText.Foreground = Ui.B(!code ? _th.TickFg : _th.Text);
        }

        // ───────── 状态条 ─────────

        private void SetStatus(string text, bool ok)
        {
            _txtStatus.Text = text ?? "";
            _txtStatus.Foreground = Ui.B(ok ? _th.Accent : _th.Danger);
            _txtStatus.ToolTip = text;
        }

        private static string Short(string s)
        {
            if (string.IsNullOrEmpty(s)) return "（没有错误信息）";
            string[] lines = s.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            StringBuilder sb = new StringBuilder();
            int n = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i].TrimEnd();
                if (ln.Trim().Length == 0) continue;
                if (n >= 7) { sb.Append("\n…（共 " + lines.Length + " 行，完整内容看悬停提示）"); break; }
                if (sb.Length > 0) sb.Append("\n");
                sb.Append(ln);
                n++;
            }
            return sb.ToString();
        }

        // ───────── 核心：校验 / 保存 ─────────

        /// <summary>校验临时文件的前缀：编辑已有插件 = 原文件路径；新建插件 = orc\ai\newplugin（通过后再 Move 成时间戳文件名）。</summary>
        private string TmpBase()
        {
            if (_p != null) return _p.Path;
            string dir = AjieBridge.AiDir;
            if (string.IsNullOrEmpty(dir)) dir = Path.GetTempPath();
            try { Directory.CreateDirectory(dir); } catch { }
            return Path.Combine(dir, "newplugin");
        }

        /// <summary>新建插件的裸本体 JSON（名称 / xaml代码 / xaml.cs代码 三键）。</summary>
        internal static string BuildNewPluginJson(string name, string xaml, string code)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\r\n");
            sb.Append("  \"名称\": " + AjieRename.Quote(name ?? "") + ",\r\n");
            sb.Append("  \"版本\": " + AjieRename.Quote(AjieVersion.Initial) + ",\r\n");
            sb.Append("  \"xaml代码\": " + AjieRename.Quote(xaml ?? "") + ",\r\n");
            sb.Append("  \"xaml.cs代码\": " + AjieRename.Quote(code ?? "") + "\r\n");
            sb.Append("}\r\n");
            return sb.ToString();
        }

        private bool BuildText(out string newText, out string error, bool bumpVersion = false)
        {
            newText = null;
            error = "";
            if (_p == null)
            {
                // 新建插件：没有原文件 → 直接按当前三个字段拼 JSON（含初始版本 1.0.0）
                newText = BuildNewPluginJson(_tbName.Text.Trim(), _tbXaml.Text ?? "", _tbCode.Text ?? "");
                return true;
            }
            string fileText;
            try { fileText = File.ReadAllText(_p.Path, Encoding.UTF8); }
            catch (Exception ex) { error = "读取原文件失败：" + ex.Message; return false; }
            string t = PluginJsonEdit.BuildNewText(fileText, _tbName.Text.Trim(), _tbXaml.Text ?? "", _tbCode.Text ?? "", out error);
            if (t == null) return false;
            // 版本自动维护：源码真有变化且是「保存」动作 → patch +1；只校验 / 内容没变 → 只补不升
            string ckOld = AjieVersion.ContentKey(fileText);
            string ckNew = AjieVersion.ContentKey(t);
            string ver;
            t = AjieVersion.ApplyToText(t, bumpVersion && ckOld.Length > 0 && ckOld != ckNew, out ver);
            newText = t;
            return true;
        }

        /// <summary>只校验，不写盘。JSON/XAML 轻校验在 UI 线程（快），C# 编译在后台线程（不卡 CDR）。</summary>
        private void DoValidateOnly()
        {
            if (_busy) return;
            string name = _tbName.Text.Trim();
            if (name.Length == 0) { SetStatus("插件名称不能为空。", false); return; }
            if (name.Length > 80) { SetStatus("插件名称不能超过 80 个字符（现在 " + name.Length + " 字）。", false); return; }

            string newText, berr;
            if (!BuildText(out newText, out berr)) { SetStatus("生成插件 JSON 失败：" + berr, false); return; }

            string tmp = TmpBase() + ".check-" + Guid.NewGuid().ToString("N") + ".tmp";
            try { File.WriteAllText(tmp, newText, new UTF8Encoding(false)); }
            catch (Exception ex) { SetStatus("写临时文件失败：" + ex.Message, false); return; }

            object def = null; string vname = "", verr = "";
            bool ok = false;
            try { ok = AjieBridge.ValidateLight(tmp, out def, out vname, out verr); }
            catch (Exception ex) { verr = ex.InnerException != null ? ex.InnerException.Message : ex.Message; }
            if (!ok)
            {
                try { File.Delete(tmp); } catch { }
                ShowErrReport("校验（XAML 解析）", verr);
                SetStatus("校验没通过：\n" + Short(verr) + "\n→ 点「复制报错给 AI」把报错整理好复制走", false);
                return;
            }
            if (!string.Equals(vname, name, StringComparison.Ordinal))
            {
                try { File.Delete(tmp); } catch { }
                SetStatus("校验通过但名称对不上（读出「" + vname + "」）。", false);
                return;
            }

            SetStatus("界面解析通过 ✓，正在后台编译 C# 代码…", true);
            _busy = true;
            StartBackgroundCompile(tmp, def, delegate(bool cok, string cerr)
            {
                try { File.Delete(tmp); } catch { }
                _busy = false;
                if (!cok) { ShowErrReport("校验（C# 编译）", cerr); SetStatus("校验没通过：\n" + Short(cerr) + "\n→ 点「复制报错给 AI」把报错整理好复制走", false); }
                else { ClearErrReport(); SetStatus("校验通过 ✓  XAML 解析 OK · C# 编译 OK · 名称「" + name + "」（还没保存，点「保存并刷新」才写入）", true); }
            });
        }

        /// <summary>校验 → 备份 → 写回 → 刷新。校验不过：原文件不动。
        /// JSON/XAML 轻校验在 UI 线程（毫秒级），C# 编译放后台线程 —— 编译 0.3~2s，不能把 CDR 整个界面冻住。</summary>
        private void DoSave()
        {
            if (_busy) return;
            string name = _tbName.Text.Trim();
            string xaml = _tbXaml.Text ?? "";
            string code = _tbCode.Text ?? "";
            if (name.Length == 0) { SetStatus("插件名称不能为空，没有保存。", false); return; }
            if (name.Length > 80) { SetStatus("插件名称不能超过 80 个字符（现在 " + name.Length + " 字），没有保存。", false); return; }
            if (xaml.Trim().Length == 0) { SetStatus("xaml代码 是空的，没有保存。", false); return; }
            if (code.Trim().Length == 0) { SetStatus("xaml.cs代码 是空的，没有保存。", false); return; }

            string newText, berr;
            if (!BuildText(out newText, out berr, true)) { SetStatus("生成插件 JSON 失败：" + berr + "（没有保存）", false); return; }

            string tmp = TmpBase() + ".edit-" + Guid.NewGuid().ToString("N") + ".tmp";
            try { File.WriteAllText(tmp, newText, new UTF8Encoding(false)); }
            catch (Exception ex) { SetStatus("写临时文件失败：" + ex.Message + "（没有保存）", false); return; }

            object def = null; string vname = "", verr = "";
            bool ok = false;
            try { ok = AjieBridge.ValidateLight(tmp, out def, out vname, out verr); }
            catch (Exception ex) { verr = ex.InnerException != null ? ex.InnerException.Message : ex.Message; }
            if (!ok)
            {
                try { File.Delete(tmp); } catch { }
                ShowErrReport("保存前校验（XAML 解析）", verr);
                SetStatus("校验没通过，原文件没有改动：\n" + Short(verr) + "\n→ 点「复制报错给 AI」把报错整理好复制走", false);
                return;
            }
            if (!string.Equals(vname, name, StringComparison.Ordinal))
            {
                try { File.Delete(tmp); } catch { }
                SetStatus("校验通过但读出的名称是「" + vname + "」，对不上，没有保存。", false);
                return;
            }

            SetStatus("界面解析通过 ✓，正在后台编译 C# 代码…", true);
            _busy = true;
            StartBackgroundCompile(tmp, def, delegate(bool cok, string cerr)
            {
                if (!cok)
                {
                    ShowErrReport("保存前校验（C# 编译）", cerr);
                    SetStatus("校验没通过，原文件没有改动：\n" + Short(cerr) + "\n→ 点「复制报错给 AI」把报错整理好复制走", false);
                    _closeAfterSave = false;   // 复位：别让下次保存成功时意外自动关窗
                    try { File.Delete(tmp); } catch { }
                    _busy = false;
                    return;
                }
                FinishSave(tmp, name, xaml);
            });
        }

        /// <summary>后台线程编译插件代码，编完回 UI 线程回调（回调负责删 tmp、复位 _busy）。</summary>
        private void StartBackgroundCompile(string tmp, object def, Action<bool, string> done)
        {
            Task.Factory.StartNew(delegate
            {
                string code = null, cerr = "";
                try { code = def.GetType().GetProperty("CodeBehind").GetValue(def, null) as string; }
                catch (Exception ex) { cerr = "读不出插件代码：" + ex.Message; }
                bool cok = false;
                if (code != null)
                {
                    try { cok = AjieBridge.CompileBehavior(code, out cerr); }
                    catch (Exception ex) { cok = false; cerr = ex.InnerException != null ? ex.InnerException.Message : ex.Message; }
                }
                try { Dispatcher.BeginInvoke(new Action(delegate { done(cok, cerr); })); }
                catch
                {
                    // ② BeginInvoke 失败 → done 不会执行 → 必须兜底复位 _busy，否则窗口永久卡在"编译中"且关不掉
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    _busy = false;              // bool 赋值原子，后台线程直接复位（Dispatcher 可能已挂）
                    _closeAfterSave = false;
                    try
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            SetStatus("后台编译调度失败，插件未改动，请重试或关闭窗口。", false);
                        }));
                    }
                    catch { }
                }
            });
        }

        /// <summary>编译通过后的落盘收尾（UI 线程）：备份 → 写回 → 刷新。</summary>
        private void FinishSave(string tmp, string name, string xaml)
        {
            bool isNew = (_p == null);
            bool okSaved = false;
            try
            {
                if (_p != null)
                {
                    // 备份原文件（orc\ai\backup\edits\<原名>_<时间>.json）
                    try
                    {
                        string orc = AjieBridge.OrcDir;
                        if (!string.IsNullOrEmpty(orc))
                        {
                            string bk = Path.Combine(orc, "ai", "backup", "edits");
                            Directory.CreateDirectory(bk);
                            string bkFile = Path.Combine(bk, Path.GetFileNameWithoutExtension(_p.Path) + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".json");
                            File.Copy(_p.Path, bkFile, true);
                        }
                    }
                    catch { }
                }

                string writtenPath;
                if (_p == null)
                {
                    // 新建：目标 = orc\ai\<时间戳>_<插件名>.json
                    string suffix = AjieBridge.SafeFilePart(name);
                    if (suffix.Length == 0) suffix = "plugin";
                    writtenPath = Path.Combine(AjieBridge.AiDir, DateTime.Now.ToString("yyyyMMdd_HHmmss_ffffff") + "_" + suffix + ".json");
                    if (File.Exists(writtenPath)) File.Delete(writtenPath);
                    File.Move(tmp, writtenPath);
                }
                else
                {
                    try { File.Replace(tmp, _p.Path, null, true); }
                    catch { File.Copy(tmp, _p.Path, true); }
                    writtenPath = _p.Path;
                }

                if (isNew) { try { AjieBridge.AddVisible(Path.GetFileName(writtenPath)); } catch { } }
                _baseName = name; _baseXaml = xaml; _baseCode = _tbCode.Text ?? "";
                Saved = true;
                FinalName = name;
                if (_p == null)
                {
                    // 新建完成：窗口转为"编辑这个新插件"
                    PluginInfo np = new PluginInfo();
                    np.Name = name;
                    np.Path = writtenPath;
                    np.File = Path.GetFileName(writtenPath);
                    np.Version = AjieVersion.Read(writtenPath);
                    SetPluginInfo(np);
                }
                else
                {
                    _p.Name = name;
                }
                _txtSub.Text = name + "  ·  " + _p.File;
                if (_txtFileLabel != null) _txtFileLabel.Text = "文件名 " + _p.File;
                try { AjieBridge.NotifyChanged(); } catch { }
                try { if (HostControl.Instance != null) HostControl.Instance.Rebuild(); } catch { }
                ClearErrReport();
                SetStatus(isNew
                    ? "已校验并保存 ✓  新插件已写入 orc\\ai\\ 并刷新（列表 / 工具栏）。"
                    : "已校验并保存 ✓  插件已刷新（列表 / 工具栏）。原文件备份在 orc\\ai\\backup\\edits\\。", true);
                okSaved = true;
            }
            catch (Exception ex)
            {
                SetStatus("保存失败：" + (ex.InnerException != null ? ex.InnerException.Message : ex.Message), false);
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                _busy = false;
            }
            if (okSaved && _closeAfterSave)   // 「保存并关闭」：收尾成功 → 自动关窗
            {
                _closeAfterSave = false;
                _forceClose = true;
                Close();
            }
        }

        // --------- 从剪贴板粘贴插件 JSON -> 自动解析填入 ---------

        private void PasteJsonFromClipboard()
        {
            string raw = "";
            try
            {
                if (Clipboard.ContainsText()) raw = Clipboard.GetText();
            }
            catch (Exception ex) { SetStatus("读剪贴板失败：" + ex.Message, false); return; }
            if (raw == null || raw.Trim().Length == 0)
            {
                SetStatus("剪贴板是空的 —— 先复制一段插件 JSON（名称 / xaml代码 / xaml.cs代码）。", false);
                return;
            }
            string text = raw.Trim();

            // 剥掉 ```json ... ``` 围栏（AI 的回复常带）
            if (text.StartsWith("```"))
            {
                int nl = text.IndexOf((char)10);
                if (nl > 0) text = text.Substring(nl + 1);
                int fe = text.LastIndexOf("```", StringComparison.Ordinal);
                if (fe >= 0) text = text.Substring(0, fe);
                text = text.Trim();
            }
            // 前后可能还有多余话：找第一个 '{' 到最后一个 '}'
            int a = text.IndexOf('{');
            int b = text.LastIndexOf('}');
            if (a >= 0 && b > a) text = text.Substring(a, b - a + 1);

            string n, x, c, perr;
            bool ok;
            try { ok = PluginJsonEdit.ReadFields(text, out n, out x, out c, out perr); }
            catch (Exception ex) { ok = false; perr = ex.Message; n = x = c = null; }
            if (!ok || (n == null && x == null && c == null))
            {
                SetStatus("剪贴板里不是可识别的插件 JSON：" + (string.IsNullOrEmpty(perr) ? "没找到 名称 / xaml代码 / xaml.cs代码 字段" : perr), false);
                return;
            }

            if (n != null) _tbName.Text = n.Trim();
            _tbXaml.Text = x == null ? "" : x;
            _tbCode.Text = c == null ? "" : c;
            ClearErrReport();

            string miss = "";
            if (n == null || n.Trim().Length == 0) miss = "（没有 名称 字段，请手动填一下名称）";
            else if (x == null) miss = "（没有 xaml代码 字段）";
            else if (c == null) miss = "（没有 xaml.cs代码 字段）";
            SetStatus("已从剪贴板解析并填入：名称「" + (n == null ? "" : n.Trim()) + "」· 界面 " + (x == null ? 0 : x.Length) + " 字 · 代码 " + (c == null ? 0 : c.Length) + " 字 " + miss + "。点「保存并刷新」校验并写入。", miss.Length == 0);
        }

        // --------- 校验报错 -> AI 能看懂的报错报告 + 复制 ---------

        private void ShowErrReport(string stage, string verr)
        {
            _lastErrReport = BuildErrReport(stage, verr);
            if (_btnCopyErr != null) _btnCopyErr.Visibility = Visibility.Visible;
            if (_btnCopyErrText != null) _btnCopyErrText.Text = "复制报错给 AI";
        }

        private void ClearErrReport()
        {
            if (_btnCopyErr != null) _btnCopyErr.Visibility = Visibility.Collapsed;
            _lastErrReport = "";
        }

        private void CopyErrReport()
        {
            if (string.IsNullOrEmpty(_lastErrReport)) return;
            bool ok = false;
            try { Clipboard.SetText(_lastErrReport); ok = true; }
            catch { try { Clipboard.SetDataObject(_lastErrReport, true); ok = true; } catch { } }
            if (_btnCopyErrText != null) _btnCopyErrText.Text = ok ? "已复制 ✓" : "复制失败";
            try
            {
                DispatcherTimer t = new DispatcherTimer();
                t.Interval = TimeSpan.FromMilliseconds(1600);
                t.Tick += delegate
                {
                    t.Stop();
                    if (_btnCopyErrText != null) _btnCopyErrText.Text = "复制报错给 AI";
                };
                t.Start();
            }
            catch { }
        }

        private static void AppendContext(StringBuilder sb, string[] lines, int ln, int radius)
        {
            int from = Math.Max(1, ln - radius);
            int to = Math.Min(lines.Length, ln + radius);
            for (int i = from; i <= to; i++)
            {
                sb.Append("  " + i + ": " + lines[i - 1]);
                if (i == ln) sb.Append("   ← 报错在这一行");
                sb.AppendLine();
            }
        }

        private string BuildErrReport(string stage, string verr)
        {
            string nm = _tbName == null ? "" : (_tbName.Text ?? "").Trim();
            string code = _tbCode == null ? "" : (_tbCode.Text ?? "");
            string xaml = _tbXaml == null ? "" : (_tbXaml.Text ?? "");
            code = code.Replace((char)13 + "" + (char)10, "\n");
            xaml = xaml.Replace((char)13 + "" + (char)10, "\n");
            string[] cl = code.Split((char)10);
            string[] xl = xaml.Split((char)10);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("【阿杰 · 插件校验报错（给 AI）】");
            sb.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("插件：" + nm + "（" + (_p == null ? "（新建，尚未保存）" : _p.File) + "）");
            sb.AppendLine("校验：" + stage);
            sb.AppendLine();
            sb.AppendLine("=== 报错原文 ===");
            sb.AppendLine((verr ?? "").Trim());
            sb.AppendLine();
            sb.AppendLine("=== 出错处代码（摘录，按报错里的行号）===");
            int shown = 0;
            try
            {
                MatchCollection ms = Regex.Matches(verr ?? "", "第\\s*(\\d+)\\s*行");
                foreach (Match m in ms)
                {
                    if (shown >= 6) break;
                    int ln;
                    if (!int.TryParse(m.Groups[1].Value, out ln)) continue;
                    bool inCode = ln >= 1 && ln <= cl.Length;
                    bool inXaml = ln >= 1 && ln <= xl.Length;
                    if (inCode && (ln > xl.Length || !inXaml))
                    {
                        sb.AppendLine("-- xaml.cs代码 第 " + ln + " 行附近：");
                        AppendContext(sb, cl, ln, 2);
                        shown++;
                    }
                    else if (inXaml)
                    {
                        sb.AppendLine("-- xaml代码 第 " + ln + " 行附近：");
                        AppendContext(sb, xl, ln, 2);
                        shown++;
                    }
                    else if (inCode)
                    {
                        sb.AppendLine("-- xaml.cs代码 第 " + ln + " 行附近：");
                        AppendContext(sb, cl, ln, 2);
                        shown++;
                    }
                }
            }
            catch { }
            if (shown == 0) sb.AppendLine("（报错里没有行号 —— 多为 XAML 语法错，看上面「报错原文」）");
            sb.AppendLine();
            sb.AppendLine("=== 当前内容规模 ===");
            sb.AppendLine("xaml代码：" + xaml.Length + " 字 / " + xl.Length + " 行");
            sb.AppendLine("xaml.cs代码：" + code.Length + " 字 / " + cl.Length + " 行");
            sb.AppendLine();
            sb.AppendLine("=== 环境 ===");
            sb.AppendLine("CorelDRAW 2026（v27）· ajie 运行时 1.7（自研）· 「阿杰 · 编辑插件」窗口");
            sb.AppendLine("插件 JSON = 裸本体三键：名称 / xaml代码 / xaml.cs代码；类实现 ajie.IAiPluginBehavior，C# 5 语法（CodeDom 编译）");
            sb.AppendLine();
            sb.AppendLine("=== 请 AI 做的事 ===");
            sb.AppendLine("按上面的报错把这个插件修好；只返回修改后的完整 JSON（三个键，不要解释、不要 markdown 围栏）：");
            sb.AppendLine("{\"名称\":\"…\",\"xaml代码\":\"<Window …>\",\"xaml.cs代码\":\"using System; … class Xxx : ajie.IAiPluginBehavior { … }\"}");
            return sb.ToString();
        }

        private void RestoreToBase()
        {
            _tbName.Text = _baseName;
            _tbXaml.Text = _baseXaml;
            _tbCode.Text = _baseCode;
            SetStatus("已还原到上次保存的内容。", true);
        }

        private bool IsDirty()
        {
            return _tbName.Text.Trim() != _baseName || (_tbXaml.Text ?? "") != _baseXaml || (_tbCode.Text ?? "") != _baseCode;
        }

        private bool _forceClose;
        private bool _closeAfterSave;   // 「保存并关闭」：后台编译成功收尾后自动关窗

        /// <summary>关窗入口（✕ / Esc / Alt+F4 兜底都走这里）：有改动 → 弹自己的「保存并关闭 / 不保存 / 继续编辑」对话框。</summary>
        private void TryClose()
        {
            if (_busy) return;
            if (!IsDirty()) { _forceClose = true; Close(); return; }

            CloseAskDialog d = new CloseAskDialog(_th, _tbName.Text.Trim());
            d.Owner = this;
            bool? r;
            try { r = d.ShowDialog(); } catch { r = null; }
            if (r != true) return;                       // 「继续编辑」→ 什么都不做
            if (d.Choice == 1)                           // 保存并关闭
            {
                DoSave();
                if (_busy) { _closeAfterSave = true; return; }   // 后台编译中：编完 FinishSave 成功会自动关；失败留在窗口（红字说明）
                if (IsDirty()) return;                   // 同步段就失败 → 留在窗口里，状态条已用红字写明原因
                _forceClose = true;
                Close();
            }
            else if (d.Choice == 2)                     // 不保存，直接关
            {
                _forceClose = true;
                Close();
            }
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (_busy && !_forceClose)
            {
                e.Cancel = true;   // 正在后台编译/保存 —— 等收完尾再关，避免写盘中途窗口消失
                try { SetStatus("正在后台校验/保存，收尾后再关。", false); } catch { }
                return;
            }
            if (!_forceClose && IsDirty() && !_busy)
            {
                e.Cancel = true;                         // 先拦住，回到消息循环后走自己的对话框（不用系统 MessageBox）
                try { Dispatcher.BeginInvoke(new Action(delegate { TryClose(); })); } catch { }
                return;
            }
            base.OnClosing(e);
        }
    }

    /// <summary>「还有修改没保存」小对话框：保存并关闭 / 不保存直接关 / 继续编辑。</summary>
    internal sealed class CloseAskDialog : Window
    {
        /// <summary>1 = 保存并关闭 · 2 = 不保存直接关 · 0 = 继续编辑（取消）。</summary>
        public int Choice;

        public CloseAskDialog(UiTheme th, string pluginName)
        {
            Title = "还有修改没保存";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            Width = 430;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Topmost = true;   // v1.27：插件窗全部置顶后，插件编辑窗也必须置顶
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
            title.Text = "还有修改没保存";
            title.FontSize = 15;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = Ui.B(th.Text);
            root.Children.Add(title);

            string nl = "" + (char)10;
            TextBlock msg = new TextBlock();
            msg.Text = "插件「" + pluginName + "」的代码有改动，还没保存。" + nl + nl
                + "· 想留下改动：点「保存并关闭」（会先自动校验，通过才写入）" + nl
                + "· 不想保存：点「不保存，直接关」";
            msg.FontSize = 12.5;
            msg.Foreground = Ui.B(th.Sub);
            msg.TextWrapping = TextWrapping.Wrap;
            msg.Margin = new Thickness(0, 10, 0, 0);
            root.Children.Add(msg);

            StackPanel btns = new StackPanel();
            btns.Orientation = Orientation.Horizontal;
            btns.HorizontalAlignment = HorizontalAlignment.Right;
            btns.Margin = new Thickness(0, 16, 0, 0);

            Border keep = Ui.Pill("继续编辑", th.Text, th.RowBg, th.RowHover, 12.5, false, delegate { Choice = 0; DialogResult = false; });
            keep.CornerRadius = new CornerRadius(8);
            keep.Padding = new Thickness(14, 6, 14, 6);
            keep.BorderBrush = Ui.B(th.BtnBorder);
            keep.BorderThickness = new Thickness(1);
            btns.Children.Add(keep);

            Border noSave = Ui.Pill("不保存，直接关", Colors.White, Ui.A(th.Danger, 235), th.Danger, 12.5, true, delegate { Choice = 2; DialogResult = true; });
            noSave.CornerRadius = new CornerRadius(8);
            noSave.Padding = new Thickness(14, 6, 14, 6);
            noSave.Margin = new Thickness(8, 0, 0, 0);
            btns.Children.Add(noSave);

            Border saveGo = Ui.Pill("保存并关闭", th.TickFg, Ui.A(th.Accent, 235), th.Accent, 12.5, true, delegate { Choice = 1; DialogResult = true; });
            saveGo.CornerRadius = new CornerRadius(8);
            saveGo.Padding = new Thickness(14, 6, 14, 6);
            saveGo.Margin = new Thickness(8, 0, 0, 0);
            btns.Children.Add(saveGo);

            root.Children.Add(btns);

            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { Choice = 0; DialogResult = false; }
            };
        }
    }
}
