using HWOverlay.Core.Settings;

namespace HWOverlay.Core.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("hwoverlay-").FullName;
    private readonly string _path;
    private readonly SettingsStore _sut;

    public SettingsStoreTests()
    {
        _path = Path.Combine(_dir, "sub", "settings.json");
        _sut = new SettingsStore(_path);
    }

    public void Dispose()
    {
        _sut.Dispose();
        Directory.Delete(_dir, true);
    }

    private void Write(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, json);
    }

    [Fact]
    public void Missing_file_is_created_with_defaults()
    {
        _sut.Load();
        Assert.True(File.Exists(_path));
        AppSettings s = _sut.Current;
        Assert.Equal((true, true, false), (s.Minimal.Enabled, s.Cards.Enabled, s.Full.Enabled));
        Assert.Equal((1.0, 0.82), (s.Cards.Scale, s.Cards.Opacity));
        Assert.Equal(PollPeriods.Default, s.Periods);
        Assert.Equal(["cpu", "gpu", "connector", "ram", "fan", "ssd"], s.MinimalRows);
        Assert.Equal(["cpu", "gpu", "connector", "ram", "fan", "disks", "net"], s.CardsItems);
        Assert.Equal(new Threshold(85, 95), s.Thresholds["cpu"]);
        Assert.Equal("Ctrl+Alt+PgDn", s.Hotkeys["pageNext"]);
    }

    [Fact]
    public void Text_colour_of_the_cards_is_read_and_only_written_when_set()
    {
        Write("""{ "cards": { "textColor": "#FFD000" } }""");
        _sut.Load();
        Assert.Equal(("#FFD000", null), (_sut.Current.Cards.TextColor, _sut.Current.Minimal.TextColor));

        _sut.Save(AppSettings.Default);
        Assert.DoesNotContain("textColor", File.ReadAllText(_path));
    }

    [Theory]
    [InlineData("3", 3)]
    [InlineData("0", 1)]
    [InlineData("-2", 1)]
    public void Columns_of_the_cards_are_at_least_one(string value, int columns)
    {
        Write($$"""{ "cards": { "columns": {{value}} } }""");
        _sut.Load();
        Assert.Equal(columns, _sut.Current.Cards.Columns);
    }

    [Fact]
    public void Columns_are_only_written_when_set()
    {
        _sut.Save(AppSettings.Default);
        Assert.DoesNotContain("columns", File.ReadAllText(_path));
    }

    [Theory]
    [InlineData("#FFD000", 0xFFD000)]
    [InlineData("ffd000", 0xFFD000)]
    [InlineData(" #00a888 ", 0x00A888)]
    [InlineData("#FFF", null)]
    [InlineData("yellow", null)]
    [InlineData("#GG0000", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Colour_is_six_hex_digits(string? text, int? rgb) => Assert.Equal(rgb, HexColor.Parse(text));

    [Fact]
    public void Colour_is_written_as_hash_and_six_digits() => Assert.Equal("#00A888", HexColor.Format(0x00A888));

    [Fact]
    public void Partial_file_keeps_defaults_for_the_rest()
    {
        Write("""
        {
          // a comment and trailing commas are fine
          "cards": { "scale": 1.5, },
          "thresholds": { "cpu": { "warn": 70 } },
          "periods": { "board": 5 },
        }
        """);
        _sut.Load();
        AppSettings s = _sut.Current;
        Assert.Equal((1.5, 0.82, true), (s.Cards.Scale, s.Cards.Opacity, s.Cards.Enabled));
        Assert.Equal(new Threshold(70, 95), s.Thresholds["cpu"]);
        Assert.Equal(new Threshold(80, 88), s.Thresholds["gpu"]);
        Assert.Equal(TimeSpan.FromSeconds(5), s.Periods.Board);
        Assert.Equal(TimeSpan.FromSeconds(60), s.Periods.Storage);
    }

    [Theory]
    [InlineData("{ \"cards\": ")]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{ \"periods\": { \"fast\": 1, \"fast\": 2 } }")]
    [InlineData("{ \"cards\": { \"scale\": \"big\" } }")]
    public void Broken_json_keeps_last_good_and_raises_LoadFailed(string broken)
    {
        Write("""{ "cards": { "scale": 2 } }""");
        _sut.Load();
        string? failure = null;
        _sut.LoadFailed += m => failure = m;
        Write(broken);
        _sut.Load();
        Assert.NotNull(failure);
        Assert.Equal(2, _sut.Current.Cards.Scale);
        Assert.Equal(broken, File.ReadAllText(_path));
    }

    [Fact]
    public void Null_section_falls_back_to_defaults()
    {
        Write("""{ "cards": null, "hotkeys": null, "minimalRows": null }""");
        _sut.Load();
        Assert.Equal(1.0, _sut.Current.Cards.Scale);
        Assert.Equal(AppSettings.Default.Hotkeys.Count, _sut.Current.Hotkeys.Count);
        Assert.Equal(AppSettings.Default.MinimalRows, _sut.Current.MinimalRows);
    }

    [Fact]
    public void Null_list_items_are_ignored()
    {
        Write("""{ "minimalRows": ["cpu", null, "gpu"] }""");
        _sut.Load();
        Assert.Equal(["cpu", "gpu"], _sut.Current.MinimalRows);
    }

    [Fact]
    public void Property_names_ignore_case()
    {
        Write("""{ "Cards": { "Scale": 2 } }""");
        _sut.Load();
        Assert.Equal((2.0, 0.82), (_sut.Current.Cards.Scale, _sut.Current.Cards.Opacity));
    }

    [Fact]
    public void Saving_over_a_broken_file_keeps_a_copy_of_it()
    {
        const string broken = """{ "sensorNames": { "/fan/0": "Помпа" } """;
        Write(broken);
        _sut.Load();
        _sut.Save(_sut.Current with { NetworkAdapter = "Ethernet" });
        Assert.Equal(broken, File.ReadAllText(_path + ".bad"));

        File.Delete(_path + ".bad");
        _sut.Save(_sut.Current);
        Assert.False(File.Exists(_path + ".bad"));
    }

    [Fact]
    public void Out_of_range_values_are_clamped()
    {
        Write("""
        { "minimal": { "scale": 0, "opacity": 5 }, "full": { "scale": 99, "opacity": -1 },
          "periods": { "fast": 0, "board": -3, "storage": 1 } }
        """);
        _sut.Load();
        AppSettings s = _sut.Current;
        Assert.Equal((0.5, 1.0), (s.Minimal.Scale, s.Minimal.Opacity));
        Assert.Equal((3.0, 0.0), (s.Full.Scale, s.Full.Opacity));
        Assert.Equal(new PollPeriods(TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(10)), s.Periods);
    }

    [Fact]
    public void Save_then_load_round_trips()
    {
        _sut.Load();
        AppSettings changed = _sut.Current with
        {
            Cards = new ViewSettings(true, @"\\.\DISPLAY1", 12.5, -40, 1.25, 0.6),
            SensorNames = new() { ["/motherboard/fan/0"] = "Помпа" },
        };
        _sut.Save(changed);

        using var other = new SettingsStore(_path);
        other.Load();
        Assert.Equal(changed.Cards, other.Current.Cards);
        Assert.Equal("Помпа", other.Current.SensorNames["/motherboard/fan/0"]);
        Assert.Contains("Помпа", File.ReadAllText(_path));
    }

    [Fact]
    public void Update_keeps_what_the_other_program_has_just_saved()
    {
        _sut.Load();
        using var other = new SettingsStore(_path);
        other.Load();
        other.Save(other.Current with { MinimalRows = ["cpu"] });

        AppSettings result = _sut.Update(s => s with { Cards = s.Cards with { Scale = 2 } });

        Assert.Equal(["cpu"], result.MinimalRows);
        Assert.Equal(2, result.Cards.Scale);
        other.Load();
        Assert.Equal((2.0, 1), (other.Current.Cards.Scale, other.Current.MinimalRows.Length));
    }

    [Fact]
    public void Broken_file_is_reported_until_it_is_replaced()
    {
        Write("{ oops");
        _sut.Load();
        Assert.True(_sut.IsBroken);
        Assert.False(_sut.HasWorkingSettings);       // defaults are not the user's settings
        _sut.Update(s => s);
        Assert.False(_sut.IsBroken);
        Assert.Equal("{ oops", File.ReadAllText(_path + ".bad"));

        Write("{ oops again");
        _sut.Load();
        Assert.True(_sut.IsBroken && _sut.HasWorkingSettings);
    }

    [Fact]
    public async Task External_edit_raises_Changed_once()
    {
        _sut.Load();
        var seen = new List<double>();
        _sut.Changed += s => { lock (seen) seen.Add(s.Cards.Scale); };
        _sut.Watch();
        Write("""{ "cards": { "scale": 2 } }""");
        File.SetLastWriteTimeUtc(_path, DateTime.UtcNow);
        await Task.Delay(1500);
        lock (seen) Assert.Equal([2.0], seen);
    }

    [Fact]
    public async Task Own_save_does_not_raise_Changed()
    {
        _sut.Load();
        int changed = 0;
        _sut.Changed += _ => changed++;
        _sut.Watch();
        _sut.Save(_sut.Current with { Cards = _sut.Current.Cards with { Scale = 2 } });
        await Task.Delay(1000);
        Assert.Equal(0, changed);
    }

    [Fact]
    public void State_remembers_fans_and_survives_a_broken_file()
    {
        string path = Path.Combine(_dir, "state", "state.json");
        var state = new AppState(path);
        state.SeenFans.Add("/fan/0");
        state.Save();
        Assert.Contains("/fan/0", new AppState(path).SeenFans);

        File.WriteAllText(path, "{ oops");
        Assert.Empty(new AppState(path).SeenFans);
    }
}
