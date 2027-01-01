using System.Text.Json;

namespace BiliStudy;

/// <summary>简单说明对话框（F1 打开），讲清楚这个程序在拦什么。</summary>
internal sealed class AboutForm : Form
{
    public AboutForm()
    {
        Text = "关于 BiliStudy";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(560, 420);
        Font = new Font("Microsoft YaHei UI", 9.5f);
        BackColor = Color.FromArgb(246, 247, 248);

        var title = new Label
        {
            Text = "BiliStudy",
            Font = new Font("Microsoft YaHei UI", 16f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0, 161, 214),
            AutoSize = true,
            Location = new Point(28, 24)
        };
        Controls.Add(title);

        var sub = new Label
        {
            Text = "只保留搜索与播放的 B站窗口",
            AutoSize = true,
            ForeColor = Color.FromArgb(120, 124, 130),
            Location = new Point(30, 62)
        };
        Controls.Add(sub);

        var body = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = BackColor,
            ScrollBars = ScrollBars.Vertical,
            Location = new Point(30, 96),
            Size = new Size(500, 250),
            Text = string.Join(Environment.NewLine, new[]
            {
                "这个程序在拦什么：",
                "",
                "1. 壳层：没有地址栏、标签页、右键菜单和开发者工具，所有新窗口请求被拒绝。",
                "2. 路由层：只放行起始页、搜索结果页、视频播放页、登录页；其余地址一律回到起始页。",
                "   视频与视频之间不能互跳，想换视频只能从起始页重新搜索。",
                "3. 网络层：推荐、热搜、排行、相关视频这些接口被直接阻断。",
                "4. 样式层：前三层漏掉的模板块被隐藏。",
                "",
                "快捷键：",
                "    Alt + ←      返回上一页",
                "    Alt + Home   回到起始页",
                "    F1           这个说明",
                "    Alt + F4     退出",
                "",
                "规则文件：程序目录下的 rules.json，改完保存即时生效，不用重装。",
                "出问题时先看日志：%LOCALAPPDATA%\\BiliStudy\\logs\\app.log"
            })
        };
        Controls.Add(body);

        var ok = new Button
        {
            Text = "知道了",
            DialogResult = DialogResult.OK,
            Location = new Point(430, 366),
            Size = new Size(100, 32),
            FlatStyle = FlatStyle.System
        };
        Controls.Add(ok);
        AcceptButton = ok;
        CancelButton = ok;
    }
}
