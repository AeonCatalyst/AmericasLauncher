# SPDX-License-Identifier: GPL-2.0-only
$ErrorActionPreference = 'Stop'
$projects = @(Get-ChildItem -Path "$PSScriptRoot/*/*.csproj" -File | Sort-Object FullName)
if (!$projects.Count) { throw "No test projects found in $PSScriptRoot" }

# Each test project is a console program. Run all of them so a single failure
# doesn't hide failures in other projects from the CI log.
$failed = @()
foreach ($project in $projects) {
    Write-Host "Running $($project.BaseName)"
    dotnet run --project $project.FullName -c Release --no-launch-profile
    if ($LASTEXITCODE -ne 0) { $failed += $project.BaseName }
}

if ($failed.Count) { throw "Failed checks: $($failed -join ', ')" }
Write-Host "Passed $($projects.Count) test projects."
