using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace BiliStudy;

/// <summary>主窗口：WebView2 壳 + 四道防线。</summary>
internal sealed class MainForm : Form
{
    public const string WindowTitle = "BiliStudy";

    private const string VirtualHost = "bilistudy.local";
    private const string StartUrl = "https://bilistudy.local/start.html";
    private const string ErrorUrl = "https://bilistudy.local/error.html";

    private readonly WebView2 _web;
    private readonly System.Windows.Forms.Timer _rulesDebounce;
    private FileSystemWatcher? _rulesWatcher;

    private Rules _rules = new();
    private CoreWebView2Environment? _env;
    private bool _initialized;
    private bool _navigatingToStart;
    private string? _lastAllowedUrl;

    // 当前视频所属合集（B站 ugc_season）里的全部视频 id，由页面守卫脚本上报。
    // 同一合集内的视频之间允许互跳；其它视频之间仍然禁止。
    private HashSet<string> _collectionBvs = new(StringComparer.OrdinalIgnoreCase);
    private string _collectionVideoId = "";

    private WindowSettings _win = new();

    public MainForm()
    {
        Text = WindowTitle;
        MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(246, 247, 248);
        KeyPreview = true;
        DoubleBuffered = true;

        try { Icon = AppIcon.Load(); } catch { }

        _win = WindowSettings.Load();

        // 尺寸按 DPI 换算：默认占工作区 94%，宽不小于 1100 DIP。
        // 允许 BILISTUDY_WINDOW=WxH 覆盖（自动化验收用）。
        var scale = DeviceDpi / 96.0;
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        var wantW = (int)(_win.Width * scale);
        var wantH = (int)(_win.Height * scale);
        wantW = Math.Max(wantW, (int)(1100 * scale));
        wantH = Math.Max(wantH, (int)(700 * scale));
        wantW = Math.Min(wantW, (int)(area.Width * 0.94));
        wantH = Math.Min(wantH, (int)(area.Height * 0.94));

        var overrideSize = Environment.GetEnvironmentVariable("BILISTUDY_WINDOW");
        if (!string.IsNullOrWhiteSpace(overrideSize))
        {
            var parts = overrideSize.Split('x', 'X');
            if (parts.Length == 2 && int.TryParse(parts[0], out var ow) && int.TryParse(parts[1], out var oh)
                && ow >= 600 && oh >= 400)
            {
                wantW = ow; wantH = oh;
            }
        }

        if (_win.Left != int.MinValue && _win.Top != int.MinValue)
        {
            StartPosition = FormStartPosition.Manual;
            var bounds = new Rectangle(_win.Left, _win.Top, wantW, wantH);
            if (Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(bounds)))
            {
                Bounds = bounds;
                if (bounds.Width != wantW || bounds.Height != wantH)
                    Size = new Size(wantW, wantH);
            }
            else
            {
                Size = new Size(wantW, wantH);
            }
        }
        else
        {
            Size = new Size(wantW, wantH);
        }
        if (_win.Maximized && string.IsNullOrWhiteSpace(overrideSize))
            WindowState = FormWindowState.Maximized;

        _web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(246, 247, 248) };
        Controls.Add(_web);

        _rulesDebounce = new System.Windows.Forms.Timer { Interval = 400 };
        _rulesDebounce.Tick += (_, _) =>
        {
            _rulesDebounce.Stop();
            ReloadRules();
        };

        Load += async (_, _) => await InitializeAsync();
        FormClosing += (_, _) => PersistWindowState();
    }

    // ---------------------------------------------------------------- 初始化

    private async Task InitializeAsync()
    {
        try
        {
            Util.Trace("init start; dataDir=" + AppPaths.DataDir);
            try
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                Util.Trace("datadir ok");
            }
            catch (Exception dex)
            {
                Util.Trace("DATADIR FAIL " + dex.GetType().Name + " :: " + dex.Message);
                throw;
            }
            Directory.CreateDirectory(AppPaths.UserDataFolder);
            AppPaths.EnsureWebAssets();

            _rules = RuleStore.LoadOrDefault(EnsureRulesFile());
            Util.Trace("rules ok: " + _rules.Allow.Count + " allow, " + _rules.BlockedApiPrefixes.Count + " blocked");

            var options = new CoreWebView2EnvironmentOptions
            {
                AdditionalBrowserArguments = BuildBrowserArguments(),
                Language = "zh-CN"
            };

            Util.Trace("creating env");
            _env = await CoreWebView2Environment.CreateAsync(null, AppPaths.UserDataFolder, options);
            Util.Trace("env ok");
            await _web.EnsureCoreWebView2Async(_env);
            Util.Trace("webview ok");
            _initialized = true;

            ConfigureCore();
            WatchRules();

            _lastAllowedUrl = StartUrl;
            _web.CoreWebView2.Navigate(StartUrl);
            Util.Trace("navigate start");

            // 初始化完成后把标题改回正常（OnShown 可能先于初始化跑完）
            Text = WindowTitle;
            Activate();
            BringToFront();
        }
        catch (WebView2RuntimeNotFoundException ex)
        {
            Log.Error("缺少 WebView2 运行时", ex);
            ShowFatal("这台电脑缺少 WebView2 运行时，BiliStudy 没法显示网页。\n\n" +
                      "请安装一次 Microsoft Edge WebView2 Runtime（Evergreen），装完重新打开 BiliStudy 即可。\n\n" +
                      "下载地址：https://developer.microsoft.com/microsoft-edge/webview2/");
        }
        catch (Exception ex)
        {
            Util.Trace("INIT FAIL: " + ex);
            Log.Error("初始化失败", ex);
            ShowFatal("BiliStudy 启动失败：\n\n" + ex.Message + "\n\n日志在：" + Log.LogFile);
        }
    }

    private static string BuildBrowserArguments()
    {
        var parts = new List<string>
        {
            "--disable-features=msWebOOUI,msPdfOOUI,msSmartScreenProtection",
            "--no-first-run",
            "--no-default-browser-check"
        };
        // 自动化验收用：设置环境变量 BILISTUDY_DEBUG_PORT 后开启 CDP 调试端口
        var debugPort = Environment.GetEnvironmentVariable("BILISTUDY_DEBUG_PORT");
        if (!string.IsNullOrWhiteSpace(debugPort) && int.TryParse(debugPort, out var port) && port > 0)
            parts.Add($"--remote-debugging-port={port}");
        return string.Join(" ", parts);
    }

    private void ShowFatal(string message)
    {
        MessageBox.Show(message, "BiliStudy", MessageBoxButtons.OK, MessageBoxIcon.Error);
        Close();
    }

    private string EnsureRulesFile()
    {
        var path = AppPaths.RulesFile;
        RuleStore.EnsureDefaultFile(path);
        return path;
    }

    // ---------------------------------------------------------------- WebView2 配置

    private void ConfigureCore()
    {
        var core = _web.CoreWebView2;

        // 虚拟主机：本地起始页 / 错误页
        core.SetVirtualHostNameToFolderMapping(
            VirtualHost, AppPaths.WebDir, CoreWebView2HostResourceAccessKind.DenyCors);

        var s = core.Settings;
        s.AreDefaultContextMenusEnabled = false;   // 无右键菜单（挡住「在新窗口打开」「检查」）
        s.AreDevToolsEnabled = false;              // F12 / Ctrl+Shift+I 无效
        s.IsStatusBarEnabled = false;              // 没有左下角链接状态条
        s.AreBrowserAcceleratorKeysEnabled = false;// Ctrl+T / Ctrl+N / Ctrl+P / Ctrl+F 全部失效
        s.IsZoomControlEnabled = false;            // Ctrl+滚轮不缩放
        s.IsSwipeNavigationEnabled = false;
        s.IsGeneralAutofillEnabled = false;
        s.IsPasswordAutosaveEnabled = false;
        s.IsPinchZoomEnabled = false;

        // 拒绝所有网页权限申请（麦克风、摄像头、通知、地理位置…）
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;

        core.NavigationStarting += OnNavigationStarting;
        core.NavigationCompleted += OnNavigationCompleted;
        core.NewWindowRequested += OnNewWindowRequested;
        core.WebMessageReceived += OnWebMessageReceived;
        core.ContainsFullScreenElementChanged += OnFullScreenChanged;
        core.ProcessFailed += OnProcessFailed;
        core.DownloadStarting += (_, e) => e.Cancel = true; // 防止把整站「下载」当逃逸口

        // 数据接口断供：只拦 *.bilibili.com 的请求，CDN 与页面本身不受影响
        core.AddWebResourceRequestedFilter("*://*.bilibili.com/*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += OnWebResourceRequested;

        // 注入守卫脚本（CSS/文本隐藏/右栏隐藏/history 拦截/快捷键）
        var script = GuardScript.Build(_rules);
        core.AddScriptToExecuteOnDocumentCreatedAsync(script);

        // 高 DPI 小屏适配：B站 页面按约 1100 CSS px 排版，
        // 视口不够宽会横向滚动、右栏被挤到屏幕外。
        // 用缩放把「布局宽度」稳定在 1200 CSS px 左右。
        ApplyAdaptiveZoom();
        _web.SizeChanged += (_, _) => ApplyAdaptiveZoom();
    }

    private const double TargetCssWidth = 1200.0;

    /// <summary>
    /// 用 WebView2 的 ZoomFactor 把布局宽度稳定在 1200 CSS px：
    /// 布局宽度 = 控件像素宽 / DPI 缩放 / zoom ≈ 1200，超过 1200 就不再放大。
    /// 这样 4K 屏和 200% 缩放的小屏都能看到完整的 B站 两栏布局，不会横向滚动。
    /// </summary>
    private void ApplyAdaptiveZoom()
    {
        if (_web.CoreWebView2 == null) return;
        try
        {
            var dpiScale = _web.DeviceDpi / 96.0;
            if (dpiScale <= 0) dpiScale = 1;
            var cssWidth = _web.ClientSize.Width / dpiScale;
            if (cssWidth < 200) return;

            double zoom = cssWidth / TargetCssWidth;

            var over = Environment.GetEnvironmentVariable("BILISTUDY_ZOOM");
            if (!string.IsNullOrWhiteSpace(over) && double.TryParse(over, out var forced) && forced > 0.2 && forced < 3)
                zoom = forced;

            zoom = Math.Clamp(zoom, 0.40, 1.0);
            zoom = Math.Round(zoom, 2);

            if (Math.Abs(_web.ZoomFactor - zoom) > 0.01)
            {
                _web.ZoomFactor = zoom;
                Log.Info($"自适应缩放：控件 {cssWidth:0} CSS px → zoom {zoom:0.00}（布局约 {cssWidth / zoom:0} px）");
            }
        }
        catch (Exception ex)
        {
            Log.Warn("设置缩放失败：" + ex.Message);
        }
    }

    private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        try
        {
            var uri = new Uri(e.Request.Uri);
            if (_rules.IsBlockedApi(uri))
            {
                e.Response = _env!.CreateWebResourceResponse(
                    new MemoryStream(Encoding.UTF8.GetBytes("{\"code\":-404,\"message\":\"blocked\"}")),
                    403, "Blocked", "Content-Type: application/json");
            }
        }
        catch (Exception ex)
        {
            Log.Warn("拦截请求出错：" + ex.Message);
        }
    }

    // ---------------------------------------------------------------- 导航防线

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        try
        {
            var current = _lastAllowedUrl ?? _web.Source?.ToString();
            if (NavPolicy.IsAllowed(_rules, current, e.Uri, _collectionBvs))
            {
                _lastAllowedUrl = e.Uri;
                // 离开视频页（起始页 / 搜索页 / 错误页）后，旧合集信息作废
                if (NavPolicy.VideoId(e.Uri) == null)
                {
                    _collectionBvs.Clear();
                    _collectionVideoId = "";
                }
                return;
            }

            e.Cancel = true;
            Log.Info($"拦截导航：{current} -> {e.Uri}");
            GoStart(reason: "blocked-navigation");
        }
        catch (Exception ex)
        {
            Log.Warn("导航判定出错：" + ex.Message);
        }
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (e.IsSuccess) return;
        // 我们主动 Cancel 掉的导航也会走到这里，不要重复回起始页
        if (e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
        if (_navigatingToStart) return;

        var url = _web.Source?.ToString() ?? "";
        if (url.StartsWith(StartUrl, StringComparison.OrdinalIgnoreCase)) return;
        if (url.StartsWith(ErrorUrl, StringComparison.OrdinalIgnoreCase)) return;

        Log.Warn($"页面加载失败：{url} / {e.WebErrorStatus}");
        GoStart(reason: "load-failed");
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        // 所有「新窗口 / 新标签」请求都拒绝
        e.Handled = true;
        Log.Info("拦截新窗口：" + e.Uri);

        // 如果是允许范围内的视频地址，就在主窗口里打开（等价于点击，不额外失守）
        try
        {
            var current = _lastAllowedUrl ?? _web.Source?.ToString();
            if (NavPolicy.IsAllowed(_rules, current, e.Uri, _collectionBvs))
            {
                _web.CoreWebView2.Navigate(e.Uri);
            }
        }
        catch { }
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string? msg = null;
        try { msg = e.TryGetWebMessageAsString(); } catch { }

        if (!string.IsNullOrEmpty(msg) && msg.TrimStart().StartsWith("{"))
        {
            HandleJsonMessage(msg);
            return;
        }

        switch (msg)
        {
            case "about":
                using (var dlg = new AboutForm())
                    dlg.ShowDialog(this);
                break;
            case "home":
                GoStart(reason: "web-home");
                break;
        }
    }

    /// <summary>处理页面守卫脚本上报的结构化消息（目前只有合集信息）。</summary>
    private void HandleJsonMessage(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return;
            if (!root.TryGetProperty("type", out var typeEl) || typeEl.GetString() != "collection") return;

            var vid = root.TryGetProperty("videoId", out var vidEl) ? (vidEl.GetString() ?? "") : "";
            if (vid.Length == 0) return;

            // 只接受当前页面自己的上报，忽略 SPA 切换过程中可能出现的过期消息
            var currentId = NavPolicy.VideoId(_web.Source?.ToString());
            if (currentId == null || !string.Equals(currentId, vid, StringComparison.OrdinalIgnoreCase)) return;

            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (root.TryGetProperty("bvs", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in arr.EnumerateArray())
                {
                    var bv = item.GetString();
                    if (!string.IsNullOrWhiteSpace(bv)) set.Add(bv.Trim());
                }
            }

            _collectionBvs = set;
            _collectionVideoId = vid;

            if (set.Count > 0)
            {
                var title = root.TryGetProperty("title", out var tEl) ? (tEl.GetString() ?? "") : "";
                Log.Info($"合集已识别：{title}（{set.Count} 个视频，当前 {vid}）");
            }
        }
        catch (Exception ex)
        {
            Log.Warn("解析页面消息失败：" + ex.Message);
        }
    }

    private void GoStart(string reason)
    {
        if (_web.CoreWebView2 == null) return;
        var current = _web.Source?.ToString() ?? "";
        if (current.StartsWith(StartUrl, StringComparison.OrdinalIgnoreCase)) return;

        _navigatingToStart = true;
        try
        {
            _lastAllowedUrl = StartUrl;
            _collectionBvs.Clear();
            _collectionVideoId = "";
            _web.CoreWebView2.Navigate(StartUrl);
            Util.Trace("navigate start");

            // 初始化完成后把标题改回正常（OnShown 可能先于初始化跑完）
            Text = WindowTitle;
            Activate();
            BringToFront();
            Log.Info("回到起始页（" + reason + "）");
        }
        finally
        {
            _navigatingToStart = false;
        }
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        Log.Error("浏览器进程异常：" + e.ProcessFailedKind + " / " + e.Reason);
        if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
        {
            MessageBox.Show("页面进程意外退出，重启 BiliStudy 即可。", "BiliStudy",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Close();
        }
    }

    // ---------------------------------------------------------------- 全屏

    private Rectangle _restoreBounds;
    private FormBorderStyle _restoreBorder;
    private bool _restoreMax;

    private void OnFullScreenChanged(object? sender, object e)
    {
        if (_web.CoreWebView2.ContainsFullScreenElement)
        {
            _restoreBounds = Bounds;
            _restoreBorder = FormBorderStyle;
            _restoreMax = WindowState == FormWindowState.Maximized;

            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Normal;
            Bounds = Screen.FromControl(this).Bounds;
            TopMost = true;
        }
        else
        {
            TopMost = false;
            FormBorderStyle = _restoreBorder;
            Bounds = _restoreBounds;
            WindowState = _restoreMax ? FormWindowState.Maximized : FormWindowState.Normal;
        }
    }

    // ---------------------------------------------------------------- 规则热加载

    private void WatchRules()
    {
        try
        {
            var path = AppPaths.RulesFile;
            var dir = Path.GetDirectoryName(path);
            var file = Path.GetFileName(path);
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(file)) return;

            _rulesWatcher = new FileSystemWatcher(dir, file)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                EnableRaisingEvents = true
            };
            FileSystemEventHandler handler = (_, _) =>
            {
                try
                {
                    BeginInvoke(() =>
                    {
                        _rulesDebounce.Stop();
                        _rulesDebounce.Start();
                    });
                }
                catch { }
            };
            _rulesWatcher.Changed += handler;
            _rulesWatcher.Created += handler;
            _rulesWatcher.Renamed += (_, _) => handler(null, null!);
        }
        catch (Exception ex)
        {
            Log.Warn("监听 rules.json 失败：" + ex.Message);
        }
    }

    private void ReloadRules()
    {
        var path = AppPaths.RulesFile;
        var fresh = RuleStore.LoadOrDefault(path);
        _rules = fresh;

        try
        {
            var configJson = GuardScript.BuildConfigJson(fresh);
            _web.CoreWebView2?.ExecuteScriptAsync(
                "window.__BILISTUDY__ && window.__BILISTUDY__.updateConfig(" + configJson + ")");
            Log.Info("rules.json 已热加载");
        }
        catch (Exception ex)
        {
            Log.Warn("应用新规则失败：" + ex.Message);
        }
    }

    // ---------------------------------------------------------------- 窗口状态

    private void PersistWindowState()
    {
        try
        {
            _win.Maximized = WindowState == FormWindowState.Maximized;
            var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (b.Width > 200 && b.Height > 200)
            {
                _win.Left = b.Left;
                _win.Top = b.Top;
                _win.Width = b.Width;
                _win.Height = b.Height;
            }
            _win.Save();
        }
        catch (Exception ex)
        {
            Log.Warn("保存窗口状态失败：" + ex.Message);
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!_initialized)
            Text = WindowTitle + "（正在启动…）";
        else
            Text = WindowTitle;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.F1)
        {
            using var dlg = new AboutForm();
            dlg.ShowDialog(this);
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _rulesWatcher?.Dispose();
            _rulesDebounce.Dispose();
        }
        base.Dispose(disposing);
    }
}
