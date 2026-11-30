using Microsoft.UI.Xaml;

namespace LogOrganizer.WinUI;

public partial class App : Application
{
    private Mutex? _mutex;
    private TrayApplicationContext? _application;

    public App()
    {
        // A XAML event handler that throws without catching does not surface a managed dialog:
        // WinUI stows the exception and the process dies natively (0xc000027b in
        // Microsoft.UI.Xaml.dll). Without a handler here that crash leaves no trace, which is
        // exactly what made the 0.07 ticket-box crash so hard to pin down. Record it and let the
        // app keep running where it can.
        UnhandledException += OnXamlUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        InitializeComponent();
    }

    private static void OnXamlUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        CrashLog.Write(e.Exception, "未处理的界面异常");
    }

    private static void OnDomainUnhandledException(object sender, System.UnhandledExceptionEventArgs e) =>
        CrashLog.Write(e.ExceptionObject as Exception, "未处理的进程异常");

    internal void ToggleWindow() => _application?.ToggleWindow();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            _mutex = new Mutex(initiallyOwned: false, TrayApplicationContext.MutexName, out _);
            if (!_mutex.WaitOne(TimeSpan.Zero, exitContext: false))
            {
                _mutex.Dispose();
                _mutex = null;
                TrayApplicationContext.ShowAlreadyRunning();
                Exit();
                return;
            }
        }
        catch (AbandonedMutexException)
        {
            // An abandoned mutex is now owned by this process.
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "单实例检查失败，按首次启动继续");
        }

        try
        {
            _application = new TrayApplicationContext(this);
            _application.Start();
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "启动失败");
            TrayApplicationContext.ShowStartupError(ex);
            Exit();
        }
    }

    internal void Shutdown()
    {
        _application?.Dispose();
        _application = null;
        ReleaseSingleInstance();
        Exit();
    }

    internal void ReleaseSingleInstance()
    {
        try
        {
            _mutex?.ReleaseMutex();
        }
        catch (ApplicationException)
        {
        }

        _mutex?.Dispose();
        _mutex = null;
    }
}
