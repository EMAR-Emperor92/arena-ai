// ---------------------------------------------------------------------------
// NetGuard - App.cs
// WPF Application subclass with a friendly global exception handler.
// ---------------------------------------------------------------------------

using System;
using System.Windows;
using NetGuard.Core;

namespace NetGuard
{
    public class App : Application
    {
        public App()
        {
            DispatcherUnhandledException += OnDispatcherError;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
        }

        private void OnDispatcherError(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            Log.Error("UI thread error", e.Exception);
            e.Handled = true;

            string msg = Loc.Current == Lang.Fa
                ? "یک خطای غیرمنتظره رخ داد اما برنامه ادامه می‌دهد.\nجزئیات در فایل گزارش ذخیره شد."
                : "An unexpected error occurred, but the app keeps running.\nDetails were saved to the log file.";

            MessageBox.Show(msg, Loc.T("AppName"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
