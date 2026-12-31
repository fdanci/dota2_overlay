using System.Windows;

namespace Dota2Overlay;

/// <summary>
/// A piece of text on the screen of the game, and where it is, from the top left corner of the game, as if the game were
/// <see cref="ScreenReader.Height"/> high.
/// </summary>
/// <param name="Brightness">Of the letters, from 0 to 255.</param>
internal sealed record ScreenText(string Text, Rect Place, int Brightness = 0);

/// <summary>Something of the hero's table that the game offers now.</summary>
/// <param name="IsGood">Whether to take it, or null when that depends on what the player has or wants.</param>
internal sealed record Offer(string Section, string Name, string Tag, string Detail, bool? IsGood);

internal enum Verdict
{
    Take,
    Maybe,
    Avoid,

    /// <summary>It is not in the hero's table, neither as good nor as bad.</summary>
    NotInTable,
}

/// <summary>What is written over the game next to something that it offers, around a point measured as for <see cref="ScreenText"/>.</summary>
/// <param name="Into">The item of the table that this is a part of, when that is why to take it.</param>
/// <param name="WinRate">With the item, or with the one that this is a part of, when it is known.</param>
/// <param name="Rank">From 1, the place among all that the table of the hero has of its kind, and not only among what is offered now.</param>
/// <param name="Icon">The picture of that item, as the game calls it.</param>
/// <param name="CanBuy">False when it is known that the gold is not enough for it.</param>
/// <param name="Cost">What a reward takes from the hero, when it is something that the hero needs.</param>
internal sealed record Mark(Verdict Verdict, Point Center, string? Into = null, int? WinRate = null, int? Rank = null, string? Icon = null,
    bool CanBuy = true, string? Cost = null);

/// <param name="IsOpen">Whether the shop, or a choice between rewards, is on the screen.</param>
/// <param name="Gold">What the player has, when it is known.</param>
/// <param name="KnowsItems">Whether the game told what the hero has, so that it is not offered again.</param>
/// <param name="Unread">Where the price of something that could be taken should be, and was not read.</param>
/// <param name="Right">Where the shop ends at the right, measured as for <see cref="ScreenText"/>, when it is known.</param>
internal sealed record ShopView(bool IsOpen, IReadOnlyList<Offer> Offers, IReadOnlyList<Mark> Marks, int? Gold = null, bool KnowsItems = false,
    IReadOnlyList<Rect>? Unread = null, double? Right = null)
{
    public static ShopView Closed { get; } = new(false, [], []);
}

/// <summary>Finds the names of a hero's table among the texts read from the screen.</summary>
internal static class ShopMatcher
{
    /// <summary>What is only written while the shop is open, or while a reward is chosen.</summary>
    private static readonly string[] _shopSigns = ["REROLLSHOP", "LIMITEDTIMEOFFER"];
    private static readonly string[] _rewardSigns = ["CHOOSEYOUR", "TAKETHEGOLD"];

    /// <summary>
    /// The names of abilities and items are also written in the tooltips of a fight, but those of souvenirs and "... Augment"
    /// are only where they can be taken.
    /// </summary>
    private const string Souvenirs = "Suveniruri";
    public const string Augments = "Augmente";
    private const string Augment = "AUGMENT";
    private const string AnySouvenir = "SOUVENIRAUGMENT";

    /// <summary>The names of the parts that are owned are at about 105, and the others from 215 up, also when there is no gold for them.</summary>
    private const int OwnedBrightness = 160;

    private const string Lose = "LOSE";

    /// <summary>From the middle of a column of the shop to its edge. The columns are 585 apart, however many they are.</summary>
    private const double HalfColumn = 290;

    private static readonly string[] _rarities = ["COMMON", "UNCOMMON", "RARE", "MYTHICAL", "LEGENDARY", "ANCIENT", "IMMORTAL", "ELDRITCH"];

    /// <summary>The same, after the prices that were missed among the rest are read once more, each alone.</summary>
    public static async Task<ShopView> LookTwiceAsync(
        ScreenReader reader, IReadOnlyList<ScreenText> texts, Hero hero, IReadOnlyList<Recipe> recipes, int top, Player? player = null)
    {
        var view = Look(texts, hero, recipes, top, player);
        return view.Unread is { Count: > 0 } unread
            ? Look([.. texts, .. await reader.ReadAgainAsync(unread).ConfigureAwait(false)], hero, recipes, top, player)
            : view;
    }

    /// <param name="player">What the game told of the player, if it told anything.</param>
    public static ShopView Look(IReadOnlyList<ScreenText> texts, Hero hero, IReadOnlyList<Recipe> recipes, int top, Player? player = null)
    {
        var letters = texts.Select(text => Letters(text.Text)).ToList();
        var isShop = letters.Any(text => _shopSigns.Any(text.Contains));
        var isReward = letters.Any(text => IsAugment(text) || _rewardSigns.Any(text.Contains));

        var names = Names(hero).ToList();
        var found = texts
            .OrderBy(text => text.Place.X)
            .Select(text => (Text: text, Match: Best(text.Text, names)))
            .Where(found => found.Match is not null)
            .Select(found => (found.Text, Match: found.Match!.Value))
            .ToList();
        if (!isShop && !isReward && found.All(name => name.Match.Section != Souvenirs))
        {
            return ShopView.Closed;
        }

        var offers = found.Select(name => (name.Text, Offer: ToOffer(name.Match, name.Text, texts, isShop, hero))).ToList();
        if (!isShop)
        {
            var cards = Cards(texts, offers, names, hero);
            return cards.Count == 0
                ? new ShopView(true, [.. offers.Select(offer => offer.Offer).Distinct()], [])
                : new ShopView(true, [.. cards.Select(card => card.Offer).OfType<Offer>()], [.. cards.Select(card => card.Mark)]);
        }

        // The shop itself shows the gold, and it is the one that takes it.
        var owned = (player?.Owned ?? (IEnumerable<string>)[]).Select(Letters).ToHashSet();
        var gold = GoldOnScreen(texts) ?? player?.Gold;
        var all = names.Where(name => name.Section is not (Augments or Souvenirs)).Select(name => name.Name).Distinct().ToList();
        var items = names.Where(name => name.Section is not (Augments or Souvenirs) && !owned.Contains(Letters(name.Name))).ToList();
        var wanted = items.Select(item => item.Name).Distinct().ToList();

        var places = Places(hero);

        // Only the first items of the table count, of those that the hero does not have yet: with the first one bought, the
        // next one takes its turn. The number of each stays its place in the table.
        var first = wanted.OrderBy(item => places.GetValueOrDefault(item, all.Count)).Take(top).ToList();
        var firstItems = items.Where(item => first.Contains(item.Name)).ToList();

        // A part that goes into more items is for the best of them, and of the ways to it, for the shortest.
        var uses = PartFinder.Uses(first, recipes, part => owned.Contains(Letters(part)))
            .OrderBy(use => places.GetValueOrDefault(use.Target.Item, all.Count))
            .ThenBy(use => use.Steps.Count)
            .ToList();
        var choices = Choices(texts, firstItems, uses, hero, gold).ToList();

        // What can be paid for comes first. Of that, what is for the item with the best place, then what needs the fewest steps.
        var best = choices
            .Where(choice => choice.Mark.Verdict == Verdict.Take)
            .OrderByDescending(choice => choice.Mark.CanBuy)
            .ThenBy(choice => places.GetValueOrDefault(choice.Target, all.Count))
            .ThenBy(choice => choice.Use?.Steps.Count ?? 0)
            .DistinctBy(choice => choice.Name)
            .Select(choice => choice with { Mark = choice.Mark with { Rank = places.GetValueOrDefault(choice.Target, all.Count) } })
            .ToList();
        var others = offers.Select(offer => offer.Offer).Where(offer => offer.IsGood == false || offer.Section.StartsWith(Augments, StringComparison.Ordinal));
        return new ShopView(
            true,
            [.. best.Select(choice => ToOffer(choice, uses, top, gold)), .. others.Distinct()],
            [.. best.Select(choice => choice.Mark), .. AugmentMarks(texts, offers)],
            gold,
            player is not null,

            // Without the gold, the prices change nothing.
            gold is null ? [] : [.. choices.Where(choice => choice.Mark.Verdict == Verdict.Take && choice.Price is null).Select(choice => choice.PricePlace).OfType<Rect>()],
            RightOf(texts));
    }

    /// <summary>The last column is the one of the augments that are sold alone, with the offers for a limited time under them.</summary>
    private static double? RightOf(IReadOnlyList<ScreenText> texts) =>
        (texts.FirstOrDefault(text => Letters(text.Text) == "AUGMENTS") ?? texts.FirstOrDefault(text => Letters(text.Text).Contains("LIMITEDTIMEOFFER")))
            is { } title ? Middle(title).X + HalfColumn : null;

    /// <summary>At the left of the button that changes what the shop offers.</summary>
    private static int? GoldOnScreen(IReadOnlyList<ScreenText> texts)
    {
        if (texts.FirstOrDefault(text => Letters(text.Text).Contains("REROLLSHOP")) is not { } reroll)
        {
            return null;
        }

        // The two are sometimes read as one text.
        var before = reroll.Text[..Math.Max(0, reroll.Text.IndexOf("Re", StringComparison.OrdinalIgnoreCase))];
        return Number(before) ?? texts
            .Where(text => text != reroll
                && Math.Abs(Middle(text).Y - Middle(reroll).Y) < 40
                && text.Place.Right < reroll.Place.Left + 20
                && text.Place.Left > reroll.Place.Left - 600)
            .OrderByDescending(text => text.Place.Right)
            .Select(text => Number(text.Text))
            .FirstOrDefault(number => number is not null);
    }

    /// <summary>The last number that is written: after a price that was cut comes the one that is paid.</summary>
    private static int? Number(string text)
    {
        var end = text.Length;
        while (end > 0 && !char.IsAsciiDigit(text[end - 1]))
        {
            end--;
        }

        // The thousands are after a comma, and sometimes a space is read before or after it.
        var start = end;
        while (start > 0 && (char.IsAsciiDigit(text[start - 1])
            || text[start - 1] is ',' or '.'
            || (text[start - 1] == ' ' && (text[start] is ',' or '.' || (start > 1 && text[start - 2] is ',' or '.')))))
        {
            start--;
        }

        return int.TryParse(string.Concat(text[start..end].Where(char.IsAsciiDigit)), out var number) ? number : null;
    }

    /// <summary>What is written in a place, from left to right.</summary>
    private static int? Price(IReadOnlyList<ScreenText> texts, Func<ScreenText, bool> isThere) =>
        Number(string.Join(' ', texts.Where(isThere).OrderBy(text => text.Place.Left).Select(text => text.Text)));

    private static Offer ToOffer(Choice choice, IReadOnlyList<Use> uses, int top, int? gold)
    {
        var name = $"{choice.Mark.Rank}. {choice.Name}";
        var wins = Wins(choice.Mark.WinRate);

        // Not green, since it cannot be taken yet.
        bool? isGood = choice.Mark.CanBuy ? true : null;
        var missing = choice.Mark.CanBuy ? "" : $"îți lipsesc {choice.Price - gold} aur";
        if (choice.Use is not { } use)
        {
            return new Offer($"Top {top}", name, choice.Tag, Join(missing, wins, choice.Detail), isGood);
        }

        // Through what it goes there, and where else it could go.
        var through = use.Steps.Count > 1 ? $"prin {string.Join(" → ", use.Steps.SkipLast(1))}" : "";
        var others = uses.Where(other => other.Name == use.Name && other.Steps[^1] != choice.Target).Select(other => other.Steps[^1]).Distinct().ToList();
        var also = others.Count > 0 ? $"și în {string.Join(", ", others)}" : "";
        return new Offer($"Top {top}", name, $"→ {choice.Target}", Join(missing, wins, through, also), isGood);
    }

    public static string Wins(int? winRate) => winRate is null ? "" : $"{winRate}% win";

    public static string Join(params string[] texts) => string.Join(" · ", texts.Where(text => text.Length > 0));

    /// <summary>Something in the shop that is in the table, or that goes into something in it.</summary>
    /// <param name="Price">What is paid for it now, when it could be read.</param>
    /// <param name="PricePlace">Where its price is written, if it is known where.</param>
    private sealed record Choice(Mark Mark, string Name, string Tag, string Detail, Use? Use, int? Price = null,
        Rect? PricePlace = null)
    {
        /// <summary>With what it costs, and whether the gold is enough for it. What is not known does not count against it.</summary>
        public Choice Priced(int? price, int? gold) =>
            this with { Price = price, Mark = Mark with { CanBuy = price is null || gold is null || price <= gold } };


        /// <summary>The item of the table.</summary>
        public string Target => Use?.Steps[^1] ?? Name;
    }

    /// <summary>The names of the big items, one over each column. They are on the same line as the title of the augments.</summary>
    private static IReadOnlyList<ScreenText> Columns(IReadOnlyList<ScreenText> texts) =>
        texts.FirstOrDefault(text => Letters(text.Text) == "AUGMENTS") is { } augments
            ? [.. texts.Where(text => IsName(text)
                && Math.Abs(Middle(text).Y - Middle(augments).Y) < 40
                && text.Place.Right < augments.Place.Left - 60).OrderBy(text => text.Place.Left)]
            : [];

    private static IEnumerable<Choice> Choices(
        IReadOnlyList<ScreenText> texts,
        List<(string Section, string[] Row, string Name)> items,
        IReadOnlyList<Use> uses,
        Hero hero,
        int? gold)
    {
        foreach (var column in Columns(texts))
        {
            // At the left of the picture of the item. Under it is what all its parts that are not owned cost together.
            var total = texts
                .Where(text => Letters(text.Text).StartsWith("TOTAL", StringComparison.Ordinal)
                    && Math.Abs(Middle(text).X - Middle(column).X) < 250
                    && text.Place.Top > column.Place.Bottom)
                .MinBy(text => text.Place.Top);
            var whole = OfItem(column, items, uses, hero, Middle(column) + new Vector(-168, 156))?.Priced(Number(total?.Text ?? ""), gold);
            if (whole is not null)
            {
                yield return whole;
            }

            foreach (var part in texts.Where(text => IsName(text)
                && text.Place.Top > column.Place.Bottom + 200
                && Math.Abs(text.Place.Left - Middle(column).X) < 250
                && text.Brightness > OwnedBrightness).OrderBy(text => text.Place.Top))
            {
                // A part is for the best item that it goes into, which is not always the one of its column. The parts of an
                // item that is chosen as a whole, and that are for the same item as it, come with it, unless there is no gold
                // for all of them.
                var through = UseOf(part, uses, column);
                var use = UseOf(part, uses) is { } best && best.Target.Item != through?.Target.Item ? best : through;
                if (use is not null && (use.Steps[^1] != whole?.Target || whole?.Mark.CanBuy == false))
                {
                    // At the right of the price, and over the edge into the free space between the columns.
                    var place = new Rect(part.Place.Left - 20, part.Place.Bottom - 10, 320, 58);
                    var price = Price(texts, text => text != part && place.Contains(text.Place.TopLeft));
                    yield return ToChoice(use, hero, new Point(part.Place.Left + 310, Middle(part).Y + 41)).Priced(price, gold) with { PricePlace = place };
                }
            }
        }

        var limited = texts.FirstOrDefault(text => Letters(text.Text).Contains("LIMITEDTIMEOFFER"));
        if (limited is null)
        {
            yield break;
        }

        var lives = texts.FirstOrDefault(text => Letters(text.Text) == "LIVES" && text.Place.Top > limited.Place.Bottom);
        foreach (var item in texts.Where(text => IsName(text)
            && Math.Abs(Middle(text).X - Middle(limited).X) < 200
            && text.Place.Top > limited.Place.Bottom + 30
            && text.Place.Top < (lives?.Place.Top ?? limited.Place.Bottom + 600) - 20))
        {
            // At the left of the price. With a picture it is wider, and goes over the edge.
            var center = new Point(Middle(limited).X - 190, Middle(item).Y + 96);
            if (OfItem(item, items, uses, hero, center) is not { } choice)
            {
                continue;
            }

            var price = Price(texts, text => text != item
                && text.Place.Top > item.Place.Bottom + 20
                && text.Place.Top < item.Place.Bottom + 110
                && Math.Abs(Middle(text).X - Middle(limited).X) < 300);
            var moved = choice with { Mark = choice.Mark with { Center = choice.Mark.Icon is null ? center : center - new Vector(19, 0) } };
            yield return moved.Priced(price, gold);
        }
    }

    /// <summary>What a part is for: rather through the item of its column, if that one goes further, else the best item that it goes into.</summary>
    private static Use? UseOf(ScreenText text, IReadOnlyList<Use> uses, ScreenText? column = null)
    {
        var found = uses.Where(use => IsSame(text.Text, use.Name)).ToList();
        return found.FirstOrDefault(use => column is not null && use.Steps.Any(step => IsSame(column.Text, step))) ?? found.FirstOrDefault();
    }

    public static bool IsSame(string read, string name) => Mistakes(Letters(read), Letters(name)) <= Letters(name).Length / 5;

    /// <summary>
    /// At the right end of the line with the rarity of each augment that is sold alone, and of those on parts that are good for
    /// sure. The others are only in the panel.
    /// </summary>
    private static IEnumerable<Mark> AugmentMarks(IReadOnlyList<ScreenText> texts, List<(ScreenText Text, Offer Offer)> offers)
    {
        var title = texts.FirstOrDefault(text => Letters(text.Text) == "AUGMENTS");
        var marked = new HashSet<ScreenText>();
        foreach (var text in texts.Where(text => IsName(text) && text != title).OrderBy(text => text.Place.Top))
        {
            // The name is the highest of the texts over a rarity.
            var (effects, rarity) = Under(text, texts);
            var isAlone = title is not null && Math.Abs(text.Place.Left + 210 - Middle(title).X) < 120;
            if (rarity is null || (effects.Count == 0 && !isAlone) || !marked.Add(rarity))
            {
                continue;
            }

            var verdict = Of(offers.FirstOrDefault(offer => offer.Text == text).Offer);
            if (isAlone || verdict is Verdict.Take or Verdict.Avoid)
            {
                yield return new Mark(verdict, Middle(rarity) + new Vector(174, 0));
            }
        }
    }

    /// <summary>
    /// The rewards, from the best to the worst, with the marks at the left of their pictures. All the names are on a line, and
    /// only one of them can be taken. There are no win rates for them, so that the order is the one of the table: first those
    /// with a green tag, and among those of a kind, first the ones that take nothing that the hero needs.
    /// </summary>
    private static IReadOnlyList<(Mark Mark, Offer? Offer)> Cards(
        IReadOnlyList<ScreenText> texts,
        List<(ScreenText Text, Offer Offer)> offers,
        List<(string Section, string[] Row, string Name)> names,
        Hero hero)
    {
        var line = offers.Select(offer => offer.Text).Concat(texts.Where(text => IsAugment(Letters(text.Text)))).FirstOrDefault();
        if (line is null)
        {
            return [];
        }

        var cards = new List<(Mark Mark, Offer? Offer)>();
        foreach (var card in texts.Where(text => IsName(text) && Math.Abs(Middle(text).Y - Middle(line).Y) < 25).OrderBy(text => text.Place.Left))
        {
            // Which of the souvenirs it makes stronger is left to chance.
            // The space between its words is sometimes missed.
            var letters = Letters(card.Text);
            var offer = letters.EndsWith(AnySouvenir, StringComparison.Ordinal)
                ? new Offer(Augments, $"{Capital(letters[..^AnySouvenir.Length])}Souvenir Augment", "pentru un suvenir la întâmplare", "", null)
                : offers.FirstOrDefault(offer => offer.Text == card).Offer;
            var cost = CostOf(card, texts);
            var hurts = cost is not null && (hero.Hurts ?? []).Any(word => Letters(cost).Contains(Letters(word), StringComparison.Ordinal));
            var paid = cost is null ? "" : hurts ? $"pierzi {cost}, de care eroul are nevoie" : $"pierzi {cost}";
            cards.Add((
                new Mark(Of(offer), Middle(card) + new Vector(-190, -130), Cost: hurts ? $"−{cost}" : null),
                offer is null ? null : offer with { Detail = Join(offer.Detail, paid) }));
        }

        // The place of a souvenir is the one of its row among the good rows of the table, whatever else is offered with it.
        // What is not in the table, or should not be taken, has no place.
        var rows = names.Where(name => name.Section == Souvenirs && !name.Row[1].StartsWith('-')).Select(name => name.Row).Distinct().ToList();
        return
        [
            .. cards
                .OrderBy(card => card.Mark.Verdict)
                .ThenBy(card => card.Offer?.Tag.StartsWith('+') != true)
                .ThenBy(card => card.Mark.Cost is not null)
                .ThenBy(card => PlaceOf(card.Offer))
                .Select(card => card.Mark.Verdict is Verdict.Take or Verdict.Maybe
                    ? PlaceOf(card.Offer) is var place and < int.MaxValue
                        ? (card.Mark with { Rank = place }, card.Offer! with { Section = "Recompense", Name = $"{place}. {card.Offer.Name}" })
                        : (card.Mark, card.Offer! with { Section = "Recompense" })
                    : card),
        ];

        int PlaceOf(Offer? offer) =>
            rows.IndexOf(names.FirstOrDefault(name => name.Section == Souvenirs && name.Name == offer?.Name).Row) is var index and >= 0 ? index + 1 : int.MaxValue;
    }

    /// <summary>Null when it is neither in the table, nor a part of something in it.</summary>
    private static Choice? OfItem(
        ScreenText text,
        List<(string Section, string[] Row, string Name)> items,
        IReadOnlyList<Use> uses,
        Hero hero,
        Point center)
    {
        if (Best(text.Text, items) is { } item)
        {
            var tag = item.Row.ElementAtOrDefault(1) ?? "";
            var mark = new Mark(tag.StartsWith('-') ? Verdict.Avoid : Verdict.Take, center, null, hero.WinRateOf(item.Name));
            return new Choice(mark, item.Name, tag, item.Row.ElementAtOrDefault(2) ?? "", null);
        }

        return UseOf(text, uses) is { } use ? ToChoice(use, hero, center) : null;
    }

    private static Choice ToChoice(Use use, Hero hero, Point center) =>
        new(new Mark(Verdict.Take, center, use.Target.Short, hero.WinRateOf(use.Steps[^1]), Icon: use.Target.Icon), use.Name, "", "", use);

    private static Verdict Of(Offer? offer) => offer switch
    {
        null => Verdict.NotInTable,
        { IsGood: true } => Verdict.Take,
        { IsGood: false } => Verdict.Avoid,
        _ => Verdict.Maybe,
    };

    /// <summary>
    /// What a reward takes is written under its card, as in "LOSE 6 STRENGTH." or in "ALL STATS: -2".
    /// </summary>
    /// <returns>As in "6 strength" and in "2 all stats".</returns>
    private static string? CostOf(ScreenText card, IReadOnlyList<ScreenText> texts)
    {
        // On a smaller screen, the line is sometimes read as more texts, one after the other.
        var under = texts
            .Where(text => text.Place.Top > card.Place.Top + 400
                && text.Place.Top < card.Place.Top + 760
                && Math.Abs(Middle(text).X - Middle(card).X) < 330)
            .ToList();
        var cost = under
            .Select(first => string.Join(' ', under
                .Where(text => Math.Abs(text.Place.Top - first.Place.Top) < 20)
                .OrderBy(text => text.Place.Left)
                .Select(text => text.Text.Trim())))
            .FirstOrDefault(line => line.Contains(' ')
                && (Letters(line).StartsWith(Lose, StringComparison.Ordinal) || (line.Contains(':') && line.Contains('-'))));
        if (cost is null)
        {
            return null;
        }

        var words = cost.TrimEnd('.');
        return words.Split(':') is [var name, var value]
            ? $"{value.Trim().TrimStart('-')} {name.Trim()}".ToLowerInvariant()
            : words[(words.IndexOf(' ') + 1)..].ToLowerInvariant();
    }

    private static Point Middle(ScreenText text) => new(text.Place.X + (text.Place.Width / 2), text.Place.Y + (text.Place.Height / 2));

    /// <summary>The names of what is offered are in capitals, and have no numbers.</summary>
    private static bool IsName(ScreenText text) =>
        text.Text.Count(char.IsLetter) >= 4
        && !text.Text.Any(letter => char.IsDigit(letter) || char.IsLower(letter) || letter == ':')
        && !_rarities.Contains(Letters(text.Text));

    private static Offer ToOffer((string Section, string[] Row, string Name) match, ScreenText text, IReadOnlyList<ScreenText> texts, bool isShop, Hero hero)
    {
        var tag = match.Row.ElementAtOrDefault(1) ?? "";
        var (effects, rarity) = Under(text, texts);
        var effect = string.Join(", ", effects) + (rarity is null || effects.Count == 0 ? "" : $" · {Sentence(rarity.Text)}");

        // The shop sells no souvenirs: there, the name of one is on an augment that makes it stronger. A reward is the souvenir
        // itself, unless its name says that it is an augment.
        if (match.Section == Souvenirs && (isShop || IsAugment(Letters(text.Text))))
        {
            return new Offer("Augmente pentru suveniruri", match.Name, "doar dacă ai suvenirul", effect, null);
        }

        if (match.Section != Augments)
        {
            return new Offer(match.Section, match.Name, tag, Join(Wins(hero.WinRateOf(match.Name)), match.Row.ElementAtOrDefault(2) ?? ""), !tag.StartsWith('-'));
        }

        // The same ability has augments with other effects than the one in the table.
        var wanted = (match.Row.ElementAtOrDefault(4) ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries);
        if (wanted.Length == 0)
        {
            return new Offer(match.Section, match.Name, tag, effect, !tag.StartsWith('-'));
        }

        // By the whole name of the effect, since "Cleave range" is not "Cleave damage".
        var good = $"bun e: {string.Join(" sau ", wanted)}";
        return effects.Count == 0
            ? new Offer(match.Section, match.Name, "vezi efectul în joc", good, null)
            : effects.Any(line => wanted.Any(word => IsSame(EffectName(line), word)))
                ? new Offer(match.Section, match.Name, tag, effect, true)
                : new Offer(match.Section, match.Name, "alt efect decât în tabelă", Join(effect, good), null);
    }

    /// <summary>As in "Stun duration", of "Stun duration: +1.5".</summary>
    private static string EffectName(string line) => line.Split(':')[0];

    /// <summary>The names that are looked for: those of the rows, and those that are only in the order of buying.</summary>
    /// <summary>
    /// The place of every item and antique of a hero, from 1. It is the same in every shop, and it follows the table: first by
    /// how often the winning builds have the item, then what has no such figure, as the table lists it. Before all of them are
    /// the items that are chosen by hand for the hero to end with, in their order.
    /// </summary>
    public static IReadOnlyDictionary<string, int> Places(Hero hero)
    {
        var all = Names(hero).Where(name => name.Section is not (Augments or Souvenirs)).DistinctBy(name => name.Name).ToList();
        return (hero.Final ?? [])
            .Concat(all.OrderByDescending(item => Share(item.Row)).ThenBy(all.IndexOf).Select(item => item.Name))
            .Distinct()
            .Select((name, place) => (name, place))
            .ToDictionary(item => item.name, item => item.place + 1);
    }

    /// <summary>In how many of the winning builds an item is, as its row says: "+50%" is 50. Without a figure, less than any.</summary>
    private static int Share(string[] row) =>
        row.ElementAtOrDefault(1)?.TrimStart('+') is [.. var figure, '%'] && int.TryParse(figure, out var share) ? share : -1;

    private static IEnumerable<(string Section, string[] Row, string Name)> Names(Hero hero)
    {
        foreach (var section in hero.Sections)
        {
            foreach (var row in section.Rows)
            {
                foreach (var name in (row.ElementAtOrDefault(3) is { Length: > 0 } written ? written : row[0]).Split('|'))
                {
                    yield return (section.Title, row, name);
                }
            }

            var order = section.Order?.Split('→', StringSplitOptions.TrimEntries) ?? [];
            for (var place = 0; place < order.Length; place++)
            {
                if (section.Rows.All(row => row[0] != order[place]))
                {
                    yield return (section.Title, [order[place], $"+Ordine {place + 1}", ""], order[place]);
                }
            }
        }
    }

    private static (string Section, string[] Row, string Name)? Best(string text, List<(string Section, string[] Row, string Name)> names)
    {
        var read = Letters(text);
        if (IsAugment(read))
        {
            read = read[..^Augment.Length];
        }

        (string, string[], string)? best = null;
        var least = int.MaxValue;
        foreach (var name in names)
        {
            var wanted = Letters(name.Name);
            var mistakes = Mistakes(read, wanted);

            // One wrong letter in five is still the same name. Short names have to be read right.
            if (mistakes <= wanted.Length / 5 && mistakes < least)
            {
                (best, least) = (name, mistakes);
            }
        }

        return best;
    }

    /// <summary>
    /// An augment has its effects right under its name, each on a line, as in "DAMAGE: +250", and its rarity under them.
    /// What is under the rarity is of something else.
    /// </summary>
    private static (IReadOnlyList<string> Effects, ScreenText? Rarity) Under(ScreenText name, IReadOnlyList<ScreenText> texts)
    {
        var height = name.Place.Height;
        var under = texts
            .Where(text => text.Place.Top > name.Place.Top + (height / 2)
                && text.Place.Top < name.Place.Bottom + (8 * height)
                && text.Place.Left > name.Place.Left - height
                && text.Place.Left < name.Place.Left + (16 * height))
            .OrderBy(text => text.Place.Top)
            .ToList();
        var rarity = under.FirstOrDefault(text => _rarities.Contains(Letters(text.Text)));
        var bottom = rarity?.Place.Top ?? name.Place.Bottom + (4 * height);

        var effects = new List<string>();
        var start = "";
        foreach (var line in under.Where(text => text.Place.Top < bottom && Math.Abs(text.Place.Left - name.Place.Left) < 2 * height))
        {
            var isValue = line.Text.Any(char.IsDigit);
            if (isValue && !line.Text.Contains(':') && effects.Count > 0 && effects[^1].EndsWith(':'))
            {
                // A long name leaves its value on the next line.
                effects[^1] += $" {line.Text}";
            }
            else if (line.Text.Contains(':') || (isValue && line.Text.Contains('+')))
            {
                effects.Add(Sentence($"{start}{line.Text}"));
                start = "";
            }
            else if (!isValue)
            {
                // A very long name of an effect is on two lines.
                start = $"{line.Text} ";
            }
        }

        // The value is sometimes missed by the reader, and then only the name of the effect is known.
        return ([.. effects.Select(effect => effect.TrimEnd(':'))], rarity);
    }

    /// <summary>As in "PLUNGE AUGMENT", on the card of a reward.</summary>
    private static bool IsAugment(string letters) => letters.Length > Augment.Length && letters.EndsWith(Augment, StringComparison.Ordinal);

    /// <summary>With a space after it, when there is a word.</summary>
    private static string Capital(string word) => word.Length == 0 ? "" : $"{Sentence(word)} ";

    private static string Sentence(string text) => text[..1].ToUpperInvariant() + text[1..].ToLowerInvariant();

    private static string Letters(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToUpperInvariant();

    /// <summary>How many letters have to be changed, added or taken out to go from one word to the other.</summary>
    private static int Mistakes(string from, string to)
    {
        var row = Enumerable.Range(0, to.Length + 1).ToArray();
        for (var i = 1; i <= from.Length; i++)
        {
            var corner = row[0];
            row[0] = i;
            for (var j = 1; j <= to.Length; j++)
            {
                var change = corner + (from[i - 1] == to[j - 1] ? 0 : 1);
                corner = row[j];
                row[j] = Math.Min(change, Math.Min(row[j], row[j - 1]) + 1);
            }
        }

        return row[^1];
    }
}
