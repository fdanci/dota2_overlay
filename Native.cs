using System.Runtime.InteropServices;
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
}
