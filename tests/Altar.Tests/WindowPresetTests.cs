using Altar.Core.Model;
using Altar.Core.Tracking;
using Xunit;

namespace Altar.Tests;

public class WindowPresetTests
{
    private static readonly WindowPlacement Main = new(0, 0, 1920, 1040);
    private static readonly WindowPlacement Left = new(-1280, 0, 1280, 1000);

    [Fact]
    public void Preset_with_position_ignores_current_spot()
    {
        var p = new WindowPreset { Width = 800, Height = 600, X = 10, Y = 20 };
        Assert.Equal(new WindowPlacement(10, 20, 800, 600), p.PlaceFrom(new WindowPlacement(500, 500, 1000, 700), Main));
    }

    [Fact]
    public void Size_only_preset_keeps_current_spot()
    {
        var p = new WindowPreset { Width = 800, Height = 600 };
        Assert.Equal(new WindowPlacement(500, 400, 800, 600), p.PlaceFrom(new WindowPlacement(500, 400, 1000, 700), Main));
    }

    [Fact]
    public void Size_only_preset_without_a_spot_is_centred()
    {
        var p = new WindowPreset { Width = 800, Height = 600 };
        Assert.Equal(new WindowPlacement(560, 220, 800, 600), p.PlaceFrom(null, Main));
    }

    [Fact]
    public void Reachable_spot_is_kept_even_on_another_monitor()
    {
        var spot = new WindowPlacement(-1000, 100, 800, 600);
        Assert.Equal(spot, WindowControl.OnScreen(spot, new[] { Main, Left }));
    }

    [Fact]
    public void Spot_on_a_missing_monitor_is_centred_on_the_main_one()
    {
        var spot = new WindowPlacement(-1000, 100, 800, 600);
        Assert.Equal(new WindowPlacement(560, 220, 800, 600), WindowControl.OnScreen(spot, new[] { Main }));
    }

    [Fact]
    public void Summary_reads_well()
    {
        Assert.Equal("800×600 (size only)", new WindowPreset { Width = 800, Height = 600 }.Summary);
        Assert.Equal("800×600 at -5, 0", new WindowPreset { Width = 800, Height = 600, X = -5, Y = 0 }.Summary);
    }

    [Fact]
    public void Presets_are_saved()
    {
        var dir = Directory.CreateTempSubdirectory("altar-presets");
        try
        {
            var data = new AltarData();
            data.Presets.Add(new WindowPreset { Name = "Small", Width = 800, Height = 600, X = -5, Y = 7 });
            data.Presets.Add(new WindowPreset { Name = "Tall", Width = 765, Height = 1000 });
            var store = new Altar.Core.Storage.DataStore(Path.Combine(dir.FullName, "altar.json"), new Altar.Core.Storage.DpapiSecretProtector());
            store.Save(data);
            var loaded = store.Load().Presets;
            Assert.Equal(new[] { "Preset 'Small' 800×600 at -5, 7", "Preset 'Tall' 765×1000 (size only)" }, loaded.Select(p => p.ToString()));
            Assert.Equal(data.Presets[0].Id, loaded[0].Id);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void Old_file_without_presets_loads_empty()
    {
        var dir = Directory.CreateTempSubdirectory("altar-presets");
        try
        {
            var file = Path.Combine(dir.FullName, "altar.json");
            var store = new Altar.Core.Storage.DataStore(file, new Altar.Core.Storage.DpapiSecretProtector());
            store.Save(new AltarData());
            var json = File.ReadAllText(file);
            json = System.Text.RegularExpressions.Regex.Replace(json, @",?\s*""Presets""\s*:\s*\[\s*\]", "");
            Assert.DoesNotContain("Presets", json);
            File.WriteAllText(file, json);
            Assert.Empty(store.Load().Presets);
        }
        finally { dir.Delete(true); }
    }
}
