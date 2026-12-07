using FontA.Core.Activation;
using FontA.Core.Library;
using Microsoft.Data.Sqlite;

namespace FontA.Tests;

public class RememberAndTreeTests
{
    private static readonly string Fonts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");

    private static (string Root, string Arial, string Verdana) Setup()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        var dir = Path.Combine(root, "fonts");
        Directory.CreateDirectory(dir);
        var a = Path.Combine(dir, "arial.ttf"); var v = Path.Combine(dir, "verdana.ttf");
        File.Copy(Path.Combine(Fonts, "arial.ttf"), a);
        File.Copy(Path.Combine(Fonts, "verdana.ttf"), v);
        return (root, a, v);
    }

    [Fact]
    public void Fonts_switched_on_are_remembered_after_closing_and_rescanning()
    {
        var (root, arial, verdana) = Setup();
        var db = Path.Combine(root, "lib.db");
        using (var lib = new FontLibrary(db))
        {
            lib.Scan(Path.Combine(root, "fonts"));
            Assert.Empty(lib.KeepOnPaths());
            lib.SetKeepOn(new[] { arial, verdana }, true);
            lib.SetKeepOn(new[] { verdana }, false);
        }
        SqliteConnection.ClearAllPools();
        using (var lib = new FontLibrary(db))                 // "next run"
        {
            File.SetLastWriteTimeUtc(arial, DateTime.UtcNow.AddMinutes(1));   // a changed file is indexed again
            lib.Scan(Path.Combine(root, "fonts"));
            Assert.Equal(arial, Assert.Single(lib.KeepOnPaths()));
        }
    }

    [Fact]
    public void The_unused_clean_up_forgets_a_remembered_font_and_undo_brings_it_back()
    {
        var (root, arial, _) = Setup();
        using var lib = new FontLibrary(Path.Combine(root, "lib.db"));
        lib.Scan(Path.Combine(root, "fonts"));
        var now = DateTimeOffset.UtcNow;
        lib.SetKeepOn(new[] { arial }, true);                 // on last time, not switched on yet this run
        lib.TouchUsedPath(arial, now.AddDays(-90));
        var activator = new FontActivator();
        try
        {
            var done = UnusedFontPolicy.Apply(lib, activator, TimeSpan.FromDays(30), now);
            Assert.Equal(arial, Assert.Single(done).Path);
            Assert.Empty(lib.KeepOnPaths());

            UnusedFontPolicy.Undo(lib, activator, done, now);
            Assert.Equal(arial, Assert.Single(lib.KeepOnPaths()));
        }
        finally { activator.DeactivateAll(); }
    }

    private static (string, int)[] Files(params string[] paths) => paths.Select(p => (p, 1)).ToArray();

    [Fact]
    public void Subfolders_sit_inside_their_year_instead_of_being_listed_loose()
    {
        var tree = FolderTree.Build(Files(
            @"C:\Base\2009\a.ttf",
            @"C:\Base\2022\b.ttf",
            @"C:\Base\2022\A&S Speedway Regular\c.ttf",
            @"C:\Base\2022\Pack\OTF\d.otf",
            @"C:\Base\Providers\TTF\e.ttf"), new[] { @"C:\Base" });

        var baseNode = Assert.Single(tree);
        Assert.Equal("Base", baseNode.Display);
        Assert.False(baseNode.HasOwnFiles);                   // so it starts open and the years show
        Assert.Equal(new[] { "2009", "2022", "Providers" }, baseNode.Children.Select(c => c.Display));
        var year = baseNode.Children[1];
        Assert.Equal(3, year.Files.Count);                    // its own and everything below
        Assert.Equal(new[] { "A&S Speedway Regular", "Pack" }, year.Children.Select(c => c.Display));
        Assert.Equal("OTF", Assert.Single(year.Children[1].Children).Display);
        Assert.Equal(3, year.Children[1].Children[0].Depth);            // Base > 2022 > Pack > OTF
    }

    [Fact]
    public void A_folder_added_inside_another_added_folder_is_not_listed_twice()
    {
        var tree = FolderTree.Build(Files(@"C:\Base\2022\X\a.ttf", @"C:\Base\b.ttf", @"D:\Loose\c.ttf"),
            new[] { @"C:\Base\2022", @"C:\Base" });
        Assert.Equal(new[] { "Base", "Loose" }, tree.Select(n => n.Display));
        Assert.Equal(2, tree[0].Files.Count);
        Assert.True(tree[0].HasOwnFiles);
    }

    [Fact]
    public void A_view_of_a_folder_includes_everything_below_it_but_not_look_alikes()
    {
        Assert.True(FolderGrouping.IsInside(@"C:\Base\2022\a.ttf", @"C:\Base\2022"));
        Assert.True(FolderGrouping.IsInside(@"C:\Base\2022\x\y\a.ttf", @"c:\base\2022"));
        Assert.False(FolderGrouping.IsInside(@"C:\Base\2022 extra\a.ttf", @"C:\Base\2022"));
        Assert.True(FolderGrouping.IsInside(@"C:\a.ttf", @"C:\"));
    }
}

public class StartupApprovalTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData(new byte[0], false)]
    [InlineData(new byte[] { 2, 0, 0, 0 }, false)]     // allowed
    [InlineData(new byte[] { 6, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 3, 0, 0, 0 }, true)]      // switched off in Task Manager or Settings
    public void Windows_records_a_switched_off_startup_entry(byte[]? value, bool off) =>
        Assert.Equal(off, StartupRegistration.IsOff(value));
}
