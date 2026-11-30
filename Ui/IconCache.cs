using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace LolLeve.Ui;

/// <summary>Baixa os icones do Data Dragon uma vez e guarda em %APPDATA%\LolLeve\icons.</summary>
sealed class IconCache
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    readonly ConcurrentDictionary<string, Image?> mem = new();
    readonly ConcurrentDictionary<string, byte> loading = new();

    /// <summary>Disparado (em outra thread) quando um icone termina de carregar.</summary>
    public event Action? Loaded;

    public Image? Get(string? url)
    {
        if (string.IsNullOrEmpty(url)) return null;
        if (mem.TryGetValue(url, out var img)) return img;
        if (loading.TryAdd(url, 0)) _ = Load(url);
        return null;
    }

    async Task Load(string url)
    {
        try
        {
            var dir = Path.Combine(Config.Dir, "icons");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(url)))[..16] + ".png");
            byte[] bytes;
            if (File.Exists(file)) bytes = await File.ReadAllBytesAsync(file).ConfigureAwait(false);
            else
            {
                bytes = await Http.GetByteArrayAsync(url).ConfigureAwait(false);
                await File.WriteAllBytesAsync(file, bytes).ConfigureAwait(false);
            }
            mem[url] = Image.FromStream(new MemoryStream(bytes)); // stream precisa ficar aberto
        }
        catch (Exception ex)
        {
            mem[url] = null;
            Log.Write($"Ícone não carregou ({url[(url.LastIndexOf('/') + 1)..]}): {ex.Message}");
        }
        Loaded?.Invoke();
    }
}
