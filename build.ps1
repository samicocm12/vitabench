# Builds Vitabench.exe (window) and vitabench-cli.exe (command line) with the C#
# compiler that comes with Windows: nothing to install. SPDX-License-Identifier: MIT
#
#   .\build.ps1            the two programs; with VitaSDK, the plugin and the example too
#   .\build.ps1 -Release   the same, then vitabench.zip, ready to be given away
#
# The plugin (vitabench.suprx) and the example need VitaSDK (VITASDK set), cmake, and
# ninja or make.
param([switch]$Release)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (!(Test-Path $csc)) { throw ".NET Framework 4 compiler not found: $csc" }
$sources = Get-ChildItem "$here\app\*.cs" | ForEach-Object FullName
$libraries = 'System.Core', 'System.Windows.Forms', 'System.Drawing', 'System.IO.Compression', 'System.Web.Extensions' | ForEach-Object { "/r:$_.dll" }
foreach ($t in @('winexe', 'Vitabench.exe'), @('exe', 'vitabench-cli.exe')) {
    & $csc /nologo /optimize /codepage:65001 "/target:$($t[0])" "/out:$here\$($t[1])" $libraries $sources
    if ($LASTEXITCODE) { throw "Build failed: $($t[1])" }
}

if ($env:VITASDK -and (Get-Command cmake -ErrorAction SilentlyContinue)) {
    $with = if (Get-Command ninja -ErrorAction SilentlyContinue) { 'Ninja' } else { 'Unix Makefiles' }
    foreach ($t in @('layer', 'vitabench.suprx', $here), @('examples\hello-bench', 'hello_bench.vpk', "$here\examples\hello-bench")) {
        $out = Join-Path $env:TEMP ('vitabench-' + (Split-Path $t[0] -Leaf)) # outside: VitaSDK's tools fail when the build path has a space
        if ($out.Contains(' ')) { throw "Build $($t[0]) by hand in a folder without a space" }
        $made = & cmake -G $with -S "$here\$($t[0])" -B $out
        if ($LASTEXITCODE) { $made; throw "$($t[0]) could not be configured" }
        $made = & cmake --build $out
        if ($LASTEXITCODE) { $made; throw "$($t[0]) could not be built" }
        Copy-Item "$out\$($t[1])" $t[2]
    }
} else { Write-Warning 'VitaSDK or cmake not found: vitabench.suprx and the example were not built. Take them from a release.' }

if ($Release) {
    foreach ($f in 'vitabench.suprx', 'examples\hello-bench\hello_bench.vpk') { if (!(Test-Path "$here\$f")) { throw "$f is missing" } }
    $files = 'Vitabench.exe', 'vitabench-cli.exe', 'vitabench.suprx', 'README.md', 'README.fr.md', 'LICENSE', 'settings.example.ini', 'docs', 'profiles', 'layer', 'examples', 'tools' | ForEach-Object { "$here\$_" }
    Compress-Archive -Path $files -DestinationPath "$here\vitabench.zip" -Force
}
