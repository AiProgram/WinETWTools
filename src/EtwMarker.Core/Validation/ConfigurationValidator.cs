using System.Text.RegularExpressions;

namespace EtwMarker.Core;

public sealed record ValidationError(string Field, string Message);

public sealed class ValidationResult
{
    private static readonly ValidationResult SuccessResult = new([]);

    private ValidationResult(IReadOnlyList<ValidationError> errors)
    {
        Errors = errors;
    }

    public IReadOnlyList<ValidationError> Errors { get; }

    public bool IsValid => Errors.Count == 0;

    internal static ValidationResult Success() => SuccessResult;

    internal static ValidationResult Failure(IReadOnlyList<ValidationError> errors) => new(errors);
}

/// <summary>
/// 配置校验与规范化。所有入口（保存、读取、应用设置）共用同一套规则，
/// 保证写入 ETW 的字段已经是 trim 后、GUID/快捷键规范化后的稳定值。
/// </summary>
public static partial class ConfigurationValidator
{
    private const string ProviderPattern = @"^[A-Za-z_][A-Za-z0-9_.-]*$";
    private const string EventNamePattern = @"^[A-Za-z_][A-Za-z0-9_.-]*$";

    [GeneratedRegex(ProviderPattern, RegexOptions.CultureInvariant)]
    private static partial Regex ProviderNameRegex();

    [GeneratedRegex(EventNamePattern, RegexOptions.CultureInvariant)]
    private static partial Regex EventNameRegex();

    public static ValidationResult Validate(MarkerConfiguration? configuration)
    {
        var errors = new List<ValidationError>();
        if (configuration is null)
        {
            errors.Add(new ValidationError("configuration", "配置不能为空。"));
            return ValidationResult.Failure(errors);
        }

        ValidateProvider(configuration.Provider, errors);
        ValidateEvents(configuration.Events, errors);
        return errors.Count == 0 ? ValidationResult.Success() : ValidationResult.Failure(errors);
    }

    /// <summary>返回规范化后的新对象，不修改入参。仅应在 Validate 通过后调用。</summary>
    public static MarkerConfiguration Normalize(MarkerConfiguration configuration)
    {
        var result = Validate(configuration);
        if (!result.IsValid)
        {
            throw new ConfigurationException(FormatErrors(result));
        }

        return new MarkerConfiguration
        {
            Provider = new ProviderSettings
            {
                Name = configuration.Provider.Name.Trim(),
                Guid = Guid.Parse(configuration.Provider.Guid.ToString("D")),
                Keywords = configuration.Provider.Keywords,
            },
            Events = configuration.Events.Select(definition =>
            {
                Hotkey.TryParse(definition.Hotkey, out var hotkey);
                return new EventDefinition
                {
                    Id = definition.Id.Trim(),
                    Label = definition.Label.Trim(),
                    EventName = definition.EventName.Trim(),
                    Hotkey = hotkey.ToString(),
                    Payload = (definition.Payload ?? string.Empty).Trim(),
                };
            }).ToList(),
        };
    }

    public static string FormatErrors(ValidationResult result) =>
        string.Join(Environment.NewLine, result.Errors.Select(error => error.Message));

    /// <summary>仅校验 Provider，供运行时构造发射器前复用。</summary>
    internal static void ValidateProvider(ProviderSettings? provider, List<ValidationError> errors)
    {
        if (provider is null)
        {
            errors.Add(new ValidationError("provider", "Provider 配置不能为空。"));
            return;
        }

        var name = provider.Name?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            errors.Add(new ValidationError("provider.name", "Provider 名称不能为空。"));
        }
        else if (name.Length > MarkerLimits.MaxProviderNameLength || !ProviderNameRegex().IsMatch(name))
        {
            errors.Add(new ValidationError(
                "provider.name",
                "Provider 名称须以 ASCII 字母或下划线开头，只能包含字母、数字、点（.）、下划线（_）、连字符（-），且不超过 128 个字符。"));
        }

        if (provider.Guid == Guid.Empty)
        {
            errors.Add(new ValidationError("provider.guid", "Provider GUID 不能为空 GUID。"));
        }

        if (provider.Keywords == 0)
        {
            errors.Add(new ValidationError("provider.keywords", "Keywords 不能为 0。"));
        }
        else if (provider.Keywords > MarkerLimits.MaxKeywords)
        {
            errors.Add(new ValidationError(
                "provider.keywords",
                $"Keywords 不能超过 0x{MarkerLimits.MaxKeywords:X}（低 48 位为用户可用位）。"));
        }
    }

    private static void ValidateEvents(List<EventDefinition>? events, List<ValidationError> errors)
    {
        if (events is null || events.Count == 0)
        {
            errors.Add(new ValidationError("events", "至少需要配置一条事件。"));
            return;
        }

        if (events.Count > MarkerLimits.MaxEvents)
        {
            errors.Add(new ValidationError("events", $"事件数量不能超过 {MarkerLimits.MaxEvents} 条。"));
        }

        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        var hotkeys = new Dictionary<Hotkey, int>();

        for (var i = 0; i < events.Count; i++)
        {
            var definition = events[i];
            var fieldPrefix = $"events[{i}]";
            var displayPrefix = $"第 {i + 1} 条事件：";

            if (definition is null)
            {
                errors.Add(new ValidationError(fieldPrefix, $"{displayPrefix}事件定义不能为空。"));
                continue;
            }

            var id = definition.Id?.Trim() ?? string.Empty;
            if (id.Length == 0)
            {
                errors.Add(new ValidationError($"{fieldPrefix}.id", $"{displayPrefix}事件 ID 不能为空。"));
            }
            else
            {
                if (id.Length > MarkerLimits.MaxIdLength || HasControlCharacter(id))
                {
                    errors.Add(new ValidationError(
                        $"{fieldPrefix}.id",
                        $"{displayPrefix}事件 ID 不能包含控制字符，且不能超过 {MarkerLimits.MaxIdLength} 个字符。"));
                }

                if (ids.TryGetValue(id, out var previousIndex))
                {
                    errors.Add(new ValidationError(
                        $"{fieldPrefix}.id",
                        $"{displayPrefix}事件 ID 与第 {previousIndex + 1} 条事件重复。"));
                }
                else
                {
                    ids.Add(id, i);
                }
            }

            var label = definition.Label?.Trim() ?? string.Empty;
            if (label.Length == 0)
            {
                errors.Add(new ValidationError($"{fieldPrefix}.label", $"{displayPrefix}显示名称不能为空。"));
            }
            else if (label.Length > MarkerLimits.MaxLabelLength)
            {
                errors.Add(new ValidationError(
                    $"{fieldPrefix}.label",
                    $"{displayPrefix}显示名称不能超过 {MarkerLimits.MaxLabelLength} 个字符。"));
            }
            else if (HasControlCharacter(label))
            {
                errors.Add(new ValidationError(
                    $"{fieldPrefix}.label",
                    $"{displayPrefix}显示名称不能包含控制字符（如换行）。"));
            }

            var eventName = definition.EventName?.Trim() ?? string.Empty;
            if (eventName.Length == 0)
            {
                errors.Add(new ValidationError($"{fieldPrefix}.eventName", $"{displayPrefix}ETW 事件名不能为空。"));
            }
            else if (eventName.Length > MarkerLimits.MaxEventNameLength || !EventNameRegex().IsMatch(eventName))
            {
                errors.Add(new ValidationError(
                    $"{fieldPrefix}.eventName",
                    $"{displayPrefix}ETW 事件名须以 ASCII 字母或下划线开头，只能包含字母、数字、点（.）、下划线（_）、连字符（-），且不超过 64 个字符。"));
            }

            var hotkeyText = definition.Hotkey?.Trim() ?? string.Empty;
            if (hotkeyText.Length == 0)
            {
                errors.Add(new ValidationError($"{fieldPrefix}.hotkey", $"{displayPrefix}快捷键不能为空。"));
            }
            else if (!Hotkey.TryParse(hotkeyText, out var hotkey))
            {
                errors.Add(new ValidationError(
                    $"{fieldPrefix}.hotkey",
                    $"{displayPrefix}快捷键格式无效，示例：Ctrl+Alt+1、Shift+F8、Win+Alt+D。"));
            }
            else if (hotkeys.TryGetValue(hotkey, out var previousIndex))
            {
                errors.Add(new ValidationError(
                    $"{fieldPrefix}.hotkey",
                    $"{displayPrefix}快捷键 {hotkey} 与第 {previousIndex + 1} 条事件重复。"));
            }
            else
            {
                hotkeys.Add(hotkey, i);
            }

            var payload = definition.Payload ?? string.Empty;
            if (payload.Trim().Length > MarkerLimits.MaxPayloadLength)
            {
                errors.Add(new ValidationError(
                    $"{fieldPrefix}.payload",
                    $"{displayPrefix}附加文本不能超过 {MarkerLimits.MaxPayloadLength} 个字符。"));
            }
            else if (HasControlCharacter(payload))
            {
                errors.Add(new ValidationError(
                    $"{fieldPrefix}.payload",
                    $"{displayPrefix}附加文本不能包含控制字符（如换行）。"));
            }
        }
    }

    private static bool HasControlCharacter(string text) =>
        text.Any(character => char.IsControl(character));
}
