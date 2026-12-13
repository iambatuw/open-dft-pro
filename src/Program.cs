using System;
using System.IO;
using System.Windows;

namespace OpenDFT
{
    public static class Program
    {
        [STAThread]
        public static void Main()
        {
            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            app.DispatcherUnhandledException += (s, e) =>
            {
                try
                {
                    File.WriteAllText(Path.Combine(Path.GetTempPath(), "opendft_crash.txt"), e.Exception.ToString());
                }
                catch { }
                MessageBox.Show(e.Exception.ToString(), "OpenDFT Error", MessageBoxButton.OK, MessageBoxImage.Error);
                e.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                try
                {
                    File.WriteAllText(Path.Combine(Path.GetTempPath(), "opendft_crash.txt"), Convert.ToString(e.ExceptionObject));
                }
                catch { }
            };

            var window = new MainWindow();
            app.Run(window);
        }
    }
}
