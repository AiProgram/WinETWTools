using System.Diagnostics.Tracing;
using System.Reflection;
using System.Runtime.ExceptionServices;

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
    private static readonly MethodInfo OpenGenericWriteMethod = FindGenericWriteMethod();

    private readonly EventSource _source;
    private readonly EventSourceOptions _options;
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
        _options = new EventSourceOptions
        {
            Level = EventLevel.Informational,
            Keywords = (EventKeywords)Provider.Keywords,
        };
        _source = DynamicEventSourceFactory.Create(
            Provider.Name,
            Provider.Guid,
            OnSourceEventCommand);
    }

    public ProviderSettings Provider { get; }

    /// <summary>
    /// ETW 会话启用/停用此 Provider 时触发（由 EventSource.OnEventCommand 通知）。
    /// 回调可能来自 ETW 线程，订阅方应切回自己的 UI 线程再访问界面。
    /// </summary>
    public event EventHandler? EmissionAvailabilityChanged;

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

        WriteMarker(eventName, label, payload);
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

    private void OnSourceEventCommand(EventSource source, EventCommandEventArgs command)
    {
        if (command.Command is EventCommand.Enable or EventCommand.Disable)
        {
            EmissionAvailabilityChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void WriteMarker(string eventName, string label, string payload)
    {
        // 匿名类型的只读属性名直接成为 ETW payload 字段名；所有事件保持同一结构和顺序。
        var data = new { label, payload };
        try
        {
            // EventSource.Write<T>(eventName, options, data) 是公开的自描述 API；
            // .NET 8 没有运行时名称/GUID 的公共构造函数，因此反射调用这个泛型方法。
            OpenGenericWriteMethod
                .MakeGenericMethod(data.GetType())
                .Invoke(_source, [eventName, _options, data]);
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }
    }

    private static MethodInfo FindGenericWriteMethod()
    {
        var candidates = typeof(EventSource)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(method => method.Name == "Write" && method.IsGenericMethodDefinition)
            .Where(method =>
            {
                var parameters = method.GetParameters();
                return parameters.Length == 3 &&
                       parameters[0].ParameterType == typeof(string) &&
                       parameters[1].ParameterType == typeof(EventSourceOptions) &&
                       parameters[2].ParameterType.IsGenericParameter;
            })
            .ToArray();

        return candidates.Length == 1
            ? candidates[0]
            : throw new MissingMethodException(
                typeof(EventSource).FullName,
                "Write<T>(string, EventSourceOptions, T)");
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
