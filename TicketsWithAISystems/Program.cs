using System.Net;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<BoardStore>();
builder.Services.AddMcpServer()
    .WithHttpTransport(options => options.Stateless = true)
    .WithToolsFromAssembly();

var app = builder.Build();

app.Use(async (context, next) =>
{
    if (context.Connection.RemoteIpAddress is { } ip && !IPAddress.IsLoopback(ip))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }

    var origin = context.Request.Headers.Origin.ToString();
    if (!string.IsNullOrEmpty(origin) &&
        (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
         !string.Equals(uri.Scheme, context.Request.Scheme, StringComparison.OrdinalIgnoreCase) ||
         !string.Equals(uri.Authority, context.Request.Host.Value, StringComparison.OrdinalIgnoreCase)))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }

    try
    {
        await next();
    }
    catch (ArgumentException ex)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new { error = ex.Message });
    }
    catch (KeyNotFoundException ex)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        await context.Response.WriteAsJsonAsync(new { error = ex.Message });
    }
});

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/api/board", (BoardStore store) => store.GetBoard());
app.MapPost("/api/objectives", (ObjectiveInput input, BoardStore store) => store.SaveObjective(null, input));
app.MapPut("/api/objectives/{id:guid}", (Guid id, ObjectiveInput input, BoardStore store) => store.SaveObjective(id, input));
app.MapPut("/api/objectives/order", (Guid[] ids, BoardStore store) => { store.ReorderObjectives(ids); return store.GetBoard(); });
app.MapPut("/api/project-links", (string[] links, BoardStore store) => store.SaveProjectLinks(links));
app.MapPut("/api/subagents", (string[] names, BoardStore store) => store.SaveSubagents(names));
app.MapPost("/api/templates/{name}", (string name, BoardStore store) => store.ApplyTemplate(name));
app.MapPost("/api/tickets", (TicketInput input, BoardStore store) => store.SaveTicket(null, input));
app.MapPut("/api/tickets/{id:guid}", (Guid id, TicketInput input, BoardStore store) => store.SaveTicket(id, input));
app.MapPut("/api/tickets/{id:guid}/status", (Guid id, StatusInput input, BoardStore store) => store.SetTicketStatus(id, input.Status));
app.MapDelete("/api/tickets/{id:guid}", (Guid id, BoardStore store) => { store.DeleteTicket(id); return Results.NoContent(); });
app.MapGet("/api/documents", (BoardStore store) => store.ListDocuments());
app.MapGet("/api/external-links", (BoardStore store) => store.ListExternalLinks());
app.MapGet("/api/documents/content", (string path, BoardStore store) => store.ReadDocument(path));
app.MapPost("/api/documents/content", (DocumentInput input, BoardStore store) => store.SaveDocument(input, true));
app.MapPut("/api/documents/content", (DocumentInput input, BoardStore store) => store.SaveDocument(input, false));
app.MapGet("/api/tickets/{id:guid}/context", (Guid id, BoardStore store) => store.GetTicketContext(id));
app.MapMcp("/mcp");
app.Run();
