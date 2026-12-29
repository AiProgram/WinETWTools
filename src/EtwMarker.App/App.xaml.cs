using System.Windows;
using System.Windows.Threading;

namespace EtwMarker.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        base.OnStartup(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (MainWindow is EtwMarker.App.MainWindow window)
        {
            window.Logger.Error("App", "Unhandled dispatcher exception", e.Exception);
        }

        // 保留应用状态，向用户显示可读错误；不把异常静默吞掉。
        MessageBox.Show(
            "ETW 复现标记遇到未处理的错误：\r\n\r\n" + e.Exception.Message,
            "ETW 复现标记",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
