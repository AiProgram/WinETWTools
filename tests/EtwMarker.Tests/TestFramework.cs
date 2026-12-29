using System.Diagnostics;
using System.Reflection;
using System.Text;

namespace EtwMarker.Tests;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class TestAttribute : Attribute
{
}

internal static class Assert
{
    public static void True(bool condition, string? message = null)
    {
        if (!condition)
        {
            throw new AssertionException(message ?? "期望为 true，实际为 false。");
        }
    }

    public static void False(bool condition, string? message = null)
    {
        if (condition)
        {
            throw new AssertionException(message ?? "期望为 false，实际为 true。");
        }
    }

    public static void Equal<T>(T expected, T actual, string? message = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new AssertionException(
                $"{message ?? "值不相等。"}{Environment.NewLine}  期望: {Format(expected)}{Environment.NewLine}  实际: {Format(actual)}");
        }
    }

    public static void NotEqual<T>(T notExpected, T actual, string? message = null)
    {
        if (EqualityComparer<T>.Default.Equals(notExpected, actual))
        {
            throw new AssertionException(message ?? $"值不应等于 {Format(notExpected)}。");
        }
    }

    public static void Null(object? value, string? message = null)
    {
        if (value is not null)
        {
            throw new AssertionException(message ?? $"期望为 null，实际为 {Format(value)}。");
        }
    }

    public static void NotNull(object? value, string? message = null)
    {
        if (value is null)
        {
            throw new AssertionException(message ?? "期望非 null，实际为 null。");
        }
    }

    public static void Same(object? expected, object? actual, string? message = null)
    {
        if (!ReferenceEquals(expected, actual))
        {
            throw new AssertionException(message ?? "期望为同一个对象引用。");
        }
    }

    public static void NotSame(object? first, object? second, string? message = null)
    {
        if (ReferenceEquals(first, second))
        {
            throw new AssertionException(message ?? "期望为不同的对象引用。");
        }
    }

    public static void Contains(string expectedSubstring, string? actual, string? message = null)
    {
        if (actual is null || !actual.Contains(expectedSubstring, StringComparison.Ordinal))
        {
            throw new AssertionException(
                $"{message ?? "字符串未包含期望内容。"}{Environment.NewLine}  期望包含: {Format(expectedSubstring)}{Environment.NewLine}  实际: {Format(actual)}");
        }
    }

    public static void DoesNotContain(string unexpectedSubstring, string? actual, string? message = null)
    {
        if (actual is not null && actual.Contains(unexpectedSubstring, StringComparison.Ordinal))
        {
            throw new AssertionException(
                $"{message ?? "字符串不应包含指定内容。"}{Environment.NewLine}  不应包含: {Format(unexpectedSubstring)}{Environment.NewLine}  实际: {Format(actual)}");
        }
    }

    public static void SequenceEqual<T>(
        IEnumerable<T> expected,
        IEnumerable<T> actual,
        string? message = null)
    {
        var expectedArray = expected.ToArray();
        var actualArray = actual.ToArray();
        if (expectedArray.Length != actualArray.Length)
        {
            throw new AssertionException(
                $"{message ?? "序列长度不同。"}{Environment.NewLine}  期望 ({expectedArray.Length}): {FormatSequence(expectedArray)}{Environment.NewLine}  实际 ({actualArray.Length}): {FormatSequence(actualArray)}");
        }

        for (var i = 0; i < expectedArray.Length; i++)
        {
            if (!EqualityComparer<T>.Default.Equals(expectedArray[i], actualArray[i]))
            {
                throw new AssertionException(
                    $"{message ?? "序列元素不同。"} 位置 {i}。{Environment.NewLine}  期望 ({expectedArray.Length}): {FormatSequence(expectedArray)}{Environment.NewLine}  实际 ({actualArray.Length}): {FormatSequence(actualArray)}");
            }
        }
    }

    public static void Empty<T>(IEnumerable<T> collection, string? message = null)
    {
        var count = collection.Count();
        if (count != 0)
        {
            throw new AssertionException(message ?? $"期望为空集合，实际有 {count} 项。");
        }
    }

    public static void NotEmpty<T>(IEnumerable<T> collection, string? message = null)
    {
        if (!collection.Any())
        {
            throw new AssertionException(message ?? "期望非空集合，实际为空。");
        }
    }

    public static TException Throws<TException>(Action action, string? message = null)
        where TException : Exception
    {
        ArgumentNullException.ThrowIfNull(action);
        try
        {
            action();
        }
        catch (TException expected)
        {
            return expected;
        }
        catch (Exception unexpected)
        {
            throw new AssertionException(
                $"{message ?? $"期望抛出 {typeof(TException).Name}。"} 实际抛出 {unexpected.GetType().Name}: {unexpected.Message}",
                unexpected);
        }

        throw new AssertionException(message ?? $"期望抛出 {typeof(TException).Name}，但没有异常。");
    }

    private static string Format<T>(T value) => value switch
    {
        null => "<null>",
        string text => "\"" + text.Replace("\r", "\\r").Replace("\n", "\\n") + "\"",
        _ => value.ToString() ?? "<null>",
    };

    private static string FormatSequence<T>(IEnumerable<T> values) =>
        "[" + string.Join(", ", values.Select(Format)) + "]";
}

internal sealed class AssertionException : Exception
{
    public AssertionException(string message)
        : base(message)
    {
    }

    public AssertionException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

internal static class TestRunner
{
    public static int RunAll(Assembly assembly, string? filter = null)
    {
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch (IOException)
        {
            // 输出被重定向到不支持修改编码的宿主时保持默认编码。
        }

        var tests = assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Public)
                .Where(method => method.GetCustomAttribute<TestAttribute>() is not null)
                .Select(method => (Type: type, Method: method)))
            .Where(test => filter is null ||
                           test.Method.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                           test.Type.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(test => test.Type.Name, StringComparer.Ordinal)
            .ThenBy(test => test.Method.Name, StringComparer.Ordinal)
            .ToList();

        if (tests.Count == 0)
        {
            Console.Error.WriteLine(filter is null
                ? "没有发现任何测试。"
                : $"没有匹配筛选条件 \"{filter}\" 的测试。");
            return 2;
        }

        Console.WriteLine($"EtwMarker.Tests  ·  {assembly.GetName().Name}  ·  {tests.Count} 个测试");
        Console.WriteLine(new string('─', 78));

        var passed = 0;
        var failed = 0;
        var total = Stopwatch.StartNew();
        var failures = new List<string>();
        var currentType = string.Empty;

        foreach (var (type, method) in tests)
        {
            if (type.Name != currentType)
            {
                currentType = type.Name;
                Console.WriteLine();
                Console.WriteLine($"[{currentType}]");
            }

            var watch = Stopwatch.StartNew();
            try
            {
                var instance = Activator.CreateInstance(type, nonPublic: true)
                               ?? throw new InvalidOperationException($"无法创建测试类 {type.FullName}。");
                try
                {
                    method.Invoke(instance, null);
                }
                finally
                {
                    if (instance is IDisposable disposable)
                    {
                        disposable.Dispose();
                    }
                }

                passed++;
                Console.WriteLine($"  PASS  {method.Name}  ({watch.Elapsed.TotalMilliseconds:F1} ms)");
            }
            catch (Exception exception)
            {
                failed++;
                Exception actual = exception;
                if (exception is TargetInvocationException { InnerException: not null } wrapped)
                {
                    actual = wrapped.InnerException!;
                }
                Console.WriteLine($"  FAIL  {method.Name}  ({watch.Elapsed.TotalMilliseconds:F1} ms)");
                var detail = actual is AssertionException
                    ? actual.Message
                    : $"{actual.GetType().Name}: {actual.Message}{Environment.NewLine}{actual.StackTrace}";
                failures.Add($"{type.Name}.{method.Name}{Environment.NewLine}{detail}");
            }
        }

        total.Stop();
        Console.WriteLine();
        Console.WriteLine(new string('─', 78));
        if (failures.Count != 0)
        {
            Console.WriteLine("失败详情：");
            foreach (var failure in failures)
            {
                Console.WriteLine();
                Console.WriteLine(failure);
            }

            Console.WriteLine();
        }

        Console.WriteLine($"结果：{passed} 通过，{failed} 失败，共 {tests.Count} 个测试  ·  {total.Elapsed.TotalSeconds:F2} s");
        return failed == 0 ? 0 : 1;
    }
}
