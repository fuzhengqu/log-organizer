# 粘贴单号导致进程崩溃（0.07 回归）

日期：2026-11-30
版本：0.07 → 0.08

## 现象

0.07 装到 `D:\Apps\LogOrganizer` 后，用户反馈「输入单号时程序一直崩溃、自动消失」。

安装目录下 `%LOCALAPPDATA%\LogOrganizer\crash.log` 有三条记录，时间集中在 14:35–14:37，
全部是 `MainWindow.InitializeComponent()` 抛出的 `XamlParseException`：

```
Microsoft.UI.Xaml.Markup.XamlParseException: XAML parsing failed.
   at LogOrganizer.WinUI.MainWindow.InitializeComponent()
   at LogOrganizer.WinUI.MainWindow..ctor(TrayApplicationContext context)
   at LogOrganizer.WinUI.TrayApplicationContext.Start()
```

Windows 应用事件日志里另有两条更关键的记录：

```
错误应用程序名称: LogOrganizer.exe，版本: 0.7.0.0
错误模块名称: Microsoft.UI.Xaml.dll，版本: 3.1.8.0
异常代码: 0xc000027b
```

`0xc000027b` 是 `STATUS_STOWED_EXCEPTION`。这是 WinUI 3 处理**事件处理器里未捕获的托管异常**的方式：
异常被「stow」（暂存）后，进程在 `Microsoft.UI.Xaml.dll` 里原生崩溃，而不是弹托管对话框。
配合 WER 参数里的 `0x8000ffff`（`E_UNEXPECTED`），指向事件处理器内部抛异常。

`XamlParseException` 与 `0xc000027b` 两类记录都出现过，说明崩溃有两条路径，但根因一致：
处理器没兜住异常。

## 根因

0.07 为修复「粘贴带换行的单号」新增了 `MainWindow.OnTicketPaste`，签名是 `async void`：

```csharp
private async void OnTicketPaste(object sender, TextControlPasteEventArgs e)
{
    e.Handled = true;
    if (sender is not TextBox box) { return; }

    var data = Clipboard.GetContent();   // ← 在 try/catch 之外
    ...
}
```

`Clipboard.GetContent()` 会抛 `COMException (0x800401D0)`（`CLIPBRD_E_CANT_OPEN`）——
只要剪贴板被别的进程短暂占用（资源管理器、输入法、剪贴板管理器轮询等）就会发生。

- 0.07 **之前**没有 `Paste` 处理器，粘贴走 TextBox 默认行为，不碰剪贴板 API，所以不会崩。
- 0.07 **新增**了该处理器，且 `Clipboard.GetContent()` 在 try/catch 之外。
- 异常从一个 `async void` 事件处理器逃逸 → WinUI stow → 进程原生崩溃（`0xc000027b`）。

用户把「粘贴单号」描述成「输入单号」，触发点就是 Ctrl+V 或右键「粘贴」。

## 复现（修复前）

在 0.07（或任何含旧处理器的构建）上：

1. 用另一个进程/窗口持有剪贴板（`OpenClipboard` 后不释放）。
2. 聚焦单号框，按 Ctrl+V。

旧代码下 `Clipboard.GetContent()` 抛异常，进程立即消失；
`crash.log` 里能看到 `无法读取剪贴板` 之外并没有记录，因为异常没有走到日志（stow 直接杀进程）。

## 修复

1. `MainWindow.OnTicketPaste` 整个方法体包进 `try/catch`。`async void` 事件处理器里的
   任何异常都不允许逃逸：读取失败只显示「无法读取剪贴板，请手动输入单号。」并写
   `CrashLog`，不再崩进程。
2. `App` 构造函数注册全局兜底，永久生效：
   - `Application.UnhandledException` → `CrashLog.Write(ex, "未处理的界面异常")`
   - `AppDomain.CurrentDomain.UnhandledException` → `CrashLog.Write(ex, "未处理的进程异常")`

   在此之前，`crash.log` 只记录**启动失败**；任何事件处理器里的崩溃都不会留痕，这正是
   0.07 崩溃难以定位的原因。

## 验证

修复后（框架依赖构建，`Microsoft.WindowsAppSDK` 版本不变）：

- 正常粘贴 `998877\r\n` → 单号框变为 `998877`。
- 剪贴板被另一个窗口持有（`GetOpenClipboardWindow` 非零）时按 Ctrl+V →
  状态栏提示「无法读取剪贴板，请手动输入单号。」，进程存活，框内原值保留。
- `crash.log` 记录到被兜住的异常：

  ```
  [2026-11-30T15:58:59…] 粘贴单号失败
  System.Runtime.InteropServices.COMException (0x800401D0): OpenClipboard 失败 (0x800401D0)
     at LogOrganizer.WinUI.MainWindow.OnTicketPaste(...)
  ```

- 逐键输入 123 → 单号框 `123`；继续输入 → 正常累加，进程存活。
- 单元测试 84/84 通过。

## 已知限制

- 本次未能复现 14:35–14:37 那批 `XamlParseException` 启动失败（多次启动、并发启动、
  单人实例竞态均未复现）。已装 0.08 后若再出现，`crash.log` 会带上完整堆栈，
  届时可据实定位。
- 崩溃依赖「剪贴板恰好被占用」的时序，属于偶发；修复后无论是否占用都不会崩。