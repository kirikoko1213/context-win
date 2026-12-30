# ContextWin 需求定稿

> 参考：macOS 的 Contexts 3 窗口切换器（仅借鉴「按住快捷键呼出紧凑文字列表、逐项高亮切换」这一个核心体验）。
> 状态：需求定稿；**v0.4.0 已实现**（2026-12-25，见文末「实现状态」）。v0.2.0 起强制以管理员身份运行；v0.2.1 移除了 v0.1.2 的普通权限兼容回退；v0.3.0 为面板加入毛玻璃背景；v0.4.0 加入亮/暗主题与默认开启的开机自启。
> 日期：2026-12-25

## 1. 目标与范围

### 一句话

Windows 下的轻量窗口切换器：按住可配置的全局快捷键，在屏幕中央弹出一个紧凑的**纯文字列表**，每按一次同一快捷键高亮下移一行，松开修饰键就切到高亮窗口。

### 本期要做

- 模式 A「所有窗口」
- 模式 B「同程序窗口」
- 两个独立、可配置的普通全局热键，另可独立接管 Alt+Tab（所有窗口）和 Win+Tab（同程序窗口），以及屏蔽单按左右 Win 键唤起开始菜单，默认均关闭。
- 托盘常驻 + 极简设置（改热键）
- 记住窗口的最近使用（MRU）顺序

### 本期明确不做

缩略图 / 预览、搜索 / 模糊匹配 / 拼音、左侧快捷字母、侧栏编号、每窗口快捷键、触控板手势、跨虚拟桌面列表、接管系统热键、窗口分组、云同步、安装包、自动更新、多语言。

> 后续变更：v0.3.0 为面板加入毛玻璃背景；v0.4.0 按用户要求加入亮/暗主题（跟随系统或手动指定）与默认开启、可在设置中开关的开机自启。

## 2. 热键

| 模式 | 默认热键 | 操作方式 |
| --- | --- | --- |
| A：所有窗口 | `Ctrl+Q` | 按住 Ctrl，连点 Q，松开 Ctrl 确认 |
| B：同程序窗口 | `Ctrl+Shift+Q` | 按住 Ctrl+Shift，连点 Q，松开确认 |

- 两个热键都可在设置里修改，至少包含一个修饰键，不能重复。
- 注册失败（被系统或其他程序占用、属于系统保留组合）时立即提示，并保留原来的值。
- 自定义热键用 `RegisterHotKey`，仅接管系统快捷键时安装 `WH_KEYBOARD_LL`；注册热键本身不需要管理员权限或 `uiAccess`。**但自 v0.2.0 起程序强制以管理员身份运行**（exe 清单 `requireAdministrator` + 运行时 `IsInRole(Administrator)` 校验；用户拒绝 UAC 则无法启动）。
- 全局热键会占用该组合，其他程序中同一组合将收不到。默认值已避开 Ctrl+W、Ctrl+Tab 这类高频组合；含 Alt 的自定义组合会提示「部分传统 Win32 程序可能在 Alt 抬起时激活菜单栏」。
- 反方向切换（原设想的 Shift+Tab 反向）本期不做，留作后续候选。
- 热键在程序退出或修改时正确注销。

## 3. 交互流程

### 3.1 模式 A：所有窗口

1. 空闲时按下热键 → 记录当前前台窗口，生成列表快照；显示面板，**不抢焦点**。
2. 首行是当前窗口，初始高亮第二行（按一下就能切到最近用过的另一个窗口）。
3. 继续按热键（包括按住 Q 产生的系统自动重复）→ 高亮下移一行；末行再按回到首行循环。循环经过首行（当前窗口）时选中它等于「留在原地」。
4. 松开该模式的所有修饰键 → 激活高亮窗口并关闭面板。
5. `Esc` → 取消，焦点不变；仍按住修饰键时不重新弹出，等全部松开后才恢复可用。
6. 列表只有一项（只有一个窗口）→ 不弹面板、不动作。

### 3.2 模式 B：同程序窗口

1. 按下热键 → 以**按下瞬间的活动窗口**判定它属于哪个程序，只列出这个程序的窗口；同样快照 + 显示。
2. 当前窗口在首行，初始高亮第二行；继续按热键下移循环；松开修饰键确认。
3. 只有一个窗口时仍显示面板并高亮该窗口，重复按键保持选中，松开后留在原窗口。
4. 排序为程序内部 MRU（见 4.4）。

### 3.3 面板打开期间的规则

- 不抢焦点、不激活任何窗口，前台窗口保持不变，MRU 不因面板而变化。
- 同一时刻只处理当前模式；另一种热键按下时忽略。
- 高亮的窗口失效（句柄无效 / 已不可见 / 已关闭）→ 提交时跳过它选下一个有效窗口；没有有效窗口则取消。
- 鼠标悬停 / 点击选窗：v1 可选（面板不抢焦点时仍能收到鼠标事件，实现成本低），不作为验收必需。

## 4. 列表内容

### 4.1 包含与排除

- 包含：**当前虚拟桌面**上的所有顶层窗口，包括最小化的窗口；每个窗口一行，不按程序合并。
- 排除：不可见窗口、被 DWM cloaked 的窗口（UWP 幽灵窗、其他虚拟桌面的窗口等）、工具窗口（`WS_EX_TOOLWINDOW`）、标题为空的窗口、本程序自己的窗口（面板、设置、托盘隐藏窗口）。
- 模式 A 至少应包含当前前台窗口（保证列表非空）。

### 4.2 程序身份（仅模式 B 用）

- 「同一程序」按任务栏分组的口径：优先用窗口的 `AppUserModelId`；取不到时退回可执行文件路径。
- UWP 应用（如「设置」「照片」，窗口宿主是 `ApplicationFrameHost`）必须解析到真实应用，不能把不同 UWP 应用混成同一个。
- 同一 exe 的多个窗口视为同一程序。

### 4.3 条目信息

- 每行需要：程序显示名、程序小图标、窗口标题。
- 图标取窗口所属程序的小图标，取不到用默认应用图标兜底。
- 窗口标题为空的窗口按 4.1 排除。

### 4.4 排序（MRU）

- 后台通过 `SetWinEventHook(EVENT_SYSTEM_FOREGROUND)` 跟踪前台窗口变化，最近激活的排最前；用专门的隐藏消息窗口接收事件。
- 面板自身不激活，所以不会进入 MRU。
- 打开面板瞬间取快照，面板打开期间顺序不变。
- 不在 MRU 记录里的窗口（刚出现的）按 z-order 靠后补入。
- 模式 B 的列表 = 快照中属于该程序的窗口，按全局 MRU 的相对顺序；当前窗口排第一。
- MRU 只保留在内存，重启后重建；不落盘。

## 5. 界面与版式（照 Contexts 截图）

- **位置**：鼠标指针所在显示器的中央（多显示器）。
- **面板**：无边框、圆角、深色半透明、置顶；不出现在任务栏和系统 Alt+Tab 列表里（`WS_EX_TOOLWINDOW`）；不抢焦点（`WS_EX_NOACTIVATE`）。模糊/亚克力效果可选，成本高就纯半透明深色。
- **每行三段**：
  1. 程序名：右对齐、颜色偏暗、固定列宽、超长省略；
  2. 程序图标：约 20–24 逻辑像素；
  3. 窗口标题：亮色、单行、尾部省略。
- **密度**：行高 40–44 逻辑像素，一屏能显示 15–20 行；面板宽度约 760 逻辑像素，随 DPI 缩放。
- **高亮**：整行色条，默认绿色（取自截图，可后续换成可配置强调色）；保证文字对比度。
- **滚动**：列表超长时整体滚动，高亮项始终可见；不显示或只显示很细的滚动条。
- **不显示**：缩略图、预览、搜索框、截图最左侧那列灰色快捷字母。
- **字体**：Segoe UI Variable，中文回退到微软雅黑 UI，中英文混排正常。

## 6. 技术方案（提案）

- **栈**：C# / .NET 8 + WPF，单进程、托盘常驻。不用 Electron / Tauri。
- **模块**：
  - `HotkeyService`：`RegisterHotKey` + 接收 `WM_HOTKEY` + 约 16ms 轮询修饰键与 Esc（面板打开期间才跑）；
  - `WindowTracker`：前台事件 → MRU、窗口出生/销毁跟踪；
  - `WindowEnumerator`：`EnumWindows` + `DwmGetWindowAttribute(DWMWA_CLOAKED)` + 样式/标题过滤；
  - `AppIdentity`：`AppUserModelId` / exe 路径、UWP 还原；
  - `IconLoader`：窗口 / 程序小图标；
  - `OverlayWindow`：面板 UI（虚拟化列表，选中项自动滚入视野）；
  - `WindowActivator`：`ShowWindow(SW_RESTORE)` + `SetForegroundWindow`，被前台锁拒绝时用 `AttachThreadInput` 等手段兜底；
  - 托盘与设置窗口。
- **设置存储**：`%APPDATA%\ContextWin\settings.json`（目前只有两个热键）。
- **分发**：初期直接运行构建产物；安装包以后再说。
- **明确不需要**：签名、`uiAccess`、驱动、网络、自启服务。**管理员清单**在 v0.2.0 由「不需要」改为「强制 `requireAdministrator`」（产品要求，用于消除提权窗口/前台相关的 UIPI 限制；没有引入任何提权代码）。

## 7. 验收清单（手动）

1. 打开至少 3 个程序窗口（含 1 个最小化），按住 Ctrl 连点 Q：面板出现在鼠标所在屏中央；首行是当前窗口，高亮第二行；继续点 Q 高亮下移；松开 Ctrl 后高亮窗口被激活；最小化窗口被恢复并置前。
2. 连按 Q 到末行再按回到首行；选中当前窗口松开 = 无变化。
3. `Ctrl+Shift+Q`：只列当前程序的所有窗口；切换后前台仍是同一程序的另一窗口；当前程序只有一个窗口时仍显示并高亮该窗口。
4. `Esc`：取消，焦点不变；按住 Ctrl 不放时再按 Q 不重开面板，全部松开后恢复。
5. 前台是管理员权限窗口时，热键仍能呼出并切走（验证 `RegisterHotKey` 与激活都不受提权影响）。
6. 列表不含本程序窗口、工具窗口、cloaked 窗口；中英文标题都正确省略，图标不串。
7. 反复开关无闪烁、无焦点残留；面板打开期间前台窗口不变。
8. 设置里改热键立即生效；重复组合、被占用组合被拒绝并给出提示；关闭程序后原组合恢复给其他程序。
9. MRU 正确：切到 B 后再打开，B 排第一、原窗口排第二。
10. 面板打开期间高亮窗口被关闭时，提交自动跳到下一个有效窗口或取消。

## 8. 后续候选（不在本期）

反向切换、缩略图、搜索与学习排序、侧栏编号与每窗口快捷键、触控板 / 屏幕边缘手势、跨虚拟桌面列表、强调色自定义、安装包与自动更新、多语言、MRU 持久化。

## 9. 决策记录

- **2026-12-25**：只做两个核心模式，其余 Contexts 功能不做。
- **2026-12-25**：热键妥协——不接管系统保留热键，改用可配置的普通全局热键（`RegisterHotKey`），默认 `Ctrl+Q` / `Ctrl+Shift+Q`；换来的是去掉键盘钩子、提权、签名等全部兼容性风险。将来若要接管 Alt+Tab / Win+Tab，只替换热键层。
- **2026-12-25**：因改用注册热键，「Shift 反向切换」本期不做（注册热键无法低成本感知额外修饰键），循环切换仍完整。

## 10. 实现状态（v0.4.0，2026-12-25）

- 源码：`src/ContextWin/`（.NET 8 + WPF，单进程托盘）；发布产物：`dist/ContextWin-v0.4.0-win-x64/ContextWin.exe`（自包含单文件，约 63 MB，无需安装运行时）。更早版本的发布目录保留作历史版本。
- 已实现：两个模式与全部交互规则；`RegisterHotKey` 注册 + 16ms 轮询修饰键/Esc，可选接管 Alt+Tab 和 Win+Tab；托盘与热键录制设置窗；设置持久化与非法/重复值清洗；单实例；异常日志。
- 实现时确认的细节：
  - 鼠标左键点击行直接提交、右键取消（规格中的可选项，已实现）。
  - 按下热键时若修饰键已经松开（很快的点按），直接提交第二行而不闪面板。
  - 通过面板切换或鼠标点选后，在修饰键全部松开前抑制再次呼出，避免一次按住触发两次开合。
  - Esc 取消后同样抑制到修饰键松开。
  - 高亮窗口在面板打开期间失效时，提交顺延到下一个有效窗口；全部失效则取消。
  - 多显示器：面板放在鼠标所在显示器的中央，按该显示器 DPI 计算尺寸。
- **v0.1.1 修复打开时闪一帧旧列表**：原因是为了复用而 Hide()/Show() 一个 `AllowsTransparency` 的分层窗口时，DWM/窗口会先显示上一次留在分层表面里的旧内容，WPF 随后才渲染新列表。修复方式：窗口首次 `Show()` 后保持显示，空闲时 `Opacity=0` 且 `WS_EX_TRANSPARENT`（不可见、鼠标穿透）；每次打开先在不可见状态下完成新数据、布局、滚动、定位，等 WPF 渲染完成（`DispatcherPriority.Loaded`）后再一次性 `Opacity=1`；关闭只置 `Opacity=0` 并清空列表，不再隐藏窗口。用递增令牌保证已被取消/替换的显示不会延后生效。
- 验证：`UiPreview` 输出确认「打开/替换期间 opacity=0 且窗口已显示、不可见期间完成渲染，随后 opacity=1」「关闭后 opacity=0 且窗口保持显示」「覆盖层显示前后前台窗口不变」。
- **v0.1.2 修复无法切到以管理员身份运行且已最小化的窗口**：根因是提权进程的窗口属于更高完整性级别。v0.1.2 时本程序还是普通权限：调用 `ShowWindow(SW_RESTORE)` 会被 UIPI 静默拒绝，窗口仍 `iconic=True`；但 `SetForegroundWindow` 仍会返回成功并把前台句柄指到这个最小化窗口，所以表现为「切过去了却不显示」。修复：当 `IsIconic` 为真且 `ShowWindow(SW_RESTORE)` 后仍是 `IsIconic` 时，`PostMessage(hwnd, WM_SYSCOMMAND, SC_RESTORE)`（`WM_SYSCOMMAND` 低于 `WM_USER`，不受 UIPI 拦截），最多等 200ms（40×5ms）让目标程序自己恢复，再切前台。曾对最小化状态的提权启动器窗口实测：`Activate` 返回 True，300ms 后 `iconic=False`、可见且为前台。**（该兼容回退已在 v0.2.1 删除，见下。）**
- **v0.2.0 强制以管理员身份运行（用户要求）**：`app.manifest` 的 `requestedExecutionLevel` 改为 `requireAdministrator`；`App.OnStartup` 用 `WindowsPrincipal.IsInRole(WindowsBuiltInRole.Administrator)` 做运行时兜底，不是管理员则提示并退出。用户拒绝 UAC 时 Windows 不会启动进程。单实例互斥仍为 `Local\ContextWin.SingleInstance`；升级时需先退出旧版托盘实例。测试/预览项目改用 `app.tests.manifest`（asInvoker），`SelfTest`/`IntegrationTest`/`UiSmoke`/`UiPreview` 仍可在普通权限下运行。自动化环境无法代替用户点击 UAC，因此管理员启动与拒绝授权路径需手动确认；已验证构建产物与发布产物中嵌入的清单为 `requireAdministrator`，且各测试在 asInvoker 工具清单下通过。
- **v0.2.1 移除 v0.1.2 兼容代码（用户要求）**：程序已强制以管理员身份运行，普通权限下的 UIPI 恢复回退不再需要。`ForegroundActivator` 删除了 `PostMessage(hwnd, WM_SYSCOMMAND, SC_RESTORE)` 回退和 200ms 等待循环，恢复为 `ShowWindow(SW_RESTORE/SW_SHOW)` → `SetForegroundWindow` → `AttachThreadInput` + `BringWindowToTop` → `SwitchToThisWindow` 的标准流程；`NativeMethods` 中删除 `WM_SYSCOMMAND`、`SC_RESTORE`、`SC_MINIMIZE` 常量与 `PostMessage` P/Invoke。`SelfTest` / `IntegrationTest` / `UiSmoke` / `UiPreview` 等测试工具不受影响（`UiSmoke` 不针对真实提权窗口做跨权限验证，提权窗口场景由强制管理员运行保证）。
- 未做（留待后续）：反向切换、缩略图、搜索、侧栏编号/每窗口热键、手势、跨虚拟桌面列表、接管系统热键、主题、自启、安装包、自动更新。
- **v0.3.0 毛玻璃面板背景**：新增 `Services/ScreenBackdrop.cs`。面板打开时（仍处于 `Opacity=0` + `WS_EX_TRANSPARENT`、未显示旧内容时）用 `Graphics.CopyFromScreen` 截取面板矩形背后的屏幕像素；降采样到约 300px 宽（约 312×297@2x）；对 R/G/B 各做 3 遍可分离盒式模糊（近似高斯）；输出冻结的 `BitmapSource`。`OverlayWindow` 在圆角 `BaseFill` 之上叠加 `BackdropLayer`（`ImageBrush`，自动被 `CornerRadius=14` 裁剪）和 `TintLayer`（上 `#A6121317` → 下 `#B8111216` 的深色半透明渐变），再叠 `FrameBorder` 与列表；截图或模糊失败时返回 null，自动回退为原来的纯深色面板。静态取景模糊、无未公开 DWM API 依赖，支持多显示器与每显示器 DPI（按物理像素截取）。
- 毛玻璃验证：`UiPreview` 默认渲染显示取景成功（`backdrop=312x297`）；加 `--demo-wallpaper` 时先在背后显示彩色渐变测试壁纸，渲染出紫/橙/粉的毛玻璃面板与滚动预览；`UiPreview` 仍确认打开期间 `opacity=0`、渲染后 `opacity=1`、关闭后 `opacity=0` 且窗口保持显示、前台窗口不变。首次打开约 100–120ms（含首次 Show/JIT），再次打开约 55ms（含截取、模糊、布局与滚动）。
- **v0.4.0 亮/暗主题与开机自启**：
  - 主题：新增 `Models/Theme.cs`（`AppTheme { Light, Dark }`、`ThemePreference { System, Light, Dark }`）与 `Services/ThemeManager.cs`。`GetSystemTheme()` 读 `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme`（1 亮 / 0 暗，缺失或异常回退暗色）。两套 `ThemePalette` 覆盖毛玻璃底色/着色渐变/描边/行文字/选中行，以及设置窗口全部控件颜色。`OverlayWindow.ThemePreference` 每次打开都重新解析主题并刷新 `Resources` 中的 DynamicResource 画刷；毛玻璃亮色使用白色半透明渐变着色（`#B8FFFFFF → #D1FFFFFF`）配深色文字，暗色沿用深色着色（`#A6121317 → #B8111216`）配浅色文字；选中行文字在两种主题下也高亮。设置窗口通过 `DynamicResource` 切换整套画刷，标题栏用 `DWMWA_USE_IMMERSIVE_DARK_MODE` 切换暗/亮，并在选择「跟随系统 / 浅色 / 深色」时即时预览。
  - 设置项：`AppSettings` 新增 `Theme`（默认 `"System"`）与 `AutoStart`（默认 `true`）；`SettingsStore.Load()` 对旧版 settings.json 保持这两个默认值，并把非法主题归一为 `System`。设置窗口重构为「外观」「全局热键」「启动」三段；「恢复默认」重置全部三段。
  - 开机自启：新增 `Services/AutoStartService.cs`，在当前用户 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 写入/删除名为 `ContextWin` 的字符串值（完整 exe 路径加引号）。App 每次启动按保存的 `AutoStart` 同步注册表；`TryApplySettings` 中勾选变化立即写入/删除，热键注册失败时回滚注册表修改；注册表失败时在设置窗口显示错误。由于程序强制管理员运行，Run 项在登录时启动会触发 UAC 提示。
  - 验证：`SelfTest` 增至 108 断言（设置默认值与旧文件兼容、主题解析与调色板、隔离 HKCU 子键下的自启写入/移除/幂等）；`UiPreview` 分别渲染暗/亮覆盖层与设置窗口，`--demo-wallpaper` 下亮色毛玻璃呈现白雾渐变、暗色呈现深色毛玻璃，`overlay-preview-{dark,light}.png` 与 `settings-preview-{dark,light}.png` 视觉检查通过；`IntegrationTest` 62、`UiSmoke` 13 仍通过。UI 文案和控件完整显示，设置窗口约 462 DIP 高。
- 测试：`tests/ContextWin.SelfTest`（108 断言）、`tests/ContextWin.IntegrationTest`（62 断言）、`tests/ContextWin.UiSmoke`（13 项原生检查）、`tests/ContextWin.UiPreview`（渲染预览）。真实物理键盘触发的完整热键链路、管理员启动/拒绝 UAC 以及实际登录时 Run 项触发 UAC 需手动确认。
