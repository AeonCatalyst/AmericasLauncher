// SPDX-License-Identifier: GPL-2.0-only
namespace AmericasLauncher.Models;

// Normalize IDs for comparisons and dictionary keys. Keep the original string on RunnerProfile
// so saving a custom entry from runners.json preserves its spelling. New profiles can supply
// their own IDs without adding a constant here.
internal readonly record struct RunnerId
{
    public string Value { get; }

    public RunnerId(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value.ToLowerInvariant();
    }

    public static readonly RunnerId Vodka = new("vodka");
    public static readonly RunnerId VodkaRdna = new("vodka-rdna");
    public static readonly RunnerId Kovak = new("kovak");
    public static readonly RunnerId Bogdy = new("victory-bogdy");
    public static readonly RunnerId Darner = new("darner");
    public static readonly RunnerId FoxHound = new("foxhound");
    public static readonly RunnerId ReVictory = new("revictory");
    public static readonly RunnerId MiniXs = new("minixs");
    public static readonly RunnerId Lmb = new("lmb");
    public override string ToString() => Value;
}

// These names match the sidebar. Quick Play on Home can open a card on either page.
internal enum RunnerPage { LaunchGame, OtherRunners }
internal enum CnfRunner { Original, Community, Amd, Gimzzy }

internal enum InstallationKind
{
    GitSource,        // Build from the profile's Git branch, e.g. SandBar.
    ChannelSource,    // Build the selected channel or pinned tag, e.g. Vodka-RDNA.
    GitHubRelease,    // Install a published binary without building the source.
    BogdyPackage,
    DedicatedRelease,  // Darner, FoxHound, ReVIctory and MiniXS own their install dialogs.
    CnfPackage,
    LmbPackage
}

internal static class InstallationMethods
{
    public static bool RequiresBuild(this InstallationKind method) =>
        method is InstallationKind.GitSource or InstallationKind.ChannelSource;
}

[Flags]
internal enum RunnerCapability
{
    None = 0,
    VodkaSettings = 1,
    ProPreset = 2,           // Adds PS5 Pro to the Series S / Series X switch.
    ShaderReplacement = 4,
    ExternalConsole = 8,
    SharedQuickSetup = 16,   // Uses the common Install and Save dialog on Home.
    FirstLaunchNotice = 32,  // Dismissible warning on the runner card.
    DirectRuntime = 64,      // Resolve runtime files from this profile's executable folder.
    ConsolePicker = 128,     // Bogdy shares the switch but has its own settings dialog.
    ConsoleArgument = 256,   // Pass the Series S/X choice to the game through --console.
    FirstInstallPresets = 512,
    RequiresD3D12 = 1024,    // Ensure the Agility SDK is present before starting the game.
    VodkaBuildTools = 2048,  // Use the MSVC and shader compiler requirements of the Vodka sources.
    NvidiaProfile = 4096     // The runner implements the nvprofile command.
}

// Launch arguments and environment variables follow the executable's option format.
// Build tools and post-build steps are independent of these command-line conventions.
internal enum LaunchOptionFormat { Default, Larp, Kovak }

/// <summary>
/// Describes one runner independently of what is installed on this machine. The order of
/// InstallationMethods matters. The first method drives the main Install button and New Setup.
/// A custom slot also offers Install Release. After the player chooses it, Play and Update
/// follow the release, while the main button still builds from source.
/// </summary>
internal sealed class RunnerDefinition
{
    public RunnerId Id { get; }
    public RunnerPage Page { get; }

    public LaunchOptionFormat LaunchOptions { get; }
    public string? EnvironmentPrefix => LaunchOptions switch
    {
        LaunchOptionFormat.Larp => "LARP_",
        LaunchOptionFormat.Kovak => "KOVAK_",
        _ => null
    };
    public CnfRunner? Cnf { get; }
    public IReadOnlyList<InstallationKind> InstallationMethods { get; }
    public InstallationKind DefaultInstallationMethod => InstallationMethods[0];
    private readonly RunnerCapability _capabilities;

    public RunnerDefinition(RunnerId id, RunnerPage page, InstallationKind[] methods,
        RunnerCapability capabilities = RunnerCapability.None, CnfRunner? cnf = null,
        LaunchOptionFormat launchOptions = LaunchOptionFormat.Default)
    {
        if (methods.Length == 0 || methods.Distinct().Count() != methods.Length)
            throw new ArgumentException("Expected one or more distinct installation methods.", nameof(methods));
        Id = id;
        Page = page;
        LaunchOptions = launchOptions;
        Cnf = cnf;
        InstallationMethods = Array.AsReadOnly(methods.ToArray());
        _capabilities = capabilities;
    }

    public bool Supports(RunnerCapability capability) => (_capabilities & capability) == capability;
    public bool Offers(InstallationKind method) => InstallationMethods.Contains(method);
}
