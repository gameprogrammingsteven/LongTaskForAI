using System.Windows;
using System.Windows.Controls;

namespace ContextBoard.Desktop;

public sealed class FormWindow : Window
{
    private readonly StackPanel fields = new();
    private readonly Button save;

    public FormWindow(string title)
    {
        Title = title; Width = 560; Height = 680; MinWidth = 400; MinHeight = 350;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new DockPanel { Margin = new Thickness(20) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        save = new Button { Content = "Save", IsDefault = true, Background = (System.Windows.Media.Brush)Application.Current.Resources["AccentBrush"], Foreground = System.Windows.Media.Brushes.White };
        actions.Children.Add(cancel); actions.Children.Add(save);
        DockPanel.SetDock(actions, Dock.Bottom); root.Children.Add(actions);
        root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = fields });
        Content = root;
    }

    public TextBox AddText(string label, string? value, bool multiline = false)
    {
        fields.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold });
        var box = new TextBox { Text = value ?? "", AcceptsReturn = multiline, TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap, MinHeight = multiline ? 90 : 0, VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden };
        fields.Children.Add(box); return box;
    }

    public ComboBox AddChoice(string label, IEnumerable<Choice> choices, string selected)
    {
        fields.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold });
        var box = new ComboBox { ItemsSource = choices, DisplayMemberPath = "Label", SelectedValuePath = "Value", SelectedValue = selected };
        fields.Children.Add(box); return box;
    }

    public void AddNote(string text) => fields.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8), Foreground = System.Windows.Media.Brushes.DimGray });
    public CheckBox AddCheck(string text, bool selected)
    {
        var check = new CheckBox { Content = text, IsChecked = selected, Margin = new Thickness(0, 0, 0, 8) };
        fields.Children.Add(check); return check;
    }

    public void SetSave(Action action)
    {
        save.Click += (_, _) =>
        {
            try { action(); DialogResult = true; }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error); }
        };
    }
}
