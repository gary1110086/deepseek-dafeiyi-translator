using System.IO;
using System.Windows;
using System.Windows.Threading;
using DaFeiYi.Desktop.Themes;

namespace DaFeiYi.Core.Tests;

internal sealed class TempScope : IDisposable
{
    public string Dir { get; }

    public TempScope()
    {
        Dir = Path.Combine(Path.GetTempPath(), "DaFeiYi-Tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Dir);
    }

    public string File(string name) => Path.Combine(Dir, name);

    public void Dispose()
    {
        try { if (Directory.Exists(Dir)) Directory.Delete(Dir, true); } catch { }
    }
}

public sealed class WpfTestHost : IDisposable
{
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private Dispatcher? _dispatcher;
    private Exception? _initError;

    public WpfTestHost()
    {
        _thread = new Thread(() =>
        {
            try
            {
                _dispatcher = Dispatcher.CurrentDispatcher;
                var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                ThemeManager.Initialize(app, "ocean");
            }
            catch (Exception ex) { _initError = ex; }
            finally { _ready.Set(); }

            if (_initError is null) Dispatcher.Run();
        });
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.IsBackground = true;
        _thread.Start();
        _ready.Wait(10000);
        if (_initError is not null) throw new InvalidOperationException("WPF STA test host failed to initialize.", _initError);
    }

    public void Run(Action action)
    {
        Exception? failure = null;
        _dispatcher!.Invoke(() =>
        {
            try { action(); }
            catch (Exception ex) { failure = ex; }
        });
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    public static T Offscreen<T>(T window) where T : Window
    {
        window.ShowInTaskbar = false;
        window.ShowActivated = false;
        window.Opacity = 0;
        window.Left = -32000;
        window.Top = -32000;
        return window;
    }

    public void Dispose()
    {
        if (_dispatcher is not null && !_dispatcher.HasShutdownStarted)
            _dispatcher.InvokeShutdown();
        _thread.Join(3000);
        _ready.Dispose();
    }
}
