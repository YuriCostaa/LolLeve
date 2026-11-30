using System.Text.Json.Nodes;

namespace LolLeve.Data;

/// <summary>Transforma partida + timeline da API da Riot em registros por jogador.</summary>
public static class MatchParser
{
    public static void Process(JsonNode match, JsonNode timeline, StatsStore store, DataDragon dd)
    {
        var info = match["info"];
        if (info == null) return;
        string patch = StatsStore.PatchKey(info["gameVersion"].S());

        var purchases = new Dictionary<int, List<(long T, int Item)>>();
        var skills = new Dictionary<int, List<int>>();

        foreach (var frame in timeline["info"]?["frames"].A() ?? new JsonArray())
        {
            foreach (var ev in frame?["events"].A() ?? new JsonArray())
            {
                if (ev == null) continue;
                int pid = ev["participantId"].I();
                switch (ev["type"].S())
                {
                    case "ITEM_PURCHASED":
                        Get(purchases, pid).Add((ev["timestamp"].L(), ev["itemId"].I()));
                        break;
                    case "ITEM_UNDO":
                        int before = ev["beforeId"].I();
                        if (before == 0) break;
                        var list = Get(purchases, pid);
                        for (int i = list.Count - 1; i >= 0; i--)
                            if (list[i].Item == before) { list.RemoveAt(i); break; }
                        break;
                    case "SKILL_LEVEL_UP":
                        if (ev["levelUpType"].S() == "NORMAL") Get(skills, pid).Add(ev["skillSlot"].I());
                        break;
                }
            }
        }

        foreach (var p in info["participants"].A())
        {
            if (p == null) continue;
            string pos = p["teamPosition"].S();
            if (pos == "") continue;

            int champ = p["championId"].I();
            int pid = p["participantId"].I();
            bool win = p["win"].B();

            var styles = p["perks"]?["styles"].A() ?? new JsonArray();
            if (styles.Count < 2) continue;
            var perks = new List<int>();
            perks.AddRange(styles[0]?["selections"].A().Select(s => s?["perk"].I() ?? 0) ?? Enumerable.Empty<int>());
            perks.AddRange(styles[1]?["selections"].A().Select(s => s?["perk"].I() ?? 0) ?? Enumerable.Empty<int>());
            var stat = p["perks"]?["statPerks"];
            perks.Add(stat?["offense"].I() ?? 0);
            perks.Add(stat?["flex"].I() ?? 0);
            perks.Add(stat?["defense"].I() ?? 0);
            if (perks.Count != 9 || perks.Contains(0)) continue;
            string runeKey = $"{styles[0]?["style"].I()}|{styles[1]?["style"].I()}|{string.Join(',', perks)}";

            int s1 = p["summoner1Id"].I(), s2 = p["summoner2Id"].I();
            string spellKey = $"{Math.Min(s1, s2)},{Math.Max(s1, s2)}";

            var buys = purchases.TryGetValue(pid, out var b) ? b : new List<(long T, int Item)>();
            string start = string.Join(',', buys.Where(x => x.T <= 90_000).Select(x => x.Item).OrderBy(x => x));

            var legendaries = new List<int>();
            foreach (var x in buys)
                if (dd.IsLegendary(x.Item) && !legendaries.Contains(x.Item)) legendaries.Add(x.Item);
            string core = legendaries.Count >= 3 ? string.Join('>', legendaries.Take(3)) : "";

            int boots = buys.Where(x => dd.IsBoots(x.Item)).Select(x => x.Item).LastOrDefault();

            var (skillKey, first3) = SkillOrder(skills.TryGetValue(pid, out var sk) ? sk : new List<int>());

            store.Add(patch, new PlayerRecord(champ, pos, win, runeKey, spellKey, start, core,
                                              boots == 0 ? "" : boots.ToString(), legendaries, skillKey, first3));
        }
        store.CountMatch(patch);
    }

    static List<T> Get<T>(Dictionary<int, List<T>> d, int key)
    {
        if (!d.TryGetValue(key, out var l)) d[key] = l = new List<T>();
        return l;
    }

    /// <summary>Ordem de maximizar Q/W/E e as 3 primeiras habilidades upadas.</summary>
    static (string Priority, string First3) SkillOrder(List<int> ups)
    {
        if (ups.Count < 3) return ("", "");
        const string letters = " QWER";
        var rank = new int[5];
        var maxedAt = Enumerable.Repeat(int.MaxValue, 5).ToArray();
        for (int i = 0; i < ups.Count; i++)
        {
            int s = ups[i];
            if (s is < 1 or > 4) continue;
            rank[s]++;
            if (s <= 3 && rank[s] == 5) maxedAt[s] = i;
        }
        var order = new[] { 1, 2, 3 }.OrderBy(s => maxedAt[s]).ThenByDescending(s => rank[s]).Select(s => letters[s].ToString());
        var first = ups.Take(3).Select(s => s is >= 1 and <= 4 ? letters[s].ToString() : "?");
        return (string.Join(" > ", order), string.Join(", ", first));
    }
}
