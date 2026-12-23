using System.Net;
using System.Net.Http;

namespace Dota2Overlay.Tests;

public sealed class GameStateTests : IDisposable
{
    private const int Port = 53572;

    private static readonly Dictionary<string, string> _names = new()
    {
        ["item_ogre_axe"] = "Ogre Axe",
        ["item_armlet"] = "Armlet of Mordiggian",
        ["item_aghanims_shard"] = "Aghanim's Shard",
        ["item_ultimate_scepter"] = "Aghanim's Scepter",
    };

    private readonly GameState _state = new();
    private readonly HttpClient _game = new();

    public GameStateTests() => Assert.True(_state.Start(Port));

    public void Dispose()
    {
        _game.Dispose();
        _state.Dispose();
    }

    [Fact]
    public void Nothing_is_known_before_the_game_sends_something() => Assert.Null(_state.Now(_names));

    [Fact]
    public async Task What_the_menu_sends_has_no_items_and_is_not_kept()
    {
        Assert.Equal(HttpStatusCode.OK, await Send("""{"provider":{"name":"Dota 2"},"player":{}}"""));

        Assert.Null(_state.Now(_names));
    }

    [Fact]
    public async Task What_is_not_json_is_refused() => Assert.Equal(HttpStatusCode.BadRequest, await Send("{nu e json"));

    [Fact]
    public async Task The_gold_and_the_items_of_all_the_places_are_kept_with_the_names_that_the_shop_shows()
    {
        var status = await Send("""
            {
              "player": {"gold": 1234},
              "hero": {"name": "npc_dota_hero_kunkka", "aghanims_shard": true, "aghanims_scepter": false},
              "items": {
                "slot0": {"name": "item_ogre_axe"},
                "slot1": {"name": "empty"},
                "stash0": {"name": "item_armlet"},
                "neutral0": {"name": "item_not_known_here"}
              }
            }
            """);

        Assert.Equal(HttpStatusCode.OK, status);
        var player = _state.Now(_names);
        Assert.NotNull(player);
        Assert.Equal(1234, player.Gold);
        Assert.Equal(["Aghanim's Shard", "Armlet of Mordiggian", "Ogre Axe"], player.Owned.Order());
    }

    private async Task<HttpStatusCode> Send(string body)
    {
        using var content = new StringContent(body);
        using var answer = await _game.PostAsync(new Uri($"http://127.0.0.1:{Port}/"), content);
        return answer.StatusCode;
    }
}
