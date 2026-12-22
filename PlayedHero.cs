namespace Dota2Overlay;

/// <summary>Follows which hero is played, by the name that the game writes at the bottom of the screen.</summary>
internal sealed class PlayedHero(IReadOnlyList<Hero> heroes)
{
    private Hero? _last;
    private Hero? _played;

    /// <summary>
    /// The hero, once, when another one than before is played. It has to be read twice in a row, and later readings say nothing,
    /// so that a hero chosen with a key stays.
    /// </summary>
    public Hero? Changed(IReadOnlyList<ScreenText> texts)
    {
        if (Find(texts, heroes) is not { } hero)
        {
            return null;
        }

        var isSure = hero == _last;
        _last = hero;
        if (!isSure || hero == _played)
        {
            return null;
        }

        _played = hero;
        return hero;
    }

    /// <summary>
    /// The name is in capitals, over the picture of the hero, at the left of the abilities. The names over the heads of the
    /// heroes have small letters too, and are higher.
    /// </summary>
    public static Hero? Find(IReadOnlyList<ScreenText> texts, IReadOnlyList<Hero> heroes) => texts
        .Where(text => text.Place.Top > 1690 && text.Place.Left is > 900 and < 1400 && !text.Text.Any(char.IsLower))
        .Select(text => heroes.FirstOrDefault(hero => ShopMatcher.IsSame(text.Text, hero.InGame ?? hero.Name)))
        .FirstOrDefault(hero => hero is not null);
}
