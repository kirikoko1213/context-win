# ContextWin

受 macOS [Contexts 3](https://contexts.co/) 启发的 Windows 窗口切换器：按住全局热键，在屏幕中央弹出一个紧凑的**纯文字窗口列表**，连点热键逐行高亮，松开修饰键就切到高亮窗口。

当前版本 v0.4.0：两个模式 + 可配置全局热键 + 紧凑文字列表 + 毛玻璃面板背景 + 亮色/暗色主题 + 开机自启（默认开启）；**强制以管理员身份运行**。

## 下载与使用

- **稳定包**：到本仓库的 [Releases](../../releases) 页面下载最新的 `ContextWin-win-x64.zip`，解压后运行 `ContextWin.exe`。这是自包含单文件版本，不需要另外安装 .NET。
- **每次 push 的自动构建**：打开 Actions 页面最近一次 `Build Windows Release` 运行，在 Artifacts 中下载 `ContextWin-win-x64`，解压后运行其中的 `ContextWin.exe`。

> **需要管理员权限**：程序清单为 `requireAdministrator`，启动时 Windows 会弹出 UAC 授权框；**用户拒绝授权则程序不会启动，无法使用**。每次启动都需要授权，不能以普通权限运行。若托盘里已有旧版本实例在运行，请先右键托盘图标退出，再启动新版本并同意 UAC。

启动后程序常驻系统托盘（绿色列表图标），会弹一次气泡提示当前热键。

**开机自启默认开启**：程序会把自己的路径写入当前用户的 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`（值名 `ContextWin`），登录 Windows 时自动启动。由于本程序强制要求管理员权限，登录时会出现 UAC 授权提示；拒绝则本次不会启动。可以在托盘设置的「启动 → 开机自动启动」中取消或重新开启。

| 模式 | 默认热键 | 列表内容 |
| --- | --- | --- |
| 所有窗口 | `Ctrl+Q` | 当前虚拟桌面上所有可切换的顶层窗口，每窗一行，按最近使用（MRU）排序，当前窗口排第一 |
| 同程序窗口 | `Ctrl+Shift+Q` | 只列当前活动程序自己的窗口，程序内部按 MRU 排序，当前窗口排第一 |

操作：

- 按住修饰键（Ctrl / Ctrl+Shift），**连点 Q**，高亮下移一行，到底后回到第一行
- **松开修饰键** → 切到高亮窗口（最小化的会先恢复）
- `Esc` 或 **鼠标右键** → 取消，焦点不变
- **鼠标左键**点某一行 → 直接切过去
- 只有一个窗口时，「同程序窗口」仍显示并高亮该窗口，「所有窗口」不弹面板
- 列表超出一屏时自动滚动，高亮项始终可见

托盘图标：右键 → **设置…** 或 **退出**；双击图标打开设置。设置里可以切换**外观**（跟随系统 / 浅色 / 深色，切换时即时预览）、录制**全局热键**、开启/关闭**开机自动启动**，以及「恢复默认」（把对话框里所有选项恢复为默认值，点保存后生效）。

设置保存在 `%APPDATA%\ContextWin\settings.json`，未预期错误的日志写在 `%APPDATA%\ContextWin\error.log`。

## 热键说明

- 通过 `RegisterHotKey` 注册两个全局热键，原热键在接管系统快捷键后仍然有效。
- 托盘 → 设置 → 系统快捷键，可分别勾选 `Alt+Tab`（所有窗口）和 `Win+Tab`（同程序窗口），默认均关闭。保存后按住 Alt 或 Win 连点 Tab，松开确认。带额外修饰键的组合不接管。
- 勾选「屏蔽单按 Win 打开开始菜单」可单独禁用左右 Win 键唤起开始菜单，保留 Win 组合键。默认关闭。
- 仅在任一系统快捷键选项开启时安装低级键盘钩子。取消勾选并保存可恢复对应的系统功能，退出程序恢复全部。
- 程序通过 exe 清单强制以管理员身份运行（`requireAdministrator`），启动时还会用 `WindowsPrincipal.IsInRole(Administrator)` 做一次运行时兜底校验。`RegisterHotKey` 与轮询本身并不需要管理员权限，这一要求是产品行为约束，用于避免 UIPI 对提权窗口激活的限制。
- `RegisterHotKey` 只通知按下、不通知松开：面板打开期间用约 16ms 的定时器轮询修饰键和 `Esc` 的物理状态。
- 热键是系统级独占的，原程序中相同的组合会被触发切换器。默认值避开了 `Ctrl+W`、`Ctrl+Tab` 等高频快捷键。
- 想自定义时：至少含一个修饰键（Ctrl / Shift / Alt / Win）；两个模式不能相同；被占用或系统保留的组合会提示换一个。
- 含 `Alt` 的自定义组合在部分传统 Win32 程序里，松开 Alt 可能会把焦点带到菜单栏；默认值不含 Alt。
- 反向切换（往回走一行）本期不做。

## 范围与已知限制

**已实现**：两个模式、MRU 排序、同程序判定（`AppUserModelId` 优先并还原 UWP 应用，否则按 exe 路径）、程序名/图标/标题、整行高亮、自动滚动、多显示器（显示在鼠标所在屏）、每显示器 DPI、托盘、热键设置与校验、单实例、设置持久化、无闪烁显示、毛玻璃面板背景、亮色/暗色主题（面板与设置窗口，跟随系统或手动指定）、开机自启（默认开启，可在设置中开关）。

**暂不包含**：缩略图/预览、搜索/模糊匹配/拼音、侧栏编号与每窗口快捷键、触控板/热区手势、跨虚拟桌面列表、安装器、自动更新。

## 自动构建与发布

工作流位于 [.github/workflows/build-release.yml](.github/workflows/build-release.yml)，在 `windows-latest` 上运行：

- **每次 push**（任意分支）或手动 `workflow_dispatch`：还原依赖 → 运行两组无头测试 → 发布 `win-x64` 自包含单文件 → 打包成 zip → 上传为 artifact `ContextWin-win-x64`。
- **推送 `v*` 标签**时：额外创建 GitHub Release，并附带 `ContextWin-win-x64.zip`（压缩包内为 `ContextWin/ContextWin.exe` 和 `ContextWin/README.md`）。

发布新版本的例子：

```powershell
git tag v0.4.0
git push origin v0.4.0
```

## 从源码构建

需要 .NET 8 SDK（Windows 上可用 `dotnet --version` 确认）。

```powershell
# 构建全部项目
dotnet build ContextWin.sln -c Debug

# 运行（会请求 UAC）
dotnet run --project src/ContextWin/ContextWin.csproj

# 发布自包含单文件
dotnet publish src/ContextWin/ContextWin.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false `
  -o publish/ContextWin
```

## 测试

```powershell
# 1. 热键解析/格式化、设置读写、主题与开机自启注册（108 个断言，CI 会运行）
dotnet run --project tests/ContextWin.SelfTest/ContextWin.SelfTest.csproj

# 2. 控制器状态机（62 个断言，无头、用假的按键/面板/激活，CI 会运行）
dotnet run --project tests/ContextWin.IntegrationTest/ContextWin.IntegrationTest.csproj

# 3. 原生窗口枚举、激活、最小化恢复、前台事件 MRU（13 项；会短暂创建自己的测试窗口）
dotnet run --project tests/ContextWin.UiSmoke/ContextWin.UiSmoke.csproj

# 4. 渲染预览：把真实覆盖层和设置窗渲染成 PNG（不会注册热键、不抢焦点）
dotnet run --project tests/ContextWin.UiPreview/ContextWin.UiPreview.csproj -- artifacts

# 4b. 毛玻璃预览：先铺一张彩色演示壁纸，再截取渲染（可选）
dotnet run --project tests/ContextWin.UiPreview/ContextWin.UiPreview.csproj -- artifacts/frost-demo --demo-wallpaper
```

预览会为亮色与暗色两套主题分别输出 `overlay-preview-{dark,light}.png`、`overlay-preview-scrolled-{dark,light}.png` 与 `settings-preview-{dark,light}.png`。

状态机测试覆盖：两模式开合与初始高亮、循环、松开提交、同程序过滤、面板打开期间忽略另一热键、Esc 取消并在修饰键松开前抑制重开、快速点按直接提交、两种模式下的单窗口行为、失效窗口跳过、鼠标点击、MRU 更新、同程序任一修饰键松开即提交等。

`UiSmoke` 与 `UiPreview` 需要可用的 Windows 桌面会话，属于本地开发验证，不在 CI 中运行。测试与预览项目使用单独的 `app.tests.manifest`（asInvoker），不需要管理员权限。

## 代码结构

```
src/ContextWin/
  App.xaml(.cs)                  启动、管理员校验、单实例、托盘接线、开机自启同步、设置应用、退出清理
  Models/
    HotkeyGesture.cs             热键解析/格式化/校验（Win32 修饰键 + 虚拟键）
    SwitchMode.cs                AllWindows / SameApp
    Theme.cs                     AppTheme / ThemePreference
    WindowInfo.cs                WindowInfo / AppInfo / SwitchItem
  Interop/NativeMethods.cs       user32 / dwmapi / shell32 / shcore P/Invoke
  Services/
    Contracts.cs                 控制器依赖的小接口（便于无头测试）
    HotkeyService.cs             RegisterHotKey + WM_HOTKEY 接收
    KeyState.cs                  修饰键/按键轮询（可注入按键状态）
    WindowEnumerator.cs          EnumWindows + 可见/标题/cloaked/工具窗过滤
    WindowTracker.cs             SetWinEventHook(EVENT_SYSTEM_FOREGROUND) 维护 MRU
    AppInfoResolver.cs           身份（AUMID → exe）、显示名、图标、UWP 还原
    ForegroundActivator.cs       ShowWindow + SetForegroundWindow 及兜底
    SwitcherController.cs        状态机：Open / Advance / Commit / Cancel
    SettingsStore.cs             settings.json 读写与清洗（热键、主题、开机自启）
    ThemeManager.cs              亮/暗调色板与 Windows 应用主题读取
    AutoStartService.cs          HKCU\...\Run 开机自启注册/移除
    ScreenBackdrop.cs            面板背后的取景、降采样与模糊
    TrayIconService.cs           NotifyIcon + 菜单 + 气泡
  UI/
    OverlayWindow.xaml(.cs)      无激活 (WS_EX_NOACTIVATE) 的紧凑列表面板（暗/亮毛玻璃）
    SettingsWindow.xaml(.cs)     外观、热键录制、开机自启设置对话框
  Assets/app.ico                 图标（tools/make_icon.py 生成）
  app.manifest                   主程序清单（requireAdministrator）
  app.tests.manifest             测试/预览工具清单（asInvoker）
tests/                           四个测试/预览项目（见上）
tools/make_icon.py               生成应用图标
docs/spec.md                     需求定稿（含实现状态）
.github/workflows/               CI：构建、测试、打包、Release
```

## 设计要点

- **不抢焦点**：面板带 `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`，`ShowActivated=False`；打开期间前台窗口不变，因此不会污染 MRU，也无需在提交时恢复焦点。
- **无闪烁显示**：面板窗口只在第一次打开时 `Show()`，之后不再 `Hide()/Show()`，关闭只是 `Opacity = 0` 并加 `WS_EX_TRANSPARENT`（完全透明且鼠标穿透），避免 DWM 在重新显示时先呈现上一帧的旧列表。每次打开时先保持不可见，装入新列表、完成布局/滚动/定位，等 WPF 在不可见状态下把新内容渲染完成（`DispatcherPriority.Loaded`，低于渲染优先级）后，再一次性把 `Opacity` 置 1；待显示的 `Present` 由令牌作废，不会延迟弹出旧面板。
- **强制管理员运行**：应用清单为 `<requestedExecutionLevel level="requireAdministrator" uiAccess="false" />`，并在启动时用 `WindowsPrincipal.IsInRole(WindowsBuiltInRole.Administrator)` 兜底校验；拒绝 UAC 时进程不会启动。测试与预览工具使用单独的 `app.tests.manifest`（asInvoker）。
- **管理员窗口切换**：程序始终以管理员身份运行，因此 `ShowWindow(SW_RESTORE)`、`SetForegroundWindow`、`AttachThreadInput` 对同样以管理员身份运行的窗口不再受 UIPI 限制；`ForegroundActivator` 使用 `ShowWindow` → `SetForegroundWindow` → `AttachThreadInput` → `SwitchToThisWindow` 的标准流程。
- **MRU**：后台 `SetWinEventHook(EVENT_SYSTEM_FOREGROUND)` 记录；打开面板前先 `ObserveForeground()`，再用打开瞬间的快照排序（先在 MRU 里的按 MRU，未见过的新窗口按 z-order 补后）。
- **同程序**：优先窗口的 `PKEY_AppUserModel_ID`；`ApplicationFrameHost.exe` 托管的 UWP 应用通过 `shell:AppsFolder\<AUMID>` 解析本地化名称和图标，必要时回退到子窗口 `Windows.UI.Core.CoreWindow` 的真实进程。同一 exe 多窗口视为同一程序。
- **过滤**：可见、非 cloaked、非工具窗、有非空标题、非本进程、非 shell 壳类窗口、非零面积；最小化窗口保留。
- **毛玻璃背景（v0.3.0）**：面板打开时（仍不可见、鼠标穿透的状态下）先截取面板位置背后的屏幕区域，降采样到约 300px 宽后做三遍盒式模糊（近似高斯模糊），再作为 `ImageBrush` 铺在圆角面板底层，叠加半透明着色层，得到毛玻璃效果。截取失败（如锁屏、受保护内容、多屏异常）时自动回退为纯色面板。这是打开瞬间的静态取景模糊，不依赖未公开的 DWM/Acrylic API，在 Windows 10/11 上都可用；面板生命周期很短，效果与实时亚克力一致。
- **亮色 / 暗色主题（v0.4.0）**：`ThemeManager` 提供两套完整调色板。面板在每次打开时按偏好解析主题（跟随系统读取 `HKCU\...\Themes\Personalize\AppsUseLightTheme`，或强制浅色/深色），并用对应颜色重新绘制毛玻璃着色、圆角描边、行文字与选中行；设置窗口同样动态换色，标题栏通过 `DWMWA_USE_IMMERSIVE_DARK_MODE` 切换亮/暗，点选「跟随系统 / 浅色 / 深色」时即时预览。
- **开机自启（v0.4.0）**：默认开启。启动时按保存的设置同步当前用户的 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 中名为 `ContextWin` 的字符串值（指向当前 exe 的完整路径，带引号）；关闭时删除该值。设置窗口里的勾选框可开关，保存后立即生效；若注册表写入失败会提示并回滚本次开关。由于程序强制管理员运行，登录 Windows 时该启动项会触发 UAC 授权提示。
- **面板**：宽 780 DIP，行高 42 DIP，选中行整行绿色高亮（暗色 `#3D9A43` / 亮色 `#2F8F3E`），圆角 14；程序名右对齐固定 176 DIP，随后 22px 图标、标题单行省略；最大高度为鼠标所在屏工作区的 72%；使用 `ListBox` 虚拟化。
