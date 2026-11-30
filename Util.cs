using System.Collections.Concurrent;
using System.Text.Json.Nodes;

namespace LolLeve;

/// <summary>Atalhos pra ler JsonNode sem estourar exceção.</summary>
static class J
{
    public static long L(this JsonNode? n)
    {
        if (n is JsonValue v)
        {
            if (v.TryGetValue<long>(out var l)) return l;
            if (v.TryGetValue<double>(out var d)) return (long)d;
        }
        return 0;
    }

    public static int I(this JsonNode? n) => (int)n.L();
    public static string S(this JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";
    public static bool B(this JsonNode? n) => n is JsonValue v && v.TryGetValue<bool>(out var b) && b;
    public static JsonArray A(this JsonNode? n) => n as JsonArray ?? new JsonArray();
}

static class Log
{
    public static readonly ConcurrentQueue<string> Pending = new();
    static readonly object FileGate = new();

    public static void Write(string msg)
    {
        var line = $"{DateTime.Now:HH:mm:ss}  {msg}";
        Pending.Enqueue(line);
        while (Pending.Count > 300) Pending.TryDequeue(out _);
        try
        {
            lock (FileGate)
            {
                Directory.CreateDirectory(Config.Dir);
                var path = Path.Combine(Config.Dir, "log.txt");
                if (File.Exists(path) && new FileInfo(path).Length > 1_000_000) File.Delete(path);
                File.AppendAllText(path, line + Environment.NewLine);
            }
        }
        catch { /* log nunca derruba o app */ }
    }
}
