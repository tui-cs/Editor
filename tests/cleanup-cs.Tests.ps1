# Run with pwsh -NoProfile -File tests/cleanup-cs.Tests.ps1. No SDK or Pester required.
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repo = Split-Path $PSScriptRoot
$hook = Join-Path $repo '.claude/hooks/cleanup-cs.ps1'
$calls = [Collections.Generic.List[object]]::new()
$failAt = ''

# Shadow dotnet only in this script and its child scopes. Keep argument boundaries intact.
function dotnet {
    $calls.Add($args)
    if ($args[0] -eq $failAt) {
        $global:LASTEXITCODE = 17
        'simulated tool diagnostic'
        return
    }
    $global:LASTEXITCODE = 0
}

function Assert-Equal ($expected, $actual, $context) {
    if ($expected -cne $actual) {
        throw "$context — expected [$expected], got [$actual]"
    }
}

function Assert-Paths ([string[]] $expected, [string[]] $actual, $context) {
    Assert-Equal (($expected | Sort-Object) -join '|') (($actual | Sort-Object) -join '|') $context
}

# Borrow the existing history so renames and deletions have a real index and HEAD.
$temp = [IO.Directory]::CreateTempSubdirectory('editor-cleanup-')
Push-Location
try {
    git clone --quiet --no-local --depth 1 -- $repo $temp.FullName
    Set-Location -LiteralPath $temp.FullName
    & $hook
    Assert-Equal 0 $calls.Count 'Clean checkout'

    $src = 'src/Terminal.Gui.Editor'
    foreach ($folder in 'third_party', "$src/Document", "$src/Extensions", "$src/Folding",
        "$src/Highlighting", "$src/Indentation", "$src/Search", "$src/Utils") {
        New-Item -ItemType Directory -Force -Path $folder | Out-Null
        Set-Content "$folder/Excluded.cs" '// lifted folder'
    }
    Set-Content "$src/Adapted.cs" '// Adapted for Terminal.Gui from AvaloniaEdit test'
    Set-Content 'Unrelated.md' 'Not C#'
    git rm --quiet -- "$src/Editor.Drawing.cs"
    & $hook
    Assert-Equal 0 $calls.Count 'Only deleted, excluded or unrelated files'

    $staged = "$src/Editor.Commands.cs"
    $unstaged = "$src/Editor.Selection.cs"
    $renamed = "$src/Renamed File.cs"
    $untracked = 'New Folder/Another File.cs'
    Add-Content $staged "// staged`n" -NoNewline
    git add -- $staged
    Add-Content $unstaged '// unstaged'
    git mv -- "$src/Editor.FileIO.cs" $renamed
    New-Item -ItemType Directory -Path 'New Folder' | Out-Null
    Set-Content $untracked '// untracked'
    $expected = @($staged, $unstaged, $renamed, $untracked)

    & $hook
    Assert-Equal 3 $calls.Count 'Tool invocation count'
    Assert-Equal 'tool restore' ($calls[0][0..1] -join ' ') 'Restore'
    $format = $calls[1]
    Assert-Equal 'format' $format[0] 'First formatter'
    $include = [array]::IndexOf($format, '--include')
    if ($include -lt 0) { throw 'Missing dotnet format --include' }
    Assert-Paths $expected $format[($include + 1)..($format.Length - 1)] 'dotnet format paths'

    $jb = $calls[2]
    Assert-Equal 'jb cleanupcode' ($jb[0..1] -join ' ') 'Second formatter'
    $filters = @($jb -like '--include=*')
    Assert-Equal 1 $filters.Count 'ReSharper must receive one include filter'
    Assert-Paths $expected ($filters[0].Substring('--include='.Length) -split ';') 'ReSharper paths'

    foreach ($failAt in 'tool', 'format', 'jb') {
        $calls.Clear()
        try {
            & $hook
            throw "Ignored failure in dotnet $failAt"
        } catch {
            if ($_.Exception.Message -notlike "*dotnet $failAt failed (exit 17)*simulated tool diagnostic*") { throw }
        }
        Assert-Equal $failAt $calls[-1][0] 'Stop on first failure'
    }
} finally {
    Pop-Location
    # Git objects are read-only on Windows. Only remove the directory created above.
    if ($temp.Parent.FullName -ne [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -or
        $temp.Name -notlike 'editor-cleanup-*') { throw "Unexpected test directory: $temp" }
    Remove-Item -LiteralPath $temp.FullName -Recurse -Force
}
Write-Host 'Cleanup hook regression tests passed.'
# GitHub Actions forwards LASTEXITCODE, including the last simulated failure.
exit 0
