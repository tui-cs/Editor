# Format changed C# files only. Leave staging to the caller.
$ErrorActionPreference = 'Stop'
$repo = & git rev-parse --show-toplevel 2>$null
if (-not $repo) { throw 'Cannot locate repository root.' }
Set-Location $repo

$liftedPrefixes = @(
    'src/Terminal.Gui.Editor/Document/',
    'src/Terminal.Gui.Editor/Extensions/',
    'src/Terminal.Gui.Editor/Folding/',
    'src/Terminal.Gui.Editor/Highlighting/',
    'src/Terminal.Gui.Editor/Indentation/',
    'src/Terminal.Gui.Editor/Search/',
    'src/Terminal.Gui.Editor/Utils/'
)

function Test-IsLiftedPath ([string] $path) {
    $normalized = $path -replace '\\', '/'
    if ($normalized -like 'third_party/*') { return $true }

    foreach ($prefix in $liftedPrefixes) {
        if ($normalized.StartsWith($prefix, [StringComparison]::Ordinal)) {
            return $true
        }
    }

    return $false
}

function Invoke-EditorCleanupTool ([string[]] $Arguments) {
    $output = & dotnet @Arguments 2>&1
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments[0]) failed (exit $LASTEXITCODE).`n$($output -join [Environment]::NewLine)"
    }
}

# Include staged, unstaged and untracked paths. Treat renames as delete + add.
# -z keeps spaces and non-ASCII names literal instead of Git-quoting them.
$paths = & git status --porcelain=v1 -z --no-renames --untracked-files=all -- '*.cs'
if ($LASTEXITCODE -ne 0) { throw 'Cannot list changed C# files.' }
if (!$paths) { exit 0 }

$changed = @(
    foreach ($entry in ($paths -split "`0")) {
        if (!$entry) { continue }
        $path = $entry.Substring(3)
        if ((Test-IsLiftedPath $path) -or -not (Test-Path -LiteralPath $path -PathType Leaf)) { continue }
        if (Select-String -LiteralPath $path -SimpleMatch '// Adapted for Terminal.Gui from AvaloniaEdit' -Quiet) { continue }
        if ($path -match '[;*?"]') { throw "Cannot safely include path in ReSharper cleanup: $path" }
        $path
    }
)
if (!$changed.Count) { exit 0 }

$before = @{}
foreach ($path in $changed) { $before[$path] = (Get-FileHash -LiteralPath $path).Hash }

Invoke-EditorCleanupTool @('tool', 'restore', '--tool-manifest', '.config/dotnet-tools.json')
Invoke-EditorCleanupTool (@('format', 'Terminal.Gui.Editor.slnx', '--no-restore', '--include') + $changed)

# ReSharper 2026.1.1 silently uses only the last repeated --include.
# Pass a single filter, preserving spaces within each path.
$filter = '--include=' + ($changed -join ';')
Invoke-EditorCleanupTool @('jb', 'cleanupcode', 'Terminal.Gui.Editor.slnx', '--profile=TG.Editor Full Cleanup', $filter, '--no-build')

foreach ($path in $changed) {
    if ((Get-FileHash -LiteralPath $path).Hash -ne $before[$path]) {
        Write-Host "Formatted $path"
    }
}
exit 0
