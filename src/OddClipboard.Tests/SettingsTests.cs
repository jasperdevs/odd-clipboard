using System.Text.Json;
using Xunit;

namespace OddClipboard.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "oddclipboard-test-" + Guid.NewGuid().ToString("N"));

    private SettingsFile Open(string name = "settings.json")
    {
        var file = new SettingsFile(Path.Combine(_folder, name));
        file.Load();
        return file;
    }

    [Fact]
    public void A_backup_brings_the_settings_to_another_computer_but_not_what_only_this_one_knows()
    {
        var here = Open();
        here.Change(all => (all.KeepItems, all.LeftOutApps, all.PastePermission, all.IsPaused) = (5000, ["KeePass.exe"], "from the desktop", true));

        var there = Open("other.json");
        there.Change(all => (all.IsSetUp, all.PastePermission) = (true, "its own"));
        Assert.True(there.Import(here.Export()));

        var read = Open("other.json").Current;
        Assert.Equal(5000, read.KeepItems);
        Assert.Equal(["KeePass.exe"], read.LeftOutApps);
        Assert.True(read.IsSetUp);
        Assert.Equal("its own", read.PastePermission);
        Assert.False(read.IsPaused);
        Assert.DoesNotContain("from the desktop", System.Text.Encoding.UTF8.GetString(here.Export()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[1, 2]")]
    [InlineData("{\"name\": \"something else\"}")]
    [InlineData("not json")]
    public void Another_file_changes_nothing(string text)
    {
        var file = Open();
        file.Change(all => all.KeepItems = 500);
        Assert.ThrowsAny<JsonException>(() => file.Import(System.Text.Encoding.UTF8.GetBytes(text)));
        Assert.Equal(500, Open().Current.KeepItems);
    }

    [Fact]
    public void Reset_keeps_the_shortcut_and_that_it_was_set_up()
    {
        var file = Open();
        file.Change(all => (all.IsSetUp, all.OpenKey, all.OpenModifiers, all.KeepItems, all.ClearOnExit, all.Animations) = (true, 86u, 8u, 100, true, false));
        file.Reset();
        var read = Open().Current;
        Assert.Equal((true, 86u, 8u, 1000, false, true), (read.IsSetUp, read.OpenKey, read.OpenModifiers, read.KeepItems, read.ClearOnExit, read.Animations));
    }

    [Fact]
    public void Another_copy_of_the_app_can_change_them()
    {
        var file = Open();
        file.Change(all => all.KeepItems = 500);
        int told = 0;
        file.Changed += () => told++;
        Open().Change(all => all.KeepItems = 100);
        file.Refresh();
        Assert.Equal((100, 1), (file.Current.KeepItems, told));
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }
}
