using EtwMarker.Core;

namespace EtwMarker.Tests;

internal sealed class DefaultsTests
{
    [Test]
    public void DefaultProvider_HasFixedIdentityAndKeyword()
    {
        var provider = new ProviderSettings();

        Assert.Equal("EtwMarker-Repro", provider.Name);
        Assert.Equal("8f2c1f3e-6a0b-4c1d-9e2f-1a2b3c4d5e6f", provider.Guid.ToString("D"));
        Assert.Equal(0x1UL, provider.Keywords);
        Assert.Equal(ProviderSettings.DefaultName, provider.Name);
        Assert.Equal(ProviderSettings.DefaultGuid, provider.Guid);
        Assert.Equal(ProviderSettings.DefaultKeywords, provider.Keywords);
    }

    [Test]
    public void CreateDefault_ProvidesFourReadyToUseDragAndOperationMarkers()
    {
        var configuration = MarkerConfiguration.CreateDefault();

        Assert.Equal(ProviderSettings.DefaultName, configuration.Provider.Name);
        Assert.Equal(4, configuration.Events.Count);
        Assert.SequenceEqual<string>(
            [
                "拖动开始|DragStart|Ctrl+Alt+1|drag",
                "拖动结束|DragEnd|Ctrl+Alt+2|drag",
                "操作开始|OperationStart|Ctrl+Alt+3|operation",
                "操作结束|OperationEnd|Ctrl+Alt+4|operation",
            ],
            configuration.Events.Select(item =>
                $"{item.Label}|{item.EventName}|{item.Hotkey}|{item.Payload}"));
        Assert.Equal(4, configuration.Events.Select(item => item.Id).Distinct().Count());
        Assert.Equal(4, configuration.Events.Select(item => item.Hotkey).Distinct().Count());
        Assert.True(ConfigurationValidator.Validate(configuration).IsValid);
    }

    [Test]
    public void CreateDefault_ReturnsIndependentMutableObjects()
    {
        var first = MarkerConfiguration.CreateDefault();
        var second = MarkerConfiguration.CreateDefault();

        first.Provider = first.Provider with { Name = "Changed" };
        first.Events[0].Label = "changed";
        first.Events.Clear();

        Assert.Equal(ProviderSettings.DefaultName, second.Provider.Name);
        Assert.Equal(4, second.Events.Count);
        Assert.Equal("拖动开始", second.Events[0].Label);
        Assert.Equal("DragStart", second.Events[0].EventName);
    }
}
