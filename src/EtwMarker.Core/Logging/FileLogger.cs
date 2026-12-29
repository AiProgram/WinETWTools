using System.Globalization;
using System.Text;

namespace EtwMarker.Core.Logging;

/// <summary>
/// 零第三方依赖的轻量文件日志：
/// - 每次调用追加一行 UTF-8 文本，立即关闭文件，不长期占用句柄；
/// - 单文件超过上限时按大小滚动，最多保留 MaxFiles 个文件（含当前文件）；
/// - 内部串行化写入，任何日志错误都只记录到 LastError，不向业务代码抛出。
/// </summary>
public sealed class FileLogger
{
    public const long DefaultMaxFileBytes = 2 * 1024 * 1024;
    public const int DefaultMaxFiles = 4;

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private readonly object _gate = new();

    public FileLogger(
        string filePath,
        long maxFileBytes = DefaultMaxFileBytes,
        int maxFiles = DefaultMaxFiles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        if (maxFileBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxFileBytes), "日志文件大小上限必须大于 0。");
        }

        if (maxFiles < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxFiles), "日志文件保留数量至少为 1。");
        }

        FilePath = Path.GetFullPath(filePath);
        MaxFileBytes = maxFileBytes;
        MaxFiles = maxFiles;
    }

    public string FilePath { get; }

    public long MaxFileBytes { get; }

    public int MaxFiles { get; }

    /// <summary>最近一次写入失败的原因；成功后不会自动清空，便于界面提示曾经失败。</summary>
    public string? LastError { get; private set; }

    public int FailedWriteCount { get; private set; }

    public void Info(string category, string message, params (string Name, object? Value)[] fields) =>
        Write("INFO", category, message, exception: null, fields);

    public void Warning(string category, string message, params (string Name, object? Value)[] fields) =>
        Write("WARN", category, message, exception: null, fields);

    public void Error(string category, string message, params (string Name, object? Value)[] fields) =>
        Write("ERROR", category, message, exception: null, fields);

    public void Error(string category, string message, Exception exception, params (string Name, object? Value)[] fields) =>
        Write("ERROR", category, message, exception, fields);

    private void Write(
        string level,
        string category,
        string message,
        Exception? exception,
        (string Name, object? Value)[]? fields)
    {
        lock (_gate)
        {
            try
            {
                var line = FormatLine(DateTimeOffset.Now, level, category, message, exception, fields);
                var directory = Path.GetDirectoryName(FilePath)
                                ?? throw new InvalidOperationException("无法确定日志目录。");
                Directory.CreateDirectory(directory);

                // StreamWriter.WriteLine 在 Windows 上使用 CRLF；按 UTF-8 字节数预估滚动阈值。
                var incomingBytes = Utf8NoBom.GetByteCount(line) + 2;
                if (File.Exists(FilePath))
                {
                    var currentLength = new FileInfo(FilePath).Length;
                    if (currentLength > 0 && currentLength + incomingBytes > MaxFileBytes)
                    {
                        Rotate();
                    }
                }

                using var stream = new FileStream(
                    FilePath,
                    FileMode.Append,
                    FileAccess.Write,
                    FileShare.ReadWrite | FileShare.Delete,
                    bufferSize: 4096,
                    FileOptions.None);
                using var writer = new StreamWriter(stream, Utf8NoBom, bufferSize: 1024, leaveOpen: false)
                {
                    NewLine = "\r\n",
                };
                writer.WriteLine(line);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                // 落盘是辅助能力，不能因为只读目录、磁盘满或文件被占用而影响 ETW 标记。
                LastError = error.Message;
                FailedWriteCount++;
            }
        }
    }

    private void Rotate()
    {
        if (MaxFiles <= 1)
        {
            File.Delete(FilePath);
            return;
        }

        // 从最旧的备份开始腾位置：EtwMarker.log -> .1 -> .2 -> ... -> .(MaxFiles-1)
        for (var index = MaxFiles - 1; index >= 1; index--)
        {
            var source = index == 1 ? FilePath : $"{FilePath}.{index - 1}";
            var destination = $"{FilePath}.{index}";
            if (File.Exists(source))
            {
                File.Move(source, destination, overwrite: true);
            }
            else if (File.Exists(destination))
            {
                // 不留下超过保留代数或序号断档的旧文件。
                File.Delete(destination);
            }
        }
    }

    private static string FormatLine(
        DateTimeOffset timestamp,
        string level,
        string category,
        string message,
        Exception? exception,
        (string Name, object? Value)[]? fields)
    {
        var line = new StringBuilder(160);
        line.Append(timestamp.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture));
        line.Append(" [").Append(level).Append("] ");
        line.Append(SingleLine(category)).Append(": ").Append(SingleLine(message));

        if (exception is not null)
        {
            AppendField(line, "exceptionType", exception.GetType().FullName);
            AppendField(line, "exception", exception.ToString());
        }

        if (fields is not null)
        {
            foreach (var (name, value) in fields)
            {
                AppendField(line, name, value);
            }
        }

        return line.ToString();
    }

    private static void AppendField(StringBuilder line, string name, object? value)
    {
        line.Append(' ').Append(name).Append('=');
        switch (value)
        {
            case null:
                line.Append("null");
                break;
            case string text:
                AppendQuoted(line, text);
                break;
            case bool flag:
                line.Append(flag ? "true" : "false");
                break;
            case Enum enumValue:
                AppendQuoted(line, enumValue.ToString());
                break;
            case IFormattable formattable:
                line.Append(formattable.ToString(format: null, CultureInfo.InvariantCulture));
                break;
            default:
                AppendQuoted(line, value.ToString() ?? string.Empty);
                break;
        }
    }

    private static void AppendQuoted(StringBuilder line, string value)
    {
        line.Append('"');
        foreach (var character in value)
        {
            switch (character)
            {
                case '\\':
                    line.Append("\\\\");
                    break;
                case '"':
                    line.Append("\\\"");
                    break;
                case '\r':
                    line.Append("\\r");
                    break;
                case '\n':
                    line.Append("\\n");
                    break;
                case '\t':
                    line.Append("\\t");
                    break;
                default:
                    if (char.IsControl(character))
                    {
                        line.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        line.Append(character);
                    }

                    break;
            }
        }

        line.Append('"');
    }

    private static string SingleLine(string? text) =>
        (text ?? string.Empty).Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);
}
