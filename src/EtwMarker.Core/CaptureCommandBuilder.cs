using System.Globalization;

namespace EtwMarker.Core;

/// <summary>生成与当前 Provider 设置一致的 logman 采集命令，供界面复制和文档引用。</summary>
public static class CaptureCommandBuilder
{
    public const string DefaultSessionName = "EtwMarkerTrace";
    public const string DefaultOutputPath = @"%TEMP%\EtwMarker.etl";

    /// <summary>
    /// Level=5（Verbose）覆盖发射器使用的 Informational(4)；
    /// Keywords 使用配置值，并在结尾追加 -ets 立即启动会话。
    /// </summary>
    public static string BuildLogmanStartCommand(ProviderSettings provider)
    {
        ValidateProvider(provider);

        var keywords = provider.Keywords.ToString("X", CultureInfo.InvariantCulture);
        return $"logman start {DefaultSessionName} -p \"{{{provider.Guid:D}}}\" 0x{keywords} 5 -o \"{DefaultOutputPath}\" -ets";
    }

    public static string BuildLogmanStopCommand() =>
        $"logman stop {DefaultSessionName} -ets";

    /// <summary>
    /// xperf 用户态 Provider 标识：GUID:Keywords:Level，GUID 不能带花括号。
    /// 带花括号的 {GUID}:Flags:Level 会被 xperf 解析成无效标志（0x3ec）。
    /// ETW 自描述事件级别为 Informational(4)，xperf 启用 Level 5 可覆盖；
    /// xperf 对用户态 Provider 使用":Flags:Level"语法，Flags 即 Keywords 掩码。
    /// </summary>
    public static string BuildXperfProviderSpec(ProviderSettings provider)
    {
        ValidateProvider(provider);
        var keywords = provider.Keywords.ToString("X", CultureInfo.InvariantCulture);
        return $"{provider.Guid:D}:0x{keywords}:5";
    }

    /// <summary>
    /// 给出可直接追加到现有 xperf 脚本 PROVIDERS 列表的批处理赋值语句（以 + 连接）。
    /// 必须用于独立于 NT Kernel Logger 的用户态会话，例如 catchWindowsVMPerf.bat 的 CatchUser。
    /// </summary>
    public static string BuildXperfProvidersAssignment(ProviderSettings provider) =>
        $"set \"PROVIDERS=%PROVIDERS%+{BuildXperfProviderSpec(provider)}\"";

    private static void ValidateProvider(ProviderSettings provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        var errors = new List<ValidationError>();
        ConfigurationValidator.ValidateProvider(provider, errors);
        if (errors.Count != 0)
        {
            throw new ArgumentException(
                string.Join(Environment.NewLine, errors.Select(error => error.Message)),
                nameof(provider));
        }
    }
}
