#!/usr/bin/env pwsh
# Native AOT smoke for the managed PDF engine (Pragmatic.Documents.Pdf): publishes the sample with PublishAot=true, runs
# the native binary, and asserts a document renders, the same bytes twice, and its pages are counted, split and merged;
# that a PDF/A-3b file is opened, filled, signed and read back through Pragmatic.Pdf (#992), and its page drawn to pixels,
# annotations included, to PNG and as thumbnails (#994); with no trim or AOT warning in the publish and no native PDF
# library next to the binary (#851).
# Requires the platform native toolchain (on Windows: a VS C++ workload / Developer environment).
$ErrorActionPreference = 'Stop'
# The target this run publishes on (#931): the gate sets PragmaticAotSmokeTarget for its net11.0 pass, MSBuild reads it as a property.
$smokeTarget = if ($env:PragmaticAotSmokeTarget) { $env:PragmaticAotSmokeTarget } else { 'net10.0' }

# The ILC link step shells out to vswhere to find the MSVC linker; see publish-and-smoke.ps1.
if ($IsWindows -or $env:OS -eq 'Windows_NT') {
    if (-not (Get-Command vswhere -ErrorAction SilentlyContinue)) {
        $installer = 'C:\Program Files (x86)\Microsoft Visual Studio\Installer'
        if (Test-Path (Join-Path $installer 'vswhere.exe')) { $env:PATH = "$installer;$env:PATH" }
    }
}

$proj = Join-Path $PSScriptRoot 'Pragmatic.Aot.Pdf/Pragmatic.Aot.Pdf.csproj'
$rid = if ($IsWindows -or $env:OS -eq 'Windows_NT') { 'win-x64' } elseif ($IsMacOS) { 'osx-x64' } else { 'linux-x64' }

Write-Host "Publishing $proj for $rid (Native AOT)..."
# The warnings below are read from the publish's output, and an up-to-date publish prints none: the sample's own Release output goes
# first, so ILC runs every time and the count is a measurement, not an absence (publish-and-smoke-host.ps1).
foreach ($dir in @('obj/Release', 'bin/Release')) {
    $path = Join-Path $PSScriptRoot "Pragmatic.Aot.Pdf/$dir"
    if (Test-Path $path) { Remove-Item -Recurse -Force $path }
}
# IL2026/IL3050 as errors: the engine needs no unreferenced or dynamic code, and a warning here would be the first sign
# it started to. Keeps the referenced projects' committed lock files untouched (publish-and-smoke.ps1).
$publish = dotnet publish $proj -c Release -r $rid -warnaserror:IL2026,IL3050 -p:PragmaticAotSmokeRestore=true 2>&1
$published = $LASTEXITCODE
$publish | ForEach-Object { Write-Host $_ }
if ($published -ne 0) { throw "AOT publish failed" }
if (-not ($publish | Where-Object { "$_" -match 'Generating native code' })) { throw "ILC did not run: the warning count would measure nothing" }

# Every trim and AOT warning of the publish (IL2xxx, IL3xxx), each counted once: none. The packaged fonts are read from
# the assembly's resources, which trimming must keep.
$warnings = @($publish | Where-Object { "$_" -match 'warning IL[23]\d{3}' } | Sort-Object -Unique)
Write-Host "Trim/AOT warnings in the publish: $($warnings.Count)"
if ($warnings.Count -gt 0) {
    $warnings | ForEach-Object { Write-Host $_ }
    throw "AOT PDF smoke FAILED: $($warnings.Count) trim/AOT warnings"
}

$exeName = if ($rid -like 'win-*') { 'Pragmatic.Aot.Pdf.exe' } else { 'Pragmatic.Aot.Pdf' }
$exe = Get-ChildItem -Recurse -Path (Join-Path $PSScriptRoot 'Pragmatic.Aot.Pdf/bin') -Filter $exeName |
    Where-Object { $_.FullName -match 'publish' -and $_.FullName -match "[\\/]$smokeTarget[\\/]" } | Select-Object -First 1
if (-not $exe) { throw "Native binary not found" }

# Nothing native beside the binary but the binary itself: a native PDF library under any name would show here.
$native = @(Get-ChildItem -Path $exe.DirectoryName -File | Where-Object { $_.Name -match 'pdf' -and $_.Extension -in '.dll', '.so', '.dylib' })
if ($native.Count -gt 0) {
    $native | ForEach-Object { Write-Host $_.FullName }
    throw "AOT PDF smoke FAILED: a native PDF library was published"
}

Write-Host "Running $($exe.FullName)..."
# Joined: on an array of lines -notmatch returns the lines that do not match, which is truthy whenever there is more than one.
$output = (& $exe.FullName 2>&1) -join "`n"
Write-Host $output
if ($LASTEXITCODE -ne 0 -or $output -notmatch 'AOT-PDF-OK') {
    throw "AOT PDF smoke FAILED (exit $LASTEXITCODE): $output"
}
Write-Host "AOT PDF smoke PASSED."
