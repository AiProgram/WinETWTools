using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using EtwMarker.App.ViewModels;
using EtwMarker.Core;

namespace EtwMarker.App;

public partial class MainWindow : Window
{
    private const int WmHotkey = 0x0312;

    private readonly ConfigurationStore _store;
    private readonly ObservableCollection<EventRowViewModel> _rows = [];
    private readonly Dictionary<string, EventRowViewModel> _rowsById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, EventDefinition> _definitionsById = new(StringComparer.Ordinal);
    private readonly Dictionary<int, string> _hotkeyEventIds = [];

    private MarkerConfiguration _configuration;
    private EtwMarkerEmitter _emitter;
    private IntPtr _windowHandle;
    private HwndSource? _hwndSource;
    private int _nextHotkeyId = GlobalHotkeyRegistrar.MinHotkeyId;
    private string _startupWarning = string.Empty;
    private bool _isClosed;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = this;

        _store = new ConfigurationStore(ConfigurationStore.ResolveDefaultFilePath());
        try
        {
            _configuration = _store.Load();
        }
        catch (Exception exception) when (exception is ConfigurationException or IOException or UnauthorizedAccessException)
        {
            // 配置损坏不应阻止工具启动：回退到固定默认值，并且不覆盖原文件。
            _configuration = MarkerConfiguration.CreateDefault();
            _startupWarning = exception.Message;
        }

        _emitter = new EtwMarkerEmitter(_configuration.Provider);
        _emitter.EmissionAvailabilityChanged += OnEmissionAvailabilityChanged;
        BuildRows();
        UpdateProviderSummary();
        UpdateCollectorIndicator();
    }

    public ObservableCollection<EventRowViewModel> Rows => _rows;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _windowHandle = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(_windowHandle);
        _hwndSource?.AddHook(WndProc);
        RegisterAllHotkeys();
    }

    protected override void OnClosed(EventArgs e)
    {
        _isClosed = true;
        UnregisterAllHotkeys();
        _hwndSource?.RemoveHook(WndProc);
        _hwndSource = null;
        _emitter.EmissionAvailabilityChanged -= OnEmissionAvailabilityChanged;
        _emitter.Dispose();
        base.OnClosed(e);
    }

    private IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmHotkey &&
            _hotkeyEventIds.TryGetValue(wParam.ToInt32(), out var eventId) &&
            _definitionsById.TryGetValue(eventId, out var definition) &&
            _rowsById.TryGetValue(eventId, out var row))
        {
            handled = true;
            // 由系统在按键时投递消息，不激活窗口，因此不会打断正在复现的操作。
            Trigger(definition, row);
        }

        return IntPtr.Zero;
    }

    private void BuildRows()
    {
        _rows.Clear();
        _rowsById.Clear();
        _definitionsById.Clear();

        for (var i = 0; i < _configuration.Events.Count; i++)
        {
            var definition = _configuration.Events[i];
            var hotkeyText = Hotkey.TryParse(definition.Hotkey, out var hotkey)
                ? hotkey.ToString()
                : definition.Hotkey;
            var row = new EventRowViewModel(
                definition.Id,
                definition.Label,
                definition.EventName,
                (i + 1).ToString("D2", CultureInfo.InvariantCulture),
                hotkeyText);
            _rows.Add(row);
            _rowsById.Add(definition.Id, row);
            _definitionsById.Add(definition.Id, definition);
        }
    }

    private void UpdateProviderSummary()
    {
        var provider = _configuration.Provider;
        ProviderNameText.Text = provider.Name;
        ProviderNameText.ToolTip = provider.Name;
        ProviderGuidText.Text = "GUID  " + provider.Guid.ToString("D");
        KeywordsText.Text = "Keywords 0x" + provider.Keywords.ToString("X", CultureInfo.InvariantCulture);
        XperfProviderSpecText.Text = CaptureCommandBuilder.BuildXperfProviderSpec(provider);
        XperfProviderSpecText.ToolTip =
            "xperf 用户态 Provider 标识（GUID:Keywords:Level，GUID 不带花括号）。" + Environment.NewLine +
            "请追加到现有 xperf 脚本独立于 NT Kernel Logger 的用户态 PROVIDERS 列表，例如 CatchUser。";
    }

    /// <summary>
    /// ETW 启用/停用 Provider 时由 EventSource 通知，可能来自 ETW 线程；切回 UI 线程更新徽标。
    /// 不轮询、不访问 ETW 会话管理接口。
    /// </summary>
    private void OnEmissionAvailabilityChanged(object? sender, EventArgs e)
    {
        if (_isClosed || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
        {
            return;
        }

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!_isClosed)
            {
                UpdateCollectorIndicator();
            }
        }));
    }

    private void UpdateCollectorIndicator()
    {
        bool enabled;
        try
        {
            enabled = _emitter.IsEmissionEnabled;
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        if (enabled)
        {
            CollectorStatusText.Text = "已连接采集";
            CollectorStatusText.Foreground = FindBrush("SuccessBrush");
            CollectorBadge.Background = FindBrush("SuccessSoftBrush");
            CollectorDot.Fill = FindBrush("SuccessBrush");
            CollectorBadge.ToolTip =
                "当前有 Level 与 Keywords 匹配的 ETW 会话正在采集此 Provider（例如 CatchUser、logman 或 WPR）。" +
                Environment.NewLine + "现在触发的事件会写入 trace。";
        }
        else
        {
            CollectorStatusText.Text = "未连接采集";
            CollectorStatusText.Foreground = FindBrush("WarningBrush");
            CollectorBadge.Background = FindBrush("WarningSoftBrush");
            CollectorDot.Fill = FindBrush("WarningBrush");
            CollectorBadge.ToolTip =
                "当前没有 Level 与 Keywords 匹配的 ETW 会话，触发的事件不会被记录。" + Environment.NewLine +
                "使用 xperf 时，请把下方采集标识追加到独立用户态会话（如 CatchUser）的 PROVIDERS；" +
                Environment.NewLine + "也可以使用 logman/WPR 单独采集。";
        }
    }

    private void RegisterAllHotkeys()
    {
        _hotkeyEventIds.Clear();
        _nextHotkeyId = GlobalHotkeyRegistrar.MinHotkeyId;
        var registered = 0;

        foreach (var definition in _configuration.Events)
        {
            if (!_rowsById.TryGetValue(definition.Id, out var row))
            {
                continue;
            }

            if (_windowHandle == IntPtr.Zero || !Hotkey.TryParse(definition.Hotkey, out var hotkey))
            {
                row.SetStatus("快捷键尚未注册，可点击“发送”或检查设置", StatusKind.Error);
                continue;
            }

            var id = _nextHotkeyId++;
            if (GlobalHotkeyRegistrar.TryRegister(_windowHandle, id, hotkey, out var errorCode))
            {
                _hotkeyEventIds.Add(id, definition.Id);
                registered++;
                row.SetStatus("就绪，等待触发", StatusKind.Neutral);
            }
            else
            {
                row.SetStatus(
                    $"快捷键不可用：{GlobalHotkeyRegistrar.DescribeWin32Error(errorCode)}可在设置中更换",
                    StatusKind.Error);
            }
        }

        UpdateReadyFooter(registered);
    }

    private void UnregisterAllHotkeys()
    {
        if (_windowHandle == IntPtr.Zero)
        {
            _hotkeyEventIds.Clear();
            return;
        }

        foreach (var id in _hotkeyEventIds.Keys)
        {
            GlobalHotkeyRegistrar.Unregister(_windowHandle, id);
        }

        _hotkeyEventIds.Clear();
    }

    private void UpdateReadyFooter(int registered)
    {
        var total = _configuration.Events.Count;
        var failed = total - registered;

        if (failed > 0)
        {
            FooterStatusText.Text = $"部分就绪 · {registered}/{total} 个快捷键生效，{failed} 个可用“发送”按钮替代";
            FooterStatusText.Foreground = FindBrush("WarningBrush");
            FooterStatusText.ToolTip = "注册失败的组合键可能已被其他程序占用。请关闭冲突程序，或在“设置”里换一个快捷键。";
        }
        else if (_startupWarning.Length > 0)
        {
            FooterStatusText.Text = $"已使用默认配置 · {registered}/{total} 个全局快捷键生效";
            FooterStatusText.Foreground = FindBrush("WarningBrush");
            FooterStatusText.ToolTip = "原配置读取失败：" + Environment.NewLine + _startupWarning;
        }
        else
        {
            FooterStatusText.Text = $"已就绪 · {registered}/{total} 个全局快捷键生效 · 按快捷键或点击“发送”即可标记";
            FooterStatusText.Foreground = FindBrush("TextSecondaryBrush");
            FooterStatusText.ToolTip = "点击“设置”可自定义 Provider、事件、快捷键和附加文本。";
        }
    }

    private void Trigger(EventDefinition definition, EventRowViewModel row)
    {
        try
        {
            var outcome = _emitter.Emit(definition);
            var time = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
            if (outcome == EmitOutcome.Sent)
            {
                row.SetStatus($"已发送到 ETW · {time}", StatusKind.Success);
            }
            else
            {
                row.SetStatus($"已触发但未记录 · 当前没有匹配的采集会话 · {time}", StatusKind.Warning);
            }

            // 正常情况下启用/停用已由 ETW 回调更新；这里再同步一次，保证首次触发时状态绝不滞后。
            UpdateCollectorIndicator();
        }
        catch (Exception exception)
        {
            row.SetStatus("发送失败：" + exception.Message, StatusKind.Error);
        }
    }

    private void SendButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: EventRowViewModel row } &&
            _definitionsById.TryGetValue(row.Id, out var definition))
        {
            Trigger(definition, row);
        }
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SettingsWindow(_configuration) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.Result is { } updated)
        {
            ApplyConfiguration(updated);
        }
    }

    /// <summary>
    /// 应用设置：只有 Provider 改变时才重建 EventSource；任何一步失败都保留或恢复原运行时。
    /// </summary>
    private void ApplyConfiguration(MarkerConfiguration updated)
    {
        var providerChanged = !_configuration.Provider.Equals(updated.Provider);
        if (!providerChanged)
        {
            try
            {
                _store.Save(updated);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                ShowSaveError(exception);
                return;
            }

            _configuration = updated;
            _startupWarning = string.Empty;
            RefreshRuntime();
            return;
        }

        UnregisterAllHotkeys();
        var previousProvider = _configuration.Provider;
        _emitter.EmissionAvailabilityChanged -= OnEmissionAvailabilityChanged;
        _emitter.Dispose();

        EtwMarkerEmitter replacement;
        try
        {
            replacement = new EtwMarkerEmitter(updated.Provider);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _emitter = new EtwMarkerEmitter(previousProvider);
            _emitter.EmissionAvailabilityChanged += OnEmissionAvailabilityChanged;
            RegisterAllHotkeys();
            UpdateCollectorIndicator();
            MessageBox.Show(
                this,
                "新的 Provider 配置无法启用，已保留原设置。\r\n\r\n" + exception.Message,
                "ETW 复现标记",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        try
        {
            _store.Save(updated);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            replacement.Dispose();
            _emitter = new EtwMarkerEmitter(previousProvider);
            _emitter.EmissionAvailabilityChanged += OnEmissionAvailabilityChanged;
            RegisterAllHotkeys();
            UpdateCollectorIndicator();
            ShowSaveError(exception);
            return;
        }

        _emitter = replacement;
        _emitter.EmissionAvailabilityChanged += OnEmissionAvailabilityChanged;
        _configuration = updated;
        _startupWarning = string.Empty;
        RefreshRuntime();
    }

    private void RefreshRuntime()
    {
        // 重新注册窗口上的热键，使键位和事件行与最新配置完全对应。
        UnregisterAllHotkeys();
        BuildRows();
        UpdateProviderSummary();
        RegisterAllHotkeys();
        UpdateCollectorIndicator();
    }

    private void ShowSaveError(Exception exception)
    {
        MessageBox.Show(
            this,
            "无法保存配置，已保留当前运行的设置。\r\n\r\n" + exception.Message,
            "ETW 复现标记",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    private void CopyXperfSpec_Click(object sender, RoutedEventArgs e)
    {
        var provider = _configuration.Provider;
        string spec;
        string assignment;
        try
        {
            spec = CaptureCommandBuilder.BuildXperfProviderSpec(provider);
            assignment = CaptureCommandBuilder.BuildXperfProvidersAssignment(provider);
            Clipboard.SetText(spec);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            FooterStatusText.Text = "复制失败，剪贴板暂时不可用，请稍后重试";
            FooterStatusText.Foreground = FindBrush("DangerBrush");
            FooterStatusText.ToolTip = exception.Message;
            return;
        }

        FooterStatusText.Text = "已复制 xperf 采集标识，追加到用户态 PROVIDERS 即可";
        FooterStatusText.Foreground = FindBrush("SuccessBrush");
        FooterStatusText.ToolTip =
            $"xperf Provider 标识：{spec}{Environment.NewLine}{Environment.NewLine}" +
            "它必须交给独立于 NT Kernel Logger 的用户态会话采集，例如 catchWindowsVMPerf.bat 的 CatchUser。" +
            Environment.NewLine + Environment.NewLine +
            "在现有 PROVIDERS 赋值之后追加下面一行（只需一次）：" + Environment.NewLine +
            assignment + Environment.NewLine + Environment.NewLine +
            "脚本最后的 xperf -merge 会把 CatchUser 的 ETL 一并合并，无需再单独合并标记载荷。";
    }

    private void CopyLogmanCommand_Click(object sender, RoutedEventArgs e)
    {
        var startCommand = CaptureCommandBuilder.BuildLogmanStartCommand(_configuration.Provider);
        var stopCommand = CaptureCommandBuilder.BuildLogmanStopCommand();
        try
        {
            Clipboard.SetText(startCommand);
            FooterStatusText.Text = "已复制 logman 启动命令，请在管理员终端运行";
            FooterStatusText.Foreground = FindBrush("SuccessBrush");
            FooterStatusText.ToolTip =
                $"start: {startCommand}{Environment.NewLine}stop:  {stopCommand}";
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            FooterStatusText.Text = "复制失败，剪贴板暂时不可用，请稍后重试";
            FooterStatusText.Foreground = FindBrush("DangerBrush");
            FooterStatusText.ToolTip = exception.Message;
        }
    }

    private Brush FindBrush(string resourceKey) => (Brush)FindResource(resourceKey);
}
