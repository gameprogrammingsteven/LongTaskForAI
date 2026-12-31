using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ContextBoard.Desktop;

public partial class MainWindow : Window
{
    private readonly BoardStore store;
    private readonly EditorService editor;
    private Board board = new([], [], [], BoardStore.PriorityGuidance, [], [], new ProjectGuidance("", ""));
    private bool refreshing;
    private bool switchingProject;
    private static readonly Choice[] Statuses = [new("todo", "To do"), new("in-progress", "In progress"), new("done", "Done"), new("blocked", "Blocked")];
    private static readonly Choice[] Verifications = [new("none", "None"), new("basic", "Only check basic functionality if possible"), new("tests", "Write tests/TDD")];

    public MainWindow(BoardStore store, string directory)
    {
        this.store = store;
        editor = new EditorService(directory);
        InitializeComponent();
        DataLocation.Text = $"Data: {directory}";
        RefreshProjects();
        RefreshBoard();
    }

    private void RefreshProjects()
    {
        var projects = store.ListProjects();
        ProjectSelector.ItemsSource = projects;
        ProjectSelector.SelectedItem = projects.FirstOrDefault(x => x.Id == store.ActiveProject.Id) ?? projects.FirstOrDefault();
    }

    private void ProjectSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (switchingProject || ProjectSelector.SelectedItem is not ProjectInfo project) return;
        TryAction(() => { switchingProject = true; store.SwitchProject(project.Id); RefreshBoard(); switchingProject = false; });
    }

    private void NewProject_Click(object sender, RoutedEventArgs e) => TryAction(() =>
    {
        var window = new ProjectTemplateWindow { Owner = this };
        if (window.ShowDialog() != true) return;
        store.CreateProject(window.ProjectName, window.Template);
        RefreshProjects(); RefreshBoard();
    });

    private void RefreshBoard()
    {
        var selected = (ObjectiveFilter.SelectedItem as ObjectiveChoice)?.Id;
        board = store.GetBoard();
        refreshing = true;
        try
        {
            var choices = new List<ObjectiveChoice> { new(null, "All objectives") };
            choices.AddRange(board.Objectives.Select(x => new ObjectiveChoice(x.Id, x.Title)));
            ObjectiveFilter.ItemsSource = choices;
            ObjectiveFilter.SelectedItem = choices.FirstOrDefault(x => x.Id == selected) ?? choices[0];
            PriorityList.ItemsSource = choices.Skip(1).ToArray();
            PriorityList.SelectedItem = ((IEnumerable<ObjectiveChoice>)PriorityList.ItemsSource).FirstOrDefault(x => x.Id == selected);
            SubagentsList.ItemsSource = board.Subagents;
            RenderBoard();
        }
        finally { refreshing = false; }
    }

    private void RenderBoard()
    {
        var selected = (ObjectiveFilter.SelectedItem as ObjectiveChoice)?.Id;
        EditObjectiveButton.IsEnabled = selected.HasValue;
        TodoColumn.Children.Clear(); ProgressColumn.Children.Clear(); DoneColumn.Children.Clear(); BlockedColumn.Children.Clear();
        foreach (var ticket in board.Tickets.Where(x => !selected.HasValue || x.ObjectiveId == selected))
        {
            var column = ticket.Status switch { "todo" => TodoColumn, "in-progress" => ProgressColumn, "done" => DoneColumn, "blocked" => BlockedColumn, _ => null };
            column?.Children.Add(CreateCard(ticket));
        }
        RenderContext(selected);
    }

    private Border CreateCard(Ticket ticket)
    {
        var panel = new StackPanel();
        var objective = board.Objectives.FirstOrDefault(x => x.Id == ticket.ObjectiveId);
        panel.Children.Add(new TextBlock { Text = objective?.Title ?? "Unknown objective", Foreground = Brushes.SlateBlue, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = ticket.Title, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 4) });
        if (!string.IsNullOrWhiteSpace(ticket.Description))
            panel.Children.Add(new TextBlock { Text = ticket.Description, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6), Foreground = Brushes.DimGray });
        panel.Children.Add(new TextBlock { Text = $"Post-task verify: {Verifications.First(x => x.Value == ticket.Verification).Label}", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 0, 0, 6) });
        panel.Children.Add(new TextBlock { Text = $"Subagent: {(string.IsNullOrEmpty(ticket.Subagent) ? "None" : ticket.Subagent)}", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 0, 0, 6) });
        var status = new ComboBox { ItemsSource = Statuses, DisplayMemberPath = "Label", SelectedValuePath = "Value", SelectedValue = ticket.Status, ToolTip = "Change ticket status" };
        status.SelectionChanged += (_, _) =>
        {
            if (status.SelectedValue is not string value || value == ticket.Status) return;
            try
            {
                store.SetTicketStatus(ticket.Id, value);
                RefreshBoard();
            }
            catch (Exception ex)
            {
                status.SelectedValue = ticket.Status;
                MessageBox.Show(this, ex.Message, "Context Board", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        };
        panel.Children.Add(status);
        var actions = new WrapPanel();
        actions.Children.Add(ActionButton("Edit", () => EditTicket(ticket)));
        actions.Children.Add(ActionButton("Context", () => ShowContext(ticket.Id)));
        actions.Children.Add(ActionButton("Delete", () =>
        {
            if (MessageBox.Show(this, $"Delete ticket '{ticket.Title}'?", "Delete ticket", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            { store.DeleteTicket(ticket.Id); RefreshBoard(); }
        }));
        panel.Children.Add(actions);
        return new Border { Background = Brushes.White, BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 10), Child = panel };
    }

    private Button ActionButton(string label, Action action)
    {
        var button = new Button { Content = label, Margin = new Thickness(0, 0, 5, 5), Padding = new Thickness(8, 4, 8, 4) };
        button.Click += (_, _) => TryAction(action);
        return button;
    }

    private void TryAction(Action action)
    {
        try { action(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Context Board", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void ObjectiveFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (refreshing || TodoColumn == null || PriorityList == null) return;
        refreshing = true;
        try { var id = (ObjectiveFilter.SelectedItem as ObjectiveChoice)?.Id; PriorityList.SelectedItem = ((IEnumerable<ObjectiveChoice>)PriorityList.ItemsSource).FirstOrDefault(x => x.Id == id); RenderBoard(); }
        finally { refreshing = false; }
    }
    private void PriorityList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (refreshing || PriorityList.SelectedItem is not ObjectiveChoice selected) return;
        ObjectiveFilter.SelectedItem = ((IEnumerable<ObjectiveChoice>)ObjectiveFilter.ItemsSource).First(x => x.Id == selected.Id);
    }
    private void AddObjective_Click(object sender, RoutedEventArgs e) => TryAction(() => EditObjective(null));
    private void EditObjective_Click(object sender, RoutedEventArgs e) => TryAction(() => EditObjective(board.Objectives.First(x => x.Id == ((ObjectiveChoice)ObjectiveFilter.SelectedItem).Id)));
    private void AddTicket_Click(object sender, RoutedEventArgs e) => TryAction(() => EditTicket(null));
    private void Documents_Click(object sender, RoutedEventArgs e) => TryAction(() => { new DocumentsWindow(store, editor) { Owner = this }.ShowDialog(); RefreshBoard(); });
    private void Settings_Click(object sender, RoutedEventArgs e) => TryAction(() => new SettingsWindow(editor, store) { Owner = this }.ShowDialog());
    private void Refresh_Click(object sender, RoutedEventArgs e) => TryAction(RefreshBoard);
    private void MoveUp_Click(object sender, RoutedEventArgs e) => TryAction(() => MovePriority(-1));
    private void MoveDown_Click(object sender, RoutedEventArgs e) => TryAction(() => MovePriority(1));
    private void ShowAll_Click(object sender, RoutedEventArgs e) => ObjectiveFilter.SelectedIndex = 0;

    private void MovePriority(int direction)
    {
        if (PriorityList.SelectedItem is not ObjectiveChoice { Id: Guid selected })
            throw new InvalidOperationException("Select an objective to reorder.");
        var ids = board.Objectives.Select(x => x.Id).ToArray();
        var index = Array.IndexOf(ids, selected);
        var target = index + direction;
        if (target < 0 || target >= ids.Length) return;
        (ids[index], ids[target]) = (ids[target], ids[index]);
        store.ReorderObjectives(ids);
        RefreshBoard();
    }

    private void RenderContext(Guid? selected)
    {
        var docs = store.ListDocuments();
        var links = store.ListExternalLinks();
        ContextItem[] Items(string scope, IEnumerable<string> urls) =>
            docs.Where(x => x.Path.StartsWith(scope + "/", StringComparison.OrdinalIgnoreCase)).Select(x => new ContextItem(x.Path, x.Path, "managed"))
                .Concat(links.Where(x => x.Scope == scope).Select(x => new ContextItem(x.FullPath, x.FullPath, x.IsDirectory ? "folder" : "file")))
                .Concat(urls.Select(x => new ContextItem(x, x, "url"))).ToArray();
        GlobalContext.ItemsSource = Items("app", board.ProjectWebLinks);
        var objective = board.Objectives.FirstOrDefault(x => x.Id == selected);
        ObjectiveContext.ItemsSource = objective is null ? Array.Empty<ContextItem>() : Items($"objectives/{objective.Id:D}", objective.WebLinks);
    }

    private void Context_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => TryAction(() =>
    {
        if (((ListBox)sender).SelectedItem is not ContextItem item) return;
        if (item.Kind == "managed") editor.Open(store.GetManagedDocumentFile(item.Target));
        else if (item.Kind == "file") editor.Open(item.Target);
        else System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = item.Target, UseShellExecute = true });
    });

    private static string[] SplitLinks(string text) => text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private void ProjectLinks_Click(object sender, RoutedEventArgs e) => TryAction(() =>
    {
        var form = new FormWindow("Project web references") { Owner = this };
        var links = form.AddText("HTTP or HTTPS URLs, one per line", string.Join(Environment.NewLine, board.ProjectWebLinks), true);
        form.SetSave(() => { store.SaveProjectLinks(SplitLinks(links.Text)); RefreshBoard(); });
        form.ShowDialog();
    });

    private void Subagents_Click(object sender, RoutedEventArgs e) => TryAction(() =>
    {
        var form = new FormWindow("Project subagents") { Owner = this };
        form.AddNote("Enter available harness subagent names, one per line. Clear ticket selections before removing or renaming a name.");
        var names = form.AddText("Subagent names", string.Join(Environment.NewLine, board.Subagents), true);
        form.SetSave(() => { store.SaveSubagents(SplitLinks(names.Text)); RefreshBoard(); });
        form.ShowDialog();
    });

    private void EditObjective(Objective? objective)
    {
        var form = new FormWindow(objective is null ? "New current objective" : "Edit current objective") { Owner = this };
        var title = form.AddText("Title", objective?.Title);
        var description = form.AddText("Context and intent", objective?.Description, true);
        var links = form.AddText("Web references (one HTTP or HTTPS URL per line)", string.Join(Environment.NewLine, objective?.WebLinks ?? []), true);
        form.SetSave(() => { store.SaveObjective(objective?.Id, new ObjectiveInput(title.Text, description.Text, SplitLinks(links.Text))); RefreshBoard(); });
        form.ShowDialog();
    }

    private void EditTicket(Ticket? ticket)
    {
        if (board.Objectives.Length == 0)
        {
            MessageBox.Show(this, "Create a current objective before adding a ticket.", "Context Board", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var form = new FormWindow(ticket is null ? "New ticket" : "Edit ticket") { Owner = this };
        var title = form.AddText("Title", ticket?.Title);
        var objectives = board.Objectives.Select(x => new Choice(x.Id.ToString(), x.Title)).ToArray();
        var selectedObjective = ticket?.ObjectiveId ?? (ObjectiveFilter.SelectedItem as ObjectiveChoice)?.Id ?? board.Objectives[0].Id;
        var objective = form.AddChoice("Current objective", objectives, selectedObjective.ToString());
        var description = form.AddText("Instructions", ticket?.Description, true);
        var status = form.AddChoice("Status", Statuses, ticket?.Status ?? "todo");
        var verification = form.AddChoice("Post-task verify", Verifications, ticket?.Verification ?? "none");
        var subagents = new[] { new Choice("", "None") }.Concat(board.Subagents.Select(x => new Choice(x, x))).ToArray();
        var subagent = form.AddChoice("Subagent", subagents, ticket?.Subagent ?? "");
        var webLinks = form.AddText("Web references (one HTTP or HTTPS URL per line)", string.Join(Environment.NewLine, ticket?.WebLinks ?? []), true);
        form.AddNote("Overall app and current objective documents are always included. Select additional documents below.");
        var checks = new List<(string Path, CheckBox Check)>();
        foreach (var doc in store.ListDocuments())
        {
            var check = form.AddCheck($"{doc.Scope} / {doc.Path.Split('/').Last()}", ticket?.LinkedDocuments.Contains(doc.Path, StringComparer.OrdinalIgnoreCase) == true);
            checks.Add((doc.Path, check));
        }
        foreach (var link in store.ListExternalLinks())
        {
            var label = link.Scope == "app" ? "Overall app" : board.Objectives.FirstOrDefault(x => $"objectives/{x.Id:D}" == link.Scope)?.Title ?? link.Scope;
            var check = form.AddCheck($"{label} / external {(link.IsDirectory ? "folder" : "file")}: {link.FullPath}", ticket?.LinkedDocuments.Contains(link.Reference, StringComparer.OrdinalIgnoreCase) == true);
            checks.Add((link.Reference, check));
        }
        form.SetSave(() =>
        {
            store.SaveTicket(ticket?.Id, new TicketInput(Guid.Parse((string)objective.SelectedValue), title.Text, description.Text,
                (string)status.SelectedValue, (string)verification.SelectedValue, checks.Where(x => x.Check.IsChecked == true).Select(x => x.Path).ToArray(), SplitLinks(webLinks.Text), (string)subagent.SelectedValue));
            RefreshBoard();
        });
        form.ShowDialog();
    }

    private void ShowContext(Guid id)
    {
        var text = JsonSerializer.Serialize(store.GetTicketContext(id), new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });
        var window = new Window { Title = "Complete ticket context", Owner = this, Width = 850, Height = 650, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var dock = new DockPanel { Margin = new Thickness(15) };
        var copy = new Button { Content = "Copy JSON", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        copy.Click += (_, _) => TryAction(() => Clipboard.SetText(text));
        DockPanel.SetDock(copy, Dock.Bottom); dock.Children.Add(copy);
        dock.Children.Add(new TextBox { Text = text, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Consolas") });
        window.Content = dock; window.ShowDialog();
    }
}

public record Choice(string Value, string Label);
public record ObjectiveChoice(Guid? Id, string Label);
public record ContextItem(string Label, string Target, string Kind);
