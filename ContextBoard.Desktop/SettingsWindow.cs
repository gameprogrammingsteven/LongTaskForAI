using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace ContextBoard.Desktop;

public sealed class SettingsWindow : Window
{
    public SettingsWindow(EditorService editor)
    {
        Title = "Settings"; Width = 580; Height = 300; MinWidth = 480; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var settings = editor.Load();
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = "Context file editor", FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) });
        var mode = new ComboBox { ItemsSource = new[] { new Choice("vscode", "Visual Studio Code (default)"), new Choice("system", "Windows default app"), new Choice("custom", "Choose an application") }, DisplayMemberPath = "Label", SelectedValuePath = "Value", SelectedValue = settings.Mode };
        panel.Children.Add(mode);
        var row = new DockPanel();
        var browse = new Button { Content = "Browse...", Margin = new Thickness(8, 4, 0, 12) };
        DockPanel.SetDock(browse, Dock.Right); row.Children.Add(browse);
        var path = new TextBox { Text = settings.Executable ?? "", IsReadOnly = true };
        row.Children.Add(path); panel.Children.Add(row);
        void Update() { var enabled = (string)mode.SelectedValue == "custom"; browse.IsEnabled = enabled; path.IsEnabled = enabled; }
        mode.SelectionChanged += (_, _) => Update(); Update();
        browse.Click += (_, _) => { var picker = new OpenFileDialog { Filter = "Applications (*.exe)|*.exe", CheckFileExists = true, Title = "Choose an editor" }; if (picker.ShowDialog(this) == true) path.Text = picker.FileName; };
        panel.Children.Add(new TextBlock { Text = "Files are opened in the selected app. Changes are read from disk when ticket context is requested.", TextWrapping = TextWrapping.Wrap, Foreground = System.Windows.Media.Brushes.DimGray });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        var save = new Button { Content = "Save", IsDefault = true };
        save.Click += (_, _) =>
        {
            try { editor.Save(new EditorSettings((string)mode.SelectedValue, path.Text)); DialogResult = true; }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error); }
        };
        actions.Children.Add(cancel); actions.Children.Add(save); panel.Children.Add(actions); Content = panel;
    }
}
