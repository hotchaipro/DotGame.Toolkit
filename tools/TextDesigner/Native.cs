// Copyright (c) 2026 Hot Chai Games LLC. Licensed under the MIT License.

extern alias Sdl;

using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Sdl::SDL3;

namespace DotGame.TextDesigner;

/// <summary>
/// What the designer asks of the system through SDL: the open and save dialogs, and the clipboard. A
/// dialog answers on another thread; its answer waits here until the game thread takes it.
/// </summary>
internal static class Native
{
    private static readonly ConcurrentQueue<Action> Answers = new();

    // Kept alive while SDL may call it
    private static readonly SDL.DialogFileCallback Callback = OnDialogAnswered;
    private static readonly ConcurrentDictionary<nint, Action<string>> Pending = new();
    private static long s_next;

    public static void OpenFile(
        string title,
        string filterName,
        string pattern,
        Action<string> chosen)
    {
        nint id = (nint)System.Threading.Interlocked.Increment(ref s_next);
        Pending[id] = chosen;
        var filters = new[] { new SDL.DialogFileFilter(filterName, pattern), new SDL.DialogFileFilter("All files", "*") };
        SDL.ShowOpenFileDialog(Callback, id, SDL.GetKeyboardFocus(), filters, filters.Length, null!, false);
        _ = title;
    }

    public static void SaveFile(
        string filterName,
        string pattern,
        string defaultPath,
        Action<string> chosen)
    {
        nint id = (nint)System.Threading.Interlocked.Increment(ref s_next);
        Pending[id] = chosen;
        var filters = new[] { new SDL.DialogFileFilter(filterName, pattern) };
        SDL.ShowSaveFileDialog(Callback, id, SDL.GetKeyboardFocus(), filters, filters.Length, string.IsNullOrEmpty(defaultPath) ? null! : defaultPath);
    }

    private static void OnDialogAnswered(
        nint userdata,
        nint filelist,
        int filter)
    {
        if (!Pending.TryRemove(userdata, out var chosen) || (filelist == 0))
        {
            return;
        }

        nint first = Marshal.ReadIntPtr(filelist);
        if (first == 0)
        {
            return;
        }

        string? path = Marshal.PtrToStringUTF8(first);
        if (!string.IsNullOrEmpty(path))
        {
            Answers.Enqueue(() => chosen(path));
        }
    }

    /// <summary>Runs the dialogs' answers, on the game thread.</summary>
    public static void Pump()
    {
        while (Answers.TryDequeue(out var answer))
        {
            answer();
        }
    }

    public static void SetClipboard(
        string text) => SDL.SetClipboardText(text);

    public static string GetClipboard() => SDL.GetClipboardText() ?? string.Empty;
}
