# How runners work

A runner can appear on several screens. One launcher window has one card per
runner, so selecting it from Home and selecting it in a list reach the same
state. Paths below start at [src/AmericasLauncher](../../src/AmericasLauncher/).

## Identity and registration

| Question | Where to look |
| --- | --- |
| Which ID goes in settings or a shortcut? | [RunnerIds](../../src/AmericasLauncher/Models/RunnerIds.cs) defines stable built-in IDs and reserved tokens. |
| Which name should a player see? | [BuiltInRunners](../../src/AmericasLauncher/Models/BuiltInRunners.cs) supplies titles. Use `card.Title` or `profile.DisplayName` to include custom names. |
| What can a runner do? | [RunnerDefinition](../../src/AmericasLauncher/Models/RunnerDefinition.cs) describes installation methods, capabilities, launch options and how to connect an existing copy. |
| Which picture does a card show? | [RunnerLogos](../../src/AmericasLauncher/Services/RunnerLogos.cs) finds the build on portwatch-vi.xyz by its repository, else by its title. A build without a picture there keeps its cut of the cover art. A new runner needs no extra step, unless PortWatch lists it under another repository and name: then add it to `PortwatchNames`. |
| Where does a card appear? | [RunnerRegistry](../../src/AmericasLauncher/Models/RunnerRegistry.cs) indexes profiles and cards and produces the lists for each entry point. |
| What can change at runtime? | [RunnerProfile](../../src/AmericasLauncher/Models/RunnerProfile.cs) carries configuration and health. [RunnerCard](../../src/AmericasLauncher/Models/RunnerCard.cs) exposes list state such as favourites. CNF and LMB cards have no profile. |

`Data/runners.json` supplies profile data such as repositories and build commands.
The file can contain user edits. A hand-added Git profile uses the fallback in
`GetProfileDefinition`. The built-in custom slots also support installing a
release. Dedicated downloads can have a profile created by the registry.

Use `FindCard` when resolving a saved ID. A missing card can mean that the player
removed a profile. Keep that selection empty. For a rule specific to a built-in,
compare its normalized definition ID. A profile loaded as `Vodka` retains that
spelling in `profile.Id` while `profile.Definition.Id` matches `RunnerIds.Vodka`.
`RunnerIdMigration.Run` handles legacy settings and shortcut arguments at startup.

```csharp
var usesExternalConsole = card.Definition.Supports(RunnerCapability.ExternalConsole);
var offersRelease = card.Definition.Offers(InstallationKind.GitHubRelease);
var isVodka = card.Definition.Id == RunnerIds.Vodka;
```

Each line answers a different question. Sharing an external console says nothing
about how a runner installs or which settings panel it needs.

## Installation, Play and updates

1. **Offer an installation.** The first entry in `InstallationMethods` drives the
   primary Install action and New Setup. Additional entries describe alternate
   ways to install the same profile.
2. **Choose the operation.** [MainWindow.RunnerInstallation.cs](../../src/AmericasLauncher/MainWindow.RunnerInstallation.cs)
   maps a profile and method to actions. A card click can open a menu. Setup must
   await preparation, and an update before Play must report whether launch can proceed.
3. **Resolve the active copy.** Use `RunnerService.InstallationMethodForUpdate`
   for a profile. A linked executable has no managed update. A custom slot can have
   a checkout and an active release side by side. Installing a release selects it.
   A successful source build switches back without deleting the release.
4. **Check a list.** [MainWindow.RunnerUpdates.cs](../../src/AmericasLauncher/MainWindow.RunnerUpdates.cs)
   takes a snapshot of installed cards on the requested page. `UpdateCheckFor`
   chooses the check for each card. Reordering favourites during a request must
   leave the original summary intact.

Vodka uses a published release. Vodka-RDNA builds from a channel or pinned source.
Dedicated downloads use [PageRunnerActions](../../src/AmericasLauncher/MainWindow.PageRunnerActions.cs)
to connect their install, status and process handlers to shared controls.
CNF and LMB have separate package and launch flows.

### Connecting an existing copy

Detection and import answer different questions. `DetectableExecutables` can
recognize Bogdy by `victory-amd.exe`. Its `ExistingInstallationKind.None` keeps
it out of `ImportTargets`. An executable link stores the selected file. A folder
install resolves its executable relative to the selected directory. Check both
discovery and import when changing a layout.

## Selection and background work

[RunnerSelectionState](../../src/AmericasLauncher/Services/RunnerSelectionState.cs)
tracks the visible card and the selection to restore. `MainWindow.RunnerView.cs`
updates the shared detail area. Use `_selection.Current` for actions available
to CNF or LMB as well as profiles. `SelectedProfile` can be null on a visible card.

Consider a Vodka-RDNA build that finishes after the player selects Vodka.

- Capture the profile and `_runnerLogs.WriterFor(profile.Id)` when the build starts.
  Late messages still belong to Vodka-RDNA, even if a slot is removed and reused.
- Update the original runner's state. Before rendering a result, check the selected
  card and whether the request still describes the same installation. See
  `CheckSourceChannelUpdatesAsync` for checks on the directory, URL and channel.
- `BindRunnerConsole` changes the log shown in the shared console. A running
  game's `SessionLogBox` stays bound to its session.

## Extending the catalog

- **Move a card.** Change its page in `RunnerRegistry.ListedDefinitions`. Verify
  both lists, favourites and per-page checks. Installation, Play, settings and log
  ownership should follow the card across pages.
- **Add a built-in.** Define the ID and title, register its definition and supply
  any required profile data. Review `QuickPlayCards`, `SteamCards`, existing
  installation support and shortcut options. These lists have different eligibility
  rules. For example, an added custom slot can appear in Steam and is excluded
  from Quick Play.
- **Change shared behavior.** Check the relevant capability, installation method
  or launch option. Keep runner-specific exceptions close to their owner.

Start with `tests/RunnerList` for registration and shortcuts, `tests/RunnerSelection`
and `tests/RunnerLogs` for navigation, and `tests/CustomOrigin` for the active copy.

[RunnerIdentity](../../tests/RunnerIdentity/Program.cs) checks direct comparisons
in launcher code. AL001 flags built-in IDs written as string literals. AL002 flags
runner names compared with a built-in title, including titles read directly from
the catalog. A custom runner can also be called Darner, so both
`card.Title == "Darner"` and `card.Title == BuiltInRunners.Darner.Title` can
select the wrong card. Use `card.Definition.Id == RunnerIds.Darner` for this
decision and `card.Title` for the label.
