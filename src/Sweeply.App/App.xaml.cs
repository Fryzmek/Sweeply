using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace Sweeply.App
{
    public partial class App : System.Windows.Application
    {
        private const string MutexName = @"Global\Sweeply_SingleInstance_Mutex";
        private const string ActivateEventName = @"Global\Sweeply_ActivateWindow_Event";
        private static Mutex? _singleInstanceMutex;
        private EventWaitHandle? _activateEvent;
        private CancellationTokenSource? _listenerCts;

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern IntPtr FindWindow(string? lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        private const int SW_RESTORE = 9;

        protected override void OnStartup(StartupEventArgs e)
        {
            Sweeply.App.Helpers.AppInfo.MigrateLegacyData();

            DispatcherUnhandledException += App_DispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;

            bool createdNew = false;
            _singleInstanceMutex = new Mutex(true, MutexName, out createdNew);

            if (!createdNew)
            {
                try
                {
                    var existingEvent = EventWaitHandle.OpenExisting(ActivateEventName);
                    existingEvent.Set();
                }
                catch { }

                TryBringExistingWindowToFront();
                Shutdown(0);
                return;
            }

            _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
            _listenerCts = new CancellationTokenSource();
            StartActivateListener(_listenerCts.Token);

            base.OnStartup(e);
        }

        private void StartActivateListener(CancellationToken token)
        {
            System.Threading.Tasks.Task.Run(() =>
            {
                while (!token.IsCancellationRequested && _activateEvent != null)
                {
                    int idx = WaitHandle.WaitAny(new WaitHandle[] { _activateEvent, token.WaitHandle });
                    if (idx == 0)
                    {
                        Dispatcher.Invoke(() =>
                        {
                            if (MainWindow != null)
                            {
                                MainWindow.Show();
                                if (MainWindow.WindowState == WindowState.Minimized)
                                    MainWindow.WindowState = WindowState.Normal;
                                MainWindow.Activate();
                                MainWindow.Topmost = true;
                                MainWindow.Topmost = false;
                            }
                            else
                            {
                                TryBringExistingWindowToFront();
                            }
                        });
                    }
                    else
                    {
                        break;
                    }
                }
            }, token);
        }

        private static void TryBringExistingWindowToFront()
        {
            IntPtr hWnd = FindWindow(null, "Sweeply");
            if (hWnd != IntPtr.Zero)
            {
                ShowWindow(hWnd, SW_RESTORE);
                SetForegroundWindow(hWnd);
            }
        }

        private volatile bool _isExiting;

        protected override void OnExit(ExitEventArgs e)
        {
            _isExiting = true;
            _listenerCts?.Cancel();
            _activateEvent?.Dispose();
            try { _singleInstanceMutex?.ReleaseMutex(); } catch { }
            _singleInstanceMutex?.Dispose();
            base.OnExit(e);

            // Szybkie, czyste zakonczenie procesu. Pomija wyladowywanie domeny, podczas ktorego
            // natywne moduly C++/CLI (np. wstrzykniete przez nakladki/overlaye) potrafia zglaszac
            // DllNotFoundException juz po zamknieciu programu.
            try
            {
                System.Diagnostics.Process.GetCurrentProcess().Kill();
            }
            catch { }
        }

        private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            Sweeply.App.Helpers.SweeplyMsg.Show(
                e.Exception.ToString(),
                "Sweeply - błąd UI",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            e.Handled = true;
            Shutdown(-1);
        }

        private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            if (e.ExceptionObject is Exception ex)
            {
                // Bledy zglaszane juz podczas zamykania procesu (wyladowywanie modulow natywnych) nie wymagaja okna.
                if (_isExiting || (ex is DllNotFoundException && ex.StackTrace?.Contains("ModuleUninitializer", StringComparison.Ordinal) == true))
                    return;

                Sweeply.App.Helpers.SweeplyMsg.Show(
                    ex.ToString(),
                    "Sweeply - błąd krytyczny",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
    }
}
