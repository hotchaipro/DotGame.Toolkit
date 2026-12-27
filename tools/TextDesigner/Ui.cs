// Copyright (c) 2026 Hot Chai Games LLC. Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using DotGame.Framework;
using DotGame.Framework.Graphics;
using DotGame.Framework.Input;
using DotGame.Toolkit.Fonts;
using DotGame.Toolkit.Graphics;

namespace DotGame.TextDesigner;

/// <summary>
/// The designer's controls, drawn and answered in one pass a frame (immediate mode): each call draws a
/// control where the layout has got to and says whether the user changed its value.
/// </summary>
internal sealed class Ui
{
    // The look: a dark interface, so the text is what stands out
    public static readonly Color Back = Color.FromRgb(0x1b1e24);
    public static readonly Color Panel = Color.FromRgb(0x23272e);
    public static readonly Color Field = Color.FromRgb(0x2f343d);
    public static readonly Color FieldHover = Color.FromRgb(0x3a404b);
    public static readonly Color FieldActive = Color.FromRgb(0x444b58);
    public static readonly Color Line = Color.FromRgb(0x3b414c);
    public static readonly Color Accent = Color.FromRgb(0x4c8dff);
    public static readonly Color AccentDim = Color.FromRgb(0x2d5299);
    public static readonly Color Ink = Color.FromRgb(0xe7eaf0);
    public static readonly Color InkDim = Color.FromRgb(0x98a1b0);
    public static readonly Color Danger = Color.FromRgb(0xe0605a);

    public const float RowHeight = 28;
    public const float Gap = 6;
    public const float TextSize = 14;

    private readonly SpriteFont _font;
    private readonly Texture _white;
    private readonly TextInput _input;
    private SpriteBatch _batch = null!;

    // Input this frame
    private Vector2 _mouse;
    private bool _isDown;
    private bool _wasPressed;
    private bool _wasReleased;
    private float _wheel;
    private ModifierKeys _modifiers;
    private readonly List<Key> _keys = new();

    // Who has the mouse, and what's being typed into
    private string? _active;
    private Vector2 _pressAt;
    private float _startValue;
    private bool _moved;
    private string? _editing;
    private bool _editCommit;
    private bool _editCancel;

    // The section being laid out: a control's id is its label in its section, so two sections' Softness
    // (the face's and an underlay's) are two controls
    private string _scope = "";

    // The panel being laid out
    private Rectangle _panel;
    private float _y;
    private float _scroll;
    private float _contentBottom;
    private readonly List<Action> _overlays = new();

    // The color picker, open on one field
    private string? _pickerId;
    private Rectangle _pickerAnchor;
    private HsvColor _pickerHsv;
    private float _pickerAlpha;
    private int _pickerDrag;
    private bool _pickerChanged;

    public Ui(
        SpriteFont font,
        Texture white,
        TextInput input)
    {
        this._font = font;
        this._white = white;
        this._input = input;
        this._input.Submitted += (_, _) => this._editCommit = true;
        this._input.Canceled += (_, _) => this._editCancel = true;
    }

    public SpriteFont Font => this._font;

    public Vector2 Mouse => this._mouse;

    public bool IsMouseDown => this._isDown;

    public bool WasPressed => this._wasPressed;

    public bool WasReleased => this._wasReleased;

    public float Wheel => this._wheel;

    public ModifierKeys Modifiers => this._modifiers;

    public bool IsShift => (this._modifiers & ModifierKeys.Shift) != 0;

    /// <summary>Whether a control has the mouse or the keyboard: the preview leaves it alone then.</summary>
    public bool IsBusy => (this._active is not null) || (this._editing is not null) || (this._pickerId is not null);

    public bool IsEditingText => this._editing is not null;

    public bool IsPickerOpen => this._pickerId is not null;

    public Rectangle PickerBounds => this.GetPickerBounds();

    /// <summary>Set while the eyedropper is waiting for a click: a color picked on the preview goes to the picker.</summary>
    public bool IsEyedropping { get; set; }

    // ----- The frame -----

    public void OnPointer(
        PointerEvent e,
        Vector2 position)
    {
        this._mouse = position;
        switch (e.Kind)
        {
            case PointerEventKind.Began:
                this._isDown = true;
                this._wasPressed = true;
                break;
            case PointerEventKind.Ended:
            case PointerEventKind.Canceled:
                this._isDown = false;
                this._wasReleased = true;
                break;
        }

        if (e.ScrollWheelDelta.Y != 0)
        {
            // (positive down, as the engine gives it: toward the end of a list)
            this._wheel += e.ScrollWheelDelta.Y;
        }
    }

    public void OnKey(
        KeyEvent e)
    {
        this._modifiers = e.Modifiers;
        if (e.Kind == KeyEventKind.Pressed)
        {
            this._keys.Add(e.Key);
        }
    }

    public void SetModifiers(
        ModifierKeys modifiers) => this._modifiers = modifiers;

    public bool WasKeyPressed(
        Key key) => this._keys.Contains(key);

    public void Begin(
        SpriteBatch batch)
    {
        this._batch = batch;
    }

    /// <summary>Draws what floats over the rest (the color picker), and lets the frame's input go.</summary>
    public void End()
    {
        foreach (var overlay in this._overlays)
        {
            overlay();
        }

        this._overlays.Clear();

        // A press nothing took closes the picker and ends typing
        if (this._wasPressed && (this._editing is not null) && (this._active != this._editing))
        {
            this._editCommit = true;
        }

        if (this._wasReleased)
        {
            this._active = null;
        }

        this._wasPressed = false;
        this._wasReleased = false;
        this._wheel = 0;
        this._keys.Clear();
    }

    // ----- Drawing -----

    public void Fill(
        Rectangle r,
        Color color) => this._batch.FillRectangle(r, color);

    public void FillRounded(
        Rectangle r,
        float radius,
        Color color)
    {
        radius = MathF.Min(radius, MathF.Min(r.Width, r.Height) / 2);
        if (radius < 0.5f)
        {
            this.Fill(r, color);
            return;
        }

        const int Steps = 5;
        Span<Vector2> points = stackalloc Vector2[4 * (Steps + 1)];
        int n = 0;
        void Corner(Span<Vector2> pts, Vector2 c, float start)
        {
            for (int i = 0; i <= Steps; i++)
            {
                float a = start + (MathF.PI / 2 * i / Steps);
                pts[n++] = c + (new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius);
            }
        }

        Corner(points, new Vector2(r.Right - radius, r.Top + radius), -MathF.PI / 2);
        Corner(points, new Vector2(r.Right - radius, r.Bottom - radius), 0);
        Corner(points, new Vector2(r.Left + radius, r.Bottom - radius), MathF.PI / 2);
        Corner(points, new Vector2(r.Left + radius, r.Top + radius), MathF.PI);
        this._batch.FillPolygon(points, color);
    }

    public void Outline(
        Rectangle r,
        Color color,
        float thickness = 1) => this._batch.DrawRectangle(r, color, thickness);

    public float Measure(
        string text,
        float size = TextSize) => this._font.MeasureString(text).X * (size / this._font.EmSize);

    public void Text(
        string text,
        Vector2 position,
        Color color,
        float size = TextSize)
    {
        // Placed by the capitals' middle, so text sits in the middle of a row
        float scale = size / this._font.EmSize;
        float capMiddle = (this._font.Ascender - (this._font.CapHeight / 2)) * scale;
        this._batch.DrawString(this._font, text, new Vector2(MathF.Round(position.X), MathF.Round(position.Y - capMiddle)), color, scale: new Vector2(scale));
    }

    public void TextIn(
        string text,
        Rectangle r,
        Color color,
        float size = TextSize,
        bool center = false,
        bool right = false)
    {
        float width = this.Measure(text, size);
        float x = center ? r.X + ((r.Width - width) / 2) : right ? r.Right - width - 8 : r.X + 8;
        this.Text(text, new Vector2(x, r.Y + (r.Height / 2)), color, size);
    }

    public void Checker(
        Rectangle r)
    {
        this.Fill(r, Color.FromRgb(0xcfd3da));
        const float Cell = 6;
        for (float y = r.Top; y < r.Bottom; y += Cell)
        {
            for (float x = r.Left + (((int)((y - r.Top) / Cell) % 2) * Cell); x < r.Right; x += Cell * 2)
            {
                this.Fill(new Rectangle(x, y, MathF.Min(Cell, r.Right - x), MathF.Min(Cell, r.Bottom - y)), Color.FromRgb(0x9aa0aa));
            }
        }
    }

    public void Gradient(
        Rectangle r,
        Color left,
        Color right,
        Color? bottomLeft = null,
        Color? bottomRight = null)
    {
        ReadOnlySpan<Vertex> v =
        [
            new(new Vector2(r.Left, r.Top), Vector2.Zero, left),
            new(new Vector2(r.Right, r.Top), Vector2.Zero, right),
            new(new Vector2(r.Right, r.Bottom), Vector2.Zero, bottomRight ?? right),
            new(new Vector2(r.Left, r.Top), Vector2.Zero, left),
            new(new Vector2(r.Right, r.Bottom), Vector2.Zero, bottomRight ?? right),
            new(new Vector2(r.Left, r.Bottom), Vector2.Zero, bottomLeft ?? left),
        ];
        this._batch.DrawTriangles(this._white, v);
    }

    // ----- Layout -----

    public void BeginPanel(
        Rectangle bounds,
        ref float scroll)
    {
        this._panel = bounds;
        this.Fill(bounds, Panel);
        if (bounds.Contains(this._mouse) && (this._wheel != 0) && !this.IsPickerOpen)
        {
            scroll += this._wheel * 40;
            this._wheel = 0;
        }

        this._scroll = scroll;
        this._y = bounds.Top + 12 - scroll;
        this._contentBottom = this._y;
    }

    /// <summary>Lays controls out in a region of their own (the toolbar), not in the panel.</summary>
    public void Region(
        Rectangle bounds) => this._panel = bounds;

    public void EndPanel(
        ref float scroll)
    {
        float content = this._y - (this._panel.Top + 12 - this._scroll) + 24;
        float most = MathF.Max(0, content - this._panel.Height);
        scroll = Math.Clamp(scroll, 0, most);

        // The scroll bar
        if (most > 0)
        {
            float track = this._panel.Height - 8;
            float thumb = MathF.Max(30, track * this._panel.Height / content);
            float at = this._panel.Top + 4 + ((track - thumb) * (scroll / most));
            this.FillRounded(new Rectangle(this._panel.Right - 7, at, 4, thumb), 2, Line);
        }
    }

    private float Left => this._panel.Left + 14;

    private float Width => this._panel.Width - 28;

    /// <summary>The next row's rectangle, across the panel.</summary>
    public Rectangle Row(
        float height = RowHeight)
    {
        var r = new Rectangle(this.Left, this._y, this.Width, height);
        this._y += height + Gap;
        return r;
    }

    public void Space(
        float height) => this._y += height;

    /// <summary>Whether a rectangle is in the panel's view (rows out of it aren't drawn).</summary>
    public bool IsVisible(
        Rectangle r) => (r.Bottom > this._panel.Top) && (r.Top < this._panel.Bottom);

    public void Heading(
        string text)
    {
        this._scope = text;
        this.Space(8);
        var r = this.Row(22);
        if (this.IsVisible(r))
        {
            this.Text(text.ToUpperInvariant(), new Vector2(r.X, r.Y + 11), InkDim, 12);
            this.Fill(new Rectangle(r.X + this.Measure(text.ToUpperInvariant(), 12) + 10, r.Y + 11, r.Width - this.Measure(text.ToUpperInvariant(), 12) - 10, 1), Line);
        }
    }

    public void Note(
        string text)
    {
        var r = this.Row(18);
        if (this.IsVisible(r))
        {
            this.Text(text, new Vector2(r.X, r.Y + 9), InkDim, 12);
        }
    }

    /// <summary>A row split into a label and the control's rectangle.</summary>
    private string Id(
        string label) => this._scope + "/" + label;

    private (Rectangle Label, Rectangle Control) LabeledRow(
        string label,
        float height = RowHeight)
    {
        var r = this.Row(height);
        float labelWidth = MathF.Min(118, r.Width * 0.38f);
        return (new Rectangle(r.X, r.Y, labelWidth, r.Height), new Rectangle(r.X + labelWidth, r.Y, r.Width - labelWidth, r.Height));
    }

    /// <summary>Several controls side by side in one row.</summary>
    public Rectangle[] Columns(
        string? label,
        int count,
        float height = RowHeight)
    {
        Rectangle area;
        if (label is null)
        {
            area = this.Row(height);
        }
        else
        {
            var (l, c) = this.LabeledRow(label, height);
            if (this.IsVisible(l))
            {
                this.Text(label, new Vector2(l.X, l.Y + (l.Height / 2)), InkDim);
            }

            area = c;
        }

        var result = new Rectangle[count];
        float w = (area.Width - (Gap * (count - 1))) / count;
        for (int i = 0; i < count; i++)
        {
            result[i] = new Rectangle(area.X + (i * (w + Gap)), area.Y, w, area.Height);
        }

        return result;
    }

    // ----- Controls -----

    private bool Hover(
        Rectangle r) => r.Contains(this._mouse) && this._panel.Contains(this._mouse) && !this.IsOverPicker();

    private bool IsOverPicker() => this.IsPickerOpen && this.GetPickerBounds().Contains(this._mouse);

    public bool Button(
        string id,
        Rectangle r,
        string label,
        bool accent = false,
        bool enabled = true)
    {
        if (!this.IsVisible(r))
        {
            return false;
        }

        bool hover = enabled && this.Hover(r);
        if (hover && this._wasPressed)
        {
            this._active = id;
        }

        bool pressing = this._active == id;
        var color = !enabled ? Field : accent ? (pressing ? AccentDim : hover ? Color.Lerp(Accent, Color.White, 0.12f) : Accent) : (pressing ? FieldActive : hover ? FieldHover : Field);
        this.FillRounded(r, 5, color);
        this.TextIn(label, r, enabled ? Ink : InkDim, center: true);
        return pressing && this._wasReleased && hover;
    }

    public bool Button(
        string label,
        bool accent = false) => this.Button(this.Id(label), this.Row(), label, accent);

    public bool Toggle(
        string id,
        Rectangle r,
        string label,
        ref bool value)
    {
        if (!this.IsVisible(r))
        {
            return false;
        }

        bool hover = this.Hover(r);
        if (hover && this._wasPressed)
        {
            this._active = id;
        }

        var box = new Rectangle(r.X, r.Y + ((r.Height - 18) / 2), 18, 18);
        this.FillRounded(box, 4, value ? Accent : (hover ? FieldHover : Field));
        if (value)
        {
            this._batch.DrawLine(new Vector2(box.X + 4, box.Y + 9.5f), new Vector2(box.X + 7.5f, box.Y + 13), Color.White, 2);
            this._batch.DrawLine(new Vector2(box.X + 7.5f, box.Y + 13), new Vector2(box.X + 14, box.Y + 5), Color.White, 2);
        }

        this.Text(label, new Vector2(box.Right + 8, r.Y + (r.Height / 2)), Ink);
        if ((this._active == id) && this._wasReleased && hover)
        {
            value = !value;
            return true;
        }

        return false;
    }

    public bool Toggle(
        string label,
        ref bool value) => this.Toggle(this.Id(label), this.Row(), label, ref value);

    /// <summary>One of a few choices, as a row of segments.</summary>
    public bool Choice<T>(
        string label,
        ref T value,
        params (T Value, string Text)[] choices)
        where T : struct
    {
        var cells = this.Columns(label, choices.Length);
        bool changed = false;
        for (int i = 0; i < choices.Length; i++)
        {
            var r = cells[i];
            if (!this.IsVisible(r))
            {
                continue;
            }

            bool selected = EqualityComparer<T>.Default.Equals(value, choices[i].Value);
            string id = this.Id(label) + "#" + i;
            bool hover = this.Hover(r);
            if (hover && this._wasPressed)
            {
                this._active = id;
            }

            this.FillRounded(r, 5, selected ? Accent : (hover ? FieldHover : Field));
            this.TextIn(choices[i].Text, r, selected ? Color.White : Ink, center: true);
            if ((this._active == id) && this._wasReleased && hover && !selected)
            {
                value = choices[i].Value;
                changed = true;
            }
        }

        return changed;
    }

    /// <summary>
    /// A number: drag across it, turn the wheel over it, or click it to type; Shift for larger steps, Alt
    /// for smaller. With a range, a bar shows where it is in it.
    /// </summary>
    public bool Number(
        string id,
        Rectangle r,
        ref float value,
        float step = 0.1f,
        float min = float.NegativeInfinity,
        float max = float.PositiveInfinity,
        string? prefix = null,
        float display = 1)
    {
        if (!this.IsVisible(r))
        {
            return false;
        }

        bool changed = false;
        bool hover = this.Hover(r);
        int decimals = step >= 1 ? 0 : step >= 0.1f ? 1 : step >= 0.01f ? 2 : 3;
        float factor = this.IsShift ? 10 : ((this._modifiers & ModifierKeys.Alt) != 0) ? 0.1f : 1;

        if (this._editing == id)
        {
            this.FillRounded(r, 5, FieldActive);
            this.Outline(r, Accent);
            string shown = this._input.Text;
            this.TextIn(shown, r, Ink);
            if ((DateTime.Now.Millisecond / 500) == 0)
            {
                float caret = r.X + 8 + this.Measure(shown) + 1;
                this.Fill(new Rectangle(caret, r.Y + 6, 1.5f, r.Height - 12), Ink);
            }

            if (this.WasKeyPressed(Key.Up) || this.WasKeyPressed(Key.Down))
            {
                if (float.TryParse(this._input.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out float typed))
                {
                    typed += (this.WasKeyPressed(Key.Up) ? 1 : -1) * step * factor * display;
                    this._input.Text = Format(typed, decimals);
                }
            }

            if (this._editCommit || this._editCancel)
            {
                if (this._editCommit && float.TryParse(this._input.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out float typed))
                {
                    value = Math.Clamp(typed / display, min, max);
                    changed = true;
                }

                this.StopEditing();
            }

            return changed;
        }

        if (hover && this._wasPressed)
        {
            this._active = id;
            this._pressAt = this._mouse;
            this._startValue = value;
            this._moved = false;
        }

        if (this._active == id)
        {
            float dx = this._mouse.X - this._pressAt.X;
            if (MathF.Abs(dx) > 3)
            {
                this._moved = true;
            }

            if (this._moved && this._isDown)
            {
                float perPixel = step * factor * 0.5f;
                float next = Math.Clamp(this._startValue + (dx * perPixel), min, max);
                next = MathF.Round(next / (step * MathF.Min(factor, 1))) * (step * MathF.Min(factor, 1));
                if (next != value)
                {
                    value = next;
                    changed = true;
                }
            }

            if (this._wasReleased && !this._moved && hover)
            {
                this._editing = id;
                this._editCommit = false;
                this._editCancel = false;
                this._input.Text = Format(value * display, decimals);
                this._input.Bounds = r;
                this._input.Focus();
            }
        }
        else if (hover && (this._wheel != 0))
        {
            value = Math.Clamp(value - (MathF.Sign(this._wheel) * step * factor), min, max);
            this._wheel = 0;
            changed = true;
        }

        bool dragging = (this._active == id) && this._moved;
        this.FillRounded(r, 5, dragging ? FieldActive : hover ? FieldHover : Field);
        // (a bar for a share, as an opacity: a wide range has none, its bar would say nothing)
        if (!float.IsInfinity(min) && !float.IsInfinity(max) && (max > min) && ((max - min) <= 1))
        {
            float t = (value - min) / (max - min);
            this.FillRounded(new Rectangle(r.X, r.Y, r.Width * t, r.Height), 5, AccentDim);
        }

        if (prefix is not null)
        {
            this.Text(prefix, new Vector2(r.X + 8, r.Y + (r.Height / 2)), InkDim, 12);
        }

        this.TextIn(Format(value * display, decimals), r, Ink, right: true);
        return changed;
    }

    public bool Number(
        string label,
        ref float value,
        float step = 0.1f,
        float min = float.NegativeInfinity,
        float max = float.PositiveInfinity,
        float display = 1)
    {
        var cells = this.Columns(label, 1);
        return this.Number(this.Id(label), cells[0], ref value, step, min, max, null, display);
    }

    /// <summary>Two numbers side by side (an offset, a scale), each with its letter.</summary>
    public bool Pair(
        string label,
        ref float x,
        ref float y,
        float step = 0.1f,
        float display = 1,
        string first = "X",
        string second = "Y")
    {
        var cells = this.Columns(label, 2);
        bool changed = this.Number(this.Id(label) + ".x", cells[0], ref x, step, prefix: first, display: display);
        changed |= this.Number(this.Id(label) + ".y", cells[1], ref y, step, prefix: second, display: display);
        return changed;
    }

    private static string Format(
        float value,
        int decimals) => value.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    /// <summary>Text: click to type, Enter to keep it, Escape to leave it as it was.</summary>
    public bool TextField(
        string id,
        Rectangle r,
        ref string value,
        string placeholder = "",
        bool multiline = false)
    {
        if (!this.IsVisible(r))
        {
            return false;
        }

        bool hover = this.Hover(r);
        if (this._editing == id)
        {
            this.FillRounded(r, 5, FieldActive);
            this.Outline(r, Accent);
            string shown = this._input.Text;
            string last = shown.Contains('\n') ? shown[(shown.LastIndexOf('\n') + 1)..] : shown;
            this.TextIn(shown.Replace("\n", " / "), r, Ink);
            if ((DateTime.Now.Millisecond / 500) == 0)
            {
                float caret = MathF.Min(r.Right - 4, r.X + 8 + this.Measure(shown.Replace("\n", " / ")) + 1);
                this.Fill(new Rectangle(caret, r.Y + 6, 1.5f, r.Height - 12), Ink);
            }

            _ = last;
            if (this._editCommit || this._editCancel)
            {
                bool changed = this._editCommit && (this._input.Text != value);
                if (changed)
                {
                    value = this._input.Text;
                }

                this.StopEditing();
                return changed;
            }

            return false;
        }

        if (hover && this._wasPressed)
        {
            this._active = id;
        }

        if ((this._active == id) && this._wasReleased && hover)
        {
            this._editing = id;
            this._editCommit = false;
            this._editCancel = false;
            this._input.IsMultiline = multiline;
            this._input.Text = value;
            this._input.Bounds = r;
            this._input.Focus();
        }

        this.FillRounded(r, 5, hover ? FieldHover : Field);
        bool empty = string.IsNullOrEmpty(value);
        this.TextIn(empty ? placeholder : value.Replace("\n", " / "), r, empty ? InkDim : Ink);
        return false;
    }

    public bool TextField(
        string label,
        ref string value,
        string placeholder = "",
        bool multiline = false)
    {
        var cells = this.Columns(label, 1);
        return this.TextField(this.Id(label), cells[0], ref value, placeholder, multiline);
    }

    private void StopEditing()
    {
        this._editing = null;
        this._editCommit = false;
        this._editCancel = false;
        this._input.Unfocus();
        this._input.IsMultiline = false;
    }

    /// <summary>A color: its swatch opens the picker; its hex can be typed.</summary>
    public bool ColorField(
        string id,
        Rectangle r,
        ref StyleColor value)
    {
        if (!this.IsVisible(r))
        {
            return false;
        }

        bool changed = false;
        var swatch = new Rectangle(r.X, r.Y, 44, r.Height);
        var hexBox = new Rectangle(swatch.Right + Gap, r.Y, r.Width - swatch.Width - Gap, r.Height);

        bool hover = this.Hover(swatch);
        if (hover && this._wasPressed)
        {
            this._active = id + ".swatch";
        }

        if ((this._active == id + ".swatch") && this._wasReleased && hover)
        {
            if (this._pickerId == id)
            {
                this._pickerId = null;
            }
            else
            {
                this._pickerId = id;
                this._pickerHsv = HsvColor.FromColor(Color.FromRgb(value.Rgb));
                this._pickerAlpha = value.Alpha;
            }
        }

        this.Checker(swatch);
        this.Fill(swatch, value.ToColor());
        this.Outline(swatch, (this._pickerId == id) ? Accent : Line);

        string hex = value.ToHex();
        if (this.TextField(id + ".hex", hexBox, ref hex) && StyleColor.TryParse(hex, out var typed))
        {
            value = typed;
            if (this._pickerId == id)
            {
                this._pickerHsv = HsvColor.FromColor(Color.FromRgb(value.Rgb));
                this._pickerAlpha = value.Alpha;
            }

            changed = true;
        }

        if (this._pickerId == id)
        {
            this._pickerAnchor = swatch;
            if (this._pickerChanged)
            {
                var rgb = this._pickerHsv.ToColor();
                value = StyleColor.FromBytes((int)MathF.Round(rgb.R * 255), (int)MathF.Round(rgb.G * 255), (int)MathF.Round(rgb.B * 255), this._pickerAlpha);
                this._pickerChanged = false;
                changed = true;
            }

            this._overlays.Add(this.DrawPicker);
        }

        return changed;
    }

    public bool ColorField(
        string label,
        ref StyleColor value)
    {
        var cells = this.Columns(label, 1);
        return this.ColorField(this.Id(label), cells[0], ref value);
    }

    /// <summary>Gives the open picker a color, from the eyedropper.</summary>
    public void PickColor(
        StyleColor color)
    {
        if (this._pickerId is null)
        {
            return;
        }

        this._pickerHsv = HsvColor.FromColor(Color.FromRgb(color.Rgb));
        this._pickerChanged = true;
    }

    public void ClosePicker() => this._pickerId = null;

    private Rectangle GetPickerBounds()
    {
        const float W = 236;
        const float H = 300;
        float x = this._pickerAnchor.X;
        float y = this._pickerAnchor.Bottom + 4;
        if (y + H > this._panel.Bottom)
        {
            y = this._pickerAnchor.Top - H - 4;
        }

        return new Rectangle(MathF.Min(x, this._panel.Right - W - 4), MathF.Max(4, y), W, H);
    }

    private void DrawPicker()
    {
        var b = this.GetPickerBounds();
        this.FillRounded(new Rectangle(b.X + 2, b.Y + 4, b.Width, b.Height), 8, Color.Black * 0.4f);
        this.FillRounded(b, 8, Back);
        this.Outline(b, Line);

        var square = new Rectangle(b.X + 12, b.Y + 12, b.Width - 24, 170);
        var hue = new Rectangle(b.X + 12, square.Bottom + 10, b.Width - 24, 16);
        var alpha = new Rectangle(b.X + 12, hue.Bottom + 10, b.Width - 24, 16);
        var dropper = new Rectangle(b.X + 12, alpha.Bottom + 12, b.Width - 24, RowHeight);
        var close = new Rectangle(b.X + 12, dropper.Bottom + 6, b.Width - 24, RowHeight);

        // Saturation across, value down
        var pure = new HsvColor(this._pickerHsv.H, 1, 1).ToColor();
        this.Gradient(square, Color.White, pure, Color.Black, Color.Black);
        this.Gradient(new Rectangle(square.X, square.Y, square.Width, square.Height), Color.Transparent, Color.Transparent, Color.Black, Color.Black);
        var dot = new Vector2(square.X + (this._pickerHsv.S * square.Width), square.Y + ((1 - this._pickerHsv.V) * square.Height));
        this._batch.DrawCircle(dot, 6, Color.White, 2);
        this._batch.DrawCircle(dot, 8, Color.Black * 0.5f, 1);

        // Hue, in six spans
        for (int i = 0; i < 6; i++)
        {
            var span = new Rectangle(hue.X + (hue.Width * i / 6), hue.Y, hue.Width / 6, hue.Height);
            this.Gradient(span, new HsvColor(i * 60, 1, 1).ToColor(), new HsvColor((i + 1) * 60 % 360, 1, 1).ToColor());
        }

        float hueX = hue.X + (this._pickerHsv.H / 360 * hue.Width);
        this.Fill(new Rectangle(hueX - 2, hue.Y - 2, 4, hue.Height + 4), Color.White);

        // Opacity
        this.Checker(alpha);
        var opaque = this._pickerHsv.ToColor();
        this.Gradient(alpha, Color.Transparent, opaque);
        float alphaX = alpha.X + (this._pickerAlpha * alpha.Width);
        this.Fill(new Rectangle(alphaX - 2, alpha.Y - 2, 4, alpha.Height + 4), Color.White);

        // Dragging in them
        if (this._wasPressed)
        {
            this._pickerDrag = square.Contains(this._mouse) ? 1 : hue.Contains(this._mouse) ? 2 : alpha.Contains(this._mouse) ? 3 : 0;
            if (this._pickerDrag != 0)
            {
                this._active = "picker";
            }
        }

        if (this._isDown && (this._pickerDrag != 0) && (this._active == "picker"))
        {
            switch (this._pickerDrag)
            {
                case 1:
                    this._pickerHsv = new HsvColor(
                        this._pickerHsv.H,
                        Math.Clamp((this._mouse.X - square.X) / square.Width, 0, 1),
                        1 - Math.Clamp((this._mouse.Y - square.Y) / square.Height, 0, 1));
                    break;
                case 2:
                    this._pickerHsv = new HsvColor(Math.Clamp((this._mouse.X - hue.X) / hue.Width, 0, 0.9999f) * 360, this._pickerHsv.S, this._pickerHsv.V);
                    break;
                case 3:
                    this._pickerAlpha = MathF.Round(Math.Clamp((this._mouse.X - alpha.X) / alpha.Width, 0, 1) * 100) / 100;
                    break;
            }

            this._pickerChanged = true;
        }

        if (this._wasReleased)
        {
            this._pickerDrag = 0;
        }

        // The eyedropper, and closing
        bool overDropper = dropper.Contains(this._mouse);
        this.FillRounded(dropper, 5, this.IsEyedropping ? Accent : overDropper ? FieldHover : Field);
        this.TextIn(this.IsEyedropping ? "Click the preview to pick..." : "Eyedropper", dropper, Ink, center: true);
        bool overClose = close.Contains(this._mouse);
        this.FillRounded(close, 5, overClose ? FieldHover : Field);
        this.TextIn("Done", close, Ink, center: true);
        if (this._wasPressed && overDropper)
        {
            this.IsEyedropping = !this.IsEyedropping;
            this._active = "picker";
        }
        else if (this._wasPressed && overClose)
        {
            this._pickerId = null;
            this.IsEyedropping = false;
            this._active = "picker";
        }
        else if (this._wasPressed && !b.Contains(this._mouse) && !this._pickerAnchor.Contains(this._mouse) && !this.IsEyedropping)
        {
            // A press outside closes it
            this._pickerId = null;
        }
    }
}
