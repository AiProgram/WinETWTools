namespace EtwMarker.App.ViewModels;

/// <summary>主界面一行已生效的事件。只保存当前状态，不累积历史，避免长期运行增长内存。</summary>
public sealed class EventRowViewModel : ObservableObject
{
    private string _statusText = string.Empty;
    private StatusKind _statusKind;

    public EventRowViewModel(string id, string label, string eventName, string ordinal, string hotkeyText)
    {
        Id = id;
        Label = label;
        EventName = eventName;
        Ordinal = ordinal;
        HotkeyText = hotkeyText;
    }

    public string Id { get; }

    public string Label { get; }

    public string EventName { get; }

    public string Ordinal { get; }

    public string HotkeyText { get; }

    public string StatusText
    {
        get => _statusText;
        private set => SetField(ref _statusText, value);
    }

    public StatusKind StatusKind
    {
        get => _statusKind;
        private set => SetField(ref _statusKind, value);
    }

    public void SetStatus(string text, StatusKind kind)
    {
        StatusText = text;
        StatusKind = kind;
    }
}
