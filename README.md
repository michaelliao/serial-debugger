<a name="English"></a>

English | [中文](#中文)

# Serial Debugger

A lightweight Windows application for debugging serial port communication. Send and receive data over a serial port in either text or hex format, with timestamps and persistent settings.

![img](app.png)

## Features

- Open/close any available COM port with one click
- Configurable baud rate, data bits, parity, stop bits, encoding, and newline
- Dual input modes — type plain text or paste raw hex (with or without spaces); the two views stay in sync
- Dual display panes showing sent (`>>`) and received (`<<`) data side-by-side in both text and hex, timestamped to the millisecond
- Auto-break grouping: bursts arriving within the configured interval are concatenated for readability
- Non-blocking send/receive on background threads with thread-safe UI updates
- Optional CRC32 on sent data — with **Add CRC** set to `CRC32`, every send ends with a 4-byte checksum; received data is never checked
- Live `SentCount` / `ReceivedCount` status
- Settings auto-persist to `%AppData%\\SerialDebugger\\settings.json` and reload on next launch
- Session logs — each open-port session records the received stream to `~/.serial-debugger/` in raw and hex form; logs older than 30 days are cleaned up on startup
- Hot-unplug detection — closes the port and notifies you if the device is removed while open

## Requirements

- Windows 10 / 11

## Download Release

The compiled binary can be downloaded from [Github](https://github.com/michaelliao/serial-debugger/releases/latest).

## Build from Source

```powershell
git clone https://github.com/michaelliao/serial-debugger.git
cd serial-debugger
dotnet build -c Release
```

The compiled binary is placed under `bin\\Release\\net10.0-windows\\`. This is a framework-dependent build — it needs the .NET 10 runtime installed on the target machine.

To run from source:

```powershell
dotnet run
```

## Release a Standalone Build

To produce a single self-contained folder that runs on any Windows 10/11 machine without the .NET runtime installed:

```powershell
dotnet publish -c Release -r win-x64 --self-contained -o publish
```

Output goes to `publish`. Trimming is enabled for Release, so the bundle is around **40 MB** (versus ~110 MB untrimmed). Ship the whole folder — `SerialDebugger.exe` won't run without the sibling DLLs.

### Why is the csproj configured this way?

`SerialDebugger.csproj` enables trimming for Release with these knobs:

- `PublishTrimmed=true` + `TrimMode=full` — removes unreferenced code from every assembly.
- `_SuppressWinFormsTrimError=true` — WinForms refuses to trim by default; this acknowledges the risk.
- `CustomResourceTypesSupport=true` — keeps the binary resource deserializer (needed for the embedded `labelRefresh.Image` in `MainForm.Designer.cs`).
- `TrimmerRootAssembly` entries for `System.Resources.Extensions`, `System.Drawing`, `System.Drawing.Common` — these assemblies are referenced by *string name* from the embedded `.resources` blob, so the trimmer can't see they are needed.

## Troubleshooting

### Crash log

On any unhandled exception, the app writes a stack trace to:

```
%AppData%\\SerialDebugger\\crash.log
```

If `SerialDebugger.exe` exits silently or fails to launch, open that file first.

### "I changed the source code and the trimmed exe crashes"

Trimming is aggressive: any type or assembly that's only referenced *by name at runtime* (resx-embedded images, reflection, `Type.GetType(string)`, etc.) can be stripped from the published bundle. The fix loop:

1. Run the published exe; let it crash.
2. Open `%AppData%\\SerialDebugger\\crash.log` and look for `FileNotFoundException` (missing assembly) or `TypeLoadException` (missing type).
3. Add the missing assembly as a `TrimmerRootAssembly` in `SerialDebugger.csproj`, inside the Release-conditional `ItemGroup`:
   ```xml
   <ItemGroup Condition="'$(Configuration)' == 'Release'">
     <TrimmerRootAssembly Include="System.Resources.Extensions" />
     <TrimmerRootAssembly Include="The.Missing.Assembly" />
   </ItemGroup>
   ```

4. Republish and retest.

Common triggers when modifying the UI: dragging a new image control onto a form (resx adds a `System.Drawing.Bitmap` reference), adding a custom `TypeConverter`, calling `Encoding.GetEncoding("GBK")` without rooting `System.Text.Encoding.CodePages`, or pulling in a NuGet package that uses reflection internally.

If the crash loop becomes unmanageable, downgrade to safer trimming by editing `SerialDebugger.csproj`:

```xml
<TrimMode>partial</TrimMode>
```

That trims only assemblies marked `IsTrimmable`. The bundle grows to ~63 MB but the surface area for trim-related failures shrinks dramatically.

A debug build (`dotnet build` or `dotnet run`) does **not** trim, so it always reflects what the source code says. Use `dotnet run` to verify behaviour, then publish to verify trim-safety.

## Usage

1. Launch `SerialDebugger.exe`.
2. Pick a port from the dropdown (click **Refresh** if your device was plugged in after launch).
3. Set baud rate, data bits, parity, stop bits, encoding, and newline as needed.
4. Click **Open Port**.
5. Type into the text box, or paste a hex string like `48 65 6C 6C 6F` (whitespace is optional) into the hex box, then click **Send**.
6. Sent and received frames appear in their respective display panes with timestamps.

### Hex input rules

| Input                | Bytes                                    |
|----------------------|------------------------------------------|
| `48 65 6C 6C 6F`     | `48 65 6C 6C 6F`                         |
| `48656C6C6F`         | `48 65 6C 6C 6F`                         |
| `48656C6C6`          | `48 65 6C 6C 06` (trailing nibble = low) |
| `48656 C6C6F`        | `48 65 06 C6 C6 0F` (whitespace splits)  |

### CRC on sent data

Set **Add CRC** to `CRC32` to make every send end with a 4-byte checksum. The default is `None` (no CRC).

- Algorithm: CRC-32/MPEG-2 — polynomial `0x04C11DB7`, initial value `0xFFFFFFFF`, no reflection, no final XOR (see `Crc32.cs`). Reference value: `CRC32("123456789") = 0x0376E6E7`.
- The CRC is computed over the bytes being sent — for text input, after encoding and newline conversion — and is appended **big-endian** as the last 4 bytes. It applies to both the text and hex input tabs.
- The CRC is added at send time only. The input boxes never contain it, so switching tabs does not convert or duplicate it.
- The sent pane and `Sent` count show what went on the wire, CRC bytes included.
- Only outgoing data gets a CRC. Received data is displayed and logged as is; no CRC is verified.
- Empty input still sends nothing — no CRC-only frame is sent.

## Session Logs

Every time you open a port, a session log pair is reserved under `~/.serial-debugger/` (your user home directory, e.g. `C:\\Users\\you\\.serial-debugger`). The files are created when the first data is received — opening a port and closing it without any data leaves nothing behind:

- `YYYYMMDD-hhmmss-tx-plain.log` — the raw bytes exactly as received, no timestamps or markers
- `YYYYMMDD-hhmmss-tx-hex.log` — the same data as hex, `A1 B2 C3 ...`, 64 bytes per line

The timestamp prefix is the port-open time, so files sort chronologically by name and each session's plain/hex pair sits next to each other. The **View logs** link in the left panel opens the folder in Explorer.

On startup, log files older than 30 days are deleted automatically.

## Settings

User settings live at `%AppData%\\SerialDebugger\\settings.json`. They are validated on load — invalid values fall back to defaults and the file is rewritten.

| Key            | Default   | Notes                                           |
|----------------|-----------|-------------------------------------------------|
| `portName`     | `""`      | last selected port; preselected on next launch  |
| `baudRate`     | `921600`  | 1200 – 921600                                   |
| `dataBits`     | `8`       | 5 / 6 / 7 / 8                                   |
| `parity`       | `None`    | None / Even / Odd / Mark                        |
| `stopBits`     | `1`       | 1 / 1.5 / 2                                     |
| `textEncoding` | `UTF-8`   | ASCII / UTF-8 / UTF-16 / GBK / BIG5 / Shift JIS |
| `newLine`      | `LF`      | CR / LF / CRLF                                  |
| `autoBreak`    | `1000`    | 0 – 10000 ms grouping interval                  |
| `addCrc`       | `None`    | None / CRC32 — append 4-byte CRC to sent data   |

## License

Released under the [GNU GPL v3](LICENSE).

---

<a name="中文"></a>

[English](#English) | 中文

# 串口调试助手（Serial Debugger）

一款轻量级 Windows 串口通信调试工具。支持通过串口以文本或十六进制格式发送和接收数据，并提供毫秒级时间戳以及持久化配置功能。

![img](app.png)

## 功能特性

- 一键打开或关闭任意可用的 COM 串口
- 可配置波特率、数据位、校验位、停止位、字符编码和换行符
- 双输入模式：可以输入普通文本，也可以粘贴原始十六进制数据（可带空格，也可不带空格）；两种视图会保持同步
- 双显示面板：并排显示发送（`>>`）和接收（`<<`）的数据，同时提供文本和十六进制两种格式，并精确到毫秒的时间戳
- 自动分组：在设定的时间间隔内连续到达的数据会自动合并显示，便于阅读
- 在后台线程中执行非阻塞式收发操作，并以线程安全的方式更新 UI
- 可选的发送 CRC32：将 **Add CRC** 设为 `CRC32` 后，每次发送的数据末尾都会附带 4 字节校验；接收的数据不做校验
- 实时显示 `SentCount`（发送计数）和 `ReceivedCount`（接收计数）
- 设置自动保存到 `%AppData%\\SerialDebugger\\settings.json`，并在下次启动时自动加载
- 会话日志：每次打开串口都会记录接收到的数据流，同时保存原始格式和十六进制格式，存放在 `~/.serial-debugger/` 目录中；启动时自动清理超过 30 天的日志
- 热拔插检测：设备在串口打开期间被拔出时，自动关闭串口并发出通知

## 系统要求

- Windows 10 / 11

## 下载发布版本

编译好的程序可以从 [GitHub Releases](https://github.com/michaelliao/serial-debugger/releases/latest) 下载。

## 从源代码构建

```powershell
git clone https://github.com/michaelliao/serial-debugger.git
cd serial-debugger
dotnet build -c Release
```

编译生成的程序位于 `bin\\Release\\net10.0-windows\\` 目录下。这是一个依赖框架的构建版本，因此目标机器必须安装 .NET 10 运行时。

从源代码直接运行：

```powershell
dotnet run
```

## 发布独立运行版本

如果希望生成一个完整的独立目录，使程序可以在未安装 .NET 运行时的 Windows 10/11 机器上运行，可以执行：

```powershell
dotnet publish -c Release -r win-x64 --self-contained -o publish
```

输出文件位于 `publish` 目录。Release 构建启用了程序集裁剪，因此整个发布包大小约为 **40 MB**（未裁剪时约为 110 MB）。发布时需要提供整个目录，因为如果缺少同目录下的 DLL 文件，`SerialDebugger.exe` 将无法运行。

### 为什么要这样配置 csproj？

`SerialDebugger.csproj` 在 Release 配置下启用了程序集裁剪，主要使用了以下配置项：

- `PublishTrimmed=true` + `TrimMode=full`：从每个程序集移除未被引用的代码。
- `_SuppressWinFormsTrimError=true`：WinForms 默认不允许裁剪；该配置表示接受相应风险并抑制错误。
- `CustomResourceTypesSupport=true`：保留二进制资源反序列化功能（这是为了支持 `MainForm.Designer.cs` 中嵌入的 `labelRefresh.Image`）。
- `TrimmerRootAssembly` 中添加了 `System.Resources.Extensions`、`System.Drawing`、`System.Drawing.Common`：这些程序集通过嵌入的 `.resources` 资源文件中的*字符串名称*进行引用，因此裁剪器无法识别它们实际上是必需的。

## 故障排查

### 崩溃日志

发生任何未处理异常时，程序都会将堆栈跟踪写入：

```
%AppData%\\SerialDebugger\\crash.log
```

如果 `SerialDebugger.exe` 无提示地退出，或者无法启动，请首先检查这个文件。

### “修改源代码后，裁剪过的 exe 发生崩溃”

程序集裁剪具有较强的侵入性：任何仅在运行时通过*名称*引用的类型或程序集（例如 resx 中嵌入的图片、反射、`Type.GetType(string)` 等），都可能被从发布包中移除。可以按照以下步骤排查：

1. 运行发布后的 exe，让程序复现崩溃。
2. 打开 `%AppData%\\SerialDebugger\\crash.log`，查找 `FileNotFoundException`（程序集缺失）或 `TypeLoadException`（类型缺失）。
3. 在 `SerialDebugger.csproj` 中 Release 条件对应的 `ItemGroup` 内，将缺失的程序集添加为 `TrimmerRootAssembly`：
   ```xml
   <ItemGroup Condition="'$(Configuration)' == 'Release'">
     <TrimmerRootAssembly Include="System.Resources.Extensions" />
     <TrimmerRootAssembly Include="The.Missing.Assembly" />
   </ItemGroup>
   ```

4. 重新发布并测试。

修改 UI 时，以下操作比较容易引发此类问题：向窗体拖入新的图片控件（resx 会增加对 `System.Drawing.Bitmap` 的引用）、添加自定义 `TypeConverter`、调用 `Encoding.GetEncoding("GBK")` 却没有将 `System.Text.Encoding.CodePages` 添加为裁剪根程序集，或者引入了内部使用反射机制的 NuGet 包。

如果反复排查仍然难以解决，可以修改 `SerialDebugger.csproj`，降低裁剪强度，采用更安全的裁剪模式：

```xml
<TrimMode>partial</TrimMode>
```

该模式只会裁剪标记为 `IsTrimmable` 的程序集。发布包大小会增加到约 63 MB，但与裁剪相关的潜在故障范围会显著缩小。

Debug 构建（`dotnet build` 或 `dotnet run`）**不会执行程序集裁剪**，因此能够反映源代码本身的实际行为。建议先使用 `dotnet run` 验证功能，再通过发布构建验证裁剪兼容性。

## 使用方法

1. 启动 `SerialDebugger.exe`。
2. 从下拉列表中选择串口（如果设备是在程序启动后才插入的，请点击 **Refresh** 刷新列表）。
3. 根据需要设置波特率、数据位、校验位、停止位、字符编码和换行符。
4. 点击 **Open Port** 打开串口。
5. 在文本框中输入内容，或者在十六进制输入框中粘贴类似 `48 65 6C 6C 6F` 的十六进制字符串（空格可省略），然后点击 **Send** 发送。
6. 发送和接收的数据帧会分别显示在对应的面板中，并附带时间戳。

### 十六进制输入规则

| 输入内容             | 对应字节                                 |
|----------------------|------------------------------------------|
| `48 65 6C 6C 6F`     | `48 65 6C 6C 6F`                         |
| `48656C6C6F`         | `48 65 6C 6C 6F`                         |
| `48656C6C6`          | `48 65 6C 6C 06`（最后一个半字节作为低位） |
| `48656 C6C6F`        | `48 65 06 C6 C6 0F`（空格会分隔输入片段） |

### 发送数据的 CRC

将 **Add CRC** 设为 `CRC32` 后，每次发送的数据末尾都会附带 4 字节校验。默认值为 `None`（不添加 CRC）。

- 算法：CRC-32/MPEG-2——多项式 `0x04C11DB7`，初始值 `0xFFFFFFFF`，不反转，不做最终异或（见 `Crc32.cs`）。参考值：`CRC32("123456789") = 0x0376E6E7`。
- CRC 针对实际发送的字节计算——对于文本输入，即经过编码和换行符转换之后的字节——并以**大端**（高位字节在前）作为最后 4 字节附加在数据末尾。文本输入和十六进制输入两种模式都适用。
- CRC 只在发送时添加。输入框中从不包含 CRC，因此切换输入模式不会转换或重复添加 CRC。
- 发送面板和 `Sent` 计数显示的是实际写入串口的字节，其中包含 CRC 字节。
- 只有发送的数据会添加 CRC。接收的数据按原样显示和记录，不校验 CRC。
- 输入为空时仍然不发送任何数据——不会只发送 CRC。

## 会话日志

每次打开串口时，程序都会在 `~/.serial-debugger/` 目录（即当前用户的主目录，例如 `C:\\Users\\you\\.serial-debugger`）下为该会话预留一对日志文件。只有在首次收到数据时才会真正创建文件——如果打开串口后没有收到任何数据就关闭串口，则不会留下日志文件：

- `YYYYMMDD-hhmmss-tx-plain.log`：记录实际接收到的原始字节，不包含时间戳或标记。
- `YYYYMMDD-hhmmss-tx-hex.log`：以十六进制格式记录相同的数据，例如 `A1 B2 C3 ...`，每行 64 字节。

文件名前缀中的时间戳是打开串口的时间，因此文件名可以按时间顺序排列，并且同一会话的文本日志和十六进制日志会相邻显示。左侧面板中的 **View logs** 链接可以在资源管理器中打开日志目录。

程序启动时，会自动删除超过 30 天的日志文件。

## 设置

用户设置保存在 `%AppData%\\SerialDebugger\\settings.json` 中。程序加载设置时会进行校验：如果发现无效值，则回退到默认值，并重新写入配置文件。

| 键名           | 默认值   | 说明                         |
|----------------|----------|------------------------------|
| `portName`     | `""`     | 上次选择的串口，启动时预选   |
| `baudRate`     | `921600` | 1200 – 921600                |
| `dataBits`     | `8`      | 5 / 6 / 7 / 8                |
| `parity`       | `None`   | None / Even / Odd / Mark     |
| `stopBits`     | `1`      | 1 / 1.5 / 2                  |
| `textEncoding` | `UTF-8`  | UTF-8 / ASCII / …            |
| `newLine`      | `LF`     | CR / LF / CRLF                |
| `autoBreak`    | `1000`   | 0 – 10000 毫秒的数据分组间隔 |
| `addCrc`       | `None`   | None / CRC32（发送数据末尾附带 4 字节 CRC） |

## 许可证

本项目基于 [GNU GPL v3](LICENSE) 许可证发布。
