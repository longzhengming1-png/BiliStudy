using System.Drawing;
using System.Reflection;

namespace BiliStudy;

/// <summary>应用图标。从嵌入资源加载，这样即使通过 dotnet.exe 宿主启动（进程是 dotnet.exe）也能显示正确图标。</summary>
internal static class AppIcon
{
    public static Icon Load()
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("BiliStudy.assets.app.ico");
            if (stream != null)
            {
                // 取最大尺寸那一帧
                var icon = new Icon(stream, new Size(256, 256));
                return icon;
            }
        }
        catch { }

        try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath)!; }
        catch { return SystemIcons.Application; }
    }
}
