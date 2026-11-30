using System.Text;
using System.Text.Json.Nodes;
using LolLeve.Data;
using LolLeve.Lcu;

namespace LolLeve;

/// <summary>
/// LolLeve.exe --selftest   → %APPDATA%\LolLeve\selftest.txt (so leitura, nao muda nada no cliente)
/// LolLeve.exe --screenshot → %APPDATA%\LolLeve\screenshot.png (janela com build de exemplo)
/// </summary>
static class SelfTest
{
    /// <summary>Banco em memoria com 80 partidas sinteticas de Aatrox topo.</summary>
    static StatsStore Synthetic(DataDragon dd)
    {
        var store = new StatsStore();
        var rnd = new Random(1);
        int[] extras = { 3053, 3026, 6694, 3065, 3742, 6631 };
        for (int g = 0; g < 80; g++)
        {
            bool runeA = g % 3 != 0;           // pagina A em 2/3 dos jogos e ganha mais
            bool win = runeA ? rnd.NextDouble() < 0.58 : rnd.NextDouble() < 0.45;
            var match = JsonNode.Parse($$$"""
            {"info":{"gameVersion":"{{{dd.Patch.Major}}}.{{{dd.Patch.Minor}}}.1.1","gameDuration":1800,"participants":[
              {"participantId":1,"championId":266,"teamPosition":"TOP","win":{{{(win ? "true" : "false")}}},
               "summoner1Id":4,"summoner2Id":12,
               "perks":{"statPerks":{"offense":5008,"flex":5008,"defense":5011},
                 "styles":[{"style":8000,"selections":[{"perk":{{{(runeA ? 8010 : 8005)}}}},{"perk":9111},{"perk":9104},{"perk":8299}]},
                           {"style":8400,"selections":[{"perk":8444},{"perk":8242}]}]}}]}}
            """)!;
            int e1 = extras[rnd.Next(extras.Length)], e2 = extras[rnd.Next(extras.Length)];
            var tl = JsonNode.Parse($$$"""
            {"info":{"frames":[{"events":[
              {"type":"ITEM_PURCHASED","participantId":1,"itemId":1055,"timestamp":5000},
              {"type":"ITEM_PURCHASED","participantId":1,"itemId":2003,"timestamp":6000},
              {"type":"ITEM_PURCHASED","participantId":1,"itemId":3047,"timestamp":400000},
              {"type":"ITEM_PURCHASED","participantId":1,"itemId":6692,"timestamp":500000},
              {"type":"ITEM_PURCHASED","participantId":1,"itemId":3071,"timestamp":800000},
              {"type":"ITEM_PURCHASED","participantId":1,"itemId":6333,"timestamp":1100000},
              {"type":"ITEM_PURCHASED","participantId":1,"itemId":{{{e1}}},"timestamp":1400000},
              {"type":"ITEM_PURCHASED","participantId":1,"itemId":{{{e2}}},"timestamp":1600000},
              {"type":"SKILL_LEVEL_UP","participantId":1,"skillSlot":1,"levelUpType":"NORMAL"},
              {"type":"SKILL_LEVEL_UP","participantId":1,"skillSlot":3,"levelUpType":"NORMAL"},
              {"type":"SKILL_LEVEL_UP","participantId":1,"skillSlot":2,"levelUpType":"NORMAL"},
              {"type":"SKILL_LEVEL_UP","participantId":1,"skillSlot":1,"levelUpType":"NORMAL"},
              {"type":"SKILL_LEVEL_UP","participantId":1,"skillSlot":1,"levelUpType":"NORMAL"},
              {"type":"SKILL_LEVEL_UP","participantId":1,"skillSlot":4,"levelUpType":"NORMAL"},
              {"type":"SKILL_LEVEL_UP","participantId":1,"skillSlot":1,"levelUpType":"NORMAL"},
              {"type":"SKILL_LEVEL_UP","participantId":1,"skillSlot":3,"levelUpType":"NORMAL"},
              {"type":"SKILL_LEVEL_UP","participantId":1,"skillSlot":1,"levelUpType":"NORMAL"}
            ]}]}}
            """)!;
            MatchParser.Process(match, tl, store, dd);
        }
        return store;
    }

    public static async Task Run()
    {
        var sb = new StringBuilder();
        try
        {
            var dd = new DataDragon();
            await dd.LoadAsync();
            sb.AppendLine($"DataDragon OK: versao {dd.Version}, patch {dd.Patch}");
            sb.AppendLine($"  Icones: {dd.ChampIcon(266)} | {dd.ItemIcon(3031)} | {dd.SpellIcon(4)} | {dd.PerkIcon(8010)}");
            foreach (var id in new[] { 3031, 6672, 3047, 1055, 2003, 1001 })
                sb.AppendLine($"  Item {id} {dd.Item(id)}: lendario={dd.IsLegendary(id)} bota={dd.IsBoots(id)}");
            var b = Synthetic(dd).GetBuild(266, "TOP");
            sb.AppendLine(b == null ? "Build sintetica: NULL (erro)" : "Build sintetica:\n" + b.Describe(dd));
        }
        catch (Exception ex) { sb.AppendLine("ERRO DataDragon/parser: " + ex); }

        try
        {
            using var lcu = new LcuClient();
            if (!lcu.TryConnect()) sb.AppendLine("LCU: cliente do LoL fechado (normal se nao estiver aberto)");
            else
            {
                sb.AppendLine("LCU conectado.");
                sb.AppendLine($"  Fase: {(await lcu.Get("/lol-gameflow/v1/gameflow-phase")).S()}");
            }
        }
        catch (Exception ex) { sb.AppendLine("ERRO LCU: " + ex.Message); }

        Directory.CreateDirectory(Config.Dir);
        await File.WriteAllTextAsync(Path.Combine(Config.Dir, "selftest.txt"), sb.ToString());
    }

    public static void Screenshot(int realChamp = 0, string realPos = "")
    {
        Program.Demo = true;
        Func<DataDragon, Build?> make = realChamp == 0
            ? dd => Synthetic(dd).GetBuild(266, "TOP")
            : _ => StatsStore.Load().GetBuild(realChamp, realPos);
        var form = new MainForm(false)
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-5000, 0),
            ShowInTaskbar = false,
        };
        form.Shown += async (_, _) =>
        {
            try
            {
                await form.LoadDemo(make);
                // janela fora da tela nao recebe WM_PAINT: desenha uma vez pra pedir os icones
                using (var warm = new Bitmap(form.Width, form.Height))
                    form.DrawToBitmap(warm, new Rectangle(Point.Empty, form.Size));
                await Task.Delay(8000); // tempo pros icones baixarem
                using var bmp = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(bmp, new Rectangle(Point.Empty, form.Size));
                Directory.CreateDirectory(Config.Dir);
                bmp.Save(Path.Combine(Config.Dir, "screenshot.png"));
            }
            catch (Exception ex) { File.WriteAllText(Path.Combine(Config.Dir, "screenshot-erro.txt"), ex.ToString()); }
            Application.Exit();
        };
        Application.Run(form);
    }
}
