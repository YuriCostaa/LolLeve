using System.Text.Json.Nodes;
using LolLeve.Data;

namespace LolLeve.Lcu;

/// <summary>Olha o cliente do LoL a cada 1s: aceita a fila e importa a build ao travar o campeao.</summary>
public sealed class ClientWatcher
{
    const int Flash = 4, Ghost = 6, Ignite = 14, Barrier = 21;
    const string ItemSetUid = "lolleve-";

    readonly LcuClient lcu;
    readonly Config cfg;
    readonly StatsStore store;
    readonly DataDragon dd;

    public volatile string Status = "Procurando o cliente do LoL...";
    public volatile string LastBuildText = "";
    public volatile Build? LastBuild;
    public volatile string Message = "";
    int lastPreviewChamp;

    DateTime? readySince;
    string? lastImportKey;

    public ClientWatcher(LcuClient lcu, Config cfg, StatsStore store, DataDragon dd)
    {
        this.lcu = lcu; this.cfg = cfg; this.store = store; this.dd = dd;
    }

    public void Start(CancellationToken ct) => _ = Task.Run(async () =>
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Tick(); }
            catch (Exception ex) { Log.Write("Erro no cliente: " + ex.Message); }
            try { await Task.Delay(1000, ct); } catch { break; }
        }
    }, ct);

    async Task Tick()
    {
        if (!lcu.TryConnect())
        {
            Status = "Cliente do LoL fechado";
            lastImportKey = null;
            readySince = null;
            return;
        }

        var phase = (await lcu.Get("/lol-gameflow/v1/gameflow-phase")).S();
        if (phase == "") { Status = "Conectando ao cliente..."; return; }
        Status = "Cliente conectado  •  " + PhaseName(phase);

        if (phase == "ReadyCheck") await HandleReadyCheck();
        else readySince = null;

        bool imported = lastImportKey != null;
        if (phase == "ChampSelect") await HandleChampSelect();
        else { lastImportKey = null; lastPreviewChamp = 0; }

        // o Blitz pode regravar as builds dele depois da nossa: limpa de novo ate o jogo carregar
        if (cfg.ImportItems && (imported && phase == "ChampSelect" || phase == "GameStart"))
            CleanForeignItemFiles(log: false);
    }

    static string PhaseName(string phase) => phase switch
    {
        "None" => "no menu",
        "Lobby" => "no lobby",
        "Matchmaking" => "procurando partida",
        "ReadyCheck" => "partida encontrada!",
        "ChampSelect" => "seleção de campeões",
        "GameStart" or "InProgress" => "em jogo",
        "Reconnect" => "reconectar",
        "WaitingForStats" or "PreEndOfGame" or "EndOfGame" => "fim de jogo",
        _ => phase,
    };

    async Task HandleReadyCheck()
    {
        if (!cfg.AutoAccept) return;
        var rc = await lcu.Get("/lol-matchmaking/v1/ready-check");
        if (rc?["state"].S() != "InProgress" || rc["playerResponse"].S() != "None") return;

        readySince ??= DateTime.Now;
        if ((DateTime.Now - readySince.Value).TotalSeconds < cfg.AcceptDelaySeconds) return;

        var (ok, _) = await lcu.Send(HttpMethod.Post, "/lol-matchmaking/v1/ready-check/accept");
        if (ok) Log.Write("Partida aceita automaticamente.");
    }

    async Task HandleChampSelect()
    {
        var s = await lcu.Get("/lol-champ-select/v1/session");
        if (s == null) return;

        long cell = s["localPlayerCellId"].L();
        var me = s["myTeam"].A().FirstOrDefault(p => p?["cellId"].L() == cell);
        if (me == null) return;

        int champ = me["championId"].I();
        if (champ == 0) return;
        string pos = me["assignedPosition"].S().ToUpperInvariant();

        // so importa quando o campeao foi TRAVADO (ou no ARAM/modos sem acao de escolha)
        bool hasPick = false, locked = false;
        foreach (var group in s["actions"].A())
            foreach (var a in group.A())
                if (a?["actorCellId"].L() == cell && a["type"].S() == "pick")
                {
                    hasPick = true;
                    if (a["completed"].B()) locked = true;
                }
        if (hasPick && !locked)
        {
            // passando o mouse no campeao: so mostra a previa, nao importa nada
            if (champ != lastPreviewChamp)
            {
                lastPreviewChamp = champ;
                var preview = store.GetBuild(champ, pos);
                if (preview != null) LastBuild = preview;
                else Message = $"Ainda sem partidas high elo de {dd.Champ(champ)}.";
            }
            return;
        }

        var key = $"{champ}:{pos}";
        if (key == lastImportKey) return;
        lastImportKey = key;

        var session = await lcu.Get("/lol-gameflow/v1/session");
        int mapId = session?["map"]?["id"].I() ?? 11;
        if (mapId != 11)
        {
            Log.Write($"{dd.Champ(champ)} travado, mas o mapa não é Summoner's Rift — não importei a build.");
            return;
        }

        var build = store.GetBuild(champ, pos);
        if (build == null)
        {
            Log.Write($"Ainda não tenho partidas high elo suficientes de {dd.Champ(champ)}. Deixe o coletor rodando.");
            return;
        }

        LastBuildText = build.Describe(dd);
        LastBuild = build;
        Log.Write($"{dd.Champ(champ)} ({DataDragon.PosName(build.Pos)}): importando build de {build.Games} partidas high elo.");

        if (cfg.ImportRunes) await ApplyRunes(build);
        if (cfg.ImportSpells) await ApplySpells(build, me);
        if (cfg.ImportItems) await ApplyItemSet(build);
    }

    async Task ApplyRunes(Build b)
    {
        var perks = b.Perks;
        if (perks.Length != 9) return;

        // remove a pagina antiga do LolLeve
        foreach (var page in (await lcu.Get("/lol-perks/v1/pages")).A())
            if (page?["name"].S().StartsWith("LolLeve") == true && page["isDeletable"].B())
                await lcu.Send(HttpMethod.Delete, $"/lol-perks/v1/pages/{page["id"].L()}");

        JsonObject Body() => new()
        {
            ["name"] = $"LolLeve: {dd.Champ(b.Champ)}",
            ["primaryStyleId"] = b.PrimaryStyle,
            ["subStyleId"] = b.SubStyle,
            ["selectedPerkIds"] = new JsonArray(perks.Select(p => (JsonNode?)JsonValue.Create(p)).ToArray()),
            ["current"] = true,
        };

        var (ok, _) = await lcu.Send(HttpMethod.Post, "/lol-perks/v1/pages", Body());
        if (!ok)
        {
            // limite de paginas cheio: substitui a pagina selecionada (igual Blitz/Porofessor fazem)
            var cur = await lcu.Get("/lol-perks/v1/currentpage");
            if (cur != null && cur["isDeletable"].B())
            {
                await lcu.Send(HttpMethod.Delete, $"/lol-perks/v1/pages/{cur["id"].L()}");
                (ok, _) = await lcu.Send(HttpMethod.Post, "/lol-perks/v1/pages", Body());
                if (ok) Log.Write($"Páginas de runa cheias: substituí a página \"{cur["name"].S()}\".");
            }
        }
        Log.Write(ok ? "  ✓ Runas importadas" : "  ✗ Não consegui importar as runas");
    }

    async Task ApplySpells(Build b, JsonNode me)
    {
        var ids = b.SpellIds;
        if (ids.Length != 2) return;

        // teclas fixas: Flash e Fantasma no F; Incendiar e Barreira no D.
        // Prioridade de quem vai pro F: Flash > Fantasma > o outro (quando nenhum dos dois e D-fixo).
        int a = ids[0], c = ids[1];
        static int FPriority(int id) => id switch
        {
            Flash => 3,
            Ghost => 2,
            Ignite or Barrier => 0,
            _ => 1,
        };
        if (FPriority(a) > FPriority(c)) (a, c) = (c, a);   // c (tecla F) fica com a maior prioridade

        var body = new JsonObject { ["spell1Id"] = a, ["spell2Id"] = c };
        var (ok, _) = await lcu.Send(HttpMethod.Patch, "/lol-champ-select/v1/session/my-selection", body);
        Log.Write(ok ? $"  ✓ Feitiços: {dd.Spell(a)} (D) + {dd.Spell(c)} (F)" : "  ✗ Não consegui trocar os feitiços");
    }

    async Task ApplyItemSet(Build b)
    {
        var summoner = await lcu.Get("/lol-summoner/v1/current-summoner");
        long sid = summoner?["summonerId"].L() ?? 0;
        if (sid == 0) return;

        var path = $"/lol-item-sets/v1/item-sets/{sid}/sets";
        if (await lcu.Get(path) is not JsonObject sets) return;

        var list = sets["itemSets"] as JsonArray;
        if (list == null) { list = new JsonArray(); sets["itemSets"] = list; }
        // deixa so a build do LolLeve: tira as de outros apps (Blitz, OP.GG...) e a antiga deste campeao
        var uid = ItemSetUid + b.Champ;
        int removed = 0;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            var u = list[i]?["uid"].S() ?? "";
            if (u == uid || !u.StartsWith(ItemSetUid)) { if (u != uid) removed++; list.RemoveAt(i); }
        }
        if (removed > 0) Log.Write($"  ✓ Removi {removed} build(s) de itens de outros apps");

        static JsonObject Block(string title, IEnumerable<int> ids) => new()
        {
            ["type"] = title,
            ["hideIfSummonerSpell"] = "",
            ["showIfSummonerSpell"] = "",
            ["items"] = new JsonArray(ids.GroupBy(i => i)
                .Select(g => (JsonNode?)new JsonObject { ["id"] = g.Key.ToString(), ["count"] = g.Count() }).ToArray()),
        };

        var blocks = new JsonArray();
        if (b.StartIds.Length > 0)
            blocks.Add(Block($"Iniciais  •  Habilidades: {b.Skills?.Key}  (começo {b.First3?.Key})", b.StartIds));
        if (b.BootsId != 0) blocks.Add(Block($"Botas  ({b.Boots!.Wr:P0} vitória)", new[] { b.BootsId }));
        if (b.CoreIds.Length > 0) blocks.Add(Block($"Build principal, nessa ordem  ({b.Core!.Wr:P0} vitória)", b.CoreIds));
        if (b.Situational.Count > 0)
            blocks.Add(Block("Situacionais (maior vitória primeiro)", b.Situational.Select(p => int.Parse(p.Key))));

        list.Add(new JsonObject
        {
            ["title"] = $"LolLeve {dd.Champ(b.Champ)} {DataDragon.PosName(b.Pos)} ({b.WinRate:P0})",
            ["type"] = "custom",
            ["map"] = "any",
            ["mode"] = "any",
            ["priority"] = false,
            ["sortrank"] = 0,
            ["startedFrom"] = "blank",
            ["uid"] = uid,
            ["associatedChampions"] = new JsonArray(JsonValue.Create(b.Champ)),
            ["associatedMaps"] = new JsonArray(JsonValue.Create(11)),
            ["preferredItemSlots"] = new JsonArray(),
            ["blocks"] = blocks,
        });

        var (ok, _) = await lcu.Send(HttpMethod.Put, path, sets);
        Log.Write(ok ? "  ✓ Build de itens importada (aparece na loja dentro do jogo)" : "  ✗ Não consegui importar os itens");
        CleanForeignItemFiles(log: true);
    }

    /// <summary>
    /// Blitz, OP.GG, U.GG etc. gravam builds direto em arquivos na pasta Config do jogo
    /// (as "Global" aparecem pra qualquer campeao). Apaga esses arquivos; os RIOT_ItemSet_*
    /// sao a copia que o proprio cliente faz das builds do LolLeve e ficam.
    /// </summary>
    void CleanForeignItemFiles(bool log)
    {
        int n = 0;
        try
        {
            var cfgDir = Path.Combine(lcu.GameDir, "Config");
            var dirs = new List<string> { Path.Combine(cfgDir, "Global", "Recommended") };
            var champs = Path.Combine(cfgDir, "Champions");
            if (Directory.Exists(champs))
                dirs.AddRange(Directory.EnumerateDirectories(champs).Select(d => Path.Combine(d, "Recommended")));

            foreach (var d in dirs.Where(Directory.Exists))
                foreach (var f in Directory.EnumerateFiles(d, "*.json"))
                {
                    if (Path.GetFileName(f).StartsWith("RIOT_ItemSet_", StringComparison.OrdinalIgnoreCase)) continue;
                    try { File.Delete(f); n++; } catch { }
                }
        }
        catch { }
        if (n > 0 && log) Log.Write($"  ✓ Apaguei {n} arquivo(s) de build de outros apps (Blitz/OP.GG)");
    }
}
