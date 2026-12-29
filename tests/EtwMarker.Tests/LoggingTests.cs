using System.Text;
using System.Text.RegularExpressions;
using EtwMarker.Core;
using EtwMarker.Core.Logging;

namespace EtwMarker.Tests;

internal sealed class LoggingTests
{
    [Test]
    public void Info_WritesReadableUtf8LineWithStableFieldsAndEscaping()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("logs/EtwMarker.log");
        var logger = new FileLogger(path);

        logger.Info(
            "Marker",
            "Emitted",
            ("via", "hotkey"),
            ("eventName", "DragStart"),
            ("label", "拖动开始"),
            ("payload", "case \"42\"\nnext"),
            ("count", 3),
            ("connected", true),
            ("outcome", EmitOutcome.Sent));

        var bytes = File.ReadAllBytes(path);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "日志应为无 BOM UTF-8");
        var text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        Assert.True(text.EndsWith("\r\n", StringComparison.Ordinal), "每条日志应以 CRLF 结束");
        var line = text[..^2];
        var pattern =
            "^\\d{4}-\\d{2}-\\d{2}T\\d{2}:\\d{2}:\\d{2}\\.\\d{3}[+-]\\d{2}:\\d{2} " +
            "\\[INFO\\] Marker: Emitted via=\"hotkey\" eventName=\"DragStart\" label=\"拖动开始\" " +
            "payload=\"case \\\\\"42\\\\\"\\\\nnext\" count=3 connected=true outcome=\"Sent\"$";
        Assert.True(Regex.IsMatch(line, pattern), "日志字段格式不符合预期：" + line);
        Assert.Contains("拖动开始", text, "中文应 UTF-8 原样落盘");
        Assert.Equal(0, logger.FailedWriteCount);
        Assert.Null(logger.LastError);
    }

    [Test]
    public void WarningAndError_CarrySeverityExceptionAndInvariantValues()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("logs/EtwMarker.log");
        var logger = new FileLogger(path);
        logger.Warning("Marker", "Triggered but not recorded", ("outcome", EmitOutcome.NoListener), ("code", -7));
        logger.Error("Config", "Save failed", new InvalidOperationException("bad\r\nthing"), ("path", "C:\\traces\\用例"));

        var lines = File.ReadAllLines(path);
        Assert.Equal(2, lines.Length);
        Assert.Contains("[WARN] Marker: Triggered but not recorded outcome=\"NoListener\" code=-7", lines[0]);
        Assert.Contains("[ERROR] Config: Save failed exceptionType=\"System.InvalidOperationException\"", lines[1]);
        Assert.Contains("bad\\r\\nthing", lines[1], "异常消息中的换行必须转义，保证一条日志一行");
        Assert.Contains("path=\"C:\\\\traces\\\\用例\"", lines[1]);
        Assert.Equal(0, logger.FailedWriteCount);
    }

    [Test]
    public void Append_NewLoggerInstanceKeepsExistingLines()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("logs/EtwMarker.log");
        new FileLogger(path).Info("App", "First", ("processId", 1));
        new FileLogger(path).Info("App", "Second", ("processId", 2));

        var lines = File.ReadAllLines(path);

        Assert.Equal(2, lines.Length);
        Assert.Contains("[INFO] App: First processId=1", lines[0]);
        Assert.Contains("[INFO] App: Second processId=2", lines[1]);
    }

    [Test]
    public void Rotation_KeepsCurrentAndNewestBackupsWithinConfiguredCountAndSize()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("logs/EtwMarker.log");
        // 单条记录约 148 字节；上限 200 字节使每条新记录都触发一次滚动。
        const long maxBytes = 200;
        var logger = new FileLogger(path, maxFileBytes: maxBytes, maxFiles: 3);
        for (var index = 1; index <= 8; index++)
        {
            logger.Info("Rotate", $"message-{index:D2}", ("padding", new string('x', 76)));
        }

        Assert.Null(logger.LastError);
        Assert.Equal(0, logger.FailedWriteCount);
        Assert.True(File.Exists(path));
        Assert.True(File.Exists(path + ".1"));
        Assert.True(File.Exists(path + ".2"));
        Assert.False(File.Exists(path + ".3"), "maxFiles=3 时只保留当前文件和两个备份");
        Assert.Contains("message-08", File.ReadAllText(path));
        Assert.Contains("message-07", File.ReadAllText(path + ".1"));
        Assert.Contains("message-06", File.ReadAllText(path + ".2"));
        Assert.DoesNotContain("message-05", string.Concat(Directory.GetFiles(Path.GetDirectoryName(path)!).Select(File.ReadAllText)));
        foreach (var logFile in Directory.GetFiles(Path.GetDirectoryName(path)!))
        {
            Assert.True(new FileInfo(logFile).Length <= maxBytes, $"滚动后单个文件不应超过上限：{logFile}");
        }
    }

    [Test]
    public void Rotation_SingleFileModeReplacesCurrentWithoutBackups()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("logs/EtwMarker.log");
        var logger = new FileLogger(path, maxFileBytes: 220, maxFiles: 1);
        for (var index = 1; index <= 4; index++)
        {
            logger.Info("Rotate", $"only-{index}", ("padding", new string('x', 80)));
        }

        Assert.True(File.Exists(path));
        Assert.False(File.Exists(path + ".1"));
        Assert.True(new FileInfo(path).Length <= 220);
        Assert.Contains("only-4", File.ReadAllText(path));
        Assert.Null(logger.LastError);
    }

    [Test]
    public void OversizedSingleLine_IsStillWrittenAndRollsOnNextEntry()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("logs/EtwMarker.log");
        var logger = new FileLogger(path, maxFileBytes: 160, maxFiles: 2);

        logger.Info("Large", "oversized", ("data", new string('数', 80)));
        Assert.True(File.Exists(path));
        Assert.True(new FileInfo(path).Length > 160);
        logger.Info("Large", "small-after");

        Assert.Null(logger.LastError);
        Assert.Contains("small-after", File.ReadAllText(path));
        Assert.True(File.Exists(path + ".1"));
        Assert.Contains("oversized", File.ReadAllText(path + ".1"));
    }

    [Test]
    public void Write_IsThreadSafeAndNeverInterleavesPartialLines()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("logs/EtwMarker.log");
        var logger = new FileLogger(path, maxFileBytes: 8 * 1024 * 1024, maxFiles: 2);

        Parallel.For(0, 200, index =>
            logger.Info("Concurrent", "line", ("index", index), ("text", "中文-" + new string('x', 80))));

        var lines = File.ReadAllLines(path);
        Assert.Equal(200, lines.Length);
        Assert.True(lines.All(line => line.Contains("[INFO] Concurrent: line index=", StringComparison.Ordinal)));
        var indexes = lines.Select(line =>
        {
            var match = Regex.Match(line, " index=(\\d+) ");
            Assert.True(match.Success, "每行应包含完整 index 字段：" + line);
            return int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        }).OrderBy(value => value).ToArray();
        Assert.SequenceEqual(Enumerable.Range(0, 200), indexes);
        Assert.Null(logger.LastError);
    }

    [Test]
    public void Write_UnwritableDestination_IsReportedButNeverThrowsOrDisruptsCaller()
    {
        using var directory = new TemporaryDirectory();
        var blockerFile = directory.File("not-a-directory");
        File.WriteAllText(blockerFile, "occupied");
        var impossiblePath = Path.Combine(blockerFile, "logs", "EtwMarker.log");
        var logger = new FileLogger(impossiblePath);

        logger.Info("App", "Started");
        logger.Warning("Marker", "Still running");

        Assert.Equal(2, logger.FailedWriteCount);
        Assert.NotNull(logger.LastError);
        Assert.False(File.Exists(impossiblePath));
        Assert.Contains("occupied", File.ReadAllText(blockerFile), "失败时不应破坏占位文件");
    }

    [Test]
    public void Constructor_RejectsInvalidLimits()
    {
        Assert.Throws<ArgumentException>(() => new FileLogger(" "));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FileLogger("EtwMarker.log", maxFileBytes: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FileLogger("EtwMarker.log", maxFiles: 0));
    }

    [Test]
    public void LogPathResolver_PrefersLocalAppDataThenPortableThenTemp()
    {
        using var directory = new TemporaryDirectory();
        var local = directory.File("LocalAppData");
        var app = directory.File("AppDir");
        var temp = directory.File("TempDir");
        var expectedLocal = Path.Combine(local, "EtwMarker", "logs", LogPathResolver.DefaultFileName);
        var expectedPortable = Path.Combine(app, "logs", LogPathResolver.DefaultFileName);
        var expectedTemp = Path.Combine(temp, "EtwMarker", "logs", LogPathResolver.DefaultFileName);

        Assert.Equal(expectedLocal, LogPathResolver.Resolve(null, local, app, temp, _ => true));
        Assert.Equal(expectedPortable, LogPathResolver.Resolve(null, local, app, temp,
            candidate => !candidate.StartsWith(local, StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(expectedTemp, LogPathResolver.Resolve(null, local, app, temp,
            candidate => candidate.StartsWith(temp, StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(expectedPortable, LogPathResolver.Resolve(null, local, app, temp, _ => false),
            "全部不可写时仍返回确定路径，由 FileLogger 记录 LastError");
    }

    [Test]
    public void LogPathResolver_ExplicitOverrideAndEnvironmentVariableAreHonored()
    {
        using var directory = new TemporaryDirectory();
        var overrideDirectory = directory.File("custom-logs");
        var expected = Path.Combine(overrideDirectory, LogPathResolver.DefaultFileName);
        var probed = false;
        var resolved = LogPathResolver.Resolve(
            "  " + overrideDirectory + "  ",
            directory.File("local"),
            directory.File("app"),
            directory.File("temp"),
            _ =>
            {
                probed = true;
                return true;
            });
        Assert.Equal(expected, resolved);
        Assert.False(probed, "显式指定日志目录时不应探测其他位置");

        var previous = Environment.GetEnvironmentVariable(LogPathResolver.DirectoryOverrideEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable(LogPathResolver.DirectoryOverrideEnvironmentVariable, overrideDirectory);
            Assert.Equal(expected, LogPathResolver.ResolveDefaultLogFilePath());
        }
        finally
        {
            Environment.SetEnvironmentVariable(LogPathResolver.DirectoryOverrideEnvironmentVariable, previous);
        }
    }
}
