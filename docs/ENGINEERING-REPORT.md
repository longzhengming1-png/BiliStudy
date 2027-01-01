# BiliStudy 工程报告

> 把 B站收窄成「只搜索 + 只播放」的 Windows 桌面窗口

| 项目 | 内容 |
|---|---|
| 项目名 | BiliStudy |
| 版本 | v1.0.0 |
| 报告日期 | 2027-01-01 |
| 平台 | Windows 10 / 11 x64 |
| 技术栈 | C# · .NET 8 · WinForms · WebView2（Microsoft Edge Chromium） |
| 许可证 | MIT |
| 源码规模 | 约 2,500 行（C# 约 1,400 行，页面守卫 JS 约 420 行，验收/工具脚本约 450 行，规则与起始页约 110 行） |

---

## 1. 摘要

BiliStudy 是一个**只保留搜索与播放**的 B站桌面客户端外壳。它不重写 B站界面，而是用 WebView2 加载 B站官方网页，再通过四道互相独立的防线把「信息流 / 推荐 / 自动连播 / 视频互跳」剥离掉：

1. **壳层**：无地址栏、无标签页、无右键菜单、无开发者工具、无浏览器快捷键、禁止新窗口与下载。
2. **路由层**：只放行起始页、搜索页、视频页、番剧播放页、登录页；其余任何地址一律拦回起始页。视频之间禁止互跳，例外只有「同一视频切分P」和「同一合集内的视频」。
3. **网络层**：对 `api.bilibili.com` 上的 11 类推荐/热搜/相关视频接口直接返回 403，从数据源头断供。
4. **样式层**：注入守卫脚本，按 CSS 选择器与可见文本隐藏前三层漏掉的推荐块、热搜、广告、顶栏导航、片尾推荐浮层，并拦截播放器的 `ended` 事件实现「播完即停」。

在四道防线之上，项目还提供：**合集浏览与合集内跳转**、**规则外置热加载**（改 `rules.json` 无需重新编译）、**自适应缩放**（任意 DPI 下布局稳定在约 1200 CSS px）、**全屏播放**、**窗口状态记忆**、**单实例**、**独立 WebView2 用户目录**（与日常浏览器隔离）、以及一套可重复执行的 **CDP 自动化验收**（20 项检查，当前 20/20 通过）。

发布形态为 **1.4 MB 框架依赖版**（需 .NET 8 桌面运行时 + WebView2 Runtime），通过「桌面快捷方式直接指向微软签名的 `dotnet.exe` 加载 `BiliStudy.dll`」的方式规避 Windows SmartScreen 对未签名下载文件的拦截，全程不需要管理员权限。

---

## 2. 背景与目标

### 2.1 问题

B站网页端为「停留时长」而设计：首页信息流、相关推荐、自动连播、视频间互跳、热搜、广告……用户本来只想看一门课，结果被推荐带偏。已有的「专注模式」浏览器插件大多只隐藏部分 DOM，刷新或改版即失效，且无法阻止新标签页和地址栏逃逸。

### 2.2 目标

- 打开程序**只有一个搜索框**；除搜索框外没有任何可浏览的入口。
- 搜索结果页只保留结果列表，去掉热搜、搜索发现、相关搜索、广告与推广。
- 视频页**只播放**，保留课程必需的「视频选集」（多P）与「合集」（多视频）作为换课入口。
- 除「同一视频分P」「同一合集内视频」外，**视频之间不能互跳**。
- 播完**不自动连播**下一集，片尾推荐浮层不出现。
- **保留 B站官方界面原样**，不重画 UI——降低维护成本，也不改变用户熟悉的学习页面。
- 不下载、不转存、不破解；所有内容仍从 B站官方服务器实时加载。
- 普通用户权限即可运行；规则可外置修改，B站改版时不必重新编译。

### 2.3 非目标

- 不做跨平台（仅 Windows x64；WebView2 与 WinForms 均为 Windows 技术）。
- 不绕过登录、付费、DRM、地区限制。
- 不做多账号、同步、云收藏。
- 不防「用户主动搜索不想学的科目」——正如项目最初的需求讨论所言，意志力问题不在工程范围内。

---

## 3. 总体架构

### 3.1 分层

```
┌──────────────────────────────────────────────────────────────────────┐
│  Windows 桌面（WinForms 窗口，无边框装饰之外的任何浏览器 UI）          │
│                                                                      │
│  ┌────────────────────────────────────────────────────────────────┐  │
│  │  MainForm（WebView2 宿主）                                      │  │
│  │  · 窗口/全屏/缩放/单实例/规则热加载/消息处理                     │  │
│  │                                                                │  │
│  │  ┌──────────────────── WebView2（Chromium）──────────────────┐  │  │
│  │  │  第 1 层 壳层设置：右键/DevTools/快捷键/权限/下载/新窗口    │  │  │
│  │  │  第 2 层 路由：NavigationStarting → NavPolicy.IsAllowed    │  │  │
│  │  │  第 3 层 网络：WebResourceRequested → 403（推荐类 API）     │  │  │
│  │  │  第 4 层 页面：guard.js 注入（CSS/文本隐藏/连播/history）  │  │  │
│  │  │  页面内容：B站官方页面（www / search / passport）          │  │  │
│  │  │  本地页：https://bilistudy.local/{start,error}.html        │  │  │
│  │  └────────────────────────────────────────────────────────────┘  │  │
│  └────────────────────────────────────────────────────────────────┘  │
│                                                                      │
│  Core：Rules / RuleStore / GuardScript / AppPaths / Log / WindowSettings │
│  NavPolicy：URL 分类 + 放行判定                                        │
└──────────────────────────────────────────────────────────────────────┘
```

### 3.2 启动流程

```
双击桌面 BiliStudy 图标（快捷方式 → dotnet.exe "发布版\BiliStudy.dll"）
   │
   ├─ Program.Main
   │    ├─ TryUnblockSelf()          删除 exe / dll / rules.json 的 Zone.Identifier
   │    ├─ 单实例互斥量 Local\BiliStudy.SingleInstance.v1（可被 BILISTUDY_INSTANCE_ID 区分）
   │    │     └─ 已有实例 → 激活已有窗口（提权实例占锁时给出明确提示）
   │    ├─ HideHostConsole()         隐藏 dotnet 宿主可能带出的控制台
   │    └─ MainForm.Show() → ForceShowWindow() → Application.Run
   │
   └─ MainForm.InitializeAsync
        ├─ 准备数据目录（%LOCALAPPDATA%\BiliStudy）与 web 资源
        ├─ RuleStore.LoadOrDefault(rules.json)（版本低于内置则备份后升级）
        ├─ CoreWebView2Environment.CreateAsync（独立用户目录 + 启动参数）
        ├─ ConfigureCore()
        │    ├─ SetVirtualHostNameToFolderMapping("bilistudy.local", web)
        │    ├─ Settings：关右键/DevTools/状态栏/快捷键/缩放/自动填充…
        │    ├─ NavigationStarting / NavigationCompleted / NewWindowRequested
        │    ├─ WebResourceRequested（推荐类 API 403）
        │    ├─ AddScriptToExecuteOnDocumentCreatedAsync(guard.js)
        │    └─ ApplyAdaptiveZoom()
        └─ Navigate("https://bilistudy.local/start.html")
```

### 3.3 一次视频跳转的判定流程

```
用户点击链接
   │
   ├─ 若是 history.pushState / replaceState（SPA 无刷新跳转）
   │     → guard.js 包装函数：解析当前/目标视频 id
   │        · 相同 id → 放行
   │        · 都在当前合集内 → 放行
   │        · 否则 → location.replace(startPage)
   │     → 700ms 轮询兜底：地址变了但绕过包装时再判一次
   │
   └─ 若是顶层导航
         → WebView2 NavigationStarting
              → NavPolicy.IsAllowed(rules, current, target, collectionBvs)
                   · about:/data:/blob: → 放行
                   · 命中 allow 正则？否则 → 拦截 + 回起始页
                   · kind=always → 放行
                   · kind=video：
                       目标与当前都是视频 id：
                          相同 → 放行（分P/剧集）
                          都在 collectionBvs 中 → 放行（同合集）
                          否则 → 拦截
                       否则：当前是起始页或搜索页 → 放行，其余拦截
```

---

## 4. 模块清单

| 文件 | 行数 | 职责 |
|---|---:|---|
| `src/BiliStudy/Program.cs` | 223 | 入口：自解锁、单实例、隐藏宿主控制台、强制显示窗口、异常兜底 |
| `src/BiliStudy/MainForm.cs` | 602 | 主窗口：WebView2 初始化与全部事件、导航拦截、API 阻断、缩放、全屏、窗口状态、规则监听、JSON 消息处理 |
| `src/BiliStudy/Core.cs` | 414 | `Rules` / `RuleStore`（版本升级、备份）/ `GuardScript`（配置注入）/ `AppPaths`（数据目录三级兜底）/ `Log` / `WindowSettings` / `Util.Trace` |
| `src/BiliStudy/NavPolicy.cs` | 87 | URL 分类（Start/Search/Video/Other）、视频 id 提取、`IsAllowed` 放行判定 |
| `src/BiliStudy/AppIcon.cs` | 27 | 从嵌入资源加载应用图标（`dotnet` 宿主下 `Application.ExecutablePath` 不可用） |
| `src/BiliStudy/AboutForm.cs` | 82 | F1「关于」对话框：规则摘要、快捷键、合规说明 |
| `src/BiliStudy/assets/guard.js` | 419 | 页面守卫：CSS 注入、文本隐藏、右栏清理、顶栏裁剪、广告隐藏、连播拦截、history 守卫、合集识别与上报、快捷键、热更新 |
| `src/BiliStudy/assets/start.html` | 62 | 本地起始页：一个搜索框 + 一个按钮，无任何链接；表单提交到 `search.bilibili.com/all` |
| `src/BiliStudy/assets/rules.default.json` | 50 | 内置默认规则（version 6）：allow / blockedApiPrefixes / hideTexts / css |
| `src/BiliStudy/app.manifest` | — | `asInvoker`（不请求管理员）、PerMonitorV2 DPI |
| `tools/acceptance.mjs` | 250 | CDP 自动化验收：20 项检查，写 `artifacts/acceptance-report.json` |
| `tools/cdp.mjs` | 93 | CDP 小工具：`info / eval / nav / wait / shot / targets` |
| `tools/build-and-sign.ps1` | 67 | 构建 + 发布 + 可选签名 + 组装发布版 |
| `tools/make-launcher.ps1` | 21 | 创建桌面快捷方式（直接指向 `dotnet.exe`） |
| `tools/create-signing-cert.ps1` / `trust-signing-cert.ps1` | 33 / 47 | 可选：自签代码签名证书与信任安装 |
| `tools/dev.sh` | 37 | 开发循环：停旧实例 → 构建 → 带 CDP 端口启动 |
| `tools/launcher/BiliStudy.vbs`（兼容别名 `启动 BiliStudy.vbs`） | — | 备用启动器 + 桌面快捷方式自愈（GBK 编码） |

---

## 5. 功能清单

### 5.1 壳层与窗口

| 功能 | 实现 | 说明 |
|---|---|---|
| 无地址栏 / 标签页 / 前进后退 | 纯 WinForms 窗口 + 仅 `WebView2` 控件 Dock=Fill | 窗口里没有任何浏览器 chrome |
| 禁用右键菜单 | `AreDefaultContextMenusEnabled = false` | 挡掉「在新窗口打开」「检查」 |
| 禁用开发者工具 | `AreDevToolsEnabled = false` | F12 / Ctrl+Shift+I 无效 |
| 禁用浏览器快捷键 | `AreBrowserAcceleratorKeysEnabled = false` | Ctrl+T / Ctrl+N / Ctrl+P / Ctrl+F 失效；播放器自身的空格、F、方向键不受影响 |
| 禁用状态栏 / 缩放控件 / 滑动导航 / 自动填充 / 密码保存 / 手势缩放 | 对应 `CoreWebView2Settings` 属性全部置 false | — |
| 拒绝网页权限申请 | `PermissionRequested` → `Deny` | 麦克风、摄像头、通知、地理位置等 |
| 禁止下载 | `DownloadStarting` → `Cancel = true` | 防「下载整站」当逃逸口 |
| 拒绝新窗口 / 新标签 | `NewWindowRequested` → `Handled = true`；若目标在允许范围内则在主窗口内打开 | 覆盖 `target=_blank` 与 `window.open` |
| 禁止中键开新窗口 | `guard.js` 捕获阶段 `mousedown`(button 1) / `auxclick` `preventDefault` | — |
| 全屏播放 | `ContainsFullScreenElementChanged` → 无边框 + 屏幕工作区 + TopMost；退出时恢复原 bounds/边框/最大化状态 | 播放器全屏按钮与 `F` 键正常 |
| 自适应缩放 | `ZoomFactor = clamp(cssWidth / 1200, 0.40, 1.0)`，`cssWidth = ClientSize.Width / (DeviceDpi/96)` | 布局宽度稳定在约 1200 CSS px：4K 不留白，200% 缩放小屏不横向滚动；可用 `BILISTUDY_ZOOM` 覆盖 |
| 窗口状态记忆 | `%LOCALAPPDATA%\BiliStudy\settings.json`：Left/Top/Width/Height/Maximized | 关闭时保存，启动时校验是否仍在屏幕内 |
| 最小尺寸 | 900×600（默认按工作区 94%，宽不小于 1100 DIP） | 可用 `BILISTUDY_WINDOW=WxH` 覆盖（验收用） |
| 单实例 | 命名互斥量 `Local\BiliStudy.SingleInstance.v1`；重复启动时激活已有窗口 | 捕获提权实例占锁的 `UnauthorizedAccessException`，给出明确提示而非静默退出 |
| 应用图标 | 嵌入 `app.ico`（`BiliStudy.assets.app.ico`），`AppIcon.Load()` 从资源加载 | `dotnet` 宿主下进程名是 `dotnet`，但窗口图标、任务栏图标正确 |
| 高 DPI | `HighDpiMode.PerMonitorV2` + 尺寸按 `DeviceDpi/96` 换算 | — |
| 关闭即退出 | 无托盘、无后台进程、无开机启动、无服务 | — |
| 异常兜底 | `UnhandledException` / `ThreadException` → 写日志 + 弹窗 | — |

### 5.2 起始页

`https://bilistudy.local/start.html`（经 `SetVirtualHostNameToFolderMapping` 映射到数据目录 `web/`）。

- 页面只有一个 `<input type=search>` 和一个「搜索」按钮；**0 个链接**（验收项 1）。
- 表单 `GET https://search.bilibili.com/all?keyword=…`，回车或点按钮进入搜索页。
- 深色模式跟随系统；自动聚焦；无历史、无推荐、无任何可点击内容。

### 5.3 路由白名单（NavPolicy）

**默认拒绝**：`allow` 里没有命中任何正则的 URL 一律拦截，`e.Cancel = true` 并回到起始页。

| 规则（正则） | kind | 说明 |
|---|---|---|
| `^https://bilistudy\.local/` | always | 本地起始页 / 错误页 |
| `^https://passport\.bilibili\.com/` | always | 扫码/密码登录 |
| `^https://search\.bilibili\.com/` | always | 搜索结果页（视频页按 Alt+← 退回搜索也要用） |
| `^https://www\.bilibili\.com/video/` | video | 视频播放页 |
| `^https://www\.bilibili\.com/bangumi/play/` | video | 番剧 / 课程播放页 |

`video` 的判定逻辑（`NavPolicy.IsAllowed`）：

```
目标 id = 从 URL 提取 BVxxxxxxxxxx / avNNN / epNNN / ssNNN
当前 id = 从 _lastAllowedUrl 提取

if 目标 id 与当前 id 都存在:
    if 目标 id == 当前 id:            return true   # 同视频切分P / 同剧集
    if 当前 id ∈ collectionBvs
       and 目标 id ∈ collectionBvs:   return true   # 同一合集
    return false                                     # 其余视频间互跳一律禁止
return 当前页面是 Start 或 Search                      # 只允许从起始页/搜索页进入视频
```

- `_lastAllowedUrl` 记录最近一次被放行的 URL，作为下一次判定的「当前页」。
- 离开视频页（目标不是视频）时清空 `collectionBvs`。
- 被拦截的导航写入 `app.log`：`拦截导航：<当前> -> <目标>`，随后 `回到起始页（blocked-navigation）`。
- 额外放行 `about:` / `data:` / `blob:`（WebView2 内部与 blob 视频源需要）。
- 页面加载失败（非我们主动 Cancel 的 `OperationCanceled`）也会回起始页，并记录 `页面加载失败`。

### 5.4 网络层：推荐类接口断供

`WebResourceRequested` 过滤 `*://*.bilibili.com/*`，命中 `blockedApiHosts`（`api.bilibili.com`）且路径以 `blockedApiPrefixes` 之一开头时，返回 `403 Blocked` 与 JSON `{"code":-404,"message":"blocked"}`。

当前阻断的 11 个前缀：

| 前缀 | 对应模块 |
|---|---|
| `/x/web-interface/wbi/index/top/feed/rcmd` | 首页推荐流（wbi） |
| `/x/web-interface/index/top/feed/rcmd` | 首页推荐流（旧） |
| `/x/web-interface/ranking/` | 排行榜 |
| `/x/web-interface/archive/related` | 相关视频 |
| `/x/web-interface/wbi/archive/related` | 相关视频（wbi） |
| `/x/web-interface/wbi/search/square` | 搜索发现 |
| `/x/web-interface/wbi/search/default` | 搜索默认词 |
| `/x/v2/search/trending/` | 热搜 |
| `/x/web-interface/online` | 在线人数 |
| `/x/web-interface/view/detail/share` | 分享卡片 |
| `/x/web-interface/view/conclusion/get` | AI 视频总结 |

**刻意不拦**：`/x/web-interface/view/detail`（视频页主体依赖）、`/x/web-interface/view`（详情/合集信息）、所有 CDN（`*.bilivideo.com` 等）、图片域名、登录与播放地址——否则播放会挂。

### 5.5 页面守卫（guard.js）

通过 `AddScriptToExecuteOnDocumentCreatedAsync` 注入，在每个页面 DOM 就绪前生效；带 `window.__BILISTUDY__` 防重复。调度器 `sweep()` 由 `MutationObserver`、首屏 20×400ms 轮询、`resize` 触发；**rAF + 150ms `setTimeout` 双保险**（窗口最小化/被遮挡时 rAF 不触发）。

| 功能 | 函数 | 说明 |
|---|---|---|
| 全局 CSS 兜底 | `applyCss()` | 把 `rules.css` 写入 `<style id="bilistudy-style">`；含隐藏片尾推荐/下一集/自动连播按钮、`overflow-x:hidden`、广告与推广卡隐藏 |
| 按文本隐藏 | `hideByText()` | 对 `div/section/aside/h2-h4/span/em/strong/a/li/header` 取规范化文本，与 `hideTexts` 精确匹配（长度≤24、子元素≤3），向上找有面积的区块隐藏。抗改版 |
| 右栏清理 | `hideRecommendBlocks()` | 先移除已知推荐模块选择器；再在 `.right-container-inner` 里把「像推荐」的大块隐藏；**保护所有 `.video-pod` / `.video-pod-above-modules`**（视频选集、合集、弹幕列表） |
| 顶栏裁剪 | `trimHeader()` | 隐藏 `.left-entry__item` 导航（保留 logo）；右侧只留登录/头像；隐藏顶栏搜索框 |
| 广告隐藏 | `hideAds()` | `.ad-report`、`.strip-ad`、`.left-banner`、活动卡等；文本含「广告」的卡片整张隐藏 |
| 连播拦截 | `killAutoplay()` | 隐藏片尾浮层/下一集/自动连播按钮；自动连播处于开启态时点击关闭；**捕获阶段** `ended` 事件 `stopImmediatePropagation()` + `pause()`，播放器收不到「播完」通知 |
| history 守卫 | `installHistoryGuard()` | 包装 `pushState` / `replaceState`：视频间跳转若不在同一合集则 `location.replace(startPage)`；700ms 轮询兜底（含 SPA 路由变化） |
| 合集识别与上报 | `collectionInfo()` / `reportCollection()` | 从 `__INITIAL_STATE__.videoData.ugc_season`（DOM 兜底：`.video-pod__item[data-key^="BV"]`）读出合集全部 bvid；经 `chrome.webview.postMessage(JSON)` 上报主程序；签名去重，避免重复发送 |
| 快捷键 | `installHotkeys()` | `Alt+←` 后退、`Alt+Home`/`Alt+H` 回起始页、`F1` 关于（postMessage 或页内提示） |
| 阻止中键 | `blockNewWindowClicks()` | 中键 `mousedown` / `auxclick` 阻止默认 |
| 热更新 | `state.updateConfig(json)` | 收到新规则后清除隐藏标记、重扫 |
| 自动播放属性 | （页面侧） | 播放器 `autoplay` 由 B站自身逻辑控制；程序不主动播放，播完即停 |

**右栏清理的坑（已修）**：`querySelector('.video-pod, .video-pod-above-modules')` 只会返回第一个匹配——「弹幕列表」也带 `video-pod-above-modules` 且排在前面，导致真正的合集 `.video-pod` 没被保护、被当成推荐隐藏。现改为取全部集合、按「包含或被包含」关系判断。

### 5.6 合集（B站 `ugc_season`）

有些课程不是拆成分P，而是拆成多个独立视频放进一个「合集」。

| 功能 | 实现 |
|---|---|
| 合集面板可见 | 右栏 `.video-pod`（标题、`（n/N）` 进度、播放量、简介、订阅按钮、视频列表）不再被误隐藏 |
| 合集内跳转 | 点条目 → B站 Vue 处理器触发 `history.pushState` → guard 判定「目标 id ∈ 当前合集」→ 放行；主程序通过 `reportCollection` 更新 `collectionBvs` |
| 整页导航同合集 | `NavPolicy.IsAllowed` 用 `collectionBvs` 放行 |
| 合集外仍拦截 | 不在集合内的目标 → 回起始页（验收 10d） |
| 当前视频高亮 | B站原生样式，无需处理 |
| 多P子项 | 合集里每个视频自身展开的分P列表同样可点（同一 BV，天然放行） |
| 播完不自动跳 | `ended` 捕获仍生效（实测合集视频 `t=dur paused=true`，URL 不变） |
| 主程序侧 | `MainForm._collectionBvs`（`HashSet<string>`，忽略大小写）；`HandleJsonMessage` 只接受与当前 `_web.Source` 视频 id 一致的上报；`GoStart` / 离开视频页时清空 |

**不放行**：合集标题链接指向 `space.bilibili.com/<uid>/channel/collectiondetail?sid=…`（实际重定向到 UP 主空间 `/lists`，能看到该 UP 的全部合集与投稿）——那是 UP 主空间页面，不在「只看合集」范围内。

### 5.7 规则系统

`rules.json` 外置，优先读取程序目录；程序目录不可写时退回 `%LOCALAPPDATA%\BiliStudy\rules.json`。

- 首次运行自动生成默认规则（内嵌 `rules.default.json`）。
- 版本升级：现有文件 `version` 低于内置版本时，备份为 `rules.json.bak-YYYYMMDD-HHmmss` 后写入新默认值；相同或更高则原样保留（尊重用户修改）。
- 热加载：`FileSystemWatcher` 监听 `rules.json`，400ms 防抖后重新加载并把新配置推给页面（`updateConfig`）；失败保留旧规则并写日志。
- 字段：

| 字段 | 说明 |
|---|---|
| `version` | 规则版本，用于自动升级判断 |
| `startPage` / `errorPage` | 起始页 / 错误页 URL |
| `allow[]` | `{ pattern, kind }` 路由白名单，正则匹配完整 URL；`kind` = `always` / `video` |
| `blockedApiHosts[]` | 要阻断的接口域名 |
| `blockedApiPrefixes[]` | 要阻断的接口路径前缀 |
| `hideTexts[]` | 按可见文本精确匹配隐藏的标题/文案 |
| `css` | 全局注入的兜底样式 |
| `hideRightColumn` | 保留字段（当前版本按精确模块隐藏） |
| `guardInPageLinks` | 是否拦截 `pushState` 造成的无刷新跳视频 |

### 5.8 数据目录与日志

| 路径 | 内容 |
|---|---|
| `%LOCALAPPDATA%\BiliStudy\` | 数据目录（可用 `BILISTUDY_DATA_DIR` 覆盖） |
| `…\WebView2\` | 独立 WebView2 用户数据（cookie / 缓存 / 登录态），与日常 Edge 完全隔离 |
| `…\web\start.html`、`error.html` | 本地页面（启动时从嵌入资源释放） |
| `…\settings.json` | 窗口位置/尺寸/最大化 |
| `…\logs\app.log` | 运行日志（1 MB 轮转）：拦截记录、缩放、规则热加载、合集识别、异常 |
| `…\logs\startup-trace.log` | 启动诊断追踪：`enter main` → `mutex` → `creating form` → `init` → `rules ok` → `env ok` → `webview ok` → `navigate start` |
| 程序目录 `rules.json` | 规则（优先） |
| 程序目录 `rules.json.bak-*` | 规则升级时的自动备份 |

数据目录三级兜底：`BILISTUDY_DATA_DIR` → `%LOCALAPPDATA%\BiliStudy` → 程序目录便携模式 → `%TEMP%`。

### 5.9 发布与启动

**为什么双击 exe 会被 SmartScreen 拦**：从浏览器/聊天/压缩包得到的文件带 `Zone.Identifier`（「来自网络」标记），未签名程序被双击时 SmartScreen 会拦一次；这是 Windows 的既定行为，不是程序问题。

**解决思路**：让被双击的可执行文件变成**微软签名的系统程序**。

```
桌面 BiliStudy.lnk
   └→ C:\Program Files\dotnet\dotnet.exe   （微软签名，永远放行）
        └ 参数 "…\发布版\BiliStudy.dll"     （作为数据被加载，不做签名检查）
```

- 发布版**不包含** `BiliStudy.exe`（apphost）——避免误点它再次触发拦截；程序本体是 `BiliStudy.dll`。
- `BiliStudy.vbs`（GBK）为备用启动器：`wscript.exe` → `dotnet.exe`；同时自愈桌面快捷方式（直接指向 `dotnet.exe`）。为兼容旧快捷方式，同时保留一个同内容的 `启动 BiliStudy.vbs`。`首次启动.cmd`（纯 ASCII，任意代码页可用）负责去标记、建快捷方式并启动。
- 部分安全软件会删除「指向 `wscript.exe` 的快捷方式」，所以桌面图标直接指向 `dotnet.exe`，不经过 wscript。
- 框架依赖发布：约 1.4 MB（含 WebView2 托管 DLL、`WebView2Loader.dll`、`app.ico`、`rules.json`、`BiliStudy.vbs`、`首次启动.cmd`）；需要 .NET 8 桌面运行时（Windows Desktop Runtime 8.x）与 WebView2 Runtime。
- 可选自包含：`tools/build-and-sign.ps1 -SelfContained` 产出约 66 MB 单文件（免运行时，但仍会被 SmartScreen 拦）。
- 可选自签代码签名：`tools/create-signing-cert.ps1`（CurrentUser\My）→ `tools/trust-signing-cert.ps1`（需一次管理员）→ `tools/build-and-sign.ps1 -TrustCert`。**默认不签**：未受信任的自签证书会显示「无效签名」，比未签名更糟。
- 程序每次启动 `TryUnblockSelf()` 删除 `exe` / `dll` / `rules.json` 上的 `Zone.Identifier`（基于 `AppContext.BaseDirectory`，因为 dotnet 宿主下 `ProcessPath` 是 `dotnet.exe`）。
- manifest 为 `asInvoker`，不请求管理员；只写 `%LOCALAPPDATA%\BiliStudy`，不写注册表、不加服务、不加开机启动。

### 5.10 其它

- **错误页**：`https://bilistudy.local/error.html` 由程序生成（`ErrorPageMarkup`），加载失败或规则异常时的兜底页。
- **关于对话框（F1）**：规则摘要（允许域名、阻断接口数）、快捷键、合规说明。
- **可访问的调试开关**（仅环境变量）：见附录 C。

---

## 6. 关键设计决策

| 决策 | 选择 | 理由 |
|---|---|---|
| 外壳技术 | .NET 8 WinForms + WebView2 | 体积极小（1.4 MB）、启动快；WebView2 与系统 Edge 同源、兼容 B站页面；比 Electron 省内存、无需打包 Chromium |
| 界面 | 直接加载 B站官方页面 | 用户明确偏好「原装的界面」；不重画 UI 意味着不追 B站设计改版 |
| 防御结构 | 壳层 / 路由 / 网络 / 样式 四层 | 单层易被绕过：壳层挡 UI 逃逸，路由挡地址跳转，网络层从数据源头断供，样式层兜底；任一层失效其余仍有效 |
| 规则 | 外置 JSON + 热加载 + 版本升级 | B站改版时用户可自行改选择器，不必等作者发版；升级不丢用户修改（备份） |
| 连播 | 捕获阶段拦截 `ended` | 比隐藏按钮更根本：播放器收不到事件就不会触发「下一集」逻辑 |
| 视频互跳 | 默认全禁，仅同视频/同合集放行 | 满足「换视频只能重新搜」的核心诉求，同时保留课程必需的「下一节」体验 |
| 合集数据来源 | 页面内 `__INITIAL_STATE__` + DOM 兜底 | 页面已经持有数据，无需额外 API 请求；对页面改版有一定容错 |
| 缩放 | `ZoomFactor` 自适应到 1200 CSS px | B站按约 1100 CSS px 排版；固定缩放会在 4K 留白、小屏横向滚动 |
| 发布形态 | 框架依赖 + dotnet 宿主快捷方式 | 免自解压（不往 `%TEMP%` 扔 DLL，降低杀软误报）、启动快、绕过 SmartScreen；代价是需 .NET 8 运行时且任务管理器进程名为 `dotnet` |
| 签名 | 可选、默认不签 | 未受信任的自签证书显示「无效签名」，反而更糟 |
| 登录 | 独立 WebView2 用户目录 | 与日常浏览器隔离：清 Edge 缓存不掉登录，也不污染个人浏览器 |

---

## 7. 安全、隐私与合规

- **本地数据**：仅 `%LOCALAPPDATA%\BiliStudy`（cookie、缓存、日志、窗口设置）；程序不向任何第三方服务器上报数据。
- **网络**：除 B站官方域名（`www/search/passport/api`、CDN、图片、播放地址）外不发起请求；`api.bilibili.com` 仅做本地请求过滤，不修改请求内容、不伪造身份。
- **权限**：网页权限请求全部拒绝；下载全部取消；不注入远程脚本（`guard.js` 为本地嵌入资源）。
- **系统影响**：不写注册表、不加服务、不加开机启动、不请求管理员；仅按用户操作创建桌面快捷方式。
- **合规**：仅个人本地学习使用；不下载、不转存、不传播视频内容；不绕过登录、付费、DRM 或地区限制；所有页面内容仍从 B站官方服务器实时加载；只修改自己电脑上的浏览器外壳与请求过滤，不修改 B站服务端与视频文件。
- **使用边界**：这是「防刷推荐」的工程手段，不防主动搜索不想学的科目，也不替代自律。

---

## 8. 构建、发布与使用

### 8.1 环境要求

- Windows 10 1809+ / Windows 11 x64
- .NET 8 SDK（构建）；.NET 8 桌面运行时（运行）
- Microsoft Edge WebView2 Runtime（Win11 通常自带；Win10 可从微软官网安装 Evergreen 版）

### 8.2 从源码构建

```powershell
# 标准构建（框架依赖）
dotnet publish src/BiliStudy -c Release -o 发布版 --no-self-contained -p:PublishSingleFile=false

# 或使用发布脚本（会去掉 apphost exe、带上 app.ico / rules.json / 启动器）
powershell -ExecutionPolicy Bypass -File tools/build-and-sign.ps1

# 创建桌面快捷方式（直接指向 dotnet.exe）
powershell -ExecutionPolicy Bypass -File tools/make-launcher.ps1
```

首次 `dotnet publish` 需要能访问 NuGet 拉取 `Microsoft.Web.WebView2`。

### 8.3 运行

1. 双击桌面 `BiliStudy` 图标（或运行 `发布版\首次启动.cmd` / `发布版\BiliStudy.vbs` 作为备用入口）。
2. 第一次会要求扫码登录 B站（与网页版一致），登录一次即记住。
3. 在起始页搜索课程名 → 回车 → 点搜索结果进入视频。
4. 右侧「视频选集」/「合集」可切换分P或合集内的视频。
5. 关窗口即退出。

### 8.4 快捷键

| 按键 | 作用 |
|---|---|
| `Alt + ←` | 返回上一页（回搜索结果） |
| `Alt + Home` / `Alt + H` | 回到起始页 |
| `F1` | 关于 / 规则说明 |
| `Alt + F4` | 退出 |

播放器自身的空格暂停、`F` 全屏、`Esc` 退出全屏、方向键快进快退保持可用。

### 8.5 规则修复示例

- 推荐又冒出来 → 看 `app.log` 是否有 403；接口变了就把新路径加进 `blockedApiPrefixes`；接口没变但页面残留 → 用系统 Edge 打开同款页面 F12 查类名，加进 `css`。
- 搜索页出现新广告卡 → 加一条 `display:none`；有 `href*="cm.bilibili.com"` 特征的照抄现有 `:has()` 写法。
- 某个入口没被拦住 → 确认日志里有 `拦截导航`；若地址被误放行，收紧 `allow`。

---

## 9. 测试与验收

### 9.1 自动化验收

`node tools/acceptance.mjs <cdpPort> artifacts`：通过 CDP 驱动真实运行中的程序，逐项判定并输出 `artifacts/acceptance-report.json`。

**最近一次结果：20/20 通过**（2027-01-01，最终发布版经桌面快捷方式启动）。

| # | 检查项 | 结果 |
|---|---|---|
| 1 | 起始页只有搜索框（1 个 input、0 个链接） | PASS |
| 2 | 新窗口请求被拒、不产生新标签 | PASS |
| 3 | 搜索页无热搜/发现/相关搜索 | PASS |
| 3b | 搜索页无广告卡与推广卡 | PASS |
| 3c | 搜索页无横向滚动（1202/1202） | PASS |
| 3d | 搜索页有结果卡片（27 张） | PASS |
| 4 | 搜索结果里有可点视频 | PASS |
| 4a | 视频页可播放（`readyState=4`） | PASS |
| 4b | 视频页右侧推荐已清空 | PASS |
| 4c | 多P视频的选集保留（`.video-pod` 可见） | PASS |
| 5 | 视频之间禁止互跳（→ 起始页） | PASS |
| 6 | 非白名单地址全部拦回起始页（首页/排行榜/UP空间/直播/站外） | PASS |
| 7 | 推荐/热搜接口被阻断（related/rcmd/trending/square） | PASS |
| 7b | 视频详情接口仍可用（`view/detail` = 200） | PASS |
| 8 | 播完停住、不自动跳下一个（`t=2074/2075 paused=true`） | PASS |
| 9 | Ctrl+T 不产生新标签 | PASS |
| 10 | 合集视频页显示合集列表（`线性代数精讲 9/11`，11 条，可见） | PASS |
| 10b | 点击合集条目跳到该视频（URL 变为目标 BV，标题更新，面板仍在） | PASS |
| 10c | 合集内视频之间整页跳转放行 | PASS |
| 10d | 合集外的视频仍然禁止互跳 | PASS |

> 说明：验收依赖真实 B站页面与网络，偶发网络抖动（页面加载失败 → 程序按设计回起始页）或窗口最小化（页面 `visibilityState=hidden`，搜索结果不渲染、CDP 截图卡住）会导致个别项失败，重跑即可；非功能回归。

### 9.2 手工验证项

- 78 个视频的大合集（`期末冲刺上大分【大学篇】`，含分类与多P子项）：面板显示、滚动后点条目可换视频，日志出现 `合集已识别：…（78 个视频，当前 …）`。
- 合集视频播完不自动跳下一节。
- 把发布版所有文件打上 `Zone.Identifier` 后双击桌面快捷方式：无 SmartScreen、无安全警告、无控制台黑框，窗口正常显示。
- 模拟「下载副本」：带 MOTW 的 `BiliStudy.exe` 直接双击 → SmartScreen 拦截（复现）；同目录换成快捷方式启动 → 不拦（验证）。
- 窗口/全屏/DPI 缩放、窗口位置记忆、单实例提示。
- `rules.json` 保存即热加载；低版本规则自动备份升级。

---

## 10. 已知限制与后续路线

### 已知限制

- **B站大改版时 CSS 选择器会失效**：路由层与网络层仍有效，页面可能多出模块，改 `rules.json` 即可。
- **番剧区**：`bangumi/play` 已放行，但番剧页的「追番/推荐」模块只做了通用隐藏，未逐项核对；多集（ep/ss）暂未按「同季」放行。
- **登录态依赖 WebView2 cookie**：换机器、重装、删 `%LOCALAPPDATA%\BiliStudy` 需重新扫码；1080P 需登录（B站规则）。
- **仅 Windows x64**；需 .NET 8 桌面运行时与 WebView2 Runtime。
- **任务管理器进程名为 `dotnet`**（dotnet 宿主方案的副作用；窗口图标与标题正常）。
- **合集标题链接**（跳 UP 主空间）保持拦截，合集列表在右侧面板内查看。
- **未做使用时长统计**（早期规划中的可选功能）。
- 不拦手机端；不防主动搜索不想学的科目。

### 后续路线（建议）

1. 使用时长统计与「本次学习」计时（本地 SQLite / JSON）。
2. 番剧按季放行与番剧页清理。
3. 规则编辑器的图形化界面（或至少校验 + 一键恢复默认）。
4. 多套规则配置（如「考试周模式」只允许某几个搜索关键词）。
5. 发布 CI：GitHub Actions 自动构建与验收（需 mock 或录制回放，避免依赖 B站线上页面）。
6. 可选：便携版（数据目录放程序旁）与多语言界面。

---

## 附录

### A. 目录结构（仓库）

```
BiliStudy/
├── README.md
├── LICENSE
├── docs/
│   ├── ENGINEERING-REPORT.md      本报告
│   └── screenshots/               起始页 / 搜索页 / 视频页 / 合集页
├── src/BiliStudy/
│   ├── Program.cs  MainForm.cs  Core.cs  NavPolicy.cs  AppIcon.cs  AboutForm.cs
│   ├── BiliStudy.csproj  app.manifest  app.ico  build.cmd
│   └── assets/  start.html  guard.js  rules.default.json
└── tools/
    ├── acceptance.mjs  cdp.mjs  dev.sh
    ├── build-and-sign.ps1  make-launcher.ps1
    ├── create-signing-cert.ps1  trust-signing-cert.ps1
    └── launcher/  BiliStudy.vbs  首次启动.cmd  app.ico
```

### B. 环境变量（仅开发/自动化）

| 变量 | 作用 |
|---|---|
| `BILISTUDY_DATA_DIR` | 覆盖数据目录（隔离测试） |
| `BILISTUDY_DEBUG_PORT` | 开启 WebView2 的 CDP 远程调试端口 |
| `BILISTUDY_WINDOW` | 指定窗口尺寸，如 `1600x1000` |
| `BILISTUDY_ZOOM` | 强制缩放因子（0.2–3） |
| `BILISTUDY_INSTANCE_ID` | 区分单实例互斥量（并行测试） |

### C. 日志关键字

| 关键字 | 含义 |
|---|---|
| `拦截导航：A -> B` | 路由层拦截 |
| `回到起始页（blocked-navigation / load-failed / web-home）` | 返回起始页及原因 |
| `拦截新窗口：URL` | 新窗口请求被拒 |
| `rules.json 已热加载` | 规则热更新成功 |
| `合集已识别：标题（N 个视频，当前 BV…）` | 页面守卫上报合集成功 |
| `自适应缩放：控件 N CSS px → zoom Z` | 缩放调整 |
| `页面加载失败：URL / 状态` | 加载失败回起始页 |
| `浏览器进程异常：…` | WebView2 进程异常 |

### D. 版本记录

| 版本 | 日期 | 内容 |
|---|---|---|
| v1.0.0 | 2027-01-01 | 首个公开版本：四道防线、规则热加载、自适应缩放、全屏、单实例、独立用户目录、合集浏览与合集内跳转、框架依赖发布与免 SmartScreen 启动、20 项自动化验收 |
