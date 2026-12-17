using System;
using System.IO;
using Hypertree.Platform;
using Hypertree.Settings;
using Xunit;

namespace Hypertree.Tests;

/// <summary>
/// The settings file round-trips through <see cref="FileSettingsStore"/>. Guards the regression where the
/// writer used the string-enum converter but the reader didn't, so a persisted <c>MapStyle</c> (the first
/// always-present top-level enum) failed to parse and the whole file silently reverted to defaults.
/// </summary>
public class SettingsPersistenceTests
{
    private static FileSettingsStore StoreInTempDir()
        => new(Path.Combine(Path.GetTempPath(), "hypertree-tests", Guid.NewGuid().ToString("N")));

    [Fact]
    public void MapStyle_survives_a_save_and_reload()
    {
        var store = StoreInTempDir();
        store.Save(new AppSettings { MapStyle = MapStyle.Metro });

        Assert.Equal(MapStyle.Metro, store.Load().MapStyle);
    }

    [Fact]
    public void Non_default_settings_and_string_serialised_enums_all_round_trip()
    {
        var store = StoreInTempDir();
        var saved = new AppSettings
        {
            MapStyle = MapStyle.Metro,
            TaskbarLabelPlacement = LabelPlacement.TopRight,
            DisplayBeforeMoving = false,
            AnimateNavigation = false,
            ShowChangelogOnUpdate = false,
            HotkeyBindings =
            {
                new HotkeyBinding(HotkeyCommand.Dive, HotkeyModifiers.Control | HotkeyModifiers.Alt, HotkeyKey.ArrowDown),
            },
        };
        store.Save(saved);

        AppSettings loaded = store.Load();
        Assert.Equal(MapStyle.Metro, loaded.MapStyle);
        Assert.Equal(LabelPlacement.TopRight, loaded.TaskbarLabelPlacement);
        Assert.False(loaded.DisplayBeforeMoving);
        Assert.False(loaded.AnimateNavigation);
        Assert.False(loaded.ShowChangelogOnUpdate);
        HotkeyBinding binding = Assert.Single(loaded.HotkeyBindings);
        Assert.Equal(HotkeyCommand.Dive, binding.Command);
        Assert.Equal(HotkeyModifiers.Control | HotkeyModifiers.Alt, binding.Modifiers);
        Assert.Equal(HotkeyKey.ArrowDown, binding.Key);
    }

    [Fact]
    public void Switcher_state_round_trips()
    {
        var store = StoreInTempDir();
        store.Save(new AppSettings
        {
            ShowSwitcher = true,
            SwitcherCollapsed = true,
            SwitcherX = 1820,
            SwitcherY = 24,
        });

        AppSettings loaded = store.Load();
        Assert.True(loaded.ShowSwitcher);
        Assert.True(loaded.SwitcherCollapsed);
        Assert.Equal(1820, loaded.SwitcherX);
        Assert.Equal(24, loaded.SwitcherY);
    }

    [Fact]
    public void Switcher_defaults_off_and_undocked()
    {
        var settings = new AppSettings();
        Assert.False(settings.ShowSwitcher);
        Assert.False(settings.SwitcherCollapsed);
        Assert.Null(settings.SwitcherX);
        Assert.Null(settings.SwitcherY);
    }

    [Fact]
    public void MapZoom_round_trips_and_defaults_to_one()
    {
        Assert.Equal(1.0, new AppSettings().MapZoom);

        var store = StoreInTempDir();
        store.Save(new AppSettings { MapZoom = 1.3225 });
        Assert.Equal(1.3225, store.Load().MapZoom);
    }

    [Fact]
    public void Missing_file_yields_defaults()
    {
        // A fresh store with no file loads defaults rather than throwing (MapStyle defaults to ASCII).
        Assert.Equal(MapStyle.Ascii, StoreInTempDir().Load().MapStyle);
    }

    [Fact]
    public void TaskbarLabelPlacement_defaults_off_and_round_trips()
    {
        Assert.Equal(LabelPlacement.Off, new AppSettings().TaskbarLabelPlacement);

        var store = StoreInTempDir();
        store.Save(new AppSettings { TaskbarLabelPlacement = LabelPlacement.BottomLeft });
        Assert.Equal(LabelPlacement.BottomLeft, store.Load().TaskbarLabelPlacement);
    }

    [Theory]
    [InlineData("true", LabelPlacement.BottomCenter)] // an old "on" label kept its fixed bottom-center spot
    [InlineData("false", LabelPlacement.Off)]         // an old "off" label stays hidden
    public void Legacy_ShowTaskbarLabel_bool_migrates_to_a_placement(string legacyValue, LabelPlacement expected)
    {
        var store = StoreInTempDir();
        // A pre-placement settings.json: the old bool, no new placement key.
        File.WriteAllText(store.Path, $"{{ \"ShowTaskbarLabel\": {legacyValue} }}");

        Assert.Equal(expected, store.Load().TaskbarLabelPlacement);
    }

    [Fact]
    public void New_placement_key_wins_over_a_stray_legacy_bool()
    {
        var store = StoreInTempDir();
        // Both keys present (e.g. a hand-edited file): the new placement key is authoritative, not the bool.
        File.WriteAllText(store.Path,
            "{ \"ShowTaskbarLabel\": true, \"TaskbarLabelPlacement\": \"TopLeft\" }");

        Assert.Equal(LabelPlacement.TopLeft, store.Load().TaskbarLabelPlacement);
    }

    [Fact]
    public void AutoRestoreMonitorLayout_defaults_off_and_round_trips()
    {
        Assert.False(new AppSettings().AutoRestoreMonitorLayout);

        var store = StoreInTempDir();
        store.Save(new AppSettings { AutoRestoreMonitorLayout = true });
        Assert.True(store.Load().AutoRestoreMonitorLayout);
    }

    [Fact]
    public void Custom_commands_round_trip_including_optional_fields()
    {
        var store = StoreInTempDir();
        var saved = new AppSettings
        {
            CustomCommands =
            {
                new CustomCommand("Open work email", "https://mail.example.com"),                 // optionals null
                new CustomCommand("Build", @"C:\tools\build.exe", "--release", @"C:\projects\app"), // all fields set
            },
        };
        store.Save(saved);

        AppSettings loaded = store.Load();
        Assert.Equal(2, loaded.CustomCommands.Count);

        CustomCommand email = loaded.CustomCommands[0];
        Assert.Equal("Open work email", email.Name);
        Assert.Equal("https://mail.example.com", email.Target);
        Assert.Null(email.Arguments);
        Assert.Null(email.WorkingDirectory);

        CustomCommand build = loaded.CustomCommands[1];
        Assert.Equal("--release", build.Arguments);
        Assert.Equal(@"C:\projects\app", build.WorkingDirectory);
    }

    [Fact]
    public void Retired_hotkey_bindings_still_load_but_are_not_registered()
    {
        var store = StoreInTempDir();
        // A settings.json from before back/forward/flip/peek were retired, with two of them rebound.
        File.WriteAllText(store.Path, """
            { "MapStyle": "Metro", "HotkeyBindings": [
                { "Command": "UndoNav", "Modifiers": "Control, Alt", "Key": "Z" },
                { "Command": "Peek", "Modifiers": "Control, Shift", "Key": "Space" },
                { "Command": "OpenMap", "Modifiers": "Control, Alt", "Key": "N" } ] }
            """);

        AppSettings loaded = store.Load();
        Assert.Equal(MapStyle.Metro, loaded.MapStyle); // the file parsed: nothing fell back to defaults

        var resolved = loaded.ResolveHotkeys();
        Assert.DoesNotContain(HotkeyCommand.UndoNav, resolved.Keys);
        Assert.DoesNotContain(HotkeyCommand.Peek, resolved.Keys);
        Assert.Equal(new HotkeyChord(HotkeyModifiers.Control | HotkeyModifiers.Alt, HotkeyKey.N), resolved[HotkeyCommand.OpenMap]);
    }

    [Fact]
    public void Retired_commands_have_no_defaults_and_are_not_listed()
    {
        foreach (HotkeyCommand cmd in Hotkeys.Retired)
        {
            Assert.DoesNotContain(cmd, Hotkeys.Order);
            Assert.False(Hotkeys.Defaults.ContainsKey(cmd));
            Assert.DoesNotContain(cmd, new AppSettings().ResolveHotkeys().Keys);
        }
    }

    [Fact]
    public void An_unset_shortcut_round_trips_and_registers_nothing()
    {
        var store = StoreInTempDir();
        store.Save(new AppSettings { HotkeyBindings = { HotkeyBinding.Unbound(HotkeyCommand.AppLauncher) } });

        AppSettings loaded = store.Load();
        Assert.True(Assert.Single(loaded.HotkeyBindings).IsUnbound);
        var resolved = loaded.ResolveHotkeys();
        Assert.DoesNotContain(HotkeyCommand.AppLauncher, resolved.Keys);
        Assert.Contains(HotkeyCommand.OpenMap, resolved.Keys); // others keep their defaults
    }
}
