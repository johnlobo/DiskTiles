using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace EspacioDisco.Ui
{
    sealed class ScanSummary : UserControl
    {
        readonly TextBlock path = Look.Text("", 13);
        readonly TextBlock amount = Look.Text("", 34, FontWeight.Bold);
        readonly TextBlock state = Look.Text("", 13, FontWeight.SemiBold);
        readonly TextBlock files = Look.Text("", 13);
        readonly TextBlock issues = Look.Text("", 13);
        readonly StackPanel directories = new StackPanel();
        readonly StackPanel largest = new StackPanel();
        readonly MapSurface preview = new MapSurface { Height = 142, IsHitTestVisible = false, IsPreview = true };
        readonly StackPanel page = new StackPanel { Spacing = 12 };
        readonly StackPanel message = new StackPanel { Spacing = 8, Margin = new Thickness(8, 24) };
        readonly TextBlock messageTitle = Look.Text("", 30, FontWeight.Bold);
        readonly TextBlock messageDetail = Look.Text("", 14);
        readonly Button openLargest;
        readonly Action<ItemInfo> openItem;

        public ScanSummary(Action showFolder, Action showLargest, Action showMap, Action<ItemInfo> openItem)
        {
            this.openItem = openItem;
            var heading = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16 };
            var title = new StackPanel { Spacing = 7 };
            title.Children.Add(Look.Text("Análisis de disco", 34, FontWeight.Bold));
            path.TextTrimming = TextTrimming.PrefixCharacterEllipsis;
            title.Children.Add(path);
            heading.Children.Add(title);

            var totals = new StackPanel { Spacing = 1 };
            totals.Children.Add(Look.Text("En disco", 12));
            totals.Children.Add(amount);
            totals.Children.Add(files);
            state.SetValue(TextBlock.ForegroundProperty, Look.AccentBrush);
            totals.Children.Add(state);
            Grid.SetColumn(totals, 1);
            heading.Children.Add(totals);
            page.Children.Add(heading);
            issues.TextWrapping = TextWrapping.Wrap;
            page.Children.Add(issues);

            var ranks = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 12 };
            var openFolders = Look.Link("Ver contenido  →", showFolder);
            openLargest = Look.Link("Ver archivos más grandes  →", showLargest);
            ranks.Children.Add(RankCard("Carpetas principales", directories, openFolders));
            var filesCard = RankCard("Archivos más grandes", largest, openLargest);
            Grid.SetColumn(filesCard, 1);
            ranks.Children.Add(filesCard);
            page.Children.Add(ranks);

            var mapCard = new StackPanel { Spacing = 10, Margin = new Thickness(14) };
            var mapBar = new DockPanel();
            var mapLink = Look.Link("Ver mapa  →", showMap);
            DockPanel.SetDock(mapLink, Dock.Right);
            mapBar.Children.Add(mapLink);
            var mapTitle = Look.Text("Vista previa del mapa", 18, FontWeight.SemiBold);
            mapTitle.VerticalAlignment = VerticalAlignment.Center;
            mapBar.Children.Add(mapTitle);
            mapCard.Children.Add(mapBar);
            var previewFrame = new Border { Child = preview, ClipToBounds = true };
            previewFrame.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            mapCard.Children.Add(previewFrame);
            page.Children.Add(Look.Card(mapCard));

            messageDetail.TextWrapping = TextWrapping.Wrap;
            message.Children.Add(messageTitle);
            message.Children.Add(messageDetail);
            var panel = new Panel { Margin = new Thickness(7, 10, 7, 10) };
            panel.Children.Add(page);
            panel.Children.Add(message);
            Content = new ScrollViewer
            {
                Content = panel,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };

            ShowMessage("Análisis de disco", "Elige una unidad o carpeta y pulsa «Analizar».");
        }

        static Border RankCard(string caption, StackPanel rows, Button link)
        {
            var panel = new StackPanel { Spacing = 8, Margin = new Thickness(14) };
            panel.Children.Add(Look.Text(caption, 18, FontWeight.SemiBold));
            panel.Children.Add(rows);
            panel.Children.Add(link);
            return Look.Card(panel);
        }

        public void ShowMessage(string title, string detail)
        {
            messageTitle.Text = title;
            messageDetail.Text = detail;
            message.IsVisible = true;
            page.IsVisible = false;
        }

        public void SetScan(DirNode root, FileList top, bool partial, int denied, int errors)
        {
            directories.Children.Clear();
            largest.Children.Clear();
            preview.Root = root;
            if (root == null)
            {
                ShowMessage("Análisis de disco", "Elige una unidad o carpeta y pulsa «Analizar».");
                return;
            }

            path.Text = root.Path;
            ToolTip.SetTip(path, root.Path);
            amount.Text = Fmt.Size(root.Size);
            files.Text = root.FileCount.ToString("N0") + " archivos analizados";
            state.Text = partial ? "Análisis detenido · resultados parciales" : "Análisis completado";
            var warnings = new[]
            {
                denied > 0 ? denied.ToString("N0") + (denied == 1 ? " carpeta sin acceso" : " carpetas sin acceso") : null,
                errors > 0 ? errors.ToString("N0") + (errors == 1 ? " error de lectura" : " errores de lectura") : null
            };
            issues.Text = string.Join("  ·  ", warnings.Where(warning => warning != null));
            issues.IsVisible = issues.Text.Length > 0;
            foreach (var dir in root.Children.Take(5))
                AddRow(directories, new ItemInfo { Name = dir.Name, Path = dir.Path, Size = dir.Size, IsDir = true, Dir = dir }, root.Size);
            foreach (var file in Enumerable.Range(0, top.Count).Select(top.ItemAt).OrderByDescending(item => item.Size).Take(5))
                AddRow(largest, file, root.Size);
            if (directories.Children.Count == 0) directories.Children.Add(Look.Text("Sin subcarpetas", 13));
            if (largest.Children.Count == 0) largest.Children.Add(Look.Text("Sin archivos", 13));
            openLargest.IsEnabled = top.Count > 0;
            openLargest.Content = top.Count > 0 ? "Ver los " + top.Count.ToString("N0") + " más grandes  →" : "Ver archivos más grandes  →";
            message.IsVisible = false;
            page.IsVisible = true;
        }

        void AddRow(StackPanel rows, ItemInfo item, long total)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("16,2*,*,Auto"), ColumnSpacing = 8, MinHeight = 32 };
            row.Children.Add(new ItemIcon(item.IsDir) { VerticalAlignment = VerticalAlignment.Center });
            var label = Look.Text(item.Name, 13);
            label.VerticalAlignment = VerticalAlignment.Center;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            ToolTip.SetTip(label, item.Path);
            Grid.SetColumn(label, 1);
            row.Children.Add(label);
            var bar = new PercentBar(Fmt.Pct(item.Size, total)) { VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(bar, 2);
            row.Children.Add(bar);
            var value = Look.Text(Fmt.Size(item.Size), 13, FontWeight.SemiBold);
            value.MinWidth = 67;
            value.TextAlignment = TextAlignment.Right;
            value.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(value, 3);
            row.Children.Add(value);
            var open = new Button
            {
                Content = row, Padding = new Thickness(3, 0), HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent
            };
            open.Click += (sender, args) => openItem(item);
            rows.Children.Add(new Border { Child = open, BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Look.Divider });
        }
    }
}
