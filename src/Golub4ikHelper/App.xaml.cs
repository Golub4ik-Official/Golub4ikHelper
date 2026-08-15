using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace Golub4ikHelper;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        DispatcherUnhandledException += App_DispatcherUnhandledException;
    }

    private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogCrash(e.Exception);
        MessageBox.Show($"Произошла ошибка в приложении:\n{e.Exception.Message}\n\nПодробности записаны в crash.log", 
                        "Ошибка Golub4ikHelper", 
                        MessageBoxButton.OK, 
                        MessageBoxImage.Error);
        e.Handled = true;
    }

    private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            LogCrash(ex);
            MessageBox.Show($"Критическая ошибка:\n{ex.Message}\n\nПодробности записаны в crash.log", 
                            "Критическая ошибка", 
                            MessageBoxButton.OK, 
                            MessageBoxImage.Error);
        }
    }

    private static void LogCrash(Exception ex)
    {
        try
        {
            string crashFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log");
            string log = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] CRASH:\n{ex}\n\n";
            File.AppendAllText(crashFile, log);

            string devCrash = @"C:\Golub4ikHelper\crash.log";
            File.AppendAllText(devCrash, log);
        }
        catch { }
    }
}
