using System.Diagnostics.Tracing;

namespace EtwMarker.Core;

public enum EmitOutcome
{
    /// <summary>当前没有匹配的 ETW 会话，事件没有被记录。</summary>
    NoListener,

    /// <summary>事件已交给 ETW（至少有一个匹配的采集端）。</summary>
    Sent,
}

/// <summary>
/// 一个进程内、固定 Provider 身份的自描述 ETW 发射器。
/// 每次 Emit 写一条 eventName 自定义、带 label / payload 两个字符串字段的事件。
/// </summary>
public sealed class EtwMarkerEmitter : IDisposable
{
    private readonly DynamicEventSource _source;
    private bool _disposed;

    public EtwMarkerEmitter(ProviderSettings provider)
    {
        ArgumentNullException.ThrowIfNull(provider);

        var errors = new List<ValidationError>();
        ConfigurationValidator.ValidateProvider(provider, errors);
        if (errors.Count != 0)
        {
            throw new ArgumentException(
                string.Join(Environment.NewLine, errors.Select(error => error.Message)),
                nameof(provider));
        }

        Provider = provider with { Name = provider.Name.Trim() };
        _source = new DynamicEventSource(Provider.Name, Provider.Guid, Provider.Keywords);
    }

    public ProviderSettings Provider { get; }

    /// <summary>
    /// ETW 会话启用/停用此 Provider 时触发（由 EventSource.OnEventCommand 通知）。
    /// 回调可能来自 ETW 线程，订阅方应切回自己的 UI 线程再访问界面。
    /// </summary>
    public event EventHandler? EmissionAvailabilityChanged
    {
        add => _source.AvailabilityChanged += value;
        remove => _source.AvailabilityChanged -= value;
    }

    /// <summary>
    /// 是否有 ETW 会话以足够的 Level 和匹配的 Keywords 订阅了当前 Provider。
    /// UI 用它区分“已写入采集会话”和“已触发但当前没有采集”。
    /// </summary>
    public bool IsEmissionEnabled
    {
        get
        {
            ThrowIfDisposed();
            return _source.IsEnabled(EventLevel.Informational, (EventKeywords)Provider.Keywords);
        }
    }

    public EmitOutcome Emit(EventDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ThrowIfDisposed();

        var eventName = definition.EventName?.Trim() ?? string.Empty;
        var label = definition.Label?.Trim() ?? string.Empty;
        var payload = definition.Payload?.Trim() ?? string.Empty;

        if (eventName.Length == 0)
        {
            throw new ArgumentException("ETW 事件名不能为空。", nameof(definition));
        }

        if (!IsEmissionEnabled)
        {
            return EmitOutcome.NoListener;
        }

        _source.EmitMarker(eventName, label, payload);
        return EmitOutcome.Sent;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _source.Dispose();
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    /// <summary>
    /// .NET 11 的 EventSource 支持运行时传入 Provider 名称、GUID；
    /// Write(eventName, options, data) 让事件名及字段来自运行时配置，而无需为每条事件写一个方法。
    /// </summary>
    private sealed class DynamicEventSource : EventSource
    {
        private readonly EventSourceOptions _options;

        // 注意：这里用字段而不是事件。EventSource 会反射派生的公开成员，
        // 公开事件生成的 add/remove 访问器会被误当作 ETW 事件方法，导致 EventHandler 被当作不支持的 payload 类型。
        public EventHandler? AvailabilityChanged;

        public DynamicEventSource(string name, Guid guid, ulong keywords)
            : base(name, guid)
        {
            _options = new EventSourceOptions
            {
                Level = EventLevel.Informational,
                Keywords = (EventKeywords)keywords,
            };
        }

        [NonEvent]
        protected override void OnEventCommand(EventCommandEventArgs command)
        {
            base.OnEventCommand(command);
            if (command.Command is EventCommand.Enable or EventCommand.Disable)
            {
                AvailabilityChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public void EmitMarker(string eventName, string label, string payload)
        {
            // 字段名直接成为 ETW 的 payload 字段名。每次都是同一个匿名类型与顺序。
            Write(eventName, _options, new { label, payload });
        }
    }
}
