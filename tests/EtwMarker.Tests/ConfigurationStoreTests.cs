using System.Text;
using System.Text.Json;
using EtwMarker.Core;

namespace EtwMarker.Tests;

internal sealed class ConfigurationStoreTests
{
    [Test]
    public void ResolveDefaultFilePath_PrefersWritableUserDirectoryThenPortableFallback()
    {
        using var directory = new TemporaryDirectory();
        var local = directory.File("local/EtwMarker/config.json");
        var portable = directory.File("app/EtwMarker.config.json");
        string? checkedDirectory = null;

        var writable = ConfigurationStore.ResolveDefaultFilePath(
            overridePath: null,
            localFilePath: local,
            portableFilePath: portable,
            canWriteDirectory: path =>
            {
                checkedDirectory = path;
                return true;
            });
        Assert.Equal(local, writable);
        Assert.Equal(Path.GetDirectoryName(local), checkedDirectory);

        var fallback = ConfigurationStore.ResolveDefaultFilePath(
            overridePath: null,
            localFilePath: local,
            portableFilePath: portable,
            canWriteDirectory: _ => false);
        Assert.Equal(portable, fallback);
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "EtwMarker.config.json"), ConfigurationStore.PortableFilePath);
    }

    [Test]
    public void ResolveDefaultFilePath_ExplicitOverrideWinsWithoutProbing()
    {
        using var directory = new TemporaryDirectory();
        var overridden = directory.File("custom/my-settings.json");
        var probed = false;

        var resolved = ConfigurationStore.ResolveDefaultFilePath(
            "  " + overridden + "  ",
            directory.File("local/config.json"),
            directory.File("portable/config.json"),
            _ =>
            {
                probed = true;
                return true;
            });

        Assert.Equal(overridden, resolved);
        Assert.False(probed, "显式覆盖路径不应触碰其他目录");

        var ignoredWhitespace = ConfigurationStore.ResolveDefaultFilePath(
            "   ",
            directory.File("local/config.json"),
            directory.File("portable/config.json"),
            _ => false);
        Assert.Equal(directory.File("portable/config.json"), ignoredWhitespace);
    }

    [Test]
    public void ResolveDefaultFilePath_EnvironmentVariableIsHonoredAndRestored()
    {
        using var directory = new TemporaryDirectory();
        var customPath = directory.File("env/custom.json");
        var previous = Environment.GetEnvironmentVariable(ConfigurationStore.OverrideEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable(ConfigurationStore.OverrideEnvironmentVariable, customPath);
            Assert.Equal(customPath, ConfigurationStore.ResolveDefaultFilePath());
        }
        finally
        {
            Environment.SetEnvironmentVariable(ConfigurationStore.OverrideEnvironmentVariable, previous);
        }
    }

    [Test]
    public void ResolveDefaultFilePath_RealEnvironmentAlwaysReturnsAUsableAbsoluteLocation()
    {
        var previous = Environment.GetEnvironmentVariable(ConfigurationStore.OverrideEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable(ConfigurationStore.OverrideEnvironmentVariable, null);
            var resolved = ConfigurationStore.ResolveDefaultFilePath();
            Assert.True(Path.IsPathFullyQualified(resolved), "配置路径必须是绝对路径");
            Assert.True(
                resolved == ConfigurationStore.DefaultFilePath || resolved == ConfigurationStore.PortableFilePath,
                $"实际解析结果应为用户目录或便携路径：{resolved}");
        }
        finally
        {
            Environment.SetEnvironmentVariable(ConfigurationStore.OverrideEnvironmentVariable, previous);
        }
    }

    [Test]
    public void Load_MissingFile_ReturnsDefaultsWithoutCreatingFile()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("nested/config.json");
        var store = new ConfigurationStore(path);

        var loaded = store.Load();

        Assert.Equal(ProviderSettings.DefaultName, loaded.Provider.Name);
        Assert.Equal(4, loaded.Events.Count);
        Assert.False(File.Exists(path), "仅读取默认配置时不应写磁盘");
        Assert.False(Directory.Exists(Path.GetDirectoryName(path)), "仅读取默认配置时不应创建目录");
    }

    [Test]
    public void SaveThenLoad_RoundTripsCustomProviderAndUnicodeContent()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("nested/settings/config.json");
        var store = new ConfigurationStore(path);
        var config = MarkerConfiguration.CreateDefault();
        config.Provider = new ProviderSettings
        {
            Name = "Contoso-Repro-01",
            Guid = Guid.Parse("3d8ad2c9-a4f6-4a84-b6d9-5f6e7a8b9c0d"),
            Keywords = 0xABCD,
        };
        config.Events.RemoveRange(2, 2);
        config.Events[0].Label = "拖动开始 · 用例 42";
        config.Events[0].Payload = "case-42/中文";
        config.Events[1].EventName = "Drag.End-v1";
        config.Events[1].Hotkey = "Shift+F8";
        config.Events[1].Payload = "";

        store.Save(config);
        var loaded = store.Load();

        Assert.Equal("Contoso-Repro-01", loaded.Provider.Name);
        Assert.Equal("3d8ad2c9-a4f6-4a84-b6d9-5f6e7a8b9c0d", loaded.Provider.Guid.ToString("D"));
        Assert.Equal(0xABCDUL, loaded.Provider.Keywords);
        Assert.Equal(2, loaded.Events.Count);
        Assert.Equal("拖动开始 · 用例 42", loaded.Events[0].Label);
        Assert.Equal("case-42/中文", loaded.Events[0].Payload);
        Assert.Equal("Drag.End-v1", loaded.Events[1].EventName);
        Assert.Equal("Shift+F8", loaded.Events[1].Hotkey);
        Assert.Equal("", loaded.Events[1].Payload);
        Assert.Equal("drag-start", loaded.Events[0].Id);
        Assert.Equal("drag-end", loaded.Events[1].Id);
    }

    [Test]
    public void Save_WritesReadableUtf8JsonAtomically()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("config.json");
        var store = new ConfigurationStore(path);

        store.Save(MarkerConfiguration.CreateDefault());

        var bytes = File.ReadAllBytes(path);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "不应写入 UTF-8 BOM");
        var json = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        Assert.Contains("\"provider\"", json);
        Assert.Contains("\"keywords\": 1", json);
        Assert.Contains("\"events\"", json);
        Assert.Contains("拖动开始", json, "中文应可读，不应全部转义为 \\uXXXX");
        Assert.DoesNotContain("\\u62D6", json);
        Assert.Contains("\n", json, "应使用缩进格式");
        Assert.False(File.Exists(path + ".tmp"), "原子替换后不应残留临时文件");
    }

    [Test]
    public void Save_InvalidConfiguration_ThrowsAndKeepsExistingFile()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("config.json");
        var store = new ConfigurationStore(path);
        store.Save(MarkerConfiguration.CreateDefault());
        var before = File.ReadAllText(path);

        var invalid = MarkerConfiguration.CreateDefault();
        invalid.Events[1].Hotkey = invalid.Events[0].Hotkey;
        var exception = Assert.Throws<ConfigurationException>(() => store.Save(invalid));

        Assert.Contains("重复", exception.Message);
        Assert.Equal(before, File.ReadAllText(path), "无效配置不应覆盖已有文件");
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Test]
    public void Save_NormalizesFieldsBeforeWriting()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("config.json");
        var store = new ConfigurationStore(path);
        var config = MarkerConfiguration.CreateDefault();
        config.Provider = config.Provider with { Name = "  Trimmed-Trace  ", Keywords = 0x10 };
        config.Events.RemoveRange(1, 3);
        config.Events[0].Label = "  拖动开始  ";
        config.Events[0].EventName = "  DragStart  ";
        config.Events[0].Hotkey = " control + alt + 1 ";
        config.Events[0].Payload = "  drag-case  ";

        store.Save(config);
        var loaded = store.Load();
        var json = File.ReadAllText(path);

        Assert.Contains("\"name\": \"Trimmed-Trace\"", json);
        Assert.Contains("\"hotkey\": \"Ctrl+Alt+1\"", json);
        Assert.Contains("\"payload\": \"drag-case\"", json);
        Assert.Equal("拖动开始", loaded.Events[0].Label);
        Assert.Equal("DragStart", loaded.Events[0].EventName);
        Assert.Equal("Ctrl+Alt+1", loaded.Events[0].Hotkey);
        Assert.Equal("drag-case", loaded.Events[0].Payload);
    }

    [Test]
    public void Load_MalformedJson_ThrowsConfigurationExceptionWithInnerJsonException()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("config.json");
        File.WriteAllText(path, "{ this is not json", Encoding.UTF8);
        var store = new ConfigurationStore(path);

        var exception = Assert.Throws<ConfigurationException>(() => store.Load());

        Assert.Contains("JSON", exception.Message);
        Assert.True(exception.InnerException is JsonException, "应保留原始 JsonException 便于排查");
    }

    [Test]
    public void Load_JsonNull_ThrowsConfigurationException()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("config.json");
        File.WriteAllText(path, "null", Encoding.UTF8);

        var exception = Assert.Throws<ConfigurationException>(() => new ConfigurationStore(path).Load());

        Assert.Contains("为空", exception.Message);
    }

    [Test]
    public void Load_WrongFieldType_ThrowsConfigurationException()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("config.json");
        File.WriteAllText(path, """{ "provider": { "keywords": "not-a-number" }, "events": [] }""", Encoding.UTF8);

        var exception = Assert.Throws<ConfigurationException>(() => new ConfigurationStore(path).Load());

        Assert.Contains("字段类型", exception.Message);
        Assert.NotNull(exception.InnerException);
    }

    [Test]
    public void Load_SemanticallyInvalidFile_ListsValidationErrors()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("config.json");
        var config = MarkerConfiguration.CreateDefault();
        config.Provider = config.Provider with { Name = "invalid name with spaces" };
        config.Events[1].Hotkey = "Ctrl+Alt+1";
        var json = JsonSerializer.Serialize(config, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        });
        File.WriteAllText(path, json, Encoding.UTF8);

        var exception = Assert.Throws<ConfigurationException>(() => new ConfigurationStore(path).Load());

        Assert.Contains("Provider 名称", exception.Message);
        Assert.Contains("快捷键", exception.Message);
        Assert.Contains("重复", exception.Message);
    }

    [Test]
    public void Load_HandWrittenJson_NormalizesOptionalWhitespaceCaseAndComments()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("config.json");
        var json = """
                   {
                     // 手工编辑的配置也走同一套校验与规范化
                     "provider": {
                       "name": "  Manual-Trace  ",
                       "guid": "3D8AD2C9-A4F6-4A84-B6D9-5F6E7A8B9C0D",
                       "keywords": 16,
                     },
                     "events": [
                       {
                         "id": " manual-1 ",
                         "label": "  手动标记  ",
                         "eventName": " Manual.Marker ",
                         "hotkey": " alt + shift + m ",
                         "payload": " note ",
                       },
                     ],
                   }
                   """;
        File.WriteAllText(path, json, Encoding.UTF8);

        var loaded = new ConfigurationStore(path).Load();

        Assert.Equal("Manual-Trace", loaded.Provider.Name);
        Assert.Equal("3d8ad2c9-a4f6-4a84-b6d9-5f6e7a8b9c0d", loaded.Provider.Guid.ToString("D"));
        Assert.Equal(16UL, loaded.Provider.Keywords);
        Assert.Equal("manual-1", loaded.Events[0].Id);
        Assert.Equal("手动标记", loaded.Events[0].Label);
        Assert.Equal("Manual.Marker", loaded.Events[0].EventName);
        Assert.Equal("Alt+Shift+M", loaded.Events[0].Hotkey);
        Assert.Equal("note", loaded.Events[0].Payload);
    }
}
