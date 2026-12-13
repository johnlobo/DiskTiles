using System;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace EspacioDisco.Ui
{
    static class Capture
    {
        public static string CreateExample()
        {
            string temporary = OperatingSystem.IsMacOS() ? "/tmp" : Path.GetTempPath();
            string root = Path.Combine(temporary, "DiskTiles-ejemplo-" + Guid.NewGuid().ToString("N")[..6]);
            Add(root, "Fotos", "montana.jpg", 4800);
            Add(root, "Fotos", "atardecer.png", 2800);
            Add(root, "Fotos", "panorama.tif", 1900);
            Add(root, "Vídeos", "excursion.mp4", 8100);
            Add(root, "Vídeos", "verano.mov", 5300);
            Add(root, "Proyectos", "datos.sqlite", 4200);
            Add(root, "Proyectos", "informe.pdf", 800);
            Add(root, "Proyectos", "leeme.txt", 160);
            Add(root, "Descargas", "maquina.img", 6400);
            Add(root, "Descargas", "respaldo.zip", 3900);
            Add(root, "Música", "sesion.flac", 2000);
            Add(root, "Música", "directo.mp3", 1400);
            return root;
        }

        static void Add(string root, string folder, string name, int kilobytes)
        {
            string directory = Path.Combine(root, folder);
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory, name), new byte[kilobytes * 1024]);
        }

        public static void Attach(MainWindow window, string output, string platform, string example)
        {
            window.Width = 1200;
            window.Height = 720;
            var view = (DockPanel)window.Content;
            view.Background = window.Background;
            window.Closing += (_, _) => Directory.Delete(example, true);
            var tabs = new[] { (Name: "Mapa", File: "mapa"), (Name: "Contenido", File: "contenido") };
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            int index = 0;
            bool waitingForLayout = false;
            var deadline = DateTime.UtcNow.AddSeconds(40);
            timer.Tick += (_, _) =>
            {
                if (DateTime.UtcNow > deadline)
                    throw new TimeoutException("No se pudieron capturar todas las vistas.");
                if (window.Root == null || window.IsScanning()) return;
                if (window.Root.FileCount != 12)
                    throw new InvalidOperationException("El análisis de la carpeta de ejemplo está incompleto.");

                var tab = tabs[index];
                if (!waitingForLayout)
                {
                    window.Tabs.SelectedItem = window.Tabs.Items.OfType<TabItem>().Single(item => (string)item.Header == tab.Name);
                    if (tab.Name == "Contenido")
                        window.SelectInTree(window.Root.Children.Single(dir => dir.Name == "Proyectos"));
                    waitingForLayout = true;
                    return;
                }

                if (!window.Tree.IsEffectivelyVisible || view.Bounds.Width <= 0 || view.Bounds.Height <= 0)
                    throw new InvalidOperationException("El árbol o la vista principal no está visible.");
                Directory.CreateDirectory(output);
                var pixels = new PixelSize((int)view.Bounds.Width, (int)view.Bounds.Height);
                using var bitmap = new RenderTargetBitmap(pixels, new Vector(96, 96));
                bitmap.Render(view);
                bitmap.Save(Path.Combine(output, $"{tab.File}-{platform}.png"));
                waitingForLayout = false;
                if (++index < tabs.Length) return;
                timer.Stop();
                window.Close();
            };
            window.Opened += (_, _) => timer.Start();
        }
    }
}
