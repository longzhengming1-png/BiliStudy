using System.Text.RegularExpressions;

namespace BiliStudy;

/// <summary>顶层导航放行判定。</summary>
public static class NavPolicy
{
    private static readonly Regex VideoIdRegex =
        new(@"bilibili\.com/video/(BV[0-9A-Za-z]{10}|av\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex BangumiIdRegex =
        new(@"bilibili\.com/bangumi/play/(ep\d+|ss\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public enum PageKind { Start, Search, Video, Other }

    public static string? VideoId(string? url)
    {
        if (string.IsNullOrEmpty(url)) return null;
        var m = VideoIdRegex.Match(url);
        if (m.Success) return m.Groups[1].Value.ToUpperInvariant();
        var b = BangumiIdRegex.Match(url);
        if (b.Success) return b.Groups[1].Value.ToUpperInvariant();
        return null;
    }

    public static PageKind Classify(Rules rules, string? url)
    {
        if (string.IsNullOrEmpty(url)) return PageKind.Start;
        if (url.StartsWith("https://bilistudy.local/", StringComparison.OrdinalIgnoreCase)) return PageKind.Start;
        if (url.StartsWith("https://search.bilibili.com/", StringComparison.OrdinalIgnoreCase)) return PageKind.Search;
        if (VideoId(url) != null) return PageKind.Video;
        return PageKind.Other;
    }

    /// <summary>是否放行一次顶层导航。</summary>
    /// <param name="collectionBvs">当前视频所属合集里的全部视频 id（来自页面侧上报）。
    /// 同一合集内的视频之间允许互跳，其余视频之间仍然禁止。</param>
    public static bool IsAllowed(Rules rules, string? currentUrl, string targetUrl,
        IReadOnlySet<string>? collectionBvs = null)
    {
        if (string.IsNullOrWhiteSpace(targetUrl)) return false;

        // WebView2 初始化、页面内部使用的特殊 scheme
        if (targetUrl.StartsWith("about:", StringComparison.OrdinalIgnoreCase)) return true;
        if (targetUrl.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return true;
        if (targetUrl.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)) return true;

        AllowRule? matchedRule = null;
        foreach (var pair in rules.CompiledAllow)
        {
            if (pair.Regex.IsMatch(targetUrl)) { matchedRule = pair.Rule; break; }
        }
        if (matchedRule == null) return false;

        var kind = (matchedRule.Kind ?? "always").Trim().ToLowerInvariant();
        if (kind == "always") return true;

        var current = Classify(rules, currentUrl);

        if (kind == "search")
            return current == PageKind.Start || current == PageKind.Search;

        if (kind == "video")
        {
            var targetId = VideoId(targetUrl);
            var currentId = VideoId(currentUrl);
            if (targetId != null && currentId != null)
            {
                // 同一视频内部切换分P / 剧集：放行
                if (targetId == currentId) return true;

                // 同一合集（B站 ugc_season）内的视频之间：放行
                if (collectionBvs != null
                    && collectionBvs.Contains(currentId)
                    && collectionBvs.Contains(targetId))
                    return true;

                // 其余视频之间一律禁止互跳
                return false;
            }

            // 只允许从起始页 / 搜索结果页进入视频
            return current == PageKind.Start || current == PageKind.Search;
        }

        return false;
    }
}
