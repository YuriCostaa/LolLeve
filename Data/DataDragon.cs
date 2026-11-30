using System.Text.Json.Nodes;

namespace LolLeve.Data;

/// <summary>Dados estaticos oficiais da Riot (nomes de campeoes, itens, runas, feiticos).</summary>
public sealed class DataDragon
{
    public sealed record ItemInfo(int Id, string Name, bool Legendary, bool Boots);

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    public volatile bool Loaded;
    public string Version { get; private set; } = "";
    public (int Major, int Minor) Patch { get; private set; }

    Dictionary<int, string> champions = new();
    Dictionary<int, ItemInfo> items = new();
    Dictionary<int, string> perks = new();
    Dictionary<int, string> spells = new();
    Dictionary<int, string> champImg = new();
    Dictionary<int, string> spellImg = new();
    Dictionary<int, string> perkIcon = new();

    const string Cdn = "https://ddragon.leagueoflegends.com/cdn";
    public string? ChampIcon(int id) => champImg.TryGetValue(id, out var f) ? $"{Cdn}/{Version}/img/champion/{f}" : null;
    public string? ItemIcon(int id) => items.ContainsKey(id) ? $"{Cdn}/{Version}/img/item/{id}.png" : null;
    public string? SpellIcon(int id) => spellImg.TryGetValue(id, out var f) ? $"{Cdn}/{Version}/img/spell/{f}" : null;
    public string? PerkIcon(int id) => perkIcon.TryGetValue(id, out var p) ? $"{Cdn}/img/{p}" : null;

    /// <summary>(id, nome) de todos os campeoes, em ordem alfabetica.</summary>
    public List<(int Id, string Name)> ChampionList() =>
        champions.Select(kv => (kv.Key, kv.Value)).OrderBy(c => c.Value, StringComparer.CurrentCultureIgnoreCase).ToList();

    static readonly Dictionary<int, string> Shards = new()
    {
        [5008] = "Força Adaptativa", [5005] = "Velocidade de Ataque", [5007] = "Aceleração de Habilidade",
        [5002] = "Armadura", [5003] = "Resistência Mágica", [5001] = "Vida (escala)", [5011] = "Vida",
        [5013] = "Tenacidade e Lentidão", [5010] = "Velocidade de Movimento",
    };

    public async Task LoadAsync()
    {
        var versions = JsonNode.Parse(await Http.GetStringAsync("https://ddragon.leagueoflegends.com/api/versions.json"))!.AsArray();
        var version = versions[0].S();
        var parts = version.Split('.');
        var patch = (int.Parse(parts[0]), int.Parse(parts[1]));
        var cdn = $"https://ddragon.leagueoflegends.com/cdn/{version}/data/pt_BR";

        var champ = await GetCached($"{cdn}/champion.json", $"champion-{version}.json");
        var item = await GetCached($"{cdn}/item.json", $"item-{version}.json");
        var runes = await GetCached($"{cdn}/runesReforged.json", $"runes-{version}.json");
        var summ = await GetCached($"{cdn}/summoner.json", $"summoner-{version}.json");

        var newChamps = new Dictionary<int, string>();
        var newChampImg = new Dictionary<int, string>();
        foreach (var kv in champ["data"]!.AsObject())
            if (int.TryParse(kv.Value?["key"].S(), out var id))
            {
                newChamps[id] = kv.Value!["name"].S();
                newChampImg[id] = kv.Value["image"]?["full"].S() ?? "";
            }

        var newItems = new Dictionary<int, ItemInfo>();
        foreach (var kv in item["data"]!.AsObject())
        {
            if (!int.TryParse(kv.Key, out var id) || kv.Value is not JsonObject it) continue;
            var tags = it["tags"].A().Select(t => t.S()).ToHashSet();
            bool purchasable = it["gold"]?["purchasable"].B() ?? false;
            int total = it["gold"]?["total"].I() ?? 0;
            bool rift = it["maps"]?["11"].B() ?? false;
            bool hasInto = it["into"] is JsonArray into && into.Count > 0;
            bool inStore = it["inStore"] is not JsonValue v || v.B();
            bool champOnly = it["requiredChampion"] != null || it["requiredAlly"] != null;

            bool boots = tags.Contains("Boots") && id != 1001 && rift && purchasable;
            bool legendary = purchasable && rift && inStore && !hasInto && !champOnly && total >= 2000
                             && !boots && !tags.Contains("Consumable") && !tags.Contains("Trinket");
            newItems[id] = new ItemInfo(id, it["name"].S(), legendary, boots);
        }

        var newPerks = new Dictionary<int, string>(Shards);
        var newPerkIcon = new Dictionary<int, string>();
        foreach (var style in runes.A())
        {
            int sid = style?["id"].I() ?? 0;
            newPerks[sid] = style?["name"].S() ?? "";
            newPerkIcon[sid] = style?["icon"].S() ?? "";
            foreach (var slot in style?["slots"].A() ?? new JsonArray())
                foreach (var r in slot?["runes"].A() ?? new JsonArray())
                {
                    int rid = r?["id"].I() ?? 0;
                    newPerks[rid] = r?["name"].S() ?? "";
                    newPerkIcon[rid] = r?["icon"].S() ?? "";
                }
        }

        var newSpells = new Dictionary<int, string>();
        var newSpellImg = new Dictionary<int, string>();
        foreach (var kv in summ["data"]!.AsObject())
            if (int.TryParse(kv.Value?["key"].S(), out var id))
            {
                newSpells[id] = kv.Value!["name"].S();
                newSpellImg[id] = kv.Value["image"]?["full"].S() ?? "";
            }

        champions = newChamps; items = newItems; perks = newPerks; spells = newSpells;
        champImg = newChampImg; spellImg = newSpellImg; perkIcon = newPerkIcon;
        Version = version; Patch = patch; Loaded = true;
    }

    static async Task<JsonNode> GetCached(string url, string file)
    {
        var dir = Path.Combine(Config.Dir, "ddragon");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, file);
        if (File.Exists(path))
        {
            try { return JsonNode.Parse(await File.ReadAllTextAsync(path))!; } catch { }
        }
        var text = await Http.GetStringAsync(url);
        await File.WriteAllTextAsync(path, text);
        // apaga caches de versoes antigas
        var prefix = file[..(file.IndexOf('-') + 1)];
        foreach (var old in Directory.GetFiles(dir, prefix + "*.json"))
            if (!old.EndsWith(file)) try { File.Delete(old); } catch { }
        return JsonNode.Parse(text)!;
    }

    public string Champ(int id) => champions.TryGetValue(id, out var n) ? n : $"Campeão {id}";
    public string Item(int id) => items.TryGetValue(id, out var i) ? i.Name : $"Item {id}";
    public string Perk(int id) => perks.TryGetValue(id, out var n) ? n : $"Runa {id}";
    public string Spell(int id) => spells.TryGetValue(id, out var n) ? n : $"Feitiço {id}";
    public bool IsLegendary(int id) => items.TryGetValue(id, out var i) && i.Legendary;
    public bool IsBoots(int id) => items.TryGetValue(id, out var i) && i.Boots;

    public static string PosName(string pos) => pos switch
    {
        "TOP" => "Topo",
        "JUNGLE" => "Selva",
        "MIDDLE" => "Meio",
        "BOTTOM" => "Atirador",
        "UTILITY" => "Suporte",
        _ => pos,
    };
}
