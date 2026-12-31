using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ContextBoard.Desktop;

public sealed class ProjectTemplateWindow : Window
{
    private readonly TextBox name = new() { MinWidth = 360, Text = "New project" };
    public string ProjectName => name.Text.Trim();
    public string? Template { get; private set; }

    public ProjectTemplateWindow()
    {
        Title = "New project"; Width = 760; Height = 470; MinWidth = 600; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new StackPanel { Margin = new Thickness(24) };
        root.Children.Add(new TextBlock { Text = "Choose a project template", FontSize = 22, FontWeight = FontWeights.SemiBold });
        root.Children.Add(new TextBlock { Text = "Templates create a separate project and kanban. Existing projects are not changed.", Foreground = Brushes.DimGray, Margin = new Thickness(0, 6, 0, 18) });
        root.Children.Add(new TextBlock { Text = "Project name", FontWeight = FontWeights.SemiBold });
        root.Children.Add(name);
        var cards = new WrapPanel { Margin = new Thickness(0, 20, 0, 12) };
        AddCard(cards, "Blank project", "Start with an empty kanban.", null);
        AddCard(cards, "App project", "Main Area, Settings, startup options, and application basics.", "app");
        AddCard(cards, "Game project", "Loading, title, levels, gameplay, options, and save progress.", "game");
        root.Children.Add(cards);
        var cancel = new Button { Content = "Cancel", IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(18, 8, 18, 8) };
        root.Children.Add(cancel); Content = root;
    }

    private void AddCard(Panel panel, string title, string description, string? template)
    {
        var button = new Button { Width = 210, Height = 150, Margin = new Thickness(0, 0, 12, 12), Background = Brushes.White, Foreground = Brushes.DarkSlateGray };
        var content = new StackPanel { Margin = new Thickness(14) };
        content.Children.Add(new TextBlock { Text = template is null ? "□" : template == "app" ? "▣" : "◆", FontSize = 30, Foreground = Brushes.MediumSlateBlue });
        content.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.Bold });
        content.Children.Add(new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 6, 0, 0) });
        button.Content = content;
        button.Click += (_, _) => { if (string.IsNullOrWhiteSpace(ProjectName)) { MessageBox.Show(this, "Enter a project name.", Title, MessageBoxButton.OK, MessageBoxImage.Information); return; } Template = template; DialogResult = true; };
        panel.Children.Add(button);
    }
}