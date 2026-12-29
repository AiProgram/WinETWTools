# ETW 复现标记（EtwMarker）

一个用 C# / WPF 编写的轻量 Windows 桌面小工具：在复现问题时，通过**全局快捷键**把自定义的结构化 ETW 事件写入 Windows Trace，从而在 ETL 中准确看到某个操作从什么时刻开始、什么时刻结束。

![主界面](docs/screenshots/main.png)

- 开箱即用：内置固定 Provider 和 4 条拖拽/操作标记，不打开设置也能直接工作。
- 所有配置都可选自定义：Provider 名称、GUID、Keywords，事件显示名、ETW 事件名、快捷键、附加文本。
- 最多 32 条事件，每条有独立全局快捷键；按住不会连发，触发时不会抢占目标窗口焦点。
- 使用 .NET 内置 `EventSource` 发送自描述 ETW 事件，不需要 `mc.exe`、manifest 安装或第三方库。
- 目标框架为 **.NET 8**（`net8.0-windows`）：可在 .NET 8 及更高版本的 Desktop Runtime 上运行，不再要求 .NET 11。
- **适配现有 xperf 采集脚本**：主界面常驻显示 xperf Provider 标识，实时显示是否已有匹配的采集会话连接；自定义 Provider 后标识同步更新。
- **必要日志落盘**：启动/退出、配置、热键、采集连接变化、每次标记触发及结果、异常写入本地日志；有大小上限与自动滚动，不依赖 ETW 会话，可作为轻量定位手段。
- 纯 WPF 内置控件、无定时器、无轮询、无后台扫描、只保留每行最近一次操作状态；无任何 NuGet 运行时依赖。

## 环境要求

- Windows 10/11。
- [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) 或更高版本的 Desktop Runtime（运行已发布程序）；从源码构建需要 .NET 8 SDK 或能够面向 `net8.0-windows` 的更新 SDK。
- 只有**启动/停止 ETW 采集**需要管理员权限；标记工具本身以普通用户权限运行（`asInvoker`）。

## 下载

GitHub 仓库：[AiProgram/WinETWTools](https://github.com/AiProgram/WinETWTools)

从 [Releases](https://github.com/AiProgram/WinETWTools/releases/latest) 下载对应架构的压缩包，解压后运行其中的 `EtwMarker.exe`：

| 平台 | 发布产物 | 运行时要求 |
|---|---|---|
| Windows ARM64 | [EtwMarker-1.3.0-win-arm64.zip](https://github.com/AiProgram/WinETWTools/releases/download/v1.3.0/EtwMarker-1.3.0-win-arm64.zip) | [.NET 8 Desktop Runtime (ARM64)](https://dotnet.microsoft.com/download/dotnet/8.0) 或更高 ARM64 版本 |
| Windows x64 | [EtwMarker-1.3.0-win-x64.zip](https://github.com/AiProgram/WinETWTools/releases/download/v1.3.0/EtwMarker-1.3.0-win-x64.zip) | [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0) 或更高 x64 版本 |

两个产物都是框架依赖版（framework-dependent），不内置 .NET 运行时。应用配置了 `RollForward=Major`：机器上装有 .NET 8、9、10 或 11 的对应架构 Desktop Runtime 任意一个即可运行，优先使用 .NET 8。Windows 11 ARM64 上的 x64 模拟环境请选择 x64 包并安装 x64 Desktop Runtime。

## 快速开始：接入 `catchWindowsVMPerf.bat` 的 xperf 采集

`catchWindowsVMPerf.bat` 使用两段式 xperf：

- **NT Kernel Logger**：`xperf -on "%FLAGS%" ...`，`FLAGS` 是内核标志，不接收用户态 Provider。
- **用户态会话 `CatchUser`**：`xperf -start %USERSESS% -on "%PROVIDERS%" -f "%USCRATCH%"`，Win32k/DWM/DXGI 等用户态 Provider 放在这里。
- 结束时先 `xperf -stop CatchUser`、`xperf -stop`，再 `xperf -merge "%SCRATCH%" "%USCRATCH%" "%OUT%"`。

EtwMarker 是用户态 `EventSource` 自描述 Provider，**不能加入内核 `FLAGS`**；正确位置是 `PROVIDERS` 列表，由 `CatchUser` 采集，并随脚本原有的 `xperf -merge` 一起并入最终 ETL，不需要修改合并逻辑。

### 1. 在现有 xperf 脚本里追加一行（只需改一次）

在 `catchWindowsVMPerf.bat` 原有 `PROVIDERS` 赋值之后追加（默认 Provider/Keywords 对应）：

```bat
rem EtwMarker: 用户态自描述 ETW 标记；格式为 GUID:Keywords:Level，GUID 不带花括号
set "PROVIDERS=%PROVIDERS%+8f2c1f3e-6a0b-4c1d-9e2f-1a2b3c4d5e6f:0x1:5"
```

追加后相关部分应为：

```bat
set "PROVIDERS=Microsoft-Windows-Win32k"
set "PROVIDERS=%PROVIDERS%+Microsoft-Windows-Dwm-Core"
set "PROVIDERS=%PROVIDERS%+Microsoft-Windows-DXGI"
set "PROVIDERS=%PROVIDERS%+Microsoft-Windows-DxgKrnl"
set "PROVIDERS=%PROVIDERS%+Microsoft-Windows-D3D9"
set "PROVIDERS=%PROVIDERS%+8f2c1f3e-6a0b-4c1d-9e2f-1a2b3c4d5e6f:0x1:5"
```

标识语法来自 `xperf -help start` 的用户态 Provider 格式 `(GUID|KnownProviderName|*EventSourceProviderName)[:Flags[:Level[:Options]]]`：

| 部分 | 默认值 | 含义 |
|---|---|---|
| `GUID` | `8f2c1f3e-6a0b-4c1d-9e2f-1a2b3c4d5e6f` | EtwMarker Provider 身份；**这里必须是不带花括号的 GUID**。带花括号的 `{GUID}:0x1:5` 会被 xperf 报 `无效标志 (0x3ec)`。也不要用 `*名称`，它会按名称推导出另一个 GUID |
| `Flags` / Keywords | `0x1` | 启用此关键字掩码，必须与工具配置有交集 |
| `Level` | `5` | Verbose，覆盖 EtwMarker 事件的 Informational=4 |

工具界面右下角的 **“复制 xperf 标识”** 复制的就是 `GUID:0x{Keywords}:5` 这一段（GUID 不带花括号）；默认即 `8f2c1f3e-6a0b-4c1d-9e2f-1a2b3c4d5e6f:0x1:5`。自定义 Provider 后，从界面复制最新标识替换 bat 中这一行，然后重新运行脚本。Provider 名称 `EtwMarker-Repro` 只是辅助标识，xperf 这一行用 GUID 匹配。

**不想修改现有脚本时**，也可以另开一个只属于 EtwMarker 的用户态 xperf 会话，最后再合并 ETL（这种方式同样适用于只有内核会话的 `collectWinPerf.bat`）：

```bat
:: 管理员终端；三个会话彼此独立，可先启动本会话，再运行你的采集脚本
xperf -start EtwMarkerUser -on "8f2c1f3e-6a0b-4c1d-9e2f-1a2b3c4d5e6f:0x1:5" -f "%TEMP%\EtwMarker_xperf.etl"
:: 运行采集脚本并复现、按快捷键；脚本结束后停止 EtwMarker 会话
xperf -stop EtwMarkerUser
xperf -merge "C:\Users\User\MyCode\traces\catch_你的时间戳.etl" "%TEMP%\EtwMarker_xperf.etl" "C:\Users\User\MyCode\traces\merged_with_markers.etl"
```

`xperf -merge` 可以合并已有的最终 ETL 与 EtwMarker 的独立 ETL。若直接把标识加入 `catchWindowsVMPerf.bat` 的 `PROVIDERS`，则无需这条额外合并命令。xperf 命令通常需要管理员权限；脚本原本的提权、停止和清理逻辑保持不变。

### 2. 启动工具，观察界面的采集标识

运行工具（启动先后均可）：

双击 `dist\EtwMarker\EtwMarker.exe`，或从源码运行：

```powershell
dotnet run --project .\src\EtwMarker.App\EtwMarker.App.csproj -c Release
```

主界面 Provider 卡片现在会显示：

- **`未连接采集`（琥珀色）**：当前没有 Level、Keywords 同时匹配的 ETW 会话订阅此 Provider。此时按快捷键**不会被记录**，事件行也会给出橙色警告；请检查 bat 是否已追加正确的 xperf 标识、`CatchUser` 是否成功启动、是否重新运行了 bat。
- **`已连接采集`（绿色）**：已有匹配的 ETW 会话（修改后的 `CatchUser`、独立 `EtwMarkerUser`、logman 或 WPR）启用了此 Provider。现在触发的事件会交给 ETW 写入 trace。
- **`xperf 采集标识`**：始终显示当前配置对应的 `GUID:0xKeywords:5`（GUID 不带花括号）。点击 **“复制 xperf 标识”** 可复制它；修改设置后该标识和复制内容自动更新。
- **“复制 logman 命令”**：仍保留，用于不想用 xperf 时单独生成 logman 启动命令。

徽标变化由 `EventSource.OnEventCommand` 的 Enable/Disable 通知驱动，没有定时轮询。它表示“匹配的采集会话已启用此 Provider”，不代表 ETL 已经停止落盘或 WPA 已成功解析；最终请打开合并后的 ETL 查看事件。

首次启动不需要任何设置，窗口会显示 `4/4 个全局快捷键生效`。确认徽标为绿色的“已连接采集”后，把焦点切到正在复现的程序，执行拖动等操作时按对应快捷键即可：

| 序号 | 显示名称 | ETW 事件名 | 默认快捷键 | 默认 payload |
|---|---|---|---|---|
| 01 | 拖动开始 | `DragStart` | `Ctrl+Alt+1` | `drag` |
| 02 | 拖动结束 | `DragEnd` | `Ctrl+Alt+2` | `drag` |
| 03 | 操作开始 | `OperationStart` | `Ctrl+Alt+3` | `operation` |
| 04 | 操作结束 | `OperationEnd` | `Ctrl+Alt+4` | `operation` |

例如在拖动开始瞬间按 `Ctrl+Alt+1`，松开鼠标时按 `Ctrl+Alt+2`。也可以在工具界面直接点某一行的 **“发送”** 按钮（快捷键被其他程序占用时的备用方式）。

- 发送成功时该行显示绿色“已发送到 ETW · 时:分:秒.毫秒”。
- 全局快捷键由 `RegisterHotKey(..., MOD_NOREPEAT)` 注册，在目标程序前台时生效，不激活工具窗口；工具最小化后仍有效，关闭程序即注销。
- 某条快捷键若已被别的程序占用，只影响该条注册，该行会显示红色错误，其余快捷键和“发送”按钮仍可用。到设置里换一个组合即可。

### 3. 停止采集并在 WPA 中查看

使用改好的 `catchWindowsVMPerf.bat` 时，按脚本原有提示复现完后按任意键（或等待 `catchWindowsVMPerf.bat 30` 的定时结束）。脚本会停止 `CatchUser` 与内核会话并合并出 `traces\catch_<时间戳>.etl`，其中即包含 EtwMarker 事件。若采用独立 `EtwMarkerUser` 会话，按上一节先停止该会话再执行 `xperf -merge`。

用 Windows Performance Analyzer 打开**最终的合并 ETL**，查看 **Generic Events**，按 Provider `EtwMarker-Repro`（或你的自定义名称/GUID）或事件名过滤。每条事件包括：

- ETW 头自动提供的时间戳、进程 ID、线程 ID、CPU 等（不用在 payload 里重复）。
- 自定义事件名，例如 `DragStart`、`DragEnd`。
- 两个自描述字符串字段：`label`（显示名称）和 `payload`（附加文本）。

`DragEnd` 的时间戳减去同一次拖动的 `DragStart` 时间戳，就是该次拖动的精确耗时；同一时间轴上的 DPC/ISR、线程调度、磁盘 IO、窗口操作等事件可以直接对齐到这段区间。`payload` 可写入 `case-42` 之类复现用例标识，`label` 可按需要写成更细的中文说明。

### 不使用 xperf 时的独立采集方式

若只需要 EtwMarker 的标记，不需要内核/UI 追踪，可用下面任一种方式，不必修改任何 bat：

**WPR：只采集本工具的 Provider**

```powershell
wpr -start .\scripts\EtwMarker.wprp -filemode
# 执行复现和打标记；ETL 输出目录需已存在
wpr -stop C:\traces\etwmarkers.etl
```

**logman：一条命令完成用户态 ETW 采集**

```bat
logman start EtwMarkerTrace -p "{8f2c1f3e-6a0b-4c1d-9e2f-1a2b3c4d5e6f}" 0x1 5 -o "%TEMP%\EtwMarker.etl" -ets
:: 执行复现和打标记
logman stop EtwMarkerTrace -ets
```

界面上的 **“复制 logman 命令”** 会按当前实际配置生成 `logman start` 命令并复制到剪贴板，自定义 Provider 后不用手动拼写 GUID/Keywords。这些采集方式产出的 ETL 若要与现有 bat 的 ETL 合并，同样使用 `xperf -merge` 把两/三个输入 ETL 写成新的输出 ETL。界面里的命令和配置文件不会自动执行任何提权操作。

## 设置：全部可选，默认值固定

点击主界面右上角 **“设置”** 打开编辑窗口，所有修改先停留在副本上，只有点击 **“应用”** 才会校验、保存并生效；“取消”不影响正在运行的配置。

![设置界面](docs/screenshots/settings.png)

### Provider

首次打开时已预填固定默认值：

| 字段 | 默认值 | 说明 |
|---|---|---|
| Provider 名称 | `EtwMarker-Repro` | 自描述事件的辅助标识，须为 ASCII 字母/下划线开头，可含数字、`.`、`_`、`-`，最长 128 字符 |
| Provider GUID | `8f2c1f3e-6a0b-4c1d-9e2f-1a2b3c4d5e6f` | ETW 实际匹配身份，可填带/不带花括号或大括号的标准 GUID，不能为空 GUID |
| Keywords | `0x1` | 十六进制，非 0，只使用低 48 位（最大 `0x0000FFFFFFFFFFFF`）；采集端必须包含匹配位 |

直接使用默认值即可，不需要先进入设置保存。自定义后：

- 主界面 **“xperf 采集标识”** 和 **“复制 xperf 标识”** 会自动换成新的 GUID/Keywords；把 bat 中那行 EtwMarker 标识替换为最新值，并重新启动采集会话。旧 xperf 会话仍在按旧 GUID/Keywords 采集，不会自动跟随配置变化。
- 点击 **“复制 logman 命令”**，生成的 logman 命令会自动换成新的 GUID/Keywords。
- 使用 WPR 时编辑 [scripts/EtwMarker.wprp](scripts/EtwMarker.wprp)：`EventProvider` 的 `Name` 填自定义 GUID，`Keywords/Keyword` 的 `Value` 填自定义 Keywords；Level 保持 `5` 即可。`Provider 名称` 仅为标识，ETW 采集按 GUID 匹配。

### 事件与快捷键

- **显示名称**：必填，最长 64 字符，不能含换行等控制字符；同时写入事件的 `label`。
- **ETW 事件名**：必填，以 ASCII 字母或下划线开头，只能含字母、数字、`.`、`_`、`-`，最长 64 字符。多条事件可以共用同一个 ETW 事件名（例如用 `label`/`payload` 区分）。
- **全局快捷键**：点击输入框后直接按组合键。至少包含 `Ctrl`、`Alt`、`Shift`、`Win` 之一；主键支持 `A–Z`、`0–9`、`F1–F24`、`Num0–Num9`、方向键、`Insert`、`Delete`、`Home`、`End`、`PageUp`、`PageDown`、`Space`、`Enter`、`Tab`、`Backspace`、`Esc`、`Pause`、`PrintScreen`。组合键全局唯一，不能重复；规范化显示顺序为 `Ctrl+Alt+Shift+Win+主键`。
- **附加文本（payload）**：可选，最长 1024 字符，不能含换行等控制字符。
- “+ 添加事件”会加入一条新标记，其快捷键为空，需要点入快捷键框按一个组合键后才能应用；最多 32 条、至少保留 1 条。“移除”只改编辑区，点击“应用”才生效。“恢复默认”一键还原全部默认 Provider 和四条默认事件，同样需要点击“应用”。

如果输入无效，窗口底部会直接列出具体原因，例如 `Keywords 不能为 0`、重复的快捷键、非法的事件名；无效配置不会关闭窗口，也不会覆盖正在使用的配置或磁盘上的文件。

### 配置保存在哪里

工具把实际生效的配置保存为 UTF-8 JSON（中文不转义），默认位置按以下顺序解析：

1. 环境变量 `ETWMARKER_CONFIG` 指定的路径（绝对化后使用；便于自动化测试、便携或多实例部署）。
2. `%LOCALAPPDATA%\EtwMarker\config.json`，前提是该目录可创建且实际可写。
3. 上述目录不可写时（受限账户、沙箱等），自动退回到可执行文件旁的 `EtwMarker.config.json`。

解析路径时只做一次可写性探测，不会在未保存时生成配置文件。没点“应用”前一直使用默认值。保存采用“写同目录临时文件 → 原子替换”，校验失败不会破坏旧文件。若启动时配置损坏或内容无效，工具回退到默认值并在底部以橙色提示，且不会自行覆盖原文件。

示例（工具写出的格式）：

```json
{
  "provider": {
    "name": "Contoso-Repro-Test",
    "guid": "3d8ad2c9-a4f6-4a84-b6d9-5f6e7a8b9c0d",
    "keywords": 42
  },
  "events": [
    {
      "id": "drag-start",
      "label": "拖动开始 · 用例 42",
      "eventName": "Drag.Start-v1",
      "hotkey": "Ctrl+Alt+Shift+F9",
      "payload": "case-42"
    }
  ]
}
```

其中 Keywords `42` 即十六进制 `0x2A`，设置界面以十六进制显示/输入。JSON 支持 `//` 注释和尾逗号，读取时大小写不敏感并做与界面相同的校验和规范化。

## ETW 事件结构

- Provider：默认名称 `EtwMarker-Repro`，GUID `8f2c1f3e-6a0b-4c1d-9e2f-1a2b3c4d5e6f`，可配置。
- 事件级别：`Informational (4)`；采集 Level `5 (Verbose)` 可覆盖。
- Keywords：配置值（默认 `0x1`）；采集会话的 Keywords 掩码必须与其有交集。
- 事件类型：EventSource 自描述事件（运行时按配置写事件名，字段结构固定且稳定，不依赖 ETW manifest 注册）。
- Payload schema（顺序固定）：

| 字段 | CLR 类型 | 来源 |
|---|---|---|
| `label` | `String` | 该事件的“显示名称” |
| `payload` | `String` | 该事件的“附加文本”，可为空字符串 |

应用的做法是：每次按键/点击只调用一次发射器的 `Write`，ETW 在写入时打上自己的精确时间戳；工具不采集应用自身耗时、不缓冲批量事件，也不修改任何其他模块的 ETW 发射。

## 日志落盘：轻量定位与工具自身排查

从 v1.3.0 开始，工具把必要运行信息追加写入本地 UTF-8 文本日志。日志独立于 ETW：没有启动 WPR/logman/xperf 会话时，仍能看到工具是否启动、配置/快捷键是否生效、在什么时刻触发了哪条标记，以及为什么标记没有进入 trace。它不是 ETW 的替代品，而是更轻量的第一层定位和采集链路排查手段。

### 写到哪里

日志目录按以下顺序解析，文件名为 `EtwMarker.log`：

1. 环境变量 `ETWMARKER_LOG_DIR` 指定的目录（自动绝对化；适合重定向到自己的诊断目录）。
2. `%LOCALAPPDATA%\EtwMarker\logs\EtwMarker.log`（该目录实际可创建、可写时）。
3. 程序所在目录的 `logs\EtwMarker.log`（便携/受限环境回退；本次开发机上即走此路径）。
4. 以上均不可写时回退到 `%TEMP%\EtwMarker\logs\EtwMarker.log`。

主界面就绪状态的鼠标提示会显示当前日志文件路径。若启动时日志落盘已失败，底部状态会显示“日志文件写入失败”，鼠标悬停可看到路径和错误；ETW 标记、热键和配置功能不受影响，不会因为磁盘/权限问题崩溃。

### 记录什么

每条一行，含本地时间与 UTC 偏移（毫秒）、级别、类别、事件和 `key=value` 字段。字符串字段用双引号包裹，内部的反斜杠、双引号、CR/LF 等做转义，保证异常堆栈也不会把一行拆成多行。

| 类别 | 级别 | 记录时机与主要字段 |
|---|---|---|
| `App` | INFO / ERROR | 启动（版本、运行时、系统版本、PID、日志路径）、正常退出（PID）、未处理的 UI 异常 |
| `Config` | INFO / WARN / ERROR | 启动时从默认值或文件加载（路径、Provider、事件数）、读取/保存失败、应用成功（是否切换 Provider、事件数） |
| `Emitter` | INFO / ERROR | Provider 创建；切换 Provider 失败并恢复旧运行时的原因 |
| `Collector` | INFO / WARN | 匹配采集会话从未知/未连接到已连接，或从已连接到未连接（含 Provider GUID、Keywords、前后状态） |
| `Hotkey` | INFO / WARN | 每条全局快捷键注册成功（事件名、组合键、ID）或失败（Win32 错误码、原因、备用按钮仍可用） |
| `Marker` | INFO / WARN / ERROR | 每次触发标记：`via=hotkey/button`、事件 ID/ETW 事件名、`label`、`payload`、结果 `Sent` / `NoListener` / 异常 |
| `CaptureGuide` | INFO / WARN | 从界面复制 xperf 标识或 logman 命令成功/失败（用于确认用户实际复制的是哪一版采集标识） |

`Marker` 行同时是一种轻量标记流水：`outcome="Sent"` 表示已交给匹配的 ETW 会话，`outcome="NoListener"` 表示当时没有采集端、事件**没有进入 trace**，`via` 可区分全局快捷键和界面按钮。日志不会记录连续按键内容、剪贴板全量内容或网络数据；但 `label`、`payload` 按用户配置原样落盘，可能包含用例编号等业务信息，请按普通诊断日志管理。

实际写出的示例（路径和 PID 随运行变化）：

```text
2026-12-29T22:32:17.674+08:00 [INFO] App: Started version="1.3.0" runtime="11.0.0" os="Microsoft Windows NT 10.0...." processId=10188 logFile="...\\logs\\EtwMarker.log"
2026-12-29T22:32:17.683+08:00 [INFO] Config: Loaded source="built-in defaults" path="...\\EtwMarker.config.json" providerName="EtwMarker-Repro" providerGuid="8f2c1f3e-6a0b-4c1d-9e2f-1a2b3c4d5e6f" keywords="0x1" events=4
2026-12-29T22:32:17.696+08:00 [WARN] Collector: No matching ETW session; triggered markers will not be recorded connected=false previous="unknown" providerName="EtwMarker-Repro" providerGuid="8f2c1f3e-6a0b-4c1d-9e2f-1a2b3c4d5e6f" keywords="0x1"
2026-12-29T22:32:17.908+08:00 [INFO] Hotkey: Registered eventName="DragStart" shortcut="Ctrl+Alt+1" id=1
2026-12-29T22:32:34.643+08:00 [WARN] Marker: Triggered but not recorded: no matching ETW session via="button" eventId="drag-start" eventName="DragStart" label="拖动开始" payload="drag" outcome="NoListener"
2026-12-29T22:32:35.074+08:00 [INFO] CaptureGuide: Copied xperf provider spec spec="8f2c1f3e-6a0b-4c1d-9e2f-1a2b3c4d5e6f:0x1:5"
2026-12-29T22:32:35.528+08:00 [INFO] App: Stopped processId=10188
```

### 大小、轮转与可靠性

- 每次写入以追加方式打开文件、写完整一行后立即刷新并关闭，不常驻句柄、不缓冲丢日志，可用文本编辑器、`Get-Content -Wait` 或 `tail` 实时查看。
- 单文件上限 **2 MiB**，最多保留 **4 个文件**：当前 `EtwMarker.log` 与 `EtwMarker.log.1`、`.2`、`.3`，合计最多约 **8 MiB**；超过上限时自动滚动覆盖最旧备份。可用 `ETWMARKER_LOG_DIR` 改变位置，如需清理可直接删除旧文件。
- 单条超大记录（例如特别长的异常堆栈）仍会完整写入，下一次写入时再按上限滚动，避免丢失关键错误。
- 写入使用进程内锁串行化，多个线程同时记录不会交错半行。日志失败只记录在内存 `LastError`/失败计数并提示界面，不抛出到热键、ETW 或配置流程。
- 日志实现是 Core 内置的轻量类，无第三方日志包、无后台日志线程、无定时器；不增加常态 CPU 轮询。

## 构建、发布与测试

```powershell
# 还原、编译整个解决方案（Core + WPF App + Tests）
.\build.ps1
# 等价于：dotnet build .\EtwMarker.slnx -c Release

# 运行全部单元测试（返回码 0 = 全部通过）
.\test.ps1
# 等价于：dotnet run --project .\tests\EtwMarker.Tests\EtwMarker.Tests.csproj -c Release

# 只跑名称匹配的测试，例如热键相关
.\test.ps1 -Filter Hotkey

# 发布框架依赖版（附带 README、LICENSE、截图和默认 WPR 配置）
.\publish.ps1 -Runtime win-arm64 -Output dist\EtwMarker-arm64
.\publish.ps1 -Runtime win-x64   -Output dist\EtwMarker-x64

# 在哪种机器上运行，就需要对应架构的 .NET 8 或更高版本 Desktop Runtime
```

### 测试套件

测试项目 [tests/EtwMarker.Tests](tests/EtwMarker.Tests) 是**零第三方依赖**的自包含单元测试可执行程序（没有引入 xUnit/MSTest 等测试包）。它自动发现带 `[Test]` 的方法、逐个隔离执行、汇总耗时并以进程退出码表示成功/失败。当前共 **73 项**，全部通过，耗时约 0.4 秒，覆盖：

- **默认值**：固定 Provider 名称/GUID/Keywords、四条默认事件内容、每次返回独立可变实例。
- **Provider/事件校验**：名称语法与边界长度、空 GUID、Keywords 范围；事件数量上下限、ID 重复、显示名、事件名语法、payload 长度、控制字符、快捷键格式与规范化后重复检测等。
- **配置规范化与持久化**：trim、快捷键排序/别名归一、GUID 格式、中文可读 JSON、无 BOM、原子保存、无效保存不覆盖旧文件、损坏 JSON/字段类型错误/语义错误处理、手写 JSON 注释与尾逗号、配置路径选择与回退（含环境变量覆盖）。
- **热键**：修饰键/虚拟键数值与 Win32 一致；大小写、别名、空白、规范顺序；全部字母/数字/F1–F24 与常用导航键；非法组合拒绝；值相等性；真实调用 `user32!RegisterHotKey` 验证独占性、错误码 1409、注销后可重新注册等。
- **ETW 发射器（进程内 `EventListener` 真实捕获）**：默认与自定义 Provider 名称/GUID；自定义 Keywords（含 0x2、0x10、0x2A 和变更后重建）；事件名、Informational 级别、payload 字段名/顺序/中文/空值；多条事件按序到达且同名事件可重复发送；无监听返回 `NoListener`；监听释放后的状态；Keywords 不匹配或只订阅 Warning 及以上时不会误报已发送；同一身份注销后可重建；释放后拒绝使用；非法构造参数；采集端启用/停用 Provider 时通过 `EmissionAvailabilityChanged` 实时通知界面（不依赖轮询）。
- **采集命令与标识生成**：logman 默认/自定义 GUID 与 Keywords、停止命令；xperf 标识 `GUID:0xKeywords:5`（明确验证 GUID 不带花括号，避免 xperf `0x3ec`）、可直接追加到 `PROVIDERS` 的批处理赋值语句（默认和自定义 Provider）；非法 Provider 拒绝。
- **日志落盘（v1.3.0 新增 11 项）**：UTF-8 无 BOM 文本与 CRLF、时间和字段格式、中文原样落盘、引号/反斜杠/换行与异常堆栈转义、追加模式、按大小滚动及备份代数上限、单文件模式、超长单行不丢弃、8 路并发 200 条不交错、不可写目录不抛异常且不影响调用方、非法参数、日志路径优先级与环境变量覆盖。

测试不使用真实管理员 ETW 会话；ETW 发射通过 .NET `EventListener` 订阅同一 `EventSource` 并检查实际派发的事件元数据与 payload。全局热键测试用当前测试线程注册，不改动其他窗口。

### 本次实际验证范围

- 编译 0 警告、0 错误；73/73 单元测试通过。当前机器只有 .NET 11 运行时，测试通过 `RollForward=Major` 在 11.0.0 上执行；目标框架仍为 `net8.0` / `net8.0-windows`。
- 真实启动 WPF 窗口并检查了开发机 150% DPI 下的布局（最终 PNG 为 1050×1035 物理像素）：按钮发送、真实键盘输入全局快捷键（仅对应事件行更新）、设置窗口修改 Provider/事件/快捷键、无效 Keywords 被拦截、取消不生效、应用后配置写入并可跨重启恢复、剪贴板命令随自定义配置变化。v1.1 界面还实测了常驻的 xperf 标识与“未连接采集”徽标、复制默认标识，以及把 Provider 改为自定义 GUID/Keywords `0x2A` 后界面与剪贴板立即更新。快捷键独占注册与占用错误码由单元测试中的真实 `RegisterHotKey` 调用验证；绿色“已连接采集”的状态切换路径由 `EventListener` 的启用/停用回调单元测试验证。
- 根据真实管理员 xperf 运行的反馈修正了 v1.1.1：带花括号的 `{GUID}:0x1:5` 会被 xperf 拒绝并返回负 HRESULT。现在标识改为不带花括号的 `8f2c1f3e-6a0b-4c1d-9e2f-1a2b3c4d5e6f:0x1:5`；非管理员探针下该写法已进入权限检查（0x5 Access Denied），而带花括号版本在同样位置即报格式错误（0x3ec）。`catchWindowsVMPerf.bat` 同时改用 `if not "%ERRORLEVEL%"=="0"`，演练确认能正确拦截负 HRESULT，失败时不会误打印 marker 已启用。
- v1.2.0 降级验证：用 .NET SDK 11 面向 `net8.0` / `net8.0-windows` 编译 0 警告，并在实际的 .NET 8.0.34 ARM64 运行时（非 .NET 11）上跑完当时全部 62 项单元测试；动态生成的自定义 Provider 名称/GUID、自描述事件、Keywords/Level 过滤、启用/停用通知全部通过。WPF 窗口也在 .NET 8 运行时下实际启动并点击“发送”验证，不再需要 .NET 11。
- v1.3.0 日志验证：真实启动 WPF 后，在本地受限环境自动回退到程序目录 `logs\EtwMarker.log`，日志实际包含启动版本/运行时/PID、默认配置加载、Emitter 创建、初始采集状态、4 条热键注册、点击“发送”产生的 `[WARN] Marker ... outcome="NoListener"`、复制 xperf 标识和 `App: Stopped`；正常退出，随后用 `Get-Content` 从磁盘读到完整记录。日志写入失败路径由单元测试覆盖，不阻断业务。
- 当前会话不是管理员，`logman`/`wpr` 拒绝启动 ETW 会话，因此**没有在本机实际产出一个包含本工具事件的 ETL 并在 WPA 中打开**；ETW 内核态落盘由 Windows 标准 ETW 机制负责，WPR 配置已能被 WPR 解析到 profile 名称。首次使用请在有管理员权限的终端按“快速开始”验证一次贵环境的采集链路。

## 项目结构

```text
EtwMarker/
├─ EtwMarker.slnx
├─ build.ps1 / test.ps1 / publish.ps1
├─ scripts/EtwMarker.wprp              # 默认 Provider 的最小 event-only WPR 配置
├─ docs/screenshots/                   # 实际运行窗口截图
├─ src/EtwMarker.Core/                 # 无 UI 依赖的核心库
│  ├─ ProviderSettings.cs / EventDefinition.cs / MarkerConfiguration.cs
│  ├─ Validation/ConfigurationValidator.cs
│  ├─ Storage/ConfigurationStore.cs    # 原子 JSON 存储、路径解析/回退
│  ├─ Logging/                         # 零依赖有界文件日志、UTF-8 行格式、日志路径解析
│  ├─ Hotkeys/                         # 热键解析、虚拟键表、Win32 RegisterHotKey
│  ├─ Emission/EtwMarkerEmitter.cs     # 动态 Provider + 自描述 ETW 事件
│  └─ CaptureCommandBuilder.cs
├─ src/EtwMarker.App/                  # WPF 界面
│  ├─ MainWindow.xaml(.cs)             # 快速发送区、WM_HOTKEY、运行时切换
│  ├─ SettingsWindow.xaml(.cs)         # 设置编辑、快捷键录入、校验
│  ├─ Themes/Styles.xaml
│  └─ ViewModels/
└─ tests/EtwMarker.Tests/              # 零依赖测试运行器与 73 项测试
```

## 设计取舍

- 只做“标记”这一件事：不内置抓包、不常驻托盘、不开机自启、不保存事件历史；采集由外部 xperf（如 `CatchUser`）、logman 或 WPR 会话负责，工具退出即停止响应热键、释放 ETW Provider。
- 先启动采集端时，ETW 会按 GUID/Keywords/Level 实时启用 Provider；后启动采集端也可行。界面通过 `EventSource.OnEventCommand` 的启用/停用通知即时刷新徽标，并通过 `EventSource.IsEnabled(Informational, keywords)` 判断当前是否真有匹配订阅，避免没有采集时误报“已成功写入 trace”。
- 动态 Provider 身份：.NET 8 的 `EventSource` 没有可在运行时传入名称/GUID 的公共构造函数，因此 v1.2.0 使用内置 `System.Reflection.Emit` 在内存中生成一个极小的 `EventSource` 子类，通过 `EventSourceAttribute(Name, Guid)` 传入配置，并重写 `OnEventCommand` 转发采集状态通知；不落盘、不依赖第三方库。事件名与字段仍通过公开的自描述 `Write(eventName, options, data)` 发出，所以新增事件只改配置，不需要重新编译或安装 manifest。
- v1.2.0 将 `TargetFramework` 从 `net11.0-windows` 降为 `net8.0-windows`，并启用 `RollForward=Major`；64 位与 ARM64 产物分别发布。降级只改变了 Provider 的动态构造方式，ETW 事件名、字段和采集标识完全不变。
- 资源占用：空闲时无定时器/后台线程，实测本机 Windows ARM64、150% DPI 下稳定后约 110 MB 工作集、约 80 MB 私有内存、启动后空闲 CPU 基本为 0；这些数值随 .NET 运行时版本、架构和显示缩放变化。若需要重负载长时间抓取，请用专业性能工具并在复现结束后关闭本工具。
