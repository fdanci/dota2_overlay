using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Dota2Overlay;

/// <summary>
/// Brings the win rates of a config.json up to date, from the public figures of dotacounterpick.com. Only when it is asked
/// to: the overlay itself never goes to the internet.
/// </summary>
internal static partial class WinRates
{
    private const string Source = "https://dotacounterpick.com/midway/hero-items.json";

    /// <summary>With fewer runs than these, the win rate of an item says little.</summary>
    private const int MinRuns = 100;

    private static readonly JsonSerializerOptions _plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <returns>What was changed, to be shown.</returns>
    public static async Task<string> UpdateAsync(string path)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Dota2Overlay");
        using var figures = JsonDocument.Parse(await client.GetStringAsync(Source).ConfigureAwait(false));
        var (text, report) = Update(await File.ReadAllTextAsync(path).ConfigureAwait(false), Config.Load(path).Heroes, figures.RootElement);
        await File.WriteAllTextAsync(path, text).ConfigureAwait(false);
        return report;
    }

    /// <summary>Only the lines with the figures are written again, so that the rest of the file stays as it was written by hand.</summary>
    /// <param name="figures">For each hero, its win rate, and for each item that the runs ended with: how the game calls it, how
    /// it shows it, whether it is an antique, the runs, and the win rate.</param>
    public static (string Text, string Report) Update(string text, IReadOnlyList<Hero> heroes, JsonElement figures)
    {
        var report = new StringBuilder();
        var date = figures.GetProperty("updated").GetString();
        foreach (var hero in heroes)
        {
            var slug = Slug().Replace((hero.InGame ?? hero.Name).ToLowerInvariant(), "-").Trim('-');
            var start = text.IndexOf($"\"name\": {JsonSerializer.Serialize(hero.Name, _plain)}", StringComparison.Ordinal);
            if (start < 0 || !figures.GetProperty("heroes").TryGetProperty(slug, out var known))
            {
                report.AppendLine($"{hero.Name}: fără cifre, a rămas cum era");
                continue;
            }

            var rates = known.GetProperty("final").EnumerateArray()
                .Where(item => item[3].GetInt32() >= MinRuns)
                .Select(item => (Name: item[1].GetString()!, Rate: Round(item[4])))
                .ToList();
            var average = Round(known.GetProperty("winRate"));
            var changed = rates.Count(rate => hero.WinRates?.GetValueOrDefault(rate.Name) != rate.Rate);
            var written = string.Join(", ", rates.Select(rate => $"{JsonSerializer.Serialize(rate.Name, _plain)}: {rate.Rate}"));
            text = Average().Replace(text, $"\"average\": {average}", 1, start);
            text = Rates().Replace(text, $"\"winRates\": {{{written}}}", 1, start);
            report.AppendLine($"{hero.Name}: media {hero.Average}% → {average}%, {rates.Count} iteme, {changed} schimbate");
        }

        text = From().Replace(text, $"\"winRatesFrom\": \"{date}\"", 1);
        return (text, report.Append($"Cifre din {date}.").ToString());
    }

    private static int Round(JsonElement rate) => (int)Math.Round(rate.GetDouble(), MidpointRounding.AwayFromZero);

    /// <summary>What is between the words of a name, as in "Bex &amp; Bogg", is one line in the name of the page.</summary>
    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex Slug();

    [GeneratedRegex("\"average\":\\s*\\d+")]
    private static partial Regex Average();

    [GeneratedRegex("\"winRates\":\\s*\\{[^}]*\\}")]
    private static partial Regex Rates();

    [GeneratedRegex("\"winRatesFrom\":\\s*\"[^\"]*\"")]
    private static partial Regex From();
}
