using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Newtonsoft.Json.Linq;

public class CdrMarketDownloaderPlugin : ajie.IAiPluginBehavior
{
    private const string OFFICIAL_BASE = "https://cdrai.top/market";
    private const string MIRROR_BASE = "https://lemon-coast-006874200.3.azurestaticapps.net/market";
    private const string OFFICIAL_SITE = "https://cdrai.top";
    private const string THEME_GOLD = "#D6B46A";
    private const string THEME_BG = "#14181D";
    private const string THEME_BG_ELEV = "#1A1F25";
    private const string THEME_BORDER = "#2A3038";

    private ajie.AiPluginContext _context;
    private string _aiDir = "";
    private string _orcDir = "";
    private string _selfFile = "";
    private readonly List<Item> _items = new List<Item>();
    private string _filter = "all";
    private string _category = "全部";
    private Item _selected;
    private string _activeBase = OFFICIAL_BASE;
    private bool _loading;
    private bool _busy;
    private bool _folded;

    private sealed class Item
    {
        public string Id = "";
        public string FileName = "";
        public string Name = "";
        public string CleanName = "";
        public string Icon = "🧩";
        public string Version = "1.0.0";
        public string Category = "效率工具";
        public string Author = "阿杰开源社区";
        public string Tags = "";
        public string Desc = "";
        public long Size;
        public string Sha256 = "";
        public string FilePath = "";
        public string MdPath = "";
        public string MdText = "";
        public string UpdatedAt = "";
        public string BaseUrl = "";
        public string LocalFile = "";
        public string LocalVersion = "";
        public string LocalMdPath = "";
        public bool IsSelf;
        public int State; // 0未安装 1已最新 2可更新 3本地更高 4已安装
    }

    private sealed class LocalInfo
    {
        public string FileName = "";
        public string Name = "";
        public string Version = "";
        public string MdPath = "";
    }

    public CdrMarketDownloaderPlugin() { }

    public void Attach(ajie.AiPluginContext context)
    {
        _context = context;
        try
        {
            ServicePointManager.Expect100Continue = false;
            ServicePointManager.DefaultConnectionLimit = 8;
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls | (SecurityProtocolType)768 | (SecurityProtocolType)3072;
        }
        catch { }

        try { _aiDir = Path.GetDirectoryName(context.SourceFile); } catch { }
        if (string.IsNullOrEmpty(_aiDir)) _aiDir = FindDefaultAiDir();
        try { _orcDir = Directory.GetParent(_aiDir.TrimEnd('\\')).FullName; } catch { _orcDir = _aiDir; }
        try { _selfFile = Path.GetFileName(context.SourceFile); } catch { _selfFile = ""; }

        SetText("txtAiDir", _aiDir);
        LoadSourceConfigToUi();

        BindClick("btnClose", delegate { try { context.Close(); } catch { } });
        BindClick("btnFold", delegate { ToggleFold(); });
        BindClick("btnOpenSite", delegate { OpenUrl(OFFICIAL_SITE); });
        BindClick("btnSettings", delegate { ToggleSettings(true); });
        BindClick("btnCloseSettings", delegate { ToggleSettings(false); });
        BindClick("btnTestSource", delegate { TestCustomSource(); });
        BindClick("btnSaveSource", delegate
        {
            SaveSourceConfigFromUi();
            ToggleSettings(false);
            RefreshList(false);
        });

        BindClick("btnFAll", delegate { SetFilter("all"); });
        BindClick("btnFNew", delegate { SetFilter("new"); });
        BindClick("btnFInst", delegate { SetFilter("installed"); });
        BindClick("btnFUpd", delegate { SetFilter("update"); });
        BindClick("btnRefresh", delegate { RefreshList(false); });
        BindClick("btnCheckUpdate", delegate { RefreshList(true); });
        BindClick("btnDInstall", delegate { if (_selected != null) StartInstall(_selected); });
        BindClick("btnDUninstall", delegate { ConfirmUninstall(_selected); });
        BindClick("btnDSaveMd", delegate { SaveLocalMdAndOpen(_selected); });
        BindClick("btnDOpenDir", delegate { OpenFolder(_aiDir); });

        TextBox search = Find<TextBox>("txtSearch");
        if (search != null) search.TextChanged += delegate { UpdateSearchHint(); ApplyFilter(); };
        UpdateSearchHint();
        Border header = Find<Border>("HeaderBar");
        if (header != null) header.MouseLeftButtonDown += delegate
        {
            try { if (context.Window != null) context.Window.DragMove(); } catch { }
        };
        ScrollViewer sv = Find<ScrollViewer>("svCards");
        if (sv != null) sv.SizeChanged += delegate { LayoutCardsWidth(); };
        if (context.Window != null)
        {
            context.Window.SizeChanged += delegate { LayoutCardsWidth(); };
            context.Window.Loaded += delegate { LayoutCardsWidth(); };
        }

        RenderMdIntoBox("正在加载云端市场，请稍候…\n\n> 数据源：cdrai.top 官网（主源），Azure 备用域名自动切换。");
        RefreshList(false);
    }

    /* ==================== 控件与线程安全工具 ==================== */

    private T Find<T>(string name) where T : class
    {
        try { return _context == null ? null : _context.Find<T>(name); }
        catch { return null; }
    }

    private void PostUi(Action act)
    {
        try
        {
            if (_context != null && _context.Window != null)
                _context.Window.Dispatcher.BeginInvoke(act);
        }
        catch { }
    }

    private static Brush Solid(string hex)
    {
        try { return (Brush)new BrushConverter().ConvertFromString(hex); }
        catch { return Brushes.White; }
    }

    private void BindClick(string name, Action act)
    {
        Button b = Find<Button>(name);
        if (b != null) b.Click += delegate
        {
            try { act(); }
            catch (Exception ex) { Status("操作出错：" + ex.Message); }
        };
    }

    private void SetText(string name, string text)
    {
        FrameworkElement el = Find<FrameworkElement>(name);
        TextBlock tb = el as TextBlock;
        if (tb != null) { tb.Text = text ?? ""; return; }
        TextBox box = el as TextBox;
        if (box != null) box.Text = text ?? "";
    }

    private string GetInput(string name)
    {
        TextBox box = Find<TextBox>(name);
        return box != null ? (box.Text ?? "").Trim() : "";
    }

    private void Status(string msg)
    {
        SetText("txtStatus", msg);
    }

    private static string FindDefaultAiDir()
    {
        try
        {
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string[] vers = new string[] { "27", "26", "25", "24" };
            foreach (string v in vers)
            {
                string p = Path.Combine(pf, "Corel", "CorelDRAW Graphics Suite", v, "Programs64", "Addons", "ajie", "orc", "ai");
                if (Directory.Exists(p)) return p;
            }
        }
        catch { }
        return AppDomain.CurrentDomain.BaseDirectory;
    }

    private void ToggleFold()
    {
        _folded = !_folded;
        FrameworkElement body = Find<FrameworkElement>("BodyGrid");
        if (body != null) body.Visibility = _folded ? Visibility.Collapsed : Visibility.Visible;
        Grid main = null;
        if (body != null)
        {
            DependencyObject p = body;
            while (p != null)
            {
                p = System.Windows.Media.VisualTreeHelper.GetParent(p);
                Grid g = p as Grid;
                if (g != null && g.RowDefinitions.Count >= 5) { main = g; break; }
            }
        }
        if (main != null)
        {
            try
            {
                foreach (object o in main.Children)
                {
                    FrameworkElement fe = o as FrameworkElement;
                    if (fe != null && Grid.GetRow(fe) == 2) fe.Visibility = _folded ? Visibility.Collapsed : Visibility.Visible;
                }
            }
            catch { }
            main.RowDefinitions[3].Height = _folded ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        }
        if (_context != null && _context.Window != null)
            _context.Window.Height = _folded ? 230 : 760;
    }

    private void ToggleSettings(bool show)
    {
        Border b = Find<Border>("bdSettings");
        if (b != null) b.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    /* ==================== 数据源配置 ==================== */

    private string ConfigFilePath()
    {
        string dir = string.IsNullOrEmpty(_orcDir) ? _aiDir : _orcDir;
        return Path.Combine(dir, "cdrai-market-config.txt");
    }

    private void LoadSourceConfigToUi()
    {
        string custom = "";
        bool fallback = true;
        try
        {
            string p = ConfigFilePath();
            if (File.Exists(p))
            {
                JObject jo = JObject.Parse(File.ReadAllText(p, Encoding.UTF8));
                custom = JStr(jo, "customUrl");
                JToken f = jo["fallback"];
                if (f != null) fallback = f.ToString().ToLower() != "false";
            }
        }
        catch { }
        SetText("txtCustomUrl", custom);
        CheckBox cb = Find<CheckBox>("chkFallback");
        if (cb != null) cb.IsChecked = fallback;
        SetText("txtOfficialUrl", OFFICIAL_BASE);
        SetText("txtMirrorUrl", MIRROR_BASE);
    }

    private void SaveSourceConfigFromUi()
    {
        try
        {
            string dir = Path.GetDirectoryName(ConfigFilePath());
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            JObject jo = new JObject();
            jo["customUrl"] = GetInput("txtCustomUrl");
            CheckBox cb = Find<CheckBox>("chkFallback");
            jo["fallback"] = (cb == null || cb.IsChecked == true);
            File.WriteAllText(ConfigFilePath(), JsonText(jo, false), new UTF8Encoding(false));
        }
        catch { }
    }

    // 必须在 UI 线程读取输入，返回候选市场根地址列表（不含尾部斜杠）
    private List<string> GetCandidateBases()
    {
        string custom = GetInput("txtCustomUrl");
        CheckBox cb = Find<CheckBox>("chkFallback");
        bool fallback = cb == null || cb.IsChecked == true;
        List<string> list = new List<string>();
        if (!string.IsNullOrEmpty(custom)) list.Add(NormBase(custom));
        if (custom.Length == 0) list.Add(OFFICIAL_BASE);
        else if (fallback) list.Add(OFFICIAL_BASE);
        if (fallback || custom.Length == 0) list.Add(MIRROR_BASE);
        // 去重保持顺序（纯 .NET Framework 循环，不依赖 Linq）
        List<string> uniq = new List<string>();
        foreach (string s in list)
        {
            if (s.Length == 0) continue;
            bool dup = false;
            foreach (string u in uniq) if (string.Equals(u, s, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
            if (!dup) uniq.Add(s);
        }
        return uniq;
    }

    private static string NormBase(string s)
    {
        string u = (s ?? "").Trim().TrimEnd('/');
        if (u.EndsWith("/index.json", StringComparison.OrdinalIgnoreCase))
            u = u.Substring(0, u.Length - "/index.json".Length);
        return u;
    }

    private void TestCustomSource()
    {
        SetText("txtTestResult", "正在测试连接...");
        List<string> bases = GetCandidateBases();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string used, err;
            string report;
            List<Item> list = FetchMarketFromBases(bases, out used, out err);
            if (list != null)
                report = "✓ 连接成功！可用源：" + used + "（共 " + list.Count + " 个插件）";
            else
                report = "✗ 全部源均连接失败：" + err;
            PostUi(delegate { SetText("txtTestResult", report); });
        });
    }

    private static string ResolveUrl(string baseUrl, string rel)
    {
        if (string.IsNullOrEmpty(rel)) return "";
        rel = rel.Trim().Replace('\\', '/');
        if (rel.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || rel.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return rel;
        try
        {
            Uri baseUri = new Uri(NormBase(baseUrl) + "/");
            return new Uri(baseUri, rel).AbsoluteUri;
        }
        catch { return NormBase(baseUrl) + "/" + rel.TrimStart('/'); }
    }

    /* ==================== HTTP 下载（后台线程调用） ==================== */

    private static byte[] HttpGetBytes(string url, int timeoutMs, out string error)
    {
        error = "";
        try
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = true;
            req.UserAgent = "CdraiMarketClient/1.0 (+https://cdrai.top)";
            try { req.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore); } catch { }
            using (WebResponse resp = req.GetResponse())
            {
                HttpWebResponse hr = resp as HttpWebResponse;
                if (hr != null && (int)hr.StatusCode >= 400) { error = "HTTP " + (int)hr.StatusCode; return null; }
                using (Stream s = resp.GetResponseStream())
                using (MemoryStream ms = new MemoryStream())
                {
                    byte[] buf = new byte[16384];
                    int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        ms.Write(buf, 0, n);
                        if (ms.Length > 25 * 1024 * 1024) { error = "下载内容过大"; return null; }
                    }
                    return ms.ToArray();
                }
            }
        }
        catch (WebException ex)
        {
            try
            {
                if (ex.Response != null)
                {
                    using (Stream rs = ex.Response.GetResponseStream())
                    using (StreamReader sr = new StreamReader(rs, Encoding.UTF8))
                    {
                        string b = sr.ReadToEnd();
                        if (b.Length > 120) b = b.Substring(0, 120);
                        error = "网络错误 " + ex.Message + " " + b.Replace("\n", " ");
                        return null;
                    }
                }
            }
            catch { }
            error = ex.Message;
            return null;
        }
        catch (Exception ex) { error = ex.Message; return null; }
    }

    /* ==================== 清单读取与解析 ==================== */

    private static List<Item> FetchMarketFromBases(List<string> bases, out string usedBase, out string err)
    {
        usedBase = "";
        err = "";
        StringBuilder sbErr = new StringBuilder();
        string bust = DateTime.Now.ToString("yyyyMMddHHmmss");
        foreach (string b in bases)
        {
            string idxUrl = b + "/index.json?t=" + bust;
            string e1;
            byte[] bytes = HttpGetBytes(idxUrl, 10000, out e1);
            if (bytes == null || bytes.Length == 0)
            {
                sbErr.Append(b).Append(" 下载失败(").Append(e1).Append(")；");
                continue;
            }
            string perr;
            List<Item> list = ParseManifest(bytes, b, out perr);
            if (list != null)
            {
                usedBase = b;
                return list;
            }
            sbErr.Append(b).Append(" 内容无效(").Append(perr).Append(")；");
        }
        err = sbErr.Length > 160 ? sbErr.ToString(0, 160) + "…" : sbErr.ToString();
        return null;
    }

    private static List<Item> ParseManifest(byte[] bytes, string baseUrl, out string err)
    {
        err = "";
        try
        {
            string txt = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
            JObject jo = JObject.Parse(txt);
            JArray arr = jo["plugins"] as JArray;
            if (arr == null) { err = "缺少 plugins 数组（可能被重定向到了 HTML 页面）"; return null; }
            List<Item> list = new List<Item>();
            foreach (JToken t in arr)
            {
                JObject o = t as JObject;
                if (o == null) continue;
                string fp = JStr(o, "file");
                if (fp.Length == 0) fp = JStr(o, "url");
                if (fp.Length == 0) fp = JStr(o, "key");
                if (fp.Length == 0) continue;

                Item it = new Item();
                it.Id = JStr(o, "id");
                it.BaseUrl = baseUrl;
                it.FilePath = fp;
                it.FileName = JStr(o, "fileName");
                if (it.FileName.Length == 0)
                {
                    string raw = fp;
                    int q = raw.IndexOf('?');
                    if (q > 0) raw = raw.Substring(0, q);
                    int sl = raw.LastIndexOf('/');
                    it.FileName = sl >= 0 ? raw.Substring(sl + 1) : raw;
                    try { it.FileName = Uri.UnescapeDataString(it.FileName); } catch { }
                }
                it.FileName = SafeFilePart(it.FileName);
                if (!it.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) it.FileName += ".json";

                it.Name = JStr(o, "name");
                if (it.Name.Length == 0) it.Name = Path.GetFileNameWithoutExtension(it.FileName);
                it.CleanName = JStr(o, "cleanName");
                if (it.CleanName.Length == 0) it.CleanName = StripIcon(it.Name);
                it.Icon = JStr(o, "icon");
                if (it.Icon.Length == 0)
                {
                    string ico, rest;
                    SplitIconName(it.Name, out ico, out rest);
                    it.Icon = ico.Length > 0 ? ico : "🧩";
                }
                it.Version = JStr(o, "version");
                if (it.Version.Length == 0) it.Version = "1.0.0";
                it.Category = JStr(o, "category");
                if (it.Category.Length == 0) it.Category = "效率工具";
                it.Author = JStr(o, "author");
                if (it.Author.Length == 0) it.Author = "阿杰开源社区";
                it.Tags = JTags(o["tags"]);
                it.Desc = JStr(o, "desc");
                if (it.Desc.Length == 0) it.Desc = JStr(o, "description");
                JToken sz = o["size"];
                long lsz;
                it.Size = sz != null && long.TryParse(sz.ToString(), out lsz) ? lsz : 0;
                it.Sha256 = JStr(o, "sha256");
                it.MdPath = JStr(o, "md");
                if (it.MdPath.Length == 0) it.MdPath = JStr(o, "docUrl");
                it.MdText = JStr(o, "mdText");
                it.UpdatedAt = JStr(o, "updatedAt");
                if (it.UpdatedAt.Length == 0) it.UpdatedAt = JStr(jo, "updatedAt");
                list.Add(it);
            }
            return list;
        }
        catch (Exception ex) { err = ex.Message; return null; }
    }

    private static string JStr(JObject o, string key)
    {
        JToken t = o[key];
        return t == null ? "" : t.ToString().Trim();
    }

    private static string JTags(JToken t)
    {
        if (t == null) return "";
        JArray a = t as JArray;
        if (a == null) return t.ToString();
        List<string> parts = new List<string>();
        foreach (JToken c in a) { string s = c.ToString().Trim(); if (s.Length > 0) parts.Add(s); }
        return string.Join("、", parts.ToArray());
    }

    private static void SplitIconName(string name, out string icon, out string rest)
    {
        icon = ""; rest = (name ?? "").Trim();
        if (rest.Length == 0) return;
        int sp = rest.IndexOf(' ');
        string first = sp > 0 ? rest.Substring(0, sp) : rest.Substring(0, Math.Min(2, rest.Length));
        if (sp > 0 && sp <= 3 && Regex.IsMatch(first, @"[^\w\u4e00-\u9fa5]"))
        {
            icon = first;
            rest = rest.Substring(sp + 1).Trim();
        }
    }

    private static string StripIcon(string name)
    {
        string ico, rest;
        SplitIconName(name, out ico, out rest);
        return rest.Length > 0 ? rest : (name ?? "").Trim();
    }

    /* ==================== 列表刷新与本地比对（后台 IO） ==================== */

    private void RefreshList(bool checkUpdate)
    {
        if (_loading) return;
        _loading = true;
        List<string> bases = GetCandidateBases(); // UI 线程读取
        Status(checkUpdate ? "正在拉取最新清单并比对本地版本…" : "正在从官网读取插件市场清单…");
        SetText("txtEmpty", "正在连接 cdrai.top 市场服务器…");
        FrameworkElement emptyEl = Find<FrameworkElement>("txtEmpty");
        if (emptyEl != null) emptyEl.Visibility = Visibility.Visible;
        WrapPanel wp = Find<WrapPanel>("wpCards");
        if (wp != null) wp.Children.Clear();

        ThreadPool.QueueUserWorkItem(delegate
        {
            string usedBase, err;
            List<Item> found = FetchMarketFromBases(bases, out usedBase, out err);
            if (found != null) AnalyzeAllLocal(found);
            PostUi(delegate
            {
                _loading = false;
                if (found == null)
                {
                    SetText("txtEmpty", "读取云端清单失败：\n" + err + "\n\n可点击右上角「数据源设置」测试网络或自定义源地址。");
                    Status("拉取失败：" + err);
                    return;
                }
                _activeBase = usedBase;
                _items.Clear();
                _items.AddRange(found);
                string hostUsed = new Uri(usedBase).Host;
                string srcLabel = usedBase.IndexOf("azurestaticapps", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "Azure 镜像加速（与 cdrai.top 同步）"
                    : (hostUsed.Equals("cdrai.top", StringComparison.OrdinalIgnoreCase) || hostUsed.Equals("www.cdrai.top", StringComparison.OrdinalIgnoreCase)
                        ? "官网主源 cdrai.top" : ("自定义源 " + hostUsed));
                SetText("txtSourceBadge", "数据源：" + srcLabel);
                PopulateCats();
                ApplyFilter();
                int upd = CountState(2), inst = CountStateNonZero();
                Status("市场共 " + _items.Count + " 个插件 · 本地已装 " + inst + " 个 · 可更新 " + upd + " 个（数据源：" + usedBase + "）");
                if (checkUpdate)
                {
                    if (upd > 0) Status("检查完成：有 " + upd + " 个插件可更新！可点下方金色按钮「一键更新」或卡片上的更新按钮。");
                    else Status("检查完成：本地已安装插件均为最新版本 ✓");
                }
            });
        });
    }

    private void AnalyzeAllLocal(List<Item> list)
    {
        Dictionary<string, LocalInfo> byFile = new Dictionary<string, LocalInfo>(StringComparer.OrdinalIgnoreCase);
        List<LocalInfo> all = new List<LocalInfo>();
        try
        {
            if (Directory.Exists(_aiDir))
            {
                string[] files = Directory.GetFiles(_aiDir, "*.json", SearchOption.TopDirectoryOnly);
                foreach (string fp in files)
                {
                    string fn = Path.GetFileName(fp);
                    if (fn.StartsWith("_")) continue;
                    try
                    {
                        string txt = File.ReadAllText(fp, Encoding.UTF8);
                        if (txt.IndexOf("xaml代码") < 0 && txt.IndexOf("codeBehind") < 0 && txt.IndexOf("\"xaml\"") < 0) continue;
                        JObject jo = JObject.Parse(txt);
                        if (!IsPluginJson(jo)) continue;
                        LocalInfo li = new LocalInfo();
                        li.FileName = fn;
                        li.Name = PluginName(jo);
                        li.Version = PluginVersion(jo);
                        string bn = Path.GetFileNameWithoutExtension(fn);
                        string m1 = Path.Combine(_aiDir, "docs", bn + ".md");
                        string m2 = Path.Combine(_aiDir, bn + ".md");
                        if (File.Exists(m1)) li.MdPath = m1; else if (File.Exists(m2)) li.MdPath = m2;
                        byFile[fn] = li;
                        all.Add(li);
                    }
                    catch { }
                }
            }
        }
        catch { }

        foreach (Item it in list)
        {
            LocalInfo match = null;
            // 1) 文件名精确匹配
            if (it.FileName.Length > 0 && byFile.ContainsKey(it.FileName)) match = byFile[it.FileName];
            // 2) 插件名称 / 去图标名匹配
            if (match == null)
            {
                string cn = StripIcon(it.Name);
                foreach (LocalInfo li in all)
                {
                    if (string.Equals(li.Name, it.Name, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(StripIcon(li.Name), cn, StringComparison.OrdinalIgnoreCase))
                    { match = li; break; }
                }
            }
            // 3) 市场自身特殊匹配：兼容本机旧版「七牛插件下载器」原位升级
            if (match == null && it.Id == "cdrai-market")
            {
                foreach (LocalInfo li in all)
                {
                    if (li.FileName.IndexOf("插件下载器") >= 0 ||
                        li.FileName.IndexOf("云端插件市场") >= 0 ||
                        li.FileName.IndexOf("market", StringComparison.OrdinalIgnoreCase) >= 0)
                    { match = li; break; }
                }
            }
            it.LocalFile = match != null ? match.FileName : "";
            it.LocalVersion = match != null ? match.Version : "";
            it.LocalMdPath = match != null ? match.MdPath : "";
            it.IsSelf = it.LocalFile.Length > 0 && _selfFile.Length > 0 &&
                        string.Equals(it.LocalFile, _selfFile, StringComparison.OrdinalIgnoreCase);
            if (it.LocalFile.Length == 0) it.State = 0;
            else if (it.Version.Length > 0 && it.LocalVersion.Length > 0)
            {
                int cmp = CompareVersion(it.Version, it.LocalVersion);
                it.State = cmp > 0 ? 2 : (cmp == 0 ? 1 : 3);
            }
            else it.State = 4;
        }
    }

    private int CountState(int s)
    {
        int n = 0;
        foreach (Item it in _items) if (it.State == s) n++;
        return n;
    }

    private int CountStateNonZero()
    {
        int n = 0;
        foreach (Item it in _items) if (it.State != 0) n++;
        return n;
    }

    /* ==================== 界面列表与筛选 ==================== */

    private void PopulateCats()
    {
        StackPanel sp = Find<StackPanel>("spCats");
        if (sp == null) return;
        sp.Children.Clear();
        List<string> cats = new List<string>();
        cats.Add("全部");
        foreach (Item it in _items)
            if (it.Category.Length > 0 && !cats.Contains(it.Category)) cats.Add(it.Category);
        if (!cats.Contains(_category)) _category = "全部";
        foreach (string c in cats)
        {
            string cur = c;
            int cnt = 0;
            foreach (Item it in _items) if (c == "全部" || it.Category == c) cnt++;
            Button b = MakeFilterBtn(cur + " " + cnt, cur == _category, delegate { _category = cur; PopulateCats(); ApplyFilter(); });
            b.Height = 26;
            b.Padding = new Thickness(10, 0, 10, 0);
            b.FontSize = 11.5;
            b.Margin = new Thickness(0, 0, 6, 0);
            sp.Children.Add(b);
        }
    }

    private void SetFilter(string f)
    {
        _filter = f;
        StyleFilterButtons();
        ApplyFilter();
    }

    private void StyleFilterButtons()
    {
        SetBtnStyle("btnFAll", _filter == "all");
        SetBtnStyle("btnFNew", _filter == "new");
        SetBtnStyle("btnFInst", _filter == "installed");
        SetBtnStyle("btnFUpd", _filter == "update");
    }

    private void SetBtnStyle(string name, bool active)
    {
        Button b = Find<Button>(name);
        if (b == null) return;
        try { b.Style = FindStyle(active ? "GoldBtn" : "GhostBtn"); } catch { }
    }

    private Style FindStyle(string key)
    {
        try
        {
            Window w = _context != null ? _context.Window : null;
            if (w != null)
            {
                FrameworkElement root = w.Content as FrameworkElement;
                object r = root != null ? root.FindResource(key) : w.FindResource(key);
                if (r is Style) return (Style)r;
            }
        }
        catch { }
        return null;
    }

    private Button MakeFilterBtn(string text, bool active, Action onClick)
    {
        Button b = new Button();
        b.Content = text;
        b.FontFamily = new FontFamily("Microsoft YaHei UI");
        b.FontSize = 12;
        b.Cursor = Cursors.Hand;
        try { b.Style = FindStyle(active ? "GoldBtn" : "GhostBtn"); } catch { }
        if (!active) { b.Background = Solid(THEME_BG_ELEV); b.Foreground = Solid("#CBD5E1"); b.BorderBrush = Solid(THEME_BORDER); }
        b.Click += delegate { onClick(); };
        return b;
    }

    private void ApplyFilter()
    {
        WrapPanel wp = Find<WrapPanel>("wpCards");
        if (wp == null) return;
        string kw = GetInput("txtSearch").ToLower();
        List<Item> shown = new List<Item>();
        foreach (Item it in _items)
        {
            if (_filter == "new" && it.State != 0) continue;
            if (_filter == "installed" && it.State == 0) continue;
            if (_filter == "update" && it.State != 2) continue;
            if (_category != "全部" && it.Category != _category) continue;
            if (kw.Length > 0)
            {
                string hay = (it.Name + " " + it.CleanName + " " + it.Desc + " " + it.Tags + " " + it.Category).ToLower();
                if (hay.IndexOf(kw, StringComparison.Ordinal) < 0) continue;
            }
            shown.Add(it);
        }
        // 更新筛选按钮数字
        SetButtonText("btnFAll", "全部 " + _items.Count);
        SetButtonText("btnFNew", "未安装 " + CountState(0));
        SetButtonText("btnFInst", "已安装 " + CountStateNonZero());
        SetButtonText("btnFUpd", "有更新 " + CountState(2));
        StyleFilterButtons();

        wp.Children.Clear();
        foreach (Item it in shown) wp.Children.Add(BuildCard(it));
        LayoutCardsWidth();
        ScheduleLayoutCards();

        FrameworkElement empty = Find<FrameworkElement>("txtEmpty");
        if (empty != null)
        {
            empty.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (shown.Count == 0) SetText("txtEmpty", _items.Count == 0 ? "云端市场暂时没有插件。\n请先到官网后台「插件市场」上架插件。" : "没有符合当前筛选条件的插件，换个关键词试试。");
        }
        SetText("txtCounts", "显示 " + shown.Count + " / " + _items.Count + " 个插件  ·  cdrai.top");
        if (_selected == null && shown.Count > 0) SelectItem(shown[0]);
    }

    private void UpdateSearchHint()
    {
        TextBox tb = Find<TextBox>("txtSearch");
        FrameworkElement hint = Find<FrameworkElement>("txtSearchHint");
        if (hint != null && tb != null)
            hint.Visibility = string.IsNullOrEmpty(tb.Text) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetButtonText(string name, string text)
    {
        Button b = Find<Button>(name);
        if (b != null) b.Content = text;
    }

    private void LayoutCardsWidth()
    {
        ScrollViewer sv = Find<ScrollViewer>("svCards");
        WrapPanel wp = Find<WrapPanel>("wpCards");
        if (sv == null || wp == null || wp.Children.Count == 0) return;
        // 用扣除滚动条后的真实视口宽（ViewportWidth），再减去内边距与余量，确保两列不折行
        double avail = sv.ViewportWidth - sv.Padding.Left - sv.Padding.Right - 4;
        if (avail <= 0) avail = sv.ActualWidth - sv.Padding.Left - sv.Padding.Right - 22;
        if (avail < 120) return;
        double w;
        if (avail >= 560)
            w = Math.Floor((avail - 28) / 2);
        else
            w = Math.Floor(avail - 12);
        if (w < 240) w = 240;
        foreach (object o in wp.Children)
        {
            FrameworkElement fe = o as FrameworkElement;
            if (fe != null) fe.Width = w;
        }
        wp.InvalidateMeasure();
    }

    private void ScheduleLayoutCards()
    {
        try
        {
            if (_context != null && _context.Window != null)
                _context.Window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, (Action)delegate { LayoutCardsWidth(); });
        }
        catch { }
    }

    private void RefreshCardHighlights()
    {
        WrapPanel wp = Find<WrapPanel>("wpCards");
        if (wp == null) return;
        foreach (object o in wp.Children)
        {
            Border card = o as Border;
            if (card == null) continue;
            Item it = card.Tag as Item;
            if (it == null) continue;
            bool sel = object.ReferenceEquals(it, _selected);
            card.BorderBrush = Solid(sel ? THEME_GOLD : THEME_BORDER);
            card.BorderThickness = new Thickness(sel ? 1.5 : 1);
            card.Background = Solid(sel ? "#1C2230" : THEME_BG);
        }
    }

    private void SelectItem(Item it)
    {
        _selected = it;
        RefreshCardHighlights();
        ShowDetail(it);
    }

    private Border BuildCard(Item it)
    {
        Border card = new Border();
        card.Background = Solid(THEME_BG);
        card.BorderBrush = Solid(object.ReferenceEquals(it, _selected) ? THEME_GOLD : THEME_BORDER);
        card.BorderThickness = new Thickness(1);
        card.CornerRadius = new CornerRadius(2);
        card.Margin = new Thickness(6);
        card.Padding = new Thickness(0);
        card.Tag = it;
        card.Cursor = Cursors.Hand;
        card.MouseLeftButtonUp += delegate { SelectItem(it); };
        card.MouseEnter += delegate
        {
            if (!object.ReferenceEquals(it, _selected)) card.Background = Solid("#181E26");
        };
        card.MouseLeave += delegate
        {
            card.Background = Solid(object.ReferenceEquals(it, _selected) ? "#1C2230" : THEME_BG);
        };

        StackPanel sp = new StackPanel();
        sp.Margin = new Thickness(13, 11, 13, 12);
        card.Child = sp;

        // 第一行：图标 + 标题/版本
        DockPanel top = new DockPanel();
        Border iconBox = new Border();
        iconBox.Width = 40; iconBox.Height = 40;
        iconBox.Background = Solid(THEME_BG_ELEV);
        iconBox.BorderBrush = Solid(THEME_GOLD);
        iconBox.BorderThickness = new Thickness(1);
        iconBox.CornerRadius = new CornerRadius(2);
        iconBox.Margin = new Thickness(0, 0, 10, 0);
        TextBlock ico = new TextBlock();
        ico.Text = it.Icon;
        ico.FontFamily = new FontFamily("Segoe UI Emoji, Segoe UI Symbol, Microsoft YaHei UI");
        ico.FontSize = 20;
        ico.HorizontalAlignment = HorizontalAlignment.Center;
        ico.VerticalAlignment = VerticalAlignment.Center;
        iconBox.Child = ico;
        DockPanel.SetDock(iconBox, Dock.Left);
        top.Children.Add(iconBox);

        TextBlock ver = new TextBlock();
        ver.Text = "v" + it.Version;
        ver.FontFamily = new FontFamily("Consolas");
        ver.FontSize = 11.5;
        ver.Foreground = Solid(THEME_GOLD);
        ver.VerticalAlignment = VerticalAlignment.Top;
        ver.Margin = new Thickness(8, 2, 0, 0);
        DockPanel.SetDock(ver, Dock.Right);
        top.Children.Add(ver);

        TextBlock nm = new TextBlock();
        nm.Text = it.CleanName.Length > 0 ? it.CleanName : it.Name;
        nm.FontWeight = FontWeights.Bold;
        nm.FontSize = 13.5;
        nm.Foreground = Solid("#EDEFF2");
        nm.TextWrapping = TextWrapping.Wrap;
        nm.MaxHeight = 40;
        nm.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(nm);
        sp.Children.Add(top);

        // 第二行：分类 + 状态标签
        StackPanel meta = new StackPanel();
        meta.Orientation = Orientation.Horizontal;
        meta.Margin = new Thickness(0, 8, 0, 5);
        TextBlock cat = new TextBlock();
        cat.Text = it.Category;
        cat.FontSize = 11;
        cat.Foreground = Solid("#38BDF8");
        cat.Margin = new Thickness(0, 0, 8, 0);
        meta.Children.Add(cat);
        TextBlock st = new TextBlock();
        st.Text = StateLabel(it);
        st.FontSize = 11;
        st.FontWeight = FontWeights.SemiBold;
        st.Foreground = Solid(StateColor(it));
        meta.Children.Add(st);
        sp.Children.Add(meta);

        // 第三行：描述
        TextBlock desc = new TextBlock();
        desc.Text = it.Desc.Length > 0 ? it.Desc : "这款插件由 AI 编写，支持 CorelDRAW 直接使用。";
        desc.FontSize = 11.5;
        desc.Foreground = Solid("#9AA4B2");
        desc.TextWrapping = TextWrapping.Wrap;
        desc.MaxHeight = 42;
        sp.Children.Add(desc);

        // 第四行：大小日期 + 快捷安装按钮（按钮先加并 Dock.Right 自适应紧凑宽度，日期后加填充剩余宽防重叠）
        DockPanel bottom = new DockPanel();
        bottom.Margin = new Thickness(0, 9, 0, 0);
        bottom.LastChildFill = true;

        Button qbtn = new Button();
        qbtn.Content = QuickBtnText(it);
        qbtn.Height = 26;
        qbtn.MinWidth = 68;
        qbtn.Padding = new Thickness(12, 0, 12, 0);
        qbtn.FontSize = 11.5;
        qbtn.FontWeight = FontWeights.SemiBold;
        qbtn.Cursor = Cursors.Hand;
        try { qbtn.Style = FindStyle((it.State == 0 || it.State == 2) ? "GoldBtn" : "GhostBtn"); } catch { }
        qbtn.Click += delegate(object s, RoutedEventArgs e)
        {
            e.Handled = true;
            SelectItem(it);
            StartInstall(it);
        };
        DockPanel.SetDock(qbtn, Dock.Right);
        bottom.Children.Add(qbtn);

        TextBlock sz = new TextBlock();
        string dateShort = it.UpdatedAt.Length >= 10 ? it.UpdatedAt.Substring(0, 10) : it.UpdatedAt;
        sz.Text = FmtSize(it.Size) + (dateShort.Length > 0 ? " · " + dateShort : "");
        sz.FontSize = 10.5;
        sz.Foreground = Solid("#6B7280");
        sz.VerticalAlignment = VerticalAlignment.Center;
        sz.TextTrimming = TextTrimming.CharacterEllipsis;
        sz.Margin = new Thickness(0, 0, 10, 0);
        bottom.Children.Add(sz);
        sp.Children.Add(bottom);
        return card;
    }

    private static string StateLabel(Item it)
    {
        if (it.IsSelf) return "● 当前运行插件";
        switch (it.State)
        {
            case 1: return "● 已是最新";
            case 2: return "▲ 有新版本可更新";
            case 3: return "● 已安装(本地更高)";
            case 4: return "● 已安装";
            default: return "○ 未安装";
        }
    }

    private static string StateColor(Item it)
    {
        if (it.IsSelf) return "#38BDF8";
        switch (it.State)
        {
            case 1: case 4: return "#4ADE80";
            case 2: return "#F0D9A8";
            case 3: return "#A78BFA";
            default: return "#8B949E";
        }
    }

    private static string QuickBtnText(Item it)
    {
        if (it.State == 0) return "⬇ 安装";
        if (it.State == 2) return "⬆ 更新";
        return "重装";
    }

    /* ==================== 详情展示与 Markdown 渲染 ==================== */

    private void ShowDetail(Item it)
    {
        SetText("txtDIcon", it.Icon);
        FrameworkElement di = Find<FrameworkElement>("txtDIcon");
        if (di != null && di is TextBlock) ((TextBlock)di).FontFamily = new FontFamily("Segoe UI Emoji, Segoe UI Symbol, Microsoft YaHei UI");
        SetText("txtDName", it.CleanName.Length > 0 ? it.CleanName : it.Name);
        SetText("txtDVer", "云端 v" + it.Version);
        SetText("txtDLocal", it.LocalFile.Length > 0 ? ("本地 " + (it.LocalVersion.Length > 0 ? "v" + it.LocalVersion : "已安装") + "：" + it.LocalFile) : "本地：未安装");
        SetText("txtDMeta", "分类：" + it.Category + "   作者：" + it.Author + (it.Tags.Length > 0 ? "\n标签：" + it.Tags : "") +
            "\n大小：" + FmtSize(it.Size) + (it.Sha256.Length >= 12 ? "   SHA256：" + it.Sha256.Substring(0, 12) + "…" : "") +
            "\n状态：" + StateLabel(it));
        SetText("txtDDesc", it.Desc);

        Button btn = Find<Button>("btnDInstall");
        if (btn != null) { btn.IsEnabled = !_busy; btn.Content = it.State == 0 ? "⬇ 一键安装到 CorelDRAW" : (it.State == 2 ? "⬆ 更新到 v" + it.Version : "⬇ 重新安装插件"); }
        Button un = Find<Button>("btnDUninstall");
        if (un != null) { un.IsEnabled = it.LocalFile.Length > 0 && !it.IsSelf && !_busy; un.Content = it.IsSelf ? "当前插件不可移除" : "移除本地"; }
        Button sv = Find<Button>("btnDSaveMd");
        if (sv != null) sv.IsEnabled = !_busy;

        if (it.MdText.Trim().Length > 0)
        {
            SetText("txtDocHead", "📖 使用说明 (.md · 已内置预览)");
            RenderMarkdown(it.MdText, ResolveUrl(it.BaseUrl, it.MdPath));
        }
        else
        {
            RenderMdIntoBox("正在加载使用说明 (.md)…");
            string baseUrl = it.BaseUrl, mdPath = it.MdPath, localMd = it.LocalMdPath;
            string inlineDesc = it.Desc;
            string itKey = it.Id + "|" + it.FileName;
            SetText("txtDocHead", "📖 使用说明 (正在联网获取…)");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string md = "";
                string mdUrl = ResolveUrl(baseUrl, mdPath);
                if (mdPath.Length > 0)
                {
                    string e;
                    byte[] b = HttpGetBytes(mdUrl, 12000, out e);
                    if (b != null && b.Length > 0) md = Encoding.UTF8.GetString(b).TrimStart('\uFEFF');
                }
                if (md.Length == 0 && localMd.Length > 0 && File.Exists(localMd))
                {
                    try { md = File.ReadAllText(localMd, Encoding.UTF8); } catch { }
                }
                if (md.Length == 0) md = "## 插件功能简介\n\n" + inlineDesc + "\n\n> 作者暂未提供独立 .md 说明书。点击上方「下载 .md 说明」可获取更多信息。";
                Dictionary<string, byte[]> imgs = PreloadImages(md, mdUrl);
                string finalMd = md;
                PostUi(delegate
                {
                    if (_selected == null) return;
                    if ((_selected.Id + "|" + _selected.FileName) != itKey) return;
                    SetText("txtDocHead", "📖 使用说明 (.md)");
                    RenderMarkdown(finalMd, mdUrl, imgs);
                });
            });
        }
    }

    private static Dictionary<string, byte[]> PreloadImages(string md, string mdFullUrl)
    {
        Dictionary<string, byte[]> map = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        try
        {
            MatchCollection ms = Regex.Matches(md, @"!\[[^\]]*\]\(([^)\s]+)(?:\s+[^\)]*)?\)");
            int count = 0;
            foreach (Match m in ms)
            {
                if (count >= 6) break;
                string src = m.Groups[1].Value.Trim();
                string url = ResolveAgainstDoc(mdFullUrl, src);
                if (url.Length == 0 || map.ContainsKey(url)) continue;
                count++;
                if (url.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
                {
                    try { string lp = new Uri(url).LocalPath; if (File.Exists(lp)) map[url] = File.ReadAllBytes(lp); } catch { }
                }
                else
                {
                    string e;
                    byte[] b = HttpGetBytes(url, 4000, out e);
                    if (b != null && b.Length > 0 && b.Length < 5 * 1024 * 1024) map[url] = b;
                }
            }
        }
        catch { }
        return map;
    }

    private static string ResolveAgainstDoc(string docUrl, string rel)
    {
        try
        {
            if (string.IsNullOrEmpty(rel)) return "";
            rel = rel.Trim().Replace('\\', '/');
            if (rel.StartsWith("http", StringComparison.OrdinalIgnoreCase) || rel.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) return rel;
            if (string.IsNullOrEmpty(docUrl)) return rel;
            Uri b = new Uri(docUrl);
            return new Uri(b, rel).AbsoluteUri;
        }
        catch { return rel; }
    }

    private void RenderMdIntoBox(string text)
    {
        RenderMarkdown(text, "");
    }

    private void RenderMarkdown(string md, string mdFullUrl)
    {
        RenderMarkdown(md, mdFullUrl, new Dictionary<string, byte[]>());
    }

    private void RenderMarkdown(string md, string mdFullUrl, Dictionary<string, byte[]> images)
    {
        RichTextBox rt = Find<RichTextBox>("rtDoc");
        if (rt == null) return;
        FlowDocument doc = new FlowDocument();
        doc.FontFamily = new FontFamily("Microsoft YaHei UI");
        doc.FontSize = 12.5;
        doc.Foreground = Solid("#CBD5E1");
        doc.PagePadding = new Thickness(2);

        string[] lines = (md ?? "").Replace("\r\n", "\n").Split('\n');
        int i = 0;
        while (i < lines.Length)
        {
            string line = lines[i];
            string trim = line.Trim();
            if (trim.Length == 0) { i++; continue; }

            if (trim.StartsWith("```"))
            {
                StringBuilder code = new StringBuilder();
                i++;
                while (i < lines.Length && !lines[i].Trim().StartsWith("```")) { code.AppendLine(lines[i]); i++; }
                i++;
                Paragraph p = new Paragraph();
                p.Background = Solid("#161B22");
                p.Padding = new Thickness(8, 6, 8, 6);
                p.Margin = new Thickness(0, 4, 0, 8);
                p.FontFamily = new FontFamily("Consolas");
                p.FontSize = 11.5;
                Run r = new Run(code.ToString().TrimEnd());
                r.Foreground = Solid("#A5D6FF");
                p.Inlines.Add(r);
                doc.Blocks.Add(p);
                continue;
            }

            // 表格
            if (trim.StartsWith("|") && i + 1 < lines.Length && Regex.IsMatch(lines[i + 1].Trim(), @"^\|[\s:\-\|]+\|$"))
            {
                List<string[]> rows = new List<string[]>();
                while (i < lines.Length && lines[i].Trim().StartsWith("|"))
                {
                    if (!Regex.IsMatch(lines[i].Trim(), @"^\|[\s:\-\|]+\|$")) rows.Add(SplitMdRow(lines[i]));
                    i++;
                }
                if (rows.Count > 0) doc.Blocks.Add(BuildTable(rows));
                continue;
            }

            Match hm = Regex.Match(line, @"^(#{1,6})\s+(.+)$");
            if (hm.Success)
            {
                int lvl = hm.Groups[1].Value.Length;
                Paragraph p = new Paragraph();
                p.Margin = new Thickness(0, lvl <= 2 ? 10 : 6, 0, 5);
                p.FontWeight = FontWeights.Bold;
                p.FontSize = lvl == 1 ? 19 : (lvl == 2 ? 16.5 : 14);
                p.Foreground = Solid(lvl <= 2 ? THEME_GOLD : "#38BDF8");
                AddInline(p.Inlines, hm.Groups[2].Value, mdFullUrl, images);
                doc.Blocks.Add(p);
                i++;
                continue;
            }

            if (trim.StartsWith(">"))
            {
                Paragraph p = new Paragraph();
                p.Background = Solid("#171E2E");
                p.BorderBrush = Solid(THEME_GOLD);
                p.BorderThickness = new Thickness(3, 0, 0, 0);
                p.Padding = new Thickness(10, 4, 8, 4);
                p.Margin = new Thickness(0, 3, 0, 8);
                p.Foreground = Solid("#B8C4D6");
                AddInline(p.Inlines, trim.TrimStart('>', ' '), mdFullUrl, images);
                doc.Blocks.Add(p);
                i++;
                continue;
            }

            Match lm = Regex.Match(line, @"^(\s*)([-*+]|\d+[.)])\s+(.+)$");
            if (lm.Success)
            {
                Paragraph p = new Paragraph();
                p.Margin = new Thickness(8, 1, 0, 3);
                Run bullet = new Run("•  ");
                bullet.Foreground = Solid(THEME_GOLD);
                bullet.FontWeight = FontWeights.Bold;
                p.Inlines.Add(bullet);
                AddInline(p.Inlines, lm.Groups[3].Value, mdFullUrl, images);
                doc.Blocks.Add(p);
                i++;
                continue;
            }

            Paragraph para = new Paragraph();
            para.Margin = new Thickness(0, 2, 0, 7);
            AddInline(para.Inlines, line.Trim(), mdFullUrl, images);
            doc.Blocks.Add(para);
            i++;
        }
        rt.Document = doc;
        try { rt.ScrollToHome(); } catch { }
    }

    private static string[] SplitMdRow(string line)
    {
        string s = line.Trim().Trim('|');
        string[] parts = s.Split('|');
        for (int i = 0; i < parts.Length; i++) parts[i] = parts[i].Trim();
        return parts;
    }

    private static Table BuildTable(List<string[]> rows)
    {
        int cols = 1;
        foreach (string[] r in rows) if (r.Length > cols) cols = r.Length;
        if (cols > 6) cols = 6;
        Table t = new Table();
        t.CellSpacing = 0;
        t.Margin = new Thickness(0, 4, 0, 10);
        for (int c = 0; c < cols; c++) t.Columns.Add(new TableColumn());
        TableRowGroup tg = new TableRowGroup();
        for (int r = 0; r < rows.Count; r++)
        {
            TableRow tr = new TableRow();
            for (int c = 0; c < cols; c++)
            {
                string val = c < rows[r].Length ? rows[r][c] : "";
                TableCell tc = new TableCell(new Paragraph(new Run(val)));
                tc.Padding = new Thickness(6, 4, 6, 4);
                tc.FontSize = 11;
                if (r == 0) { tc.Background = Solid("#1A1F25"); tc.FontWeight = FontWeights.Bold; tc.Foreground = Solid("#F0D9A8"); }
                else tc.Foreground = Solid("#CBD5E1");
                tr.Cells.Add(tc);
            }
            tg.Rows.Add(tr);
        }
        t.RowGroups.Add(tg);
        return t;
    }

    private static readonly Regex InlineRe = new Regex(
        @"(!\[[^\]]*\]\([^)]+\))|(\[[^\]]+\]\([^)]+\))|(\*\*[^*]+\*\*)|(`[^`]+`)", RegexOptions.Compiled);

    private void AddInline(InlineCollection col, string text, string mdFullUrl, Dictionary<string, byte[]> images)
    {
        int pos = 0;
        foreach (Match m in InlineRe.Matches(text))
        {
            if (m.Index > pos) col.Add(new Run(text.Substring(pos, m.Index - pos)));
            string tok = m.Value;
            if (tok.StartsWith("!["))
            {
                string src = Regex.Match(tok, @"\]\(([^)\s]+)").Groups[1].Value;
                string url = ResolveAgainstDoc(mdFullUrl, src);
                byte[] bytes;
                if (images != null && images.TryGetValue(url, out bytes) && bytes != null && bytes.Length > 0)
                {
                    try
                    {
                        BitmapImage bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.StreamSource = new MemoryStream(bytes);
                        bmp.DecodePixelWidth = 300;
                        bmp.EndInit();
                        bmp.Freeze();
                        Image img = new Image { Source = bmp, Margin = new Thickness(0, 4, 0, 4), Stretch = Stretch.Uniform };
                        img.MaxHeight = 220;
                        col.Add(new InlineUIContainer(img));
                    }
                    catch { col.Add(new Run("[图片]")); }
                }
                else col.Add(new Run("[图片]"));
            }
            else if (tok.StartsWith("["))
            {
                int lb = tok.IndexOf(']');
                string label = lb > 0 ? tok.Substring(1, lb - 1) : tok;
                string href = lb >= 0 ? tok.Substring(lb + 2, tok.Length - lb - 3) : "";
                string fullHref = ResolveAgainstDoc(mdFullUrl, href);
                Hyperlink hl = new Hyperlink(new Run(label));
                hl.Foreground = Solid("#38BDF8");
                hl.TextDecorations = TextDecorations.Underline;
                hl.Click += delegate { OpenUrl(fullHref); };
                col.Add(hl);
            }
            else if (tok.StartsWith("**"))
            {
                Run r = new Run(tok.Substring(2, tok.Length - 4));
                r.FontWeight = FontWeights.Bold;
                r.Foreground = Solid("#F3F4F6");
                col.Add(r);
            }
            else
            {
                Run r = new Run(tok.Trim('`'));
                r.FontFamily = new FontFamily("Consolas");
                r.Background = Solid("#1A1F25");
                r.Foreground = Solid("#F0D9A8");
                col.Add(r);
            }
            pos = m.Index + m.Length;
        }
        if (pos < text.Length) col.Add(new Run(text.Substring(pos)));
    }

    /* ==================== 安装 / 更新 / 卸载（IO 与 UI 分离） ==================== */

    private void StartInstall(Item it)
    {
        if (_busy) { Status("请稍候，上一个任务还没结束…"); return; }
        _busy = true;
        UpdateDetailButtonsState(false);
        Status("正在从市场下载并安装「" + (it.CleanName.Length > 0 ? it.CleanName : it.Name) + "」…");
        ThreadPool.QueueUserWorkItem(delegate
        {
            string err, finalFile;
            bool ok = InstallOneCore(it, out err, out finalFile);
            AnalyzeAllLocal(_items);
            PostUi(delegate
            {
                _busy = false;
                ApplyFilter();
                SelectItem(it);
                if (ok)
                {
                    Status("✓ 已安装「" + it.CleanName + "」→ 文件名 " + finalFile + "（已加入工具栏白名单，约 1.5 秒后自动出现在阿杰工具栏）");
                    TrySay("安装成功！\n\n插件「" + it.CleanName + "」已安装到 orc\\ai，并已自动加入阿杰工具箱菜单。\n稍等 1~2 秒即可在工具栏看到并使用。");
                }
                else
                {
                    Status("✗ 安装失败：" + err);
                    TrySay("安装失败：\n" + err);
                }
            });
        });
    }

    private void UpdateDetailButtonsState(bool enabled)
    {
        Button b = Find<Button>("btnDInstall");
        if (b != null) b.IsEnabled = enabled;
    }

    private bool InstallOneCore(Item it, out string error, out string finalFile)
    {
        error = ""; finalFile = "";
        try
        {
            string fileUrl = ResolveUrl(it.BaseUrl, it.FilePath);
            if (fileUrl.Length == 0) { error = "缺少插件下载地址"; return false; }
            string derr;
            byte[] raw = HttpGetBytes(fileUrl, 30000, out derr);
            if (raw == null || raw.Length == 0) { error = "插件 JSON 下载失败：" + derr; return false; }
            if (it.Sha256.Length == 64)
            {
                try
                {
                    string hash;
                    using (SHA256 sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(raw)).Replace("-", "").ToLowerInvariant();
                    if (!string.Equals(hash, it.Sha256, StringComparison.OrdinalIgnoreCase))
                    { error = "SHA256 校验不一致（文件可能未完整下载），请重试"; return false; }
                }
                catch { }
            }

            JObject jo = JObject.Parse(Encoding.UTF8.GetString(raw).TrimStart('\uFEFF'));
            JToken jd = jo["json_data"];
            if (jd is JObject && HasTriple((JObject)jd)) jo = (JObject)jd;
            if (!HasTriple(jo)) { error = "下载的文件不是合法三键插件 JSON"; return false; }

            JObject clean = new JObject();
            clean["名称"] = PluginName(jo);
            clean["xaml代码"] = JStr(jo, "xaml代码").Length > 0 ? JStr(jo, "xaml代码") : JStr(jo, "xaml");
            clean["xaml.cs代码"] = JStr(jo, "xaml.cs代码").Length > 0 ? JStr(jo, "xaml.cs代码") : JStr(jo, "codeBehind");
            string pv = it.Version.Length > 0 ? it.Version : PluginVersion(jo);
            clean["版本"] = pv.Length > 0 ? pv : "1.0.0";

            string destName = it.LocalFile.Length > 0 ? it.LocalFile : it.FileName;
            destName = SafeFilePart(destName);
            if (!destName.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) destName += ".json";
            string dest = Path.Combine(_aiDir, destName);

            // 若目标文件名已存在但属于不同名字的插件，避免误覆盖
            if (File.Exists(dest) && it.LocalFile.Length == 0)
            {
                try
                {
                    JObject old = JObject.Parse(File.ReadAllText(dest, Encoding.UTF8));
                    if (IsPluginJson(old) && PluginName(old) != clean["名称"].ToString())
                        destName = SafeFilePart("cdrai_" + it.CleanName) + ".json";
                }
                catch { }
            }
            dest = Path.Combine(_aiDir, destName);

            Directory.CreateDirectory(_aiDir);
            BackupLocalFile(dest);
            string payload = JsonText(clean, true);
            AtomicWriteAllText(dest, payload, new UTF8Encoding(false));

            // 写入本地 .md 说明书（存 orc/ai/docs 下，不干扰工具箱扫描）
            string mdContent = it.MdText;
            if (mdContent.Length == 0 && it.MdPath.Length > 0)
            {
                string me;
                byte[] mb = HttpGetBytes(ResolveUrl(it.BaseUrl, it.MdPath), 12000, out me);
                if (mb != null && mb.Length > 0) mdContent = Encoding.UTF8.GetString(mb).TrimStart('\uFEFF');
            }
            if (mdContent.Length > 0)
            {
                try
                {
                    string docsDir = Path.Combine(_aiDir, "docs");
                    Directory.CreateDirectory(docsDir);
                    string mdFile = Path.Combine(docsDir, Path.GetFileNameWithoutExtension(destName) + ".md");
                    AtomicWriteAllText(mdFile, mdContent, new UTF8Encoding(false));
                }
                catch { }
            }

            RegisterInMenus(destName);
            finalFile = destName;
            return true;
        }
        catch (Exception ex) { error = ex.Message; return false; }
    }

    private void ConfirmUninstall(Item it)
    {
        if (it == null || it.LocalFile.Length == 0 || _busy) return;
        if (it.IsSelf) { TrySay("这是当前正在运行的下载器本身，不能卸载它自己哦。\n如需更换可在官网下载新版后重启 CorelDRAW。"); return; }
        string msg = "确定要移除本地插件「" + StripIcon(it.Name) + "」吗？\n\n安全说明：不会彻底删除，文件会被移到 orc\\ai\\backup\\market_removed\\ 备份目录，并从工具栏菜单列表移除。";
        ajie.Ui.Ask(_context.Window, msg, delegate(bool ok) { if (ok) StartUninstall(it); });
    }

    private void StartUninstall(Item it)
    {
        if (_busy) return;
        _busy = true;
        string fileToRemove = it.LocalFile;
        Status("正在移除本地文件并备份…");
        ThreadPool.QueueUserWorkItem(delegate
        {
            string err;
            bool ok = RemoveLocalCore(fileToRemove, out err);
            AnalyzeAllLocal(_items);
            PostUi(delegate
            {
                _busy = false;
                ApplyFilter();
                SelectItem(it);
                if (ok)
                {
                    Status("已移除本地插件并移入备份目录：" + fileToRemove);
                    TrySay("已移除本地副本（文件已安全移入 backup\\market_removed 备份目录，未彻底删除）。");
                }
                else
                {
                    Status("移除失败：" + err);
                    TrySay("移除失败：" + err);
                }
            });
        });
    }

    private bool RemoveLocalCore(string localFile, out string error)
    {
        error = "";
        try
        {
            string src = Path.Combine(_aiDir, localFile);
            string bakDir = Path.Combine(_aiDir, "backup", "market_removed");
            Directory.CreateDirectory(bakDir);
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            if (File.Exists(src)) MoveUnique(src, Path.Combine(bakDir, stamp + "_" + localFile));
            string bn = Path.GetFileNameWithoutExtension(localFile);
            string m1 = Path.Combine(_aiDir, "docs", bn + ".md");
            if (File.Exists(m1)) MoveUnique(m1, Path.Combine(bakDir, stamp + "_" + bn + ".md"));
            UnregisterFromMenus(localFile);
            return true;
        }
        catch (Exception ex) { error = ex.Message; return false; }
    }

    private void SaveLocalMdAndOpen(Item it)
    {
        if (it == null || _busy) return;
        _busy = true;
        Status("正在保存 Markdown 说明书…");
        ThreadPool.QueueUserWorkItem(delegate
        {
            string md = it.MdText;
            string mdUrl = ResolveUrl(it.BaseUrl, it.MdPath);
            if (md.Length == 0 && it.MdPath.Length > 0)
            {
                string e;
                byte[] b = HttpGetBytes(mdUrl, 12000, out e);
                if (b != null && b.Length > 0) md = Encoding.UTF8.GetString(b).TrimStart('\uFEFF');
            }
            if (md.Length == 0) md = "# " + it.CleanName + "\n\n" + it.Desc + "\n";
            string err = "";
            string saved = "";
            try
            {
                string dir = Path.Combine(_aiDir, "docs");
                Directory.CreateDirectory(dir);
                saved = Path.Combine(dir, SafeFilePart(it.CleanName.Length > 0 ? it.CleanName : "plugin") + "_使用说明.md");
                File.WriteAllText(saved, md, new UTF8Encoding(true));
            }
            catch (Exception ex) { err = ex.Message; }
            PostUi(delegate
            {
                _busy = false;
                if (err.Length > 0) { Status("保存失败：" + err); TrySay("保存失败：" + err); return; }
                Status("说明书已保存：" + saved);
                try { Process.Start("notepad.exe", "\"" + saved + "\""); } catch { OpenFolder(Path.GetDirectoryName(saved)); }
            });
        });
    }

    private void OpenFolder(string dir)
    {
        try { if (Directory.Exists(dir)) Process.Start("explorer.exe", "\"" + dir + "\""); else Directory.CreateDirectory(dir); }
        catch { }
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(url); } catch { }
    }

    private void TrySay(string msg)
    {
        try { if (_context != null && _context.Window != null) ajie.Ui.Say(_context.Window, msg); }
        catch { }
    }

    /* ==================== 文件原子写、备份与菜单白名单 ==================== */

    private static void BackupLocalFile(string dest)
    {
        try
        {
            if (!File.Exists(dest)) return;
            string dir = Path.Combine(Path.GetDirectoryName(dest), "backup", "market_backup");
            Directory.CreateDirectory(dir);
            string bak = Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd_HHmmss_") + Path.GetFileName(dest));
            File.Copy(dest, bak, false);
        }
        catch { }
    }

    private static void AtomicWriteAllText(string path, string content, Encoding enc)
    {
        string tmp = path + ".mkt_tmp";
        File.WriteAllText(tmp, content, enc);
        File.Copy(tmp, path, true);
        try { File.Delete(tmp); } catch { }
    }

    private static void MoveUnique(string src, string dest)
    {
        string target = dest;
        int k = 1;
        while (File.Exists(target))
        {
            string dir = Path.GetDirectoryName(dest);
            string bn = Path.GetFileNameWithoutExtension(dest);
            target = Path.Combine(dir, bn + "_" + k + ".json");
            k++;
        }
        File.Move(src, target);
    }

    private void RegisterInMenus(string fileName) { UpdateMenuArrays(fileName, true); }
    private void UnregisterFromMenus(string fileName) { UpdateMenuArrays(fileName, false); }

    private void UpdateMenuArrays(string fileName, bool add)
    {
        string orc = string.IsNullOrEmpty(_orcDir) ? _aiDir : _orcDir;
        // 1) 径向菜单白名单
        try
        {
            string vp = Path.Combine(orc, "assembly-radial-menu.json");
            if (File.Exists(vp))
            {
                JObject vo = JObject.Parse(File.ReadAllText(vp, Encoding.UTF8));
                JArray arr = vo["VisiblePlugins"] as JArray;
                if (arr != null)
                {
                    bool changed = false;
                    for (int i = arr.Count - 1; i >= 0; i--)
                        if (string.Equals(arr[i].ToString(), fileName, StringComparison.OrdinalIgnoreCase)) { arr.RemoveAt(i); changed = true; }
                    if (add) { arr.Add(fileName); changed = true; }
                    if (changed) AtomicWriteAllText(vp, JsonText(vo, false), new UTF8Encoding(false));
                }
            }
        }
        catch { }
        // 2) 工具栏菜单顺序
        try
        {
            string mp = Path.Combine(orc, "ajie-menus.json");
            if (File.Exists(mp))
            {
                JObject mo = JObject.Parse(File.ReadAllText(mp, Encoding.UTF8));
                JArray arr = mo["Order"] as JArray;
                if (arr != null)
                {
                    bool changed = false;
                    for (int i = arr.Count - 1; i >= 0; i--)
                        if (string.Equals(arr[i].ToString(), fileName, StringComparison.OrdinalIgnoreCase)) { arr.RemoveAt(i); changed = true; }
                    if (add) { arr.Add(fileName); changed = true; }
                    if (changed) AtomicWriteAllText(mp, JsonText(mo, true), new UTF8Encoding(false));
                }
            }
        }
        catch { }
    }

    /* ==================== 插件 JSON 工具方法 ==================== */

    private static bool HasTriple(JObject o)
    {
        bool n = o["名称"] != null || o["name"] != null || o["Name"] != null;
        bool x = o["xaml代码"] != null || o["xaml"] != null || o["Xaml"] != null || o["xamlCode"] != null;
        bool c = o["xaml.cs代码"] != null || o["codeBehind"] != null || o["CodeBehind"] != null || o["xamlCs"] != null;
        return n && x && c;
    }

    private static bool IsPluginJson(JObject jo)
    {
        if (jo == null) return false;
        JObject obj = jo;
        JToken jd = jo["json_data"];
        if (jd is JObject && HasTriple((JObject)jd)) obj = (JObject)jd;
        return HasTriple(obj);
    }

    private static string PluginName(JObject jo)
    {
        JObject obj = jo;
        JToken jd = jo["json_data"];
        if (jd is JObject && HasTriple((JObject)jd)) obj = (JObject)jd;
        string v = JStr(obj, "名称");
        if (v.Length == 0) v = JStr(obj, "name");
        return v;
    }

    private static string PluginVersion(JObject jo)
    {
        JObject obj = jo;
        JToken jd = jo["json_data"];
        if (jd is JObject && HasTriple((JObject)jd)) obj = (JObject)jd;
        string v = JStr(obj, "版本");
        if (v.Length == 0) v = JStr(obj, "version");
        return v;
    }

    private static int CompareVersion(string a, string b)
    {
        string sa = (a ?? "").Trim().TrimStart('v', 'V');
        string sb = (b ?? "").Trim().TrimStart('v', 'V');
        string[] pa = sa.Split('.');
        string[] pb = sb.Split('.');
        int n = pa.Length > pb.Length ? pa.Length : pb.Length;
        for (int i = 0; i < n; i++)
        {
            int x = i < pa.Length ? ParseVerPart(pa[i]) : 0;
            int y = i < pb.Length ? ParseVerPart(pb[i]) : 0;
            if (x != y) return x > y ? 1 : -1;
        }
        return 0;
    }

    private static int ParseVerPart(string s)
    {
        Match m = Regex.Match(s ?? "", @"\d+");
        int v;
        return m.Success && int.TryParse(m.Value, out v) ? v : 0;
    }

    private static string SafeFilePart(string name)
    {
        string s = (name ?? "").Trim();
        string ic, rest;
        SplitIconName(s, out ic, out rest);
        if (rest.Length > 0) s = rest;
        char[] bad = new char[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' };
        foreach (char c in bad) s = s.Replace(c, '_');
        if (s.Length > 48) s = s.Substring(0, 48);
        return s.Trim().TrimEnd('.');
    }

    private static string FmtSize(long bytes)
    {
        if (bytes <= 0) return "— KB";
        if (bytes < 1024) return bytes + " B";
        return (bytes / 1024.0).ToString("0.0") + " KB";
    }

    /* ==================== 自写 JSON 序列化（避免 CDR 中 Newtonsoft Formatting 重载缺失） ==================== */

    private static string JsonQuote(string s)
    {
        if (s == null) s = "";
        StringBuilder sb = new StringBuilder(s.Length + 2);
        sb.Append('"');
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < (char)0x20 || c == '\u2028' || c == '\u2029')
                        sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else
                        sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }

    private static void JsonWrite(StringBuilder sb, JToken t, bool indent, int depth)
    {
        if (t == null) { sb.Append("null"); return; }
        JObject o = t as JObject;
        if (o != null)
        {
            bool first = true;
            sb.Append('{');
            foreach (KeyValuePair<string, JToken> kv in o)
            {
                if (!first) sb.Append(',');
                first = false;
                if (indent) { sb.Append('\n'); sb.Append(' ', (depth + 1) * 2); }
                sb.Append(JsonQuote(kv.Key)).Append(indent ? ": " : ":");
                JsonWrite(sb, kv.Value, indent, depth + 1);
            }
            if (indent && !first) { sb.Append('\n'); sb.Append(' ', depth * 2); }
            sb.Append('}');
            return;
        }
        JArray a = t as JArray;
        if (a != null)
        {
            bool first = true;
            sb.Append('[');
            foreach (JToken c in a)
            {
                if (!first) sb.Append(',');
                first = false;
                if (indent) { sb.Append('\n'); sb.Append(' ', (depth + 1) * 2); }
                JsonWrite(sb, c, indent, depth + 1);
            }
            if (indent && !first) { sb.Append('\n'); sb.Append(' ', depth * 2); }
            sb.Append(']');
            return;
        }
        JValue v = t as JValue;
        if (v != null)
        {
            object val = v.Value;
            if (val == null) { sb.Append("null"); return; }
            if (val is bool) { sb.Append((bool)val ? "true" : "false"); return; }
            if (val is int || val is long || val is double || val is float || val is decimal || val is short || val is byte || val is uint || val is ulong)
            {
                sb.Append(Convert.ToString(val, System.Globalization.CultureInfo.InvariantCulture));
                return;
            }
            sb.Append(JsonQuote(val.ToString()));
            return;
        }
        sb.Append(JsonQuote(t.ToString()));
    }

    private static string JsonText(JToken t, bool indent)
    {
        StringBuilder sb = new StringBuilder();
        JsonWrite(sb, t, indent, 0);
        return sb.ToString();
    }
}
