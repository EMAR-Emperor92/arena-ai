// ---------------------------------------------------------------------------
// NetGuard - Program.cs
// Entry point: single-instance guard, global crash handlers, boot.
// ---------------------------------------------------------------------------

using System;
using System.Threading;
using System.Windows;
using NetGuard.Core;
using NetGuard.Ui;

namespace NetGuard
{
    public static class Program
    {
        private static Mutex _singleMutex;

        [STAThread]
        public static void Main()
        {
            bool createdNew;
            _singleMutex = new Mutex(true, @"Local\NetGuard_SingleInstance", out createdNew);
            if (!createdNew)
            {
                System.Windows.MessageBox.Show(
                    Loc.T("AlreadyRunning"), Loc.T("AppName"),
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // hard crash safety nets (Stage 15)
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                Exception ex = e.ExceptionObject as Exception;
                Log.Error("AppDomain crash", ex);
            };
            System.Windows.Threading.Dispatcher.CurrentDispatcher.UnhandledExceptionFilter +=
                delegate(object s, System.Windows.Threading.DispatcherUnhandledExceptionFilterEventArgs e)
                {
                    e.RequestCatch = true;   // let the friendly handler below run
                };

            try
            {
                App app = new App();
                OsInfo os = OsInfo.Detect();
                Settings settings = Settings.Load();
                Loc.Current = settings.LanguageExplicit ? settings.Language : Loc.DetectDefault();

                MainWindow win = new MainWindow(os, settings);
                app.Run(win);
            }
            catch (Exception ex)
            {
                Log.Error("Fatal startup error", ex);
                try
                {
                    System.Windows.MessageBox.Show(
                        Loc.T("UnexpectedError"), Loc.T("ErrorTitle"),
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
                catch (Exception) { }
            }
            finally
            {
                try { _singleMutex.ReleaseMutex(); } catch (Exception) { }
            }
        }
    }
}
