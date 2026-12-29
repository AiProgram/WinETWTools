using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace EtwMarker.Core;

/// <summary>
/// 本地 JSON 配置存储。没有配置文件时直接使用默认值；保存前校验、规范化并原子替换。
/// </summary>
public sealed class ConfigurationStore
{
    public const string OverrideEnvironmentVariable = "ETWMARKER_CONFIG";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public ConfigurationStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        FilePath = Path.GetFullPath(filePath);
    }

    public string FilePath { get; }

    public static string DefaultFilePath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EtwMarker",
            "config.json");

    /// <summary>可执行文件旁的便携配置文件，用于 LocalAppData 不可写或被限制的环境。</summary>
    public static string PortableFilePath =>
        Path.Combine(AppContext.BaseDirectory, "EtwMarker.config.json");

    /// <summary>
    /// 选择实际使用的配置路径：
    /// 1. 环境变量 ETWMARKER_CONFIG 指定的路径（便于自动化、便携部署）；
    /// 2. 通常为 %LOCALAPPDATA%\EtwMarker\config.json；
    /// 3. 如果该目录无法创建或写入，则退回到可执行文件旁的 EtwMarker.config.json。
    /// 解析阶段不创建配置文件，只做一次极小的可写性探测。
    /// </summary>
    public static string ResolveDefaultFilePath() =>
        ResolveDefaultFilePath(
            Environment.GetEnvironmentVariable(OverrideEnvironmentVariable),
            DefaultFilePath,
            PortableFilePath);

    internal static string ResolveDefaultFilePath(
        string? overridePath,
        string localFilePath,
        string portableFilePath,
        Func<string, bool>? canWriteDirectory = null)
    {
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            return Path.GetFullPath(overridePath.Trim());
        }

        canWriteDirectory ??= CanPrepareWritableDirectory;
        var localDirectory = Path.GetDirectoryName(localFilePath);
        if (!string.IsNullOrWhiteSpace(localDirectory) && canWriteDirectory(localDirectory))
        {
            return localFilePath;
        }

        return portableFilePath;
    }

    /// <summary>创建目录并实际写入/删除一个探针文件，避免仅凭目录存在误判可写。</summary>
    private static bool CanPrepareWritableDirectory(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var probePath = Path.Combine(directory, ".write-probe-" + Guid.NewGuid().ToString("N"));
            using (new FileStream(probePath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
            {
                // DeleteOnClose：句柄关闭时自动清理探针。
            }

            return true;
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or NotSupportedException or System.Security.SecurityException)
        {
            return false;
        }
    }

    /// <summary>读取并校验配置；文件不存在时返回默认配置，且不会创建文件。</summary>
    public MarkerConfiguration Load()
    {
        if (!File.Exists(FilePath))
        {
            return MarkerConfiguration.CreateDefault();
        }

        MarkerConfiguration? configuration;
        try
        {
            var json = File.ReadAllText(FilePath, Encoding.UTF8);
            configuration = JsonSerializer.Deserialize<MarkerConfiguration>(json, JsonOptions);
        }
        catch (JsonException exception)
        {
            throw new ConfigurationException("配置文件不是有效的 JSON，或字段类型不正确。", exception);
        }

        if (configuration is null)
        {
            throw new ConfigurationException("配置文件内容为空。");
        }

        var validation = ConfigurationValidator.Validate(configuration);
        if (!validation.IsValid)
        {
            throw new ConfigurationException("配置文件内容无效：" + Environment.NewLine +
                                             ConfigurationValidator.FormatErrors(validation));
        }

        return ConfigurationValidator.Normalize(configuration);
    }

    /// <summary>校验并原子写入配置。无效配置不会覆盖已有文件。</summary>
    public void Save(MarkerConfiguration configuration)
    {
        var normalized = ConfigurationValidator.Normalize(configuration);
        var json = JsonSerializer.Serialize(normalized, JsonOptions);

        var directory = Path.GetDirectoryName(FilePath)
                        ?? throw new ConfigurationException("无法确定配置目录。");
        Directory.CreateDirectory(directory);

        var temporaryPath = FilePath + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, json, Utf8NoBom);
            File.Move(temporaryPath, FilePath, overwrite: true);
        }
        catch
        {
            TryDelete(temporaryPath);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // 保留原始异常；临时文件清理失败不影响调用方看到的错误。
        }
    }
}
