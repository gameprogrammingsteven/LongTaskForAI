using System.Text.RegularExpressions;
using System.Text.Json;
using LiteDB;

public sealed partial class BoardStore : IDisposable
{
    private LiteDatabase database;
    private string contextRoot = "";
    private readonly string dataRoot;
    private readonly string projectsFile;
    private readonly string activeProjectFile;
    private ProjectInfo activeProject = null!;
    private readonly object gate = new();
    private ILiteCollection<Objective> Objectives => database.GetCollection<Objective>("objectives");
    private ILiteCollection<Ticket> Tickets => database.GetCollection<Ticket>("tickets");
    private ILiteCollection<ExternalContextLink> ExternalLinks => database.GetCollection<ExternalContextLink>("external_links");
    private ILiteCollection<Screen> Screens => database.GetCollection<Screen>("screens");

    public BoardStore(IConfiguration configuration, IWebHostEnvironment environment)
        : this(ResolveDataDirectory(configuration["Board:DataDirectory"], environment.ContentRootPath))
    {
    }

    public BoardStore(string root)
    {
        dataRoot = root;
        projectsFile = Path.Combine(root, "projects.json");
        activeProjectFile = Path.Combine(root, "active-project.txt");
        Directory.CreateDirectory(root);
        InitializeProjects();
        var activeId = File.Exists(activeProjectFile) ? File.ReadAllText(activeProjectFile).Trim() : "";
        var projects = ListProjectsCore();
        activeProject = projects.FirstOrDefault(x => x.Id == activeId) ?? projects[0];
        OpenProject(activeProject);
    }

    public ProjectInfo[] ListProjects() { lock (gate) return ListProjectsCore(); }
    public ProjectInfo ActiveProject => activeProject;
    private ProjectInfo[] ListProjectsCore() => System.Text.Json.JsonSerializer.Deserialize<ProjectInfo[]>(File.ReadAllText(projectsFile)) ?? [];

    private void InitializeProjects()
    {
        if (File.Exists(projectsFile)) return;
        var legacyDb = Path.Combine(dataRoot, "board.db");
        var legacyContext = Path.Combine(dataRoot, "context");
        var defaultId = Guid.NewGuid().ToString("D");
        var projectRoot = Path.Combine(dataRoot, "projects", defaultId);
        Directory.CreateDirectory(projectRoot);
        if (File.Exists(legacyDb)) File.Move(legacyDb, Path.Combine(projectRoot, "board.db"));
        if (Directory.Exists(legacyContext)) Directory.Move(legacyContext, Path.Combine(projectRoot, "context"));
        File.WriteAllText(projectsFile, System.Text.Json.JsonSerializer.Serialize(new[] { new ProjectInfo(defaultId, "Default project", "") }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    }

    private void OpenProject(ProjectInfo project)
    {
        var projectRoot = Path.Combine(dataRoot, "projects", project.Id);
        Directory.CreateDirectory(projectRoot);
        contextRoot = Path.Combine(projectRoot, "context");
        Directory.CreateDirectory(Path.Combine(contextRoot, "app"));
        Directory.CreateDirectory(Path.Combine(contextRoot, "objectives"));
        Directory.CreateDirectory(Path.Combine(contextRoot, "screens"));
        database = new LiteDatabase(new ConnectionString { Filename = Path.Combine(projectRoot, "board.db"), Connection = ConnectionType.Shared });
        File.WriteAllText(activeProjectFile, project.Id);
    }

    public Board SwitchProject(string projectId)
    {
        lock (gate)
        {
            var project = ListProjectsCore().FirstOrDefault(x => x.Id == projectId) ?? throw new KeyNotFoundException("Project not found.");
            database.Dispose();
            activeProject = project;
            OpenProject(project);
            return GetBoard();
        }
    }

    public Board CreateProject(string name, string? template)
    {
        lock (gate)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Project name is required.");
            var projects = ListProjectsCore();
            if (projects.Any(x => string.Equals(x.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("A project with that name already exists.");
            var project = new ProjectInfo(Guid.NewGuid().ToString("D"), name.Trim(), template ?? "");
            File.WriteAllText(projectsFile, System.Text.Json.JsonSerializer.Serialize(projects.Append(project), new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            database.Dispose(); activeProject = project; OpenProject(project);
            if (!string.IsNullOrWhiteSpace(template)) ApplyTemplate(template);
            return GetBoard();
        }
    }

    public static string ResolveDataDirectory(string? configuredRoot, string contentRoot)
    {
        if (!string.IsNullOrWhiteSpace(configuredRoot))
            return Path.GetFullPath(configuredRoot, contentRoot);
        var localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localData))
            throw new InvalidOperationException("Cannot determine the local application data directory. Set Board__DataDirectory.");
        return Path.Combine(localData, "ContextBoard");
    }

    public Board GetBoard()
    {
        lock (gate)
        {
            var objectives = OrderedObjectives();
            var order = objectives.Select((objective, index) => (objective.Id, index)).ToDictionary(x => x.Id, x => x.index);
            var tickets = Tickets.FindAll().OrderBy(x => order.GetValueOrDefault(x.ObjectiveId, int.MaxValue)).ThenBy(x => x.CreatedAt).ToArray();
            return new Board(objectives, tickets, GetProjectLinks(), PriorityGuidance, GetSubagents(), Screens.FindAll().OrderBy(x => x.Title).ToArray(), GetProjectGuidance());
        }
    }

    public Objective SaveObjective(Guid? id, ObjectiveInput input)
    {
        lock (gate)
        {
            var title = Required(input.Title, "Objective title");
            var objective = id is null ? new Objective { Id = Guid.NewGuid(), Priority = NextPriority() } : FindObjective(id.Value);
            objective.Title = title;
            objective.Description = input.Description?.Trim() ?? "";
            if (input.WebLinks is not null) objective.WebLinks = ValidateWebLinks(input.WebLinks);
            Directory.CreateDirectory(Path.Combine(contextRoot, "objectives", objective.Id.ToString("D")));
            Objectives.Upsert(objective);
            return objective;
        }
    }

    public Ticket SaveTicket(Guid? id, TicketInput input)
    {
        lock (gate)
        {
            var title = Required(input.Title, "Ticket title");
            _ = FindObjective(input.ObjectiveId);
            if (input.Status is not ("todo" or "in-progress" or "done" or "blocked"))
                throw new ArgumentException("Choose a valid status.");
            if (input.Verification is not ("none" or "basic" or "tests"))
                throw new ArgumentException("Choose a valid post-task verification option.");
            var links = (input.LinkedDocuments ?? []).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            foreach (var path in links)
            {
                if (path.StartsWith("external:", StringComparison.OrdinalIgnoreCase))
                    _ = FindExternalLink(path);
                else
                    _ = ReadDocumentCore(path);
            }
            var ticket = id is null ? new Ticket { Id = Guid.NewGuid(), CreatedAt = DateTime.UtcNow } : FindTicket(id.Value);
            ticket.Title = title;
            ticket.Description = input.Description?.Trim() ?? "";
            ticket.ObjectiveId = input.ObjectiveId;
            ticket.Status = input.Status;
            ticket.Verification = input.Verification;
            ticket.LinkedDocuments = links;
            if (input.WebLinks is not null) ticket.WebLinks = ValidateWebLinks(input.WebLinks);
            if (input.Subagent is not null)
            {
                var selected = input.Subagent.Trim();
                if (selected.Length > 0 && !GetSubagents().Contains(selected, StringComparer.Ordinal))
                    throw new ArgumentException("Choose a subagent from the project list.");
                ticket.Subagent = selected;
            }
            Tickets.Upsert(ticket);
            return ticket;
        }
    }

    public void DeleteTicket(Guid id)
    {
        lock (gate)
            if (!Tickets.Delete(id)) throw new KeyNotFoundException("Ticket not found.");
    }

    public DocumentSummary[] ListDocuments()
    {
        lock (gate)
        {
            var documents = new List<DocumentSummary>();
            AddDocuments(documents, "app", "Overall app");
            foreach (var screen in Screens.FindAll().OrderBy(x => x.Title))
                AddDocuments(documents, $"screens/{screen.Id:D}", screen.Title);
            foreach (var objective in Objectives.FindAll().OrderBy(x => x.Title))
                AddDocuments(documents, $"objectives/{objective.Id:D}", objective.Title);
            return documents.ToArray();
        }
    }

    private void AddDocuments(List<DocumentSummary> result, string scope, string label)
    {
        var directory = ScopeDirectory(scope);
        if (!Directory.Exists(directory)) return;
        RejectLink(directory);
        foreach (var file in Directory.EnumerateFiles(directory, "*.md").OrderBy(Path.GetFileName))
        {
            RejectLink(file);
            result.Add(new DocumentSummary($"{scope}/{Path.GetFileName(file)}", label));
        }
    }

    public ContextDocument ReadDocument(string path)
    {
        lock (gate) return ReadDocumentCore(path);
    }

    public ContextDocument SaveDocument(DocumentInput input, bool create)
    {
        lock (gate)
        {
            var file = DocumentPath(input.Path);
            if (input.Content is null) throw new ArgumentException("Document content is required.");
            var directory = Path.GetDirectoryName(file)!;
            Directory.CreateDirectory(directory);
            RejectLink(directory);
            if (create && File.Exists(file)) throw new ArgumentException("A document with that name already exists.");
            if (!create && !File.Exists(file)) throw new KeyNotFoundException("Document not found.");
            if (!create) RejectLink(file);
            using (var stream = new FileStream(file, create ? FileMode.CreateNew : FileMode.Truncate, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream))
                writer.Write(input.Content);
            return ReadDocumentCore(input.Path);
        }
    }

    public string GetManagedDocumentFile(string path)
    {
        lock (gate)
        {
            var file = DocumentPath(path);
            if (!File.Exists(file)) throw new KeyNotFoundException($"Context document not found: {path}");
            RejectLink(file);
            return file;
        }
    }

    public void ImportDocument(string scope, string source)
    {
        lock (gate)
        {
            var target = DocumentPath($"{scope}/{Path.GetFileName(source)}");
            if (!File.Exists(source)) throw new FileNotFoundException("Selected file not found.", source);
            RejectLink(source);
            File.Copy(source, target, false);
        }
    }

    public ExternalContextLink[] ListExternalLinks()
    {
        lock (gate) return ExternalLinks.FindAll().OrderBy(x => x.FullPath).ToArray();
    }

    public ExternalContextLink AddExternalLink(string scope, string path, bool isDirectory)
    {
        lock (gate)
        {
            _ = DocumentPath($"{scope}/scope-check.md");
            if (Uri.TryCreate(path, UriKind.Absolute, out var web) && web.Scheme is "http" or "https")
            {
                var webLink = new ExternalContextLink { Id = Guid.NewGuid(), Scope = scope, FullPath = web.ToString(), IsWeb = true };
                if (ExternalLinks.FindAll().Any(x => x.Scope == scope && x.IsWeb && string.Equals(x.FullPath, webLink.FullPath, StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException("This web link is already linked to that scope.");
                ExternalLinks.Insert(webLink);
                return webLink;
            }
            if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Choose an absolute path or HTTP/HTTPS URL.");
            var fullPath = Path.GetFullPath(path);
            if (isDirectory ? !Directory.Exists(fullPath) : !File.Exists(fullPath))
                throw new FileNotFoundException("The selected external file or folder does not exist.", fullPath);
            RejectLink(fullPath);
            if (ExternalLinks.FindAll().Any(x => x.Scope == scope && x.IsDirectory == isDirectory && string.Equals(x.FullPath, fullPath, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("This path is already linked to that scope.");
            var link = new ExternalContextLink { Id = Guid.NewGuid(), Scope = scope, FullPath = fullPath, IsDirectory = isDirectory };
            ExternalLinks.Insert(link);
            return link;
        }
    }

    public void RemoveExternalLink(Guid id)
    {
        lock (gate)
        {
            var reference = $"external:{id:D}";
            if (Tickets.FindAll().Any(x => x.LinkedDocuments.Contains(reference, StringComparer.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Remove this link from tickets before removing it from the library.");
            if (!ExternalLinks.Delete(id)) throw new KeyNotFoundException("External link not found.");
        }
    }

    private ExternalContextLink FindExternalLink(string reference)
    {
        if (!reference.StartsWith("external:", StringComparison.OrdinalIgnoreCase) || !Guid.TryParseExact(reference[9..], "D", out var id))
            throw new ArgumentException("Invalid external link reference.");
        return ExternalLinks.FindById(id) ?? throw new KeyNotFoundException($"External link not found: {reference}");
    }

    private static IEnumerable<string> ExternalFiles(ExternalContextLink link)
    {
        if (link.IsWeb) yield break;
        if (!link.IsDirectory)
        {
            if (!File.Exists(link.FullPath)) throw new FileNotFoundException("Linked file not found.", link.FullPath);
            RejectLink(link.FullPath);
            yield return link.FullPath;
            yield break;
        }
        if (!Directory.Exists(link.FullPath)) throw new DirectoryNotFoundException($"Linked folder not found: {link.FullPath}");
        var pending = new Stack<string>();
        pending.Push(link.FullPath);
        while (pending.TryPop(out var directory))
        {
            RejectLink(directory);
            foreach (var file in Directory.EnumerateFiles(directory).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                if (!string.Equals(Path.GetExtension(file), ".md", StringComparison.OrdinalIgnoreCase)) continue;
                RejectLink(file);
                yield return file;
            }
            foreach (var child in Directory.EnumerateDirectories(directory).OrderByDescending(x => x, StringComparer.OrdinalIgnoreCase))
                pending.Push(child);
        }
    }

    private static ContextDocument ReadExternalFile(string file, ref long totalBytes)
    {
        const long maxFileBytes = 2 * 1024 * 1024;
        const long maxTotalBytes = 10 * 1024 * 1024;
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = stream.Read(chunk)) > 0)
        {
            if (buffer.Length + read > maxFileBytes || totalBytes + buffer.Length + read > maxTotalBytes)
                throw new IOException($"External context exceeds the 2 MiB per file or 10 MiB total limit: {file}");
            buffer.Write(chunk, 0, read);
        }
        totalBytes += buffer.Length;
        buffer.Position = 0;
        using var reader = new StreamReader(buffer, new System.Text.UTF8Encoding(false, true), true);
        var content = reader.ReadToEnd();
        if (content.Contains('\0')) throw new IOException($"External context must be a text file: {file}");
        return new ContextDocument(file, content);
    }

    public TicketContext GetTicketContext(Guid id)
    {
        lock (gate)
        {
            var ticket = FindTicket(id);
            var objective = FindObjective(ticket.ObjectiveId);
            var managed = ListDocuments()
                .Where(x => x.Path.StartsWith("app/", StringComparison.OrdinalIgnoreCase) ||
                    x.Path.StartsWith($"objectives/{objective.Id:D}/", StringComparison.OrdinalIgnoreCase))
                .Select(x => x.Path)
                .Concat(ticket.LinkedDocuments.Where(x => !x.StartsWith("external:", StringComparison.OrdinalIgnoreCase)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(ReadDocumentCore).ToList();
            var external = ExternalLinks.FindAll()
                .Where(x => x.Scope == "app" || x.Scope == $"objectives/{objective.Id:D}")
                .Concat(ticket.LinkedDocuments.Where(x => x.StartsWith("external:", StringComparison.OrdinalIgnoreCase)).Select(FindExternalLink))
                .DistinctBy(x => x.Id).ToArray();
            var seen = new HashSet<string>(managed.Select(x => DocumentPath(x.Path)), StringComparer.OrdinalIgnoreCase);
            long totalBytes = 0;
            var externalCount = 0;
            foreach (var link in external)
                foreach (var file in ExternalFiles(link))
                    if (seen.Add(file))
                    {
                        if (++externalCount > 1000) throw new IOException("External context exceeds the 1,000-file limit.");
                        managed.Add(ReadExternalFile(file, ref totalBytes));
                    }
            return new TicketContext(ticket, objective, managed.ToArray(), external, GetProjectLinks(), PriorityGuidance);
        }
    }

    private ContextDocument ReadDocumentCore(string path)
    {
        var file = DocumentPath(path);
        if (!File.Exists(file)) throw new KeyNotFoundException($"Context document not found: {path}");
        RejectLink(file);
        return new ContextDocument(path, File.ReadAllText(file));
    }

    private string DocumentPath(string? path)
    {
        var parts = path?.Split('/') ?? [];
        var validScope = parts.Length == 2 && parts[0] == "app" ||
            parts.Length == 3 && parts[0] == "objectives" && Guid.TryParseExact(parts[1], "D", out var objectiveId) && Objectives.Exists(x => x.Id == objectiveId) ||
            parts.Length == 3 && parts[0] == "screens" && Guid.TryParseExact(parts[1], "D", out var screenId) && Screens.Exists(x => x.Id == screenId);
        if (!validScope || !Regex.IsMatch(parts[^1], @"\A[A-Za-z0-9][A-Za-z0-9 _.-]{0,119}\.md\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new ArgumentException("Use an existing scope and a simple Markdown filename (letters, numbers, spaces, dots, hyphens or underscores). ");
        var scope = string.Join('/', parts[..^1]);
        var directory = ScopeDirectory(scope);
        if (Directory.Exists(directory)) RejectLink(directory);
        return Path.Combine(directory, parts[^1]);
    }

    private string ScopeDirectory(string scope)
    {
        RejectLink(contextRoot);
        var directory = contextRoot;
        foreach (var part in scope.Split('/'))
        {
            directory = Path.Combine(directory, part);
            if (Directory.Exists(directory)) RejectLink(directory);
        }

        return directory;
    }

    private static void RejectLink(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException($"Context paths cannot be links: {path}");
    }

    private Objective FindObjective(Guid id) => Objectives.FindById(id) ?? throw new KeyNotFoundException("Objective not found.");
    private Ticket FindTicket(Guid id) => Tickets.FindById(id) ?? throw new KeyNotFoundException("Ticket not found.");
    private static string Required(string? value, string name) => string.IsNullOrWhiteSpace(value)
        ? throw new ArgumentException($"{name} is required.") : value.Trim();
    public void Dispose() => database.Dispose();
}

public sealed class Objective
{
    public Guid Id { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public int Priority { get; set; }
    public string[] WebLinks { get; set; } = [];
}

public sealed class Screen
{
    public Guid Id { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string[] WebLinks { get; set; } = [];
}

public sealed class Ticket
{
    public Guid Id { get; set; }
    public Guid ObjectiveId { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Status { get; set; } = "todo";
    public string Verification { get; set; } = "none";
    public string[] LinkedDocuments { get; set; } = [];
    public string[] WebLinks { get; set; } = [];
    public string Subagent { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public sealed class ExternalContextLink
{
    public Guid Id { get; set; }
    public string Scope { get; set; } = "";
    public string FullPath { get; set; } = "";
    public bool IsDirectory { get; set; }
    public bool IsWeb { get; set; }
    public string Reference => $"external:{Id:D}";
}

public record ObjectiveInput(string? Title, string? Description, string[]? WebLinks = null);
public record TicketInput(Guid ObjectiveId, string? Title, string? Description, string Status, string Verification, string[]? LinkedDocuments, string[]? WebLinks = null, string? Subagent = null);
public record DocumentInput(string Path, string? Content);
public record StatusInput(string Status);
public record DocumentSummary(string Path, string Scope);
public record ContextDocument(string Path, string Content);
public record Board(Objective[] Objectives, Ticket[] Tickets, string[] ProjectWebLinks, string PriorityGuidance, string[] Subagents, Screen[] Screens, ProjectGuidance Guidance);
public record TicketContext(Ticket Ticket, Objective Objective, ContextDocument[] Documents, ExternalContextLink[] ExternalLinks, string[] ProjectWebLinks, string PriorityGuidance);
public record ScreenInput(string? Title, string? Description, string[]? WebLinks = null);
public record ProjectGuidance(string Orchestrator, string DefaultModel);
public record ExternalLinkInput(string Scope, string Path, bool IsDirectory);
public record ProjectInfo(string Id, string Name, string Template);
public record ProjectCreationInput(string Name, string? Template);
