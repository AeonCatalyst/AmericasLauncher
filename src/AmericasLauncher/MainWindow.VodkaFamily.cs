// SPDX-License-Identifier: GPL-2.0-only
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>
/// The Vodka family on the Larp Based page: Vodka (NVIDIA) and Vodka-RDNA (AMD Radeon) are two cards with the same
/// launcher panel. Which one the panel shows is _vodkaFamilyId; the warning under the card follows it.
/// </summary>
public partial class MainWindow
{
    /// <summary>The Vodka family card the panel shows: "vodka" or "vodka-rdna".</summary>
    private string _vodkaFamilyId = "vodka";

    private const string VodkaRdnaFirstLaunchText =
        "First launch only: Vodka-RDNA compiles shaders on your AMD card. It can take about 10 to 25 minutes, and loads are slow, so don't close it. " +
        "Press A (or Enter) at the start screen. If the game closes during the first start, start it again: what was compiled is kept, and later starts take under a minute. " +
        "If the card resets during the first start, start it again. Keep your AMD Adrenalin driver up to date. Use FSR: the DLSS options need an NVIDIA card.";

    /// <summary>Vodka-RDNA's warning in the first-launch note; Vodka's own text is kept (in Tag) and shown again for Vodka.</summary>
    private void ApplyVodkaFamilyTexts()
    {
        if (CnfFirstLaunchText == null) return;
        CnfFirstLaunchText.Tag ??= CnfFirstLaunchText.Text;
        CnfFirstLaunchText.Text = _vodkaFamilyId == "vodka-rdna"
            ? Localizer.T(VodkaRdnaFirstLaunchText)
            : (string)CnfFirstLaunchText.Tag;
    }
}
