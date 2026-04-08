using LibVLCSharp.Shared;
using System;
using System.IO;
using System.Windows;

namespace VideoScheduler
{
    // ЯВНО указываем, что Application берется из WPF
    public partial class App : System.Windows.Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            // 1. Глобальный перехватчик всех невидимых ошибок
            AppDomain.CurrentDomain.UnhandledException += (s, ev) =>
            {
                Exception ex = (Exception)ev.ExceptionObject;

                // ЯВНО указываем, что MessageBox берется из WPF
                System.Windows.MessageBox.Show($"КРИТИЧЕСКАЯ ОШИБКА ДО ЗАПУСКА ИНТЕРФЕЙСА:\n\n{ex.Message}\n\n{ex.StackTrace}",
                                "VideoScheduler - Fatal Error",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            };

            // 2. Инициализация VLC до запуска интерфейса
            try
            {
                Core.Initialize();
            }
            catch (Exception ex)
            {
                // ЯВНО указываем, что MessageBox берется из WPF
                System.Windows.MessageBox.Show($"ОШИБКА ИНИЦИАЛИЗАЦИИ VLC (LibVLCSharp):\nУбедитесь, что установлен пакет VideoLAN.LibVLC.Windows и разрядность совпадает (x64).\n\nДетали: {ex.Message}",
                                "Ошибка запуска ядра плеера",
                                MessageBoxButton.OK, MessageBoxImage.Error);
                // Завершаем работу, так как без VLC программа не имеет смысла
                Environment.Exit(1);
            }

            base.OnStartup(e);
        }
    }
}