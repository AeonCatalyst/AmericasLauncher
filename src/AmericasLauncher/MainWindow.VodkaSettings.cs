// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>
/// Vodka's Game Settings window: the output resolution (passed to vodka.exe) and the game's own graphics settings,
/// which the game keeps in 7952987A\settings.ini under its active data folder.
/// </summary>
public partial class MainWindow
{
    private static readonly (string Tag, string Label)[] VodkaResolutions =
    [
        ("default", "Default"),
        ("ultrawide", "Ultrawide (native)"),
        ("2560x1080", "2560x1080"),
        ("3440x1440", "3440x1440"),
        ("3840x1600", "3840x1600"),
        ("3840x2160", "3840x2160"),
        ("2560x1440", "2560x1440"),
        ("1920x1080", "1920x1080"),
        ("1664x936", "1664x936"),
        ("1280x720", "1280x720"),
        ("3840x2400", "3840x2400"),
        ("2560x1600", "2560x1600"),
        ("1920x1200", "1920x1200"),
        ("1680x1050", "1680x1050"),
        ("1280x800", "1280x800"),
    ];

    private sealed record GameSetting(string Key, string Label, string[] Values);

    // The keys and values of settings.ini's [picture] section (the values are the file's own words).
    private static readonly GameSetting[] GameSettings =
    [
        new("display_mode", "Window mode", ["default", "borderless", "windowed"]),
        new("upscaler", "Upscaler", ["default", "off", "dlss", "fsr", "xess"]),
        new("upscaler_mode", "Upscaler mode", ["default", "native", "ultra quality", "quality", "balanced", "performance", "ultra performance"]),
        new("frame_generation", "Frame generation", ["default", "off", "2x", "3x", "4x"]),
        new("frame_generator", "Frame generator", ["default", "dlss", "fsr", "xess"]),
        new("frame_rate", "Frame-rate cap", ["default", "20", "30", "40", "60"]),
        new("hdr", "HDR10", ["default", "off", "on"]),
        new("reflex", "NVIDIA Reflex", ["default", "off", "on", "boost"]),
        new("texture_detail", "Texture detail", ["default", "full", "1 level down", "2 levels down"]),
        new("draw_scale", "Draw distance", ["default", "20%", "30%", "40%", "50%", "60%", "70%", "80%", "90%", "100%", "125%", "150%"]),
        new("crowd_density", "Crowd density", ["default", "0%", "10%", "25%", "40%", "50%", "65%", "75%", "85%", "100%", "125%", "150%"]),
        new("traffic_density", "Traffic density", ["default", "0%", "10%", "25%", "40%", "50%", "65%", "75%", "85%", "100%", "125%", "150%"]),
        new("motion_blur", "Motion blur", ["default", "off", "on"]),
        new("depth_of_field", "Depth of field", ["default", "off", "on"]),
        new("vignette", "Vignette", ["default", "off", "on"]),
        new("upscaler_sharpening", "Upscaler sharpening", ["default", "off", "0.1", "0.2", "0.3", "0.4", "0.5", "0.6", "0.7", "0.8", "0.9", "1"]),
        new("upscaler_sharpener", "DLSS sharpener", ["default", "rcas", "cas"]),
        new("ray_reconstruction", "Ray Reconstruction", ["default", "off", "on"]),
        new("neural_rendering", "Neural Rendering (DLSS 5)", ["default", "off", "on"]),
        new("neural_rendering_scale", "Neural Rendering resolution", ["default", "100%", "75%", "50%", "25%"]),
        new("frame_warp", "Reflex 2 Frame Warp", ["default", "off", "on"]),
        new("frame_warp_reach", "Frame Warp reach", ["default", "1.0", "1.5", "1.9", "2.5", "3.0", "4.0"]),
        new("first_person", "First-person view", ["default", "off", "on"]),
        new("first_person_fov", "First-person FOV", ["default", "70", "71", "72", "73", "74", "75", "76", "77", "78", "79", "80", "81", "82", "83", "84", "85", "86", "87", "88", "89", "90", "91", "92", "93", "94", "95", "96", "97", "98", "99", "100", "101", "102", "103", "104", "105", "106", "107", "108", "109", "110", "111", "112", "113", "114", "115", "116", "117", "118", "119", "120"]),
        new("aim_vignette", "Aim and speed vignette", ["default", "off", "on"]),
        new("dark_edges", "Dark screen edges", ["default", "off", "on"]),
        new("heat_haze", "Heat haze", ["default", "off", "on"]),
        new("scaling_mode", "Render scale (title's)", ["default", "1/1", "1/2", "2/3", "3/4", "4/5", "5/6", "7/8", "9/10", "11/12", "14/15", "29/30"]),
        new("taa", "Temporal anti-aliasing", ["default", "0", "1", "2"]),
        new("motion_blur_limit", "Motion blur limit", ["default", "4", "8", "12", "16", "24", "32"]),
        new("motion_blur_scale", "Motion blur scale", ["default", "0.25", "0.5", "0.75", "1", "1.5", "2"]),
        new("gamma", "Gamma", ["default", "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12", "13", "14", "15", "16", "17", "18", "19", "20", "21", "22", "23", "24", "25", "26", "27", "28", "29", "30"]),
        new("sync_interval", "Sync interval", ["default", "1", "2", "3", "4"]),
        new("panel_scale", "Performance overlay size", ["default", "75%", "100%", "125%", "150%", "200%"]),
    ];

    // Do not fall back to a stale settings file if the selected data folder has no settings yet.
    private string? VodkaGameSettingsPath => VodkaSettingsFile(SelectedProfile is { } s && s.Supports(RunnerCapability.VodkaSettings) ? s : null);

    private static string? ReadGameValue(string text, string key)
    {
        var m = Regex.Match(text, $@"(?m)^\s*{Regex.Escape(key)}\s*=\s*([^\r\n]*?)\s*$");
        return m.Success ? m.Groups[1].Value : null;
    }

    // A running Vodka session already holds the save lock. Outside a session, acquire
    // it before rechecking the path so an update cannot swap the folder during a write.
    private void WriteWithVodkaLease(RunnerProfile? profile, string path, Func<bool> confirmed, Action write)
    {
        bool vodka = profile?.Definition.Id == RunnerIds.Vodka;
        using var lease = vodka && !_sharedGames.ContainsKey(RunnerIds.Vodka) ? _sharedSaves.BeginPrivateMutation() : null;
        if (!confirmed()) throw new IOException("The selected Vodka settings file changed.");
        if (vodka)
        {
            if (VodkaReleaseSwap.IsPending(RunnerService.VodkaReleaseDir))
                throw new IOException("Finish the interrupted Vodka update before writing settings.");
            lease?.VerifyTarget(path);
        }
        write();
    }

    /// <summary>Changes one key's value and keeps the file's comments and other lines.</summary>
    private static void WriteGameValue(string path, string key, string value)
    {
        var text = File.ReadAllText(path);
        var pattern = $@"(?m)^(\s*{Regex.Escape(key)}\s*=\s*)[^\r\n]*";
        var updated = Regex.IsMatch(text, pattern)
            ? Regex.Replace(text, pattern, m => m.Groups[1].Value + value)
            : text + Environment.NewLine + key + " = " + value + Environment.NewLine;
        if (updated != text) File.WriteAllText(path, updated);
    }

    private void VodkaGameSettings_Click(object sender, RoutedEventArgs e)
    {
        Opened("vodkasettings");   // the New badge beside the button goes away once it is opened
        var profile = SelectedProfile is { } selected && selected.Supports(RunnerCapability.VodkaSettings) ? selected : RuntimeVodkaProfile();
        // The settings dialog can outlive the card that opened it. Keep the resolution
        // and log attached to the same profile as the settings file.
        var settingsKey = profile?.Definition.Id ?? RunnerIds.Vodka;
        var log = _runnerLogs.WriterFor(settingsKey);
        var redirected = RedirectedVodkaRoot(profile);
        var path = VodkaGameSettingsPath;
        if (path == null)
        {
            LocBox.Show("Could not determine the Vodka data folder. Check LARP_DATA_DIR in Launch Options.",
                "Game Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!File.Exists(path))
        {
            LocBox.Show(
                "The game has not created its settings file yet. Start the game once (Launch Game), then open Game Settings again.",
                "Game Settings", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var text = File.ReadAllText(path);
        var ready = false;

        var stack = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        stack.Children.Add(Txt("Display (settings.ini)", 13, "Text.Heading"));
        stack.Children.Add(Txt("Changes are saved at once. The game reads most of them while it runs.", 12, "Text.Secondary"));
        var graphics = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        graphics.Children.Add(Txt("Graphics (settings.ini)", 13, "Text.Heading"));
        graphics.Children.Add(Txt("Changes are saved at once. The game reads most of them while it runs.", 12, "Text.Secondary"));
        var dualSense = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        dualSense.Children.Add(Txt("DualSense (settings.ini)", 13, "Text.Heading"));
        dualSense.Children.Add(Txt("Changes are saved at once. The game reads most of them while it runs.", 12, "Text.Secondary"));
        var advanced = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        advanced.Children.Add(Txt("Advanced (settings.ini)", 13, "Text.Heading"));
        advanced.Children.Add(Txt("Changes are saved at once. The game reads most of them while it runs.", 12, "Text.Secondary"));

        if (SelectedProfile is { } vodkaProfile && vodkaProfile.Supports(RunnerCapability.VodkaSettings))
        {
            // Skip intro is the last toggle; the two budget fields follow it, and Resolution comes after them.
            AddVodkaToggles(stack, vodkaProfile);
            AddVodkaBudgetFields(stack, vodkaProfile);
        }

        // The resolution sits right after Window mode.
        void AddResolution()
        {
            stack.Children.Add(Txt("Resolution", 13, "Text.Body"));
            var resolution = new ComboBox { Style = (Style)FindResource("ModernComboBox"), Margin = new Thickness(0, 4, 0, 10) };
            foreach (var (tag, label) in VodkaResolutions) resolution.Items.Add(new ComboBoxItem { Content = label, Tag = tag });
            var savedResolution = _config.Resolution.GetValueOrDefault(settingsKey, "default");
            resolution.SelectedItem = resolution.Items.Cast<ComboBoxItem>()
                .FirstOrDefault(i => string.Equals(i.Tag as string, savedResolution, StringComparison.OrdinalIgnoreCase))
                ?? resolution.Items[0];
            resolution.SelectionChanged += (_, _) =>
            {
                if (!ready || resolution.SelectedItem is not ComboBoxItem item || item.Tag is not string value) return;
                if (_config.Resolution.GetValueOrDefault(settingsKey, "default") == value) return;
                _config.Resolution[settingsKey] = value;
                _configService.Save(_config);
                log($"Resolution: {(value == "default" ? "the game's saved setting" : value)}. It applies from the next launch.");
            };
            stack.Children.Add(resolution);
        }

        // Vodka writes the same annotated settings.ini as the other larp-based runners ("; Values: ..." above each key):
        // when it does, its own options and choices are shown. The list above is kept for a file without annotations.
        // Its resolution is left out: the launcher's Resolution above is passed at launch (LARP_RESOLUTION) and wins over it.
        // Each tab shows the settings of its F10 menu page. A setting the file does not list is not shown.
        var annotated = CnfIni.Rows(text).Where(r => r.Setting != null && r.Key != "resolution"
                && (VodkaDisplayKeys.Contains(r.Key) || VodkaGraphicsKeys.Contains(r.Key)
                    || VodkaDualSenseKeys.Contains(r.Key) || VodkaAdvancedKeys.Contains(r.Key)))
            .GroupBy(r => (r.Section, r.Key)).Select(g => g.Last()).ToList();
        bool Confirmed() => string.Equals(path, VodkaGameSettingsPath, StringComparison.OrdinalIgnoreCase)
            && string.Equals(redirected, RedirectedVodkaRoot(profile), StringComparison.OrdinalIgnoreCase);
        if (annotated.Count > 0)
        {
            if (!annotated.Any(r => r.Key == "display_mode")) AddResolution();
            foreach (var row in annotated)
            {
                var target = VodkaDualSenseKeys.Contains(row.Key) ? dualSense
                    : VodkaGraphicsKeys.Contains(row.Key) ? graphics
                    : VodkaAdvancedKeys.Contains(row.Key) ? advanced
                    : stack;
                var setting = row.Setting!;
                var (section, key, stored) = (row.Section, row.Key, row.Value);
                bool Save(string value)
                {
                    try
                    {
                        WriteWithVodkaLease(profile, path, Confirmed, () => CnfIni.Save(path, section, key, value, stored));
                        stored = value;
                        return true;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                    {
                        log($"Game settings: {ex.Message}");
                        return false;
                    }
                }
                target.Children.Add(Txt(setting.Label, 13, "Text.Body"));
                if (setting.FreeForm)
                {
                    // A value of the user's own, such as a folder: typed, then applied.
                    var line = new DockPanel { Margin = new Thickness(0, 4, 0, 10), ToolTip = setting.Hint };
                    var apply = new Button { Content = "Apply", Style = (Style)FindResource("SecondaryButton"), Margin = new Thickness(6, 0, 0, 0) };
                    DockPanel.SetDock(apply, Dock.Right);
                    var field = new TextBox { Text = stored, VerticalContentAlignment = VerticalAlignment.Center };
                    apply.Click += (_, _) =>
                    {
                        var value = field.Text.Trim();
                        if (value.Length == 0) value = "default";
                        if (value != stored && !Save(value)) field.Text = stored;
                    };
                    line.Children.Add(apply);
                    line.Children.Add(field);
                    target.Children.Add(line);
                    continue;
                }
                var box = new ComboBox { Style = (Style)FindResource("ModernComboBox"), Margin = new Thickness(0, 4, 0, 10), ToolTip = setting.Hint };
                foreach (var (value, label) in setting.Values) box.Items.Add(new ComboBoxItem { Content = label, Tag = value });
                ComboBoxItem Item(string value) => box.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == value)
                    ?? (ComboBoxItem)box.Items[box.Items.Add(new ComboBoxItem { Content = value, Tag = value })]!;
                box.SelectedItem = Item(stored);
                box.SelectionChanged += (_, _) =>
                {
                    if (!ready || box.SelectedItem is not ComboBoxItem { Tag: string value } || value == stored) return;
                    if (!Save(value)) box.SelectedItem = Item(stored);
                };
                target.Children.Add(box);
                if (key == "display_mode") AddResolution();
            }
        }
        else foreach (var setting in GameSettings)
        {
            var current = ReadGameValue(text, setting.Key) ?? "default";
            var box = new ComboBox { Style = (Style)FindResource("ModernComboBox"), Margin = new Thickness(0, 4, 0, 10) };
            foreach (var v in setting.Values) box.Items.Add(v);
            if (!setting.Values.Contains(current)) box.Items.Add(current);
            box.SelectedItem = current;
            box.SelectionChanged += (_, _) =>
            {
                if (!ready || box.SelectedItem is not string value) return;
                try { WriteWithVodkaLease(profile, path, Confirmed, () => WriteGameValue(path, setting.Key, value)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log($"Game settings: {ex.Message}"); }
            };
            stack.Children.Add(Txt(setting.Label, 13, "Text.Body"));
            stack.Children.Add(box);
            if (setting.Key == "display_mode") AddResolution();
        }

        // Controls: the mouse and keyboard keys in bindings.ini, the file truekeys also edits beside vodka.exe.
        var controls = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        controls.Children.Add(Txt("Controls (bindings.ini)", 13, "Text.Heading"));
        var bindingsPath = VodkaBindingsPath();
        if (bindingsPath == null || !File.Exists(bindingsPath))
        {
            controls.Children.Add(Txt("bindings.ini was not found. Start Vodka once, then open Game Settings again.", 12, "Text.Secondary"));
        }
        else
        {
            controls.Children.Add(Txt("Changes are saved at once. The game reads them when it is restarted or on its live hotkeys.", 12, "Text.Secondary"));
            foreach (var control in VodkaControls)
                AddVodkaControlRow(controls, bindingsPath, control, log, () => ready);
        }

        var displayTab = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var controlsTab = new ScrollViewer { Content = controls, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var dualSenseTab = new ScrollViewer { Content = dualSense, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var graphicsTab = new ScrollViewer { Content = graphics, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var advancedTab = new ScrollViewer { Content = advanced, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var body = new ContentControl { Content = displayTab };
        var tabBar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        var tabButtons = new List<(Button Button, UIElement Page)>();
        void AddTab(string title, UIElement page)
        {
            var tab = new Button { Content = title, Style = (Style)FindResource("SecondaryButton"), Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(14, 6, 14, 6) };
            tab.Click += (_, _) =>
            {
                body.Content = page;
                foreach (var (button, _) in tabButtons)
                    button.Style = (Style)FindResource(button == tab ? "PatriotBlueButton" : "SecondaryButton");
            };
            tabButtons.Add((tab, page));
            tabBar.Children.Add(tab);
        }
        AddTab("Display", displayTab);
        AddTab("Graphics", graphicsTab);
        AddTab("Controls", controlsTab);
        AddTab("DualSense", dualSenseTab);
        AddTab("Advanced", advancedTab);
        tabButtons[0].Button.Style = (Style)FindResource("PatriotBlueButton");
        var tabs = new DockPanel();
        DockPanel.SetDock(tabBar, Dock.Top);
        tabs.Children.Add(tabBar);
        tabs.Children.Add(body);

        var win = NewDialog("Game Settings", 760, 620);
        var close = new Button { Content = "Close", Style = (Style)FindResource("SecondaryButton"),
            Padding = new Thickness(18, 8, 18, 8), IsDefault = true, IsCancel = true };
        close.Click += (_, _) => win.Close();
        win.Content = DialogLayout(tabs, close);
        win.Loaded += (_, _) => { ready = true; close.Focus(); };
        win.ShowDialog();
    }

    /// <summary>One Controls row. Kind: "bool" (0/1), "choice" (Choices) or "number" (typed, then applied).</summary>
    private sealed record VodkaControl(string Key, string Label, string Hint, string Kind, string Stock,
        (string Value, string Label)[] Choices, string[] Aliases, double Min = 0, double Max = 0);

    private static readonly (string, string)[] OnOff = [("0", "Off"), ("1", "On")];

    /// <summary>settings.ini keys on the F10 menu's Display tab (Screen, Brightness and HDR, Camera, Overlays).</summary>
    private static readonly HashSet<string> VodkaDisplayKeys =
    [
        "display_mode", "frame_rate", "gamma", "hdr", "hdr_peak_brightness", "hdr_brightness", "hdr_black_level", "hdr_paper_white",
        "first_person", "first_person_fov", "menu_key", "first_person_key", "perf_overlay", "panel_scale", "panel_key",
        "panel_position", "menu_scale", "overlay_opacity", "perf_alerts",
    ];

    /// <summary>settings.ini keys on the F10 menu's Graphics tab (Image quality, Smoothness and response, Detail, Effects, Experimental).</summary>
    private static readonly HashSet<string> VodkaGraphicsKeys =
    [
        "upscaler", "upscaler_mode", "upscaler_sharpening", "upscaler_sharpener", "ray_reconstruction", "raw_reflections",
        "frame_generation", "frame_generator", "reflex", "frame_warp", "frame_pacing",
        "texture_detail", "texture_sharpness", "anisotropic_filtering", "full_reflections", "draw_scale", "crowd_density", "traffic_density",
        "motion_blur", "depth_of_field", "color_filter", "vignette", "aim_vignette", "dark_edges", "heat_haze", "rain_fix",
        "neural_rendering", "neural_rendering_scale", "neural_rendering_passes", "neural_rendering_style", "neural_rendering_strength",
        "neural_rendering_detail", "neural_rendering_local_tone", "neural_rendering_skin_detail", "neural_rendering_auto_mask",
        "neural_rendering_preset",
    ];

    /// <summary>settings.ini keys on the F10 menu's Advanced tab (Rendering, Shadows and ray tracing, Lighting and fog, Water and reflections, Textures and distance, World).</summary>
    private static readonly HashSet<string> VodkaAdvancedKeys =
    [
        "scaling_mode", "taa", "motion_blur_limit", "motion_blur_scale", "frame_warp_reach", "sync_interval",
        "directional_shadow_quality", "local_shadow_quality", "rt_directional_shadows", "rt_local_shadows", "rt_lod_light_shadows",
        "rt_dynamic_shadows", "bvh_quality", "directional_screen_space_shadow_quality", "world_height_shadow_quality",
        "shadow_alpha_shadow_quality", "shadow_alpha_tinted_shadows", "shadow_grass_shadows", "shadow_long_shadows",
        "shadow_particle_shadows", "shadow_soft_shadows",
        "global_illumination_quality", "volumetrics_quality", "lighting_quality", "volumetrics_lighting_quality",
        "volumetrics_raymarch_resolution_unclamped", "alpha_transmission", "subsurface_scatter_quality",
        "lens_flares_screen_res_div_exponent", "timecycle_quality",
        "water_quality", "reflection_quality", "mirror_quality", "water_lighting_quality", "water_reflection_res_x",
        "water_reflection_res_y", "water_reflection_ssr", "water_simulation_quality", "water_surface_wave_sim_quality",
        "water_tessellation_quality", "ssro_sample_count",
        "grass_lod", "lod_scale", "tex_lod_scale_global", "tex_lod_scale_mat_high", "tex_lod_scale_mat_med", "tex_lod_scale_mat_low",
        "tex_lod_scale_buildings", "tex_lod_scale_objects", "tex_lod_scale_hd", "tex_lod_scale_orphan_hd", "tex_lod_scale_lod",
        "tex_lod_scale_slod1", "tex_lod_scale_slod2", "tex_lod_scale_slod3", "tex_lod_scale_slod4", "texture_quality",
        "texture_streaming_quality", "max_tex_upgrades_per_frame", "manual_mip_bias", "decoration_resolution_shift",
        "small_cull_threshold", "imposter_quality", "sharpen_intensity",
        "particle_quality", "tree_quality", "vehicle_hd_count", "vehicle_lod_bias", "vehicle_max_texture_quality",
        "damage_models_enabled", "ped_max_texture_quality", "ped_prop_max_texture_quality", "weapon_max_texture_quality",
        "hair_gpu_memory_budget", "hair_simulation_quality", "fur_display_quality", "tree_tessellation_enabled", "tessellation",
        "pom_quality", "decal_quality", "deepsurface_quality", "map_msaa", "vrs_enabled", "async_compute_enabled",
        "transfer_queues_enabled", "desired_fps", "graphics_quality_preset",
    ];

    /// <summary>settings.ini keys on the F10 menu's DualSense tab (Controller, Sound and light, Touchpad).</summary>
    private static readonly HashSet<string> VodkaDualSenseKeys =
    [
        "controller_connection", "controller_vibration_strength", "controller_haptics_boost", "controller_trigger_strength",
        "controller_trigger_aim", "controller_trigger_shoot", "controller_trigger_brake", "controller_trigger_gas",
        "controller_trigger_stiffness", "controller_speaker", "controller_speaker_volume", "controller_mute_button",
        "controller_speaker_phone", "controller_cop_scanner", "controller_light_bar", "controller_light_bar_color",
        "controller_light_bar_jason", "controller_light_bar_lucia", "controller_wanted_stars", "controller_touchpad",
        "controller_touchpad_sensitivity", "controller_touchpad_invert", "controller_swipe_up", "controller_swipe_up_hold",
        "controller_swipe_down", "controller_swipe_down_hold", "controller_swipe_left", "controller_swipe_left_hold",
        "controller_swipe_right", "controller_swipe_right_hold",
    ];

    /// <summary>The 12 bindings.ini settings the launcher shows. MouseSensitivity is an alias of AimSensitivity in the game.</summary>
    private static readonly VodkaControl[] VodkaControls =
    [
        new("Sensitivity", "Mouse sensitivity", "Look sensitivity on foot. Must be above 0.", "number", "0.135", [], [], 0.001, 100),
        new("AimSensitivity", "Aim sensitivity", "Mouse sensitivity while aiming. The game also reads it as MouseSensitivity.", "number", "0.0015", [], ["MouseSensitivity"], 0.00001, 100),
        new("InvertY", "Invert Y axis", "Flips the vertical mouse look.", "bool", "0", OnOff, []),
        new("SprintMode", "Sprint mode", "How the optional sprint key works while moving.", "choice", "tap",
            [("tap", "Tap"), ("hold", "Hold (LS)"), ("click", "Click"), ("holda", "Hold (A)")], []),
        new("KeyboardDriving", "Keyboard driving", "Drive with the keyboard keys (W/S/A/D).", "bool", "1", OnOff, []),
        new("GasRiseMs", "Gas ramp-up (ms)", "Milliseconds for W to reach full throttle. 0 is off. Maximum 5000.", "number", "0", [], [], 0, 5000),
        new("NativeActions", "Native PC actions", "Uses the PC-native actions for the key bindings.", "bool", "1", OnOff, []),
        new("AircraftBumperYaw", "Aircraft bumper yaw", "Uses the bumpers for aircraft yaw.", "bool", "", OnOff, []),
        new("AircraftTenkeyless", "Tenkeyless aircraft keys", "Aircraft keys for keyboards without a numpad.", "bool", "0", OnOff, []),
        new("WheelWeaponSwitch", "Weapon wheel switch", "Switches weapons from the weapon wheel with the mouse.", "bool", "1", OnOff, ["wheel_weapon_switch"]),
        new("AutoPadLayout", "Automatic pad layout", "Uses the controller layout when your bindings match it.", "bool", "1", OnOff, ["auto_pad_layout"]),
        new("Prompts", "Button prompts", "Which button icons the game shows.", "choice", "auto",
            [("auto", "Automatic"), ("keys", "Keyboard"), ("xbox", "Xbox"), ("playstation", "PlayStation")], []),
    ];

    private static string? ReadBindingValue(string text, VodkaControl control)
    {
        foreach (var raw in text.Split('\n'))
        {
            var code = raw.Split('#')[0].Trim();
            var eq = code.IndexOf('=');
            if (eq < 0) continue;
            var name = code[..eq].Trim();
            if (name.Equals(control.Key, StringComparison.OrdinalIgnoreCase)
                || control.Aliases.Any(a => name.Equals(a, StringComparison.OrdinalIgnoreCase)))
                return code[(eq + 1)..].Trim();
        }
        return null;
    }

    /// <summary>Sets Key = value on the first matching line (or appends it) and removes other lines for the same key.</summary>
    private static string UpsertBindingValue(string text, VodkaControl control, string value)
    {
        var eol = text.Contains("\r\n") ? "\r\n" : "\n";
        var output = new List<string>();
        var replaced = false;
        foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
        {
            var code = line.Split('#')[0].Trim();
            var eq = code.IndexOf('=');
            if (eq >= 0)
            {
                var name = code[..eq].Trim();
                if (name.Equals(control.Key, StringComparison.OrdinalIgnoreCase)
                    || control.Aliases.Any(a => name.Equals(a, StringComparison.OrdinalIgnoreCase)))
                {
                    if (!replaced) output.Add($"{control.Key} = {value}");
                    replaced = true;
                    continue;
                }
            }
            output.Add(line);
        }
        if (!replaced)
        {
            while (output.Count > 0 && output[^1].Length == 0) output.RemoveAt(output.Count - 1);
            output.Add($"{control.Key} = {value}");
            output.Add("");
        }
        return string.Join(eol, output);
    }

    private static void WriteBindingValue(string path, VodkaControl control, string value)
    {
        var text = File.ReadAllText(path);
        var updated = UpsertBindingValue(text, control, value);
        if (updated != text) File.WriteAllText(path, updated);
    }

    private void AddVodkaControlRow(StackPanel panel, string path, VodkaControl control, Action<string> log, Func<bool> ready)
    {
        var stored = ReadBindingValue(File.ReadAllText(path), control);
        panel.Children.Add(Txt(control.Label, 13, "Text.Body"));

        bool Save(string value)
        {
            try
            {
                WriteBindingValue(path, control, value);
                stored = value;
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                log($"Controls: {ex.Message}");
                return false;
            }
        }

        if (control.Kind == "number")
        {
            var line = new DockPanel { Margin = new Thickness(0, 4, 0, 10), ToolTip = control.Hint };
            var apply = new Button { Content = "Apply", Style = (Style)FindResource("SecondaryButton"), Margin = new Thickness(6, 0, 0, 0) };
            DockPanel.SetDock(apply, Dock.Right);
            var field = new TextBox { Text = stored ?? control.Stock, VerticalContentAlignment = VerticalAlignment.Center };
            apply.Click += (_, _) =>
            {
                var text = field.Text.Trim();
                var parsed = double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number);
                var valid = parsed && number >= control.Min && number <= control.Max
                    && (control.Key != "GasRiseMs" || number == Math.Floor(number));
                if (!valid)
                {
                    LocBox.Show($"Enter a number from {control.Min} to {control.Max}.", "Controls", MessageBoxButton.OK, MessageBoxImage.Warning);
                    field.Text = stored ?? control.Stock;
                    return;
                }
                var value = control.Key == "GasRiseMs"
                    ? ((int)number).ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : text;
                if (!Save(value)) field.Text = stored ?? control.Stock;
            };
            line.Children.Add(apply);
            line.Children.Add(field);
            panel.Children.Add(line);
            return;
        }

        var box = new ComboBox { Style = (Style)FindResource("ModernComboBox"), Margin = new Thickness(0, 4, 0, 10), ToolTip = control.Hint };
        var choices = control.Kind == "bool" ? OnOff : control.Choices;
        foreach (var (value, label) in choices) box.Items.Add(new ComboBoxItem { Content = label, Tag = value });
        // A key the file does not have yet shows as "Default" until it is changed.
        var current = stored ?? "";
        if (current.Length == 0 || !choices.Any(c => c.Item1 == current))
        {
            var item = new ComboBoxItem { Content = current.Length == 0 ? "Default" : current, Tag = current };
            box.Items.Insert(0, item);
        }
        box.SelectedItem = box.Items.Cast<ComboBoxItem>().First(i => (string)i.Tag == current);
        box.SelectionChanged += (_, _) =>
        {
            if (!ready() || box.SelectedItem is not ComboBoxItem { Tag: string value } || value == stored || value.Length == 0) return;
            if (!Save(value)) box.SelectedItem = box.Items.Cast<ComboBoxItem>().First(i => (string)i.Tag == stored);
        };
        panel.Children.Add(box);
    }
}
