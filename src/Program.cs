using System;
using System.Windows;
using System.Windows.Threading;

namespace PurePlay
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                AppSettings settings = AppSettings.Load();
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
                {
                    Diag.Log("UNHANDLED {0}", e.Exception != null ? e.Exception.ToString() : "unknown");
                    e.Handled = true;
                    try
                    {
                        MessageBox.Show("PurePlay 遇到了一点问题：\n" + (e.Exception != null ? e.Exception.Message : "未知错误"), "PurePlay", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                    catch { }
                };
                PlayerWindow win = new PlayerWindow(settings, args);
                return app.Run(win);
            }
            catch (Exception ex)
            {
                Diag.Log("FATAL {0}", ex.ToString());
                try
                {
                    MessageBox.Show("PurePlay 启动失败：\n" + ex.Message, "PurePlay", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                catch { }
                return 1;
            }
        }
    }
}