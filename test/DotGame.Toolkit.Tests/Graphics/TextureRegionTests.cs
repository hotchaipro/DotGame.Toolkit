// Copyright (c) 2026 Hot Chai Games LLC. Licensed under the MIT License.

using System.Numerics;
using DotGame.Framework;
using DotGame.Framework.Graphics;
using DotGame.Toolkit.Graphics;
using Xunit;

namespace DotGame.Toolkit.Tests.Graphics;

public sealed class TextureRegionTests
{
    private static readonly Texture Page = TestTextures.Create(512, 256);

    private static readonly ITextureSource PageSource = Page.AsSource();

    // Over a plain texture

    [Fact]
    public void Region_ViewsAPartOfTheTexture()
    {
        var rectangle = new RectangleInt(10, 20, 30, 40);

        var region = new TextureRegion(PageSource, rectangle);

        Assert.Same(Page, region.Texture);
        Assert.Equal(rectangle, region.Bounds);
        Assert.Equal(rectangle, region.PackedFrame);
        Assert.Equal(new Vector2Int(30, 40), region.PixelSize);
        Assert.Equal(new Vector2(30, 40), region.Size);
        Assert.Null(region.Borders);
        Assert.Null(region.Outset);
    }

    [Fact]
    public void Region_MayCoverTheWholeTexture()
    {
        var bounds = new RectangleInt(0, 0, 512, 256);

        Assert.Equal(bounds, new TextureRegion(PageSource, bounds).PackedFrame);
    }

    [Theory]
    [InlineData(0, 0, 0, 10)]
    [InlineData(0, 0, 10, 0)]
    [InlineData(0, 0, -1, 10)]
    [InlineData(-1, 0, 10, 10)]
    [InlineData(0, -1, 10, 10)]
    [InlineData(503, 0, 10, 10)]
    [InlineData(0, 247, 10, 10)]
    public void Region_RejectsARectangleThatIsEmptyOrOutsideTheTexture(
        int x,
        int y,
        int width,
        int height)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TextureRegion(PageSource, new RectangleInt(x, y, width, height)));
    }

    [Fact]
    public void Constructors_RejectANullSource()
    {
        var rectangle = new RectangleInt(0, 0, 1, 1);

        Assert.Throws<ArgumentNullException>(() => new TextureRegion(null!, rectangle));
        Assert.Throws<ArgumentNullException>(() => new TextureRegion(null!, rectangle, rectangle));
    }

    // Trimmed

    [Fact]
    public void Trimmed_KeepsItsLogicalRectangleAndFrame()
    {
        var logical = new RectangleInt(100, 100, 50, 60);
        var frame = new RectangleInt(110, 120, 20, 30);

        var region = new TextureRegion(PageSource, logical, frame);

        Assert.Equal(logical, region.Bounds);
        Assert.Equal(frame, region.PackedFrame);
        Assert.Equal(new Vector2Int(50, 60), region.PixelSize);
    }

    [Fact]
    public void Trimmed_LogicalRectangle_MayExtendPastTheTexture()
    {
        // A sprite packed against the page's corner has only its frame on the page
        var region = new TextureRegion(PageSource, new RectangleInt(-5, -5, 20, 20), new RectangleInt(0, 0, 10, 10));

        Assert.Equal(new Vector2Int(20, 20), region.PixelSize);
    }

    [Theory]
    [InlineData(0, 0, 0, 10)] // Empty
    [InlineData(0, 0, 10, 0)]
    [InlineData(95, 0, 10, 10)] // Past the logical rectangle
    [InlineData(-1, 0, 10, 10)]
    public void Trimmed_RejectsAFrameThatIsEmptyOrOutsideTheLogicalRectangle(
        int x,
        int y,
        int width,
        int height)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new TextureRegion(PageSource, new RectangleInt(0, 0, 100, 100), new RectangleInt(x, y, width, height)));
    }

    [Fact]
    public void Trimmed_RejectsAnEmptyLogicalRectangle()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new TextureRegion(PageSource, new RectangleInt(0, 0, 0, 10), new RectangleInt(0, 0, 1, 1)));
    }

    [Fact]
    public void Trimmed_RejectsAFrameOutsideTheTexture()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new TextureRegion(PageSource, new RectangleInt(500, 0, 100, 100), new RectangleInt(505, 0, 10, 10)));
    }

    [Fact]
    public void Metadata_IsKept()
    {
        var rectangle = new RectangleInt(0, 0, 100, 100);
        var borders = new ThicknessInt(1, 2, 3, 4);
        var outset = new ThicknessInt(5, 6, 7, 8);

        Assert.Equal(borders, new TextureRegion(PageSource, rectangle) { Borders = borders }.Borders);

        var region = new TextureRegion(PageSource, rectangle) { Borders = borders, Outset = outset };
        Assert.Equal(borders, region.Borders);
        Assert.Equal(outset, region.Outset);
    }

    [Fact]
    public void DensityAndPivot_AreKept_DensityOneWhenNotGiven()
    {
        var rectangle = new RectangleInt(0, 0, 100, 100);

        var plain = new TextureRegion(PageSource, rectangle);
        Assert.Equal(1f, plain.Density);
        Assert.Equal(Vector2.Zero, plain.Pivot);

        var region = new TextureRegion(PageSource, rectangle) { Density = 2f, Pivot = new Vector2(0.5f, 1f) };
        Assert.Equal(2f, region.Density);
        Assert.Equal(new Vector2(0.5f, 1f), region.Pivot);
    }

    [Fact]
    public void ARegionOfARegion_KeepsItsDensity_UnlessGivenOne()
    {
        var parent = new TextureRegion(PageSource, new RectangleInt(0, 0, 100, 100)) { Density = 2f, Pivot = new Vector2(0.5f, 0.5f) };

        var child = new TextureRegion(parent, new RectangleInt(10, 10, 20, 20));
        Assert.Equal(2f, child.Density);
        Assert.Equal(Vector2.Zero, child.Pivot);

        Assert.Equal(3f, new TextureRegion(parent, new RectangleInt(10, 10, 20, 20)) { Density = 3f }.Density);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void Density_MustBeAPositiveNumber(
        float density)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TextureRegion(PageSource, new RectangleInt(0, 0, 10, 10)) { Density = density });
    }

    // Regions of regions

    [Fact]
    public void Nested_ComposesWithItsParent_AndPointsAtTheTexture()
    {
        var parent = new TextureRegion(PageSource, new RectangleInt(100, 50, 80, 80));

        var region = new TextureRegion(parent, new RectangleInt(10, 20, 30, 40));

        Assert.Same(Page, region.Texture);
        Assert.Equal(new RectangleInt(110, 70, 30, 40), region.Bounds);
        Assert.Equal(new RectangleInt(110, 70, 30, 40), region.PackedFrame);
    }

    [Theory]
    [InlineData(-1, 0, 10, 10)]
    [InlineData(0, -1, 10, 10)]
    [InlineData(71, 0, 10, 10)]
    [InlineData(0, 71, 10, 10)]
    public void Nested_RejectsARectangleOutsideItsParent(
        int x,
        int y,
        int width,
        int height)
    {
        var parent = new TextureRegion(PageSource, new RectangleInt(100, 50, 80, 80));

        Assert.Throws<ArgumentOutOfRangeException>(() => new TextureRegion(parent, new RectangleInt(x, y, width, height)));
    }

    [Fact]
    public void Nested_OverATrimmedParent_ClipsItsFrameToThePixels()
    {
        var parent = new TextureRegion(PageSource, new RectangleInt(100, 100, 50, 50), new RectangleInt(110, 120, 20, 20));

        var region = new TextureRegion(parent, new RectangleInt(0, 0, 25, 25));

        // Logically where it was asked for, with only the pixels that exist
        Assert.Equal(new RectangleInt(100, 100, 25, 25), region.Bounds);
        Assert.Equal(new RectangleInt(110, 120, 15, 5), region.PackedFrame);
    }

    [Fact]
    public void Nested_InATrimmedAwayPart_IsRejected()
    {
        var parent = new TextureRegion(PageSource, new RectangleInt(100, 100, 50, 50), new RectangleInt(110, 120, 20, 20));

        Assert.Throws<ArgumentOutOfRangeException>(() => new TextureRegion(parent, new RectangleInt(0, 0, 5, 5)));
    }

    [Fact]
    public void NestedTrimmed_ComposesBothRectangles()
    {
        var parent = new TextureRegion(PageSource, new RectangleInt(100, 50, 80, 80));

        var region = new TextureRegion(parent, new RectangleInt(10, 10, 40, 40), new RectangleInt(15, 20, 10, 5));

        Assert.Equal(new RectangleInt(110, 60, 40, 40), region.Bounds);
        Assert.Equal(new RectangleInt(115, 70, 10, 5), region.PackedFrame);
    }

    [Fact]
    public void NestedTrimmed_OverATrimmedParent_ClipsItsFrame()
    {
        var parent = new TextureRegion(PageSource, new RectangleInt(100, 100, 50, 50), new RectangleInt(110, 120, 20, 20));

        var region = new TextureRegion(parent, new RectangleInt(0, 0, 40, 40), new RectangleInt(5, 15, 30, 10));

        Assert.Equal(new RectangleInt(110, 120, 20, 5), region.PackedFrame);
    }

    [Fact]
    public void NestedTrimmed_RejectsAFrameInATrimmedAwayPart_OrOutsideTheParent()
    {
        var parent = new TextureRegion(PageSource, new RectangleInt(100, 100, 50, 50), new RectangleInt(110, 120, 20, 20));

        Assert.Throws<ArgumentOutOfRangeException>(
            () => new TextureRegion(parent, new RectangleInt(0, 0, 40, 40), new RectangleInt(0, 0, 5, 5)));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new TextureRegion(parent, new RectangleInt(0, 0, 100, 100), new RectangleInt(45, 45, 10, 10)));
    }

    [Fact]
    public void Region_OfACustomSource_IsInTheSourcesCoordinates()
    {
        var source = new OffsetSource(Page, new RectangleInt(100, 100, 50, 50));

        var region = new TextureRegion(source, new RectangleInt(10, 20, 30, 20));

        Assert.Same(Page, region.Texture);
        Assert.Equal(new RectangleInt(110, 120, 30, 20), region.Bounds);
        Assert.Equal(new RectangleInt(110, 120, 30, 20), region.PackedFrame);
    }

    private sealed class OffsetSource(
        Texture texture,
        RectangleInt rectangle) : ITextureSource
    {
        public Texture Texture { get; } = texture;

        public RectangleInt PackedFrame { get; } = rectangle;

        public RectangleInt Bounds { get; } = rectangle;

        public float Density { get; init; } = 1f;

        public System.Numerics.Vector2 Pivot { get; init; }

        public Vector2Int PixelSize => new Vector2Int(this.Bounds.Width, this.Bounds.Height);

        public System.Numerics.Vector2 Size => new System.Numerics.Vector2(this.Bounds.Width / this.Density, this.Bounds.Height / this.Density);
    }

    // Outset

    [Fact]
    public void WithOutset_DeflatesTheLogicalRectangle_AndKeepsTheFrame()
    {
        var rectangle = new RectangleInt(10, 20, 100, 100);
        var region = new TextureRegion(PageSource, rectangle);

        var outset = region.WithOutset(new ThicknessInt(1, 2, 3, 4));

        Assert.Equal(new RectangleInt(11, 22, 96, 94), outset.Bounds);
        Assert.Equal(rectangle, outset.PackedFrame);
        Assert.Equal(new Vector2Int(96, 94), outset.PixelSize);
        Assert.Same(Page, outset.Texture);
    }

    [Fact]
    public void WithOutset_DrawsThePixelsOutsideTheLogicalBounds()
    {
        var region = new TextureRegion(PageSource, new RectangleInt(10, 20, 100, 100)).WithOutset(new ThicknessInt(5));
        var batch = new RecordingBatch();

        batch.Batch.Draw(region, new System.Numerics.Vector2(50, 60), Color.White);

        var call = Assert.Single(batch.Calls);
        Assert.Equal(new Rectangle(10, 20, 100, 100), call.Source);
        Assert.Equal(45, call.Left);
        Assert.Equal(55, call.Top);
        Assert.Equal(145, call.Right);
    }

    [Fact]
    public void WithOutset_Zero_IsTheSameRegion()
    {
        var region = new TextureRegion(PageSource, new RectangleInt(10, 20, 100, 100));

        Assert.Same(region, region.WithOutset(ThicknessInt.Zero));
    }

    [Fact]
    public void WithOutset_DropsBordersAndOutset_KeepsDensity()
    {
        var rectangle = new RectangleInt(0, 0, 100, 100);
        var region = new TextureRegion(PageSource, rectangle)
        {
            Borders = new ThicknessInt(1),
            Outset = new ThicknessInt(1),
            Density = 2f,
        };

        var outset = region.WithOutset(new ThicknessInt(1));

        Assert.Null(outset.Borders);
        Assert.Null(outset.Outset);
        Assert.Equal(2f, outset.Density);
    }

    [Fact]
    public void WithOutset_KeepsAPivotAtTheTopLeftCorner()
    {
        var region = new TextureRegion(PageSource, new RectangleInt(0, 0, 100, 100));

        Assert.Equal(Vector2.Zero, region.WithOutset(new ThicknessInt(10, 20, 30, 40)).Pivot);
    }

    [Theory]
    [InlineData(0.5f, 1f)]
    [InlineData(0f, 0.5f)]
    [InlineData(1f, 0f)]
    public void WithOutset_KeepsAnyOtherPivotAtItsPointOfThePicture(
        float x,
        float y)
    {
        var region = new TextureRegion(PageSource, new RectangleInt(0, 0, 100, 200)) { Density = 2f, Pivot = new Vector2(x, y) };
        var outset = region.WithOutset(new ThicknessInt(10, 20, 30, 40));

        // Uneven sides, so a pivot that kept its share would move the picture
        var before = new RecordingBatch();
        before.Batch.Draw(region, new Vector2(50, 60), Color.White);
        var after = new RecordingBatch();
        after.Batch.Draw(outset, new Vector2(50, 60), Color.White);

        var expected = Assert.Single(before.Calls);
        var actual = Assert.Single(after.Calls);
        Assert.Equal(expected.Source, actual.Source);
        Assert.Equal(expected.Left, actual.Left, 0.001f);
        Assert.Equal(expected.Top, actual.Top, 0.001f);
        Assert.Equal(expected.Right, actual.Right, 0.001f);
    }

    [Theory]
    [InlineData(-1, 0, 0, 0)]
    [InlineData(0, -1, 0, 0)]
    [InlineData(0, 0, -1, 0)]
    [InlineData(0, 0, 0, -1)]
    [InlineData(50, 0, 50, 0)] // Nothing left
    [InlineData(0, 60, 0, 60)]
    public void WithOutset_RejectsNegativeSides_AndLeavingNoSize(
        int left,
        int top,
        int right,
        int bottom)
    {
        var region = new TextureRegion(PageSource, new RectangleInt(0, 0, 100, 100));

        Assert.Throws<ArgumentOutOfRangeException>(() => region.WithOutset(new ThicknessInt(left, top, right, bottom)));
    }
}
