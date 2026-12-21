// Copyright (c) 2026 Hot Chai Games LLC. Licensed under the MIT License.

using System.Threading.Tasks;
using DotGame.Framework.Desktop;

namespace DotGame.TextDesigner;

internal static class Program
{
    public static async Task Main(
        string[] args)
    {
        var engine = new DesktopGameEngine(new()
        {
            Title = "Text Designer",
            WindowSize = WindowSize.Fit(16f / 10f, maxScreenPercent: 85),
        });
        await engine.RunAsync(new Designer((args.Length > 0) ? args[0] : null));
    }
}
