using System.Collections.Concurrent;

namespace LolLeve.Data;

/// <summary>
/// Coleta em segundo plano partidas ranqueadas solo/duo de jogadores Challenger e Grao-Mestre,
/// so do patch atual (e do anterior enquanto o atual tem pouca amostra).
/// </summary>
public sealed class Collector
{
    public static readonly (string Platform, string Label)[] Supported =
    {
        ("br1", "BR"), ("kr", "KR"), ("euw1", "EUW"), ("na1", "NA"),
    };

    static string Routing(string platform) => platform switch
    {
        "kr" or "jp1" => "asia",
        "euw1" or "eun1" or "tr1" or "me1" => "europe",
        _ => "americas",
    };

    readonly Config cfg;
    readonly StatsStore store;
    readonly DataDragon dd;
    readonly RiotApi api;
    readonly ConcurrentDictionary<string, string> status = new();
    int processed;

    public int Processed => processed;

    public string StatusText =>
        string.Join("   ", Supported.Select(s => $"{s.Label}: {status.GetValueOrDefault(s.Platform, "-")}"));

    public Collector(Config cfg, StatsStore store, DataDragon dd, RiotApi api)
    {
        this.cfg = cfg; this.store = store; this.dd = dd; this.api = api;
    }

    public void Start(CancellationToken ct)
    {
        foreach (var (platform, _) in Supported)
            _ = Task.Run(() => RegionLoop(platform, ct), ct);
    }

    async Task RegionLoop(string platform, CancellationToken ct)
    {
        var routing = Routing(platform);
        var players = new List<string>();
        int next = 0;
        DateTime loadedAt = DateTime.MinValue;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (!cfg.Collect || !cfg.Regions.Contains(platform)) { status[platform] = "desligado"; await Task.Delay(3000, ct); continue; }
                if (string.IsNullOrEmpty(cfg.ApiKey)) { status[platform] = "falta a chave da API"; await Task.Delay(3000, ct); continue; }
                if (api.KeyRejected) { status[platform] = "chave expirada/inválida"; await Task.Delay(3000, ct); continue; }
                if (!dd.Loaded) { status[platform] = "carregando..."; await Task.Delay(2000, ct); continue; }

                if (next >= players.Count || DateTime.Now - loadedAt > TimeSpan.FromHours(3))
                {
                    status[platform] = "buscando jogadores high elo...";
                    players = await LoadPlayers(platform, ct);
                    next = 0;
                    loadedAt = DateTime.Now;
                    if (players.Count == 0) { await Task.Delay(30_000, ct); continue; }
                }

                var puuid = players[next++];
                long since = DateTimeOffset.UtcNow.AddDays(-21).ToUnixTimeSeconds();
                var ids = await api.Get(routing,
                    $"/lol/match/v5/matches/by-puuid/{puuid}/ids?queue=420&type=ranked&start=0&count=10&startTime={since}", ct);

                var min = MinPatch();
                foreach (var idNode in ids.A())
                {
                    var id = idNode.S();
                    if (id == "" || !store.TryMarkSeen(id)) continue;

                    var match = await api.Get(routing, $"/lol/match/v5/matches/{id}", ct);
                    var info = match?["info"];
                    if (info == null) continue;

                    var patch = StatsStore.ParsePatch(StatsStore.PatchKey(info["gameVersion"].S()));
                    if (patch.CompareTo(min) < 0) break;               // lista vem da mais nova pra mais velha
                    if (info["gameDuration"].L() < 900) continue;      // remake / FF antes dos 15

                    var timeline = await api.Get(routing, $"/lol/match/v5/matches/{id}/timeline", ct);
                    if (timeline == null) continue;

                    MatchParser.Process(match!, timeline, store, dd);
                    int n = Interlocked.Increment(ref processed);
                    if (n % 25 == 0)
                    {
                        store.Save();
                        // cada timeline tem ~1 MB de JSON: devolve essa memoria pro Windows
                        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                    }
                }
                status[platform] = $"coletando ({next}/{players.Count} jogadores)";
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                status[platform] = "erro, tentando de novo";
                Log.Write($"[{platform}] {ex.Message}");
                try { await Task.Delay(15_000, ct); } catch { break; }
            }
        }
    }

    (int, int) MinPatch()
    {
        var (major, minor) = dd.Patch;
        return minor > 1 ? (major, minor - 1) : (major - 1, 0);
    }

    async Task<List<string>> LoadPlayers(string platform, CancellationToken ct)
    {
        var list = new List<string>();
        foreach (var tier in new[] { "challengerleagues", "grandmasterleagues" })
        {
            var league = await api.Get(platform, $"/lol/league/v4/{tier}/by-queue/RANKED_SOLO_5x5", ct);
            foreach (var e in league?["entries"].A() ?? new System.Text.Json.Nodes.JsonArray())
            {
                var puuid = e?["puuid"].S() ?? "";
                if (puuid != "") list.Add(puuid);
            }
        }
        Random.Shared.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list));
        if (list.Count > 0) Log.Write($"[{platform}] {list.Count} jogadores Challenger/Grão-Mestre na fila de coleta.");
        return list;
    }
}
