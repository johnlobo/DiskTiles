// DiskTiles - Ventana principal (Avalonia). Mismas funciones que la versión de Windows Forms.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace EspacioDisco.Ui
{
    class MainWindow : Window
    {
        public ComboBox PathBox;
        Button btnBrowse, btnScan, btnDelete, btnUp;
        TextBlock scanLabel;
        public TreeView Tree;
        public TabControl Tabs;
        TabItem tabSummary, tabContent, tabTop, tabExt, tabMap;
        Grid explorer;
        Border explorerContent;
        ScanSummary summary;
        TextBlock folderCount, topCount, typeCount;
        Button openLargestOfType;
        ItemInfo largestOfType;
        StackPanel folderTrail;
        TextBlock scanTotal, mapLocation;
        DockPanel navigationBar;
        public TreeMapView Map;
        TextBlock folderTitle;       // carpeta que se está viendo, encima de las pestañas
        TreeViewItem revealed;       // fichero mostrado en el árbol al pulsarlo en el mapa o en una lista
        bool revealing;
        public FileList ContentList, TopList, ExtList;
        public TextBlock StatusText, SelectionText, DriveText;
        DispatcherTimer timer;

        Scanner scanner;
        Thread scanThread;
        public DirNode Root;
        DirNode currentDir;
        DateTime scanStart;
        object lastSource;
        readonly string initialPath;

        public MainWindow(string startPath)
        {
            initialPath = startPath;
            Title = "DiskTiles";
            Width = 1250;
            Height = 780;
            MinWidth = 800;
            MinHeight = 500;
            FontSize = 13;
            Background = Look.Canvas;
            Foreground = Look.Ink;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            try { Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://DiskTiles/disco.ico"))); }
            catch { }

            var root = new DockPanel();
            Control top = BuildTopBar();
            Control status = BuildStatus();
            DockPanel.SetDock(top, Dock.Top);
            DockPanel.SetDock(status, Dock.Bottom);
            root.Children.Add(top);
            root.Children.Add(status);
            root.Children.Add(BuildMain());
            Content = root;
            BuildMenus();
            AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Bubble);

            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            timer.Tick += (s, e) => UpdateProgress();

            Opened += (s, e) => { if (!string.IsNullOrEmpty(initialPath)) StartScan(); };
            Closing += (s, e) => { if (scanner != null) scanner.Cancel = true; };
        }

        // ---------------------------------------------------------- Construcción de la interfaz

        Control BuildTopBar()
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), Margin = new Thickness(20, 12, 20, 10), ColumnSpacing = 10 };
            var label = Look.Text("DiskTiles", 20, FontWeight.Bold);
            label.VerticalAlignment = VerticalAlignment.Center;

            PathBox = new ComboBox { IsEditable = true, HorizontalAlignment = HorizontalAlignment.Stretch };
            PathBox.Classes.Add("drive-picker");
            var places = new List<string>(Platform.UserDrives());
            string userDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            places.Add(userDir);
            PathBox.ItemsSource = places;
            PathBox.Text = !string.IsNullOrEmpty(initialPath) ? initialPath : places[0];
            PathBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; StartScan(); } };
            PathBox.SelectionChanged += (s, e) => { var p = PathBox.SelectedItem as string; if (p != null) UpdateDriveLabel(p); };

            btnBrowse = Look.MakeButton("secondary", ButtonIcon.Folder, new TextBlock { Text = "Examinar…" });
            btnBrowse.Click += async (s, e) => await Browse();
            scanLabel = new TextBlock { Text = "Analizar" };
            btnScan = Look.MakeButton("primary", ButtonIcon.Search, scanLabel);
            btnScan.Click += (s, e) => { if (IsScanning()) scanner.Cancel = true; else StartScan(); };
            btnDelete = Look.MakeButton("danger", ButtonIcon.Trash, new TextBlock { Text = "Enviar a la papelera" });
            btnDelete.IsEnabled = false;
            btnDelete.Click += async (s, e) => await DeleteFrom(lastSource ?? ContentList);

            Control[] controls = { label, PathBox, btnBrowse, btnScan };
            for (int i = 0; i < controls.Length; i++)
            {
                Grid.SetColumn(controls[i], i);
                grid.Children.Add(controls[i]);
            }
            return grid;
        }

        Control BuildStatus()
        {
            StatusText = new TextBlock { Text = "Elige una unidad o carpeta y pulsa «Analizar».", TextTrimming = TextTrimming.CharacterEllipsis };
            SelectionText = new TextBlock { Margin = new Thickness(12, 0) };
            DriveText = new TextBlock();
            var dock = new DockPanel { Margin = new Thickness(20, 6) };
            DockPanel.SetDock(DriveText, Dock.Right);
            DockPanel.SetDock(SelectionText, Dock.Right);
            dock.Children.Add(DriveText);
            dock.Children.Add(SelectionText);
            dock.Children.Add(StatusText);
            UpdateDriveLabel(PathBox.Text);
            return dock;
        }

        static Column NameColumn(string title, double width)
        {
            return new Column
            {
                Title = title, BaseWidth = width, Kind = ColumnKind.Name, Ascending = true,
                Text = i => i.Name,
                Compare = (a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase)
            };
        }

        static Column SizeColumn()
        {
            return new Column { Title = "En disco", BaseWidth = 102, Right = true, Text = i => Fmt.Size(i.Size), Compare = (a, b) => a.Size.CompareTo(b.Size) };
        }

        static Column BarColumn(string title, double width)
        {
            return new Column { Title = title, BaseWidth = width, Kind = ColumnKind.Bar, Text = i => "", Compare = (a, b) => a.Size.CompareTo(b.Size) };
        }

        static Column TextColumn(string title, double width, Func<ItemInfo, string> text, bool ascending)
        {
            return new Column
            {
                Title = title, BaseWidth = width, Ascending = ascending, Text = text,
                Compare = (a, b) => string.Compare(text(a), text(b), StringComparison.CurrentCultureIgnoreCase)
            };
        }

        static Column DateColumn()
        {
            return new Column
            {
                Title = "Modificado", BaseWidth = 150,
                Text = i => i.Modified == DateTime.MinValue ? "" : i.Modified.ToString("g"),
                Compare = (a, b) => a.Modified.CompareTo(b.Modified)
            };
        }

        Control BuildMain()
        {
            Tree = new TreeView();
            Tree.SelectionChanged += (s, e) =>
            {
                DirNode d = SelectedDir;
                if (d == null || revealing) return;
                ClearRevealed();
                ShowContent(d);
                UpdateSelectionLabel();
            };
            Tree.GotFocus += (s, e) => { lastSource = Tree; UpdateSelectionLabel(); };
            // Pulsar la carpeta que el mapa dejó seleccionada no cambia la selección, pero debe mostrarla
            Tree.Tapped += (s, e) => { DirNode d = SelectedDir; if (d != null && d != currentDir) ShowContent(d); };

            ContentList = new FileList(NameColumn("Nombre", 250), SizeColumn(), BarColumn("% de la carpeta", 170),
                TextColumn("Tipo", 170, i => i.Type, true), DateColumn());
            TopList = new FileList(NameColumn("Nombre", 260), SizeColumn(), BarColumn("% del total", 150),
                TextColumn("Tipo", 150, i => i.Type, true), DateColumn(), TextColumn("Carpeta", 420, i => i.Folder, true));
            ExtList = new FileList(NameColumn("Extensión", 120), SizeColumn(), BarColumn("% del total", 170),
                TextColumn("Tipo", 260, i => i.Type, true),
                new Column { Title = "Archivos", BaseWidth = 110, Right = true, Text = i => i.Count.ToString("N0"), Compare = (a, b) => a.Count.CompareTo(b.Count) });
            ExtList.AllowMarking = false;

            ContentList.Activated += Open;
            TopList.Activated += i => GoTo(i);
            foreach (FileList list in new FileList[] { ContentList, TopList })
            {
                FileList l = list;
                l.GotFocus += (s, e) => { lastSource = l; UpdateSelectionLabel(); };
                l.SelectionChanged += UpdateSelectionLabel;
                l.Picked += RevealItem;
            }
            // Un tipo no es un fichero: se enseña en el árbol el mayor de ese tipo
            ExtList.GotFocus += (s, e) => { lastSource = ExtList; UpdateSelectionLabel(); };
            ExtList.Picked += RevealLargest;

            folderCount = Look.Text("", 12);
            topCount = Look.Text("", 12);
            typeCount = Look.Text("", 12);
            explorer = new Grid { ColumnDefinitions = new ColumnDefinitions("225,10,*") };
            explorer.Children.Add(Look.Card(Tree));
            var splitter = new GridSplitter { ResizeDirection = GridResizeDirection.Columns };
            Grid.SetColumn(splitter, 1);
            explorer.Children.Add(splitter);
            explorerContent = new Border();
            Grid.SetColumn(explorerContent, 2);
            explorer.Children.Add(explorerContent);

            tabTop = ExplorerTab("Archivos más grandes", ListCard(TopList, topCount));
            tabContent = ExplorerTab("Contenido", ListCard(ContentList, folderCount));
            openLargestOfType = Look.Link("Ver el mayor de este tipo  →", () =>
            {
                if (largestOfType != null) GoTo(largestOfType);
            });
            openLargestOfType.IsVisible = false;
            tabExt = ExplorerTab("Tipos", ListCard(ExtList, typeCount, openLargestOfType));
            Map = new TreeMapView();
            Map.FolderOpened += SelectInTree;
            Map.UpRequested += GoUp;
            Map.SelectionChanged += () =>
            {
                if (Tabs.SelectedItem != tabMap) return;
                lastSource = Map;
                if (Map.Selected != null) RevealInTree(Map.Selected);
                UpdateSelectionLabel();
            };
            mapLocation = Look.Text("", 12);
            mapLocation.TextTrimming = TextTrimming.PrefixCharacterEllipsis;
            var mapPage = new DockPanel();
            var mapHeader = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 0, 8) };
            mapHeader.Children.Add(Look.Text("Mapa de disco", 24, FontWeight.Bold));
            mapHeader.Children.Add(mapLocation);
            DockPanel.SetDock(mapHeader, Dock.Top);
            mapPage.Children.Add(mapHeader);
            mapPage.Children.Add(Look.Card(Map));
            tabMap = ExplorerTab("Mapa", mapPage);

            summary = new ScanSummary(
                () => { if (Root != null) SelectInTree(Root); Tabs.SelectedItem = tabContent; },
                () => Tabs.SelectedItem = tabTop,
                () => { if (Root != null) SelectInTree(Root); Tabs.SelectedItem = tabMap; },
                GoTo);
            tabSummary = new TabItem { Header = "Resumen", Content = summary };
            Tabs = new TabControl { Padding = new Thickness(4) };
            Tabs.Items.Add(tabSummary);
            Tabs.Items.Add(tabMap);
            Tabs.Items.Add(tabContent);
            Tabs.Items.Add(tabTop);
            Tabs.Items.Add(tabExt);
            Tabs.SelectedItem = tabSummary;
            Tabs.SelectionChanged += (s, e) =>
            {
                if (e.Source == Tabs) UpdateActiveSource();
            };

            btnUp = Look.MakeButton("secondary", ButtonIcon.Up, new TextBlock { Text = "Subir" });
            btnUp.IsEnabled = false;
            ToolTip.SetTip(btnUp, "Subir a la carpeta superior (Retroceso)");
            btnUp.Click += (s, e) => GoUp();
            folderTitle = Look.Text("", 13, FontWeight.SemiBold);
            folderTitle.VerticalAlignment = VerticalAlignment.Center;
            folderTitle.TextTrimming = TextTrimming.PrefixCharacterEllipsis;
            folderTrail = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, ClipToBounds = true };
            var route = new StackPanel { Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            route.Children.Add(folderTitle);
            route.Children.Add(folderTrail);
            scanTotal = Look.Text("", 13, FontWeight.SemiBold);
            scanTotal.VerticalAlignment = VerticalAlignment.Center;
            var bar = navigationBar = new DockPanel { Margin = new Thickness(4, 0, 4, 10) };
            DockPanel.SetDock(btnUp, Dock.Left);
            DockPanel.SetDock(btnDelete, Dock.Right);
            DockPanel.SetDock(scanTotal, Dock.Right);
            scanTotal.Margin = new Thickness(10, 0, 12, 0);
            bar.Children.Add(btnUp);
            bar.Children.Add(btnDelete);
            bar.Children.Add(scanTotal);
            bar.Children.Add(route);

            // El encabezado de ruta acompaña a las pestañas de exploración.
            var body = new DockPanel { Margin = new Thickness(16, 0) };
            DockPanel.SetDock(bar, Dock.Top);
            body.Children.Add(bar);
            body.Children.Add(Tabs);
            UpdateActiveSource();
            return body;
        }

        static Border ListCard(FileList list, TextBlock count, Button action = null)
        {
            var dock = new DockPanel();
            var footer = new DockPanel { Background = Look.Canvas };
            count.Margin = new Thickness(12, 7);
            if (action != null)
            {
                action.Margin = new Thickness(6, 2, 8, 2);
                DockPanel.SetDock(action, Dock.Right);
                footer.Children.Add(action);
            }
            footer.Children.Add(count);
            DockPanel.SetDock(footer, Dock.Bottom);
            dock.Children.Add(footer);
            dock.Children.Add(list);
            return Look.Card(dock);
        }

        static TabItem ExplorerTab(string header, Control view)
        {
            return new TabItem { Header = header, Content = new Panel(), Tag = view };
        }

        void UpdateActiveSource()
        {
            // Un solo árbol conserva la selección, las carpetas abiertas y el ancho al cambiar de vista.
            if (Tabs.SelectedItem is TabItem selected && selected.Tag is Control view &&
                selected.Content is Panel host && explorer.Parent != host)
            {
                if (explorer.Parent is Panel previous) previous.Children.Remove(explorer);
                explorerContent.Child = view;
                host.Children.Add(explorer);
                if (Tree.SelectedItem is TreeViewItem item)
                    Dispatcher.UIThread.Post(() => item.BringIntoView(), DispatcherPriority.Background);
            }

            bool browsing = Tabs.SelectedItem == tabContent || Tabs.SelectedItem == tabMap;
            navigationBar.IsVisible = Tabs.SelectedItem != tabSummary;
            btnUp.IsVisible = browsing;
            folderTitle.IsVisible = browsing;
            folderTrail.IsVisible = browsing;
            scanTotal.IsVisible = Root != null && Tabs.SelectedItem != tabSummary;
            if (Tabs.SelectedItem == tabContent) lastSource = ContentList;
            else if (Tabs.SelectedItem == tabTop) lastSource = TopList;
            else if (Tabs.SelectedItem == tabMap) lastSource = Map;
            else if (Tabs.SelectedItem == tabExt) lastSource = ExtList;
            else lastSource = null;
            UpdateSelectionLabel();
        }

        void UpdateFolderTrail(DirNode directory)
        {
            folderTrail.Children.Clear();
            var ancestors = new Stack<DirNode>();
            for (var parent = directory.Parent; parent != null; parent = parent.Parent) ancestors.Push(parent);
            while (ancestors.Count > 0)
            {
                var parent = ancestors.Pop();
                var link = Look.Link(parent.Parent == null ? parent.Path : parent.Name, () => SelectInTree(parent));
                link.MaxWidth = 150;
                link.Margin = new Thickness(0, 2, 0, 0);
                ToolTip.SetTip(link, parent.Path);
                folderTrail.Children.Add(link);
                var separator = Look.Text("›", 13);
                separator.VerticalAlignment = VerticalAlignment.Center;
                folderTrail.Children.Add(separator);
            }
        }

        void RefreshSummary()
        {
            summary.SetScan(Root, TopList, scanner?.Cancel == true, scanner?.DeniedCount ?? 0, scanner?.ErrorCount ?? 0);
            scanTotal.Text = Root == null ? "" : Fmt.Size(Root.Size) + " en disco";
            scanTotal.IsVisible = Root != null && Tabs.SelectedItem != tabSummary;
        }

        // ---------------------------------------------------------- Lo pulsado en el mapa o en las listas

        // Despliega el árbol hasta donde está y lo selecciona, sin cambiar la carpeta que se está viendo.
        // El árbol solo tiene carpetas: el fichero pulsado se añade mientras está seleccionado
        void Reveal(DirNode folder, ItemInfo file, bool expand)
        {
            if (folder == null) return;
            var chain = new List<DirNode>();
            for (DirNode p = folder; p != null; p = p.Parent) chain.Insert(0, p);
            revealing = true;
            try
            {
                ClearRevealed();
                foreach (DirNode p in chain)
                {
                    if (p.View == null) return;
                    if (p != folder || expand) ItemOf(p).IsExpanded = true;
                }
                TreeViewItem target = ItemOf(folder);
                if (file != null)
                {
                    var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
                    header.Children.Add(new ItemIcon(false));
                    header.Children.Add(new TextBlock { Text = file.Name + "   " + Fmt.Size(file.Size), FontWeight = FontWeight.SemiBold });
                    revealed = new TreeViewItem { Header = header, Tag = file };
                    target.Items.Insert(0, revealed);
                    target.IsExpanded = true;
                    target = revealed;
                }
                Tree.SelectedItem = target;
                Dispatcher.UIThread.Post(() => target.BringIntoView(), DispatcherPriority.Background);
            }
            finally { revealing = false; }
        }

        void RevealInTree(Tile t)
        {
            ItemInfo file = t.File == null ? null : new ItemInfo { Path = t.Path, Name = t.Name, Size = t.Size };
            // Un recuadro que agrupa ficheros pequeños no es ni fichero ni carpeta: se abre la suya
            Reveal(t.Folder ?? t.Parent, file, file != null || t.Folder == null);
        }

        void RevealItem(ItemInfo i)
        {
            if (Root == null || i.Path == null) return;
            if (i.IsDir) Reveal(i.Dir, null, false);
            else Reveal(TreeOps.Find(Root, System.IO.Path.GetDirectoryName(i.Path)), i, true);
        }

        void RevealLargest(ItemInfo type)
        {
            if (Root == null) return;
            string ext = type.Name.StartsWith(".") ? type.Name : "";
            DirNode folder = null;
            FileRec largest = null;
            var pending = new Stack<DirNode>();
            pending.Push(Root);
            while (pending.Count > 0)
            {
                DirNode d = pending.Pop();
                foreach (FileRec f in d.Files)
                    if ((largest == null || f.Size > largest.Size) &&
                        string.Equals(System.IO.Path.GetExtension(f.Name), ext, StringComparison.OrdinalIgnoreCase))
                    { largest = f; folder = d; }
                foreach (DirNode c in d.Children) pending.Push(c);
            }
            if (largest == null) return;
            ItemInfo item = FileItem(System.IO.Path.Combine(folder.Path, largest.Name), largest.Size, largest.Nominal, largest.Modified, Root.Size);
            Reveal(folder, item, true);
            largestOfType = item;
            openLargestOfType.IsVisible = true;
            ToolTip.SetTip(openLargestOfType, item.Path);
        }

        void ClearRevealed()
        {
            if (revealed == null) return;
            var parent = revealed.Parent as TreeViewItem;
            if (parent != null) parent.Items.Remove(revealed);
            revealed = null;
        }

        void BuildMenus()
        {
            foreach (FileList list in new FileList[] { ContentList, TopList })
            {
                FileList l = list;
                var menu = new ContextMenu();
                var open = MenuEntry(menu, "Abrir", () => { var s = l.Selected; if (s.Count > 0) Open(s[0]); });
                MenuEntry(menu, Platform.ShowLabel, () => ShowInFileManager(l));
                if (l != ContentList) MenuEntry(menu, "Ir a su carpeta en el árbol", () => { var s = l.Selected; if (s.Count > 0) GoTo(s[0]); });
                MenuEntry(menu, "Copiar ruta", async () => await CopyPaths(l));
                menu.Items.Add(new Separator());
                var delete = MenuEntry(menu, "Enviar a la papelera", async () => await DeleteFrom(l));
                menu.Opening += (s, e) =>
                {
                    if (l.Selected.Count == 0) e.Cancel = true;
                    delete.IsEnabled = !IsScanning();
                };
                l.ContextMenu = menu;
            }

            var treeMenu = new ContextMenu();
            MenuEntry(treeMenu, Platform.ShowLabel, () => ShowInFileManager(Tree));
            MenuEntry(treeMenu, "Copiar ruta", async () => await CopyPaths(Tree));
            treeMenu.Items.Add(new Separator());
            var deleteDir = MenuEntry(treeMenu, "Enviar carpeta a la papelera", async () => await DeleteFrom(Tree));
            treeMenu.Opening += (s, e) =>
            {
                DirNode d = SelectedDir;
                if (d == null) e.Cancel = true;
                deleteDir.IsEnabled = d != null && d.Parent != null && !IsScanning();
            };
            Tree.ContextMenu = treeMenu;

            var mapMenu = new ContextMenu();
            var mapOpen = MenuEntry(mapMenu, "Abrir", () => { var s = GetSelected(Map); if (s.Count > 0) Open(s[0]); });
            MenuEntry(mapMenu, Platform.ShowLabel, () => ShowInFileManager(Map));
            MenuEntry(mapMenu, "Ir a su carpeta en el árbol", () => { var s = GetSelected(Map); if (s.Count > 0) GoTo(s[0]); });
            MenuEntry(mapMenu, "Copiar ruta", async () => await CopyPaths(Map));
            mapMenu.Items.Add(new Separator());
            var mapDelete = MenuEntry(mapMenu, "Enviar a la papelera", async () => await DeleteFrom(Map));
            mapMenu.Opening += (s, e) =>
            {
                if (GetSelected(Map).Count == 0) e.Cancel = true;
                mapDelete.IsEnabled = !IsScanning();
            };
            Map.Surface.ContextMenu = mapMenu;
        }

        static MenuItem MenuEntry(ContextMenu menu, string text, Action action)
        {
            var item = new MenuItem { Header = text };
            item.Click += (s, e) => action();
            menu.Items.Add(item);
            return item;
        }

        // En los teclados de Mac la tecla de borrar es Retroceso: con Cmd envía a la papelera
        async void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Handled || PathBox.IsKeyboardFocusWithin) return;
            object source = Tree.IsKeyboardFocusWithin ? (object)Tree
                : ContentList.IsKeyboardFocusWithin ? (object)ContentList
                : TopList.IsKeyboardFocusWithin ? (object)TopList
                : Map.IsKeyboardFocusWithin ? Map : null;
            if (source == null) return;
            bool delete = (e.Key == Key.Delete && e.KeyModifiers == KeyModifiers.None) ||
                          (PathUtil.Mac && e.Key == Key.Back && e.KeyModifiers == KeyModifiers.Meta);
            if (delete)
            {
                e.Handled = true;
                await DeleteFrom(source);
            }
            else if (e.Key == Key.Back && e.KeyModifiers == KeyModifiers.None && (source == (object)ContentList || source == (object)Map))
            {
                e.Handled = true;
                GoUp();
            }
        }

        // ---------------------------------------------------------- Escaneo

        async Task Browse()
        {
            var options = new FolderPickerOpenOptions { Title = "Elige la carpeta que quieres analizar" };
            var folders = await StorageProvider.OpenFolderPickerAsync(options);
            string path = folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
            if (path == null) return;
            PathBox.Text = path;
            StartScan();
        }

        public bool IsScanning() { return scanThread != null && scanThread.IsAlive; }

        public async void StartScan()
        {
            if (IsScanning()) return;
            string path = PathUtil.Expand(PathBox.Text);
            if (!Directory.Exists(path))
            {
                await MessageDialog.Show(this, "DiskTiles", "La carpeta «" + path + "» no existe.");
                return;
            }
            path = PathUtil.TrimDir(path);
            PathBox.Text = path;
            UpdateDriveLabel(path);

            Root = null;
            currentDir = null;
            btnUp.IsEnabled = false;
            Tree.Items.Clear();
            ContentList.SetItems(new ItemInfo[0]);
            TopList.SetItems(new ItemInfo[0]);
            ExtList.SetItems(new ItemInfo[0]);
            largestOfType = null;
            openLargestOfType.IsVisible = false;
            Map.Show(null);
            revealed = null;
            folderTitle.Text = "";
            folderTrail.Children.Clear();
            mapLocation.Text = "";
            folderCount.Text = topCount.Text = typeCount.Text = "";
            RefreshSummary();
            summary.ShowMessage("Analizando…", "Puedes detener el análisis y explorar los resultados parciales.");
            Tabs.SelectedItem = tabSummary;

            scanner = new Scanner();
            Scanner sc = scanner;
            scanStart = DateTime.Now;
            scanLabel.Text = "Detener";
            btnDelete.IsEnabled = false;
            btnBrowse.IsEnabled = false;
            PathBox.IsEnabled = false;
            Cursor = new Cursor(StandardCursorType.AppStarting);
            timer.Start();

            scanThread = new Thread(() =>
            {
                DirNode r = null;
                string error = null;
                try { r = sc.Scan(path); }
                catch (Exception ex) { error = ex.Message; }
                Dispatcher.UIThread.Post(() => ScanDone(sc, r, error));
            });
            scanThread.IsBackground = true;
            scanThread.Start();
        }

        void UpdateProgress()
        {
            if (scanner == null) return;
            string p = scanner.CurrentPath ?? "";
            if (p.Length > 90) p = p.Substring(0, 30) + "…" + p.Substring(p.Length - 55);
            StatusText.Text = string.Format("Analizando… {0:N0} ficheros ({1}) — {2}",
                scanner.FilesScanned, Fmt.Size(scanner.BytesScanned), p);
        }

        void ScanDone(Scanner sc, DirNode r, string error)
        {
            timer.Stop();
            Cursor = Cursor.Default;
            scanLabel.Text = "Analizar";
            btnBrowse.IsEnabled = true;
            PathBox.IsEnabled = true;
            if (sc != scanner) return;
            if (r == null)
            {
                StatusText.Text = "Error durante el análisis: " + error;
                summary.ShowMessage("No se pudo completar el análisis", error);
                return;
            }
            Root = r;
            TreeViewItem rootItem = MakeTreeItem(Root);
            Tree.Items.Add(rootItem);
            rootItem.IsExpanded = true;
            Tree.SelectedItem = rootItem;
            ShowContent(Root);
            FillTopList();
            FillExtList();
            RefreshSummary();

            double secs = (DateTime.Now - scanStart).TotalSeconds;
            string msg = string.Format("{0} en {1:0} s · {2:N0} ficheros · {3}",
                sc.Cancel ? "Análisis detenido (resultados parciales)" : "Análisis completado",
                secs, Root.FileCount, Fmt.Size(Root.Size));
            if (sc.DeniedCount > 0)
                msg += string.Format(" · {0:N0} {1} sin acceso ({2})", sc.DeniedCount,
                    sc.DeniedCount == 1 ? "carpeta" : "carpetas", Platform.DeniedHint(sc.DeniedCount));
            if (sc.ErrorCount > 0)
                msg += string.Format(" · {0:N0} {1} con errores de lectura", sc.ErrorCount,
                    sc.ErrorCount == 1 ? "carpeta" : "carpetas");
            StatusText.Text = msg;
            UpdateDriveLabel(Root.Path);
        }

        // ---------------------------------------------------------- Árbol

        DirNode SelectedDir
        {
            get { return (Tree.SelectedItem as TreeViewItem)?.Tag as DirNode; }
        }

        static TreeViewItem ItemOf(DirNode d) { return (TreeViewItem)d.View; }

        TreeViewItem MakeTreeItem(DirNode d)
        {
            var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
            header.Children.Add(new ItemIcon(true));
            header.Children.Add(new TextBlock { Text = NodeText(d) });
            var item = new TreeViewItem { Header = header, Tag = d };
            d.View = item;
            // Las subcarpetas se crean al desplegar
            if (d.Children.Count > 0) item.Items.Add(new TreeViewItem { Header = "…" });
            item.PropertyChanged += (s, e) =>
            {
                if (e.Property == TreeViewItem.IsExpandedProperty && item.IsExpanded) Materialize(item);
            };
            return item;
        }

        void Materialize(TreeViewItem item)
        {
            if (item.Items.Count != 1 || ((TreeViewItem)item.Items[0]).Tag != null) return;
            DirNode d = (DirNode)item.Tag;
            item.Items.Clear();
            foreach (DirNode c in d.Children) item.Items.Add(MakeTreeItem(c));
        }

        static string NodeText(DirNode d)
        {
            string s = (d.Parent == null ? d.Path : d.Name) + "   " + Fmt.Size(d.Size);
            if (d.Parent != null) s += "  (" + Fmt.Pct(d.Size, d.Parent.Size).ToString("0.0") + " %)";
            if (d.Denied) s += "  [sin acceso]";
            else if (d.Error != null) s += "  [error de lectura]";
            return s;
        }

        static void RefreshTreeTexts(ItemCollection items)
        {
            foreach (object o in items)
            {
                var item = (TreeViewItem)o;
                var d = item.Tag as DirNode;
                if (d == null) continue;
                ((TextBlock)((StackPanel)item.Header).Children[1]).Text = NodeText(d);
                if (d.Children.Count == 0) item.Items.Clear();
                RefreshTreeTexts(item.Items);
            }
        }

        public void SelectInTree(DirNode d)
        {
            var chain = new List<DirNode>();
            for (DirNode p = d; p != null; p = p.Parent) chain.Insert(0, p);
            foreach (DirNode p in chain)
            {
                if (p.View == null) return;
                if (p != d) ItemOf(p).IsExpanded = true;
            }
            if (Tree.SelectedItem == (object)ItemOf(d)) ShowContent(d);
            else Tree.SelectedItem = ItemOf(d);
            ItemOf(d).BringIntoView();
        }

        void GoUp()
        {
            if (currentDir == null || currentDir.Parent == null) return;
            SelectInTree(currentDir.Parent);
            if (Tabs.SelectedItem == (object)tabMap) { Map.Surface.Focus(); return; }
            Tabs.SelectedItem = tabContent;
            ContentList.FocusList();
        }

        // ---------------------------------------------------------- Listas

        static ItemInfo FileItem(string path, long size, long nominal, DateTime modified, long pctBase)
        {
            return new ItemInfo
            {
                Path = path,
                Name = Fmt.FileName(System.IO.Path.GetFileName(path), size, nominal),
                Size = size,
                Pct = Fmt.Pct(size, pctBase),
                Modified = modified,
                Folder = System.IO.Path.GetDirectoryName(path) ?? "",
                Type = Fmt.TypeName(System.IO.Path.GetExtension(path).ToLowerInvariant())
            };
        }

        void ShowContent(DirNode d)
        {
            currentDir = d;
            var items = new List<ItemInfo>();
            foreach (DirNode c in d.Children)
                items.Add(new ItemInfo
                {
                    Path = c.Path,
                    Name = c.Denied ? c.Name + "  [sin acceso]" : c.Error != null ? c.Name + "  [error de lectura]" : c.Name,
                    Size = c.Size,
                    Pct = Fmt.Pct(c.Size, d.Size),
                    IsDir = true,
                    Dir = c,
                    Type = "Carpeta",
                    Modified = c.Modified
                });
            foreach (FileRec f in d.Files)
                items.Add(FileItem(System.IO.Path.Combine(d.Path, f.Name), f.Size, f.Nominal, f.Modified, d.Size));
            ContentList.SetItems(items);
            Map.Show(d);
            folderCount.Text = string.Format("{0:N0} elementos en esta carpeta", ContentList.Count);
            folderTitle.Text = d.Path;
            mapLocation.Text = Fmt.Size(d.Size) + "  ·  " + d.FileCount.ToString("N0") + " archivos en la carpeta";
            UpdateFolderTrail(d);
            ToolTip.SetTip(folderTitle, d.Path);
            btnUp.IsEnabled = d.Parent != null;
        }

        void FillTopList()
        {
            TopList.SetItems(scanner.TopFiles.Select(f => FileItem(f.Path, f.Size, f.Nominal, f.Modified, Root.Size)).ToList());
            topCount.Text = string.Format("{0:N0} archivos de mayor tamaño en el análisis", TopList.Count);
        }

        void FillExtList()
        {
            largestOfType = null;
            openLargestOfType.IsVisible = false;
            ExtList.SetItems(scanner.Exts.Values.Where(x => x.Count > 0).OrderByDescending(x => x.Size).Take(300)
                .Select(s => new ItemInfo
                {
                    Name = s.Ext.Length > 0 ? s.Ext : "(sin extensión)",
                    Size = s.Size,
                    Pct = Fmt.Pct(s.Size, Root.Size),
                    Count = s.Count,
                    Type = Fmt.TypeName(s.Ext)
                }).ToList());
            typeCount.Text = string.Format("{0:N0} extensiones mostradas", ExtList.Count);
        }

        List<ItemInfo> GetSelected(object source)
        {
            var list = source as FileList;
            if (list != null) return list.Selected.Where(i => i.Path != null).ToList();
            if (source == (object)Map)
            {
                Tile t = Map.Selected;
                if (t == null || t.Path == null) return new List<ItemInfo>();
                return new List<ItemInfo> { new ItemInfo { Path = t.Path, Name = t.Name, Size = t.Size, IsDir = t.Folder != null, Dir = t.Folder } };
            }
            if (source == (object)Tree && revealed != null && Tree.SelectedItem == (object)revealed)
                return new List<ItemInfo> { (ItemInfo)revealed.Tag };
            DirNode d = source == (object)Tree ? SelectedDir : null;
            if (d == null) return new List<ItemInfo>();
            return new List<ItemInfo> { new ItemInfo { Path = d.Path, Name = d.Name, Size = d.Size, IsDir = true, Dir = d } };
        }

        void UpdateSelectionLabel()
        {
            var list = lastSource as FileList;
            var sel = list == null ? null : GetSelected(list);
            btnDelete.IsVisible = lastSource == Tree || lastSource == ContentList || lastSource == TopList || lastSource == Map;
            btnDelete.IsEnabled = Root != null && !IsScanning() && (sel ?? GetSelected(lastSource)).Any(i => i.Dir != Root);
            SelectionText.Text = sel == null || sel.Count < 2 ? ""
                : string.Format("{0:N0} seleccionados ({1})", sel.Count, Fmt.Size(sel.Sum(SizeOf)));
        }

        static long SizeOf(ItemInfo i) { return i.IsDir && i.Dir != null ? i.Dir.Size : i.Size; }

        // ---------------------------------------------------------- Acciones

        async void Open(ItemInfo i)
        {
            if (i.IsDir && i.Dir != null) { SelectInTree(i.Dir); ContentList.FocusList(); return; }
            if (i.Path == null) return;
            try { Platform.Open(i.Path); }
            catch (Exception ex) { await MessageDialog.Show(this, "No se pudo abrir", ex.Message); }
        }

        void ShowInFileManager(object source)
        {
            var sel = GetSelected(source);
            if (sel.Count == 0) return;
            try { Platform.ShowInFileManager(sel[0].Path); } catch { }
        }

        async Task CopyPaths(object source)
        {
            var sel = GetSelected(source);
            if (sel.Count == 0 || Clipboard == null) return;
            try { await Clipboard.SetTextAsync(string.Join(Environment.NewLine, sel.Select(x => x.Path))); } catch { }
        }

        void GoTo(ItemInfo target)
        {
            DirNode d = target.IsDir ? target.Dir : TreeOps.Find(Root, System.IO.Path.GetDirectoryName(target.Path));
            if (d == null) return;
            SelectInTree(d);
            Tabs.SelectedItem = tabContent;
            ContentList.SelectOnly(i => PathUtil.SamePath(i.Path, target.Path));
            ContentList.FocusList();
            if (!target.IsDir) RevealItem(target);
        }

        // ---------------------------------------------------------- Borrado (a la papelera)

        bool deleting;

        async Task DeleteFrom(object source)
        {
            if (Root == null || IsScanning() || deleting) return;
            deleting = true;
            try { await Delete(source); }
            finally { deleting = false; }
        }

        async Task Delete(object source)
        {
            List<ItemInfo> sel = GetSelected(source);
            sel.RemoveAll(x => x.Dir == Root);
            if (sel.Count == 0)
            {
                await MessageDialog.Show(this, "Enviar a la papelera", "Selecciona primero los ficheros o carpetas que quieres borrar " +
                    "(en la lista de contenido, en «Ficheros más grandes» o en el árbol).");
                return;
            }
            // Si se elige una carpeta y también algo de dentro, basta con la carpeta
            sel = sel.Where(a => !sel.Any(b => b != a && b.IsDir && PathUtil.IsUnder(a.Path, b.Path))).ToList();

            string list = string.Join("\n", sel.Take(12).Select(x => "  • " + x.Path + "  (" + Fmt.Size(SizeOf(x)) + ")"));
            if (sel.Count > 12) list += "\n  … y " + (sel.Count - 12) + " más";
            string msg = string.Format("¿Enviar a la papelera {0} elemento{1} ({2})?\n\n{3}\n\nPodrás recuperarlos desde {4}.",
                sel.Count, sel.Count == 1 ? "" : "s", Fmt.Size(sel.Sum(SizeOf)), list, Platform.TrashFullName);
            if (Platform.MayLackTrash(sel[0].Path))
                msg += "\n\nAtención: esta unidad puede no tener papelera; Windows te avisará si el borrado va a ser definitivo.";
            if (!await MessageDialog.Ask(this, "Enviar a la papelera", msg)) return;
            if (sel.Any(x => ProtectedPaths.IsProtected(x.Path)) &&
                !await MessageDialog.Ask(this, "Elementos del sistema", Platform.SystemWarning)) return;

            string trashError = null;
            List<string> paths = sel.Select(x => x.Path).ToList();
            IntPtr handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            Cursor = new Cursor(StandardCursorType.Wait);
            try
            {
                // En Windows la llamada debe hacerse desde el hilo de la interfaz; fuera de él, las órdenes
                // pueden tardar (p. ej. si macOS pide permiso) y no deben bloquear la ventana
                if (PathUtil.Unix) trashError = await Task.Run(() => Platform.MoveToTrash(paths, handle));
                else trashError = Platform.MoveToTrash(paths, handle);
            }
            finally { Cursor = Cursor.Default; }

            ApplyDeletion(sel, trashError);
        }

        // Comprueba qué se ha borrado realmente y actualiza árbol y listas sin repetir el análisis
        public void ApplyDeletion(List<ItemInfo> sel, string trashError)
        {
            ClearRevealed();
            int done = 0;
            long freed = 0, failed = 0;
            foreach (ItemInfo i in sel)
            {
                if (File.Exists(i.Path) || Directory.Exists(i.Path)) { failed++; continue; }
                freed += SizeOf(i);
                ApplyRemoval(i);
                done++;
            }

            if (currentDir == null || (currentDir != Root && TreeOps.Find(Root, currentDir.Path) != currentDir))
                currentDir = Root;
            if (done > 0) scanner.RebuildTop(Root);
            RefreshTreeTexts(Tree.Items);
            SelectInTree(currentDir);
            FillTopList();
            FillExtList();
            RefreshSummary();

            string res = string.Format("Se han enviado a la papelera {0} elemento{1} ({2}). Vacía la papelera para liberar el espacio.",
                done, done == 1 ? "" : "s", Fmt.Size(freed));
            if (failed > 0) res += string.Format(" {0} no se pudieron borrar (en uso, sin permiso o cancelado).", failed);
            if (failed > 0 && trashError != null) res += " " + trashError;
            StatusText.Text = res;
            UpdateDriveLabel(Root.Path);
        }

        void ApplyRemoval(ItemInfo i)
        {
            if (i.IsDir)
            {
                DirNode d = i.Dir ?? TreeOps.Find(Root, i.Path);
                if (d == null || d.Parent == null) return;
                TreeViewItem item = ItemOf(d);
                TreeViewItem parent = ItemOf(d.Parent);
                if (item != null && Tree.SelectedItem == (object)item) Tree.SelectedItem = parent;
                TreeOps.RemoveDir(d, scanner);
                if (item != null && parent != null) parent.Items.Remove(item);
            }
            else
            {
                DirNode owner = TreeOps.Find(Root, System.IO.Path.GetDirectoryName(i.Path));
                TreeOps.RemoveFile(owner, i.Path, i.Size, scanner);
            }
        }

        // ---------------------------------------------------------- Utilidades

        void UpdateDriveLabel(string path)
        {
            try
            {
                DriveInfo di = Platform.DriveFor(path);
                DriveText.Text = string.Format("{0} {1}  {2} libres de {3}", Platform.DriveWord, di.Name,
                    Fmt.Size(di.AvailableFreeSpace), Fmt.Size(di.TotalSize));
            }
            catch { DriveText.Text = ""; }
        }
    }
}
