# Atlases and animation

## Texture atlases

An atlas packs many images into one texture. Sprites from one texture
[draw together](https://github.com/hotchaipro/DotGame.Framework/blob/main/docs/guide/graphics.md#keeping-draws-cheap), and load in one request. The images of a folder make one atlas, named `spritesheet` unless `Name` says
otherwise:

```xml
<TextureAtlasContent Include="Content\Sprites\*.png">
  <Name>sprites</Name>
</TextureAtlasContent>
```

An atlas's items are its images, read by their bytes: one that isn't an image the packer reads
fails the build, naming it, except the atlas's own metadata file (below), which is never taken for
one, so an item may include a folder's every file. To leave other files out, include the images by
type; an atlas of more than one format lists each, separated by semicolons:

```xml
<TextureAtlasContent Include="Content\Sprites\*.png;Content\Sprites\*.jpg">
  <Name>sprites</Name>
</TextureAtlasContent>
```

Load the atlas, and get each image as a [`TextureRegion`](../api/TextureRegion.md) by its file's
name. Draw a region as you'd draw a texture:

```csharp
protected override async Task OnStart()
{
    this.InitializeToolkit();
    this.atlas = await this.Content.LoadAsync<TextureAtlas>("Sprites/sprites");
    this.heart = this.atlas.GetRegion("heart");
}

protected override void OnDraw()
{
    var spriteBatch = this.Graphics.SharedSpriteBatch;

    using var batch = spriteBatch.Begin();
    spriteBatch.Draw(this.heart, new Vector2(20, 20), Color.White);
}
```

Transparent borders are trimmed when packing, to fit more in, but a region still has its full logical
size, so the sprite draws where you expect.

### Metadata

What a sprite says about itself can be given with its atlas, in a JSON file: an `atlas.json` beside
the images, or the file the item's `AtlasMetadata` names (relative to the project). Each key in `sprites`
is a sprite's name, or a pattern with `*` and `?`:

```json
{
  "sprites": {
    "*":      { "density": 2 },
    "panel":  { "borders": 16, "outset": { "left": 6, "top": 0, "right": 6, "bottom": 12 } },
    "hero_*": { "pivot": { "x": 0.5, "y": 1 } }
  }
}
```

| Property | | On the region |
|---|---|---|
| `borders` | A nine-patch's borders, the parts that don't stretch: `{ "left", "top", "right", "bottom" }` in the image's pixels, or one number for all four | [`Borders`](../api/TextureRegion.md#borders) |
| `outset` | How far the image reaches past its layout bounds (a baked-in shadow), the same way | [`Outset`](../api/TextureRegion.md#outset) |
| `pivot` | Its pivot, `{ "x", "y" }` as shares of its size from its top-left corner: the origin a draw that gives none uses | [`Pivot`](../api/TextureRegion.md#pivot) |
| `density` | How many of its pixels make a unit (2 for art kept at twice the size it's shown): it's drawn at 1 / density | [`Density`](../api/TextureRegion.md#density) |

Each property comes from the most specific entry that has it: an exact name, then the pattern with the
most characters that aren't wildcards. So above, `panel` has its borders and outset and a density of
2. The file is checked as the atlas builds: an unknown property, a value that doesn't fit its image,
or an exact name the atlas has no image for (a picture renamed) fails the build. Changing the file
rebuilds the atlas. Beside `sprites` the file takes only a `$schema`, for editors, and any other key
fails the build: a file from an earlier preview, with its sprites at the top, needs them moved into
`sprites`.

The toolkit's draws honor them: `SpriteBatch.Draw` of a region, a nine-patch, a sprite animation and
the particle renderers draw it at 1 / its density, so it comes out at its `Size` (its `PixelSize` /
density), and a draw that gives no origin pivots on its pivot. A scale you pass multiplies the
density's. Source rectangles, origins and borders stay in the image's pixels.

```csharp
var hero = atlas.GetRegion("hero_idle");          // 256 x 256 pixels, density 2, pivot (0.5, 1)
spriteBatch.Draw(hero, position, Color.White);    // 128 x 128, its feet at position
```

### Compression

Atlases are lossless unless you set `Compression="Lossy"`, which suits painted art better than flat
icons. Atlas colors are premultiplied, and lossy WebP can push a color above its alpha along an edge,
which shows as speckle around light shapes on a light background. On a real icon atlas, quality 8 cut the
file to less than half with slight speckle, and quality 5 made it clearly visible. If you go lossy, check
the sprites on the backgrounds they'll be drawn over, and raise the `DotGameTextureAtlasPadding` property if
neighboring sprites bleed into each other.

A lower `LosslessQuality` is the safe middle: the atlas stays lossless, but its colors may move a
little where that saves bytes (`LosslessQuality="6"`: by 2 levels at most, of 255). It has no speckle
and keeps flat icons sharp, for a smaller saving than lossy. Atlases take their quality as textures do:
see Textures in the framework's content pipeline guide.

In Visual Studio, the [DotGame Toolkit extension](../../vs/README.md) shows an atlas's settings in its
folder's Properties window, and writes them to the item that includes the folder's images.

## Nine-patches

A [`NinePatch`](../api/NinePatch.md) stretches to any size while keeping its borders, the parts
that don't stretch, for panels and buttons:

```csharp
protected override async Task OnStart()
{
    this.InitializeToolkit();
    this.atlas = await this.Content.LoadAsync<TextureAtlas>("Sprites/sprites");
    this.panel = new NinePatch(this.atlas.GetRegion("panel"), new ThicknessInt(16, 16, 16, 16));
}

private void DrawPanel(SpriteBatch spriteBatch)
{
    this.panel.Draw(spriteBatch, new Rectangle(20, 20, 300, 120), Color.White);
}
```

The bounds needn't be whole pixels, so a panel can move or grow smoothly. A scale draws the caps at
another size, as for a picture kept at twice the size it's shown: `panel.Draw(spriteBatch, bounds,
Color.White, 0.5f)`. Caps too large for the bounds shrink evenly until they fit.

`NinePatch.FromRegion` uses the borders (and outset) a region's atlas gives it, in its metadata.

## Sprite animation

Frame-by-frame animation plays atlas regions in sequence. Name the frame images
`<animation>_<number>.png` (`run_0.png`, `run_1.png`, ...), add them to a `TextureAtlasContent` item, and
build animations from the loaded atlas:

```csharp
protected override async Task OnStart()
{
    this.InitializeToolkit();
    var atlas = await this.Content.LoadAsync<TextureAtlas>("Sprites/hero");
    this.idle = atlas.CreateAnimation("idle", framesPerSecond: 6);
    this.run = atlas.CreateAnimation("run", framesPerSecond: 12);
    this.hero = new SpriteAnimationPlayer(this.idle);
}

protected override void OnUpdate()
{
    this.hero.Play(this.isMoving ? this.run : this.idle);   // Only restarts when the animation changes
    this.hero.Update(this.Time.Delta);
}

protected override void OnDraw()
{
    var spriteBatch = this.Graphics.SharedSpriteBatch;

    using var batch = spriteBatch.Begin();
    spriteBatch.Draw(this.hero, this.position, Color.White, flip: this.facingLeft ? SpriteFlip.Horizontal : SpriteFlip.None);   // Mirrored in place
}
```

- A [`SpriteAnimation`](../api/SpriteAnimation.md) is shared and immutable. Each animated thing
  has its own [`SpriteAnimationPlayer`](../api/SpriteAnimationPlayer.md).
- Frames are ordered by number, so `run_2` comes before `run_10`. Every frame must have the same logical
  size, so export them at a fixed canvas size, and the atlas trims them.
- Playback is `Loop`, `Once`, which holds the last frame, or `PingPong`.
- To hold a frame longer, build the animation from `GetAnimationFrames` with a per-frame `Hold`, a
  multiple of one frame at the animation's frame rate: `new SpriteAnimationFrame(region, Hold: 4)`.
- `animation.GetFrame(time)` needs no player, for things that animate in lockstep.

### Acting on frames

`Play` returns a handle to that play. `When(frame, action)` runs an action whenever the play enters a
frame, for footsteps and hit frames. `Then(action)` runs when a `Once` animation finishes, so one can
chain into the next at the exact frame:

```csharp
private void Attack()
{
    this.hero.Play(this.swing)
        .When(2, () => this.HitEnemies())
        .Then(() => this.hero.Play(this.idle));
}
```

A play has one slot per frame and one for `Then`. Setting one again replaces it, and another `Play`, a
restart or `Stop` empties them, so there's nothing to unsubscribe.

The design and its reasoning are in
[sprite-animation.md](../architecture/sprite-animation.md).

## See also

- [`TextureAtlas`](../api/TextureAtlas.md), [`NinePatch`](../api/NinePatch.md),
  [`SpriteAnimationPlayer`](../api/SpriteAnimationPlayer.md)
- The toolkit sample's Atlases and Animation pages
