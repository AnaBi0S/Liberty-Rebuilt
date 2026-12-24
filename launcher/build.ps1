# Builds LibertyRebuilt.exe with the C# compiler of Windows (.NET Framework 4.8). Nothing to install.
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$exe = "$(Split-Path $here)\LibertyRebuilt.exe"
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$references = 'System.dll', 'System.Core.dll', 'System.Xaml.dll', 'Microsoft.CSharp.dll', 'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll',
  'System.Web.Extensions.dll', 'WPF\WindowsBase.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll' | ForEach-Object { "/r:$net\$_" }
$languages = Get-ChildItem "$here\lang\*.txt" | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
$sources = Get-ChildItem "$here\src\*.cs" | ForEach-Object { $_.FullName }
& "$net\csc.exe" /nologo /utf8output /codepage:65001 /target:winexe /platform:x64 /optimize+ "/out:$exe" `
  "/win32icon:$here\launcher.ico" "/win32manifest:$here\launcher.manifest" "/resource:$here\src\Theme.xaml,Theme.xaml" $languages $references $sources
if ($LASTEXITCODE) { throw "csc: $LASTEXITCODE" }

# Every text needs a translation, and every translation a text. Sizes and names are the same in all languages.
$program = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe))
$code = $sources | ForEach-Object { [IO.File]::ReadAllText($_) }
$same = '^[\d×x—= ]+$|^(FXAA|Vulkan|Direct3D 12|English|Deutsch|Français|Español|Italiano)$'
$texts = [regex]::Matches($code -join "`n", 'L\.T\("((?:[^"\\]|\\.)*)"') | ForEach-Object { [regex]::Unescape($_.Groups[1].Value) }
$texts = @($texts) + $program.GetType('LibertyRebuilt.Catalog')::Texts() + (New-Object LibertyRebuilt.Installer | ForEach-Object { $_.Steps } | ForEach-Object { $_.Title; $_.Detail }) | Select-Object -Unique
foreach ($file in Get-ChildItem "$here\lang\*.txt") {
  $words = $program.GetType('LibertyRebuilt.L')::Read($file.BaseName)
  $texts | Where-Object { -not $words.ContainsKey($_) -and $_ -notmatch $same } | ForEach-Object { Write-Warning "$($file.Name): no translation of '$_'" }
  $words.Keys | Where-Object { $texts -cnotcontains $_ } | ForEach-Object { Write-Warning "$($file.Name): unused '$_'" }
}
Get-Item $exe
