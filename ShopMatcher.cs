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
/// <param name="Rank">From 1, the best of what can be bought now.</param>
/// <param name="Icon">The picture of that item, as the game calls it.</param>
internal sealed record Mark(Verdict Verdict, Point Center, string? Into = null, int? WinRate = null, int? Rank = null, string? Icon = null);

/// <param name="IsOpen">Whether the shop, or a choice between rewards, is on the screen.</param>
internal sealed record ShopView(bool IsOpen, IReadOnlyList<Offer> Offers, IReadOnlyList<Mark> Marks)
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
    private const string Augments = "Augmente";
    private const string Augment = "AUGMENT";
    private const string AnySouvenir = "SOUVENIRAUGMENT";

    /// <summary>The names of the parts that are owned are at about 105, and the others from 215 up, also when there is no gold for them.</summary>
    private const int OwnedBrightness = 160;

    private static readonly string[] _rarities = ["COMMON", "UNCOMMON", "RARE", "MYTHICAL", "LEGENDARY", "ANCIENT", "IMMORTAL", "ELDRITCH"];

    public static ShopView Look(IReadOnlyList<ScreenText> texts, Hero hero, IReadOnlyList<Recipe> recipes, int top)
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
            var cards = Cards(texts, offers, names);
            return cards.Count == 0
                ? new ShopView(true, [.. offers.Select(offer => offer.Offer).Distinct()], [])
                : new ShopView(true, [.. cards.Select(card => card.Offer).OfType<Offer>()], [.. cards.Select(card => card.Mark)]);
        }

        var items = names.Where(name => name.Section is not (Augments or Souvenirs)).ToList();
        var wanted = items.Select(item => item.Name).Distinct().ToList();
        var uses = PartFinder.Uses(wanted, recipes);
        var choices = Choices(texts, items, uses, hero).ToList();

        // What is best comes first, and of what is as good, what needs the fewest steps, and then what is higher in the table.
        var best = choices
            .Where(choice => choice.Mark.Verdict == Verdict.Take)
            .OrderByDescending(choice => choice.Mark.WinRate ?? 0)
            .ThenBy(choice => choice.Use?.Steps.Count ?? 0)
            .ThenBy(choice => wanted.IndexOf(choice.Target))
            .DistinctBy(choice => choice.Name)
            .Take(top)
            .Select((choice, place) => choice with { Mark = choice.Mark with { Rank = place + 1 } })
            .ToList();
        var others = offers.Select(offer => offer.Offer).Where(offer => offer.IsGood == false || offer.Section.StartsWith(Augments, StringComparison.Ordinal));
        return new ShopView(
            true,
            [.. best.Select(choice => ToOffer(choice, uses, top)), .. others.Distinct()],
            [
                .. best.Select(choice => choice.Mark),
                .. choices
                    .Where(choice => choice.Mark.Verdict == Verdict.Avoid || choice.IsLimited)
                    .Select(choice => choice.Mark)
                    .Where(mark => best.All(choice => choice.Mark.Center != mark.Center)),
                .. AugmentMarks(texts, offers),
            ]);
    }

    private static Offer ToOffer(Choice choice, IReadOnlyList<Use> uses, int top)
    {
        var name = $"{choice.Mark.Rank}. {choice.Name}";
        var wins = Wins(choice.Mark.WinRate);
        if (choice.Use is not { } use)
        {
            return new Offer($"Top {top}", name, choice.Tag, Join(wins, choice.Detail), true);
        }

        // Through what it goes there, and where else it could go.
        var through = use.Steps.Count > 1 ? $"prin {string.Join(" → ", use.Steps.SkipLast(1))}" : "";
        var others = uses.Where(other => other.Name == use.Name && other.Steps[^1] != choice.Target).Select(other => other.Steps[^1]).Distinct().ToList();
        var also = others.Count > 0 ? $"și în {string.Join(", ", others)}" : "";
        return new Offer($"Top {top}", name, $"→ {choice.Target}", Join(wins, through, also), true);
    }

    public static string Wins(int? winRate) => winRate is null ? "" : $"{winRate}% win";

    public static string Join(params string[] texts) => string.Join(" · ", texts.Where(text => text.Length > 0));

    /// <summary>Something in the shop that is in the table, or that goes into something in it.</summary>
    /// <param name="IsLimited">Offered for a limited time, and so marked also when it is not among the best.</param>
    private sealed record Choice(Mark Mark, string Name, string Tag, string Detail, Use? Use, bool IsLimited = false)
    {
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
        Hero hero)
    {
        foreach (var column in Columns(texts))
        {
            // At the left of the picture of the item.
            var whole = OfItem(column, items, uses, hero, Middle(column) + new Vector(-168, 156));
            if (whole is not null)
            {
                yield return whole;
            }

            foreach (var part in texts.Where(text => IsName(text)
                && text.Place.Top > column.Place.Bottom + 200
                && Math.Abs(text.Place.Left - Middle(column).X) < 250
                && text.Brightness > OwnedBrightness).OrderBy(text => text.Place.Top))
            {
                // The parts of an item that is chosen as a whole come with it.
                if (UseOf(part, uses, column) is { } use && use.Steps[^1] != whole?.Target)
                {
                    // At the right of the price, and over the edge into the free space between the columns.
                    yield return ToChoice(use, hero, new Point(part.Place.Left + 310, Middle(part).Y + 41));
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
            var choice = OfItem(item, items, uses, hero, center)
                ?? new Choice(new Mark(Verdict.NotInTable, center, null, hero.WinRateOf(item.Text)), item.Text, "", "", null);
            yield return choice with
            {
                IsLimited = true,
                Mark = choice.Mark with { Center = choice.Mark.Icon is null ? center : center - new Vector(19, 0) },
            };
        }
    }

    /// <summary>What a part is for: rather through the item of its column, if that one goes further, else what is first in the table.</summary>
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
    /// only one of them can be taken. There are no win rates for them, so that the order is the one of the table.
    /// </summary>
    private static IReadOnlyList<(Mark Mark, Offer? Offer)> Cards(
        IReadOnlyList<ScreenText> texts,
        List<(ScreenText Text, Offer Offer)> offers,
        List<(string Section, string[] Row, string Name)> names)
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
            cards.Add((new Mark(Of(offer), Middle(card) + new Vector(-190, -130)), offer));
        }

        // What is not in the table, or should not be taken, has no place.
        var place = 0;
        return
        [
            .. cards
                .OrderBy(card => card.Mark.Verdict)
                .ThenBy(card => names.FindIndex(name => name.Name == card.Offer?.Name) is var index and >= 0 ? index : int.MaxValue)
                .Select(card => card.Mark.Verdict is Verdict.Take or Verdict.Maybe && ++place > 0
                    ? (card.Mark with { Rank = place }, card.Offer! with { Section = "Recompense", Name = $"{place}. {card.Offer.Name}" })
                    : card),
        ];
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

        return effects.Count == 0
            ? new Offer(match.Section, match.Name, "vezi efectul în joc", "", null)
            : effects.Any(line => wanted.Any(word => line.Contains(word, StringComparison.OrdinalIgnoreCase)))
                ? new Offer(match.Section, match.Name, tag, effect, true)
                : new Offer(match.Section, match.Name, "alt efect decât în tabelă", effect, null);
    }

    /// <summary>The names that are looked for: those of the rows, and those that are only in the order of buying.</summary>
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
                effects.Add(Sentence(line.Text));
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
