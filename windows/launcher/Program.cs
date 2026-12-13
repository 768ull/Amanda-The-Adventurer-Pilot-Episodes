using System.Diagnostics;
using System.Windows.Forms;

namespace AmandaLauncher;

internal static class Program
{
    private static readonly string[] IgnoredNameParts =
    {
        "unitycrashhandler", "crashreportclient", "crashpad_handler",
        "ue4prereqsetup", "easyanticheat", "eaclauncher",
        "unins", "uninstall", "vcredist", "vc_redist",
        "dxsetup", "dotnet", "setup", "redist"
    };

    [STAThread]
    private static void Main()
    {
        // This launcher intentionally has no window. The installed shortcut
        // starts the original game executable directly.
        string root = AppContext.BaseDirectory;

        try
        {
            string? gameExe = FindMainGameExecutable(root);

            if (gameExe is null)
            {
                MessageBox.Show(
                    "Não foi possível localizar o executável principal de Amanda nesta instalação.",
                    "Amanda - Pilot Episodes",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = gameExe,
                WorkingDirectory = Path.GetDirectoryName(gameExe)!,
                UseShellExecute = true
            };

            Process.Start(startInfo);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Não foi possível iniciar o jogo.\n\n{ex.Message}",
                "Amanda - Pilot Episodes",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private static string? FindMainGameExecutable(string root)
    {
        var candidates = new List<string>();

        foreach (string path in Directory.EnumerateFiles(
                     root, "*.exe", SearchOption.AllDirectories))
        {
            string name = Path.GetFileNameWithoutExtension(path);
            string lowerName = name.ToLowerInvariant();
            string relative = Path.GetRelativePath(root, path).ToLowerInvariant();

            if (string.Equals(name, "AmandaLauncher", StringComparison.OrdinalIgnoreCase))
                continue;

            if (IgnoredNameParts.Any(part => lowerName.Contains(part)))
                continue;

            string[] excludedFolders =
            {
                "redist", "redistributable", "prerequisites",
                "directx", "__installer", "support"
            };

            if (relative.Split(Path.DirectorySeparatorChar)
                .Any(part => excludedFolders.Contains(part)))
                continue;

            candidates.Add(path);
        }

        if (candidates.Count == 0)
            return null;

        // Prefer the actual game executable by its known title. The ZIP
        // packages use "Amanda The Adventurer.exe"; the fallbacks cover
        // a changed executable name in one of the other supplied versions.
        return candidates
            .OrderByDescending(GetGameNameScore)
            .ThenByDescending(GetFileSizeSafe)
            .First();
    }

    private static int GetGameNameScore(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);

        if (string.Equals(
                name, "Amanda The Adventurer",
                StringComparison.OrdinalIgnoreCase))
            return 1000;

        if (name.Contains("Amanda", StringComparison.OrdinalIgnoreCase))
            return 500;

        return 0;
    }

    private static long GetFileSizeSafe(string path)
    {
        try
        {
            return new FileInfo(path).Length;
        }
        catch
        {
            return 0;
        }
    }
}
