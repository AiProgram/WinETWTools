namespace EtwMarker.Core;

/// <summary>
/// 一条可独立触发的标记事件。Hotkey 以可读的规范文本持久化，例如 Ctrl+Alt+1。
/// </summary>
public sealed class EventDefinition
{
    public string Id { get; set; } = string.Empty;

    /// <summary>界面显示名称，同时写入 ETW 事件的 label 字段。</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>ETW 事件名，例如 DragStart。</summary>
    public string EventName { get; set; } = string.Empty;

    public string Hotkey { get; set; } = string.Empty;

    /// <summary>用户自定义的附加文本，写入 ETW 事件的 payload 字段，可为空。</summary>
    public string Payload { get; set; } = string.Empty;
}
