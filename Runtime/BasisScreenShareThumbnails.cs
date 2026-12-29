#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using Basis.Scripts.Common;
using Unity.Collections;
using UnityEngine;

/// <summary>
/// Small pictures of the displays and windows, for the player who chooses between them. They are taken once per request on a
/// thread of their own, live in memory only and are gone when this is disposed.
/// </summary>
public sealed class BasisScreenShareThumbnails : IDisposable
{
    private const int MaxWidth = 320, MaxHeight = 180, MaxWindowSide = 8192, UploadsPerFrame = 2;

    private sealed class Run
    {
        public readonly ConcurrentQueue<Shot> Done = new ConcurrentQueue<Shot>();
        public volatile bool Stopped;
        public string[] Ids;
    }

    private struct Shot
    {
        public string Id;
        public byte[] Pixels;
        public int Width, Height;
    }

    private readonly Dictionary<string, Texture2D> _pictures = new Dictionary<string, Texture2D>();
    private Run _run;

    public Texture2D Find(string id) => id != null && _pictures.TryGetValue(id, out Texture2D picture) ? picture : null;

    /// <summary>Takes new pictures. The ones there are stay until theirs is done.</summary>
    public void Request(List<string> ids)
    {
        Stop();
        if (ids.Count == 0)
        {
            return;
        }
        Run run = new Run { Ids = ids.ToArray() };
        _run = run;
        // A program that does not answer holds up only this thread. Its tile and the ones after it keep their icons.
        new Thread(() => Work(run)) { IsBackground = true, Name = "Basis Share Pictures" }.Start();
    }

    /// <summary>Uploads what is done, a few per frame. True when a picture came.</summary>
    public bool Pump()
    {
        bool came = false;
        for (int Index = 0; Index < UploadsPerFrame && _run != null && _run.Done.TryDequeue(out Shot shot); Index++)
        {
            Drop(shot.Id);
            Texture2D picture = new Texture2D(shot.Width, shot.Height, TextureFormat.BGRA32, false) { name = "Share Picture", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            BasisProtectedTextures.Protect(picture);
            NativeArray<byte> target = picture.GetRawTextureData<byte>();
            NativeArray<byte>.Copy(shot.Pixels, target, target.Length);
            picture.Apply(false, true);
            Return(shot);
            _pictures[shot.Id] = picture;
            came = true;
        }
        return came;
    }

    public void Dispose()
    {
        Stop();
        foreach (Texture2D picture in _pictures.Values)
        {
            Release(picture);
        }
        _pictures.Clear();
    }

    private void Drop(string id)
    {
        if (_pictures.Remove(id, out Texture2D old))
        {
            Release(old);
        }
    }

    private static void Release(Texture2D picture)
    {
        BasisProtectedTextures.Release(picture);
        UnityEngine.Object.Destroy(picture);
    }

    private void Stop()
    {
        if (_run == null)
        {
            return;
        }
        _run.Stopped = true;
        Empty(_run);
        _run = null;
    }

    private static void Empty(Run run)
    {
        while (run.Done.TryDequeue(out Shot shot))
        {
            Return(shot);
        }
    }

    private static void Return(Shot shot) => ArrayPool<byte>.Shared.Return(shot.Pixels, true);

    // ---- On the thread -----------------------------------------------------------------------------

    private static void Work(Run run)
    {
        try
        {
            for (int Index = 0; Index < run.Ids.Length && !run.Stopped; Index++)
            {
                if (TryTake(run.Ids[Index], out Shot shot))
                {
                    run.Done.Enqueue(shot);
                }
            }
        }
        catch (Exception e)
        {
            BasisDebug.LogWarning($"[ScreenShare] no more pictures for the source list: {e.GetType().Name}", BasisDebug.LogTag.Video);
        }
        if (run.Stopped)
        {
            Empty(run);
        }
    }

    /// <summary>The handle in a source id: "monitor:(handle):(device)" or "window:(handle)".</summary>
    internal static bool TryParse(string id, out bool monitor, out IntPtr handle)
    {
        monitor = id != null && id.StartsWith("monitor:", StringComparison.Ordinal);
        handle = IntPtr.Zero;
        if (!monitor && (id == null || !id.StartsWith("window:", StringComparison.Ordinal)))
        {
            return false;
        }
        int start = id.IndexOf(':') + 1, end = id.IndexOf(':', start);
        ReadOnlySpan<char> number = id.AsSpan(start, (end < 0 ? id.Length : end) - start);
        if (!long.TryParse(number, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long value) || value == 0)
        {
            return false;
        }
        handle = new IntPtr(value);
        return true;
    }

    internal static Vector2Int Fit(int width, int height)
    {
        float scale = Mathf.Min(1f, Mathf.Min(MaxWidth / (float)width, MaxHeight / (float)height));
        return new Vector2Int(Mathf.Max(1, Mathf.RoundToInt(width * scale)), Mathf.Max(1, Mathf.RoundToInt(height * scale)));
    }

    public static bool IsOwnWindow(string id)
    {
        return TryParse(id, out bool monitor, out IntPtr window) && !monitor && IsOwn(window);
    }

    private static bool IsOwn(IntPtr window)
    {
        GetWindowThreadProcessId(window, out uint process);
        return process == GetCurrentProcessId();
    }

    private static bool TryTake(string id, out Shot shot)
    {
        shot = default;
        if (!TryParse(id, out bool monitor, out IntPtr handle))
        {
            return false;
        }
        IntPtr screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero)
        {
            return false;
        }
        try
        {
            return monitor ? TakeMonitor(id, handle, screen, out shot) : TakeWindow(id, handle, screen, out shot);
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    private static bool TakeMonitor(string id, IntPtr monitor, IntPtr screen, out Shot shot)
    {
        shot = default;
        MonitorInfo info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfoW(monitor, ref info) && TryShrink(id, screen, info.Monitor, screen, out shot);
    }

    private static bool TakeWindow(string id, IntPtr window, IntPtr screen, out Shot shot)
    {
        shot = default;
        // A minimised window has no picture, and Basis would only see its own menu.
        if (!IsWindow(window) || IsIconic(window) || IsOwn(window) || IsHungAppWindow(window) || !GetWindowRect(window, out Area whole))
        {
            return false;
        }
        int width = whole.Right - whole.Left, height = whole.Bottom - whole.Top;
        if (width <= 0 || height <= 0 || width > MaxWindowSide || height > MaxWindowSide)
        {
            return false;
        }
        // The window's own area is smaller than what it counts as its size: there is an invisible border to grab it by.
        Area part = new Area { Right = width, Bottom = height };
        if (DwmGetWindowAttribute(window, FrameBounds, out Area frame, Marshal.SizeOf<Area>()) == 0 && frame.Right > frame.Left && frame.Bottom > frame.Top)
        {
            part.Left = Math.Max(0, frame.Left - whole.Left);
            part.Top = Math.Max(0, frame.Top - whole.Top);
            part.Right = Math.Min(width, frame.Right - whole.Left);
            part.Bottom = Math.Min(height, frame.Bottom - whole.Top);
            if (part.Right <= part.Left || part.Bottom <= part.Top)
            {
                return false;
            }
        }
        IntPtr canvas = CreateCompatibleDC(screen), bitmap = CreateCompatibleBitmap(screen, width, height);
        try
        {
            if (canvas == IntPtr.Zero || bitmap == IntPtr.Zero)
            {
                return false;
            }
            IntPtr before = SelectObject(canvas, bitmap);
            try
            {
                return PrintWindow(window, canvas, RenderFullContent) && TryShrink(id, canvas, part, screen, out shot);
            }
            finally
            {
                SelectObject(canvas, before);
            }
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(canvas);
        }
    }

    private static bool TryShrink(string id, IntPtr from, Area part, IntPtr screen, out Shot shot)
    {
        shot = default;
        int width = part.Right - part.Left, height = part.Bottom - part.Top;
        if (width <= 0 || height <= 0)
        {
            return false;
        }
        Vector2Int size = Fit(width, height);
        // A positive height puts the lowest row first, which is how a texture wants it.
        BitmapHeader header = new BitmapHeader { Size = Marshal.SizeOf<BitmapHeader>(), Width = size.x, Height = size.y, Planes = 1, Bits = 32 };
        IntPtr canvas = CreateCompatibleDC(screen), bitmap = CreateDIBSection(screen, ref header, 0, out IntPtr pixels, IntPtr.Zero, 0);
        try
        {
            if (canvas == IntPtr.Zero || bitmap == IntPtr.Zero || pixels == IntPtr.Zero)
            {
                return false;
            }
            IntPtr before = SelectObject(canvas, bitmap);
            SetStretchBltMode(canvas, Halftone);
            SetBrushOrgEx(canvas, 0, 0, IntPtr.Zero);
            bool drawn = StretchBlt(canvas, 0, 0, size.x, size.y, from, part.Left, part.Top, width, height, CopySource);
            GdiFlush();
            SelectObject(canvas, before);
            return drawn && TryCopy(id, pixels, size, out shot);
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(canvas);
        }
    }

    private static bool TryCopy(string id, IntPtr pixels, Vector2Int size, out Shot shot)
    {
        int length = size.x * size.y * 4;
        byte[] copy = ArrayPool<byte>.Shared.Rent(length);
        Marshal.Copy(pixels, copy, 0, length);
        // Windows leaves the fourth byte empty. A picture that is black everywhere is one its program does not let out.
        int light = 0;
        for (int Index = 0; Index < length; Index += 4)
        {
            light |= copy[Index] | copy[Index + 1] | copy[Index + 2];
            copy[Index + 3] = byte.MaxValue;
        }
        shot = new Shot { Id = id, Pixels = copy, Width = size.x, Height = size.y };
        if (light != 0)
        {
            return true;
        }
        Return(shot);
        shot = default;
        return false;
    }

    // ---- Windows -----------------------------------------------------------------------------------

    private const uint RenderFullContent = 2, CopySource = 0x00CC0020, FrameBounds = 9;
    private const int Halftone = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct Area
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Area Monitor, Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public int Size, Width, Height;
        public short Planes, Bits;
        public int Compression, SizeImage, PixelsPerMetreX, PixelsPerMetreY, ColorsUsed, ColorsImportant;
    }

    [DllImport("kernel32")] private static extern uint GetCurrentProcessId();
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32")] private static extern int ReleaseDC(IntPtr window, IntPtr canvas);
    [DllImport("user32")] private static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32")] private static extern bool IsHungAppWindow(IntPtr window);
    [DllImport("user32")] private static extern bool GetWindowRect(IntPtr window, out Area area);
    [DllImport("user32")] private static extern bool PrintWindow(IntPtr window, IntPtr canvas, uint flags);
    [DllImport("dwmapi")] private static extern int DwmGetWindowAttribute(IntPtr window, uint attribute, out Area area, int size);
    [DllImport("gdi32")] private static extern IntPtr CreateCompatibleDC(IntPtr canvas);
    [DllImport("gdi32")] private static extern IntPtr CreateCompatibleBitmap(IntPtr canvas, int width, int height);
    [DllImport("gdi32")] private static extern IntPtr CreateDIBSection(IntPtr canvas, ref BitmapHeader header, uint usage, out IntPtr pixels, IntPtr section, uint offset);
    [DllImport("gdi32")] private static extern IntPtr SelectObject(IntPtr canvas, IntPtr thing);
    [DllImport("gdi32")] private static extern bool DeleteObject(IntPtr thing);
    [DllImport("gdi32")] private static extern bool DeleteDC(IntPtr canvas);
    [DllImport("gdi32")] private static extern bool GdiFlush();
    [DllImport("gdi32")] private static extern int SetStretchBltMode(IntPtr canvas, int mode);
    [DllImport("gdi32")] private static extern bool SetBrushOrgEx(IntPtr canvas, int x, int y, IntPtr before);
    [DllImport("gdi32")] private static extern bool StretchBlt(IntPtr to, int x, int y, int width, int height, IntPtr from, int fromX, int fromY, int fromWidth, int fromHeight, uint operation);
}
#endif
