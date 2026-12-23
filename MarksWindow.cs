using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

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

    /// <summary>What the picture of an item adds.</summary>
    private const double IconWidth = 50;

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

    /// <summary>The pictures that could be read, by how the game calls the items.</summary>
    public IReadOnlyDictionary<string, BitmapSource> Icons { get; set; } = new Dictionary<string, BitmapSource>();

    /// <summary>What the marks cover now, in pixels of the screen.</summary>
    public IEnumerable<Rect> Covered => _marks.Select(mark =>
    {
        var scale = _game.Height / ScreenReader.Height;
        return new Rect(
            _game.X + ((mark.Center.X - (WidthOf(mark) / 2)) * scale),
            _game.Y + ((mark.Center.Y - (HeightOf(mark) / 2)) * scale),
            WidthOf(mark) * scale,
            HeightOf(mark) * scale);
    });

    private static double WidthOf(Mark mark) => MarkWidth + (mark.Icon is null ? 0 : IconWidth);

    private static double HeightOf(Mark mark) =>
        (mark.Into is null ? MarkHeight : PartHeight) + (mark.WinRate is null && mark.Cost is null ? 0 : WinRateHeight);

    public static Canvas Draw(IReadOnlyList<Mark> marks, IReadOnlyDictionary<string, BitmapSource> icons)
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
                (null, null) => mark.Cost is null ? 23 : 21,
                (null, _) => 21,
                _ => 17,
            }));
            if (mark.WinRate is not null)
            {
                lines.Children.Add(Line(ShopMatcher.Wins(mark.WinRate), 17));
            }
            else if (mark.Cost is not null)
            {
                lines.Children.Add(Line(mark.Cost, 17));
            }

            var box = new Border
            {
                Width = WidthOf(mark),
                Height = HeightOf(mark),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(color),
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(mark.Verdict == Verdict.NotInTable ? 0 : 2),

                // Paler, when the gold is not enough for it yet.
                Opacity = mark.CanBuy ? 1 : 0.5,
                Child = Inside(mark, color, lines, mark.Icon is null ? null : icons.GetValueOrDefault(mark.Icon)),
            };
            Canvas.SetLeft(box, mark.Center.X - (WidthOf(mark) / 2));
            Canvas.SetTop(box, mark.Center.Y - (HeightOf(mark) / 2));
            canvas.Children.Add(box);
        }

        return canvas;
    }

    /// <summary>The place in the top, the picture, and the lines, which are made smaller if they are too long for the rest.</summary>
    private static DockPanel Inside(Mark mark, Color color, StackPanel lines, BitmapSource? icon)
    {
        var inside = new DockPanel();
        if (mark.Rank is not null)
        {
            Add(new Border
            {
                Width = 26,
                Background = Brushes.White,
                CornerRadius = new CornerRadius(5, 0, 0, 5),
                Child = new TextBlock
                {
                    Text = $"{mark.Rank}",
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = mark.Rank < 10 ? 26 : 19,
                    FontWeight = FontWeights.Black,
                    Foreground = new SolidColorBrush(Color.Multiply(color, 0.6f) with { A = 0xFF }),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            });
        }

        if (icon is not null)
        {
            var picture = new Image { Source = icon, Width = IconWidth, Margin = new Thickness(mark.Rank is null ? 3 : 0, 0, 0, 0) };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            Add(picture);
        }

        inside.Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(3, 0, 3, 0), Child = lines });
        return inside;

        void Add(UIElement element)
        {
            DockPanel.SetDock(element, Dock.Left);
            inside.Children.Add(element);
        }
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
        var canvas = Draw(marks, Icons);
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
