# 问题单号粘贴修复（2026-11-30）

## 一、用户可见的现象

用户报告：工具有 bug，无论是 `Ctrl+V` 还是右键菜单"粘贴"，都粘贴不进内容；确认复制到剪贴板的单号是纯数字；手动输入正常。附截图显示右键菜单的"粘贴 Ctrl+V"项正常弹出，点击后输入框保持为空。

## 二、根因（由复现与最小验证证实，非猜测）

`src/LogOrganizer.WinUI/MainWindow.xaml.cs` 的 `OnTicketBeforeTextChanging`：

```csharp
private void OnTicketBeforeTextChanging(TextBox sender, TextBoxBeforeTextChangingEventArgs args)
{
    args.Cancel = args.NewText.Any(static ch => ch is not (>= '0' and <= '9'));
}
```

`TextBoxBeforeTextChangingEventArgs.NewText` 是**修改后整个文本框的内容**，不是本次插入的片段。该判断要求"结果串的每个字符都是 ASCII 数字"，任一字符不满足即 `Cancel = true` 取消**整次**修改。

- 手动逐键输入：每次只产生一个数字字符，永远通过。
- 粘贴：从邮件 / 聊天 / 浏览器 / Excel / 工单系统选中的单号，剪贴板常带行尾换行、首尾空格或不可见字符（NBSP `U+00A0`、零宽 `U+200B`/`U+200C`/`U+200D`/`U+FEFF`）。`NewText` 因此含非数字字符，整次粘贴被静默丢弃，输入框保持为空。

### 最小验证

用与原表达式完全一致的一段代码对真实剪贴板内容分类（`net10.0` 控制台）：

| 输入（`NewText`） | 是否取消 |
| --- | --- |
| `"7"`（逐键） | 否 |
| `"123456"` | 否 |
| `"123456\r\n"` | **是** |
| `"123456 "` | **是** |
| `"123456\u00A0"` | **是** |
| `"123456\u200B"` | **是** |
| `"１２３"` | **是** |

与用户"手打正常、粘贴不进去"的现象完全吻合。

### 附带缺陷

WinUI 官方文档明确：`MaxLength` **不限制粘贴文本长度**。原实现也没有为粘贴单独把关长度。

## 三、修复

- `src/LogOrganizer.Core/TicketNumber.cs`
  - 新增 `MaxLength = 24`（盒子与清洗共用的单一来源）。
  - 新增 `CleanPasted(raw)`：逐个字符扫描，ASCII 数字保留；空白类（`char.IsWhiteSpace`）与不可见字符（`U+200B`/`U+200C`/`U+200D`/`U+FEFF`）**静默丢弃**；其余非数字返回 `ContainsNonDigit`；结果为空返回 `Empty`；超过 `MaxLength` 返回 `TooLong`；否则 `Accepted`。
  - 新增 `MergePaste(current, selectionStart, selectionLength, digits)`：按插入点替换选区并合并，超过上限返回 `null`。
- `src/LogOrganizer.WinUI/MainWindow.xaml(.cs)`
  - `TicketBox` 挂接 `Paste="OnTicketPaste"`（官方推荐的清洗粘贴文本入口）。
  - `OnTicketPaste`：`e.Handled = true` → 取剪贴板文本 → `CleanPasted` → 清洗成功则 `MergePaste` 后写回并复位光标；失败则整体拒绝并在状态栏提示（超长 / 无可用数字 / 含非 ASCII 数字）。
  - `OnTicketBeforeTextChanging` 保留逐键输入的直接校验（原语义对键盘输入正确）。
  - 静默清洗（用户确认）：可清洗的粘贴不弹提示；仅拒绝时提示。

## 四、验证（对运行中的 0.07 构建实测，UIA 驱动 + 真实剪贴板 + `keybd_event` 发送 Ctrl+V）

| 场景 | 结果 |
| --- | --- |
| 粘贴 `123456\r\n` | 输入框 `123456`，无提示 |
| 粘贴 `999\n` | 输入框 `999` |
| 粘贴 ` 555 `（首尾空格） | 输入框 `555` |
| 粘贴 `42` | 输入框 `42` |
| 粘贴 `12a` | 拒绝，保留原值，状态栏"问题单号只能包含 ASCII 数字，已忽略本次粘贴。" |
| 粘贴 `12-3` | 拒绝，保留原值，同上 |
| 粘贴全角 `１２` | 拒绝，保留原值，同上 |
| 粘贴 25 位数字 | 拒绝，保留原值，状态栏"问题单号最多 24 位数字，已忽略本次粘贴。" |

- 单元测试：`TicketNumberTests` 新增 21 个用例（`CleanPasted` 4 组、`MergePaste` 4 组），合计 **84 个测试全部通过**。
- `dotnet build LogOrganizer.sln -c Release -p:Platform=x64`：0 警告 0 错误。

## 五、未覆盖 / 说明

- 尚无法自动验证：拖放文本到输入框（本次只处理剪贴板粘贴路径；`BeforeTextChanging` 对拖放插入仍按原逻辑逐字符校验）。
- 期间临时停掉用户已安装的实例以释放单实例互斥体进行实测，测完已重新启动该实例。