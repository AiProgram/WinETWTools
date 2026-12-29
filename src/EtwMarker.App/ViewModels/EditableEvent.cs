using EtwMarker.Core;

namespace EtwMarker.App.ViewModels;

/// <summary>设置窗口中的可编辑事件。所有编辑都发生在副本上，取消不会影响正在运行的配置。</summary>
public sealed class EditableEvent : ObservableObject
{
    private string _label;
    private string _eventName;
    private string _hotkeyText;
    private string _payload;

    public EditableEvent(EventDefinition definition)
    {
        Id = definition.Id;
        _label = definition.Label;
        _eventName = definition.EventName;
        _hotkeyText = definition.Hotkey;
        _payload = definition.Payload;
    }

    public string Id { get; }

    public string Label
    {
        get => _label;
        set => SetField(ref _label, value);
    }

    public string EventName
    {
        get => _eventName;
        set => SetField(ref _eventName, value);
    }

    public string HotkeyText
    {
        get => _hotkeyText;
        set => SetField(ref _hotkeyText, value);
    }

    public string Payload
    {
        get => _payload;
        set => SetField(ref _payload, value);
    }

    public EventDefinition ToDefinition() => new()
    {
        Id = Id,
        Label = Label,
        EventName = EventName,
        Hotkey = HotkeyText,
        Payload = Payload,
    };
}
