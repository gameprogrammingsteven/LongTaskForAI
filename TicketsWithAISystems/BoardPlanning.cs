using LiteDB;

public sealed partial class BoardStore
{
    public const string PriorityGuidance = "Objectives are ordered from highest to lowest suggested priority. Use judgment: dependencies, blockers, and practical constraints may justify working out of order. Do not treat this order as a strict requirement.";
    private ILiteCollection<ProjectSettings> ProjectSettings => database.GetCollection<ProjectSettings>("project_settings");
    private Objective[] OrderedObjectives() => Objectives.FindAll().OrderBy(x => x.Priority).ThenBy(x => x.Title, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Id).ToArray();
    private int NextPriority() => Objectives.FindAll().Select(x => (int?)x.Priority).Max() is int max ? checked(max + 1) : 0;

    public void ReorderObjectives(Guid[] ids)
    {
        lock (gate)
        {
            var current = OrderedObjectives();
            if (ids is null || ids.Length != current.Length || ids.Distinct().Count() != ids.Length || !ids.ToHashSet().SetEquals(current.Select(x => x.Id)))
                throw new ArgumentException("Objective order must contain every objective exactly once. Refresh and try again.");
            var byId = current.ToDictionary(x => x.Id);
            database.BeginTrans();
            try
            {
                for (var i = 0; i < ids.Length; i++) { var objective = byId[ids[i]]; objective.Priority = i; Objectives.Update(objective); }
                database.Commit();
            }
            catch { database.Rollback(); throw; }
        }
    }

    public ProjectGuidance GetProjectGuidance()
    {
        lock (gate)
        {
            var settings = ProjectSettings.FindById(1);
            return new ProjectGuidance(settings?.Orchestrator ?? "", settings?.DefaultModel ?? "");
        }
    }

    public ProjectGuidance SaveProjectGuidance(ProjectGuidance guidance)
    {
        lock (gate)
        {
            var settings = ProjectSettings.FindById(1) ?? new ProjectSettings { Id = 1 };
            settings.Orchestrator = guidance.Orchestrator?.Trim() ?? "";
            settings.DefaultModel = guidance.DefaultModel?.Trim() ?? "";
            ProjectSettings.Upsert(settings);
            return new ProjectGuidance(settings.Orchestrator, settings.DefaultModel);
        }
    }

    public Screen SaveScreen(Guid? id, ScreenInput input)
    {
        lock (gate)
        {
            var screen = id is null ? new Screen { Id = Guid.NewGuid() } : Screens.FindById(id.Value) ?? throw new KeyNotFoundException("Screen not found.");
            screen.Title = string.IsNullOrWhiteSpace(input.Title) ? throw new ArgumentException("Screen title is required.") : input.Title.Trim();
            screen.Description = input.Description?.Trim() ?? "";
            if (input.WebLinks is not null) screen.WebLinks = ValidateWebLinks(input.WebLinks);
            Directory.CreateDirectory(Path.Combine(contextRoot, "screens", screen.Id.ToString("D")));
            Screens.Upsert(screen);
            return screen;
        }
    }

    public void DeleteScreen(Guid id)
    {
        lock (gate)
        {
            var scope = $"screens/{id:D}";
            if (Tickets.FindAll().Any(x => x.LinkedDocuments.Any(y => y.StartsWith(scope + "/", StringComparison.OrdinalIgnoreCase))))
                throw new InvalidOperationException("Remove this screen's documents from tickets before deleting it.");
            if (!Screens.Delete(id)) throw new KeyNotFoundException("Screen not found.");
        }
    }

    public Ticket SetTicketStatus(Guid id, string status)
    {
        lock (gate)
        {
            if (status is not ("todo" or "in-progress" or "done" or "blocked")) throw new ArgumentException("Choose a valid status.");
            var ticket = FindTicket(id);
            ticket.Status = status;
            Tickets.Update(ticket);
            return ticket;
        }
    }

    public string[] GetProjectLinks()
    {
        lock (gate) return ProjectSettings.FindById(1)?.WebLinks ?? [];
    }

    public string[] SaveProjectLinks(string[] links)
    {
        lock (gate)
        {
            var validated = ValidateWebLinks(links);
            var settings = ProjectSettings.FindById(1) ?? new ProjectSettings { Id = 1 };
            settings.WebLinks = validated;
            ProjectSettings.Upsert(settings);
            return validated;
        }
    }

    public string[] GetSubagents()
    {
        lock (gate) return ProjectSettings.FindById(1)?.Subagents ?? [];
    }

    public string[] SaveSubagents(string[] names)
    {
        lock (gate)
        {
            if (names is null) throw new ArgumentException("Provide a list of subagent names.");
            if (names.Any(x => string.IsNullOrWhiteSpace(x) || x.Contains('\r') || x.Contains('\n')))
                throw new ArgumentException("Each subagent name must be nonempty and fit on one line.");
            var validated = names.Select(x => x.Trim()).ToArray();
            if (validated.Any(x => x.Length > 128 || string.Equals(x, "None", StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Subagent names must be at most 128 characters and cannot be None.");
            if (validated.Distinct(StringComparer.OrdinalIgnoreCase).Count() != validated.Length)
                throw new ArgumentException("Subagent names must be unique.");
            var inUse = Tickets.FindAll().Select(x => x.Subagent).Where(x => !string.IsNullOrEmpty(x));
            if (inUse.Any(x => !validated.Contains(x, StringComparer.Ordinal)))
                throw new ArgumentException("A subagent is still selected on a ticket. Clear or change that selection before removing or renaming it.");
            var settings = ProjectSettings.FindById(1) ?? new ProjectSettings { Id = 1 };
            settings.Subagents = validated;
            ProjectSettings.Upsert(settings);
            return validated;
        }
    }

    private static string[] ValidateWebLinks(IEnumerable<string> links)
    {
        var result = new List<string>();
        foreach (var value in links)
        {
            var text = value?.Trim();
            if (string.IsNullOrEmpty(text)) continue;
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(uri.UserInfo))
                throw new ArgumentException($"Web references must be HTTP or HTTPS URLs without embedded credentials: {text}");
            result.Add(text);
        }
        return result.Distinct(StringComparer.Ordinal).ToArray();
    }

    public Board ApplyTemplate(string name)
    {
        lock (gate)
        {
            if (Objectives.Count() != 0 || Tickets.Count() != 0)
                throw new ArgumentException("Templates can only be applied to an empty board. Existing work was not changed.");
            var entries = name switch
            {
                "app" => new[] { ("Main Area", "Define and build the main application experience."), ("Settings", "Provide the core application settings."), ("Configurable launch/startup options", "Define startup behavior and configurable launch options.") },
                "game" => new[] { ("Startup loading screen", "Initialize resources and present loading progress."), ("Title options", "Create the title screen and main menu."), ("Level design", "Plan and build the initial playable level."), ("Gameplay", "Implement the core player controls and game loop."), ("In-game options", "Provide in-game audio, display, and control settings."), ("Save and progress", "Define and implement player progress persistence.") },
                _ => throw new ArgumentException("Choose the app or game template.")
            };
            database.BeginTrans();
            try
            {
                foreach (var (title, description) in entries)
                {
                    var objective = SaveObjective(null, new ObjectiveInput(title, description));
                    SaveTicket(null, new TicketInput(objective.Id, $"Plan and implement {title}", description, "todo", "basic", []));
                }
                database.Commit();
            }
            catch { database.Rollback(); throw; }
            return GetBoard();
        }
    }
}

public sealed class ProjectSettings
{
    public int Id { get; set; }
    public string[] WebLinks { get; set; } = [];
    public string[] Subagents { get; set; } = [];
    public string Orchestrator { get; set; } = "";
    public string DefaultModel { get; set; } = "";
}
