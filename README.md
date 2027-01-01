# BiliStudy

**把 B站收窄成「只搜索 + 只播放」的 Windows 桌面窗口。**

没有首页信息流、没有推荐、没有自动连播、没有视频之间的随意跳转——想换视频，只能回到搜索框重新搜；课程必需的「视频选集」和「合集」保留。界面是 B站官方网页原样，不是重新画的皮肤。

[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-0078D6)](https://github.com/longzhengming1-png/BiliStudy)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4)](https://dotnet.microsoft.com/download/dotnet/8.0)
[![WebView2](https://img.shields.io/badge/WebView2-Evergreen-00A1D6)](https://developer.microsoft.com/microsoft-edge/webview2/)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)

📄 **[工程报告（架构 / 全部功能 / 验收 / 已知限制）](docs/ENGINEERING-REPORT.md)**

---

## 截图

| 起始页：只有一个搜索框 | 搜索页：只有结果 |
|---|---|
| ![起始页](docs/screenshots/01-start.png) | ![搜索页](docs/screenshots/02-search.png) |

| 视频页：只播放 + 选集 | 合集：右侧列表，点条目跳转 |
|---|---|
| ![视频页](docs/screenshots/03-video.png) | ![合集](docs/screenshots/04-collection.png) |

---

## 特性

- **极简入口**：打开程序只有一个搜索框，没有首页、没有推荐流。
- **搜索结果干净**：无热搜、无搜索发现、无相关搜索、无广告卡、无推广卡、无横向滚动条。
- **视频页只留播放器**：右侧只保留 UP 主信息、弹幕列表、视频选集 / 合集；相关推荐、片尾推荐浮层、下一集按钮全部隐藏。
- **视频互跳受控**：默认禁止视频 → 视频；只放行「同一视频切分P」与「同一合集内的视频」。
- **合集浏览**：属于合集的视频会在右侧显示合集面板（标题、进度、全部条目、当前高亮），点条目直接换课。
- **播完即停**：捕获并拦截 `ended` 事件，不自动连播下一集。
- **四道防线**：壳层（无地址栏/标签/右键/DevTools/快捷键/新窗口/下载）、路由白名单、推荐类 API 403、页面样式隐藏。
- **规则外置**：`rules.json` 改完保存即生效（热加载），B站改版不用重新编译；版本升级自动备份。
- **自适应缩放**：任意 DPI 下把布局宽度稳定在约 1200 CSS px，4K 不留白、200% 小屏不横向滚动。
- **原生体验**：支持播放器全屏（`F`）、窗口状态记忆、独立 WebView2 用户目录（与日常浏览器隔离，登录一次长期有效）。
- **不需要管理员权限**：不写注册表、不加服务、不加开机启动。
- **1.4 MB** 框架依赖发布（需 .NET 8 桌面运行时 + WebView2 Runtime）。

---

## 快速开始

### 方式一：下载发布版

1. 安装 [.NET 8 桌面运行时（Windows Desktop Runtime x64）](https://dotnet.microsoft.com/download/dotnet/8.0) 与 [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)（Win11 通常已自带 WebView2）。
2. 从 [Releases](https://github.com/longzhengming1-png/BiliStudy/releases) 下载压缩包并解压到任意目录。
3. 双击文件夹里的 **`首次启动.cmd`**（或 `启动 BiliStudy.vbs`）：会在桌面创建 `BiliStudy` 快捷方式并启动程序。
4. 之后直接双击桌面的 **BiliStudy** 图标。

> **关于 SmartScreen**：从网上下载的 `.exe` 会被 Windows 打上「来自网络」标记，双击未签名 exe 时 SmartScreen 会拦一次。本项目的桌面快捷方式**直接指向微软签名的 `dotnet.exe`** 来加载 `BiliStudy.dll`，所以即使所有文件都带着网络标记也不会弹拦截——实测通过。发布包里也刻意不放 `BiliStudy.exe`，避免误点。
>
> 如果仍看到「Windows 已保护你的电脑」，说明点的不是桌面图标或 `首次启动.cmd`；请确认从桌面图标进入。若安全软件（360、火绒等）询问，选择「允许」即可：程序只连网、读本地文件、弹一个窗口，源码全部公开。

### 方式二：从源码构建

环境：Windows 10/11 x64、[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)。

```powershell
# 1. 发布（框架依赖，约 1.4 MB）
dotnet publish src/BiliStudy -c Release -o 发布版 --no-self-contained -p:PublishSingleFile=false

# 2. 去掉 apphost exe（避免误点被 SmartScreen 拦），带上图标 / 规则 / 启动器
powershell -ExecutionPolicy Bypass -File tools/build-and-sign.ps1

# 3. 创建桌面快捷方式（直接指向 dotnet.exe）
powershell -ExecutionPolicy Bypass -File tools/make-launcher.ps1
```

> 不想用 `tools/` 下的脚本也可以：直接 `dotnet run --project src/BiliStudy -c Release` 就能看到效果（此时没有免 SmartScreen 的快捷方式，仅用于开发）。

需要免运行时的自包含版：

```powershell
powershell -ExecutionPolicy Bypass -File tools/build-and-sign.ps1 -SelfContained   # 约 66 MB 单文件
```

### 使用

1. 第一次启动会要求扫码登录 B站（与网页版一致），**登录一次就记住**（保存在独立的 WebView2 用户目录里）。
2. 在起始页输入课程名 → 回车 → 点搜索结果进入视频。
3. 视频页右侧的「视频选集」（多P）或「合集」（多视频）可以切换下一节。
4. 关窗口即退出，没有托盘常驻、没有后台进程。

| 快捷键 | 作用 |
|---|---|
| `Alt + ←` | 返回上一页（回搜索结果） |
| `Alt + Home` / `Alt + H` | 回到起始页 |
| `F1` | 关于 / 规则说明 |
| `Alt + F4` | 退出 |

播放器自身的 `空格` 暂停、`F` 全屏、`Esc` 退出全屏、方向键快进快退都正常。

---

## 它到底拦了什么

### 1. 壳层

窗口是纯 WinForms + WebView2，没有地址栏、标签页、前进后退按钮。右键菜单、开发者工具（F12 / Ctrl+Shift+I）、浏览器快捷键（Ctrl+T / Ctrl+N / Ctrl+P / Ctrl+F）、状态栏、缩放控件全部关闭；所有新窗口 / 新标签请求一律拒绝；网页权限请求（摄像头、麦克风、通知、定位…）全部拒绝；下载全部取消。

### 2. 路由层

只放行五类地址，其余（首页、热门、排行、UP 主空间、动态、直播、消息、站外链接）一律拦回起始页：

| 允许 | 说明 |
|---|---|
| `https://bilistudy.local/*` | 本地起始页与错误页 |
| `https://search.bilibili.com/*` | 搜索结果页 |
| `https://www.bilibili.com/video/*` | 视频播放页 |
| `https://www.bilibili.com/bangumi/play/*` | 番剧 / 课程播放页 |
| `https://passport.bilibili.com/*` | 登录页 |

**视频与视频之间不能互跳**，例外只有两个：

- 同一视频里换分P（`?p=2`）——允许
- **同一个合集里的视频之间互跳**——允许

### 3. 网络层

`api.bilibili.com` 上 11 类推荐 / 热搜 / 相关视频接口直接返回 403，从数据源头断供（首页推荐流、排行榜、相关视频、搜索发现、热搜、在线人数、AI 总结等）。不拦 `view/detail`、不拦 CDN、不拦播放地址，否则播放会挂。完整列表见 [rules.default.json](src/BiliStudy/assets/rules.default.json)。

### 4. 样式层

前三层漏掉的模块用选择器和文本匹配隐藏：顶栏导航（只留 logo 与登录）、搜索页热搜 / 发现 / 相关搜索 / 广告、视频页推荐列表、片尾推荐浮层、活动卡等。播放器 `ended` 事件在捕获阶段被拦截，实现「播完即停」。

### 合集

有些课程不是拆成分P，而是拆成多个独立视频放进一个「合集」（B站 `ugc_season`）：

- 视频页右侧显示合集面板：标题、进度（如 `9/11`）、全部条目、当前高亮
- 点合集里任意一条 → 直接跳到那个视频
- 合集里每个视频自己的分P展开后同样能点
- 合集**外**的视频之间仍然禁止互跳；合集标题（指向 UP 主空间）仍然拦截
- 播完仍然不会自动播下一节

实现：页面守卫从 `window.__INITIAL_STATE__.videoData.ugc_season` 读取当前视频所属合集并上报主程序，导航白名单据此只放行「当前视频 ↔ 同一合集的视频」；页面内 `history.pushState` 的无刷新跳转同样按此判断。

---

## 配置：`rules.json`

B站改版导致选择器失效时，**不需要重新编译**：改程序目录下的 `rules.json`，保存即生效。程序第一次运行会自动生成一份；程序目录不可写时使用 `%LOCALAPPDATA%\BiliStudy\rules.json`。

```jsonc
{
  "version": 6,
  "startPage": "https://bilistudy.local/start.html",

  "allow": [                       // 路由白名单，正则匹配完整 URL
    { "pattern": "^https://bilistudy\\.local/", "kind": "always" },
    { "pattern": "^https://search\\.bilibili\\.com/", "kind": "always" },
    { "pattern": "^https://www\\.bilibili\\.com/video/", "kind": "video" },
    { "pattern": "^https://www\\.bilibili\\.com/bangumi/play/", "kind": "video" },
    { "pattern": "^https://passport\\.bilibili\\.com/", "kind": "always" }
  ],

  "blockedApiHosts": ["api.bilibili.com"],
  "blockedApiPrefixes": ["/x/web-interface/archive/related", "…"],

  "hideTexts": ["热搜", "搜索发现", "相关搜索", "…"],   // 按可见文字精确匹配隐藏
  "css": "选择器 { display: none !important } …",        // 全局注入样式

  "hideRightColumn": true,        // 保留字段，当前按精确模块隐藏
  "guardInPageLinks": true        // 拦截 pushState 造成的无刷新跳视频
}
```

- `kind`：`always` = 任何时候放行；`video` = 只允许从起始页 / 搜索页进入，视频间互跳仅限同视频分P与同合集。
- `version` 低于内置版本时，旧文件会备份为 `rules.json.bak-YYYYMMDD-HHmmss` 后自动升级；相同或更高则原样保留。
- 日志：`%LOCALAPPDATA%\BiliStudy\logs\app.log`。

**典型修法**

- 推荐又冒出来 → 先看日志里有没有 403 生效；接口变了就把新路径加进 `blockedApiPrefixes`；接口没变但页面有残留，就是选择器过期了：用系统 Edge 打开同款页面按 F12 查类名，加进 `css`。
- 搜索页出现新广告卡 → 加一条 `display:none`；带 `href*="cm.bilibili.com"` 特征的照抄现有 `:has()` 写法。
- 某个入口没被拦住 → 确认日志里有 `拦截导航`。

---

## 开发与验收

```bash
# 停旧实例 → 构建 → 带 CDP 调试端口启动（需先在 .tooling/ 放本地 .NET 8 SDK，或自行装 SDK）
bash tools/dev.sh 1600x1000 9341

# 页面查询 / 截图
node tools/cdp.mjs 9341 info
node tools/cdp.mjs 9341 eval "location.href"
node tools/cdp.mjs 9341 shot artifacts/check.png

# 自动化验收（20 项：起始页 / 搜索页 / 视频页 / 推荐接口 / 连播 / 快捷键 / 合集 …）
node tools/acceptance.mjs 9341 artifacts
```

验收输出示例（最近一次）：

```
PASS  [1] 起始页只有搜索框
PASS  [3] 搜索页无热搜/发现/相关搜索
PASS  [4a] 视频页可播放 — {"isVideoPage":true,"readyState":4,"podVisible":true,"recHidden":true,"hasRecTitle":false}
PASS  [5] 视频之间禁止互跳
PASS  [7] 推荐/热搜接口被阻断 — {"related":"BLOCKED","rcmd":"BLOCKED","trending":"BLOCKED","square":"BLOCKED","detail":200}
PASS  [8] 播完停住、不自动跳下一个 — {"paused":true,"t":2075,"dur":2075}
PASS  [10] 合集视频页显示合集列表
PASS  [10b] 点击合集条目跳转到该视频
PASS  [10c] 合集内视频之间整页跳转放行
PASS  [10d] 合集外的视频仍然禁止互跳
===== 20/20 passed =====
```

调试环境变量（仅开发/自动化用）：

| 变量 | 作用 |
|---|---|
| `BILISTUDY_DATA_DIR` | 覆盖数据目录（隔离测试） |
| `BILISTUDY_DEBUG_PORT` | 开启 CDP 远程调试端口 |
| `BILISTUDY_WINDOW` | 指定窗口尺寸，如 `1600x1000` |
| `BILISTUDY_ZOOM` | 强制缩放因子 |
| `BILISTUDY_INSTANCE_ID` | 区分单实例互斥量（并行测试） |

> 验收依赖真实 B站页面与网络：偶发网络抖动或窗口最小化可能导致个别项失败，重跑即可。

---

## 项目结构

```
BiliStudy/
├── README.md
├── LICENSE                         MIT
├── docs/
│   ├── ENGINEERING-REPORT.md       工程报告（架构、全部功能、验收、限制）
│   └── screenshots/                起始页 / 搜索页 / 视频页 / 合集页
├── src/BiliStudy/                  源码（.NET 8 WinForms + WebView2）
│   ├── Program.cs                  入口：单实例、自解锁、宿主控制台隐藏、强制显示窗口
│   ├── MainForm.cs                 主窗口：WebView2、导航拦截、API 阻断、缩放、全屏、规则热加载
│   ├── Core.cs                     规则 / 规则存储 / 守卫脚本配置 / 路径 / 日志 / 窗口设置
│   ├── NavPolicy.cs                URL 分类与放行判定（含合集）
│   ├── AppIcon.cs  AboutForm.cs    图标加载 / F1 关于
│   ├── BiliStudy.csproj  app.manifest  app.ico  build.cmd
│   └── assets/
│       ├── start.html              起始页（只有一个搜索框）
│       ├── guard.js                页面守卫（隐藏 / 连播 / history / 合集 / 热更新）
│       └── rules.default.json      默认规则
└── tools/
    ├── acceptance.mjs  cdp.mjs     自动化验收 / CDP 小工具
    ├── build-and-sign.ps1          构建 + 发布 + 可选签名
    ├── make-launcher.ps1           创建桌面快捷方式（指向 dotnet.exe）
    ├── create-signing-cert.ps1  trust-signing-cert.ps1   可选自签证书
    ├── dev.sh                      开发循环
    └── launcher/                   备用启动器 vbs 与图标
```

**技术栈**：.NET 8 · WinForms · Microsoft.Web.WebView2 · 原生 JS 守卫脚本 · Node.js（仅验收脚本）· PowerShell（仅发布脚本）。详细设计见 [工程报告](docs/ENGINEERING-REPORT.md)。

---

## 已知限制

- **B站大改版时 CSS 会失效**：路由层与网络层仍然有效，改 `rules.json` 即可。
- **番剧区**：`bangumi/play` 已放行，但番剧页的追番/推荐模块只做了通用隐藏，多集暂未按「同季」放行。
- **登录态依赖 WebView2 cookie**：换机器、重装、删除 `%LOCALAPPDATA%\BiliStudy` 需重新扫码；1080P 需登录（B站规则）。
- **仅 Windows x64**；需要 .NET 8 桌面运行时与 WebView2 Runtime。
- 任务管理器里进程名显示为 `dotnet`（dotnet 宿主方案的副作用；窗口图标与标题正常）。
- 合集标题链接（跳 UP 主空间）保持拦截，合集列表在右侧面板查看。
- 不拦手机端；不防主动搜索不想学的科目——意志力问题不在工程范围内。

---

## 合规声明

- 仅用于个人本地学习，不下载、不转存、不传播任何视频内容。
- 不绕过 B站的登录、付费、DRM 或地区限制。
- 所有页面内容仍从 B站官方服务器实时加载，程序只是限制了入口与展示。
- 只修改自己电脑上的浏览器外壳与本地请求过滤，不修改 B站服务端，也不修改视频文件。
- 本项目与哔哩哔哩（Bilibili）官方无关；相关商标归其所有者。

---

## License

[MIT](LICENSE)
