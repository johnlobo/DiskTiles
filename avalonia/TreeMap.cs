// DiskTiles - Mapa de rectángulos (treemap): cada fichero ocupa un área proporcional a su tamaño.
// Disposición «squarified» (Bruls, Huizing y van Wijk): rectángulos lo más cuadrados posible.

using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace EspacioDisco.Ui
{
    class Tile
    {
        public Rect Rect;
        public DirNode Folder;      // carpeta que representa (null en ficheros y agrupados)
        public FileRec File;        // fichero que representa
        public DirNode Parent;      // carpeta que lo contiene
        public long Size;
        public int Grouped;         // nº de elementos demasiado pequeños para dibujarlos por separado

        public string Name
        {
            get { return Folder != null ? Folder.Name : File != null ? File.Name : Grouped + " elementos pequeños"; }
        }

        public string Path
        {
            get { return Folder != null ? Folder.Path : File != null ? System.IO.Path.Combine(Parent.Path, File.Name) : null; }
        }
    }

    static class TreeMapLayout
    {
        const double MinSide = 3;       // por debajo de esto no se dibuja nada
        public static List<Tile> Build(DirNode root, Rect area)
        {
            var tiles = new List<Tile>();
            if (root != null && root.Size > 0) Fill(root, area, tiles);
            return tiles;
        }

        static void Fill(DirNode dir, Rect area, List<Tile> tiles)
        {
            var items = new List<Tile>(dir.Children.Count + dir.Files.Count);
            foreach (DirNode c in dir.Children)
                if (c.Size > 0) items.Add(new Tile { Folder = c, Parent = dir, Size = c.Size });
            foreach (FileRec f in dir.Files)
                if (f.Size > 0) items.Add(new Tile { File = f, Parent = dir, Size = f.Size });
            if (items.Count == 0) return;
            items.Sort((a, b) => b.Size.CompareTo(a.Size));

            double total = 0;
            foreach (Tile t in items) total += t.Size;
            double scale = area.Width * area.Height / total;

            // Lo que no llegaría a verse se junta en un solo rectángulo
            double minArea = MinSide * MinSide * 2;
            int visible = items.Count;
            while (visible > 0 && items[visible - 1].Size * scale < minArea) visible--;
            if (visible < items.Count)
            {
                var rest = new Tile { Parent = dir, Grouped = items.Count - visible };
                for (int i = visible; i < items.Count; i++) rest.Size += items[i].Size;
                items.RemoveRange(visible, items.Count - visible);
                int at = items.FindIndex(t => t.Size < rest.Size);
                items.Insert(at < 0 ? items.Count : at, rest);
            }

            Squarify(items, area, scale);

            foreach (Tile t in items)
            {
                if (t.Rect.Width < 1 || t.Rect.Height < 1) continue;
                // Una carpeta no se dibuja: su hueco se reparte entre su contenido
                if (t.Folder != null && t.Rect.Width >= MinSide && t.Rect.Height >= MinSide)
                {
                    int before = tiles.Count;
                    Fill(t.Folder, t.Rect, tiles);
                    if (tiles.Count > before) continue;
                }
                tiles.Add(t);
            }
        }

        // Reparte los elementos (de mayor a menor) en filas pegadas al lado corto del hueco que queda
        static void Squarify(List<Tile> items, Rect area, double scale)
        {
            int start = 0;
            while (start < items.Count)
            {
                double side = Math.Min(area.Width, area.Height);
                if (side <= 0) return;
                int end = start;
                double sum = 0, worst = double.MaxValue;
                double biggest = items[start].Size * scale;
                while (end < items.Count)
                {
                    double a = items[end].Size * scale, s = sum + a;
                    double ratio = Math.Max(side * side * biggest / (s * s), s * s / (side * side * a));
                    if (ratio > worst) break;
                    worst = ratio;
                    sum = s;
                    end++;
                }

                double thickness = sum / side, offset = 0;
                bool column = area.Width >= area.Height;     // la fila se apoya en el lado corto
                for (int i = start; i < end; i++)
                {
                    double length = items[i].Size * scale / thickness;
                    items[i].Rect = column
                        ? new Rect(area.X, area.Y + offset, thickness, length)
                        : new Rect(area.X + offset, area.Y, length, thickness);
                    offset += length;
                }
                area = column
                    ? new Rect(area.X + thickness, area.Y, Math.Max(0, area.Width - thickness), area.Height)
                    : new Rect(area.X, area.Y + thickness, area.Width, Math.Max(0, area.Height - thickness));
                start = end;
            }
        }
    }

    // Color según la clase de fichero
    static class FileKinds
    {
        public static readonly string[] Names = { "Vídeo", "Audio", "Imagen", "Comprimidos y discos", "Documentos", "Código y datos", "Programas y bibliotecas", "Otros" };

        public static readonly IBrush[] Brushes =
        {
            Brush(50, 93, 112), Brush(90, 104, 151), Brush(103, 176, 170), Brush(0, 92, 93),
            Brush(134, 184, 159), Brush(0, 112, 106), Brush(46, 109, 136), Brush(122, 176, 181)
        };

        // Color del texto sobre cada uno, para que se lea
        public static IBrush TextOn(int kind)
        {
            return kind == 2 || kind == 4 || kind == 7 ? Look.Ink : Avalonia.Media.Brushes.White;
        }

        static readonly string[] Lists =
        {
            "mp4 mkv mov avi wmv webm m4v mpg mpeg",
            "mp3 wav flac aac m4a ogg wma aiff",
            "jpg jpeg png gif bmp tif tiff heic webp psd raw cr2 nef svg ico",
            "zip rar 7z gz tgz bz2 xz tar iso img dmg vhd vhdx vmdk qcow2 pkg msi cab",
            "pdf doc docx xls xlsx ppt pptx odt ods odp txt md rtf pages numbers key epub",
            "cs c h cpp hpp js ts py java go rs swift kt rb php html css json xml yml yaml sql sh ps1 csv db sqlite",
            "exe dll so dylib lib a jar app bin sys node wasm pdb"
        };

        static readonly Dictionary<string, int> ByExtension = Index();

        static IBrush Brush(byte r, byte g, byte b) { return new SolidColorBrush(Color.FromRgb(r, g, b)); }

        static Dictionary<string, int> Index()
        {
            var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Lists.Length; i++)
                foreach (string ext in Lists[i].Split(' ')) d["." + ext] = i;
            return d;
        }

        public static int Of(string name)
        {
            int kind;
            return ByExtension.TryGetValue(System.IO.Path.GetExtension(name), out kind) ? kind : Names.Length - 1;
        }
    }

    class MapSurface : Control
    {
        static readonly IPen Edge = new Pen(new SolidColorBrush(Color.FromArgb(210, 255, 255, 255)), 1);

        // Ficheros demasiado pequeños para dibujarlos uno a uno, y carpetas sin subdividir
        static readonly IBrush Grouped = new SolidColorBrush(Color.FromRgb(199, 230, 225));

        public bool IsPreview { get; set; }

        DirNode root;
        List<Tile> tiles;
        Size builtFor;

        public DirNode Root
        {
            get { return root; }
            set { root = value; tiles = null; InvalidateVisual(); }
        }

        public List<Tile> Tiles
        {
            get
            {
                if (tiles == null || builtFor != Bounds.Size)
                {
                    builtFor = Bounds.Size;
                    tiles = TreeMapLayout.Build(root, new Rect(Bounds.Size));
                }
                return tiles;
            }
        }

        public override void Render(DrawingContext context)
        {
            // El fondo hace que también los huecos reciban el ratón
            context.FillRectangle(Brushes.White, new Rect(Bounds.Size));
            foreach (Tile t in Tiles)
            {
                int kind = t.File != null ? FileKinds.Of(t.File.Name) : -1;
                IBrush fill = kind >= 0 ? FileKinds.Brushes[kind] : Grouped;
                IBrush ink = kind >= 0 ? FileKinds.TextOn(kind) : Brushes.Black;
                context.DrawRectangle(fill, t.Rect.Width > 4 && t.Rect.Height > 4 ? Edge : null, t.Rect);
                if (t.Rect.Width < 65 || t.Rect.Height < 24) continue;
                if (IsPreview && (t.Rect.Width < 105 || t.Rect.Height < 52)) continue;
                double fontSize = t.Rect.Width > 170 && t.Rect.Height > 78 ? 16 : 12;
                double inset = fontSize > 12 ? 9 : 5;
                var line = new Rect(t.Rect.X + inset, t.Rect.Y + inset, t.Rect.Width - inset * 2, fontSize + 4);
                Text(context, t.Name, line, ink, fontSize, FontWeight.SemiBold);
                if (t.Rect.Height > line.Height * 2 + inset)
                    Text(context, Fmt.Size(t.Size), line.Translate(new Vector(0, line.Height)), ink, fontSize, FontWeight.Normal);
            }
        }

        static void Text(DrawingContext context, string text, Rect box, IBrush brush, double size, FontWeight weight)
        {
            var typeface = new Typeface(Typeface.Default.FontFamily, weight: weight);
            var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, size, brush)
            {
                MaxTextWidth = Math.Max(1, box.Width),
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis
            };
            context.DrawText(ft, box.TopLeft);
        }
    }

    // Recuadros de la fila bajo el ratón y de la seleccionada, aparte para no redibujar todo el mapa
    class MapHighlight : Control
    {
        public Tile Hover, Selected;

        static readonly IPen HoverPen = new Pen(Brushes.Black, 2);
        static readonly IPen SelectedOuter = new Pen(Brushes.Black, 4);
        static readonly IPen SelectedInner = new Pen(Brushes.White, 2);

        public override void Render(DrawingContext context)
        {
            if (Hover != null) context.DrawRectangle(null, HoverPen, Hover.Rect);
            if (Selected == null) return;
            context.DrawRectangle(null, SelectedOuter, Selected.Rect);
            context.DrawRectangle(null, SelectedInner, Selected.Rect);
        }
    }

    class TreeMapView : UserControl
    {
        public readonly MapSurface Surface = new MapSurface { Focusable = true };
        readonly MapHighlight highlight = new MapHighlight { IsHitTestVisible = false };
        readonly TextBlock info = new TextBlock { Margin = new Thickness(12, 8), TextTrimming = TextTrimming.PrefixCharacterEllipsis };
        const string Help = "Clic para seleccionar, doble clic para entrar en una carpeta, Retroceso para subir.";

        public event Action<DirNode> FolderOpened;
        public event Action UpRequested;
        public event Action SelectionChanged;

        public TreeMapView()
        {
            var legend = new WrapPanel { Margin = new Thickness(12, 9) };
            for (int i = 0; i < FileKinds.Names.Length; i++)
            {
                var entry = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 0, 12, 0) };
                entry.Children.Add(new Border { Width = 10, Height = 10, Background = FileKinds.Brushes[i], VerticalAlignment = VerticalAlignment.Center });
                entry.Children.Add(new TextBlock { Text = FileKinds.Names[i] });
                legend.Children.Add(entry);
            }

            var map = new Panel { ClipToBounds = true };
            map.Children.Add(Surface);
            map.Children.Add(highlight);

            var dock = new DockPanel();
            DockPanel.SetDock(info, Dock.Top);
            DockPanel.SetDock(legend, Dock.Bottom);
            dock.Children.Add(info);
            dock.Children.Add(legend);
            var frame = new Border { Child = map, Margin = new Thickness(8, 0), ClipToBounds = true };
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            dock.Children.Add(frame);
            Content = dock;
            info.Text = Help;

            Surface.PointerMoved += (s, e) => SetHover(TileAt(e.GetPosition(Surface)));
            Surface.PointerExited += (s, e) => SetHover(null);
            Surface.PointerPressed += OnPressed;
            // Al cambiar de tamaño los rectángulos se recolocan: la selección se conserva por su ruta
            Surface.SizeChanged += (s, e) => Reselect();
        }

        // Carpeta que se muestra. Al volver a fijarla (p. ej. tras borrar) se rehace el mapa
        public void Show(DirNode dir)
        {
            Surface.Root = dir;
            highlight.Hover = highlight.Selected = null;
            highlight.InvalidateVisual();
            info.Text = dir == null ? "Analiza una carpeta para ver su mapa." : dir.Size == 0 ? "Esta carpeta no tiene espacio representable." : Help;
            SelectionChanged?.Invoke();
        }

        public Tile Selected { get { return highlight.Selected; } }

        public Tile TileAt(Point p)
        {
            var tiles = Surface.Tiles;
            for (int i = tiles.Count - 1; i >= 0; i--)
                if (tiles[i].Rect.Contains(p)) return tiles[i];
            return null;
        }

        static string Describe(Tile t)
        {
            string text = (t.Path ?? t.Name + " en " + t.Parent.Path) + "   —   " + Fmt.Size(t.Size);
            if (t.File != null && t.File.Nominal - t.File.Size >= 100L * 1024 * 1024) text += "  (tamaño nominal " + Fmt.Size(t.File.Nominal) + ")";
            return text;
        }

        void SetHover(Tile t)
        {
            if (highlight.Hover == t) return;
            highlight.Hover = t;
            highlight.InvalidateVisual();
            Tile shown = t ?? highlight.Selected;
            info.Text = shown == null ? Help : Describe(shown);
        }

        void Select(Tile t)
        {
            highlight.Selected = t;
            highlight.InvalidateVisual();
            info.Text = t == null ? Help : Describe(t);
            SelectionChanged?.Invoke();
        }

        void Reselect()
        {
            string path = highlight.Selected?.Path;
            highlight.Hover = null;
            highlight.Selected = path == null ? null : Surface.Tiles.Find(t => t.Path == path);
            highlight.InvalidateVisual();
        }

        // La carpeta directamente dentro de la mostrada que contiene el rectángulo pulsado
        DirNode TopFolder(Tile t)
        {
            DirNode d = t.Folder ?? t.Parent;
            while (d != null && d != Surface.Root && d.Parent != Surface.Root) d = d.Parent;
            return d == Surface.Root ? null : d;
        }

        void OnPressed(object sender, PointerPressedEventArgs e)
        {
            Surface.Focus();
            Tile t = TileAt(e.GetPosition(Surface));
            Select(t);
            if (t == null || e.ClickCount != 2 || !e.GetCurrentPoint(Surface).Properties.IsLeftButtonPressed) return;
            DirNode folder = TopFolder(t);
            if (folder != null) FolderOpened?.Invoke(folder);
        }

        public void GoUp() { UpRequested?.Invoke(); }
    }
}
