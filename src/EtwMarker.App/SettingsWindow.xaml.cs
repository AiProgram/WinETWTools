using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using EtwMarker.App.ViewModels;
using EtwMarker.Core;

namespace EtwMarker.App;

public partial class SettingsWindow : Window
{
    private readonly ObservableCollection<EditableEvent> _events = [];

    public SettingsWindow(MarkerConfiguration current)
    {
        ArgumentNullException.ThrowIfNull(current);
        InitializeComponent();

        foreach (var definition in current.Events)
        {
            _events.Add(new EditableEvent(definition));
        }

        EventsItemsControl.ItemsSource = _events;
        LoadProviderFields(current.Provider);
    }

    /// <summary>仅在点击“应用”且全部校验通过后非 null。</summary>
    public MarkerConfiguration? Result { get; private set; }

    private void LoadProviderFields(ProviderSettings provider)
    {
        ProviderNameBox.Text = provider.Name;
        ProviderGuidBox.Text = provider.Guid.ToString("D");
        KeywordsBox.Text = "0x" + provider.Keywords.ToString("X", CultureInfo.InvariantCulture);
    }

    private void AddEvent_Click(object sender, RoutedEventArgs e)
    {
        if (_events.Count >= MarkerLimits.MaxEvents)
        {
            ShowMessages([$"最多只能添加 {MarkerLimits.MaxEvents} 条事件。"]);
            return;
        }

        var suffix = 1;
        while (_events.Any(item => string.Equals(item.EventName, $"Marker{suffix}", StringComparison.OrdinalIgnoreCase)))
        {
            suffix++;
        }

        var definition = new EventDefinition
        {
            Id = Guid.NewGuid().ToString("N"),
            Label = "新标记",
            EventName = $"Marker{suffix}",
            Hotkey = string.Empty,
            Payload = string.Empty,
        };
        _events.Add(new EditableEvent(definition));
        ClearMessages();

        // 新行在底部，布局完成后滚动到可见位置；用户点击快捷键框即可录入组合键。
        Dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Loaded,
            new Action(() => ContentScrollViewer.ScrollToEnd()));
    }

    private void RemoveEvent_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: EditableEvent item })
        {
            return;
        }

        if (_events.Count <= 1)
        {
            ShowMessages(["至少保留一条事件。"]);
            return;
        }

        _events.Remove(item);
        ClearMessages();
    }

    private void ResetDefaults_Click(object sender, RoutedEventArgs e)
    {
        var defaults = MarkerConfiguration.CreateDefault();
        LoadProviderFields(defaults.Provider);
        _events.Clear();
        foreach (var definition in defaults.Events)
        {
            _events.Add(new EditableEvent(definition));
        }

        ClearMessages();
        ContentScrollViewer.ScrollToTop();
    }

    /// <summary>
    /// 快捷键录入：单击只读输入框后直接按组合键。主键修改键本身会被吞掉，避免离开输入框；
    /// 不带 Ctrl/Alt/Win 的 Tab 仍然用于正常的键盘焦点导航。
    /// </summary>
    private void HotkeyBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: EditableEvent item } box)
        {
            return;
        }

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (IsModifierKey(key))
        {
            e.Handled = true;
            return;
        }

        var keyboardModifiers = Keyboard.Modifiers;
        if (key == Key.Tab &&
            (keyboardModifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0)
        {
            return;
        }

        var virtualKey = KeyInterop.VirtualKeyFromKey(key);
        var modifiers = ToHotkeyModifiers(keyboardModifiers);
        if (Hotkey.TryFromVirtualKey(virtualKey, modifiers, out var hotkey))
        {
            item.HotkeyText = hotkey.ToString();
            box.CaretIndex = box.Text.Length;
            ClearMessages();
        }
        else if (modifiers == HotkeyModifiers.None)
        {
            ShowMessages(["快捷键至少需要按住 Ctrl、Alt、Shift、Win 中的一个修饰键。"]);
        }
        else
        {
            ShowMessages(["该按键暂不支持作为快捷键主键。请使用字母、数字、F1–F24、方向键、Num0–9、Home/End 等。"]);
        }

        e.Handled = true;
    }

    private static bool IsModifierKey(Key key) => key is
        Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
        Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;

    private static HotkeyModifiers ToHotkeyModifiers(ModifierKeys modifiers)
    {
        var result = HotkeyModifiers.None;
        if ((modifiers & ModifierKeys.Control) != 0)
        {
            result |= HotkeyModifiers.Control;
        }

        if ((modifiers & ModifierKeys.Alt) != 0)
        {
            result |= HotkeyModifiers.Alt;
        }

        if ((modifiers & ModifierKeys.Shift) != 0)
        {
            result |= HotkeyModifiers.Shift;
        }

        if ((modifiers & ModifierKeys.Windows) != 0)
        {
            result |= HotkeyModifiers.Windows;
        }

        return result;
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (!Guid.TryParse(ProviderGuidBox.Text.Trim(), out var providerGuid))
        {
            ShowMessages(["Provider GUID 格式无效。示例：8f2c1f3e-6a0b-4c1d-9e2f-1a2b3c4d5e6f"]);
            ProviderGuidBox.Focus();
            ProviderGuidBox.SelectAll();
            return;
        }

        if (!TryParseKeywords(KeywordsBox.Text, out var keywords))
        {
            ShowMessages(["Keywords 必须是十六进制整数，例如 0x1、0x10、0xABCD。可用位为低 48 位且不能为 0。"]);
            KeywordsBox.Focus();
            KeywordsBox.SelectAll();
            return;
        }

        var candidate = new MarkerConfiguration
        {
            Provider = new ProviderSettings
            {
                Name = ProviderNameBox.Text,
                Guid = providerGuid,
                Keywords = keywords,
            },
            Events = _events.Select(item => item.ToDefinition()).ToList(),
        };

        var validation = ConfigurationValidator.Validate(candidate);
        if (!validation.IsValid)
        {
            ShowMessages(validation.Errors.Select(error => error.Message).ToList());
            return;
        }

        Result = ConfigurationValidator.Normalize(candidate);
        DialogResult = true;
    }

    private static bool TryParseKeywords(string? text, out ulong keywords)
    {
        keywords = 0;
        var value = (text ?? string.Empty).Trim();
        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            value = value[2..];
        }

        return value.Length is > 0 and <= 16 &&
               ulong.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out keywords);
    }

    private void ClearMessages()
    {
        ValidationText.Text = string.Empty;
        ValidationText.ToolTip = null;
    }

    private void ShowMessages(IReadOnlyList<string> messages)
    {
        const int visibleLimit = 5;
        var lines = messages.Take(visibleLimit).Select(message => "• " + message).ToList();
        if (messages.Count > visibleLimit)
        {
            lines.Add($"• 另有 {messages.Count - visibleLimit} 项问题，请先修正以上内容。");
        }

        ValidationText.Text = string.Join(Environment.NewLine, lines);
        ValidationText.ToolTip = messages.Count > visibleLimit
            ? string.Join(Environment.NewLine, messages)
            : null;
    }
}
