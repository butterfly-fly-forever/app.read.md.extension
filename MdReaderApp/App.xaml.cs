using System;
using System.IO;
using System.Windows;

namespace MdReaderApp;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        AppDomain.CurrentDomain.UnhandledException += (s, args) =>
        {
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log"), args.ExceptionObject.ToString());
        };

        this.DispatcherUnhandledException += (s, args) =>
        {
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log"), args.Exception.ToString());
            args.Handled = false;
        };

        base.OnStartup(e);

        try
        {
            string? initialFile = null;
            if (e.Args.Length > 0 && !string.IsNullOrWhiteSpace(e.Args[0]))
            {
                string candidate = e.Args[0];
                if (File.Exists(candidate) || Directory.Exists(candidate))
                {
                    initialFile = candidate;
                }
            }

            var mainWindow = new MainWindow(initialFile);
            this.MainWindow = mainWindow;
            mainWindow.Show();
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "startup_error.log"), ex.ToString());
            MessageBox.Show(ex.ToString(), "Lỗi khởi động");
        }
    }
}
