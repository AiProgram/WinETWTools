using System.Diagnostics.Tracing;
using EtwMarker.Core;

namespace EtwMarker.Tests;

internal sealed class EtwMarkerEmitterTests
{
    [Test]
    public void Emit_WithNoEtwListener_ReturnsNoListenerWithoutThrowing()
    {
        var provider = NewProvider();
        using var emitter = new EtwMarkerEmitter(provider);

        var outcome = emitter.Emit(Definition("DragStart", "拖动开始", "drag"));

        Assert.Equal(EmitOutcome.NoListener, outcome);
        Assert.False(emitter.IsEmissionEnabled);
    }

    [Test]
    public void Emit_CustomProviderAndKeyword_WritesStructuredSelfDescribingEvent()
    {
        var provider = new ProviderSettings
        {
            Name = "Contoso-Repro-Trace",
            Guid = Guid.Parse("3d8ad2c9-a4f6-4a84-b6d9-5f6e7a8b9c0d"),
            Keywords = 0x2,
        };
        using var probe = new EtwProbeListener(provider.Guid);
        using var emitter = new EtwMarkerEmitter(provider);
        Assert.True(emitter.IsEmissionEnabled);

        var outcome = emitter.Emit(Definition("Drag.Start-v1", "拖动开始 · 用例 42", "case-42/中文"));

        Assert.Equal(EmitOutcome.Sent, outcome);
        var captured = probe.Single();
        Assert.Equal("Contoso-Repro-Trace", captured.ProviderName);
        Assert.Equal(provider.Guid, captured.ProviderGuid);
        Assert.Equal("Drag.Start-v1", captured.EventName);
        Assert.Equal(EventLevel.Informational, captured.Level);
        Assert.Equal((ulong)(EventKeywords)provider.Keywords, (ulong)captured.Keywords);
        Assert.SequenceEqual<string>(["label", "payload"], captured.PayloadNames);
        Assert.SequenceEqual<object?>(["拖动开始 · 用例 42", "case-42/中文"], captured.Payload);
    }

    [Test]
    public void Emit_DefaultProviderSettings_UsesFixedIdentity()
    {
        using var probe = new EtwProbeListener(ProviderSettings.DefaultGuid);
        using var emitter = new EtwMarkerEmitter(new ProviderSettings());
        var definition = MarkerConfiguration.CreateDefault().Events[0];

        Assert.Equal(EmitOutcome.Sent, emitter.Emit(definition));

        var captured = probe.Single();
        Assert.Equal("EtwMarker-Repro", captured.ProviderName);
        Assert.Equal(Guid.Parse("8f2c1f3e-6a0b-4c1d-9e2f-1a2b3c4d5e6f"), captured.ProviderGuid);
        Assert.Equal("DragStart", captured.EventName);
        Assert.Equal((ulong)ProviderSettings.DefaultKeywords, (ulong)captured.Keywords);
        Assert.SequenceEqual<object?>(["拖动开始", "drag"], captured.Payload);
    }

    [Test]
    public void Emit_MultipleConfiguredEvents_ArriveInOrderWithOwnNamesAndPayloads()
    {
        var provider = NewProvider(0x10);
        using var probe = new EtwProbeListener(provider.Guid);
        using var emitter = new EtwMarkerEmitter(provider);
        var definitions = new[]
        {
            Definition("DragStart", "拖动开始", "drag-case-1"),
            Definition("OperationStart", "操作开始", "operation"),
            Definition("DragEnd", "拖动结束", "drag-case-1"),
            Definition("DragStart", "拖动开始", "drag-case-2"),
            Definition("OperationEnd", "操作结束", "operation"),
            Definition("DragEnd", "拖动结束", "drag-case-2"),
        };

        foreach (var definition in definitions)
        {
            Assert.Equal(EmitOutcome.Sent, emitter.Emit(definition), $"应发送 {definition.EventName}");
        }

        var captured = probe.Events;
        Assert.SequenceEqual<string>(
            [
                "DragStart|拖动开始|drag-case-1",
                "OperationStart|操作开始|operation",
                "DragEnd|拖动结束|drag-case-1",
                "DragStart|拖动开始|drag-case-2",
                "OperationEnd|操作结束|operation",
                "DragEnd|拖动结束|drag-case-2",
            ],
            captured.Select(item => $"{item.EventName}|{item.Payload[0]}|{item.Payload[1]}"));
        Assert.True(
            captured.All(item => item.PayloadNames.Count == 2 && item.PayloadNames[0] == "label" && item.PayloadNames[1] == "payload"),
            "所有事件应共享稳定的 payload schema");
        Assert.True(captured.All(item => (ulong)item.Keywords == 0x10UL));
    }

    [Test]
    public void Emit_EmptyPayload_StillCarriesBothFields()
    {
        var provider = NewProvider();
        using var probe = new EtwProbeListener(provider.Guid);
        using var emitter = new EtwMarkerEmitter(provider);

        Assert.Equal(EmitOutcome.Sent, emitter.Emit(Definition("Marker", "无附加信息", "")));

        var captured = probe.Single();
        Assert.SequenceEqual<object?>(["无附加信息", ""], captured.Payload);
    }

    [Test]
    public void EmissionEnabled_TracksListenerDisposal()
    {
        var provider = NewProvider();
        var probe = new EtwProbeListener(provider.Guid);
        using var emitter = new EtwMarkerEmitter(provider);
        try
        {
            Assert.True(emitter.IsEmissionEnabled);
            Assert.Equal(EmitOutcome.Sent, emitter.Emit(Definition("WhileListening", "监听中", "x")));
            Assert.Equal("WhileListening", probe.Single().EventName);
        }
        finally
        {
            probe.Dispose();
        }

        Assert.False(emitter.IsEmissionEnabled, "监听器释放后不应继续报告可发送");
        Assert.Equal(EmitOutcome.NoListener, emitter.Emit(Definition("After", "监听后", "")));
        Assert.Equal(1, probe.Events.Count);
    }

    [Test]
    public void EmissionAvailabilityChanged_NotifiesUiWhenCollectorEnablesAndDisablesProvider()
    {
        var provider = NewProvider();
        using var probe = new EtwProbeListener(provider.Guid, autoEnable: false);
        using var emitter = new EtwMarkerEmitter(provider);
        var notifications = new List<bool>();
        emitter.EmissionAvailabilityChanged += (_, _) => notifications.Add(emitter.IsEmissionEnabled);

        Assert.Empty(notifications, "没有采集端时不应收到状态变化通知");
        Assert.False(emitter.IsEmissionEnabled);

        probe.EnableNow();
        Assert.True(emitter.IsEmissionEnabled);
        Assert.NotEmpty(notifications, "采集端启用 Provider 时应立即通知界面");
        Assert.True(notifications[^1], "最近一次通知的状态应为已连接采集");

        probe.Dispose();
        Assert.False(emitter.IsEmissionEnabled);
        Assert.True(notifications.Count >= 2, "采集端停用 Provider 时也应通知界面");
        Assert.False(notifications[^1], "最近一次通知的状态应为未连接采集");
        Assert.Equal(1, notifications.Count(state => !state));
    }

    [Test]
    public void EmissionEnabled_RequiresMatchingKeywordSubscriber()
    {
        var provider = NewProvider(0x1);
        using var probe = new EtwProbeListener(provider.Guid, (EventKeywords)0x2);
        using var emitter = new EtwMarkerEmitter(provider);

        Assert.False(emitter.IsEmissionEnabled, "采集端 Keywords 不匹配时不应误报已发送");
        Assert.Equal(EmitOutcome.NoListener, emitter.Emit(Definition("DragStart", "拖动开始", "drag")));
        Assert.True(
            probe.Events.Count == 0,
            "Keywords 不匹配时不应捕获事件，实际：" + string.Join(" | ", probe.Events.Select(item => $"{item.EventId}:{item.EventName}:{string.Join(",", item.Payload)}")));
    }

    [Test]
    public void EmissionEnabled_RequiresSufficientLevel()
    {
        var provider = NewProvider(0x1);
        using var probe = new EtwProbeListener(provider.Guid, EventKeywords.All, EventLevel.Warning);
        using var emitter = new EtwMarkerEmitter(provider);

        Assert.False(emitter.IsEmissionEnabled, "只采集 Warning 及以上级别时，Informational 事件不会入库");
        Assert.Equal(EmitOutcome.NoListener, emitter.Emit(Definition("DragStart", "拖动开始", "drag")));
        Assert.True(
            probe.Events.Count == 0,
            "Level 不足时不应捕获事件，实际：" + string.Join(" | ", probe.Events.Select(item => $"{item.EventId}:{item.EventName}:{string.Join(",", item.Payload)}")));
    }

    [Test]
    public void Emitter_CanBeRecreatedWithSameIdentityAndNewKeywords()
    {
        var provider = NewProvider(0x1);
        using var probe = new EtwProbeListener(provider.Guid);

        using (var first = new EtwMarkerEmitter(provider))
        {
            Assert.Equal(EmitOutcome.Sent, first.Emit(Definition("DragStart", "第一次", "k1")));
        }

        var updatedProvider = provider with { Keywords = 0x4 };
        using (var second = new EtwMarkerEmitter(updatedProvider))
        {
            Assert.True(second.IsEmissionEnabled);
            Assert.Equal(EmitOutcome.Sent, second.Emit(Definition("DragEnd", "第二次", "k4")));
        }

        var captured = probe.Events;
        Assert.Equal(2, captured.Count);
        Assert.Equal("DragStart", captured[0].EventName);
        Assert.Equal(0x1UL, (ulong)captured[0].Keywords);
        Assert.Equal("DragEnd", captured[1].EventName);
        Assert.Equal(0x4UL, (ulong)captured[1].Keywords);
    }

    [Test]
    public void Dispose_IsIdempotentAndRejectsFurtherUse()
    {
        var emitter = new EtwMarkerEmitter(NewProvider());
        emitter.Dispose();
        emitter.Dispose();

        Assert.Throws<ObjectDisposedException>(() => emitter.Emit(Definition("DragStart", "拖动开始", "")));
        Assert.Throws<ObjectDisposedException>(() => _ = emitter.IsEmissionEnabled);
    }

    [Test]
    public void Emit_InvalidEventName_IsRejectedBeforeWriting()
    {
        var provider = NewProvider();
        using var probe = new EtwProbeListener(provider.Guid);
        using var emitter = new EtwMarkerEmitter(provider);

        Assert.Throws<ArgumentException>(() => emitter.Emit(Definition("   ", "拖动开始", "")));
        Assert.Throws<ArgumentNullException>(() => emitter.Emit(null!));
        Assert.Empty(probe.Events);
    }

    [Test]
    public void Constructor_InvalidProviderSettings_AreRejected()
    {
        Assert.Throws<ArgumentNullException>(() => new EtwMarkerEmitter(null!));
        Assert.Throws<ArgumentException>(() => new EtwMarkerEmitter(new ProviderSettings { Name = " " }));
        Assert.Throws<ArgumentException>(() => new EtwMarkerEmitter(new ProviderSettings { Guid = Guid.Empty }));
        Assert.Throws<ArgumentException>(() => new EtwMarkerEmitter(new ProviderSettings { Keywords = 0 }));
        Assert.Throws<ArgumentException>(() => new EtwMarkerEmitter(new ProviderSettings { Keywords = MarkerLimits.MaxKeywords + 1 }));
    }

    private static ProviderSettings NewProvider(ulong keywords = 0x1) => new()
    {
        Name = "EtwMarker-Test-" + Guid.NewGuid().ToString("N"),
        Guid = Guid.NewGuid(),
        Keywords = keywords,
    };

    private static EventDefinition Definition(string eventName, string label, string payload) => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        EventName = eventName,
        Label = label,
        Payload = payload,
        Hotkey = "Ctrl+Alt+1",
    };
}
