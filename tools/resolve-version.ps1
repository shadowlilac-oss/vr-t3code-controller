param(
    [string]$ExplicitTag = "",
    [string]$BumpOverride = "auto"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Write-OutputPair([string]$Key, [string]$Value) {
    if ($env:GITHUB_OUTPUT) {
        "$Key=$Value" | Out-File -FilePath $env:GITHUB_OUTPUT -Append -Encoding utf8
    }
    Write-Host "$Key=$Value"
}

if (-not [string]::IsNullOrWhiteSpace($ExplicitTag)) {
    $normalized = $ExplicitTag.Trim()
    if (-not $normalized.StartsWith("v")) {
        $normalized = "v$normalized"
    }
    $ver = $normalized.TrimStart("v")
    $existing = git tag --list $normalized
    Write-OutputPair "tag" $normalized
    Write-OutputPair "version" $ver
    Write-OutputPair "should_release" "true"
    Write-OutputPair "create_tag" ($(if ($existing) { "false" } else { "true" }))
    exit 0
}

$headTags = @(git tag --points-at HEAD --list "v[0-9]*.[0-9]*.[0-9]*" --sort=-v:refname)
if ($headTags.Count -gt 0 -and -not [string]::IsNullOrWhiteSpace($headTags[0])) {
    $headTag = $headTags[0].Trim()
    $headVer = $headTag.TrimStart("v")
    if ($env:GITHUB_REF_TYPE -eq "tag") {
        Write-OutputPair "tag" $headTag
        Write-OutputPair "version" $headVer
        Write-OutputPair "should_release" "true"
        Write-OutputPair "create_tag" "false"
        exit 0
    }

    Write-OutputPair "tag" $headTag
    Write-OutputPair "version" $headVer
    Write-OutputPair "should_release" "false"
    Write-OutputPair "create_tag" "false"
    exit 0
}

$headMessage = (git log -1 --pretty=%B) -join "`n"
if ($headMessage -match '\[skip release\]') {
    Write-OutputPair "tag" "v0.0.0-dev"
    Write-OutputPair "version" "0.0.0"
    Write-OutputPair "should_release" "false"
    Write-OutputPair "create_tag" "false"
    exit 0
}

$latestTags = @(git tag --merged HEAD --list "v[0-9]*.[0-9]*.[0-9]*" --sort=-v:refname)
if ($latestTags.Count -eq 0 -or [string]::IsNullOrWhiteSpace($latestTags[0])) {
    Write-OutputPair "tag" "v0.1.0"
    Write-OutputPair "version" "0.1.0"
    Write-OutputPair "should_release" "true"
    Write-OutputPair "create_tag" "true"
    exit 0
}

$lastTag = $latestTags[0].Trim()
if ($lastTag -notmatch '^v(\d+)\.(\d+)\.(\d+)$') {
    throw "Latest tag '$lastTag' does not match vMAJOR.MINOR.PATCH"
}

[int]$major = $Matches[1]
[int]$minor = $Matches[2]
[int]$patch = $Matches[3]

$bump = $BumpOverride.Trim().ToLowerInvariant()
if ($bump -eq "auto") {
    $commits = @(git log "$lastTag..HEAD" --pretty=format:"%s%n%b")
    $joined = $commits -join "`n"
    if ($joined -match '(?m)(^BREAKING CHANGE:|^[a-z]+(\([^)]+\))?!:)') {
        $bump = if ($major -eq 0) { "minor" } else { "major" }
    } elseif ($joined -match '(?m)^feat(\([^)]+\))?:') {
        $bump = "minor"
    } else {
        $bump = "patch"
    }
}

switch ($bump) {
    "major" { $major++; $minor = 0; $patch = 0 }
    "minor" { $minor++; $patch = 0 }
    default { $patch++ }
}

$nextVer = "$major.$minor.$patch"
$nextTag = "v$nextVer"

Write-OutputPair "tag" $nextTag
Write-OutputPair "version" $nextVer
Write-OutputPair "should_release" "true"
Write-OutputPair "create_tag" "true"
