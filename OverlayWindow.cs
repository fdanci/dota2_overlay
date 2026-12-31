using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Dota2Overlay;

/// <summary>
/// Nothing while fighting, the panel with what is offered while the shop or a reward is open, and the whole table of the
/// hero when a key asks for it. The clicks go through it, and only the hotkeys change it.
/// </summary>
internal sealed class OverlayWindow : Window
{
    private const double TableWidth = 430;
    private const double Edge = 12;

    /// <summary>
    /// Parts of the screen: under the top bar of the game, and above its minimap. On the right, where the game has less at
    /// the bottom, there is room for more.
    /// </summary>
    private const double TopPart = 0.06;
    private const double HeightPart = 0.70;
    private const double RightHeightPart = 0.84;

    /// <summary>
    /// The panel for the open shop is in the free part right of it, so that it covers nothing that can be bought. A shop with
    /// more columns leaves less of it, but the panel is not made narrower than it can be read.
    /// </summary>
    private const double OfferWidth = 270;
    private const double OfferTopPart = 0.09;
    private const double OfferWidthPart = 0.165;
    private const double LeastOfferWidthPart = 0.1;

    /// <summary>Of the picture of each item that the hero ends with. The game's pictures are 88 wide and 64 tall.</summary>
    private const double FinalIconWidth = 44;

    /// <summary>With the room that the longest of the short names needs under its picture.</summary>
    private const double FinalItemWidth = 62;

    /// <summary>How many of those items are next to each other in the table, and in the narrower panel.</summary>
    private const int TableColumns = 6;

    /// <summary>Of the picture of an antique next to what it is made of, and of the picture of each of its parts.</summary>
    private const double AntiqueIconWidth = 40;
    private const double PartIconWidth = 22;

    /// <summary>The part of a hero's table with the items that only the event has.</summary>
    private const string Antiques = "Antichități";
    private const int OfferColumns = 3;

    /// <summary>How many readings in a row have to miss the shop before it counts as closed.</summary>
    private const int MissesToClose = 2;

    private static readonly TimeSpan _readEvery = TimeSpan.FromSeconds(1);

    /// <summary>While the shop is open, so that the marks go soon after what they are next to.</summary>
    private static readonly TimeSpan _readShopEvery = TimeSpan.FromSeconds(0.3);

    private static readonly double[] _sizes = [0.8, 1, 1.2];

    private static readonly Brush _background = Solid(0xEE, 0x10, 0x12, 0x18);
    private static readonly Brush _text = Solid(0xFF, 0xF2, 0xF2, 0xF2);
    private static readonly Brush _dim = Solid(0xFF, 0xB4, 0xB8, 0xC0);
    private static readonly Brush _title = Solid(0xFF, 0xFF, 0xD0, 0x70);
    private static readonly Brush _good = Solid(0xFF, 0x7D, 0xDC, 0x8C);
    private static readonly Brush _bad = Solid(0xFF, 0xFF, 0x86, 0x7C);

    private readonly Config _config;
    private readonly string _statePath;
    private readonly List<(string Hotkey, string Label, Action Do)> _commands;

    /// <summary>How many of the commands, the first ones, are the keys of the heroes that have their own.</summary>
    private readonly int _ownKeys;
    private readonly HashSet<string> _notRegistered = [];
    private readonly ScreenReader _reader;
    private readonly PlayedHero _played;
    private readonly MarksWindow _marks = new();
    private readonly GameState _game = new();
    private readonly bool _listens;
    private readonly CancellationTokenSource _stop = new();
    private readonly DispatcherTimer _onTop = new() { Interval = TimeSpan.FromSeconds(2) };

    private State _state;
    private ShopView _shop = ShopView.Closed;
    private GameData _files = GameData.None;
    private int _misses;

    /// <summary>Shown at the start, so that it is seen that the overlay runs, and what its keys are.</summary>
    private bool _tableAsked = true;
    private string? _problem;
    private nint _handle;

    public OverlayWindow(Config config, string statePath)
    {
        (_config, _statePath) = (config, statePath);
        _reader = new ScreenReader(config.Game);
        _played = new PlayedHero(config.Heroes);
        _listens = _game.Start(config.GamePort);
        _problem = _reader.CanRead ? null : "Windows nu are cititorul de text în engleză";
        _state = State.Load(statePath);
        _state = _state with { Size = Math.Clamp(_state.Size, 0, _sizes.Length - 1) };
        _commands =
        [
            .. config.Heroes.Where(hero => hero.Hotkey is not null).Select(hero => (hero.Hotkey!, hero.Name, (Action)(() => Show(hero)))),
            (config.Hotkeys.Toggle, "arată / ascunde", Toggle),
            (config.Hotkeys.Side, "mută", () => Change(_state with { OnRight = !_state.OnRight })),
            (config.Hotkeys.Size, "mărime", () => Change(_state with { Size = (_state.Size + 1) % _sizes.Length })),
            (config.Hotkeys.Read, "citire shop", ToggleReading),
            (config.Hotkeys.Exit, "închide", Close),
        ];
        _ownKeys = _commands.Count - 5;
        if (config.Hotkeys.Next is { } next)
        {
            _commands.Add((next, "eroul următor", () => Show(After(1))));
        }

        if (config.Hotkeys.Previous is { } previous)
        {
            _commands.Add((previous, "eroul dinainte", () => Show(After(-1))));
        }

        Title = "Dota2Overlay";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = new FontFamily("Segoe UI");
        SizeChanged += (_, _) => Place();
        _onTop.Tick += (_, _) => Native.KeepOnTop(_handle);
    }

    private Hero Current => _config.Heroes.FirstOrDefault(hero => hero.Name == _state.Hero) ?? _config.Heroes[0];

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        Native.LetClicksThrough(_handle);
        HwndSource.FromHwnd(_handle).AddHook(OnMessage);
        for (var id = 0; id < _commands.Count; id++)
        {
            if (!Native.Register(_handle, id, _commands[id].Hotkey))
            {
                _notRegistered.Add(_commands[id].Hotkey);
            }
        }

        _onTop.Start();
        Draw();
        _ = ReadAsync();
        _ = LoadFilesAsync();
    }

    /// <summary>
    /// The table of a hero as it is drawn at 1080 of height, to see it without the game, and how much of that it is on this
    /// screen. The window is not shown, and what the overlay remembers is not changed.
    /// </summary>
    internal (FrameworkElement Table, double Scale) TableOf(string hero)
    {
        _state = _state with { Hero = hero };
        _files = GameFiles.Load(_config.Icons);
        DrawTable();
        var table = (FrameworkElement)Content;
        var scale = ((ScaleTransform)table.LayoutTransform).ScaleX;
        table.LayoutTransform = Transform.Identity;
        return (table, scale);
    }

    protected override void OnClosed(EventArgs e)
    {
        _onTop.Stop();
        _stop.Cancel();
        _marks.Close();
        _game.Dispose();
        for (var id = 0; id < _commands.Count; id++)
        {
            Native.UnregisterHotKey(_handle, id);
        }

        base.OnClosed(e);
    }

    private static SolidColorBrush Solid(byte alpha, byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, red, green, blue));
        brush.Freeze();
        return brush;
    }

    private static TextBlock Text(string text, Brush brush, double size = 12, bool bold = false) => new()
    {
        Text = text,
        Foreground = brush,
        FontSize = size,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 1, 6, 1),
    };

    /// <summary>
    /// The picture of an antique and, next to it, what it is made of. A part that only the event has is said again on a line
    /// of its own, with its parts.
    /// </summary>
    private Grid Antique(string item, Making making, bool withName)
    {
        var card = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        card.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        card.ColumnDefinitions.Add(new ColumnDefinition());
        if (Picture(_config.Known(item)?.Icon, AntiqueIconWidth) is { } picture)
        {
            picture.Margin = new Thickness(0, 2, 8, 0);
            picture.VerticalAlignment = VerticalAlignment.Top;
            card.Children.Add(picture);
        }

        var lines = new StackPanel();
        if (withName)
        {
            lines.Children.Add(Word(item, _text, bold: true));
        }

        lines.Children.Add(Parts(null, making));
        foreach (var part in _config.EventParts(making))
        {
            lines.Children.Add(Parts(part, _config.MakingOf(part)!));
        }

        Grid.SetColumn(lines, 1);
        card.Children.Add(lines);
        return card;
    }

    /// <summary>
    /// The parts of an item in a line, each with its picture. With the item in front when it is itself a part. The sign
    /// before a part stays with it when the line is broken.
    /// </summary>
    private WrapPanel Parts(string? of, Making making)
    {
        var line = new WrapPanel();
        if (of is not null)
        {
            line.Children.Add(Part("↳", of, _config.Known(of)?.Icon, _text));
        }

        for (var way = 0; way < making.Ways.Count; way++)
        {
            for (var piece = 0; piece < making.Ways[way].Count; piece++)
            {
                var sign = piece > 0 ? "+" : way > 0 ? "sau" : of is not null ? "=" : null;
                var (name, count) = making.Ways[way][piece];
                line.Children.Add(Part(sign, count > 1 ? $"{count} × {name}" : name, _config.Known(name)?.Icon, _text));
            }
        }

        if (making.Scroll > 0)
        {
            line.Children.Add(Part("+", $"rețetă {making.Scroll}", Config.ScrollIcon, _title));
        }

        return line;
    }

    private StackPanel Part(string? sign, string name, string? icon, Brush brush)
    {
        var part = new StackPanel { Orientation = Orientation.Horizontal };
        if (sign is not null)
        {
            part.Children.Add(Word(sign, _dim));
        }

        if (Picture(icon, PartIconWidth) is { } picture)
        {
            picture.Margin = new Thickness(0, 1, 4, 1);
            part.Children.Add(picture);
        }

        part.Children.Add(Word(name, brush));
        return part;
    }

    private Image? Picture(string? icon, double width) =>
        icon is not null && _files.Icons.TryGetValue(icon, out var picture) ? new Image { Source = picture, Width = width } : null;

    /// <summary>A word or a name in a line of parts, which is not broken in two.</summary>
    private static TextBlock Word(string text, Brush brush, bool bold = false)
    {
        var word = Text(text, brush, 11, bold);
        word.TextWrapping = TextWrapping.NoWrap;
        word.VerticalAlignment = VerticalAlignment.Center;
        word.Margin = new Thickness(0, 0, 5, 0);
        return word;
    }

    internal static IEnumerable<string> OnlyInOrder(Section section) =>
        (section.Order?.Split('→', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [])
            .Except(section.Rows.Select(row => row[0]));

    private static Grid Row(string[] cells)
    {
        var grid = new Grid();
        foreach (var width in new[] { 165.0, 70, TableWidth - 235 })
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
        }

        var tag = cells.ElementAtOrDefault(1) ?? "";
        var tagBrush = tag.StartsWith('+') ? _good : tag.StartsWith('-') ? _bad : _dim;
        TextBlock[] texts =
        [
            Text(cells.ElementAtOrDefault(0) ?? "", _text, bold: true),
            Text(tag.TrimStart('+', '-'), tagBrush),
            Text(cells.ElementAtOrDefault(2) ?? "", _dim),
        ];
        for (var column = 0; column < texts.Length; column++)
        {
            Grid.SetColumn(texts[column], column);
            grid.Children.Add(texts[column]);
        }

        return grid;
    }

    private nint OnMessage(nint window, int message, nint id, nint keys, ref bool handled)
    {
        if (message == Native.HotkeyMessage && id >= 0 && id < _commands.Count)
        {
            handled = true;
            _commands[(int)id].Do();
        }

        return 0;
    }

    /// <summary>While the shop is open, a hero's key changes the panel, and otherwise it brings the hero's table.</summary>
    /// <summary>The hero that many places after the one that is shown, in the order of the file, and around its ends.</summary>
    private Hero After(int places)
    {
        var heroes = _config.Heroes;
        var at = Math.Max(0, heroes.ToList().IndexOf(Current));
        return heroes[((at + places) % heroes.Count + heroes.Count) % heroes.Count];
    }

    private void Show(Hero hero)
    {
        // What is offered was looked up for the other hero, and is read again at once.
        _shop = hero == Current ? _shop : _shop with { Offers = [] };
        _marks.Clear();
        _tableAsked |= !_shop.IsOpen;
        Change(_state with { Hero = hero.Name });
    }

    private void Toggle()
    {
        _tableAsked = !_tableAsked;
        Draw();
    }

    /// <summary>The table is shown with it, since it says whether the reading is on.</summary>
    private void ToggleReading()
    {
        _shop = ShopView.Closed;
        _marks.Clear();
        _tableAsked = true;
        Change(_state with { Reads = !_state.Reads });
    }

    private void Change(State state)
    {
        _state = state;
        state.Save(_statePath);
        Draw();
    }

    /// <summary>The list of the game's files is long, so that the marks have no pictures in the first moment.</summary>
    private async Task LoadFilesAsync()
    {
        _files = await Task.Run(() => GameFiles.Load(_config.Icons));
        _marks.Icons = _files.Icons;
        if (!_stop.IsCancellationRequested)
        {
            // What is shown was drawn without the pictures.
            Draw();
        }
    }

    /// <summary>Reads the screen again and again, while the game is played, also when nothing is shown.</summary>
    private async Task ReadAsync()
    {
        while (!_stop.IsCancellationRequested && _reader.CanRead)
        {
            await Task.Delay(_shop.IsOpen ? _readShopEvery : _readEvery);
            if (_stop.IsCancellationRequested)
            {
                return;
            }

            var hero = Current;
            if (!_state.Reads)
            {
                continue;
            }

            var before = (_shop, _problem);
            var shown = hero;
            try
            {
                if (_reader.GameOnTop() is not { } game)
                {
                    _marks.Clear();
                    continue;
                }

                List<Rect> covered = [.. _marks.Covered];
                if (IsVisible)
                {
                    var overlay = Native.OutsideOf(_handle);
                    covered.Add(new Rect(overlay.X, overlay.Y, overlay.Width, overlay.Height));
                }

                // A fight is read only in the middle, which is enough to see the shop open.
                var wide = _shop.IsOpen;
                var texts = await Task.Run(() => _reader.ReadAsync(game, covered, wide));
                if (_stop.IsCancellationRequested)
                {
                    return;
                }

                if (hero != Current || !_state.Reads)
                {
                    continue;
                }

                if (_played.Changed(texts) is { } played && played != hero)
                {
                    hero = played;
                    _state = _state with { Hero = hero.Name };
                    _state.Save(_statePath);
                }

                var player = _game.Now(_files.Names);
                var view = await Task.Run(() => ShopMatcher.LookTwiceAsync(_reader, texts, hero, _config.Recipes, _config.Top, player));
                if (view.IsOpen && !wide)
                {
                    // It has just opened. With more columns it is wider than the middle, so it is read once more, as a whole.
                    texts = await Task.Run(() => _reader.ReadAsync(game, covered, wide: true));
                    view = await Task.Run(() => ShopMatcher.LookTwiceAsync(_reader, texts, hero, _config.Recipes, _config.Top, player));
                }

                // Unlike the panel, the marks are over the fight if they stay after the shop.
                _marks.Put(game, view.Marks);
                _misses = view.IsOpen ? 0 : _misses + 1;
                _shop = view.IsOpen || _misses >= MissesToClose ? view : _shop;
                if (_shop.IsOpen != before.Item1.IsOpen)
                {
                    // The panel takes the place of the table, and after the shop comes a fight.
                    _tableAsked = false;
                }

                _problem = null;
            }
            catch (Exception exception) when (exception is InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                (_shop, _problem) = (ShopView.Closed, exception.Message);
                _marks.Clear();
            }

            if (!_stop.IsCancellationRequested && (hero != shown || !Same(before, (_shop, _problem))))
            {
                Draw();
            }
        }
    }

    private static bool Same((ShopView Shop, string? Problem) one, (ShopView Shop, string? Problem) other) =>
        one.Problem == other.Problem
        && (one.Shop.IsOpen, one.Shop.Gold, one.Shop.KnowsItems) == (other.Shop.IsOpen, other.Shop.Gold, other.Shop.KnowsItems)
        && one.Shop.Offers.SequenceEqual(other.Shop.Offers);

    private void Draw()
    {
        // Drawn before it is shown, so that what was there before is not seen for a moment.
        if (_tableAsked)
        {
            DrawTable();
        }
        else if (_shop.IsOpen)
        {
            DrawOffers();
        }

        Visibility = _tableAsked || _shop.IsOpen ? Visibility.Visible : Visibility.Hidden;
    }

    private void DrawTable()
    {
        var hero = Current;
        var table = new StackPanel { Width = TableWidth };
        table.Children.Add(Heroes(hero));
        if (hero.Idea is { Length: > 0 } idea)
        {
            table.Children.Add(Text(idea, _text));
        }

        table.Children.Add(Text($"Abilități: {hero.Skills}", _dim));

        // Its augments are in their own part of the table, right below.
        table.Children.Add(InShort(hero, TableColumns, withAugments: false));
        var places = ShopMatcher.Places(hero);
        foreach (var section in hero.Sections)
        {
            var title = Text(section.Title, _title, 13, bold: true);
            title.Margin = new Thickness(0, 6, 0, 1);
            table.Children.Add(title);
            if (section.Order is not null)
            {
                table.Children.Add(Text($"Ordine: {section.Order}", _dim));
            }

            foreach (var row in section.Rows)
            {
                // The number is the one that the shop writes next to the item, and next to what goes into it.
                var name = places.TryGetValue(row[0], out var place) ? $"{place}. {row[0]}" : row[0];
                var wins = ShopMatcher.Wins(hero.WinRateOf(row[0]));
                table.Children.Add(Row([name, row.ElementAtOrDefault(1) ?? "", ShopMatcher.Join(wins, row.ElementAtOrDefault(2) ?? "")]));
                if (section.Title == Antiques && _config.MakingOf(row[0]) is { } making)
                {
                    table.Children.Add(Antique(row[0], making, withName: false));
                }
            }

            // Those that are only in the order have no row to be under, so their name is said too.
            foreach (var item in section.Title == Antiques ? OnlyInOrder(section) : [])
            {
                if (_config.MakingOf(item) is { } making)
                {
                    table.Children.Add(Antique(item, making, withName: true));
                }
            }
        }

        table.Children.Add(Keys());
        var from = _config.WinRatesFrom is null ? "" : $" · cifre din {_config.WinRatesFrom}";
        table.Children.Add(Text($"{_config.Note}{Average(hero)}{from}", _dim, 11));
        table.Children.Add(Text($"Citire shop: {_problem ?? (_state.Reads ? "pornită" : "oprită")} · inventar din joc: {Inventory()}", _problem is null ? _dim : _bad, 11));
        Fit(table, double.PositiveInfinity);
    }

    /// <summary>Whether the game tells what the hero has. It does that only when it is set to: see the README.</summary>
    private string Inventory() => !_listens ? "portul e ocupat" : _game.Now(_files.Names) is null ? "nu vine" : "vine";

    /// <summary>What the win rates of the items are compared with.</summary>
    private static string Average(Hero hero) => hero.Average is null ? "" : $" · media {hero.Average}%";

    /// <summary>Only what the shop has now and the hero needs, or should not take.</summary>
    private void DrawOffers()
    {
        var list = new StackPanel { Width = OfferWidth };
        list.Children.Add(Text($"{Current.Name}: în ofertă acum{Average(Current)}", _title, 14, bold: true));
        if (_shop.Gold is not null)
        {
            list.Children.Add(Text($"Aur: {_shop.Gold} · inventar: {(_shop.KnowsItems ? "știut din joc" : "neștiut")}", _dim, 11));
        }

        list.Children.Add(InShort(Current, OfferColumns, withAugments: true));
        foreach (var section in _shop.Offers.GroupBy(offer => offer.Section))
        {
            var title = Text(section.Key, _title, 12);
            title.Margin = new Thickness(0, 6, 0, 0);
            list.Children.Add(title);
            foreach (var offer in section)
            {
                var brush = offer.IsGood switch { true => _good, false => _bad, null => _text };
                list.Children.Add(Text($"{offer.Name}  ·  {offer.Tag.TrimStart('+', '-')}", brush, 13, bold: true));
                if (offer.Detail.Length > 0)
                {
                    list.Children.Add(Text(offer.Detail, _dim));
                }
            }
        }

        if (_shop.Offers.Count == 0)
        {
            list.Children.Add(Text("Nimic din tabelă.", _text));
        }

        var keys = Text($"{_config.Hotkeys.Toggle} tabela întreagă   {_config.Hotkeys.Read} oprește citirea", _dim, 11);
        keys.Margin = new Thickness(0, 8, 0, 0);
        list.Children.Add(keys);
        Fit(list, PanelWidth(SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight, _shop.Right));
    }

    /// <summary>How wide the panel of the shop can be, for a game that fills the screen.</summary>
    /// <param name="shopRight">Where the shop ends, as <see cref="ShopView.Right"/> gives it.</param>
    internal static double PanelWidth(double screenWidth, double screenHeight, double? shopRight)
    {
        var most = screenWidth * OfferWidthPart;
        if (shopRight is not { } right)
        {
            return most;
        }

        var free = screenWidth - (right * screenHeight / ScreenReader.Height) - Edge;
        return Math.Clamp(free, screenWidth * LeastOfferWidthPart, most);
    }

    /// <summary>Where the build goes: the items that the hero ends with, and the augments in the order in which to take them.</summary>
    private StackPanel InShort(Hero hero, int columns, bool withAugments)
    {
        var build = _config.BuildOf(hero);
        var owned = _game.Now(_files.Names)?.Owned ?? (IReadOnlySet<string>)new HashSet<string>();
        var all = new StackPanel();
        all.Children.Add(Heading("Build final", hero.Final is null ? "cele mai des în build-urile câștigătoare" : "ales de mână, în ordinea de cumpărat"));
        var items = new UniformGrid { Columns = columns, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var item in build.Final)
        {
            items.Children.Add(FinalItem(item, owned.Any(has => ShopMatcher.IsSame(has, item))));
        }

        all.Children.Add(items);
        if (build.Consumed.Count > 0)
        {
            all.Children.Add(Text($"+ {string.Join(", ", build.Consumed)}, care se consumă", _dim, 11));
        }

        if (!withAugments || build.Augments.Count == 0)
        {
            return all;
        }

        all.Children.Add(Heading("Augmente, în ordine", "cu efectul de căutat"));
        for (var place = 0; place < build.Augments.Count; place++)
        {
            var augment = build.Augments[place];
            var line = Text("", _text);
            line.Inlines.Add(new Run($"{place + 1}. {augment.Name}") { FontWeight = FontWeights.SemiBold });
            line.Inlines.Add(new Run($"  {ShopMatcher.Join(augment.When.ToLowerInvariant(), string.Join(", ", augment.Effects))}") { Foreground = _dim });
            all.Children.Add(line);
        }

        return all;
    }

    private static TextBlock Heading(string title, string note)
    {
        var heading = Text("", _title, 13, bold: true);
        heading.Margin = new Thickness(0, 6, 0, 1);
        heading.Inlines.Add(new Run(title));
        heading.Inlines.Add(new Run($"  {note}") { Foreground = _dim, FontSize = 11, FontWeight = FontWeights.Normal });
        return heading;
    }

    /// <summary>The picture of the item over its short name, which is green with a tick once the hero has the item.</summary>
    private StackPanel FinalItem(string item, bool isOwned)
    {
        var known = _config.Known(item);
        var cell = new StackPanel { Width = FinalItemWidth, Margin = new Thickness(0, 2, 4, 2) };
        if (known?.Icon is { } icon && _files.Icons.TryGetValue(icon, out var picture))
        {
            cell.Children.Add(new Image { Source = picture, Width = FinalIconWidth, HorizontalAlignment = HorizontalAlignment.Left });
        }

        var name = Text($"{(isOwned ? "✓ " : "")}{known?.Short ?? item}", isOwned ? _good : _text, 10);
        name.Margin = new Thickness(0);
        name.TextWrapping = TextWrapping.NoWrap;
        cell.Children.Add(name);
        return cell;
    }

    /// <summary>As large as asked for, but never so tall that it covers the minimap, nor wider than the room it has.</summary>
    private void Fit(StackPanel content, double width)
    {
        var border = new Border
        {
            Background = _background,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 8, 12, 8),
            Child = content,
        };
        border.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var screen = SystemParameters.PrimaryScreenHeight;
        var scale = Math.Min(
            screen / 1080 * _sizes[_state.Size],
            Math.Min(screen * HeightPartNow / border.DesiredSize.Height, width / border.DesiredSize.Width));
        border.LayoutTransform = new ScaleTransform(scale, scale);
        Content = border;
        Place();
    }

    /// <summary>The hero that is shown, in color, and after it the other heroes that have a key, since there are too many to name them all.</summary>
    private WrapPanel Heroes(Hero shown)
    {
        var line = new WrapPanel();
        var heroes = _config.Heroes;
        foreach (var hero in heroes.Where(hero => hero == shown).Concat(heroes.Where(hero => hero != shown && hero.Hotkey is not null)))
        {
            var name = Text(hero.Name, hero == shown ? _title : _dim, hero == shown ? 16 : 11, bold: hero == shown);
            name.VerticalAlignment = VerticalAlignment.Bottom;
            var place = hero == shown ? $"{heroes.ToList().IndexOf(hero) + 1}/{heroes.Count} " : "";
            var key = Text($"{place}{hero.Hotkey}", hero.Hotkey is null ? _dim : KeyBrush(hero.Hotkey), 11);
            key.VerticalAlignment = VerticalAlignment.Bottom;
            key.Margin = new Thickness(0, 0, hero == shown ? 14 : 10, 1);
            line.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { name, key } });
        }

        return line;
    }

    private WrapPanel Keys()
    {
        var line = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var (hotkey, label, _) in _commands.Skip(_ownKeys))
        {
            var key = Text(hotkey, KeyBrush(hotkey), 11, bold: true);
            var text = Text(_notRegistered.Contains(hotkey) ? $"{label} (tastă ocupată)" : label, _dim, 11);
            text.Margin = new Thickness(0, 1, 12, 1);
            line.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { key, text } });
        }

        return line;
    }

    /// <summary>Red for a key that does not work, since another program holds it.</summary>
    private Brush KeyBrush(string hotkey) => _notRegistered.Contains(hotkey) ? _bad : _text;

    /// <summary>The panel of the shop is always on the right.</summary>
    private bool IsOnRight => _state.OnRight || (_shop.IsOpen && !_tableAsked);

    private double HeightPartNow => IsOnRight ? RightHeightPart : HeightPart;

    private void Place()
    {
        var isPanel = _shop.IsOpen && !_tableAsked;
        Top = SystemParameters.PrimaryScreenHeight * (isPanel ? OfferTopPart : TopPart);
        Left = IsOnRight ? SystemParameters.PrimaryScreenWidth - ActualWidth - Edge : Edge;
    }
}
