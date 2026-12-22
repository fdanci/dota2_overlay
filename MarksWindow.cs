using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Dota2Overlay;

/// <summary>Over the whole game: what to take and what not, right next to it. The clicks go through it.</summary>
internal sealed class MarksWindow : Window
{
    /// <summary>Of each mark, measured as for <see cref="ScreenText"/>: as much as fits next to the names and the prices.</summary>
    private const double MarkWidth = 118;
    private const double MarkHeight = 42;

    /// <summary>Of those next to the price of a part, where there is less space.</summary>
    private const double PartHeight = 30;

    /// <summary>What the line with the win rate adds.</summary>
    private const double WinRateHeight = 16;

    private nint _handle;
    private Int32Rect _game;
    private IReadOnlyList<Mark> _marks = [];

    public MarksWindow()
    {
        Title = "Dota2Overlay marks";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        IsHitTestVisible = false;
    }

    /// <summary>What the marks cover now, in pixels of the screen.</summary>
    public IEnumerable<Rect> Covered => _marks.Select(mark =>
    {
        var scale = _game.Height / ScreenReader.Height;
        return new Rect(
            _game.X + ((mark.Center.X - (MarkWidth / 2)) * scale),
            _game.Y + ((mark.Center.Y - (HeightOf(mark) / 2)) * scale),
            MarkWidth * scale,
            HeightOf(mark) * scale);
    });

    private static double HeightOf(Mark mark) => (mark.Into is null ? MarkHeight : PartHeight) + (mark.WinRate is null ? 0 : WinRateHeight);

    public static Canvas Draw(IReadOnlyList<Mark> marks)
    {
        var canvas = new Canvas();
        foreach (var mark in marks)
        {
            var (text, color) = mark.Verdict switch
            {
                Verdict.Take => (mark.Rank is null ? "✓ DA" : "DA", Color.FromRgb(0x1E, 0x8E, 0x3E)),
                Verdict.Maybe => (mark.Rank is null ? "? POATE" : "POATE", Color.FromRgb(0xB2, 0x6A, 0x00)),
                Verdict.Avoid => ("✕ NU", Color.FromRgb(0xC5, 0x22, 0x1F)),
                _ => ("✕ NU", Color.FromRgb(0x55, 0x5A, 0x64)),
            };
            var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            lines.Children.Add(Line(mark.Into is null ? text : $"→ {mark.Into}", (mark.Into, mark.WinRate) switch
            {
                (null, null) => 23,
                (null, _) => 21,
                _ => 17,
            }));
            if (mark.WinRate is not null)
            {
                lines.Children.Add(Line(ShopMatcher.Wins(mark.WinRate), 17));
            }

            var box = new Border
            {
                Width = MarkWidth,
                Height = HeightOf(mark),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(color),
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(mark.Verdict == Verdict.NotInTable ? 0 : 2),
                Child = mark.Rank is null ? lines : Ranked(mark.Rank.Value, color, lines),
            };
            Canvas.SetLeft(box, mark.Center.X - (MarkWidth / 2));
            Canvas.SetTop(box, mark.Center.Y - (HeightOf(mark) / 2));
            canvas.Children.Add(box);
        }

        return canvas;
    }

    /// <summary>The place in the top, at the left of the lines, which are made smaller if they are too long for the rest.</summary>
    private static DockPanel Ranked(int rank, Color color, StackPanel lines)
    {
        var place = new Border
        {
            Width = 26,
            Background = Brushes.White,
            CornerRadius = new CornerRadius(5, 0, 0, 5),
            Child = new TextBlock
            {
                Text = $"{rank}",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 26,
                FontWeight = FontWeights.Black,
                Foreground = new SolidColorBrush(Color.Multiply(color, 0.6f) with { A = 0xFF }),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        DockPanel.SetDock(place, Dock.Left);
        return new DockPanel { Children = { place, new Viewbox { StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(3, 0, 3, 0), Child = lines } } };
    }

    /// <summary>The same text is read a little to the side, or in another order, from one time to the next.</summary>
    public static bool AreSame(IReadOnlyList<Mark> marks, IReadOnlyList<Mark> others) =>
        marks.Count == others.Count
        && marks.All(mark => others.Any(other => (other.Center - mark.Center).Length < 5 && other with { Center = mark.Center } == mark));

    private static TextBlock Line(string text, double size) => new()
    {
        Text = text,
        FontFamily = new FontFamily("Segoe UI"),
        FontSize = size,
        FontWeight = FontWeights.Bold,
        Foreground = Brushes.White,
        HorizontalAlignment = HorizontalAlignment.Center,

        // As high as the letters, since the lines have little space.
        LineHeight = size * 1.1,
        LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
    };

    /// <param name="game">The inside of the game's window, in pixels of the screen.</param>
    public void Put(Int32Rect game, IReadOnlyList<Mark> marks)
    {
        if (marks.Count == 0)
        {
            Clear();
            return;
        }

        if (IsVisible && game.Equals(_game) && AreSame(marks, _marks))
        {
            return;
        }

        (_game, _marks) = (game, marks);
        if (_handle == 0)
        {
            _handle = new WindowInteropHelper(this).EnsureHandle();
            Native.LetClicksThrough(_handle);
        }

        var pixel = 1 / VisualTreeHelper.GetDpi(this).DpiScaleY;
        (Left, Top, Width, Height) = (game.X * pixel, game.Y * pixel, game.Width * pixel, game.Height * pixel);
        var canvas = Draw(marks);
        var scale = game.Height * pixel / ScreenReader.Height;
        canvas.RenderTransform = new ScaleTransform(scale, scale);
        Content = canvas;
        Show();
        Native.KeepOnTop(_handle);
    }

    public void Clear()
    {
        _marks = [];
        Hide();
    }
}
