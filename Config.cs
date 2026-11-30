using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LolLeve;

public sealed class Config
{
    public bool AutoAccept { get; set; } = true;
    public int AcceptDelaySeconds { get; set; } = 1;
    public bool ImportRunes { get; set; } = true;
    public bool ImportSpells { get; set; } = true;
    public bool ImportItems { get; set; } = true;
    public bool Collect { get; set; } = true;
    public bool StartWithWindows { get; set; } = true;
    public List<string> Regions { get; set; } = new() { "br1", "kr", "euw1" };

    /// <summary>Chave da API da Riot criptografada com DPAPI (so abre neste usuario do Windows).</summary>
    public string? ApiKeyProtected { get; set; }

    public static string Dir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LolLeve");

    static string FilePath => Path.Combine(Dir, "config.json");
    static readonly JsonSerializerOptions Opts = new() { WriteIndented = true };
    static readonly object Gate = new();

    [JsonIgnore]
    public string ApiKey
    {
        get
        {
            if (string.IsNullOrEmpty(ApiKeyProtected)) return "";
            try
            {
                var raw = ProtectedData.Unprotect(Convert.FromBase64String(ApiKeyProtected), null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(raw);
            }
            catch { return ""; }
        }
        set
        {
            ApiKeyProtected = string.IsNullOrWhiteSpace(value)
                ? null
                : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value.Trim()), null, DataProtectionScope.CurrentUser));
        }
    }

    public static Config Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath)) ?? new Config();
        }
        catch { }
        return new Config();
    }

    public void Save()
    {
        lock (Gate)
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Opts));
        }
    }
}
