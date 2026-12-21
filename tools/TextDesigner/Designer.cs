// Copyright (c) 2026 Hot Chai Games LLC. Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;
using DotGame.Framework;
using DotGame.Framework.Graphics;
using DotGame.Framework.Input;
using DotGame.Toolkit;
using DotGame.Toolkit.Fonts;
using DotGame.Toolkit.Graphics;

namespace DotGame.TextDesigner;

/// <summary>
/// The designer: the preview on the left, drawn by the toolkit's text renderer, and the inspector on the
/// right; a toolbar along the top.
/// </summary>
internal sealed class Designer : Game
{
    private const float ToolbarHeight = 44;
    private const float PanelWidth = 380;
    private const string StyleFilter = "textstyle;json";
    private const string FontFilter = "ttf;otf;ttc";
    private const string PictureFilter = "png;jpg;jpeg;webp";

    private readonly string? _startPath;

    private Style _style = new();
    private string? _path;
    private bool _isDirty;
    private readonly List<string> _undo = new();
    private readonly List<string> _redo = new();
    private string _lastJson = "";

    private SpriteFont _uiFont = null!;
    private Shader _textShader = null!;
    private Texture _white = null!;
    private Ui _ui = null!;

    // The style's font, built from its file
    private SpriteFont? _font;
    private FontBuild.Settings? _fontBuilt;
    private FontBuild.Settings? _fontWanted;
    private Task<FontBuild.Built>? _building;
    private DateTime _fontChangedAt;
    private string _fontFamily = "";

    private Picture? _background;
    private Picture? _reference;
    private string _status = "";
    private DateTime _statusAt;

    // The inspector
    private float _scroll;
    private int _selected;
    private int _dragLayer = -1;
    private float _dragLayerAt;
    private bool _isDraggingLayer;

    // The preview's view: the point of the pictures at its middle
    private Vector2 _viewCenter;
    private bool _isMovingText;
    private bool _isPanning;
    private Vector2 _dragFrom;
    private Vector2 _dragStartValue;

    public Designer(
        string? startPath)
    {
        this._startPath = startPath;
    }

    private float UiScale => MathF.Max(1, this.DisplayDpi / 96f);

    private Vector2 WindowSize => new Vector2(this.ClientBounds.Width, this.ClientBounds.Height) / this.UiScale;

    private Rectangle PreviewBounds => new Rectangle(0, ToolbarHeight, this.WindowSize.X - PanelWidth, this.WindowSize.Y - ToolbarHeight);

    private Rectangle PanelBounds => new Rectangle(this.WindowSize.X - PanelWidth, ToolbarHeight, PanelWidth, this.WindowSize.Y - ToolbarHeight);

    private static string RecoveryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DotGame.TextDesigner", "recovered.textstyle");

    protected override async Task OnStart()
    {
        this.InitializeToolkit();
        this._uiFont = await this.Content.LoadAsync<SpriteFont>("Fonts/Inter-Medium");
        this._textShader = await FontBuild.LoadTextShaderAsync(this.Content);
        this._white = this.Graphics.CreateTexture(new Vector2Int(1, 1), [Color32.FromRgba(255, 255, 255, 255)]);
        this._ui = new Ui(this._uiFont, this._white, this.Input.CreateTextInput());

        if (this._startPath is not null)
        {
            this.OpenStyle(this._startPath);
        }
        else if (File.Exists(RecoveryPath))
        {
            this.Apply(Style.FromJson(File.ReadAllText(RecoveryPath)), resetView: true);
            this.Status("Back where you left off.");
        }
        else
        {
            this.Apply(DefaultStyle(), resetView: true);
        }
    }

    private static Style DefaultStyle()
    {
        var style = new Style
        {
            Text = "Text Designer",
            HasGradient = true,
            GradientTop = new StyleColor(0xfff6c8),
            GradientBottom = new StyleColor(0xffc52e),
        };
        style.Layers.Add(new Layer { Name = "Outline", Color = new StyleColor(0x7a3a10), Width = 3, Corners = TextCorners.Round });
        style.Layers.Add(new Layer { Name = "Shadow", Color = new StyleColor(0x000000, 0.4f), Width = 3, OffsetY = 4, Softness = 3, Corners = TextCorners.Round });
        return style;
    }

    // ----- Files -----

    private void OpenStyle(
        string path)
    {
        try
        {
            var style = Style.FromJson(File.ReadAllText(path));
            string folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
            style.FontPath = Resolve(folder, style.FontPath);
            style.BackgroundPath = Resolve(folder, style.BackgroundPath);
            style.ReferencePath = Resolve(folder, style.ReferencePath);
            this._path = Path.GetFullPath(path);
            this._undo.Clear();
            this._redo.Clear();
            this.Apply(style, resetView: true);
            this._isDirty = false;
            this.Status($"Opened {Path.GetFileName(path)}.");
        }
        catch (Exception e) when (e is IOException or FormatException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            this.Status($"Couldn't open {Path.GetFileName(path)}: {e.Message}");
        }
    }

    private static string Resolve(
        string folder,
        string path) => string.IsNullOrEmpty(path) || Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(folder, path));

    private void Save()
    {
        if (this._path is null)
        {
            this.SaveAs();
            return;
        }

        try
        {
            string folder = Path.GetDirectoryName(this._path)!;
            var copy = this._style.Clone();
            copy.FontPath = Relative(folder, copy.FontPath);
            copy.BackgroundPath = Relative(folder, copy.BackgroundPath);
            copy.ReferencePath = Relative(folder, copy.ReferencePath);
            File.WriteAllText(this._path, copy.ToJson());
            this._isDirty = false;
            this.Status($"Saved {Path.GetFileName(this._path)}.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            this.Status($"Couldn't save: {e.Message}");
        }
    }

    private static string Relative(
        string folder,
        string path) => string.IsNullOrEmpty(path) ? path : Path.GetRelativePath(folder, path).Replace('\\', '/');

    private void SaveAs()
    {
        Native.SaveFile("Text style", StyleFilter, this._path ?? "", chosen =>
        {
            this._path = chosen.EndsWith(".textstyle", StringComparison.OrdinalIgnoreCase) || chosen.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? chosen : chosen + ".textstyle";
            this.Save();
        });
    }

    private void CopyCode()
    {
        Native.SetClipboard(CSharpExport.Write(this._style));
        this.Status("Copied the style as C#.");
    }

    private void Status(
        string text)
    {
        this._status = text;
        this._statusAt = DateTime.Now;
    }

    // ----- Changes and undo -----

    private void Apply(
        Style style,
        bool resetView)
    {
        this._style = style;
        this._selected = Math.Clamp(this._selected, 0, Math.Max(0, style.Layers.Count - 1));
        this.LoadPictures();
        if (resetView)
        {
            this.FitView();
        }

        this._lastJson = style.ToJson();
    }

    /// <summary>Shows the pictures whole, side by side, or the text alone when there are none.</summary>
    private void FitView()
    {
        var size = Vector2.Zero;
        if (this._background is { } b)
        {
            size = new Vector2(b.Width, b.Height);
        }

        if ((this._reference is { } r) && !this._style.ReferenceOver)
        {
            var origin = this.ReferenceOrigin();
            size = Vector2.Max(size, origin + new Vector2(r.Width, r.Height));
        }

        if (size == Vector2.Zero)
        {
            this._viewCenter = new Vector2(this._style.TextX, this._style.TextY);
            return;
        }

        var room = this.PreviewBounds;
        float zoom = MathF.Min((room.Width - 40) / size.X, (room.Height - 60) / size.Y);
        this._style.Zoom = Math.Clamp(MathF.Floor(zoom * 100) / 100, 0.1f, 4);
        this._viewCenter = size / 2;
    }

    /// <summary>After each frame's controls: a finished change goes on the undo list.</summary>
    private void TrackChanges()
    {
        if (this._ui.IsMouseDown || this._ui.IsEditingText)
        {
            return;
        }

        string json = this._style.ToJson();
        if (json == this._lastJson)
        {
            return;
        }

        this._undo.Add(this._lastJson);
        if (this._undo.Count > 200)
        {
            this._undo.RemoveAt(0);
        }

        this._redo.Clear();
        this._lastJson = json;
        this._isDirty = true;
        this.LoadPictures();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(RecoveryPath)!);
            File.WriteAllText(RecoveryPath, json);
        }
        catch (IOException)
        {
        }
    }

    private void Undo()
    {
        if (this._undo.Count == 0)
        {
            return;
        }

        this._redo.Add(this._lastJson);
        string json = this._undo[^1];
        this._undo.RemoveAt(this._undo.Count - 1);
        this.Apply(Style.FromJson(json), resetView: false);
        this._isDirty = true;
    }

    private void Redo()
    {
        if (this._redo.Count == 0)
        {
            return;
        }

        this._undo.Add(this._lastJson);
        string json = this._redo[^1];
        this._redo.RemoveAt(this._redo.Count - 1);
        this.Apply(Style.FromJson(json), resetView: false);
        this._isDirty = true;
    }

    private void LoadPictures()
    {
        this._background = this.Reload(this._background, this._style.BackgroundPath);
        this._reference = this.Reload(this._reference, this._style.ReferencePath);
    }

    private Picture? Reload(
        Picture? current,
        string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            current?.Dispose();
            return null;
        }

        if ((current is not null) && (current.Path == path))
        {
            return current;
        }

        current?.Dispose();
        try
        {
            return Picture.Load(path, this.Graphics);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            this.Status($"Couldn't open {Path.GetFileName(path)}: {e.Message}");
            return null;
        }
    }

    // ----- The font -----

    private void UpdateFont()
    {
        if (this._building is { IsCompleted: true } building)
        {
            this._building = null;
            if (building.IsCompletedSuccessfully)
            {
                var built = building.Result;
                this._font = FontBuild.CreateFont(built, this.Graphics, this._textShader);
                this._fontBuilt = built.Settings;
                this._fontFamily = built.Family;
                this.Status($"Built {built.Family} ({built.Settings.Format}, size {built.Settings.Size}).");
            }
            else
            {
                this._fontBuilt = this._fontWanted;
                this.Status($"Couldn't build the font: {building.Exception?.InnerException?.Message ?? building.Exception?.Message}");
            }
        }

        if (string.IsNullOrEmpty(this._style.FontPath))
        {
            return;
        }

        var wanted = new FontBuild.Settings(this._style.FontPath, this._style.FontFormat, this._style.FontSize, this._style.FontPxRange);
        if (wanted != this._fontWanted)
        {
            this._fontWanted = wanted;
            this._fontChangedAt = DateTime.Now;
        }

        // A moment after the settings stop changing (a size dragged builds once, at the end)
        if ((this._building is null) && (this._fontBuilt != wanted) && ((DateTime.Now - this._fontChangedAt).TotalSeconds > 0.35) && !this._ui.IsMouseDown)
        {
            this._building = FontBuild.BuildAsync(wanted);
            this.Status($"Building {Path.GetFileName(wanted.Path)}...");
        }
    }

    // ----- Input -----

    protected override void OnPointerEvent(
        PointerEvent e)
    {
        var position = e.Position / this.UiScale;
        this._ui.OnPointer(e, position);

        var preview = this.PreviewBounds;
        bool overPicker = this._ui.IsPickerOpen && this._ui.PickerBounds.Contains(position);
        if (overPicker)
        {
            return;
        }

        switch (e.Kind)
        {
            case PointerEventKind.Began when preview.Contains(position):
                if (this._ui.IsEyedropping && (e.Button == PointerButton.Left))
                {
                    if (this.SampleColor(position) is { } color)
                    {
                        this._ui.PickColor(color);
                        this.Status($"Picked {color.ToHex()}.");
                    }

                    this._ui.IsEyedropping = false;
                    return;
                }

                this._dragFrom = position;
                if (e.Button == PointerButton.Left)
                {
                    this._isMovingText = true;
                    this._dragStartValue = new Vector2(this._style.TextX, this._style.TextY);
                }
                else
                {
                    this._isPanning = true;
                    this._dragStartValue = this._viewCenter;
                }

                break;
            case PointerEventKind.Moved:
                var delta = (position - this._dragFrom) / this._style.Zoom;
                if (this._isMovingText)
                {
                    this._style.TextX = MathF.Round(this._dragStartValue.X + delta.X);
                    this._style.TextY = MathF.Round(this._dragStartValue.Y + delta.Y);
                }
                else if (this._isPanning)
                {
                    this._viewCenter = this._dragStartValue - delta;
                }

                break;
            case PointerEventKind.Ended:
            case PointerEventKind.Canceled:
                this._isMovingText = false;
                this._isPanning = false;
                break;
        }

        // The wheel over the preview zooms about the pointer
        if ((e.ScrollWheelDelta.Y != 0) && preview.Contains(position) && !this._isMovingText)
        {
            var before = this.ToWorld(position);
            float zoom = Math.Clamp(this._style.Zoom * MathF.Pow(1.15f, -e.ScrollWheelDelta.Y), 0.1f, 16f);
            this._style.Zoom = MathF.Round(zoom * 100) / 100;
            var after = this.ToWorld(position);
            this._viewCenter += before - after;
        }
    }

    protected override void OnKeyEvent(
        KeyEvent e)
    {
        this._ui.OnKey(e);
        if ((e.Kind != KeyEventKind.Pressed) || this._ui.IsEditingText)
        {
            return;
        }

        bool command = (e.Modifiers & (ModifierKeys.Control | ModifierKeys.Meta)) != 0;
        bool shift = (e.Modifiers & ModifierKeys.Shift) != 0;
        switch (e.Key)
        {
            case Key.Z when command && shift:
            case Key.Y when command:
                this.Redo();
                break;
            case Key.Z when command:
                this.Undo();
                break;
            case Key.S when command && shift:
                this.SaveAs();
                break;
            case Key.S when command:
                this.Save();
                break;
            case Key.O when command:
                Native.OpenFile("Open a text style", "Text style", StyleFilter, this.OpenStyle);
                break;
            case Key.C when command && shift:
                this.CopyCode();
                break;
            case Key.D when command:
                this.DuplicateLayer();
                break;
            case Key.Delete:
                this.DeleteLayer();
                break;
            case Key.Escape:
                this._ui.ClosePicker();
                this._ui.IsEyedropping = false;
                break;
        }
    }

    private Vector2 ToWorld(
        Vector2 ui)
    {
        var center = this.PreviewBounds.Center;
        return ((ui - center) / this._style.Zoom) + this._viewCenter;
    }

    private StyleColor? SampleColor(
        Vector2 ui)
    {
        var world = this.ToWorld(ui);
        if (this._reference is { } reference)
        {
            var at = this._style.ReferenceOver ? world : world - this.ReferenceOrigin();
            if (reference.GetColor((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y)) is { } c)
            {
                return c;
            }
        }

        return this._background?.GetColor((int)MathF.Floor(world.X), (int)MathF.Floor(world.Y));
    }

    private Vector2 ReferenceOrigin() => (this._background is { } b) ? new Vector2(b.Width + 24, 0) : Vector2.Zero;

    // ----- Layers -----

    private void AddLayer()
    {
        var layer = new Layer { Name = "Layer " + (this._style.Layers.Count + 1), Width = 2, Corners = TextCorners.Round };
        int at = Math.Clamp(this._selected, 0, this._style.Layers.Count);
        this._style.Layers.Insert(at, layer);
        this._selected = at;
    }

    private void DuplicateLayer()
    {
        if ((this._selected < 0) || (this._selected >= this._style.Layers.Count))
        {
            return;
        }

        var copy = this._style.Layers[this._selected].Clone();
        copy.Name += " copy";
        this._style.Layers.Insert(this._selected + 1, copy);
        this._selected++;
    }

    private void DeleteLayer()
    {
        if ((this._selected < 0) || (this._selected >= this._style.Layers.Count))
        {
            return;
        }

        this._style.Layers.RemoveAt(this._selected);
        this._selected = Math.Clamp(this._selected, 0, Math.Max(0, this._style.Layers.Count - 1));
    }

    // ----- Frames -----

    protected override void OnUpdate()
    {
        Native.Pump();
        if (this._ui is null)
        {
            return;
        }

        this.UpdateFont();
    }

    protected override void OnDraw()
    {
        this.Graphics.Clear(Ui.Back);
        if (this._ui is null)
        {
            return;
        }

        var batch = this.Graphics.SharedSpriteBatch;
        this.DrawPreview(batch);

        using (batch.Begin(Matrix3x2.CreateScale(this.UiScale)))
        {
            this._ui.Begin(batch);
            this.DrawInspector();
            this.DrawToolbar();
            this._ui.End();
        }

        this.TrackChanges();
    }

    private void DrawPreview(
        SpriteBatch batch)
    {
        var bounds = this.PreviewBounds;
        var center = bounds.Center;
        float zoom = this._style.Zoom;
        var transform = Matrix3x2.CreateTranslation(-this._viewCenter) * Matrix3x2.CreateScale(zoom) * Matrix3x2.CreateTranslation(center) * Matrix3x2.CreateScale(this.UiScale);

        using (batch.Begin(Matrix3x2.CreateScale(this.UiScale)))
        {
            batch.FillRectangle(bounds, this._style.BackgroundColor.ToColor());
        }

        using (batch.Begin(new SpriteBatchSettings { Transform = transform, Sampler = Sampler.LinearClamp }))
        {
            using var scissor = batch.UseScissor(new Rectangle(
                ((bounds.Left - center.X) / zoom) + this._viewCenter.X,
                ((bounds.Top - center.Y) / zoom) + this._viewCenter.Y,
                bounds.Width / zoom,
                bounds.Height / zoom));

            if (this._background is { } background)
            {
                batch.Draw(background.Texture, Vector2.Zero, Color.White);
            }

            if ((this._reference is { } reference) && !this._style.ReferenceOver)
            {
                batch.Draw(reference.Texture, this.ReferenceOrigin(), Color.White);
            }

            this.DrawText(batch);

            if ((this._reference is { } over) && this._style.ReferenceOver)
            {
                batch.Draw(over.Texture, Vector2.Zero, Color.White * this._style.ReferenceOpacity);
            }
        }
    }

    private void DrawText(
        SpriteBatch batch)
    {
        if (this._font is not { } font)
        {
            return;
        }

        var style = this._style;
        var layout = new TextLayout(font)
        {
            Text = style.Text,
            MaxWidth = (style.MaxWidth > 0) ? style.MaxWidth : null,
            Tracking = style.Tracking,
            LineSpacing = style.LineSpacing,
            Alignment = style.Alignment,
        };

        var lines = layout.Lines;
        if (lines.Count == 0)
        {
            return;
        }

        float blockWidth = (style.MaxWidth > 0) ? style.MaxWidth : layout.Size.X;
        float lineDistance = font.LineHeight * style.LineSpacing;
        float baseScale = ((style.FitWidth > 0) && (blockWidth > 0)) ? style.FitWidth / blockWidth : 1;
        var scale = new Vector2(baseScale * style.ScaleX, baseScale * style.ScaleY);

        // The block's middle: across, its width's; down, between the first and last lines' capitals
        float capMiddle = font.Ascender - (font.CapHeight / 2);
        var middle = new Vector2(blockWidth / 2, capMiddle + ((lines.Count - 1) * lineDistance / 2));
        var position = new Vector2(style.TextX, style.TextY);
        var rotation = Angle.FromDegrees(style.Rotation);
        var effects = style.ToEffects();
        var color = style.Color.ToColor();
        var arch = new Arch();

        TextLayers[] passes = effects.HasUnderlays ? [TextLayers.Underlays, TextLayers.Face] : [TextLayers.All];
        foreach (var pass in passes)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                float x = style.Alignment switch
                {
                    TextAlignment.Center => (blockWidth - line.Width) / 2,
                    TextAlignment.Right => blockWidth - line.Width,
                    _ => 0,
                };
                var origin = middle - new Vector2(x, i * lineDistance);
                var text = style.Text.AsSpan(line.Start, line.Length);
                if (style.ArchRadius != 0)
                {
                    arch.Middle = line.Width / 2;
                    arch.Radius = style.ArchRadius / MathF.Max(0.001f, scale.X);
                    batch.DrawString(font, text, arch, CharacterCursor.Start, position, color, style.Opacity, rotation, origin, scale, style.Tracking, effects, pass);
                }
                else
                {
                    batch.DrawString(font, text, position, color, style.Opacity, rotation, origin, scale, style.Tracking, effects, pass);
                }
            }
        }
    }

    // ----- The toolbar -----

    private void DrawToolbar()
    {
        var ui = this._ui;
        var bar = new Rectangle(0, 0, this.WindowSize.X, ToolbarHeight);
        ui.Region(bar);
        ui.Fill(bar, Ui.Panel);
        ui.Fill(new Rectangle(0, ToolbarHeight - 1, bar.Width, 1), Ui.Line);

        float x = 10;
        Rectangle Next(float width)
        {
            var r = new Rectangle(x, 8, width, ToolbarHeight - 16);
            x += width + 6;
            return r;
        }

        if (ui.Button("tb.open", Next(70), "Open..."))
        {
            Native.OpenFile("Open a text style", "Text style", StyleFilter, this.OpenStyle);
        }

        if (ui.Button("tb.save", Next(60), "Save", accent: this._isDirty))
        {
            this.Save();
        }

        if (ui.Button("tb.saveas", Next(84), "Save as..."))
        {
            this.SaveAs();
        }

        x += 8;
        if (ui.Button("tb.undo", Next(60), "Undo", enabled: this._undo.Count > 0))
        {
            this.Undo();
        }

        if (ui.Button("tb.redo", Next(60), "Redo", enabled: this._redo.Count > 0))
        {
            this.Redo();
        }

        x += 8;
        if (ui.Button("tb.copy", Next(104), "Copy as C#", accent: true))
        {
            this.CopyCode();
        }

        x += 8;
        string name = (this._path is null ? "Untitled" : Path.GetFileName(this._path)) + (this._isDirty ? "  (edited)" : "");
        ui.Text(name, new Vector2(x, ToolbarHeight / 2), Ui.Ink);
        x += ui.Measure(name) + 16;

        if ((this._status.Length > 0) && ((DateTime.Now - this._statusAt).TotalSeconds < 8))
        {
            float width = ui.Measure(this._status, 13);
            ui.Text(this._status, new Vector2(MathF.Max(x, bar.Right - width - 14), ToolbarHeight / 2), Ui.InkDim, 13);
        }

        // The zoom, at the preview's foot
        var preview = this.PreviewBounds;
        string zoom = $"{MathF.Round(this._style.Zoom * 100)}%   drag: move text   right-drag: pan   wheel: zoom";
        ui.Text(zoom, new Vector2(preview.X + 12, preview.Bottom - 14), Ui.InkDim, 12);
    }

    // ----- The inspector -----

    private void DrawInspector()
    {
        var ui = this._ui;
        var style = this._style;
        float d = style.DesignScale;

        ui.BeginPanel(this.PanelBounds, ref this._scroll);

        // The font
        ui.Heading("Font");
        string fontName = string.IsNullOrEmpty(style.FontPath) ? "Choose a font..." : Path.GetFileName(style.FontPath);
        var fontRow = ui.Columns(null, 1);
        if (ui.Button("font.open", fontRow[0], fontName))
        {
            Native.OpenFile("Open a font", "Fonts", FontFilter, path => this._style.FontPath = path);
        }

        if (this._fontFamily.Length > 0)
        {
            ui.Note(this._building is null ? this._fontFamily : this._fontFamily + " (building...)");
        }

        ui.Choice("Format", ref style.FontFormat, (GlyphFormat.Mtsdf, "MTSDF"), (GlyphFormat.Msdf, "MSDF"), (GlyphFormat.Sdf, "SDF"), (GlyphFormat.Bitmap, "Bitmap"));
        ui.Number("Size", ref style.FontSize, 1, 8, 256);
        if (style.FontFormat != GlyphFormat.Bitmap)
        {
            ui.Number("Pixel range", ref style.FontPxRange, 1, 2, 64);
            float reach = style.FontPxRange / 2 * d;
            ui.Note($"Underlays reach at most {reach:0.#} from the face.");
        }

        // The text
        ui.Heading("Text");
        ui.TextField("Text", ref style.Text, "Type the sample", multiline: true);
        ui.Number("Fit to width", ref style.FitWidth, 1, 0, 10000);
        ui.Number("Wrap width", ref style.MaxWidth, 1, 0, 10000, d);
        ui.Choice("Alignment", ref style.Alignment, (TextAlignment.Left, "Left"), (TextAlignment.Center, "Center"), (TextAlignment.Right, "Right"));
        ui.Number("Line spacing", ref style.LineSpacing, 0.01f, 0.2f, 4);

        // The drawing
        ui.Heading("Drawing");
        ui.ColorField("Color", ref style.Color);
        ui.Number("Opacity", ref style.Opacity, 0.01f, 0, 1);
        ui.Pair("Scale", ref style.ScaleX, ref style.ScaleY, 0.01f);
        ui.Number("Rotation", ref style.Rotation, 0.5f, -180, 180);
        ui.Number("Tracking", ref style.Tracking, 0.1f, display: d);
        ui.Number("Arch radius", ref style.ArchRadius, 5);
        ui.Note("Arch: 0 for none; negative arches down.");

        // The face
        ui.Heading("Face");
        ui.Toggle("Gradient", ref style.HasGradient);
        if (style.HasGradient)
        {
            ui.ColorField("Top", ref style.GradientTop);
            ui.ColorField("Bottom", ref style.GradientBottom);
        }

        ui.Number("Embolden", ref style.Embolden, 0.05f, display: d);
        ui.Number("Softness", ref style.Softness, 0.05f, 0, display: d);
        ui.Toggle("Sheen", ref style.HasSheen);
        if (style.HasSheen)
        {
            ui.ColorField("Sheen color", ref style.SheenColor);
            ui.Number("Position", ref style.SheenPosition, 1, display: d);
            ui.Number("Width", ref style.SheenWidth, 0.5f, 0, display: d);
            ui.Number("Angle", ref style.SheenAngle, 1, -80, 80);
            ui.Number("Strength", ref style.SheenStrength, 0.01f, 0, 1);
            ui.Number("Sheen softness", ref style.SheenSoftness, 0.01f, 0, 1);
        }

        // The underlays
        ui.Heading("Underlays");
        ui.Note("Nearest the face first. Drag to reorder.");
        var buttons = ui.Columns(null, 3);
        if (ui.Button("layer.add", buttons[0], "Add"))
        {
            this.AddLayer();
        }

        if (ui.Button("layer.dup", buttons[1], "Duplicate", enabled: style.Layers.Count > 0))
        {
            this.DuplicateLayer();
        }

        if (ui.Button("layer.del", buttons[2], "Delete", enabled: style.Layers.Count > 0))
        {
            this.DeleteLayer();
        }

        this.DrawLayerList();

        if ((this._selected >= 0) && (this._selected < style.Layers.Count))
        {
            var layer = style.Layers[this._selected];
            ui.Space(4);
            ui.TextField("Name", ref layer.Name);
            ui.ColorField("Color", ref layer.Color);
            ui.Toggle("Gradient", ref layer.HasGradient);
            if (layer.HasGradient)
            {
                ui.ColorField("Top", ref layer.GradientTop);
                ui.ColorField("Bottom", ref layer.GradientBottom);
            }

            ui.Number("Width", ref layer.Width, 0.05f, display: d);
            ui.Pair("Offset", ref layer.OffsetX, ref layer.OffsetY, 0.05f, d);
            ui.Number("Softness", ref layer.Softness, 0.05f, 0, display: d);
            ui.Choice("Corners", ref layer.Corners, (TextCorners.Round, "Round"), (TextCorners.Sharp, "Sharp"));
            if (layer.Corners == TextCorners.Sharp)
            {
                ui.Number("Miter limit", ref layer.MiterLimit, 0.1f, 1, 100);
            }
        }

        // The preview
        ui.Heading("Preview");
        var background = ui.Columns("Background", 2);
        if (ui.Button("bg.choose", background[0], string.IsNullOrEmpty(style.BackgroundPath) ? "Choose..." : Path.GetFileName(style.BackgroundPath)))
        {
            Native.OpenFile("Open a background picture", "Pictures", PictureFilter, path =>
            {
                this._style.BackgroundPath = path;
                this.LoadPictures();
                if (this._background is { } b)
                {
                    this._viewCenter = new Vector2(b.Width, b.Height) / 2;
                    this._style.TextX = b.Width / 2f;
                    this._style.TextY = b.Height / 2f;
                }
            });
        }

        if (ui.Button("bg.clear", background[1], "Clear", enabled: style.BackgroundPath.Length > 0))
        {
            style.BackgroundPath = "";
        }

        ui.ColorField("Behind it", ref style.BackgroundColor);
        var reference = ui.Columns("Reference", 2);
        if (ui.Button("ref.choose", reference[0], string.IsNullOrEmpty(style.ReferencePath) ? "Choose..." : Path.GetFileName(style.ReferencePath)))
        {
            Native.OpenFile("Open a reference picture", "Pictures", PictureFilter, path => this._style.ReferencePath = path);
        }

        if (ui.Button("ref.clear", reference[1], "Clear", enabled: style.ReferencePath.Length > 0))
        {
            style.ReferencePath = "";
        }

        ui.Choice("Shown", ref style.ReferenceOver, (false, "Beside"), (true, "Over"));
        if (style.ReferenceOver)
        {
            ui.Number("Opacity", ref style.ReferenceOpacity, 0.01f, 0, 1);
        }

        ui.Number("Zoom", ref style.Zoom, 0.05f, 0.1f, 16);

        // The code
        ui.Heading("Code");
        ui.Number("Design size", ref style.DesignSize, 1, 0, 512);
        ui.Note("0: distances as the font's own pixels.");
        ui.TextField("Distances", ref style.DistanceFormat, "{0}f");
        if (ui.Button("Copy as C#", accent: true))
        {
            this.CopyCode();
        }

        ui.EndPanel(ref this._scroll);
    }

    private void DrawLayerList()
    {
        var ui = this._ui;
        var layers = this._style.Layers;
        if (layers.Count == 0)
        {
            ui.Note("No underlays.");
            return;
        }

        const float Height = 26;
        float top = 0;
        for (int i = 0; i < layers.Count; i++)
        {
            var row = ui.Row(Height);
            if (i == 0)
            {
                top = row.Y;
            }

            if (!ui.IsVisible(row))
            {
                continue;
            }

            var layer = layers[i];
            bool selected = i == this._selected;
            bool hover = row.Contains(ui.Mouse) && !ui.IsPickerOpen;
            ui.FillRounded(row, 5, selected ? Ui.AccentDim : hover ? Ui.FieldHover : Ui.Field);

            var eye = new Rectangle(row.X + 4, row.Y + 3, 20, 20);
            var swatch = new Rectangle(eye.Right + 6, row.Y + 6, 14, 14);
            ui.Checker(swatch);
            ui.Fill(swatch, layer.Color.ToColor());
            ui.Outline(eye, Ui.Line);
            if (!layer.Hidden)
            {
                ui.Fill(new Rectangle(eye.X + 6, eye.Y + 6, 8, 8), Ui.Ink);
            }

            ui.Text(layer.Name, new Vector2(swatch.Right + 10, row.Y + (Height / 2)), layer.Hidden ? Ui.InkDim : Ui.Ink);
            string summary = $"{layer.Width * this._style.DesignScale:0.##}";
            if ((layer.OffsetX != 0) || (layer.OffsetY != 0))
            {
                summary += $"  y {layer.OffsetY * this._style.DesignScale:0.##}";
            }

            ui.Text(summary, new Vector2(row.Right - ui.Measure(summary, 12) - 10, row.Y + (Height / 2)), Ui.InkDim, 12);

            if (hover && ui.WasPressed)
            {
                if (eye.Contains(ui.Mouse))
                {
                    layer.Hidden = !layer.Hidden;
                }
                else
                {
                    this._selected = i;
                    this._dragLayer = i;
                    this._dragLayerAt = ui.Mouse.Y;
                    this._isDraggingLayer = false;
                }
            }
        }

        // Dragging a row to another place
        if (this._dragLayer >= 0)
        {
            if (MathF.Abs(ui.Mouse.Y - this._dragLayerAt) > 5)
            {
                this._isDraggingLayer = true;
            }

            int target = Math.Clamp((int)MathF.Floor((ui.Mouse.Y - top + (Height / 2)) / (Height + Ui.Gap)), 0, layers.Count);
            if (this._isDraggingLayer)
            {
                float y = top + (target * (Height + Ui.Gap)) - (Ui.Gap / 2) - 1;
                ui.Fill(new Rectangle(this.PanelBounds.X + 14, y, PanelWidth - 28, 2), Ui.Accent);
            }

            if (ui.WasReleased)
            {
                if (this._isDraggingLayer && (target != this._dragLayer) && (target != this._dragLayer + 1))
                {
                    var layer = layers[this._dragLayer];
                    layers.RemoveAt(this._dragLayer);
                    int at = target > this._dragLayer ? target - 1 : target;
                    layers.Insert(at, layer);
                    this._selected = at;
                }

                this._dragLayer = -1;
                this._isDraggingLayer = false;
            }
        }
    }
}
