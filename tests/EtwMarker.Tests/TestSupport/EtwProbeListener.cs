using System.Collections.Concurrent;
using System.Diagnostics.Tracing;

namespace EtwMarker.Tests;

/// <summary>
/// 进程内 ETW 监听器，用于断言 EventSource 实际写出的 Provider、事件名、级别、关键字与 payload。
/// 与外部 ETL 会话无关，测试不需要管理员权限。
/// </summary>
internal sealed class EtwProbeListener : EventListener
{
    private readonly Guid _targetGuid;
    private readonly EventLevel _level;
    private readonly EventKeywords _keywords;
    private readonly bool _autoEnable;
    private readonly object _gate = new();
    private readonly List<EventSource> _deferredSources = [];
    private readonly ConcurrentQueue<CapturedEvent> _events = new();

    public EtwProbeListener(
        Guid targetGuid,
        EventKeywords keywords = EventKeywords.All,
        EventLevel level = EventLevel.Verbose,
        bool autoEnable = true)
    {
        _targetGuid = targetGuid;
        _keywords = keywords;
        _level = level;
        _autoEnable = autoEnable;
    }

    public IReadOnlyList<CapturedEvent> Events => _events.ToArray();

    /// <summary>autoEnable=false 时，在测试准备完成后手动启用，以观察启用瞬间的状态通知。</summary>
    public void EnableNow()
    {
        EventSource[] pending;
        lock (_gate)
        {
            pending = _deferredSources.ToArray();
        }

        foreach (var source in pending)
        {
            EnableEvents(source, _level, _keywords);
        }
    }

    public CapturedEvent Single()
    {
        var snapshot = Events;
        if (snapshot.Count != 1)
        {
            throw new AssertionException($"期望捕获 1 条事件，实际捕获 {snapshot.Count} 条。");
        }

        return snapshot[0];
    }

    protected override void OnEventSourceCreated(EventSource eventSource)
    {
        if (eventSource.Guid == _targetGuid)
        {
            if (_autoEnable)
            {
                EnableEvents(eventSource, _level, _keywords);
            }
            else
            {
                lock (_gate)
                {
                    _deferredSources.Add(eventSource);
                }
            }
        }
    }

    protected override void OnEventWritten(EventWrittenEventArgs eventData)
    {
        if (eventData.EventSource.Guid != _targetGuid)
        {
            return;
        }

        _events.Enqueue(new CapturedEvent(
            eventData.EventSource.Name,
            eventData.EventSource.Guid,
            eventData.EventId,
            eventData.EventName ?? string.Empty,
            eventData.Level,
            eventData.Keywords,
            eventData.PayloadNames?.ToArray() ?? [],
            eventData.Payload?.ToArray() ?? []));
    }
}

internal sealed record CapturedEvent(
    string ProviderName,
    Guid ProviderGuid,
    int EventId,
    string EventName,
    EventLevel Level,
    EventKeywords Keywords,
    IReadOnlyList<string> PayloadNames,
    IReadOnlyList<object?> Payload);
