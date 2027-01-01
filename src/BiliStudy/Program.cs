using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BiliStudy;

internal static class Program
{
    private const string MutexName = @"Local\BiliStudy.SingleInstance.v1";

    /// <summary>测试/便携并行时可用环境变量区分互斥量，正常使用不用管。</summary>
    private static string EffectiveMutexName
    {
        get
        {
            var id = Environment.GetEnvironmentVariable("BILISTUDY_INSTANCE_ID");
            return string.IsNullOrWhiteSpace(id) ? MutexName : MutexName + "." + id.Trim();
        }
    }
    private static Mutex? _mutex;

    [STAThread]
    private static void Main(string[] args)
    {
        Util.Trace("enter main");

        // 自愈：如果这个 exe / rules.json 带着「来自网络」标记（浏览器下载会加），
        // 我们自己把它去掉。这样即使第一次被 SmartScreen 拦过一次，
        // 之后双击直接进，不会每次都弹。
        TryUnblockSelf();

        // 单实例：先抢命名互斥量；抢不到就尝试激活已有窗口
        try
        {
            _mutex = new Mutex(initiallyOwned: true, EffectiveMutexName, out var createdNew);
            Util.Trace("mutex created=" + createdNew);
            if (!createdNew)
            {
                ActivateExisting();
                return;
            }
        }
        catch (UnauthorizedAccessException)
        {
            // 已有实例以更高权限创建了这个互斥量；继续走激活流程
            Util.Trace("mutex denied (higher integrity owner)");
            ActivateExisting();
            return;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Log.Error("未处理异常：" + e.ExceptionObject);
            try
            {
                MessageBox.Show(e.ExceptionObject?.ToString() ?? "未知错误",
                    "BiliStudy 出错了", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        };
        Application.ThreadException += (_, e) =>
        {
            Log.Error("UI 线程异常：" + e.Exception);
            try
            {
                MessageBox.Show(e.Exception.ToString(), "BiliStudy 出错了",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        };

        try
        {
            // 通过 dotnet.exe 宿主启动时，宿主是控制台程序，可能带出一个控制台窗口，或者
            // 启动信息里的 SW_HIDE 让 WinForms 窗口也被隐藏。这里两头都处理掉。
            HideHostConsole();

            Util.Trace("creating form");
            var form = new MainForm();
            Util.Trace("form created; running");

            // 首次 ShowWindow 会沿用 STARTUPINFO 的 nCmdShow。启动器为了让控制台
            //（dotnet.exe 宿主带出来的那个）完全不可见，用的是 SW_HIDE，所以这里的
            // 第一次显示也会被吞掉。显式 Show 之后再强制一次 SW_SHOWNORMAL。
            form.Show();
            ForceShowWindow(form);
            Application.DoEvents();

            Application.Run(form);
            Util.Trace("run returned");
        }
        catch (Exception ex)
        {
            Util.Trace("FATAL " + ex);
            try
            {
                MessageBox.Show(ex.ToString(), "BiliStudy 启动失败",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }
        finally
        {
            try { _mutex?.ReleaseMutex(); } catch { }
            _mutex?.Dispose();
        }
    }

    /// <summary>如果被控制台宿主（dotnet.exe）带出了控制台窗口，立刻隐藏它。</summary>
    private static void HideHostConsole()
    {
        try
        {
            var h = NativeMethods.GetConsoleWindow();
            if (h != IntPtr.Zero) NativeMethods.ShowWindow(h, NativeMethods.SW_HIDE);
        }
        catch { }
    }

    /// <summary>强制把主窗口显示出来并切到前台（绕开 STARTUPINFO 的隐藏/最小化）。</summary>
    private static void ForceShowWindow(Form form)
    {
        try
        {
            if (form.WindowState == FormWindowState.Minimized)
                form.WindowState = FormWindowState.Normal;

            var h = form.Handle;
            NativeMethods.ShowWindow(h, NativeMethods.SW_SHOWNORMAL);
            NativeMethods.ShowWindow(h, NativeMethods.SW_RESTORE);
            NativeMethods.SetForegroundWindow(h);
            form.Activate();
        }
        catch { }
    }

    /// <summary>
    /// 删除「来自网络」标记（Zone.Identifier）。
    /// 这是 SmartScreen 拦「未知发布者」的唯一依据：没有这个标记，系统不会去查信誉。
    /// 不需要管理员权限。
    /// </summary>
    private static void TryUnblockSelf()
    {
        // 程序集所在目录（通过 dotnet.exe 宿主启动时，ProcessPath 指向 dotnet.exe，不能用）
        var dir = AppContext.BaseDirectory;

        try { DeleteZoneIdentifier(Environment.ProcessPath); } catch { }
        try { DeleteZoneIdentifier(Path.Combine(dir, "BiliStudy.exe")); } catch { }
        try { DeleteZoneIdentifier(Path.Combine(dir, "BiliStudy.dll")); } catch { }
        try { DeleteZoneIdentifier(Path.Combine(dir, "rules.json")); } catch { }
    }

    private static void DeleteZoneIdentifier(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
        const string stream = "Zone.Identifier";
        try
        {
            if (File.Exists(path + ":" + stream))
            {
                File.Delete(path + ":" + stream);
                Util.Trace("已移除网络标记：" + Path.GetFileName(path));
            }
        }
        catch { /* 被占用或没有权限时静默跳过，不影响启动 */ }
    }

    /// <summary>
    /// 找到已有窗口并切到前台。
    /// 如果那个实例是「以管理员身份运行」的，普通权限进程没法把它拽到前面，
    /// 这时要把原因说清楚，而不是静默退出让人以为程序坏了。
    /// </summary>
    private static void ActivateExisting()
    {
        var hwnd = NativeMethods.FindWindow(null, MainForm.WindowTitle);
        if (hwnd == IntPtr.Zero)
        {
            MessageBox.Show(
                "BiliStudy 已经在一个你看不到的窗口里运行了。\n\n" +
                "请打开任务管理器（Ctrl+Shift+Esc），结束 BiliStudy 进程后再启动。",
                "BiliStudy", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
        var ok = NativeMethods.SetForegroundWindow(hwnd);

        if (ok) return;

        // 激活失败：几乎都是因为已有实例以管理员权限运行，普通权限进程无权操作它
        var hint =
            "BiliStudy 已经打开，但它是以「管理员身份」运行的，当前普通权限没法把它切到前台。\n\n" +
            "建议这样做：\n" +
            "1. 先关掉那个窗口（任务栏里找 BiliStudy）；\n" +
            "2. 直接双击 BiliStudy.exe 就行——这个程序不需要管理员权限。";

        MessageBox.Show(hint, "BiliStudy 已在运行",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}

internal static class NativeMethods
{
    public const int SW_RESTORE = 9;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    public const int SW_HIDE = 0;
    public const int SW_SHOWNORMAL = 1;

    [DllImport("kernel32.dll")]
    public static extern IntPtr GetConsoleWindow();
}
