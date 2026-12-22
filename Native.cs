using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;

namespace Dota2Overlay;

/// <summary>The few Windows calls that WPF has no equivalent for.</summary>
internal static class Native
{
    public const int HotkeyMessage = 0x0312;

    private const int ExtendedStyle = -20;
    private const int Transparent = 0x20;
    private const int ToolWindow = 0x80;
    private const int NoActivate = 0x08000000;

    private const uint NoRepeat = 0x4000;

    private const uint NoSize = 0x1;
    private const uint NoMove = 0x2;
    private const uint NoActivatePosition = 0x10;

    private const int Halftone = 4;
    private const uint CopySource = 0x00CC0020;

    private static readonly nint _topmost = -1;

    /// <summary>Clicks go to the game under the window, which never takes the focus and is not in Alt+Tab.</summary>
    public static void LetClicksThrough(nint window) =>
        SetWindowLongW(window, ExtendedStyle, GetWindowLongW(window, ExtendedStyle) | Transparent | ToolWindow | NoActivate);

    /// <summary>Above the game again, in case the game has put itself on top.</summary>
    public static void KeepOnTop(nint window) =>
        SetWindowPos(window, _topmost, 0, 0, 0, 0, NoSize | NoMove | NoActivatePosition);

    /// <returns>False when the key is not written right, or another program already holds it.</returns>
    public static bool Register(nint window, int id, string hotkey)
    {
        try
        {
            if (new KeyGestureConverter().ConvertFromInvariantString(hotkey) is not KeyGesture gesture)
            {
                return false;
            }

            // The values of ModifierKeys are those that RegisterHotKey takes.
            return RegisterHotKey(window, id, (uint)gesture.Modifiers | NoRepeat, (uint)KeyInterop.VirtualKeyFromKey(gesture.Key));
        }
        catch (Exception exception) when (exception is NotSupportedException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>The inside of a window, without its border, in pixels of the screen.</summary>
    public static Int32Rect? InsideOf(nint window)
    {
        var corner = default(Point2);
        if (!GetClientRect(window, out var inside) || !ClientToScreen(window, ref corner) || inside.Right <= 0 || inside.Bottom <= 0)
        {
            return null;
        }

        return new Int32Rect(corner.X, corner.Y, inside.Right, inside.Bottom);
    }

    public static Int32Rect OutsideOf(nint window) =>
        GetWindowRect(window, out var box) ? new Int32Rect(box.Left, box.Top, box.Right - box.Left, box.Bottom - box.Top) : default;

    /// <summary>A picture of a part of the screen, made to the asked size, with four bytes for each pixel and the top row first.</summary>
    /// <param name="pixels">Where the picture is put; its length is that of the picture.</param>
    public static void Capture(Int32Rect part, int width, int height, byte[] pixels)
    {
        var screen = GetDC(0);
        var memory = CreateCompatibleDC(screen);
        var header = new BitmapHeader { Size = Marshal.SizeOf<BitmapHeader>(), Width = width, Height = -height, Planes = 1, BitCount = 32 };
        var bitmap = CreateDIBSection(memory, ref header, 0, out var bits, 0, 0);
        try
        {
            if (bitmap == 0)
            {
                throw new InvalidOperationException("Windows nu dă imaginea ecranului.");
            }

            var before = SelectObject(memory, bitmap);
            _ = SetStretchBltMode(memory, Halftone);
            var copied = StretchBlt(memory, 0, 0, width, height, screen, part.X, part.Y, part.Width, part.Height, CopySource);
            _ = GdiFlush();
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            _ = SelectObject(memory, before);
            if (!copied)
            {
                throw new InvalidOperationException("Ecranul nu se poate copia.");
            }
        }
        finally
        {
            _ = DeleteObject(bitmap);
            _ = DeleteDC(memory);
            _ = ReleaseDC(0, screen);
        }
    }

    [DllImport("user32.dll")]
    public static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(nint window, out int process);

    [DllImport("user32.dll")]
    public static extern bool UnregisterHotKey(nint window, int id);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern int GetWindowLongW(nint window, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLongW(nint window, int index, int value);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(nint window, out Box box);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint window, out Box box);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(nint window, ref Point2 point);

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint window, nint context);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleDC(nint context);

    [DllImport("gdi32.dll")]
    private static extern nint CreateDIBSection(nint context, ref BitmapHeader header, uint usage, out nint bits, nint section, uint offset);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint context, nint thing);

    [DllImport("gdi32.dll")]
    private static extern int SetStretchBltMode(nint context, int mode);

    [DllImport("gdi32.dll")]
    private static extern bool StretchBlt(
        nint to, int x, int y, int width, int height, nint from, int fromX, int fromY, int fromWidth, int fromHeight, uint operation);

    [DllImport("gdi32.dll")]
    private static extern bool GdiFlush();

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint thing);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint context);

    [StructLayout(LayoutKind.Sequential)]
    private struct Box
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point2
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int Used;
        public int Important;
    }
}
