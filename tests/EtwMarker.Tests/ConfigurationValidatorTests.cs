using EtwMarker.Core;

namespace EtwMarker.Tests;

internal sealed class ConfigurationValidatorTests
{
    [Test]
    public void Validate_NullConfiguration_IsRejected()
    {
        var result = ConfigurationValidator.Validate(null);

        Assert.False(result.IsValid);
        Assert.Contains("不能为空", result.Errors.Single().Message);
    }

    [Test]
    public void Validate_ProviderName_EnforcesSyntaxAndLength()
    {
        var validNames = new[]
        {
            "My-Trace",
            "_private.trace-01",
            "A" + new string('b', MarkerLimits.MaxProviderNameLength - 1),
        };
        foreach (var name in validNames)
        {
            var config = MarkerConfiguration.CreateDefault();
            config.Provider = config.Provider with { Name = "  " + name + "  " };
            Assert.True(ConfigurationValidator.Validate(config).IsValid, $"名称应合法：{name}");
        }

        var invalidNames = new[]
        {
            "",
            "   ",
            "My Provider",
            "厂商-Trace",
            "-leading-hyphen",
            ".leading-dot",
            "A" + new string('b', MarkerLimits.MaxProviderNameLength),
            "Line\nBreak",
        };
        foreach (var name in invalidNames)
        {
            var config = MarkerConfiguration.CreateDefault();
            config.Provider = config.Provider with { Name = name };
            var result = ConfigurationValidator.Validate(config);
            Assert.False(result.IsValid, $"名称应非法：{name}");
            Assert.True(result.Errors.Any(error => error.Field == "provider.name"));
        }
    }

    [Test]
    public void Validate_ProviderGuid_RejectsEmptyGuid()
    {
        var config = MarkerConfiguration.CreateDefault();
        config.Provider = config.Provider with { Guid = Guid.Empty };

        var result = ConfigurationValidator.Validate(config);

        Assert.False(result.IsValid);
        Assert.Equal("provider.guid", result.Errors.Single().Field);
    }

    [Test]
    public void Validate_ProviderKeywords_AllowsOnlyNonZeroLow48Bits()
    {
        var validKeywords = new ulong[] { 1, 0x2, 0x1234_ABCDUL, MarkerLimits.MaxKeywords };
        foreach (var keywords in validKeywords)
        {
            var config = MarkerConfiguration.CreateDefault();
            config.Provider = config.Provider with { Keywords = keywords };
            Assert.True(ConfigurationValidator.Validate(config).IsValid, $"Keywords 应合法：0x{keywords:X}");
        }

        foreach (var keywords in new ulong[] { 0, MarkerLimits.MaxKeywords + 1, 0x8000_0000_0000_0000UL })
        {
            var config = MarkerConfiguration.CreateDefault();
            config.Provider = config.Provider with { Keywords = keywords };
            var result = ConfigurationValidator.Validate(config);
            Assert.False(result.IsValid, $"Keywords 应非法：0x{keywords:X}");
            Assert.Contains("Keywords", result.Errors.Single(message => message.Field == "provider.keywords").Message);
        }
    }

    [Test]
    public void Validate_Events_RequiresAtLeastOneAndAtMost32()
    {
        var empty = MarkerConfiguration.CreateDefault();
        empty.Events.Clear();
        var emptyResult = ConfigurationValidator.Validate(empty);
        Assert.False(emptyResult.IsValid);
        Assert.Contains("至少", emptyResult.Errors.Single().Message);

        var tooMany = MarkerConfiguration.CreateDefault();
        tooMany.Events.Clear();
        for (var i = 0; i < MarkerLimits.MaxEvents + 1; i++)
        {
            tooMany.Events.Add(Event(i + 1));
        }

        var manyResult = ConfigurationValidator.Validate(tooMany);
        Assert.False(manyResult.IsValid);
        Assert.Contains("不能超过", manyResult.Errors.Single(error => error.Field == "events").Message);

        tooMany.Events.RemoveAt(tooMany.Events.Count - 1);
        Assert.True(ConfigurationValidator.Validate(tooMany).IsValid, "恰好 32 条应合法");
    }

    [Test]
    public void Validate_EventIds_MustBeNonEmptyUniqueAndBounded()
    {
        var config = SingleEvent();
        config.Events[0].Id = " ";
        AssertError(config, "events[0].id", "事件 ID 不能为空");

        config = SingleEvent();
        config.Events[0].Id = new string('i', MarkerLimits.MaxIdLength + 1);
        AssertError(config, "events[0].id", "不能超过");

        config = SingleEvent();
        config.Events[0].Id = "bad\nid";
        AssertError(config, "events[0].id", "控制字符");

        config = SingleEvent();
        config.Events.Add(Event(2));
        config.Events[1].Id = "  " + config.Events[0].Id + "  ";
        AssertError(config, "events[1].id", "重复");
    }

    [Test]
    public void Validate_Label_IsRequiredBoundedAndSingleLine()
    {
        var config = SingleEvent();
        config.Events[0].Label = "  ";
        AssertError(config, "events[0].label", "显示名称不能为空");

        config = SingleEvent();
        config.Events[0].Label = new string('名', MarkerLimits.MaxLabelLength + 1);
        AssertError(config, "events[0].label", "不能超过");

        config = SingleEvent();
        config.Events[0].Label = "拖动\r\n开始";
        AssertError(config, "events[0].label", "控制字符");

        config = SingleEvent();
        config.Events[0].Label = new string('名', MarkerLimits.MaxLabelLength);
        Assert.True(ConfigurationValidator.Validate(config).IsValid, "恰好 64 个字符应合法");
    }

    [Test]
    public void Validate_EventName_EnforcesSafeEtwIdentifier()
    {
        foreach (var name in new[] { "DragStart", "_Marker", "drag.start-1", "A" + new string('x', 63) })
        {
            var config = SingleEvent();
            config.Events[0].EventName = name;
            Assert.True(ConfigurationValidator.Validate(config).IsValid, $"事件名应合法：{name}");
        }

        foreach (var name in new[]
                 {
                     "", "  ", "1Drag", "-Drag", "拖动开始", "Drag Start", "Drag/Start", "A" + new string('x', 64),
                 })
        {
            var config = SingleEvent();
            config.Events[0].EventName = name;
            var result = ConfigurationValidator.Validate(config);
            Assert.False(result.IsValid, $"事件名应非法：{name}");
            Assert.True(result.Errors.Any(error => error.Field == "events[0].eventName"));
        }
    }

    [Test]
    public void Validate_Hotkey_IsRequiredParsableAndUniqueAfterNormalization()
    {
        var missing = SingleEvent();
        missing.Events[0].Hotkey = "";
        AssertError(missing, "events[0].hotkey", "不能为空");

        var invalid = SingleEvent();
        invalid.Events[0].Hotkey = "F12";
        AssertError(invalid, "events[0].hotkey", "格式无效");

        var duplicate = MarkerConfiguration.CreateDefault();
        duplicate.Events[1].Hotkey = " alt + control + 1 ";
        var result = ConfigurationValidator.Validate(duplicate);
        Assert.False(result.IsValid);
        var error = result.Errors.Single(item => item.Field == "events[1].hotkey");
        Assert.Contains("Ctrl+Alt+1", error.Message);
        Assert.Contains("第 1 条事件", error.Message);
    }

    [Test]
    public void Validate_Payload_IsOptionalAndBoundedToSingleLine()
    {
        var empty = SingleEvent();
        empty.Events[0].Payload = "";
        Assert.True(ConfigurationValidator.Validate(empty).IsValid, "空附加文本应合法");

        var longPayload = SingleEvent();
        longPayload.Events[0].Payload = new string('数', MarkerLimits.MaxPayloadLength + 1);
        AssertError(longPayload, "events[0].payload", "不能超过");

        var multiline = SingleEvent();
        multiline.Events[0].Payload = "case-1\ncase-2";
        AssertError(multiline, "events[0].payload", "控制字符");

        var maxPayload = SingleEvent();
        maxPayload.Events[0].Payload = new string('数', MarkerLimits.MaxPayloadLength);
        Assert.True(ConfigurationValidator.Validate(maxPayload).IsValid, "恰好 1024 个字符应合法");
    }

    [Test]
    public void Validate_AllowsMultipleEventsWithTheSameEtwNameButDifferentHotkeys()
    {
        var config = SingleEvent();
        config.Events.Add(Event(2));
        config.Events[1].EventName = config.Events[0].EventName;

        Assert.True(ConfigurationValidator.Validate(config).IsValid);
    }

    [Test]
    public void Normalize_TrimsFieldsCanonicalizesHotkeyAndDoesNotMutateInput()
    {
        var input = SingleEvent();
        input.Provider = new ProviderSettings
        {
            Name = "  My-Trace  ",
            Guid = ProviderSettings.DefaultGuid,
            Keywords = 0x2A,
        };
        input.Events[0].Id = "  evt-1  ";
        input.Events[0].Label = "  标记一  ";
        input.Events[0].EventName = "  Drag.Start-1  ";
        input.Events[0].Hotkey = " alt + control + z ";
        input.Events[0].Payload = "  case-42  ";

        var normalized = ConfigurationValidator.Normalize(input);

        Assert.NotSame(input, normalized);
        Assert.NotSame(input.Provider, normalized.Provider);
        Assert.NotSame(input.Events[0], normalized.Events[0]);
        Assert.Equal("My-Trace", normalized.Provider.Name);
        Assert.Equal("8f2c1f3e-6a0b-4c1d-9e2f-1a2b3c4d5e6f", normalized.Provider.Guid.ToString("D"));
        Assert.Equal(0x2AUL, normalized.Provider.Keywords);
        Assert.Equal("evt-1", normalized.Events[0].Id);
        Assert.Equal("标记一", normalized.Events[0].Label);
        Assert.Equal("Drag.Start-1", normalized.Events[0].EventName);
        Assert.Equal("Ctrl+Alt+Z", normalized.Events[0].Hotkey);
        Assert.Equal("case-42", normalized.Events[0].Payload);

        Assert.Equal("  My-Trace  ", input.Provider.Name, "入参不应被规范化修改");
        Assert.Equal(" alt + control + z ", input.Events[0].Hotkey);
        Assert.Equal("  标记一  ", input.Events[0].Label);
    }

    [Test]
    public void Normalize_InvalidConfiguration_ThrowsConfigurationException()
    {
        var config = SingleEvent();
        config.Provider = config.Provider with { Keywords = 0 };

        var exception = Assert.Throws<ConfigurationException>(() => ConfigurationValidator.Normalize(config));

        Assert.Contains("Keywords 不能为 0", exception.Message);
    }

    private static EventDefinition Event(int number)
    {
        var key = number <= 24 ? $"F{number}" : ((char)('A' + (number - 25))).ToString();
        return new EventDefinition
        {
            Id = $"event-{number}",
            Label = $"事件 {number}",
            EventName = $"Marker{number}",
            Hotkey = $"Ctrl+Alt+Shift+{key}",
            Payload = $"payload-{number}",
        };
    }

    private static MarkerConfiguration SingleEvent()
    {
        var config = MarkerConfiguration.CreateDefault();
        config.Events.RemoveRange(1, config.Events.Count - 1);
        return config;
    }

    private static void AssertError(MarkerConfiguration config, string field, string messagePart)
    {
        var result = ConfigurationValidator.Validate(config);
        Assert.False(result.IsValid, $"配置应无效，期望字段 {field} 报错。");
        Assert.True(
            result.Errors.Any(error => error.Field == field && error.Message.Contains(messagePart, StringComparison.Ordinal)),
            $"期望字段 {field} 的消息包含“{messagePart}”，实际：{string.Join(" | ", result.Errors.Select(error => $"{error.Field}: {error.Message}"))}");
    }
}
