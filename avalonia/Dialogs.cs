// DiskTiles - Cuadros de aviso y confirmación (Avalonia no trae uno)

using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace EspacioDisco.Ui
{
    class MessageDialog : Window
    {
        public readonly Button Yes, No;

        public MessageDialog(string title, string message, bool question)
        {
            Title = title;
            SizeToContent = SizeToContent.WidthAndHeight;
            CanResize = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            var text = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 620 };
            Yes = new Button { Content = question ? "Sí" : "Aceptar", MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
            No = new Button { Content = "No", MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center, IsVisible = question };
            Yes.Click += (s, e) => Close(true);
            No.Click += (s, e) => Close(false);
            No.IsCancel = true;
            Yes.Classes.Add("primary");
            No.Classes.Add("secondary");
            if (!question) { Yes.IsDefault = true; Yes.IsCancel = true; }

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
            buttons.Children.Add(Yes);
            buttons.Children.Add(No);
            var panel = new StackPanel { Margin = new Thickness(18), Spacing = 16, MinWidth = 320 };
            panel.Children.Add(text);
            panel.Children.Add(buttons);
            Content = panel;

            // En las preguntas, la respuesta por defecto es «No»
            Opened += (s, e) => (question ? No : Yes).Focus();
        }

        public static async Task<bool> Ask(Window owner, string title, string message)
        {
            return await new MessageDialog(title, message, true).ShowDialog<bool>(owner);
        }

        public static async Task Show(Window owner, string title, string message)
        {
            await new MessageDialog(title, message, false).ShowDialog<bool>(owner);
        }
    }
}
