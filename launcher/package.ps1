# Builds the launcher and packs a release: out\LibertyRebuilt-<version>.zip and out\notes.md.
# The launcher accepts only the files listed here (see Updater.cs), so nothing of the game can get in.
param([Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$source = [IO.File]::ReadAllText("$PSScriptRoot\src\App.cs")
if (-not $source.Contains("AssemblyVersion(`"$Version.0`")")) { throw "AssemblyVersion in App.cs is not $Version" }

# The section of this version in CHANGELOG.md becomes the text of the release.
$log = [IO.File]::ReadAllText("$root\CHANGELOG.md").Replace("`r`n", "`n")
$notes = [regex]::Match($log, "(?ms)^## $([regex]::Escape($Version))[^\n]*\n(.*?)(?=^## |\z)")
if (-not $notes.Success) { throw "CHANGELOG.md has no section $Version" }

& "$PSScriptRoot\build.ps1" | Out-Null
$out = "$root\out"
New-Item -ItemType Directory $out -Force | Out-Null
[IO.File]::WriteAllText("$out\notes.md", $notes.Groups[1].Value.Trim() + "`n")

$files = @('LibertyRebuilt.exe', 'LICENSE', 'README.md', 'README.ru.md', 'CHANGELOG.md') + @(
  Get-ChildItem "$root\launcher", "$root\project" -Recurse -File | ForEach-Object { $_.FullName.Substring($root.Length + 1) } |
    Where-Object { $_ -notlike 'project\generated\*' -and $_ -notlike 'project\out\*' })
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$zip = "$out\LibertyRebuilt-$Version.zip"
if (Test-Path $zip) { Remove-Item -LiteralPath $zip }
$archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
try {
  foreach ($file in $files) {
    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, "$root\$file", $file.Replace('\', '/'), 'Optimal')
  }
}
finally { $archive.Dispose() }
"$($files.Count) files, $((Get-Item $zip).Length) bytes, sha256 $((Get-FileHash $zip).Hash.ToLower())"
