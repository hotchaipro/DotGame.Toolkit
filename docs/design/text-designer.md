# Text Designer

A desktop tool, shipped with the toolkit as a .NET tool, for designing a text style by eye: pick a
font, stack underlays, tune every property with an inspector, and see the result drawn by the
toolkit's own text renderer as you change it. A style is saved as the designer's own file, and goes
into a game as C#, copied from the designer and pasted: nothing is read at run time.

Status: approved 2026-12-07. The designer is in `tools/TextDesigner` and builds from source, but it
has not been tested yet. Still to do: the checks, tests and README in the quality bar below, and
packaging it as a .NET tool, so `dotnet tool install` does not work yet.

## What it does

- **Font**: open any `.ttf` or `.otf`. The designer builds a sprite font from it in the background
  with the same code and `glyphgen` binary the content pipeline uses, so what it shows is what a game
  built with that font shows. The font's build settings are the content item's: format (MTSDF,
  MSDF, SDF, bitmap), size and pixel range.
- **Every feature of the font renderer** but the dynamic and per-character ones (later):
  - Face: color or gradient (top and bottom), embolden, softness, and a sheen (color, position,
    width, angle, strength, softness).
  - Underlays, as a list in draw order (the first nearest the face, as `TextEffects.Underlays` and
    a layers panel are): add, remove, duplicate, reorder by dragging, show or hide, name. Each:
    color or gradient, opacity, width, offset X and Y, softness, corners (round or sharp), miter
    limit.
  - Drawing: color, opacity, scale (X and Y, so a stretch), rotation, tracking.
  - Layout: several lines, a wrapping width, alignment, line spacing.
  - An arch (a radius, through `ICharacterAttributes`), since titles use one.
- **Preview**: the sample text over a background picture you choose (the art the text sits on), at
  any zoom, with a reference picture (a mock-up) beside it or laid over it at a set opacity.
- **Inspector**: numbers by typing, by dragging across the field, or with the arrow keys (Shift
  for a larger step); colors by hex, a picker (hue, saturation, value, opacity) or an eyedropper on
  the reference picture; undo and redo.
- **Files**: open and save a `.textstyle` file (JSON; the designer's own, not read by games); save
  writes over the file it was opened from, and the designer asks before closing with changes
  unsaved. File dialogs are SDL3's (`SDL_ShowOpenFileDialog`, `SDL_ShowSaveFileDialog`).
- **Into a game**: Copy as C# puts the style on the clipboard as code: the `TextEffects` with its
  underlays, and the drawing's tracking, scale and arch as comments or arguments, in the units the
  API takes, ready to paste.
- **Units**: every distance in pixels of the font's native size, as the API takes them, with an
  option to show and copy them at another design size.

No change to the toolkit's API.

## The tool

- `tools/TextDesigner`: a DotGame desktop app (SDL3), for Windows, macOS and Linux.
- Released as a .NET tool alongside the toolkit's packages: `dotnet tool install -g
  DotGame.TextDesigner`, then `dotgame-text-designer [file.textstyle]`.
- The inspector's controls (list, number field, slider, color field and picker, check box, button,
  text box, scroll) are the tool's own, drawn with the toolkit.
- Font building calls the pipeline tool's font code in process and runs `glyphgen` for the host.

## Quality bar for release

- Every feature listed above editable; a saved file reopens exactly (tests: save, open, compare,
  a file per feature), and the copied C# draws the same (a test compiles and renders it).
- What the preview draws matches the same style in a game pixel for pixel.
- A font builds in under 2 s; every edit redraws within a frame.
- Keyboard and mouse throughout; undo; nothing lost on closing without saving.
- Runs on Windows and macOS (checked by hand) and Linux (CI build).
- README with a walkthrough and screenshots.

## Later

- Dynamic effects (a moving sheen) and per-character attributes beyond the arch.
