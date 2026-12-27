using System.Text.Json;

namespace Dota2Overlay.Tests;

public class WinRatesTests
{
    private const string Text = """
        {
          "winRatesFrom": "2026-01-01",
          "heroes": [
            {
              "name": "Legion",
              "inGame": "Legion Commander",
              "average": 10,
              "winRates": {"Daedalus": 11},
              "sections": []
            },
            {
              "name": "Nobody",
              "average": 20,
              "winRates": {"Satanic": 21},
              "sections": []
            }
          ]
        }
        """;

    private const string Figures = """
        {
          "updated": "2026-12-23",
          "heroes": {
            "legion-commander": {
              "runs": 5000,
              "winRate": 64.5,
              "final": [["greater_crit", "Daedalus", 0, 900, 69.6], ["satanic", "Satanic", 0, 99, 90.0], ["dc_spell_prism", "Spell Prism", 1, 100, 70.4]]
            }
          }
        }
        """;

    private static readonly Hero[] _heroes =
    [
        new("Legion", "", [], InGame: "Legion Commander", Average: 10, WinRates: new Dictionary<string, int> { ["Daedalus"] = 11 }),
        new("Nobody", "", [], Average: 20, WinRates: new Dictionary<string, int> { ["Satanic"] = 21 }),
    ];

    [Fact]
    public void The_figures_of_a_hero_with_more_than_letters_in_its_name_are_found()
    {
        using var figures = JsonDocument.Parse(Figures.Replace("legion-commander", "bex-bogg"));
        Hero[] heroes = [new("Bex & Bogg", "", [], Average: 10, WinRates: new Dictionary<string, int> { ["Daedalus"] = 11 })];

        var (_, report) = WinRates.Update(Text.Replace("\"Legion\"", "\"Bex & Bogg\""), heroes, figures.RootElement);

        Assert.Contains("Bex & Bogg: media 10% → 65%", report);
    }

    [Fact]
    public void Only_the_figures_change_and_an_item_with_few_runs_is_left_out()
    {
        using var figures = JsonDocument.Parse(Figures);

        var (text, report) = WinRates.Update(Text, _heroes, figures.RootElement);

        Assert.Equal(
            Text.Replace("\"2026-01-01\"", "\"2026-12-23\"").Replace("\"average\": 10", "\"average\": 65").Replace("{\"Daedalus\": 11}", "{\"Daedalus\": 70, \"Spell Prism\": 70}"),
            text);
        Assert.Contains("Legion: media 10% → 65%, 2 iteme, 2 schimbate", report);
        Assert.Contains("Nobody: fără cifre, a rămas cum era", report);
    }
}
