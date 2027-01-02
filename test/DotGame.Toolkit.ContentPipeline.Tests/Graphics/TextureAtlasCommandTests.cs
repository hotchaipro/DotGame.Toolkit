// Copyright (c) 2026 Hot Chai Games LLC. Licensed under the MIT License.

using System.Text.Json;
using DotGame.ContentPipeline.Testing;
using DotGame.Framework.ContentPipeline.BuildTool;
using DotGame.Framework.ContentPipeline.BuildTool.Graphics;
using DotGame.Toolkit.ContentPipeline.BuildTool.Graphics;
using Xunit;

namespace DotGame.Toolkit.ContentPipeline.Tests.Graphics;

/// <summary>
/// The atlas command in process, with the fake tool as the page encoder: the descriptor, and the
/// pixels of the pages it hands the encoder. The page limit is always given: the default is for the
/// targets to choose.
/// </summary>
public sealed class TextureAtlasCommandTests : IDisposable
{
    private readonly TestDirectory _directory = new();
    private readonly List<string> _sprites = [];

    public void Dispose() => this._directory.Dispose();

    private void Sprite(string name, RgbaImage image)
    {
        string path = this._directory.Path_("src", name + ".png");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        image.SavePng(path);
        this._sprites.Add(path);
    }

    private JsonElement Build(int maxWidth = 256, int maxHeight = 256, int padding = 0, int extrude = 0, params string[] switches)
    {
        string list = this._directory.WriteFile("obj/atlas.inputs.txt", string.Join(';', this._sprites));
        string template = this._directory.WriteFile("obj/atlas.encode.cmd", $"\"{Paths.FakeTool}\" texture --input \"{{InputFile}}\" --output \"{{OutputFile}}\"");
        string output = this._directory.Path_("out", "atlas.json");
        TextureAtlasCommand.Run(CommandLineOptions.Parse([
            "--input-list", list,
            "--output", output,
            "--texture-output-base", this._directory.Path_("out", "atlas"),
            "--texture-output-extension", ".ktx2",
            "--encode-command-file", template,
            "--intermediate-dir", this._directory.Path_("obj"),
            "--padding", padding.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--extrude", extrude.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--max-width", maxWidth.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--max-height", maxHeight.ToString(System.Globalization.CultureInfo.InvariantCulture),
            .. switches,
        ]));
        return JsonElement.Parse(File.ReadAllText(output));
    }

    private RgbaImage Page(int index = 0) => RgbaImage.Load(this._directory.Path_("obj", $"atlas_{index}.png"));

    private static JsonElement Region(JsonElement atlas, string name, int page = 0) => atlas.GetProperty("textures")[page].GetProperty("regions").GetProperty(name);

    private static (int X, int Y, int W, int H) Rect(JsonElement region, string name = "frame")
    {
        JsonElement rect = region.GetProperty(name);
        return (rect.GetProperty("x").GetInt32(), rect.GetProperty("y").GetInt32(), rect.GetProperty("w").GetInt32(), rect.GetProperty("h").GetInt32());
    }

    private static byte[] Pixel(RgbaImage image, int x, int y) => image.Pixels.AsSpan((y * image.Stride) + (x * 4), 4).ToArray();

    [Fact]
    public void Descriptor_NamesThePage_AndItsRegions_Sorted()
    {
        this.Sprite("zebra", Images.Rectangle(4, 4, 1, 1, 1));
        this.Sprite("Apple", Images.Rectangle(4, 4, 2, 2, 2));
        this.Sprite("mango", Images.Rectangle(4, 4, 3, 3, 3));

        JsonElement atlas = this.Build();

        JsonElement texture = Assert.Single(atlas.GetProperty("textures").EnumerateArray());
        Assert.Equal("atlas_0.ktx2", texture.GetProperty("name").GetString());
        Assert.Equal(["Apple", "mango", "zebra"], texture.GetProperty("regions").EnumerateObject().Select(region => region.Name));
    }

    [Fact]
    public void Frame_PointsAtTheSpritesPixels()
    {
        this.Sprite("red", Images.Rectangle(4, 3, 200, 10, 20));
        this.Sprite("blue", Images.Rectangle(5, 2, 30, 40, 250));

        JsonElement atlas = this.Build();
        RgbaImage page = this.Page();

        (int x, int y, int w, int h) = Rect(Region(atlas, "red"));
        Assert.Equal((4, 3), (w, h));
        Assert.Equal([200, 10, 20, 255], Pixel(page, x, y));
        Assert.Equal([200, 10, 20, 255], Pixel(page, x + w - 1, y + h - 1));

        (x, y, _, _) = Rect(Region(atlas, "blue"));
        Assert.Equal([30, 40, 250, 255], Pixel(page, x, y));
    }

    [Fact]
    public void UntrimmedSprite_HasNoSource()
    {
        this.Sprite("full", Images.Rectangle(4, 4, 9, 9, 9));

        Assert.False(Region(this.Build(), "full").TryGetProperty("source", out _));
    }

    [Fact]
    public void TrimmedSprite_KeepsItsLogicalBounds()
    {
        // A 10 x 8 image with pixels only from (2, 3) to (5, 6)
        this.Sprite("trimmed", Images.Rectangle(10, 8, 9, 9, 9, left: 2, top: 3, right: 5, bottom: 6));

        JsonElement region = Region(this.Build(), "trimmed");

        (int x, int y, int w, int h) = Rect(region);
        Assert.Equal((3, 3), (w, h));
        Assert.Equal((x - 2, y - 3, 10, 8), Rect(region, "source"));
    }

    [Fact]
    public void FullyTransparentSprite_IsAOnePixelPlaceholder()
    {
        this.Sprite("empty", new RgbaImage(10, 10));

        JsonElement region = Region(this.Build(), "empty");

        Assert.Equal((1, 1), (Rect(region).W, Rect(region).H));
    }

    [Fact]
    public void IdenticalSprites_ShareARegion_EvenAtDifferentTrims()
    {
        this.Sprite("a", Images.Rectangle(4, 4, 9, 9, 9));
        this.Sprite("b", Images.Rectangle(8, 8, 9, 9, 9, left: 2, top: 2, right: 6, bottom: 6));

        JsonElement atlas = this.Build();

        Assert.Equal(Rect(Region(atlas, "a")), Rect(Region(atlas, "b")));
        Assert.True(Region(atlas, "b").TryGetProperty("source", out _));
        Assert.False(Region(atlas, "a").TryGetProperty("source", out _));
    }

    [Fact]
    public void Extrude_RepeatsTheEdgesOutward_OutsideTheFrame()
    {
        this.Sprite("red", Images.Rectangle(2, 2, 200, 10, 20));

        JsonElement atlas = this.Build(extrude: 2);
        RgbaImage page = this.Page();

        (int x, int y, _, _) = Rect(Region(atlas, "red"));
        Assert.Equal((2, 2), (x, y));
        Assert.Equal((6, 6), (page.Width, page.Height));

        // Every corner and edge of the band
        foreach ((int px, int py) in new[] { (0, 0), (5, 0), (0, 5), (5, 5), (2, 0), (0, 2), (5, 3), (3, 5) })
        {
            Assert.Equal([200, 10, 20, 255], Pixel(page, px, py));
        }
    }

    [Fact]
    public void Padding_SeparatesTheExtrudedFootprints()
    {
        this.Sprite("a", Images.Rectangle(8, 8, 1, 2, 3));
        this.Sprite("b", Images.Rectangle(8, 8, 4, 5, 6));
        const int Padding = 3;
        const int Extrude = 2;

        JsonElement atlas = this.Build(padding: Padding, extrude: Extrude);

        (int ax, int ay, _, _) = Rect(Region(atlas, "a"));
        (int bx, int by, _, _) = Rect(Region(atlas, "b"));
        int separation = Math.Max(Math.Abs(ax - bx), Math.Abs(ay - by)) - 8;
        Assert.True(separation >= Padding + (2 * Extrude), $"Frames {separation} apart.");
    }

    [Fact]
    public void Pages_NeverExceedTheLimit_AndAFullPageSpills()
    {
        for (int i = 0; i < 5; i++)
        {
            this.Sprite($"s{i}", Images.Rectangle(40, 40, (byte)i, 0, 0));
        }

        JsonElement atlas = this.Build(maxWidth: 64, maxHeight: 64);

        Assert.Equal(5, atlas.GetProperty("textures").GetArrayLength());
        Assert.True(File.Exists(this._directory.Path_("out", "atlas_4.ktx2")));
        foreach (JsonElement texture in atlas.GetProperty("textures").EnumerateArray())
        {
            Assert.Single(texture.GetProperty("regions").EnumerateObject());
        }

        Assert.True(this.Page(4).Width <= 64);
    }

    [Fact]
    public void Pages_GrowInBothDirectionsBeforeSpilling()
    {
        // All three fit on the 64 x 64 limit, two above one
        for (int i = 0; i < 3; i++)
        {
            this.Sprite($"s{i}", Images.Rectangle(32, 32, (byte)i, 0, 0));
        }

        Assert.Equal(1, this.Build(maxWidth: 64, maxHeight: 64).GetProperty("textures").GetArrayLength());
    }

    [Fact]
    public void Page_IsNearlyFull()
    {
        // Sprites of many shapes, the same every run
        var random = new Random(12345);
        long area = 0;
        for (int i = 0; i < 200; i++)
        {
            int width = random.Next(4, 60);
            int height = random.Next(4, 60);
            area += (width + 2) * (height + 2);
            this.Sprite($"s{i}", Images.Rectangle(width, height, (byte)(i + 1), (byte)width, (byte)height));
        }

        JsonElement atlas = this.Build(maxWidth: 2048, maxHeight: 2048, padding: 2);

        Assert.Single(atlas.GetProperty("textures").EnumerateArray());
        RgbaImage page = this.Page();
        double fill = (double)area / (page.Width * page.Height);
        Assert.True(fill > 0.92, $"The page is {fill:P1} full.");
    }

    [Fact]
    public void Sprite_TooLargeForAPage_FailsNamingIt()
    {
        this.Sprite("huge", Images.Rectangle(40, 40, 1, 1, 1));

        var error = Assert.Throws<ContentBuildException>(() => this.Build(maxWidth: 32, maxHeight: 256));

        Assert.Contains("huge", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Sprite_TooLargeOnceExtruded_Fails()
    {
        this.Sprite("big", Images.Rectangle(32, 32, 1, 1, 1));

        Assert.Throws<ContentBuildException>(() => this.Build(maxWidth: 32, maxHeight: 32, extrude: 1));
    }

    [Fact]
    public void PowerOfTwoAndSquare_ShapeThePage()
    {
        this.Sprite("wide", Images.Rectangle(20, 3, 1, 1, 1));

        this.Build(extrude: 0, switches: ["--power-of-two", "--square"]);

        RgbaImage page = this.Page();
        Assert.Equal(page.Width, page.Height);
        Assert.Equal(32, page.Width);
    }

    [Fact]
    public void Square_MakesThePageSquare()
    {
        this.Sprite("wide", Images.Rectangle(20, 3, 1, 1, 1));

        this.Build(extrude: 0, switches: ["--square"]);

        Assert.Equal((20, 20), (this.Page().Width, this.Page().Height));
    }

    [Fact]
    public void Output_DoesNotDependOnTheInputOrder()
    {
        this.Sprite("a", Images.Rectangle(9, 5, 1, 1, 1));
        this.Sprite("b", Images.Rectangle(4, 7, 2, 2, 2));
        this.Sprite("c", Images.Rectangle(3, 3, 3, 3, 3));
        this.Build();
        string first = File.ReadAllText(this._directory.Path_("out", "atlas.json"));
        byte[] firstPage = this.Page().Pixels;

        this._sprites.Reverse();
        this.Build();

        Assert.Equal(first, File.ReadAllText(this._directory.Path_("out", "atlas.json")));
        Assert.Equal(firstPage, this.Page().Pixels);
    }

    [Fact]
    public void DuplicateRegionNames_Fail()
    {
        this.Sprite("hero", Images.Rectangle(4, 4, 1, 1, 1));
        string other = this._directory.Path_("other", "HERO.png");
        Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        Images.Rectangle(4, 4, 2, 2, 2).SavePng(other);
        this._sprites.Add(other);

        Assert.Throws<ContentBuildException>(() => this.Build());
    }

    [Fact]
    public void MissingSprite_FailsNamingIt()
    {
        this._sprites.Add(this._directory.Path_("src", "none.png"));

        var error = Assert.Throws<ContentBuildException>(() => this.Build());

        Assert.Contains("none.png", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FailedEncoder_LeavesNoDescriptor()
    {
        this.Sprite("a", Images.Rectangle(4, 4, 1, 1, 1));
        this._directory.SetToolConfig("fail.texture", "partial");

        Assert.Throws<ContentBuildException>(() => this.Build());

        Assert.False(File.Exists(this._directory.Path_("out", "atlas.json")));
    }

    // The metadata file

    // The atlas's metadata file, and the list naming it the build tool is given
    private string[] Metadata(string json)
    {
        string file = this._directory.WriteFile("src/atlas.json", json);
        string list = this._directory.WriteFile("obj/atlas.metadata.txt", file);
        return ["--metadata-list", list];
    }

    private static (int Left, int Top, int Right, int Bottom) Sides(JsonElement region, string name)
    {
        JsonElement sides = region.GetProperty(name);
        return (sides.GetProperty("left").GetInt32(), sides.GetProperty("top").GetInt32(), sides.GetProperty("right").GetInt32(), sides.GetProperty("bottom").GetInt32());
    }

    [Fact]
    public void Metadata_IsWrittenOnEachRegion_InTheSpritesPixels()
    {
        this.Sprite("panel", Images.Rectangle(20, 16, 9, 9, 9, left: 2, top: 3, right: 1, bottom: 1));
        this.Sprite("hero", Images.Rectangle(8, 8, 1, 1, 1));

        var atlas = this.Build(switches: this.Metadata("""
            {
              "$schema": "https://example.com/atlas.schema.json",
              "sprites": {
                "panel": { "borders": 5, "outset": { "left": 1, "bottom": 2 } },
                "hero": { "pivot": { "x": 0.5, "y": 1 }, "density": 2 }
              }
            }
            """));

        var panel = Region(atlas, "panel");
        Assert.Equal((5, 5, 5, 5), Sides(panel, "borders"));
        Assert.Equal((1, 0, 0, 2), Sides(panel, "outset"));
        Assert.False(panel.TryGetProperty("pivot", out _));
        Assert.False(panel.TryGetProperty("density", out _));

        var hero = Region(atlas, "hero");
        Assert.Equal(0.5f, hero.GetProperty("pivot").GetProperty("x").GetSingle());
        Assert.Equal(1f, hero.GetProperty("pivot").GetProperty("y").GetSingle());
        Assert.Equal(2f, hero.GetProperty("density").GetSingle());
        Assert.False(hero.TryGetProperty("borders", out _));
    }

    [Fact]
    public void Metadata_EachProperty_ComesFromTheMostSpecificEntry()
    {
        this.Sprite("bar_inside", Images.Rectangle(8, 8, 1, 1, 1));
        this.Sprite("bar_frame", Images.Rectangle(8, 8, 2, 2, 2));
        this.Sprite("disc", Images.Rectangle(8, 8, 3, 3, 3));

        var atlas = this.Build(switches: this.Metadata("""
            {
              "sprites": {
                "bar_inside": { "density": 4 },
                "*": { "density": 2, "pivot": { "x": 0, "y": 0 } },
                "bar_*": { "density": 3, "borders": 1 },
                "b*": { "density": 5 }
              }
            }
            """));

        // An exact name, then the pattern with the most that isn't a wildcard; properties merge
        Assert.Equal(4f, Region(atlas, "bar_inside").GetProperty("density").GetSingle());
        Assert.Equal((1, 1, 1, 1), Sides(Region(atlas, "bar_inside"), "borders"));
        Assert.Equal(0f, Region(atlas, "bar_inside").GetProperty("pivot").GetProperty("x").GetSingle());
        Assert.Equal(3f, Region(atlas, "bar_frame").GetProperty("density").GetSingle());
        Assert.Equal(2f, Region(atlas, "disc").GetProperty("density").GetSingle());
        Assert.False(Region(atlas, "disc").TryGetProperty("borders", out _));
    }

    [Fact]
    public void Metadata_NamesAndPatterns_IgnoreCase()
    {
        this.Sprite("Hero_Idle", Images.Rectangle(8, 8, 1, 1, 1));

        var atlas = this.Build(switches: this.Metadata("""{ "sprites": { "hero_?dle": { "density": 2 } } }"""));

        Assert.Equal(2f, Region(atlas, "Hero_Idle").GetProperty("density").GetSingle());
    }

    [Fact]
    public void Metadata_TakesCommentsAndTrailingCommas()
    {
        this.Sprite("hero", Images.Rectangle(8, 8, 1, 1, 1));

        var atlas = this.Build(switches: this.Metadata("""
            {
              "sprites": {
                // Kept at twice its size
                "hero": { "density": 2, "pivot": { "x": 0.5, "y": 1, }, /* its foot */ },
              },
            }
            """));

        var hero = Region(atlas, "hero");
        Assert.Equal(2f, hero.GetProperty("density").GetSingle());
        Assert.Equal(1f, hero.GetProperty("pivot").GetProperty("y").GetSingle());
    }

    [Theory]
    [InlineData("""{ "sprites": { "hero": { "density": 0 } } }""")] // Not positive
    [InlineData("""{ "sprites": { "hero": { "density": "2" } } }""")] // Not a number
    [InlineData("""{ "sprites": { "hero": { "scale": 2 } } }""")] // Unknown property
    [InlineData("""{ "sprites": { "hero": { "borders": { "middle": 2 } } } }""")] // Unknown side
    [InlineData("""{ "sprites": { "hero": { "borders": -1 } } }""")] // Negative
    [InlineData("""{ "sprites": { "hero": { "borders": [ 1, 2, 3, 4 ] } } }""")] // An array
    [InlineData("""{ "sprites": { "hero": { "pivot": { "x": 0.5 } } } }""")] // Half a pivot
    [InlineData("""{ "sprites": { "hero": { "pivot": { "x": 0.5, "x": 1 } } } }""")] // A side given twice, the other not
    [InlineData("""{ "sprites": { "hero": { "pivot": { "x": 0.5, "y": 1, "z": 0 } } } }""")] // More than x and y
    [InlineData("""{ "sprites": { "hero": { "pivot": { "x": "0.5", "y": 1 } } } }""")] // Not a number
    [InlineData("""{ "sprites": { "": { "density": 2 } } }""")] // An empty name
    [InlineData("""{ "sprites": { "hero": { "density": 2 } } } { }""")] // Something after the object
    [InlineData("""{ "sprites": { "hero": { "borders": { "left": 5, "right": 4 } } } }""")] // Wider than the sprite
    [InlineData("""{ "sprites": { "hero": { "outset": { "top": 4, "bottom": 4 } } } }""")] // No layout left
    [InlineData("""{ "sprites": { "hero": 2 } }""")] // Not an object
    [InlineData("""[ ]""")] // Not an object of names
    [InlineData("""{ "sprites": { "hero": { """)] // Not JSON
    [InlineData("""{ "sprites": [ ] }""")] // Sprites that aren't an object
    [InlineData("""{ "sprites": { }, "sprites": { } }""")] // Sprites twice
    public void Metadata_Malformed_FailsTheBuild(
        string json)
    {
        this.Sprite("hero", Images.Rectangle(8, 8, 1, 1, 1));

        var error = Assert.Throws<ContentBuildException>(() => this.Build(switches: this.Metadata(json)));

        // (For what's wrong with it, not for where its sprites are)
        Assert.DoesNotContain("top level", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("hero")] // A file from before the sprites were in "sprites"
    [InlineData("*")]
    [InlineData("padding")]
    [InlineData("Sprites")]
    public void Metadata_AnotherKeyBesideTheSprites_FailsTheBuild_SayingWhereSpritesGo(
        string key)
    {
        this.Sprite("hero", Images.Rectangle(8, 8, 1, 1, 1));

        var error = Assert.Throws<ContentBuildException>(() => this.Build(switches: this.Metadata($$"""{ "{{key}}": { "density": 2 } }""")));

        Assert.Contains($"'{key}'", error.Message, StringComparison.Ordinal);
        Assert.Contains($$"""{ "sprites": { "{{key}}": { ... } } }""", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Metadata_AnExactNameMatchingNoSprite_FailsTheBuild_APatternDoesnt()
    {
        this.Sprite("hero", Images.Rectangle(8, 8, 1, 1, 1));

        this.Build(switches: this.Metadata("""{ "sprites": { "villain_*": { "density": 2 } } }"""));

        var error = Assert.Throws<ContentBuildException>(() => this.Build(switches: this.Metadata("""{ "sprites": { "villain": { "density": 2 } } }""")));
        Assert.Contains("villain", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Metadata_AnEmptyList_IsNoMetadata()
    {
        this.Sprite("hero", Images.Rectangle(8, 8, 1, 1, 1));
        string list = this._directory.WriteFile("obj/atlas.metadata.txt", "");

        var hero = Region(this.Build(switches: ["--metadata-list", list]), "hero");

        Assert.False(hero.TryGetProperty("density", out _));
    }

    [Fact]
    public void NonAsciiRegionNames_AreWrittenAsTheyAre()
    {
        this.Sprite("été", Images.Rectangle(4, 4, 1, 1, 1));

        this.Build();

        Assert.Contains("\"été\"", File.ReadAllText(this._directory.Path_("out", "atlas.json")), StringComparison.Ordinal);
    }

    [Fact]
    public void DecodedPage_MatchesTheGolden()
    {
        this.Sprite("a", Images.Sample(9, 7));
        this.Sprite("b", Images.Rectangle(6, 6, 200, 100, 50, left: 1, top: 1, right: 5, bottom: 4));
        this.Sprite("c", Images.Sample(4, 11));

        this.Build(padding: 1, extrude: 1);

        string identity = ContentVersions.Of("ToolkitContentPipelineTextureAtlasVersion");
        Goldens.Check(ToolkitPaths.Tests, "atlas.page.pixels", identity, this.Page().Pixels);
        Goldens.Check(ToolkitPaths.Tests, "atlas.descriptor", identity, File.ReadAllBytes(this._directory.Path_("out", "atlas.json")));
    }
}
