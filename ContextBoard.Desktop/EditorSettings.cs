using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace ContextBoard.Desktop;

public sealed record EditorSettings(string Mode, string? Executable)
{
    public static EditorSettings Default => new("vscode", null);
}

public sealed class EditorService
{
    private readonly string settingsFile;
    public EditorService(string dataDirectory) => settingsFile = Path.Combine(dataDirectory, "editor-settings.json");

    public EditorSettings Load()
    {
        if (!File.Exists(settingsFile)) return EditorSettings.Default;
        var settings = JsonSerializer.Deserialize<EditorSettings>(File.ReadAllText(settingsFile))
            ?? throw new InvalidDataException("The editor settings file is empty.");
        if (settings.Mode is not ("vscode" or "system" or "custom"))
            throw new InvalidDataException("Unknown editor setting.");
        return settings;
    }

    public void Save(EditorSettings settings)
    {
        Validate(settings);
        var temporary = settingsFile + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, settingsFile, true);
    }

    private static void Validate(EditorSettings settings)
    {
        if (settings.Mode is not ("vscode" or "system" or "custom"))
            throw new InvalidDataException("Unknown editor setting.");
        if (settings.Mode == "custom" && (string.IsNullOrWhiteSpace(settings.Executable) || !Path.IsPathFullyQualified(settings.Executable) || !File.Exists(settings.Executable)))
            throw new ArgumentException("Choose an existing editor executable.");
    }

    public void Open(string path)
    {
        var settings = Load();
        Validate(settings);
        if (settings.Mode == "system")
        {
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
            return;
        }
        var executable = settings.Mode == "custom" ? settings.Executable! : FindVsCode();
        var start = new ProcessStartInfo { FileName = executable, UseShellExecute = false };
        start.ArgumentList.Add(path);
        Process.Start(start);
    }

    private static string FindVsCode()
    {
        using var user = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\Code.exe");
        using var machine = Registry.LocalMachine.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\Code.exe");
        var candidates = new[]
        {
            user?.GetValue(null) as string,
            machine?.GetValue(null) as string,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Microsoft VS Code", "Code.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft VS Code", "Code.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft VS Code", "Code.exe")
        };
        return candidates.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x) && File.Exists(x))
            ?? throw new FileNotFoundException("VS Code was not found. Install it or choose another editor in Settings.");
    }
}
