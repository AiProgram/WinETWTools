namespace EtwMarker.Tests;

internal sealed class TemporaryDirectory : IDisposable
{
    public TemporaryDirectory()
    {
        // 某些受限环境不能写系统 TEMP；测试目录放在测试程序集自己的可写输出目录下。
        // 可用环境变量 ETWMARKER_TEST_TMP 指定其他可写根目录。
        var customRoot = Environment.GetEnvironmentVariable("ETWMARKER_TEST_TMP");
        var root = string.IsNullOrWhiteSpace(customRoot)
            ? System.IO.Path.Combine(AppContext.BaseDirectory, ".test-temp")
            : System.IO.Path.GetFullPath(customRoot);
        Path = System.IO.Path.Combine(
            root,
            "EtwMarker.Tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string name) => System.IO.Path.GetFullPath(System.IO.Path.Combine(Path, name));

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch
        {
            // 清理测试临时目录失败不应掩盖测试本身的断言结果。
        }
    }
}
