using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace AmandaLauncher;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new LauncherForm());
    }
}

internal sealed class LauncherForm : Form
{
    private readonly string _gameRoot;
    private readonly FlowLayoutPanel _gamesPanel;
    private readonly Label _countLabel;

    private static readonly string[] ExcludedExecutableNames =
    {
        "unitycrashhandler", "crashreportclient", "crashpad_handler",
        "ue4prereqsetup", "eaclauncher", "easyanticheat",
        "unins", "uninstall", "vcredist", "dxsetup", "dotnet",
        "vc_redist", "redist", "setup"
    };

    public LauncherForm()
    {
        _gameRoot = AppContext.BaseDirectory;

        Text = "Amanda - Pilot Episodes";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(520, 430);
        Size = new Size(680, 620);
        BackColor = Color.FromArgb(22, 25, 31);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10F);
        AutoScaleMode = AutoScaleMode.Dpi;

        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 112,
            Padding = new Padding(26, 20, 26, 10),
            BackColor = Color.FromArgb(30, 34, 42)
        };

        var title = new Label
        {
            Text = "AMANDA",
            Dock = DockStyle.Top,
            Height = 42,
            Font = new Font("Segoe UI Semibold", 22F, FontStyle.Bold),
            ForeColor = Color.White,
            TextAlign = ContentAlignment.MiddleLeft
        };

        _countLabel = new Label
        {
            Text = "Procurando jogos...",
            Dock = DockStyle.Top,
            Height = 28,
            Font = new Font("Segoe UI", 10F),
            ForeColor = Color.Gainsboro,
            TextAlign = ContentAlignment.MiddleLeft
        };

        header.Controls.Add(_countLabel);
        header.Controls.Add(title);

        _gamesPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(22, 20, 22, 20),
            BackColor = BackColor
        };
        _gamesPanel.Resize += (_, _) => ResizeGameButtons();

        Controls.Add(_gamesPanel);
        Controls.Add(header);

        LoadGames();
    }

    private void LoadGames()
    {
        string[] executables;
        try
        {
            executables = Directory.EnumerateFiles(
                    _gameRoot, "*.exe", SearchOption.AllDirectories)
                .Where(IsGameExecutable)
                .OrderBy(path => Path.GetRelativePath(_gameRoot, path),
                    StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
        }
        catch (Exception ex)
        {
            _countLabel.Text = "Não foi possível ler a pasta dos jogos.";
            MessageBox.Show(
                $"Erro ao procurar os jogos:\n{ex.Message}",
                "Amanda - Pilot Episodes",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        _countLabel.Text = executables.Length == 1
            ? "1 jogo encontrado"
            : $"{executables.Length} jogos encontrados";

        if (executables.Length == 0)
        {
            var empty = new Label
            {
                Text = "Nenhum executável de jogo foi encontrado nesta instalação.",
                AutoSize = true,
                MaximumSize = new Size(560, 0),
                ForeColor = Color.WhiteSmoke,
                Padding = new Padding(4, 8, 4, 8)
            };
            _gamesPanel.Controls.Add(empty);
            return;
        }

        foreach (var executable in executables)
        {
            var relativePath = Path.GetRelativePath(_gameRoot, executable);
            var gameName = Path.GetFileNameWithoutExtension(executable);

            var button = new Button
            {
                Height = 76,
                Width = Math.Max(360, _gamesPanel.ClientSize.Width - 58),
                Text = $"{gameName}\r\n{relativePath}",
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(16, 8, 8, 8),
                BackColor = Color.FromArgb(43, 49, 60),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 10F),
                UseVisualStyleBackColor = false,
                Margin = new Padding(0, 0, 0, 12),
                Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderColor = Color.FromArgb(70, 80, 96);
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(57, 67, 83);
            button.Click += (_, _) => LaunchGame(executable);
            _gamesPanel.Controls.Add(button);
        }

        ResizeGameButtons();
    }

    private bool IsGameExecutable(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        if (string.Equals(name, "amandalauncher", StringComparison.OrdinalIgnoreCase))
            return false;

        if (ExcludedExecutableNames.Any(fragment => name.Contains(fragment)))
            return false;

        var relative = Path.GetRelativePath(_gameRoot, path).ToLowerInvariant();
        string[] excludedFolders = { "redist", "redistributable", "prerequisites", "directx", "__installer" };
        if (relative.Split(Path.DirectorySeparatorChar)
            .Any(part => excludedFolders.Contains(part)))
            return false;

        return true;
    }

    private void ResizeGameButtons()
    {
        int width = Math.Max(320, _gamesPanel.ClientSize.Width - 58);
        foreach (Control control in _gamesPanel.Controls)
        {
            if (control is Button button)
                button.Width = width;
        }
    }

    private static void LaunchGame(string executable)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                WorkingDirectory = Path.GetDirectoryName(executable)!,
                UseShellExecute = true
            };
            Process.Start(startInfo);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Não foi possível abrir este jogo:\n{ex.Message}",
                "Amanda - Pilot Episodes",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }
}
