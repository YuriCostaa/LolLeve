namespace LolLeve;

static class Program
{
    public static bool Demo;

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Contains("--selftest")) { SelfTest.Run().GetAwaiter().GetResult(); return; }
        if (args.Contains("--screenshot")) { ApplicationConfiguration.Initialize(); DarkMode(); 
            int i = Array.IndexOf(args, "--screenshot");
            int champ = args.Length > i + 1 && int.TryParse(args[i + 1], out var c) ? c : 0;
            SelfTest.Screenshot(champ, args.Length > i + 2 ? args[i + 2] : ""); return; }

        using var mutex = new Mutex(true, "LolLeve_instancia_unica", out bool primeira);
        if (!primeira) return;

        ApplicationConfiguration.Initialize();
        DarkMode();
        Application.Run(new MainForm(startHidden: args.Contains("--tray")));
    }

    /// <summary>Modo escuro nativo do WinForms (.NET 10): caixas de selecao e rolagem escuras.</summary>
    static void DarkMode()
    {
        try { Application.SetColorMode(SystemColorMode.Dark); } catch { }
    }
}
