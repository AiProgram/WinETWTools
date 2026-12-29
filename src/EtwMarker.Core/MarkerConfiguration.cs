namespace EtwMarker.Core;

/// <summary>完整配置：一个 Provider 及若干可触发事件。</summary>
public sealed class MarkerConfiguration
{
    public ProviderSettings Provider { get; set; } = new();

    public List<EventDefinition> Events { get; set; } = [];

    /// <summary>每次返回全新的默认配置，调用方可以安全修改。</summary>
    public static MarkerConfiguration CreateDefault() => new()
    {
        Provider = new ProviderSettings(),
        Events =
        [
            new EventDefinition
            {
                Id = "drag-start",
                Label = "拖动开始",
                EventName = "DragStart",
                Hotkey = "Ctrl+Alt+1",
                Payload = "drag",
            },
            new EventDefinition
            {
                Id = "drag-end",
                Label = "拖动结束",
                EventName = "DragEnd",
                Hotkey = "Ctrl+Alt+2",
                Payload = "drag",
            },
            new EventDefinition
            {
                Id = "operation-start",
                Label = "操作开始",
                EventName = "OperationStart",
                Hotkey = "Ctrl+Alt+3",
                Payload = "operation",
            },
            new EventDefinition
            {
                Id = "operation-end",
                Label = "操作结束",
                EventName = "OperationEnd",
                Hotkey = "Ctrl+Alt+4",
                Payload = "operation",
            },
        ],
    };
}

/// <summary>配置无效或无法读取/保存时抛出。</summary>
public sealed class ConfigurationException : Exception
{
    public ConfigurationException(string message)
        : base(message)
    {
    }

    public ConfigurationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
