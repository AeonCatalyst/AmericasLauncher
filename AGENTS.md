# Working on Americas Launcher

Read [CONTRIBUTING.md](CONTRIBUTING.md) for the contribution workflow. The launcher is a
Windows WPF application targeting .NET 8. Application paths below are relative to
`src/AmericasLauncher/`.

## Making changes

- Trace the entry points that share the behavior. An action on a runner card may also
  run from Home, a shortcut or Steam. Keep each entry point's existing options.
- For runner changes, read [the runner guide](docs/architecture/runners.md). Use
  `RunnerRegistry` for lookups and `RunnerDefinition` for supported behavior.
  Compare a specific built-in via `profile.Definition.Id == RunnerIds.Vodka`.
  Preserve the profile's stored ID in paths and settings.
- Keep decisions in application state. Button captions, translated strings, icons
  and progress animations are presentation. Derive them from the same state as the
  click handler.
- Capture the operation's owner and log before awaiting work. Check that the view
  still represents that owner before updating shared controls. A cleanup or refresh
  in `finally` can erase the failure message the player needs.
- Return failure details with the operation that produced them. Concurrent requests
  can overwrite a shared “last error” flag.
- Check ownership before moving or deleting files. A linked executable, a shared save
  folder and a launcher-managed install have different owners. Preserve recovery
  paths and test failures with disposable data.
- Use English for user-facing text and the existing `Services/Localizer.*.cs`
  tables for translations. Preserve placeholders, line breaks and surrounding spaces.

## Verification

Run the same checks as the build workflow from the repository root on Windows
with the .NET 8 SDK, Git and PowerShell 7.

```powershell
dotnet build src/AmericasLauncher -c Release
pwsh -NoProfile -File tests/run-checks.ps1
```

- For a focused run, use `dotnet run --project tests/RunnerList -c Release`.
  Each `tests/<name>/*.csproj` is a console program. A failed check must exit nonzero.
- Use a temporary directory for each writable location, including release markers,
  caches and data folders outside the source checkout. Stub downloads and builds.
- Exercise affected UI flows when possible. Report what you ran, what you could
  not verify and any changes to player data or English-only text.
