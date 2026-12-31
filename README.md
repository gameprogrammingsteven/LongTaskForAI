# Context Board

A Windows-first, local Kanban board for AI-oriented tickets. Group work under a **Current Objective**, move it through To do, In progress, Done, and Blocked, and choose a post-task verification level for each ticket. Link Markdown, external files and folders, and web references to provide context. There are no sprints or story points.

The native desktop app uses LiteDB directly; an optional local server provides HTTP and MCP access to the same board. The desktop app does not require the server or a browser.

## Projects and templates

The app supports multiple independent projects. Each project has its own LiteDB board, Markdown context, external links, objectives, tickets, subagents, and project guidance. Use the project selector at the top of the desktop window to switch boards. **New project** opens a thumbnail-style template chooser: Blank project, App project, or Game project. Choosing a template creates a new project; it never replaces or modifies the current project.

Existing single-board data is automatically migrated into a project named **Default project** the first time the updated app starts. Project data is stored below `%LOCALAPPDATA%\ContextBoard\projects`; do not delete that directory when updating.

## Prerequisites

- Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (or a newer SDK able to build .NET 10).
- For the Visual Studio workflow, a version of Visual Studio with .NET 10 support and the **.NET desktop development** and **ASP.NET and web development** workloads.
- An internet connection for the initial NuGet restore.

## Run the Windows app

Open `TicketsWithAISystems.slnx` in Visual Studio, set **ContextBoard.Desktop** as the startup project, and run it. Alternatively, from the solution directory in PowerShell:

```powershell
dotnet run --project .\ContextBoard.Desktop\ContextBoard.Desktop.csproj
```

This opens a native Windows desktop window; it does not start a web server or require a browser. The app uses LiteDB directly. The first build restores the NuGet packages. A framework-dependent publish requires the .NET 10 Windows Desktop and ASP.NET Core runtimes on the target machine.

1. Create a current objective, then create tickets under it. Edit an objective by selecting it in the filter and choosing **Edit objective**. On an empty board, **Templates** offers app and game starter objectives and tickets; applying a template never replaces existing work.
2. The left panel lists global and selected-objective context and lets you order objectives with **Move up** and **Move down**. Higher objectives suggest priority, but dependencies, blockers and practical constraints can justify another order. Double-click context items to open them.
3. Open **Context documents**, choose the overall app or an objective, and use **Import Markdown** to copy a file from disk into that scope. Alternatively, link an external file or folder without copying it. Select a file and choose **Edit / open selected** to open it in your configured editor; folders open in Windows Explorer.
4. Use the gear in the upper-right to choose an editor. The default is VS Code; you can choose Windows' default file association or browse for a specific executable. If VS Code is not found, install it or choose another editor. Settings are saved in the board data directory.
5. Set each ticket's **Post-task verify** to None, Only check basic functionality if possible, or Write tests/TDD. Optionally select documents or external links from other scopes in the ticket editor.
6. Near the bottom of the left panel, use **Manage subagents** to enter project subagent names, one per line. Choose one or **None** in each ticket. Names must be unique ignoring case, at most 128 characters, and cannot be `None`; selection matches the configured name exactly. Clear or reassign tickets before removing or renaming a name.
7. Use the ticket's **Context** button to inspect or copy the complete JSON payload. Change its status with the dropdown on the card.

The subagent choice is a request to the consuming AI harness, not an automatic launch or a check that the named agent exists. The harness decides whether delegation is available and appropriate.

Screen/page context is separate from objectives. Create screen folders through the screen API/MCP operations, then place Markdown in `context\screens\<screen-id>`. Screen documents are available for explicit ticket linking but are not automatically included in ticket context. This keeps objectives useful for non-screen work such as sales or future product planning.

The desktop context window accepts dropped files, folders, and HTTP/HTTPS URLs. Drops create links; they do not copy or move the source. Linked folders are listed before files and web links. Folder links expose nested Markdown to ticket context, so only drop folders intended for agent access.

## Context and persistence

The desktop app and server default to `%LOCALAPPDATA%\ContextBoard`. `board.db` stores objectives, tickets, statuses, verification preferences, and explicit document links. Markdown files live in `context\app` and `context\objectives\<objective-id>`. Back up the entire directory while both app and server are stopped. Set the environment variable `Board__DataDirectory` to the same **absolute path** for both processes to use another location. The desktop status bar displays its active data directory.

Keep board data outside the repository. The ignore rules cover the former `TicketsWithAISystems\Data` directory and database files, but do not protect Markdown or other data in an arbitrary custom directory inside the repository. Before publishing, review all files to be committed for private context, credentials, and machine-specific settings.

**Upgrading from the earlier browser-only version:** its default data directory was `TicketsWithAISystems\Data` in this solution. If you have existing data there, close the app and server and copy the entire directory's contents to `%LOCALAPPDATA%\ContextBoard` before running the new version. Do not overwrite an existing board; back up both locations first. Alternatively, set `Board__DataDirectory` to the absolute path of the old directory for both processes. Data is not migrated automatically.

Every complete ticket context contains the ticket, its objective, all managed Markdown in the overall-app and objective folders, and any additional selected documents. External links in those scopes are also included automatically; links in another scope can be selected on a ticket. The `externalLinks` field identifies the applicable external files and folders, including empty folders. The `documents` field contains the latest contents: an individually linked text file, or all `.md` files recursively inside a linked folder. Non-Markdown files inside a folder are not included. Duplicate files are included once. This same complete payload is returned over MCP.

Add HTTP or HTTPS web references with **Project links**, in an objective editor, or in a ticket editor (one URL per line). The payload includes project URLs in `projectWebLinks` and objective and ticket URLs in their respective `webLinks` fields. URLs are references only: the app does not fetch their contents. Limit linked documents and folders to the context agents need, because all global and current-objective documents are included automatically.

External files are not copied, so their contents and availability can change; back them up separately. A missing, inaccessible, binary, or invalid text file causes context retrieval to fail instead of silently omitting it. Symbolic links and junctions in linked folders are rejected. External context is limited to 1,000 files, 2 MiB per file, and 10 MiB total per ticket. Folder links can expose all nested Markdown to MCP clients, so link only folders you intend agents to read. Imported Markdown filenames must start with a letter or digit and use only letters, digits, spaces, dots, underscores or hyphens, ending in `.md`.

## Optional local server and MCP

To expose the board to MCP clients, start the separate server from the solution directory:

```powershell
dotnet run --project .\TicketsWithAISystems\TicketsWithAISystems.csproj
```

The server can run alongside the desktop app and uses the same default data directory. Use **Refresh** in the desktop app to pick up server-side changes. This is a single-user app; avoid editing the same ticket or Markdown document in both places simultaneously. The server retains its optional browser UI at <http://localhost:5280>.

- `GET /api/board` lists objectives, tickets, and project `subagents`. `PUT /api/subagents` replaces the catalog with a JSON array of names.
- `GET /api/projects` lists projects. `PUT /api/projects/<project-id>` switches the server's active project. `POST /api/projects` with `{ "name": "My app", "template": "app" }` creates and selects a new independent project. Template values are `app`, `game`, or omitted for blank.
- `GET /api/guidance` and `PUT /api/guidance` read and update the optional orchestrator and default subagent model guidance. These values are metadata for the consuming harness; they do not launch agents, validate providers, or contain credentials.
- `GET /api/screens`, `POST /api/screens`, `PUT /api/screens/<screen-id>`, and `DELETE /api/screens/<screen-id>` manage screen/page context entities. Screen documents must still be explicitly linked to tickets.
- `POST /api/external-links` accepts `{ "scope": "app", "path": "...", "isDirectory": false }` for an absolute file/folder or HTTP/HTTPS URL. `GET /api/external-links` lists the resulting links.
- `GET /api/tickets/<ticket-id>/context` returns a ticket and its complete context as JSON. Its `subagent` is the chosen name, or an empty string for None.
- The streamable HTTP MCP endpoint is `http://localhost:5280/mcp`. Configure an MCP client for that URL while the server is running. `list_board` returns objectives and tickets in suggested priority order and describes when to deviate. `get_ticket_context` returns the complete context and web references. `set_ticket_status` moves a ticket to `todo`, `in-progress`, `done`, or `blocked`.

In the context payload, verification values are `none` (no post-task verification), `basic` (only check basic functionality if possible), and `tests` (write tests/TDD). These are instructions for an agent, not an automatic test runner or a guarantee that an agent will comply.

The current source workflow is development-oriented. A future packaging phase will add a versioned Windows installer and an overwriteable application folder. Until then, keep `%LOCALAPPDATA%\ContextBoard` or an explicit `Board__DataDirectory` location separate from the build output; replacing binaries must not replace that data directory.

This is a local, single-user application without authentication. It restricts requests to loopback connections and local host names and rejects cross-origin browser requests. Do not expose it on a network or treat it as a multi-user service. Ticket and Markdown contents are user-supplied context; agents must treat them according to their own trust and approval policies.

## Build from source

From the solution directory on Windows:

```powershell
dotnet build .\TicketsWithAISystems.slnx
```

The solution contains `ContextBoard.Desktop` (WPF) and `TicketsWithAISystems` (shared board storage and optional HTTP/MCP server). The build restores the declared NuGet dependencies when necessary.

## Publish a replaceable Windows release

The repository includes `scripts\Publish-Windows.ps1` to publish both executables into one folder without placing board data there:

```powershell
.\scripts\Publish-Windows.ps1
```

For a self-contained release that includes the .NET runtime:

```powershell
.\scripts\Publish-Windows.ps1 -Mode self-contained
```

A Windows installer script is provided at `installer\ContextBoard.iss` for Inno Setup 6. Run the publish script first, then compile the `.iss` file with `ISCC.exe`. The installer places application files under Program Files and deliberately leaves `%LOCALAPPDATA%\ContextBoard` untouched during upgrades and uninstall. This script and the publish folder are the current packaging path; signing can be added for release distribution.
