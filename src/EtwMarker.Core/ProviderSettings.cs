namespace EtwMarker.Core;

/// <summary>
/// ETW Provider 的身份与过滤信息。默认值固定，用户配置是可选的。
/// </summary>
public sealed record ProviderSettings
{
    public const string DefaultName = "EtwMarker-Repro";

    /// <summary>默认 Provider GUID，采集端需要与它保持一致。</summary>
    public static readonly Guid DefaultGuid =
        new("8f2c1f3e-6a0b-4c1d-9e2f-1a2b3c4d5e6f");

    public const ulong DefaultKeywords = 0x1UL;

    public string Name { get; init; } = DefaultName;

    public Guid Guid { get; init; } = DefaultGuid;

    public ulong Keywords { get; init; } = DefaultKeywords;
}

/// <summary>输入长度、数量与取值范围限制。</summary>
public static class MarkerLimits
{
    public const int MaxProviderNameLength = 128;
    public const int MaxEvents = 32;
    public const int MaxIdLength = 64;
    public const int MaxLabelLength = 64;
    public const int MaxEventNameLength = 64;
    public const int MaxPayloadLength = 1024;

    /// <summary>EventSource 的高位 Keywords 由运行时使用，用户只使用低 48 位。</summary>
    public const ulong MaxKeywords = 0x0000_FFFF_FFFF_FFFFUL;
}
