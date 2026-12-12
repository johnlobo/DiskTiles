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
        public static readonly Color Accent = Color.FromRgb(0, 103, 192);

        static IBrush Rgb(byte r, byte g, byte b) { return new SolidColorBrush(Color.FromRgb(r, g, b)); }

        static readonly IBrush Blue = new SolidColorBrush(Accent);
        static readonly IBrush Red = Rgb(180, 35, 24);

        public static void Apply(Application app)
        {
            // Pestañas: cada una con su fondo; la elegida, en azul
            IBrush idle = Rgb(226, 231, 238), hover = Rgb(208, 220, 236), text = Rgb(35, 45, 60);
            app.Resources["TabItemHeaderBackgroundUnselected"] = idle;
            app.Resources["TabItemHeaderBackgroundUnselectedPointerOver"] = hover;
            app.Resources["TabItemHeaderBackgroundUnselectedPressed"] = hover;
            app.Resources["TabItemHeaderBackgroundSelected"] = Blue;
            app.Resources["TabItemHeaderBackgroundSelectedPointerOver"] = Blue;
            app.Resources["TabItemHeaderBackgroundSelectedPressed"] = Blue;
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
            tab.Setters.Add(new Setter(TabItem.CornerRadiusProperty, new CornerRadius(7, 7, 0, 0)));
            app.Styles.Add(tab);

            AddButton(app, "primary", Blue, Rgb(0, 86, 163), Rgb(0, 70, 135), Brushes.White, Rgb(0, 70, 135));
            AddButton(app, "secondary", Brushes.White, Rgb(232, 240, 250), Rgb(210, 224, 243), text, Rgb(150, 165, 185));
            AddButton(app, "danger", Brushes.White, Rgb(253, 232, 230), Rgb(249, 208, 204), Red, Red);
        }

        static void AddButton(Application app, string name, IBrush back, IBrush over, IBrush pressed, IBrush fore, IBrush edge)
        {
            var button = new Style(x => x.OfType<Button>().Class(name));
            button.Setters.Add(new Setter(Button.PaddingProperty, new Thickness(14, 6)));
            button.Setters.Add(new Setter(Button.CornerRadiusProperty, new CornerRadius(6)));
            button.Setters.Add(new Setter(Button.FontWeightProperty, FontWeight.SemiBold));
            app.Styles.Add(button);

            app.Styles.Add(Face(x => x.OfType<Button>().Class(name).Template().OfType<ContentPresenter>(), back, fore, edge, true));
            app.Styles.Add(Face(x => x.OfType<Button>().Class(name).Class(":pointerover").Template().OfType<ContentPresenter>(), over, fore, edge, true));
            app.Styles.Add(Face(x => x.OfType<Button>().Class(name).Class(":pressed").Template().OfType<ContentPresenter>(), pressed, fore, edge, false));
            app.Styles.Add(Face(x => x.OfType<Button>().Class(name).Class(":disabled").Template().OfType<ContentPresenter>(),
                Rgb(236, 238, 241), Rgb(150, 155, 165), Rgb(205, 209, 215), false));
        }

        // Relieve: borde y una sombra debajo, que desaparece al pulsar
        static Style Face(Func<Selector, Selector> selector, IBrush back, IBrush fore, IBrush edge, bool raised)
        {
            var s = new Style(selector);
            s.Setters.Add(new Setter(ContentPresenter.BackgroundProperty, back));
            s.Setters.Add(new Setter(ContentPresenter.ForegroundProperty, fore));
            s.Setters.Add(new Setter(ContentPresenter.BorderBrushProperty, edge));
            s.Setters.Add(new Setter(ContentPresenter.BorderThicknessProperty, new Thickness(1)));
            s.Setters.Add(new Setter(ContentPresenter.BoxShadowProperty, BoxShadows.Parse(raised ? "0 2 3 0 #40000000" : "0 0 0 0 #00000000")));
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
