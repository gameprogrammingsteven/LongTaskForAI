using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;

[McpServerToolType]
public static class BoardTools
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    [McpServerTool, Description("List objectives in suggested priority order, project subagent names, and tickets including their selected subagent (empty means none). Subagent names are delegation requests, not automatically launched agents; follow your host's availability and delegation rules. Higher objectives are preferred, but dependencies, blockers and practical constraints may justify working out of order; strict adherence is not required. Use get_ticket_context for full context.")]
    public static string ListBoard(BoardStore store) => JsonSerializer.Serialize(store.GetBoard(), JsonOptions);

    [McpServerTool, Description("Get a ticket, its objective, selected subagent (empty means no subagent), project/objective/ticket web references, and full linked context. A selected name is a delegation request, not an automatically launched agent; follow your host's availability and delegation rules. Web URLs are not fetched. Objective ordering is guidance. Verification: none, basic if possible, or tests/TDD.")]
    public static string GetTicketContext(BoardStore store, [Description("The ticket ID from list_board.")] Guid ticketId) =>
        JsonSerializer.Serialize(store.GetTicketContext(ticketId), JsonOptions);

    [McpServerTool, Description("Move a ticket to todo, in-progress, done, or blocked. Preserve its other fields.")]
    public static string SetTicketStatus(BoardStore store, [Description("Ticket ID.")] Guid ticketId, [Description("One of: todo, in-progress, done, blocked.")] string status) =>
        JsonSerializer.Serialize(store.SetTicketStatus(ticketId, status), JsonOptions);

    [McpServerTool, Description("List the project's screen/page context entities. Their documents are not automatically included in ticket context; link them explicitly to a ticket.")]
    public static string ListScreens(BoardStore store) => JsonSerializer.Serialize(store.GetBoard().Screens, JsonOptions);

    [McpServerTool, Description("Create or update a screen/page context entity. This stores metadata only; screen documents remain explicit context links.")]
    public static string SaveScreen(BoardStore store, [Description("Existing screen ID, or empty for a new screen.")] Guid? screenId, ScreenInput input) =>
        JsonSerializer.Serialize(store.SaveScreen(screenId, input), JsonOptions);

    [McpServerTool, Description("Read or update project-level orchestrator and default subagent model guidance. These values do not launch agents or validate provider availability.")]
    public static string SetProjectGuidance(BoardStore store, ProjectGuidance guidance) =>
        JsonSerializer.Serialize(store.SaveProjectGuidance(guidance), JsonOptions);

    [McpServerTool, Description("List all independent Context Board projects. Only the active project is returned by list_board and other board tools.")]
    public static string ListProjects(BoardStore store) => JsonSerializer.Serialize(store.ListProjects(), JsonOptions);

    [McpServerTool, Description("Switch the active project used by board, ticket, document, and context tools.")]
    public static string SwitchProject(BoardStore store, [Description("Project ID from list_projects.")] string projectId) =>
        JsonSerializer.Serialize(store.SwitchProject(projectId), JsonOptions);

    [McpServerTool, Description("Create and select an independent project. Template may be blank, app, or game; a template never changes another project.")]
    public static string CreateProject(BoardStore store, [Description("New project name.")] string name, [Description("Blank, app, or game.")] string? template = null) =>
        JsonSerializer.Serialize(store.CreateProject(name, template), JsonOptions);
}
