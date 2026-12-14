# Shared saves integration

Sharing starts off. The launcher backend supports one shared game title and a selected group of runners. The UI owns the switch, selection and confirmation. The launcher data folder holds both the shared progress and a record of the selected runners, so no second preference flag is needed.

## Connect the control

Call these methods from the main window's dispatcher. Both return tasks. Folder copying, verification and switching run on a worker thread.

```csharp
var status = await GetSharedSavesAsync();
```

| Value | How to use it |
| --- | --- |
| `status.Enabled` | Use this as the switch state. |
| `status.NeedsRecovery` | Show the affected paths and offer to finish turning sharing off. A foreign link or occupied folder needs attention before retrying. |
| `status.Runners` | Each choice has a stable `Runner.Id`, display `Runner.Name`, exact `Runner.Folder`, game `Runner.Title` and private `Personal` save summary. Show `Problem` for unavailable choices. `Included` and `PreviouslyIncluded` distinguish current and previous selections. |
| `status.StartedFrom` | The runner whose save was first copied. A null value means setup is needed. |
| `status.Slots` | Show the slot's `Save.Title`, `Save.Container`, `Save.Version`, `Save.Progress`, `Save.SavedAtUtc` and `WrittenBy?.Name`. Use `WrittenBy?.Id` for comparisons. A null writer means the origin is unknown. New shared backups expose the same fields in `SaveBackupStore.Entry.SharedSlots`. |
| `status.Folder` | The location of the shared saves, including when sharing is off. |

For first use, let the player pick at least two available runners with the same title ID. One must supply the starting save and have `Personal.HasSaves`. Show the runner names, progress and exact paths before confirming. Pass the selected records from the status snapshot back unchanged.

```csharp
// selected contains the chosen SharedSaves.Runner records, including startingRunner.
await SetSharedSavesEnabledAsync(true, selected, startingRunner);

// Turn off and put each original folder back.
await SetSharedSavesEnabledAsync(false);

// Resume the existing shared progress with the previous group.
await SetSharedSavesEnabledAsync(true);

// Or resume with a newly confirmed selection while sharing is off.
await SetSharedSavesEnabledAsync(true, selected);
```

Disable repeat clicks while awaiting the change. On failure, show the error and reload status. Re-read status after a switch or game exit. A stale folder selection, active game, concurrent operation or changed link can prevent a switch. Never send a new starting runner when resuming.

## What changes on disk

- The first switch copies and verifies the entire selected `saves` folder under `Paths.Root/shared-saves/saves`. It preserves the games' version directories as written. It does not merge profiles or convert save formats. Only select runners that can read the same game saves.
- Each selected runner's own `saves` directory is renamed to `saves.before-sharing` beside it. A local Windows directory junction takes its place. Settings, mods and caches remain separate. Existing links, overlapping paths and occupied original names are refused.
- Turning off removes only the launcher's own links and restores the original directories. Shared progress stays available for the next session. A switch interrupted by a crash can be finished by calling the off method again. Keep the shared folder and its record together. Turn off before moving the launcher or a participating runner.
- The launcher records the runner that wrote each changed slot during a tracked game session. Unchanged slots retain their original labels. Sandbar and Bogdy use one VIctory folder, but their tracked writes carry individual runner IDs. MiniXS is available for sharing and stays out of the ordinary Save Backup and Restore lists.
- Custom profiles (`custom`, `custom2`, `custom3`) can use `%LOCALAPPDATA%\victory` without a tracked session or lock. Avoid running them alongside a shared game. Saves made by these profiles or outside the launcher may have an unknown writer.
- Restore, Auto Save installation and Re-Save skip or refuse shared destinations. Backups read the shared folder once. The shared folder and private originals remain protected from storage cleanup.

Run `dotnet run --project tests/SharedSaves -c Release` on Windows for the isolated filesystem checks.
