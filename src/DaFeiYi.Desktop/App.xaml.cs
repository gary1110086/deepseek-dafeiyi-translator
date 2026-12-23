using System.Windows;
using DaFeiYi.Desktop.Themes;
using DaFeiYi.Storage;
using WpfMessageBox = System.Windows.MessageBox;

namespace DaFeiYi.Desktop;

public partial class App : System.Windows.Application
{
    private Mutex? _singleton;
    private AppOrchestrator? _orchestrator;
    private WebSessionDiagnostics? _diag;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _singleton = new Mutex(true, "Local\\LightTranslate.Desktop.v1", out bool created);
        if (!created)
        {
            WpfMessageBox.Show("大肥译已经在运行，请在任务栏右下角托盘中右键打开。", "大肥译");
            Shutdown(0);
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            WpfMessageBox.Show("操作未完成，请重试。\n" + args.Exception.Message, "大肥译", MessageBoxButton.OK, MessageBoxImage.Information);
        };

        try
        {
            var settings = SettingsStore.Load();
            ThemeManager.Initialize(this, settings.UiTheme);
            _diag = new WebSessionDiagnostics(LocalVault.WebProfilePath);
            _diag.Record("app-start");
            _orchestrator = new AppOrchestrator(settings);
        }
        catch (Exception ex)
        {
            WpfMessageBox.Show("大肥译启动失败：" + ex.Message, "大肥译");
            Shutdown(1);
        }
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _diag?.Record(e.ReasonSessionEnding == ReasonSessionEnding.Logoff ? "system-logoff" : "system-shutdown");
        _orchestrator?.Dispose();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _diag?.Record("app-exit");
        _orchestrator?.Dispose();
        _singleton?.Dispose();
        base.OnExit(e);
    }
}
