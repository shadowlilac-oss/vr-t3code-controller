param(
    [string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path,
    [int]$MaxLinesPerFile = 850,
    [int]$MaxFilesPerFolder = 7
)

$ErrorActionPreference = "Stop"

$excludedDirs = @(".git", "bin", "obj", "artifacts", "publish", "TestResults", ".vs", ".idea")
$violations = [System.Collections.Generic.List[string]]::new()

function Test-IsExcludedPath([string]$fullPath) {
    $rel = $fullPath.Substring($RepoRoot.Length).TrimStart('\', '/')
    if ([string]::IsNullOrEmpty($rel)) { return $false }
    $segments = $rel -split '[\\/]'
    foreach ($seg in $segments) {
        if ($excludedDirs -contains $seg) { return $true }
    }
    return $false
}

$allDirs = @([System.IO.DirectoryInfo]::new($RepoRoot)) + (
    Get-ChildItem -Path $RepoRoot -Directory -Recurse -Force |
    Where-Object { -not (Test-IsExcludedPath $_.FullName) }
)

foreach ($dir in $allDirs) {
    $files = @(Get-ChildItem -Path $dir.FullName -File -Force | Where-Object { $_.Name -ne ".DS_Store" })
    if ($files.Count -gt $MaxFilesPerFolder) {
        $relDir = $dir.FullName.Substring($RepoRoot.Length).TrimStart('\', '/')
        if ([string]::IsNullOrEmpty($relDir)) { $relDir = "." }
        $violations.Add("FOLDER FILE LIMIT EXCEEDED ($($files.Count) > $MaxFilesPerFolder): $relDir")
    }

    foreach ($file in $files) {
        if ($file.Extension -in @(".dll", ".exe", ".png", ".ico", ".zip", ".pdb")) { continue }
        $lineCount = (Get-Content -Path $file.FullName).Count
        if ($lineCount -gt $MaxLinesPerFile) {
            $relFile = $file.FullName.Substring($RepoRoot.Length).TrimStart('\', '/')
            $violations.Add("FILE LOC LIMIT EXCEEDED ($lineCount > $MaxLinesPerFile): $relFile")
        }
    }
}

if ($violations.Count -gt 0) {
    Write-Error ("Architecture gate failed:`n" + ($violations -join "`n"))
    exit 1
}

Write-Output "Architecture gate passed: all folders <= $MaxFilesPerFolder files, all files <= $MaxLinesPerFile LOC."
