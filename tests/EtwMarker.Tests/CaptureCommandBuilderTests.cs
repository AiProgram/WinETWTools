using EtwMarker.Core;

namespace EtwMarker.Tests;

internal sealed class CaptureCommandBuilderTests
{
    [Test]
    public void BuildLogmanStartCommand_UsesFixedDefaultProviderAndStandardPaths()
    {
        var command = CaptureCommandBuilder.BuildLogmanStartCommand(new ProviderSettings());

        Assert.Equal(
            "logman start EtwMarkerTrace -p \"{8f2c1f3e-6a0b-4c1d-9e2f-1a2b3c4d5e6f}\" 0x1 5 -o \"%TEMP%\\EtwMarker.etl\" -ets",
            command);
        Assert.Equal("logman stop EtwMarkerTrace -ets", CaptureCommandBuilder.BuildLogmanStopCommand());
    }

    [Test]
    public void BuildLogmanStartCommand_ReflectsCustomGuidAndKeywords()
    {
        var provider = new ProviderSettings
        {
            Name = "Any-Name",
            Guid = Guid.Parse("3d8ad2c9-a4f6-4a84-b6d9-5f6e7a8b9c0d"),
            Keywords = 0xABCD,
        };

        var command = CaptureCommandBuilder.BuildLogmanStartCommand(provider);

        Assert.Contains("-p \"{3d8ad2c9-a4f6-4a84-b6d9-5f6e7a8b9c0d}\"", command);
        Assert.Contains(" 0xABCD 5 ", command);
        Assert.DoesNotContain("Any-Name", command, "ETW 按 GUID 启用 Provider，命令不需要名称");
    }

    [Test]
    public void BuildLogmanStartCommand_InvalidProvider_IsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => CaptureCommandBuilder.BuildLogmanStartCommand(null!));
        Assert.Throws<ArgumentException>(() =>
            CaptureCommandBuilder.BuildLogmanStartCommand(new ProviderSettings { Guid = Guid.Empty }));
        Assert.Throws<ArgumentException>(() =>
            CaptureCommandBuilder.BuildLogmanStartCommand(new ProviderSettings { Keywords = 0 }));
    }

    [Test]
    public void BuildXperfProviderSpec_UsesGuidKeywordsAndVerboseLevel()
    {
        Assert.Equal(
            "8f2c1f3e-6a0b-4c1d-9e2f-1a2b3c4d5e6f:0x1:5",
            CaptureCommandBuilder.BuildXperfProviderSpec(new ProviderSettings()));

        var custom = new ProviderSettings
        {
            Name = "Any-Name",
            Guid = Guid.Parse("3d8ad2c9-a4f6-4a84-b6d9-5f6e7a8b9c0d"),
            Keywords = 0xABCD,
        };
        Assert.Equal(
            "3d8ad2c9-a4f6-4a84-b6d9-5f6e7a8b9c0d:0xABCD:5",
            CaptureCommandBuilder.BuildXperfProviderSpec(custom));
        Assert.Equal(
            "set \"PROVIDERS=%PROVIDERS%+3d8ad2c9-a4f6-4a84-b6d9-5f6e7a8b9c0d:0xABCD:5\"",
            CaptureCommandBuilder.BuildXperfProvidersAssignment(custom));
    }

    [Test]
    public void BuildXperfProviderSpec_InvalidProvider_IsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => CaptureCommandBuilder.BuildXperfProviderSpec(null!));
        Assert.Throws<ArgumentException>(() =>
            CaptureCommandBuilder.BuildXperfProviderSpec(new ProviderSettings { Name = "bad name" }));
        Assert.Throws<ArgumentException>(() =>
            CaptureCommandBuilder.BuildXperfProvidersAssignment(new ProviderSettings { Keywords = 0 }));
    }
}
