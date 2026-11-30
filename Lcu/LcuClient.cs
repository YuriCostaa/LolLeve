using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace LolLeve.Lcu;

/// <summary>
/// Fala com a API local do cliente do LoL (LCU). Porta e senha vem do arquivo "lockfile"
/// que o cliente cria na pasta de instalacao enquanto esta aberto.
/// </summary>
public sealed class LcuClient : IDisposable
{
    const string DefaultDir = @"C:\Riot Games\League of Legends";
    HttpClient? http;
    string? lockContent;

    /// <summary>Pasta do jogo (onde fica o lockfile e a pasta Config).</summary>
    public string GameDir { get; private set; } = DefaultDir;

    public bool TryConnect()
    {
        var lockfile = FindLockfile();
        if (lockfile == null) { Reset(); return false; }
        GameDir = Path.GetDirectoryName(lockfile) ?? DefaultDir;

        string content;
        try
        {
            using var fs = new FileStream(lockfile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs);
            content = sr.ReadToEnd().Trim();
        }
        catch { Reset(); return false; }

        if (http != null && content == lockContent) return true;

        // formato: nome:pid:porta:senha:protocolo
        var p = content.Split(':');
        if (p.Length < 5 || !int.TryParse(p[2], out var port)) { Reset(); return false; }

        Reset();
        var handler = new HttpClientHandler
        {
            // o cliente usa certificado autoassinado da Riot em 127.0.0.1
            ServerCertificateCustomValidationCallback = (_, _, _, _) => true
        };
        http = new HttpClient(handler)
        {
            BaseAddress = new Uri($"https://127.0.0.1:{port}"),
            Timeout = TimeSpan.FromSeconds(5)
        };
        http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes("riot:" + p[3])));
        lockContent = content;
        return true;
    }

    static string? FindLockfile()
    {
        var procs = Process.GetProcessesByName("LeagueClientUx");
        if (procs.Length == 0) return null;

        string? dir = null;
        try { dir = Path.GetDirectoryName(procs[0].MainModule?.FileName); } catch { }
        foreach (var pr in procs) pr.Dispose();

        foreach (var d in new[] { dir, DefaultDir })
        {
            if (d == null) continue;
            var f = Path.Combine(d, "lockfile");
            if (File.Exists(f)) return f;
        }
        return null;
    }

    public async Task<(bool Ok, string Body)> Send(HttpMethod method, string path, JsonNode? body = null)
    {
        var client = http;
        if (client == null) return (false, "");
        try
        {
            using var req = new HttpRequestMessage(method, path);
            if (body != null)
                req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            using var resp = await client.SendAsync(req);
            var text = await resp.Content.ReadAsStringAsync();
            return (resp.IsSuccessStatusCode, text);
        }
        catch (HttpRequestException) { Reset(); return (false, ""); }
        catch (TaskCanceledException) { return (false, ""); }
    }

    public async Task<JsonNode?> Get(string path)
    {
        var (ok, text) = await Send(HttpMethod.Get, path);
        if (!ok || string.IsNullOrWhiteSpace(text)) return null;
        try { return JsonNode.Parse(text); } catch { return null; }
    }

    void Reset()
    {
        http?.Dispose();
        http = null;
        lockContent = null;
    }

    public void Dispose() => Reset();
}
