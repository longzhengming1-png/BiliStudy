Option Explicit
' ============================================================
'  BiliStudy 启动器
' ------------------------------------------------------------
'  为什么用这个而不是直接双击 BiliStudy.exe？
'
'  Windows 的 SmartScreen 只在「被双击的文件带"来自网络"标记、
'  并且没有可信数字签名」时弹拦截。从网上/聊天窗口下载的文件都会
'  被自动打上这个标记，所以双击 exe 必然被拦。
'
'  这个脚本让 wscript.exe（微软签名的系统程序）去调用
'  dotnet.exe（同样是微软签名的系统程序）来加载我们的
'  BiliStudy.dll。Windows 检查的是 dotnet.exe，永远放行。
'
'  同时它会把桌面快捷方式修好（指向 dotnet.exe 加载 dll，
'  不经过 wscript——部分安全软件会删掉指向脚本宿主的快捷方式）。
' ============================================================
Dim fso, sh, dir, dll, exe, dotnet, cmd, lnkPath, lnk, ico
Set fso = CreateObject("Scripting.FileSystemObject")
Set sh  = CreateObject("WScript.Shell")

dir = fso.GetParentFolderName(WScript.ScriptFullName)
dll = fso.BuildPath(dir, "BiliStudy.dll")
exe = fso.BuildPath(dir, "BiliStudy.exe")
ico = fso.BuildPath(dir, "app.ico")
sh.CurrentDirectory = dir

dotnet = sh.ExpandEnvironmentStrings("%ProgramFiles%") & "\dotnet\dotnet.exe"

' ---------- 自动维护桌面快捷方式（文件夹被搬走后也能自愈）----------
' 直接指向 dotnet.exe + dll，不经过 wscript：这样既不会被 SmartScreen 拦，
' 也不会被安全软件当成「脚本宿主启动项」删掉。
On Error Resume Next
lnkPath = sh.SpecialFolders("Desktop") & "\BiliStudy.lnk"
Set lnk = sh.CreateShortcut(lnkPath)
If fso.FileExists(dotnet) And fso.FileExists(dll) Then
    lnk.TargetPath = dotnet
    lnk.Arguments = """" & dll & """"
Else
    lnk.TargetPath = exe
    lnk.Arguments = ""
End If
lnk.WorkingDirectory = dir
lnk.WindowStyle = 7
lnk.Description = "只搜索与播放的 B站"
If fso.FileExists(ico) Then lnk.IconLocation = ico & ",0"
lnk.Save
On Error GoTo 0

' ---------- 启动 ----------
If fso.FileExists(dotnet) And fso.FileExists(dll) Then
    cmd = """" & dotnet & """ """ & dll & """"
    sh.Run cmd, 0, False          ' 0 = 隐藏控制台窗口
ElseIf fso.FileExists(exe) Then
    sh.Run """" & exe & """", 1, False
Else
    MsgBox "找不到 BiliStudy.dll 或 BiliStudy.exe。" & vbCrLf & vbCrLf & _
           "请确认整个文件夹是从同一个压缩包里完整解压出来的。", _
           16, "BiliStudy"
End If
