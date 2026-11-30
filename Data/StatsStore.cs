using System.Text;
using System.Text.Json;

namespace LolLeve.Data;

public sealed class Counter
{
    public int G { get; set; }
    public int W { get; set; }
}

/// <summary>Contagem de jogos/vitorias de um campeao numa rota, por opcao escolhida.</summary>
public sealed class CpStats
{
    public int G { get; set; }
    public int W { get; set; }
    public Dictionary<string, Counter> Runes { get; set; } = new();
    public Dictionary<string, Counter> Spells { get; set; } = new();
    public Dictionary<string, Counter> Start { get; set; } = new();
    public Dictionary<string, Counter> Core { get; set; } = new();
    public Dictionary<string, Counter> Boots { get; set; } = new();
    public Dictionary<string, Counter> Items { get; set; } = new();
    public Dictionary<string, Counter> Skills { get; set; } = new();
    public Dictionary<string, Counter> First3 { get; set; } = new();

    public static void Inc(Dictionary<string, Counter> d, string key, bool win, int g = 1, int w = -1)
    {
        if (string.IsNullOrEmpty(key)) return;
        if (!d.TryGetValue(key, out var c)) d[key] = c = new Counter();
        c.G += g;
        c.W += w >= 0 ? w : (win ? 1 : 0);
    }

    public void MergeFrom(CpStats o)
    {
        G += o.G; W += o.W;
        static void M(Dictionary<string, Counter> dst, Dictionary<string, Counter> src)
        {
            foreach (var (k, c) in src) Inc(dst, k, false, c.G, c.W);
        }
        M(Runes, o.Runes); M(Spells, o.Spells); M(Start, o.Start); M(Core, o.Core);
        M(Boots, o.Boots); M(Items, o.Items); M(Skills, o.Skills); M(First3, o.First3);
    }
}

public sealed class StatsData
{
    /// <summary>patch ("16.23") -> "campeao:ROTA" -> estatisticas</summary>
    public Dictionary<string, Dictionary<string, CpStats>> Patches { get; set; } = new();
    public Dictionary<string, int> Matches { get; set; } = new();
    public List<string> Seen { get; set; } = new();
}

public sealed record PlayerRecord(int Champ, string Pos, bool Win, string Runes, string Spells, string Start,
                                  string Core, string Boots, List<int> Items, string Skills, string First3);

public sealed record Pick(string Key, int G, double Wr, double Score);

public sealed class Build
{
    public int Champ;
    public string Pos = "";
    public int Games;
    public double WinRate;
    public Pick? Runes, Spells, Start, Core, Boots, Skills, First3;
    public List<Pick> Situational = new();

    public int PrimaryStyle => Runes == null ? 0 : int.Parse(Runes.Key.Split('|')[0]);
    public int SubStyle => Runes == null ? 0 : int.Parse(Runes.Key.Split('|')[1]);
    public int[] Perks => Runes == null ? Array.Empty<int>() : Ints(Runes.Key.Split('|')[2], ',');
    public int[] SpellIds => Spells == null ? Array.Empty<int>() : Ints(Spells.Key, ',');
    public int[] StartIds => Start == null ? Array.Empty<int>() : Ints(Start.Key, ',');
    public int[] CoreIds => Core == null ? Array.Empty<int>() : Ints(Core.Key, '>');
    public int BootsId => Boots == null ? 0 : int.Parse(Boots.Key);

    static int[] Ints(string s, char sep) => s.Split(sep, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();

    static string Stat(Pick? p) => p == null ? "" : $"  ({p.Wr:P1} em {p.G} jogos)";

    public string Describe(DataDragon dd)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{dd.Champ(Champ)} — {DataDragon.PosName(Pos)}   |   {Games} partidas high elo   |   {WinRate:P1} de vitória");
        sb.AppendLine();
        if (Runes != null)
        {
            var p = Perks;
            sb.AppendLine($"RUNAS{Stat(Runes)}");
            sb.AppendLine($"  {dd.Perk(PrimaryStyle)}: {string.Join(", ", p.Take(4).Select(dd.Perk))}");
            sb.AppendLine($"  {dd.Perk(SubStyle)}: {string.Join(", ", p.Skip(4).Take(2).Select(dd.Perk))}");
            sb.AppendLine($"  Fragmentos: {string.Join(", ", p.Skip(6).Select(dd.Perk))}");
        }
        if (Spells != null) sb.AppendLine($"FEITIÇOS:{string.Join(" + ", SpellIds.Select(dd.Spell))}{Stat(Spells)}");
        if (Start != null) sb.AppendLine($"INICIAIS: {string.Join(", ", StartIds.Select(dd.Item))}{Stat(Start)}");
        if (Core != null) sb.AppendLine($"BUILD: {string.Join(" > ", CoreIds.Select(dd.Item))}{Stat(Core)}");
        if (Boots != null) sb.AppendLine($"BOTAS: {dd.Item(BootsId)}{Stat(Boots)}");
        if (Situational.Count > 0)
            sb.AppendLine($"SITUACIONAIS: {string.Join(", ", Situational.Select(s => $"{dd.Item(int.Parse(s.Key))} {s.Wr:P0}"))}");
        if (Skills != null) sb.AppendLine($"HABILIDADES: {Skills.Key}   (começo {First3?.Key}){Stat(Skills)}");
        return sb.ToString();
    }
}

/// <summary>Guarda as estatisticas agregadas (nao as partidas) em %APPDATA%\LolLeve\stats.json.</summary>
public sealed class StatsStore
{
    const int MaxSeen = 100_000;
    const int MinGamesCurrentPatch = 40;   // abaixo disso mistura com o patch anterior
    const int MinGamesBuild = 8;           // abaixo disso nao arrisca uma build

    readonly object gate = new();
    StatsData data = new();
    HashSet<string> seen = new();

    static string FilePath => Path.Combine(Config.Dir, "stats.json");

    public static StatsStore Load()
    {
        var s = new StatsStore();
        try
        {
            if (File.Exists(FilePath))
            {
                s.data = JsonSerializer.Deserialize<StatsData>(File.ReadAllText(FilePath)) ?? new StatsData();
                s.seen = new HashSet<string>(s.data.Seen);
            }
        }
        catch (Exception ex) { Log.Write("Não consegui ler as estatísticas salvas, começando do zero: " + ex.Message); }
        return s;
    }

    public void Save()
    {
        string json;
        lock (gate) json = JsonSerializer.Serialize(data);
        try
        {
            Directory.CreateDirectory(Config.Dir);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch (Exception ex) { Log.Write("Erro ao salvar estatísticas: " + ex.Message); }
    }

    public static string PatchKey(string gameVersion)
    {
        var p = gameVersion.Split('.');
        return p.Length >= 2 ? $"{p[0]}.{p[1]}" : gameVersion;
    }

    public static (int, int) ParsePatch(string key)
    {
        var p = key.Split('.');
        return p.Length >= 2 && int.TryParse(p[0], out var a) && int.TryParse(p[1], out var b) ? (a, b) : (0, 0);
    }

    /// <summary>Marca a partida como vista. Retorna false se ja tinha sido processada.</summary>
    public bool TryMarkSeen(string matchId)
    {
        lock (gate)
        {
            if (!seen.Add(matchId)) return false;
            data.Seen.Add(matchId);
            if (data.Seen.Count > MaxSeen)
            {
                const int drop = 10_000;
                foreach (var old in data.Seen.Take(drop)) seen.Remove(old);
                data.Seen.RemoveRange(0, drop);
            }
            return true;
        }
    }

    public void Add(string patch, PlayerRecord r)
    {
        lock (gate)
        {
            if (!data.Patches.TryGetValue(patch, out var champs))
            {
                data.Patches[patch] = new Dictionary<string, CpStats>();
                Prune();
                if (!data.Patches.TryGetValue(patch, out champs)) return; // patch velho demais
            }
            var key = $"{r.Champ}:{r.Pos}";
            if (!champs.TryGetValue(key, out var cs)) champs[key] = cs = new CpStats();
            cs.G++;
            if (r.Win) cs.W++;
            CpStats.Inc(cs.Runes, r.Runes, r.Win);
            CpStats.Inc(cs.Spells, r.Spells, r.Win);
            CpStats.Inc(cs.Start, r.Start, r.Win);
            CpStats.Inc(cs.Core, r.Core, r.Win);
            CpStats.Inc(cs.Boots, r.Boots, r.Win);
            CpStats.Inc(cs.Skills, r.Skills, r.Win);
            CpStats.Inc(cs.First3, r.First3, r.Win);
            foreach (var it in r.Items) CpStats.Inc(cs.Items, it.ToString(), r.Win);
        }
    }

    public void CountMatch(string patch)
    {
        lock (gate)
            if (data.Patches.ContainsKey(patch))
                data.Matches[patch] = data.Matches.GetValueOrDefault(patch) + 1;
    }

    /// <summary>Mantem so os 2 patches mais novos.</summary>
    void Prune()
    {
        foreach (var old in data.Patches.Keys.OrderByDescending(ParsePatch).Skip(2).ToList())
        {
            data.Patches.Remove(old);
            data.Matches.Remove(old);
        }
    }

    public (string Patch, int Matches) Summary()
    {
        lock (gate)
        {
            var k = data.Patches.Keys.OrderByDescending(ParsePatch).FirstOrDefault();
            return k == null ? ("-", 0) : (k, data.Matches.GetValueOrDefault(k));
        }
    }

    /// <summary>
    /// Limite inferior de Wilson: "taxa de vitoria com confianca".
    /// 56% em 500 jogos ganha de 100% em 2 jogos; com amostra parecida, vence quem ganha mais.
    /// </summary>
    static double Wilson(int w, int n, double z = 1.28)
    {
        if (n == 0) return 0;
        double p = (double)w / n, z2 = z * z;
        return (p + z2 / (2 * n) - z * Math.Sqrt(p * (1 - p) / n + z2 / (4.0 * n * n))) / (1 + z2 / n);
    }

    static IEnumerable<Pick> Ranked(Dictionary<string, Counter> d) =>
        d.Select(kv => new Pick(kv.Key, kv.Value.G, kv.Value.G == 0 ? 0 : (double)kv.Value.W / kv.Value.G, Wilson(kv.Value.W, kv.Value.G)))
         .OrderByDescending(p => p.Score).ThenByDescending(p => p.G);

    /// <summary>
    /// Melhor opcao: so concorre quem aparece em pelo menos 15% dos jogos (e 3+ jogos);
    /// entre essas, ganha a maior taxa de vitoria com confianca. Sem nenhuma assim, usa a mais jogada.
    /// </summary>
    static Pick? Best(Dictionary<string, Counter> d)
    {
        if (d.Count == 0) return null;
        int total = d.Values.Sum(c => c.G);
        int min = Math.Max(3, (int)Math.Ceiling(total * 0.15));
        return Ranked(d).Where(p => p.G >= min).FirstOrDefault()
               ?? Ranked(d).OrderByDescending(p => p.G).First();
    }

    public Build? GetBuild(int champ, string pos)
    {
        lock (gate)
        {
            var patches = data.Patches.Keys.OrderByDescending(ParsePatch).ToList();
            if (patches.Count == 0) return null;

            CpStats? Find(string patch, string p) =>
                data.Patches.TryGetValue(patch, out var c) && c.TryGetValue($"{champ}:{p}", out var s) ? s : null;

            // rota desconhecida (blind) ou sem dados nessa rota: usa a rota mais jogada do campeao
            int GamesAt(string p) => patches.Take(2).Sum(pt => Find(pt, p)?.G ?? 0);
            if (string.IsNullOrEmpty(pos) || GamesAt(pos) < MinGamesBuild)
            {
                var bestPos = new[] { "TOP", "JUNGLE", "MIDDLE", "BOTTOM", "UTILITY" }
                    .OrderByDescending(GamesAt).First();
                if (GamesAt(bestPos) >= MinGamesBuild) pos = bestPos;
            }

            var merged = new CpStats();
            if (Find(patches[0], pos) is { } cur) merged.MergeFrom(cur);
            if (merged.G < MinGamesCurrentPatch && patches.Count > 1 && Find(patches[1], pos) is { } prev)
                merged.MergeFrom(prev);
            if (merged.G < MinGamesBuild) return null;

            var b = new Build
            {
                Champ = champ,
                Pos = pos,
                Games = merged.G,
                WinRate = (double)merged.W / merged.G,
                Runes = Best(merged.Runes),
                Spells = Best(merged.Spells),
                Start = Best(merged.Start),
                Core = Best(merged.Core),
                Boots = Best(merged.Boots),
                Skills = Best(merged.Skills),
                First3 = Best(merged.First3),
            };
            var exclude = new HashSet<string>(b.CoreIds.Select(i => i.ToString()));
            int minItem = Math.Max(3, (int)Math.Ceiling(merged.G * 0.08));
            b.Situational = Ranked(merged.Items).Where(p => !exclude.Contains(p.Key) && p.G >= minItem).Take(6).ToList();
            return b;
        }
    }
}
