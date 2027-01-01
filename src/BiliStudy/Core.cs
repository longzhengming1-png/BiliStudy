using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Json.Serialization;

namespace BiliStudy;

/// <summary>允许的顶层导航规则。</summary>
public sealed class AllowRule
{
    /// <summary>正则，对完整 URL 匹配。</summary>
    public string Pattern { get; set; } = "";
    /// <summary>always = 任何页面都可去；from-non-video = 只允许从起始页/搜索页进入，禁止视频之间互跳。</summary>
    public string Kind { get; set; } = "always";
}

/// <summary>编译后的放行规则。</summary>
public sealed record CompiledAllowRule(AllowRule Rule, Regex Regex);

/// <summary>全部行为规则。外置为 rules.json，可热加载。</summary>
public sealed class Rules
{
    public int Version { get; set; } = 1;
    public string StartPage { get; set; } = "https://bilistudy.local/start.html";
    public string ErrorPage { get; set; } = "https://bilistudy.local/error.html";
    public List<AllowRule> Allow { get; set; } = new();

    /// <summary>需要阻断的接口域名（一般是 api.bilibili.com）。</summary>
    public List<string> BlockedApiHosts { get; set; } = new();
    /// <summary>需要阻断的接口路径前缀。</summary>
    public List<string> BlockedApiPrefixes { get; set; } = new();

    /// <summary>全局注入的 CSS（兜底隐藏前三层没堵住的东西）。</summary>
    public string Css { get; set; } = "";

    /// <summary>按可见文本隐藏区块（比类名抗改版），用于热搜/搜索发现/相关搜索等。</summary>
    public List<string> HideTexts { get; set; } = new();

    /// <summary>是否把播放器右侧整列（推荐）隐藏并让播放区撑满。</summary>
    public bool HideRightColumn { get; set; } = true;

    /// <summary>是否拦截页面内 history.pushState 造成的「无刷新跳视频」。</summary>
    public bool GuardInPageLinks { get; set; } = true;

    /// <summary>编译后的放行规则（规则本体 + 正则）。</summary>
    [JsonIgnore]
    public List<CompiledAllowRule> CompiledAllow { get; private set; } = new();

    public void Compile()
    {
        CompiledAllow = new List<CompiledAllowRule>();
        foreach (var rule in Allow)
        {
            if (string.IsNullOrWhiteSpace(rule.Pattern)) continue;
            try
            {
                CompiledAllow.Add(new CompiledAllowRule(rule,
                    new Regex(rule.Pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled)));
            }
            catch (ArgumentException) { /* 规则写错时跳过，不拖垮整个程序 */ }
        }
    }

    public bool IsBlockedApi(Uri uri)
    {
        foreach (var host in BlockedApiHosts)
        {
            if (uri.Host.Equals(host, StringComparison.OrdinalIgnoreCase))
            {
                foreach (var prefix in BlockedApiPrefixes)
                {
                    if (uri.AbsolutePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
        }
        return false;
    }
}

/// <summary>规则文件的读写、默认值、热加载。</summary>
public static class RuleStore
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static Rules LoadOrDefault(string? path)
    {
        try
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                var json = File.ReadAllText(path, Encoding.UTF8);
                var rules = JsonSerializer.Deserialize<Rules>(json, JsonOptions);
                if (rules != null)
                {
                    if (rules.Allow.Count == 0 && !string.IsNullOrWhiteSpace(json) && json.Trim() != "{}")
                        throw new InvalidDataException("rules.json 里 allow 为空，拒绝使用（会锁死应用）");
                    rules.Compile();
                    return rules;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn("读取 rules.json 失败，使用内置默认规则：" + ex.Message);
        }

        var fallback = JsonSerializer.Deserialize<Rules>(DefaultJson, JsonOptions) ?? new Rules();
        fallback.Compile();
        return fallback;
    }

    public static string DefaultJson => AssetReader.Read("rules.json");

    /// <summary>
    /// 确保目标路径有一份可用规则：
    /// - 不存在：写入内置默认
    /// - 存在且 version 低于内置默认：备份后升级（用户手改过的旧文件不会静默丢失）
    /// - 存在且 version 相同或更高：原样保留，尊重用户修改
    /// </summary>
    public static bool EnsureDefaultFile(string path)
    {
        try
        {
            var embedded = JsonSerializer.Deserialize<Rules>(DefaultJson, JsonOptions) ?? new Rules();
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            if (!File.Exists(path))
            {
                File.WriteAllText(path, DefaultJson, new UTF8Encoding(false));
                Log.Info($"已生成 rules.json（version {embedded.Version}）：{path}");
                return true;
            }

            Rules? existing = null;
            try
            {
                existing = JsonSerializer.Deserialize<Rules>(File.ReadAllText(path, Encoding.UTF8), JsonOptions);
            }
            catch (Exception ex)
            {
                Log.Warn("现有 rules.json 解析失败，将备份后用内置规则替换：" + ex.Message);
            }

            if (existing != null && existing.Version >= embedded.Version) return false;

            var backup = path + $".bak-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Copy(path, backup, overwrite: true);
            File.WriteAllText(path, DefaultJson, new UTF8Encoding(false));
            Log.Info($"rules.json 已从 version {existing?.Version ?? 0} 升级到 {embedded.Version}，旧文件备份为 {Path.GetFileName(backup)}");
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn("写入默认 rules.json 失败：" + ex.Message);
            return false;
        }
    }
}

/// <summary>读取内嵌资源。</summary>
public static class AssetReader
{
    public static string Read(string name)
    {
        var asm = typeof(AssetReader).Assembly;
        var resource = "BiliStudy.assets." + name;
        using var stream = asm.GetManifestResourceStream(resource);
        if (stream == null)
            throw new InvalidOperationException("缺少内嵌资源：" + resource);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    public static void Extract(string name, string targetPath)
    {
        var dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(targetPath, Read(name), new UTF8Encoding(false));
    }
}

/// <summary>极简日志：写 %LOCALAPPDATA%\BiliStudy\logs\app.log，超 1MB 轮转一次。</summary>
public static class Log
{
    private static readonly object Gate = new();

    public static string LogDir => Path.Combine(AppPaths.DataDir, "logs");
    public static string LogFile => Path.Combine(LogDir, "app.log");

    public static void Info(string msg) => Write("INFO", msg);
    public static void Warn(string msg) => Write("WARN", msg);
    public static void Error(string msg) => Write("ERROR", msg);

    public static void Error(string msg, Exception ex) => Write("ERROR", msg + " :: " + ex);

    private static void Write(string level, string msg)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(LogDir);
                var fi = new FileInfo(LogFile);
                if (fi.Exists && fi.Length > 1024 * 1024)
                    File.Move(LogFile, LogFile + ".1", overwrite: true);
                File.AppendAllText(LogFile,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {msg}{Environment.NewLine}",
                    new UTF8Encoding(false));
            }
        }
        catch { /* 日志失败不能影响主流程 */ }
    }
}

/// <summary>应用路径。</summary>
public static class AppPaths
{
    private static readonly Lazy<string> LazyDataDir = new(ResolveDataDir, isThreadSafe: true);

    public static string DataDir => LazyDataDir.Value;

    private static string ResolveDataDir()
    {
        // 允许用环境变量覆盖（自动化验收 / 便携模式）
        var over = Environment.GetEnvironmentVariable("BILISTUDY_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(over)) return over;

        var local = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BiliStudy");
        if (CanWrite(local)) return local;

        // 兜底：便携模式（放 U 盘、或 %LOCALAPPDATA% 被策略锁死时）
        var portable = Path.Combine(AppContext.BaseDirectory, "BiliStudyData");
        if (CanWrite(portable)) return portable;

        // 再兜底：临时目录（保证程序还能跑起来，重启会丢登录）
        return Path.Combine(Path.GetTempPath(), "BiliStudy");
    }

    private static bool CanWrite(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var probe = Path.Combine(dir, ".write-probe");
            File.WriteAllText(probe, "x");
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }

    public static string UserDataFolder => Path.Combine(DataDir, "WebView2");
    public static string WebDir => Path.Combine(DataDir, "web");
    public static string SettingsFile => Path.Combine(DataDir, "settings.json");

    /// <summary>rules.json 优先放在 exe 同目录（便于用户改），不可写时退回数据目录。</summary>
    public static string RulesFile
    {
        get
        {
            var exeDir = AppContext.BaseDirectory;
            var primary = Path.Combine(exeDir, "rules.json");
            if (File.Exists(primary)) return primary;
            try
            {
                var probe = Path.Combine(exeDir, ".write-probe");
                File.WriteAllText(probe, "x");
                File.Delete(probe);
                return primary;
            }
            catch { return Path.Combine(DataDir, "rules.json"); }
        }
    }

    public static string StartPageFile => Path.Combine(WebDir, "start.html");
    public static string ErrorPageFile => Path.Combine(WebDir, "error.html");

    public static void EnsureWebAssets()
    {
        Directory.CreateDirectory(WebDir);
        AssetReader.Extract("start.html", StartPageFile);
        var errorHtml = ErrorPageMarkup;
        File.WriteAllText(ErrorPageFile, errorHtml, new UTF8Encoding(false));
    }

    public const string ErrorPageMarkup = """
<!doctype html>
<html lang="zh-CN"><head><meta charset="utf-8"><title>BiliStudy</title>
<style>
  html,body{height:100%;margin:0}
  body{display:flex;align-items:center;justify-content:center;background:#f6f7f8;
       font-family:"Microsoft YaHei UI","Segoe UI",system-ui,sans-serif;color:#18191c}
  .box{width:min(560px,86vw);text-align:center}
  h1{font-size:18px;font-weight:600;margin:0 0 12px}
  p{font-size:14px;line-height:1.7;opacity:.72;margin:0 0 22px}
  a{display:inline-block;padding:10px 26px;border-radius:22px;background:#00a1d6;
    color:#fff;text-decoration:none;font-size:15px}
  @media (prefers-color-scheme:dark){body{background:#17181a;color:#e7e9eb}}
</style></head>
<body><div class="box">
  <h1>这一页没有打开</h1>
  <p>网络可能断开，或者页面加载失败。回到起始页重新搜索就好。</p>
  <a href="__START__">回到起始页</a>
</div></body></html>
""";
}

/// <summary>窗口位置/大小记忆。</summary>
public sealed class WindowSettings
{
    public int Left { get; set; } = int.MinValue;
    public int Top { get; set; } = int.MinValue;
    public int Width { get; set; } = 1280;
    public int Height { get; set; } = 820;
    public bool Maximized { get; set; }

    public static WindowSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
            {
                var s = JsonSerializer.Deserialize<WindowSettings>(
                    File.ReadAllText(AppPaths.SettingsFile), RuleStore.JsonOptions);
                if (s != null && s.Width >= 400 && s.Height >= 300) return s;
            }
        }
        catch (Exception ex) { Log.Warn("读取窗口设置失败：" + ex.Message); }
        return new WindowSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            File.WriteAllText(AppPaths.SettingsFile,
                JsonSerializer.Serialize(this, RuleStore.JsonOptions), new UTF8Encoding(false));
        }
        catch (Exception ex) { Log.Warn("保存窗口设置失败：" + ex.Message); }
    }
}

/// <summary>单实例控制。</summary>
public static class SingleInstance
{
    private const string MutexName = @"Local\BiliStudy.SingleInstance.v1";

    public static bool TryAcquire(out Mutex? mutex)
    {
        mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        if (!createdNew) return false;
        return true;
    }
}

/// <summary>给网页注入的守卫脚本（含配置）。</summary>
public static class GuardScript
{
    public static string BuildConfigJson(Rules rules)
    {
        var config = new
        {
            startPage = rules.StartPage,
            errorPage = rules.ErrorPage,
            css = rules.Css,
            hideTexts = rules.HideTexts,
            hideRightColumn = rules.HideRightColumn,
            guardInPageLinks = rules.GuardInPageLinks,
            blockedHosts = rules.BlockedApiHosts,
            blockedPrefixes = rules.BlockedApiPrefixes
        };
        return JsonSerializer.Serialize(config, RuleStore.JsonOptions);
    }

    public static string Build(Rules rules)
    {
        var template = AssetReader.Read("guard.js");
        return template.Replace("__BILISTUDY_CFG__", BuildConfigJson(rules));
    }
}

/// <summary>启动诊断用的轻量追踪。写到数据目录，不碰 exe 所在文件夹（避免看起来像要写系统目录）。</summary>
public static class Util
{
    private static readonly object Gate = new();
    public static void Trace(string msg)
    {
        try
        {
            lock (Gate)
            {
                var dir = Path.Combine(AppPaths.DataDir, "logs");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "startup-trace.log"),
                    $"{DateTime.Now:HH:mm:ss.fff} {msg}{Environment.NewLine}");
            }
        }
        catch { }
    }
}
