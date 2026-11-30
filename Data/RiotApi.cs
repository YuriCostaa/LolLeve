using System.Collections.Concurrent;
using System.Text.Json.Nodes;

namespace LolLeve.Data;

/// <summary>
/// Cliente da API oficial da Riot com controle de limite.
/// Chave de desenvolvedor: 20 req/s e 100 req/2min POR REGIAO — por isso coletar de
/// BR, KR e EUW ao mesmo tempo triplica a velocidade.
/// </summary>
public sealed class RiotApi
{
    readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(20) };
    readonly ConcurrentDictionary<string, RateLimiter> limiters = new();
    readonly Func<string> keyProvider;

    /// <summary>A Riot recusou a chave (expirada ou invalida). Fica true ate trocar a chave.</summary>
    public volatile bool KeyRejected;

    public RiotApi(Func<string> keyProvider) => this.keyProvider = keyProvider;

    public DateTime RejectedAt { get; private set; }
    public void ResetKey() => KeyRejected = false;

    public async Task<JsonNode?> Get(string host, string path, CancellationToken ct)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            if (KeyRejected) return null;
            await limiters.GetOrAdd(host, _ => new RateLimiter()).WaitAsync(ct);

            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://{host}.api.riotgames.com{path}");
            req.Headers.Add("X-Riot-Token", keyProvider());

            HttpResponseMessage resp;
            try { resp = await http.SendAsync(req, ct); }
            catch (HttpRequestException) { await Task.Delay(5000, ct); continue; }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested) { continue; }

            using (resp)
            {
                int code = (int)resp.StatusCode;
                if (resp.IsSuccessStatusCode)
                    return JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct));
                if (code is 401 or 403)
                {
                    if (!KeyRejected)
                        Log.Write($"A Riot recusou a chave da API (erro {code}): ela venceu ou foi copiada errada. Gere outra em developer.riotgames.com.");
                    KeyRejected = true;
                    RejectedAt = DateTime.Now;
                    return null;
                }
                if (code == 404) return null;
                if (code == 429)
                {
                    var wait = resp.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(10);
                    await Task.Delay(wait + TimeSpan.FromSeconds(1), ct);
                    continue;
                }
                await Task.Delay(5000 * (attempt + 1), ct); // 5xx: Riot instavel
            }
        }
        return null;
    }

    sealed class RateLimiter
    {
        const int PerSecond = 18;      // limite real 20
        const int PerTwoMin = 95;      // limite real 100
        readonly Queue<long> sec = new(), twoMin = new();
        readonly object gate = new();

        public async Task WaitAsync(CancellationToken ct)
        {
            while (true)
            {
                long waitMs;
                lock (gate)
                {
                    long now = Environment.TickCount64;
                    while (sec.Count > 0 && now - sec.Peek() >= 1000) sec.Dequeue();
                    while (twoMin.Count > 0 && now - twoMin.Peek() >= 120_000) twoMin.Dequeue();
                    if (sec.Count < PerSecond && twoMin.Count < PerTwoMin)
                    {
                        sec.Enqueue(now);
                        twoMin.Enqueue(now);
                        return;
                    }
                    long w1 = sec.Count >= PerSecond ? 1000 - (now - sec.Peek()) : 0;
                    long w2 = twoMin.Count >= PerTwoMin ? 120_000 - (now - twoMin.Peek()) : 0;
                    waitMs = Math.Max(50, Math.Max(w1, w2));
                }
                await Task.Delay(TimeSpan.FromMilliseconds(waitMs), ct);
            }
        }
    }
}
