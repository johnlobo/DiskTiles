// DiskTiles - Lista con columnas: ordenación, anchos que se ajustan a la ventana y marcado con Insert.
// La selección de la lista son las marcas; el cursor (fila con el foco) se lleva aparte.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace EspacioDisco.Ui
{
    enum ColumnKind { Name, Bar, Text }

    class Column
    {
        public string Title;
        public double BaseWidth;
        public ColumnKind Kind = ColumnKind.Text;
        public bool Right;                      // alineada a la derecha
        public bool Ascending;                  // sentido al pulsar por primera vez
        public Func<ItemInfo, string> Text;
        public Comparison<ItemInfo> Compare;
    }

    // Anchos compartidos por la cabecera y las filas
    class ColumnWidths
    {
        const double Min = 30;
        public readonly double[] Base;
        public readonly double[] Current;
        public bool UserSized;                  // el usuario ha cambiado alguna columna: ya no se ajusta
        public event Action Changed;

        public ColumnWidths(double[] widths)
        {
            Base = (double[])widths.Clone();
            Current = (double[])widths.Clone();
        }

        public double Total { get { return Current.Sum(); } }

        // Reparte el ancho disponible en proporción a los anchos iniciales
        public void Fit(double available)
        {
            if (UserSized || available <= 0) return;
            double sum = Base.Sum(), used = 0;
            for (int i = 0; i < Base.Length; i++)
            {
                double w = i == Base.Length - 1 ? available - used : Math.Floor(available * Base[i] / sum);
                Current[i] = Math.Max(Min, w);
                used += Current[i];
            }
            Changed?.Invoke();
        }

        public void Resize(int column, double delta)
        {
            UserSized = true;
            Current[column] = Math.Max(Min, Current[column] + delta);
            Changed?.Invoke();
        }
    }

    // Coloca un hijo por columna
    class ColumnsPanel : Panel
    {
        readonly ColumnWidths widths;

        public ColumnsPanel(ColumnWidths widths) { this.widths = widths; }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            widths.Changed += Invalidate;
            Invalidate();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            widths.Changed -= Invalidate;
            base.OnDetachedFromVisualTree(e);
        }

        void Invalidate() { InvalidateMeasure(); InvalidateArrange(); }

        protected override Size MeasureOverride(Size availableSize)
        {
            double height = 0;
            for (int i = 0; i < Children.Count && i < widths.Current.Length; i++)
            {
                Children[i].Measure(new Size(widths.Current[i], availableSize.Height));
                height = Math.Max(height, Children[i].DesiredSize.Height);
            }
            return new Size(widths.Total, height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double x = 0;
            for (int i = 0; i < Children.Count && i < widths.Current.Length; i++)
            {
                Children[i].Arrange(new Rect(x, 0, widths.Current[i], finalSize.Height));
                x += widths.Current[i];
            }
            return finalSize;
        }
    }

    // Iconos propios: los de Windows no existen en los demás sistemas
    class ItemIcon : Control
    {
        static readonly IBrush FolderBack = new SolidColorBrush(Color.FromRgb(220, 160, 40));
        static readonly IBrush FolderFront = new SolidColorBrush(Color.FromRgb(250, 205, 90));
        static readonly IPen FilePen = new Pen(new SolidColorBrush(Color.FromRgb(120, 120, 120)), 1);
        readonly bool folder;

        public ItemIcon(bool folder) { this.folder = folder; Width = 16; Height = 16; }

        public override void Render(DrawingContext context)
        {
            if (folder)
            {
                context.DrawRectangle(FolderBack, null, new Rect(1, 2, 7, 4), 1, 1);
                context.DrawRectangle(FolderBack, null, new Rect(1, 4, 14, 10), 1, 1);
                context.DrawRectangle(FolderFront, null, new Rect(1, 6, 14, 8), 1, 1);
            }
            else context.DrawRectangle(Brushes.White, FilePen, new Rect(3.5, 1.5, 9, 13), 1, 1);
        }
    }

    class PercentBar : Control
    {
        static readonly IBrush Fill = new SolidColorBrush(Color.FromRgb(0, 120, 212));
        static readonly IBrush Track = new SolidColorBrush(Color.FromRgb(225, 225, 225));
        readonly double pct;

        public PercentBar(double pct) { this.pct = pct; Height = 12; }

        public override void Render(DrawingContext context)
        {
            context.FillRectangle(Track, new Rect(Bounds.Size));
            double w = Bounds.Width * Math.Min(100, Math.Max(0, pct)) / 100;
            if (w > 0) context.FillRectangle(Fill, new Rect(0, 0, w, Bounds.Height));
        }
    }

    class Row : INotifyPropertyChanged
    {
        public ItemInfo Info;
        bool cursor;

        public IBrush CursorBrush { get { return cursor ? Brushes.DimGray : Brushes.Transparent; } }

        public bool IsCursor
        {
            set
            {
                if (cursor == value) return;
                cursor = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CursorBrush)));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }

    class FileList : UserControl
    {
        readonly Column[] columns;
        readonly ColumnWidths widths;
        readonly ListBox list = new ListBox();
        readonly ScrollViewer scroller = new ScrollViewer();
        readonly DockPanel content = new DockPanel();
        List<Row> rows = new List<Row>();
        int cursor = -1, anchor = -1;
        bool marking;
        int sortColumn = 1;
        bool ascending;

        public bool AllowMarking = true;
        public event Action<ItemInfo> Activated;
        public event Action SelectionChanged;
        public event Action<ItemInfo> Picked;    // el usuario señala una fila (clic o cursor), no el programa

        public FileList(params Column[] columns)
        {
            this.columns = columns;
            widths = new ColumnWidths(columns.Select(c => c.BaseWidth).ToArray());

            var header = new ColumnsPanel(widths);
            for (int i = 0; i < columns.Length; i++) header.Children.Add(HeaderCell(i));
            var headerBorder = new Border { Child = header, BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(0, 0, 0, 1) };
            DockPanel.SetDock(headerBorder, Dock.Top);

            list.SelectionMode = SelectionMode.Multiple;
            list.Focusable = true;
            list.Padding = new Thickness(0);
            list.Background = Brushes.White;
            list.ItemTemplate = new FuncDataTemplate<Row>((row, scope) => BuildRow(row), false);
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            list.SelectionChanged += (s, e) => SelectionChanged?.Invoke();
            list.DoubleTapped += (s, e) =>
            {
                int i = IndexAt(e.Source);
                if (i >= 0) Activated?.Invoke(rows[i].Info);
            };
            list.AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
            list.AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);

            content.Children.Add(headerBorder);
            content.Children.Add(list);
            content.HorizontalAlignment = HorizontalAlignment.Left;

            // Si el usuario ensancha las columnas más que la ventana, aparece el desplazamiento horizontal
            scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            scroller.Content = content;
            scroller.SizeChanged += (s, e) => Layout_();
            widths.Changed += () => content.Width = Math.Max(scroller.Bounds.Width, widths.Total + ScrollGap);
            Content = scroller;
        }

        // Se reserva el hueco de la barra vertical para que no tape la última columna
        const double ScrollGap = 14;

        void Layout_()
        {
            widths.Fit(scroller.Bounds.Width - ScrollGap);
            content.Width = Math.Max(scroller.Bounds.Width, widths.Total + ScrollGap);
        }

        public double[] CurrentWidths { get { return (double[])widths.Current.Clone(); } }

        Control HeaderCell(int i)
        {
            Column c = columns[i];
            var button = new Button
            {
                Content = new TextBlock { Text = c.Title, TextTrimming = TextTrimming.CharacterEllipsis },
                Background = Brushes.Transparent,
                Padding = new Thickness(6, 3),
                Focusable = false,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = c.Right ? HorizontalAlignment.Right : HorizontalAlignment.Left
            };
            button.Click += (s, e) => SortBy(i);
            var grip = new Thumb
            {
                Width = 5,
                HorizontalAlignment = HorizontalAlignment.Right,
                Cursor = new Cursor(StandardCursorType.SizeWestEast),
                Template = new FuncControlTemplate<Thumb>((t, scope) =>
                    new Border { Background = Brushes.Transparent, BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(0, 0, 1, 0) })
            };
            grip.DragDelta += (s, e) => widths.Resize(i, e.Vector.X);
            var cell = new Panel();
            cell.Children.Add(button);
            cell.Children.Add(grip);
            return cell;
        }

        Control BuildRow(Row row)
        {
            // Al reciclar una fila, Avalonia pide la plantilla sin datos
            if (row == null) return new Panel();
            var panel = new ColumnsPanel(widths);
            ItemInfo info = row.Info;
            foreach (Column c in columns)
            {
                if (c.Kind == ColumnKind.Bar)
                {
                    var text = new TextBlock
                    {
                        Text = info.Pct.ToString("0.0") + " %",
                        Width = 52,
                        TextAlignment = TextAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    var dock = new DockPanel { Margin = new Thickness(4, 0), ClipToBounds = true };
                    DockPanel.SetDock(text, Dock.Right);
                    dock.Children.Add(text);
                    dock.Children.Add(new PercentBar(info.Pct) { VerticalAlignment = VerticalAlignment.Center });
                    panel.Children.Add(dock);
                    continue;
                }
                var label = new TextBlock
                {
                    Text = c.Text(info),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    TextAlignment = c.Right ? TextAlignment.Right : TextAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(4, 0, 6, 0)
                };
                if (c.Kind != ColumnKind.Name) { panel.Children.Add(label); continue; }
                var name = new DockPanel { ClipToBounds = true };
                if (info.Count == 0)
                {
                    var icon = new ItemIcon(info.IsDir) { Margin = new Thickness(3, 0, 0, 0) };
                    DockPanel.SetDock(icon, Dock.Left);
                    name.Children.Add(icon);
                }
                name.Children.Add(label);
                panel.Children.Add(name);
            }
            var border = new Border { Child = panel, BorderThickness = new Thickness(1), MinHeight = 22, DataContext = row };
            // Sin enlaces por reflexión, que no sobreviven al recorte de la aplicación al publicarla
            PropertyChangedEventHandler moved = (s, e) => border.BorderBrush = row.CursorBrush;
            border.AttachedToVisualTree += (s, e) => { row.PropertyChanged += moved; border.BorderBrush = row.CursorBrush; };
            border.DetachedFromVisualTree += (s, e) => row.PropertyChanged -= moved;
            return border;
        }

        // ---------------------------------------------------------- Contenido y selección

        public void SetItems(IEnumerable<ItemInfo> items)
        {
            rows = items.Select(i => new Row { Info = i }).ToList();
            rows.Sort(CompareRows);
            marking = false;
            list.Classes.Set("marking", false);
            list.ItemsSource = rows;
            cursor = anchor = -1;
            SetCursor(rows.Count > 0 ? 0 : -1);
        }

        public int Count { get { return rows.Count; } }

        public ItemInfo ItemAt(int i) { return rows[i].Info; }

        public List<ItemInfo> Selected
        {
            get { return list.Selection.SelectedIndexes.Where(i => i >= 0 && i < rows.Count).OrderBy(i => i).Select(i => rows[i].Info).ToList(); }
        }

        // Selecciona solo los elementos que cumplan la condición y deja el cursor en el primero
        public void SelectOnly(Func<ItemInfo, bool> match)
        {
            list.Selection.Clear();
            for (int i = 0; i < rows.Count; i++)
                if (match(rows[i].Info))
                {
                    list.Selection.Select(i);
                    SetCursor(i);
                    anchor = i;
                    return;
                }
        }

        public void FocusList() { list.Focus(); }

        void SetCursor(int i)
        {
            if (cursor >= 0 && cursor < rows.Count) rows[cursor].IsCursor = false;
            cursor = i;
            if (cursor >= 0 && cursor < rows.Count)
            {
                rows[cursor].IsCursor = true;
                list.ScrollIntoView(cursor);
            }
        }

        int CompareRows(Row a, Row b)
        {
            int r = columns[sortColumn].Compare(a.Info, b.Info);
            return ascending ? r : -r;
        }

        public void SortBy(int column)
        {
            if (sortColumn == column) ascending = !ascending;
            else { sortColumn = column; ascending = columns[column].Ascending; }
            var selected = new HashSet<ItemInfo>(Selected);
            Row current = cursor >= 0 && cursor < rows.Count ? rows[cursor] : null;
            var sorted = new List<Row>(rows);
            sorted.Sort(CompareRows);
            rows = sorted;
            list.ItemsSource = rows;
            list.Selection.Clear();
            for (int i = 0; i < rows.Count; i++)
                if (selected.Contains(rows[i].Info)) list.Selection.Select(i);
            cursor = current == null ? -1 : rows.IndexOf(current);
            anchor = cursor;
        }

        // ---------------------------------------------------------- Ratón y teclado

        int IndexAt(object source)
        {
            var visual = source as Visual;
            var item = visual as ListBoxItem ?? visual?.FindAncestorOfType<ListBoxItem>();
            return item == null ? -1 : list.IndexFromContainer(item);
        }

        // Un clic con el ratón vuelve al modo de selección normal
        void OnPressed(object sender, PointerPressedEventArgs e)
        {
            int i = IndexAt(e.Source);
            if (i < 0) return;
            marking = false;
            list.Classes.Set("marking", false);
            SetCursor(i);
            if ((e.KeyModifiers & KeyModifiers.Shift) == 0) anchor = i;
            list.Focus();
            Picked?.Invoke(rows[i].Info);
        }

        static KeyModifiers CommandKey { get { return PathUtil.Mac ? KeyModifiers.Meta : KeyModifiers.Control; } }

        // Insert (o la barra espaciadora, para los teclados sin Insert) marca o desmarca la fila del cursor
        // y baja. Mientras se marca, mover el cursor no toca las marcas. Esc las quita.
        void OnKey(object sender, KeyEventArgs e)
        {
            if (rows.Count == 0) return;
            if (e.KeyModifiers == CommandKey && e.Key == Key.A)
            {
                list.Selection.SelectAll();
                e.Handled = true;
                return;
            }
            if (e.KeyModifiers == KeyModifiers.None && (e.Key == Key.Insert || e.Key == Key.Space) && AllowMarking)
            {
                Mark();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
            {
                if (cursor >= 0) Activated?.Invoke(rows[cursor].Info);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape && marking)
            {
                list.Selection.Clear();
                marking = false;
                list.Classes.Set("marking", false);
                e.Handled = true;
                return;
            }
            bool shift = e.KeyModifiers == KeyModifiers.Shift;
            if (e.KeyModifiers != KeyModifiers.None && !shift) return;

            int page = Math.Max(1, (int)(list.Bounds.Height / 24) - 1);
            int target;
            switch (e.Key)
            {
                case Key.Up: target = cursor - 1; break;
                case Key.Down: target = cursor + 1; break;
                case Key.PageUp: target = cursor - page; break;
                case Key.PageDown: target = cursor + page; break;
                case Key.Home: target = 0; break;
                case Key.End: target = rows.Count - 1; break;
                default: return;
            }
            e.Handled = true;
            target = Math.Max(0, Math.Min(rows.Count - 1, target));
            SetCursor(target);
            if (marking) return;
            list.Selection.Clear();
            if (shift && anchor >= 0) list.Selection.SelectRange(Math.Min(anchor, target), Math.Max(anchor, target));
            else { list.Selection.Select(target); anchor = target; }
            Picked?.Invoke(rows[target].Info);
        }

        void Mark()
        {
            int i = Math.Max(0, cursor);
            if (!marking)
            {
                marking = true;
                list.Classes.Set("marking", true);
                // Si lo único seleccionado es la fila del cursor (lo normal tras moverse con las flechas),
                // se toma como primera marca en lugar de desmarcarla
                if (!(list.Selection.IsSelected(i) && list.Selection.Count == 1)) Toggle(i);
            }
            else Toggle(i);
            SetCursor(Math.Min(rows.Count - 1, i + 1));
        }

        void Toggle(int i)
        {
            if (list.Selection.IsSelected(i)) list.Selection.Deselect(i);
            else list.Selection.Select(i);
        }

        // ---------------------------------------------------------- Estilos

        public static IEnumerable<IStyle> ItemStyles()
        {
            // Filas compactas, como en la versión de Windows Forms
            var node = new Style(x => x.OfType<TreeViewItem>());
            node.Setters.Add(new Setter(TreeViewItem.MinHeightProperty, 22.0));
            yield return node;

            var item = new Style(x => x.OfType<ListBox>().Descendant().OfType<ListBoxItem>());
            item.Setters.Add(new Setter(ListBoxItem.PaddingProperty, new Thickness(0)));
            item.Setters.Add(new Setter(ListBoxItem.MinHeightProperty, 0.0));
            item.Setters.Add(new Setter(InputElement.FocusableProperty, false));
            yield return item;

            // Filas marcadas con Insert: verde, en lugar del color de la selección normal
            var marked = new Style(x => x.OfType<ListBox>().Class("marking").Descendant().OfType<ListBoxItem>().Class(":selected")
                .Template().OfType<ContentPresenter>());
            marked.Setters.Add(new Setter(ContentPresenter.BackgroundProperty, new SolidColorBrush(Color.FromRgb(160, 222, 182))));
            yield return marked;
        }
    }
}
