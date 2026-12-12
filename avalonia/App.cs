// DiskTiles - Arranque de la interfaz Avalonia

using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace EspacioDisco.Ui
{
    class App : Application
    {
        public override void Initialize()
        {
            Name = "DiskTiles";
            RequestedThemeVariant = ThemeVariant.Light;
            Styles.Add(new FluentTheme());
            Styles.AddRange(FileList.ItemStyles());
            Look.Apply(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            var desktop = ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
            if (desktop != null)
            {
                string[] args = desktop.Args;
                desktop.MainWindow = new MainWindow(args != null && args.Length > 0 ? args[0] : null);
            }
            base.OnFrameworkInitializationCompleted();
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
        }
    }
}
