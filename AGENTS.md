# AGENTS.md

This file provides guidance to code agent when working with code in this repository.

## Overview

Serial Debugger is a single-project WinForms app (C#, `net10.0-windows`) for sending and receiving serial port data as text or hex. `System.IO.Ports` is the only NuGet package. `SPEC.md` is the behavioral spec; `README.md` is user-facing documentation (English first, then a Chinese translation — change both halves together) and explains the trimming setup in detail.

## Commands

```powershell
dotnet build -c Release        # bin\Release\net10.0-windows\ (framework-dependent, untrimmed)
dotnet run                     # Debug build, launches the GUI
dotnet publish -c Release -r win-x64 --self-contained -o publish    # trimmed self-contained folder in publish\
```

To reproduce the CI release artifact (single-file exe) locally before tagging:

```powershell
dotnet publish SerialDebugger.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=embedded -o publish
```

Pushing a `v*` tag triggers `.github/workflows/release.yml`, which builds that single-file exe, names it `SerialDebugger-<tag>.exe`, and attaches it to a new GitHub release. CI uses .NET SDK 10.0.x; the repo has no `global.json`, so local builds use whatever SDK is installed (SDK 11 building `net10.0-windows` is verified to work).

There is no test project, linter, or analyzer config. Verification is `dotnet build`, then exercising the app via `dotnet run` — and for anything to be released, also running the published exe (see Trimming).

## Architecture

One form (`MainForm.cs` + `MainForm.Designer.cs`) holds nearly all logic, backed by `AppSettings.cs` (persisted settings), `HexHelper.cs` (hex string ↔ bytes), `Crc32.cs` (CRC-32 appended to sent data when enabled), and `SessionLogger.cs` (per-session receive log). The parts that span multiple pieces:

### Threading

- `SerialPort.DataReceived` fires on a thread-pool thread. `OnPortDataReceived` does no UI work there: it reads the bytes, bumps the counter, hands them to `SessionLogger`, and enqueues `(bytes, arrival time)` into `_rxQueue`.
- A 100 ms `System.Windows.Forms.Timer` (`_displayTimer`) drains that queue on the UI thread in `OnDisplayTimerTick`. This is deliberate: a per-chunk `BeginInvoke` floods the message queue with posted messages, which outrank input events and starve the Send button under a continuous RX stream. Do not reintroduce per-chunk UI marshaling.
- Port errors are the exception — they go through `BeginInvokeSafe` to show the error and close the port. Sends run `_port.Write` inside `Task.Run`.

### Display pipeline

`OnDisplayTimerTick` → `AppendData` → `FlushDisplay` → `TrimDisplayBox`, writing the same records to `textBoxDisplayText` and `textBoxDisplayHex`.

- `AppendData` only builds strings into `_pendingText`/`_pendingHex`; `FlushDisplay` makes one `AppendText` call per box. Sent data flushes immediately; received data appears on the next tick.
- Burst grouping: a chunk in the same direction arriving within `autoBreak` ms of the previous one is coalesced into the current record. Received records are wrapped in `<< begin:` / `<< end:` lines; `CloseReceivedBurst()` runs when the gap exceeds `autoBreak` (checked on each tick), when data is sent, and when the port closes.
- Each box is a rolling window: past 200,000 chars it is trimmed to ~100,000 at a record boundary. This relies on `MaxLength = 1_000_000` set in the constructor — below `DisplayMaxChars`, the TextBox silently truncates appends before the trim ever runs.

### Send path

`BuildPayload` depends on the active input tab: the hex tab sends exactly the `HexHelper.ParseHex` output (no newline added); the text tab encodes with the selected encoding, rewriting existing line breaks to the configured newline. Switching tabs (`OnInputTabSelected`) converts the content of the box being left into the box being entered, so the two stay in sync. With `addCrc` = `CRC32`, `BuildPayload` then appends a big-endian CRC-32 (`Crc32.Append`) to a non-empty payload — at send time only, so the input boxes never contain it and received data is never checked.

### Settings (`AppSettings.cs`)

- Every combo box is backed by an index-aligned pair of static arrays, `XxxTexts` / `XxxValues`. The UI and the JSON file store the display text; real values come from `Array.IndexOf(Texts, text)` into `Values`. Add new values to both arrays. These arrays are the source of truth; the tables in `SPEC.md`/`README.md` mirror them and are updated along with any array change.
- `LoadOrCreate()` runs `Validate()` and resets invalid fields to defaults. Any combo change saves immediately (`OnSettingChanged` → `Save()`), guarded by `_suspendSettingsSave` while controls are being populated programmatically.
- Serialization uses the source-generated `AppSettingsJsonContext` instead of reflection so it survives trimming.
- Adding a setting means: a `[JsonPropertyName]` property with a default, a `Validate()` branch, the control in the Designer, wiring in `InitializeComboItems` / `ApplySettingsToUi` / `WireEvents` / `OnSettingChanged`, and the settings tables in `README.md` and `SPEC.md`.

### Conventions

- `MainForm.Designer.cs` is designer-generated (`InitializeComponent`) and contains no event wiring. Handlers are attached with lambdas in `MainForm.WireEvents()`; new controls get their handlers there.
- Form resources in `MainForm.resx` (form icon, `labelRefresh` image) are loaded by name through `ComponentResourceManager`, which the trimmer cannot see — the reason for `CustomResourceTypesSupport` and the `TrimmerRootAssembly` list in the csproj.
- Code-page encodings (GBK, BIG5, Shift JIS) work because `MainForm()` calls `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)`; UTF-8 is always the no-BOM instance. If an encoding is unavailable, `ResolveEncoding` falls back to UTF-8.
- Diagnostics are `Debug.Print` only: visible under a debugger, compiled out of Release builds.

## Trimming

Release publishes are trimmed (`PublishTrimmed`, `TrimMode=full`); `dotnet run` and Debug builds are not. A change can therefore work in Debug and crash only in the published exe — anything reachable only by name at runtime (resx images, reflection, `Type.GetType(string)`) can be stripped.

Fix loop for a crashing published exe: open `%AppData%\SerialDebugger\crash.log`, look for `FileNotFoundException` or `TypeLoadException`, add the missing assembly to the Release-conditional `TrimmerRootAssembly` item group in `SerialDebugger.csproj`, republish, retest.

## Runtime files

| Path | Written by | Contents |
|---|---|---|
| `%AppData%\SerialDebugger\settings.json` | `AppSettings` | persisted settings |
| `%AppData%\SerialDebugger\crash.log` | `Program.cs` | global unhandled-exception log |
| `~/.serial-debugger\YYYYMMDD-hhmmss-tx-{plain,hex}.log` | `SessionLogger` | raw bytes received in one open-port session, as plain bytes and as hex; created on first RX, deleted after 30 days |
