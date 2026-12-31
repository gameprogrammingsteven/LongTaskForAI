param(
	[string]$Output = (Join-Path $PSScriptRoot '..\artifacts\windows'),
	[ValidateSet('framework-dependent', 'self-contained')]
	[string]$Mode = 'framework-dependent'
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$desktop = Join-Path $root 'ContextBoard.Desktop\ContextBoard.Desktop.csproj'
$server = Join-Path $root 'TicketsWithAISystems\TicketsWithAISystems.csproj'
$output = [IO.Path]::GetFullPath($Output)

if (Test-Path $output) { Remove-Item $output -Recurse -Force }
New-Item $output -ItemType Directory -Force | Out-Null

$runtime = if ($Mode -eq 'self-contained') { '--self-contained', 'true' } else { '--self-contained', 'false' }
$desktopOut = Join-Path $output 'desktop'
$serverOut = Join-Path $output 'server'

dotnet publish $desktop -c Release -r win-x64 -o $desktopOut @runtime
if ($LASTEXITCODE -ne 0) { throw 'Desktop publish failed.' }
dotnet publish $server -c Release -r win-x64 -o $serverOut @runtime
if ($LASTEXITCODE -ne 0) { throw 'Server publish failed.' }

@'
Context Board Windows release

Run desktop\ContextBoard.Desktop.exe for the native app.
Run server\TicketsWithAISystems.exe to expose the optional HTTP/MCP server.

User data is not stored in this release folder. The default data location is
%LOCALAPPDATA%\ContextBoard. To replace an existing release, stop both processes,
replace the contents of this folder, and start the desired executable again.
'@ | Set-Content (Join-Path $output 'README.txt')

Write-Host "Published Context Board to $output"
