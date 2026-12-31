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
}
