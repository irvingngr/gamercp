using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;

namespace GamerCP;

public partial class App : System.Windows.Application
{
    private const string MutexName = @"Global\GamerCP_SingleInstance_Mutex_v1";
    private const string ActivateEventName = @"Global\GamerCP_ActivateWindow_Event_v1";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _activateEvent;

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private const int SW_RESTORE = 9;

    protected override void OnStartup(StartupEventArgs e)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            LogFatal("AppDomain.UnhandledException", args.ExceptionObject as Exception);
        DispatcherUnhandledException += (_, args) =>
            LogFatal("DispatcherUnhandledException", args.Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            LogFatal("TaskScheduler.UnobservedTaskException", args.Exception);
            args.SetObserved();
        };

        if (GamerCP.Services.WindowsServicesOptimizerService.TryExecuteCliArgs(e.Args, new GamerCP.Services.ConfigService()))
        {
            Shutdown(0);
            return;
        }

        _instanceMutex = new Mutex(true, MutexName, out bool createdNew);

        if (!createdNew)
        {
            try
            {
                using var existingEvent = EventWaitHandle.OpenExisting(ActivateEventName);
                existingEvent.Set();
            }
            catch { }

            Shutdown();
            return;
        }

        bool isWindowsStartupLaunch = e.Args.Any(a =>
            string.Equals(a, "--startup", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));

        SplashScreen? splash = null;
        if (!isWindowsStartupLaunch)
        {
            try
            {
                splash = new SplashScreen("Assets/splash.png");
                splash.Show(autoClose: false, topMost: true);
            }
            catch { }
        }

        try
        {
            _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
            var listenerThread = new Thread(WaitForSecondInstanceActivation)
            {
                IsBackground = true,
                Name = "GamerCP_SingleInstanceListener"
            };
            listenerThread.Start();
        }
        catch { }

        base.OnStartup(e);

        var mainWin = new MainWindow(isWindowsStartupLaunch, splash);
        MainWindow = mainWin;
        mainWin.Show();
    }

    private static void LogFatal(string source, Exception? ex)
    {
        if (ex == null) return;
        try
        {
            string logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gamercp.crash.log");
            File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{source}] {ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch { }
    }

    private void WaitForSecondInstanceActivation()
    {
        while (_activateEvent != null)
        {
            try
            {
                _activateEvent.WaitOne();
                Dispatcher.Invoke(() =>
                {
                    if (MainWindow is MainWindow win)
                    {
                        win.BringToFrontFromSecondInstance();
                        var hwnd = new WindowInteropHelper(win).Handle;
                        if (hwnd != IntPtr.Zero)
                        {
                            ShowWindow(hwnd, SW_RESTORE);
                            SetForegroundWindow(hwnd);
                        }
                    }
                });
            }
            catch
            {
                break;
            }
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _activateEvent?.Dispose();
            _instanceMutex?.ReleaseMutex();
            _instanceMutex?.Dispose();
        }
        catch { }
        base.OnExit(e);
    }
}
