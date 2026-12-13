// DiskTiles - Aspecto de botones y pestañas (el tema Fluent los deja planos)

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace EspacioDisco.Ui
{
    enum ButtonIcon { Folder, Search, Trash, Up }

    // Iconos dibujados, para no depender de las fuentes de cada sistema
    class Glyph : Control
    {
        readonly ButtonIcon icon;
        public IBrush Brush;

        public Glyph(ButtonIcon icon, IBrush brush) { this.icon = icon; Brush = brush; Width = 14; Height = 14; }

        public override void Render(DrawingContext context)
        {
            var pen = new Pen(Brush, 1.6) { LineCap = PenLineCap.Round };
            Action<double, double, double, double> line = (x1, y1, x2, y2) => context.DrawLine(pen, new Point(x1, y1), new Point(x2, y2));
            switch (icon)
            {
                case ButtonIcon.Folder:
                    line(1, 3, 5, 3); line(5, 3, 7, 5); line(7, 5, 13, 5);
                    context.DrawRectangle(null, pen, new Rect(1, 5, 12, 7)); line(1, 3, 1, 5);
                    break;
                case ButtonIcon.Search:
                    context.DrawEllipse(null, pen, new Point(6, 6), 4.5, 4.5); line(9.5, 9.5, 13, 13);
                    break;
                case ButtonIcon.Trash:
                    line(2, 3.5, 12, 3.5); line(5, 3, 5.5, 1.5); line(5.5, 1.5, 8.5, 1.5); line(8.5, 1.5, 9, 3);
                    line(3, 4, 4, 13); line(4, 13, 10, 13); line(10, 13, 11, 4); line(7, 6, 7, 10.5);
                    break;
                case ButtonIcon.Up:
                    line(7, 12, 7, 2); line(7, 2, 3, 6); line(7, 2, 11, 6);
                    break;
            }
        }
    }

    static class Look
    {
        public static readonly Color Accent = Color.FromRgb(0, 92, 93);
        public static readonly IBrush AccentBrush = new SolidColorBrush(Accent);
        public static readonly IBrush Canvas = Rgb(248, 249, 248);
        public static readonly IBrush Ink = Rgb(23, 38, 41);
        public static readonly IBrush Divider = Rgb(218, 228, 226);
        public static readonly IBrush SoftTeal = Rgb(232, 241, 239);
        public static readonly IBrush Selection = Rgb(204, 231, 228);

        static IBrush Rgb(byte r, byte g, byte b) { return new SolidColorBrush(Color.FromRgb(r, g, b)); }

        static readonly IBrush Red = Rgb(154, 42, 33);

        public static TextBlock Text(string text, double size, FontWeight weight = FontWeight.Normal)
        {
            var label = new TextBlock { Text = text, FontSize = size, FontWeight = weight };
            label.SetValue(TextBlock.ForegroundProperty, Ink);
            return label;
        }

        public static Border Card(Control child)
        {
            var card = new Border
            {
                Child = child, Background = Brushes.White, BorderBrush = Divider,
                BorderThickness = new Thickness(1), ClipToBounds = true
            };
            card.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            return card;
        }

        public static Button Link(string label, Action action)
        {
            var button = new Button { Content = label, Padding = new Thickness(5, 3) };
            button.Classes.Add("link");
            button.Click += (s, e) => action();
            return button;
        }

        public static void Apply(Application app)
        {
            var driveEditor = new Style(x => x.OfType<ComboBox>().Class("drive-picker").Template()
                .OfType<TextBox>().Name("PART_EditableTextBox"));
            driveEditor.Setters.Add(new Setter(TextBox.VerticalContentAlignmentProperty, VerticalAlignment.Center));
            driveEditor.Setters.Add(new Setter(TextBox.PaddingProperty, new Thickness(10, 0)));
            app.Styles.Add(driveEditor);

            // Las pestañas comparten una paleta verde petróleo.
            IBrush idle = Canvas, hover = SoftTeal, text = Ink;
            app.Resources["TabItemHeaderBackgroundUnselected"] = idle;
            app.Resources["TabItemHeaderBackgroundUnselectedPointerOver"] = hover;
            app.Resources["TabItemHeaderBackgroundUnselectedPressed"] = hover;
            app.Resources["TabItemHeaderBackgroundSelected"] = AccentBrush;
            app.Resources["TabItemHeaderBackgroundSelectedPointerOver"] = AccentBrush;
            app.Resources["TabItemHeaderBackgroundSelectedPressed"] = AccentBrush;
            app.Resources["TabItemHeaderForegroundUnselected"] = text;
            app.Resources["TabItemHeaderForegroundUnselectedPointerOver"] = text;
            app.Resources["TabItemHeaderForegroundUnselectedPressed"] = text;
            app.Resources["TabItemHeaderForegroundSelected"] = Brushes.White;
            app.Resources["TabItemHeaderForegroundSelectedPointerOver"] = Brushes.White;
            app.Resources["TabItemHeaderForegroundSelectedPressed"] = Brushes.White;
            app.Resources["TabItemHeaderSelectedPipeFill"] = Brushes.Transparent;

            var tab = new Style(x => x.OfType<TabItem>());
            tab.Setters.Add(new Setter(TabItem.FontSizeProperty, 13.0));
            tab.Setters.Add(new Setter(TabItem.FontWeightProperty, FontWeight.SemiBold));
            tab.Setters.Add(new Setter(TabItem.MinHeightProperty, 32.0));
            tab.Setters.Add(new Setter(TabItem.PaddingProperty, new Thickness(16, 4)));
            tab.Setters.Add(new Setter(TabItem.MarginProperty, new Thickness(0, 0, 3, 0)));
            tab.Setters.Add(new Setter(TabItem.CornerRadiusProperty, new CornerRadius(7)));
            app.Styles.Add(tab);

            app.Resources["SystemAccentColor"] = Accent;
            app.Resources["SystemControlHighlightAccentBrush"] = AccentBrush;

            var link = new Style(x => x.OfType<Button>().Class("link").Template().OfType<ContentPresenter>());
            link.Setters.Add(new Setter(ContentPresenter.ForegroundProperty, AccentBrush));
            link.Setters.Add(new Setter(ContentPresenter.BackgroundProperty, Brushes.Transparent));
            link.Setters.Add(new Setter(ContentPresenter.BorderThicknessProperty, new Thickness(0)));
            app.Styles.Add(link);

            AddButton(app, "primary", AccentBrush, Rgb(0, 77, 78), Rgb(0, 62, 63), Brushes.White, AccentBrush);
            AddButton(app, "secondary", Brushes.White, SoftTeal, Selection, text, Divider);
            AddButton(app, "danger", Brushes.White, Rgb(253, 232, 230), Rgb(249, 208, 204), Red, Red);
        }

        static void AddButton(Application app, string name, IBrush back, IBrush over, IBrush pressed, IBrush fore, IBrush edge)
        {
            var button = new Style(x => x.OfType<Button>().Class(name));
            button.Setters.Add(new Setter(Button.PaddingProperty, new Thickness(14, 6)));
            button.Setters.Add(new Setter(Button.CornerRadiusProperty, new CornerRadius(6)));
            button.Setters.Add(new Setter(Button.FontWeightProperty, FontWeight.SemiBold));
            app.Styles.Add(button);

            app.Styles.Add(Face(x => x.OfType<Button>().Class(name).Template().OfType<ContentPresenter>(), back, fore, edge));
            app.Styles.Add(Face(x => x.OfType<Button>().Class(name).Class(":pointerover").Template().OfType<ContentPresenter>(), over, fore, edge));
            app.Styles.Add(Face(x => x.OfType<Button>().Class(name).Class(":pressed").Template().OfType<ContentPresenter>(), pressed, fore, edge));
            app.Styles.Add(Face(x => x.OfType<Button>().Class(name).Class(":disabled").Template().OfType<ContentPresenter>(),
                Rgb(236, 238, 241), Rgb(150, 155, 165), Rgb(205, 209, 215)));
        }

        static Style Face(Func<Selector, Selector> selector, IBrush back, IBrush fore, IBrush edge)
        {
            var s = new Style(selector);
            s.Setters.Add(new Setter(ContentPresenter.BackgroundProperty, back));
            s.Setters.Add(new Setter(ContentPresenter.ForegroundProperty, fore));
            s.Setters.Add(new Setter(ContentPresenter.BorderBrushProperty, edge));
            s.Setters.Add(new Setter(ContentPresenter.BorderThicknessProperty, new Thickness(1)));
            return s;
        }

        // Botón con icono y texto
        public static Button MakeButton(string kind, ButtonIcon icon, TextBlock label)
        {
            label.VerticalAlignment = VerticalAlignment.Center;
            var glyph = new Glyph(icon, kind == "primary" ? Brushes.White : kind == "danger" ? Red : Rgb(35, 45, 60))
            { VerticalAlignment = VerticalAlignment.Center };
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
            content.Children.Add(glyph);
            content.Children.Add(label);
            var button = new Button { Content = content, VerticalAlignment = VerticalAlignment.Center };
            button.Classes.Add(kind);
            // Deshabilitado, el icono se atenúa igual que el texto
            button.PropertyChanged += (s, e) => { if (e.Property == InputElementEnabled) glyph.Opacity = button.IsEnabled ? 1 : 0.4; };
            return button;
        }

        static AvaloniaProperty InputElementEnabled { get { return Avalonia.Input.InputElement.IsEnabledProperty; } }
    }
}
