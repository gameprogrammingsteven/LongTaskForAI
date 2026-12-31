using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace ContextBoard.Desktop;

public sealed class DocumentsWindow : Window
{
    private readonly BoardStore store;
    private readonly EditorService editor;
    private readonly ListBox documents = new() { DisplayMemberPath = "Label" };
    private readonly ComboBox scope = new() { DisplayMemberPath = "Label", SelectedValuePath = "Value" };

    public DocumentsWindow(BoardStore store, EditorService editor)
    {
        this.store = store; this.editor = editor;
        Title = "Context documents"; Width = 900; Height = 600; MinWidth = 700; MinHeight = 450; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AllowDrop = true;
        Drop += (_, e) => TryAction(() => HandleDrop(e));
        var root = new DockPanel { Margin = new Thickness(20) };
        var top = new StackPanel();
        top.Children.Add(new TextBlock { Text = "Choose where context belongs", FontWeight = FontWeights.SemiBold });
        RefreshScopes("app");
        scope.SelectionChanged += (_, _) => RefreshDocuments(); top.Children.Add(scope);
        top.Children.Add(new TextBlock { Text = "Import copies Markdown into this scope. Links stay at their original locations. Folder links include Markdown recursively in ticket context.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        var actions = new WrapPanel();
        AddButton(actions, "Import Markdown...", Import);
        AddButton(actions, "Link external file...", LinkFile);
        AddButton(actions, "Link external folder...", LinkFolder);
        AddButton(actions, "New screen...", NewScreen);
        AddButton(actions, "Edit screen...", EditScreen);
        AddButton(actions, "Delete screen", DeleteScreen);
        AddButton(actions, "Edit / open selected", OpenSelected);
        AddButton(actions, "Remove link", RemoveLink);
        AddButton(actions, "Refresh", RefreshDocuments);
        top.Children.Add(actions); DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        documents.MouseDoubleClick += (_, _) => TryAction(OpenSelected);
        root.Children.Add(documents); Content = root;
        RefreshDocuments();
    }

    private void HandleDrop(DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            foreach (var path in (string[])e.Data.GetData(DataFormats.FileDrop)!)
                store.AddExternalLink(SelectedScope, path, Directory.Exists(path));
            RefreshDocuments();
            return;
        }
        if (e.Data.GetDataPresent(DataFormats.UnicodeText) && e.Data.GetData(DataFormats.UnicodeText) is string text && Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
        {
            store.AddExternalLink(SelectedScope, uri.ToString(), false);
            RefreshDocuments();
            return;
        }
        throw new ArgumentException("Drop a file, folder, or HTTP/HTTPS URL.");
    }

    private void AddButton(Panel panel, string label, Action action)
    {
        var button = new Button { Content = label, Margin = new Thickness(0, 0, 8, 8) };
        button.Click += (_, _) => TryAction(action); panel.Children.Add(button);
    }

    private void TryAction(Action action)
    {
        try { action(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private string SelectedScope => (string)scope.SelectedValue;

    private void RefreshScopes(string? selected)
    {
        var board = store.GetBoard();
        var choices = new List<Choice> { new("app", "Overall app") };
        choices.AddRange(board.Objectives.Select(x => new Choice($"objectives/{x.Id:D}", x.Title)));
        choices.AddRange(board.Screens.Select(x => new Choice($"screens/{x.Id:D}", $"Screen: {x.Title}")));
        scope.ItemsSource = choices;
        scope.SelectedValue = choices.Any(x => x.Value == selected) ? selected : "app";
    }

    private void RefreshDocuments()
    {
        if (scope.SelectedValue is not string selected) return;
        var items = store.ListDocuments().Where(x => x.Path.StartsWith(selected + "/", StringComparison.OrdinalIgnoreCase))
            .Select(x => new DocumentItem($"File: {Path.GetFileName(x.Path)}", x.Path, null)).ToList();
        items = store.ListExternalLinks().Where(x => x.Scope == selected && x.IsDirectory)
            .Select(x => new DocumentItem($"External folder: {x.FullPath}", null, x)).ToList()
            .Concat(store.ListExternalLinks().Where(x => x.Scope == selected && !x.IsDirectory)
                .Select(x => new DocumentItem($"External {(x.IsWeb ? "web link" : "file")}: {x.FullPath}", null, x)))
            .Concat(items)
            .ToList();
        documents.ItemsSource = items;
    }

    private void NewScreen()
    {
        var form = new FormWindow("New screen/page") { Owner = this };
        var title = form.AddText("Screen/page name", null);
        var description = form.AddText("Features of this screen/page", null, true);
        var links = form.AddText("Web references (one HTTP or HTTPS URL per line)", null, true);
        form.SetSave(() => { var screen = store.SaveScreen(null, new ScreenInput(title.Text, description.Text, SplitLinks(links.Text))); RefreshScopes($"screens/{screen.Id:D}"); RefreshDocuments(); });
        form.ShowDialog();
    }

    private void EditScreen()
    {
        if (!SelectedScope.StartsWith("screens/", StringComparison.OrdinalIgnoreCase) || !Guid.TryParse(SelectedScope[8..], out var id))
            throw new InvalidOperationException("Select a screen/page scope first.");
        var screen = store.GetBoard().Screens.First(x => x.Id == id);
        var form = new FormWindow("Edit screen/page") { Owner = this };
        var title = form.AddText("Screen/page name", screen.Title);
        var description = form.AddText("Features of this screen/page", screen.Description, true);
        var links = form.AddText("Web references (one HTTP or HTTPS URL per line)", string.Join(Environment.NewLine, screen.WebLinks), true);
        form.SetSave(() => { store.SaveScreen(id, new ScreenInput(title.Text, description.Text, SplitLinks(links.Text))); RefreshScopes(SelectedScope); RefreshDocuments(); });
        form.ShowDialog();
    }

    private void DeleteScreen()
    {
        if (!SelectedScope.StartsWith("screens/", StringComparison.OrdinalIgnoreCase) || !Guid.TryParse(SelectedScope[8..], out var id))
            throw new InvalidOperationException("Select a screen/page scope first.");
        var screen = store.GetBoard().Screens.First(x => x.Id == id);
        if (MessageBox.Show(this, $"Delete screen/page '{screen.Title}'? Its files will remain on disk.", Title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        { store.DeleteScreen(id); RefreshScopes("app"); RefreshDocuments(); }
    }

    private static string[] SplitLinks(string text) => text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private void Import()
    {
        var picker = new OpenFileDialog { Filter = "Markdown files (*.md)|*.md", Title = "Import a Markdown file" };
        if (picker.ShowDialog(this) != true) return;
        store.ImportDocument(SelectedScope, picker.FileName);
        RefreshDocuments();
    }

    private void LinkFile()
    {
        var picker = new OpenFileDialog { Filter = "All files (*.*)|*.*", Title = "Link an external text file" };
        if (picker.ShowDialog(this) != true) return;
        store.AddExternalLink(SelectedScope, picker.FileName, false); RefreshDocuments();
    }

    private void LinkFolder()
    {
        var picker = new OpenFolderDialog { Title = "Link an external folder containing Markdown files" };
        if (picker.ShowDialog(this) != true) return;
        if (MessageBox.Show(this, $"All Markdown files in this folder and its subfolders will be included in ticket context and available to MCP clients. Continue?\n\n{picker.FolderName}", Title, MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        store.AddExternalLink(SelectedScope, picker.FolderName, true); RefreshDocuments();
    }

    private void OpenSelected()
    {
        if (documents.SelectedItem is not DocumentItem item) throw new InvalidOperationException("Select a document or external link first.");
        if (item.Link?.IsWeb == true)
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = item.Link.FullPath, UseShellExecute = true });
            return;
        }
        var path = item.Link?.FullPath ?? store.GetManagedDocumentFile(item.ManagedPath!);
        if (item.Link?.IsDirectory == true)
        {
            if (!Directory.Exists(path)) throw new DirectoryNotFoundException($"Linked folder not found: {path}");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        else
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Linked file not found.", path);
            editor.Open(path);
        }
    }

    private void RemoveLink()
    {
        if (documents.SelectedItem is not DocumentItem { Link: { } link }) throw new InvalidOperationException("Select an external link to remove. The original file or folder will not be deleted.");
        if (MessageBox.Show(this, $"Remove this link? The original will not be deleted.\n\n{link.FullPath}", Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        store.RemoveExternalLink(link.Id); RefreshDocuments();
    }

    private record DocumentItem(string Label, string? ManagedPath, ExternalContextLink? Link);
}
