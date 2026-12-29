namespace EtwMarker.Core.Logging;

/// <summary>
/// 日志默认写到 %LOCALAPPDATA%\EtwMarker\logs\EtwMarker.log；
/// 该目录不可写时退回可执行文件旁的 logs\，再退回系统临时目录。
/// 环境变量 ETWMARKER_LOG_DIR 可显式指定目录。
/// </summary>
public static class LogPathResolver
{
    public const string DirectoryOverrideEnvironmentVariable = "ETWMARKER_LOG_DIR";
    public const string DefaultFileName = "EtwMarker.log";

    public static string ResolveDefaultLogFilePath() =>
        Resolve(
            Environment.GetEnvironmentVariable(DirectoryOverrideEnvironmentVariable),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            AppContext.BaseDirectory,
            Path.GetTempPath());

    internal static string Resolve(
        string? overrideDirectory,
        string? localAppDataDirectory,
        string baseDirectory,
        string? tempDirectory,
        Func<string, bool>? canPrepareDirectory = null)
    {
        if (!string.IsNullOrWhiteSpace(overrideDirectory))
        {
            return Path.Combine(Path.GetFullPath(overrideDirectory.Trim()), DefaultFileName);
        }

        canPrepareDirectory ??= TryPrepareWritableDirectory;
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(localAppDataDirectory))
        {
            candidates.Add(Path.Combine(localAppDataDirectory, "EtwMarker", "logs"));
        }

        if (!string.IsNullOrWhiteSpace(baseDirectory))
        {
            candidates.Add(Path.Combine(Path.GetFullPath(baseDirectory), "logs"));
        }

        if (!string.IsNullOrWhiteSpace(tempDirectory))
        {
            candidates.Add(Path.Combine(Path.GetFullPath(tempDirectory), "EtwMarker", "logs"));
        }

        foreach (var candidate in candidates)
        {
            if (canPrepareDirectory(candidate))
            {
                return Path.Combine(candidate, DefaultFileName);
            }
        }

        // 全部不可写时仍返回一个确定的绝对路径；真正写入失败只会进入 FileLogger.LastError。
        var fallbackRoot = !string.IsNullOrWhiteSpace(baseDirectory)
            ? Path.GetFullPath(baseDirectory)
            : AppContext.BaseDirectory;
        return Path.Combine(fallbackRoot, "logs", DefaultFileName);
    }

    private static bool TryPrepareWritableDirectory(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var probePath = Path.Combine(directory, ".log-write-probe-" + Guid.NewGuid().ToString("N"));
            using (new FileStream(probePath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
            {
                // DeleteOnClose：关闭句柄即删除探针。
            }

            return true;
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or NotSupportedException or System.Security.SecurityException)
        {
            return false;
        }
    }
}
