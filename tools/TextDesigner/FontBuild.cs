// Copyright (c) 2026 Hot Chai Games LLC. Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using DotGame.Framework;
using DotGame.Framework.Content;
using DotGame.Framework.Graphics;
using DotGame.Toolkit.ContentPipeline.BuildTool.Fonts;
using DotGame.Toolkit.Fonts;
using BuildFormat = DotGame.Toolkit.ContentPipeline.BuildTool.Fonts.GlyphFormat;
using FontFormat = DotGame.Toolkit.Fonts.GlyphFormat;

namespace DotGame.TextDesigner;

/// <summary>
/// Builds a sprite font from a font file as the content pipeline does, with its own code and glyphgen, in
/// the background, and makes it a <see cref="SpriteFont"/> drawn as a game's would be.
/// </summary>
internal static class FontBuild
{
    // Latin, Latin-1 and Latin Extended-A, Greek, Cyrillic, and the punctuation text uses
    private static readonly string Charset = BuildCharset();

    /// <summary>The settings a font is built with, to tell when it needs building again.</summary>
    public readonly record struct Settings(string Path, FontFormat Format, float Size, float PxRange);

    /// <summary>The font's glyphs and pages, built off the game thread.</summary>
    public sealed class Built
    {
        public required SpriteFontData Data { get; init; }

        public required List<(int Width, int Height, byte[] Rgba)> Pages { get; init; }

        public required Settings Settings { get; init; }

        public required string Family { get; init; }
    }

    private static string BuildCharset()
    {
        var chars = new System.Text.StringBuilder();
        void Range(int from, int to)
        {
            for (int c = from; c <= to; c++)
            {
                chars.Append((char)c);
            }
        }

        Range(0x20, 0x7E);
        Range(0xA0, 0x17F);
        Range(0x391, 0x3C9);
        Range(0x400, 0x45F);
        Range(0x2010, 0x2027);
        Range(0x2030, 0x203A);
        chars.Append("€™←↑→↓");
        return chars.ToString();
    }

    public static Task<Built> BuildAsync(
        Settings settings)
    {
        return Task.Run(() => Build(settings));
    }

    private static Built Build(
        Settings settings)
    {
        if (!File.Exists(settings.Path))
        {
            throw new FileNotFoundException($"The font '{settings.Path}' isn't there.", settings.Path);
        }

        string work = Path.Combine(Path.GetTempPath(), "dotgame-text-designer", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var options = new SpriteFontBuildOptions
            {
                GlyphGenExe = GlyphGenPath(),
                PrimaryFont = settings.Path,
                Charset = Charset,
                Size = settings.Size,
                PxRange = (settings.Format == FontFormat.Bitmap) ? 0 : settings.PxRange,
                Format = settings.Format switch
                {
                    FontFormat.Bitmap => BuildFormat.Bitmap,
                    FontFormat.Sdf => BuildFormat.Sdf,
                    FontFormat.Msdf => BuildFormat.Msdf,
                    _ => BuildFormat.Mtsdf,
                },
                Kerning = true,
                MaxPageWidth = 4096,
                MaxPageHeight = 4096,
                IntermediateDir = work,
                Name = "font",
            };

            var result = SpriteFontBuilder.Build(options, _ => { });
            if (result.Glyphs.Count == 0)
            {
                throw new InvalidOperationException("The font has none of the characters the designer asks for.");
            }

            var names = new List<string>();
            var pages = new List<(int, int, byte[])>();
            for (int i = 0; i < result.Pages.Count; i++)
            {
                names.Add("page" + i);
                pages.Add((result.Pages[i].Width, result.Pages[i].Height, result.Pages[i].Rgba));
            }

            string file = Path.Combine(work, "font.spritefont");
            SpriteFontBuilder.WriteSpriteFont(file, options, result, names);
            var data = SpriteFontReader.Read(File.ReadAllBytes(file));

            return new Built
            {
                Data = data,
                Pages = pages,
                Settings = settings,
                Family = (result.SourceFamilies.Count > 0) ? result.SourceFamilies[0] : Path.GetFileNameWithoutExtension(settings.Path),
            };
        }
        finally
        {
            try
            {
                Directory.Delete(work, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>Makes the font's textures and the font, on the game thread.</summary>
    public static SpriteFont CreateFont(
        Built built,
        GraphicsService graphics,
        Shader textShader)
    {
        var textures = new List<Texture>();
        foreach (var (width, height, rgba) in built.Pages)
        {
            textures.Add(graphics.CreateTexture(new Vector2Int(width, height), MemoryMarshal.Cast<byte, Color32>(rgba.AsSpan())));
        }

        return new SpriteFont(built.Data, textures, textShader);
    }

    /// <summary>The text shader every sprite font shares, from the designer's content.</summary>
    public static Task<Shader> LoadTextShaderAsync(
        ContentService content)
    {
        return content.LoadAsync<Shader>("_toolkit/Shaders/spritefont");
    }

    private static string GlyphGenPath()
    {
        string rid = RuntimeInformation.OSArchitecture == Architecture.Arm64
            ? (OperatingSystem.IsWindows() ? "win-arm64" : OperatingSystem.IsMacOS() ? "osx-arm64" : "linux-arm64")
            : (OperatingSystem.IsWindows() ? "win-x64" : OperatingSystem.IsMacOS() ? "osx-x64" : "linux-x64");
        string exe = OperatingSystem.IsWindows() ? "glyphgen.exe" : "glyphgen";
        string path = Path.Combine(AppContext.BaseDirectory, "glyphgen", rid, exe);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"glyphgen isn't beside the designer ({path}).", path);
        }

        return path;
    }
}
