using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AmandaLauncher;

internal sealed class Menu : Form
{
    private readonly string[] versions = ["v1", "v1.1", "v1.2", "v1.3", "v1.4.2"];
    private readonly List<Rectangle> cards = [];
    private readonly Random random = new();
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 140 };
    private readonly string assetsDirectory = Path.Combine(AppContext.BaseDirectory, "Assets");
    private readonly string settingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AmandaPilotEpisodeCollections", "settings.json");
    private readonly string logPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AmandaPilotEpisodeCollections", "launcher.log");

    private Image? tv;
    private Image? amanda;
    private Bitmap? noiseTexture;
    private int selected;
    private bool musicEnabled = true;
    private Rectangle musicButton;
    private Point lastMousePosition = new(-1000, -1000);
    private bool mouseSelectionEnabled = true;
    private Process? gameProcess;
    private DateTime gameStartedAt;
    private readonly Panel gameHostPanel = new() { Dock = DockStyle.Fill, BackColor = Color.Black, Visible = false };
    private readonly System.Windows.Forms.Timer attachTimer = new() { Interval = 250 };
    private DateTime attachDeadlineUtc;
    private bool gameMode;
    private bool restoringMenu;
    private bool gameWindowAttached;
    private IntPtr gameWindowHandle;
    private const int ReturnHotkeyId = 0xA11A;
    private const int FallbackReturnHotkeyId = 0xA11B;
    private string? launchedVersion;
    private string? launchedExecutable;

    public Menu()
    {
        Text = "Amanda The Adventure: Pilot Episode Collections";
        FormBorderStyle = FormBorderStyle.None;
        WindowState = FormWindowState.Maximized;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(0, 8, 35);
        DoubleBuffered = true;
        KeyPreview = true;

        Controls.Add(gameHostPanel);
        gameHostPanel.Resize += (_, _) => ResizeEmbeddedGameWindow();
        attachTimer.Tick += (_, _) => TryAttachGameWindow();

        LoadSettings();
        LoadImages();

        RegenerateNoiseTexture();
        timer.Tick += (_, _) =>
        {
            RegenerateNoiseTexture();
            if (musicEnabled)
                MciAudio.EnsureLoop();
            Invalidate();
        };
        timer.Start();

        KeyDown += HandleKeys;
        MouseClick += HandleMouse;
        MouseMove += HandleMouseMove;
        FormClosed += (_, _) =>
        {
            timer.Stop();
            attachTimer.Stop();
            StopMusic();
            ReleaseImages();
            noiseTexture?.Dispose();
            noiseTexture = null;
            try
            {
                if (gameProcess != null && !gameProcess.HasExited)
                    gameProcess.Kill(entireProcessTree: true);
            }
            catch { }
            try { gameProcess?.Dispose(); } catch { }
        };

        if (musicEnabled)
            StartMusic();
    }


    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        bool registered = RegisterHotKey(Handle, ReturnHotkeyId, MOD_NOREPEAT, VK_F10);
        if (!registered)
        {
            bool fallback = RegisterHotKey(Handle, FallbackReturnHotkeyId,
                MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, VK_F10);
            WriteLog(fallback
                ? "F10 global hotkey was busy; fallback Ctrl+Shift+F10 registered."
                : "Could not register the global return hotkey.");
        }
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        try { UnregisterHotKey(Handle, ReturnHotkeyId); } catch { }
        try { UnregisterHotKey(Handle, FallbackReturnHotkeyId); } catch { }
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY &&
            (m.WParam.ToInt32() == ReturnHotkeyId || m.WParam.ToInt32() == FallbackReturnHotkeyId))
        {
            if (gameMode)
                _ = ReturnToVersionMenuAsync();
            return;
        }
        base.WndProc(ref m);
    }

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(settingsPath))
                return;

            var settings = JsonSerializer.Deserialize<MenuSettings>(File.ReadAllText(settingsPath));
            if (settings == null)
                return;

            int index = Array.IndexOf(versions, settings.SelectedVersion);
            if (index >= 0)
                selected = index;

            musicEnabled = settings.MusicEnabled;
        }
        catch (Exception ex)
        {
            WriteLog("Settings load failed: " + ex.Message);
        }
    }

    private void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);
            var settings = new MenuSettings
            {
                SelectedVersion = versions[selected],
                MusicEnabled = musicEnabled
            };
            string temp = settingsPath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, settingsPath, true);
        }
        catch (Exception ex)
        {
            WriteLog("Settings save failed: " + ex.Message);
        }
    }

    private void LoadImages()
    {
        try
        {
            tv?.Dispose();
            tv = Image.FromFile(Path.Combine(assetsDirectory, "TV-Static.png"));
        }
        catch (Exception ex)
        {
            tv = null;
            WriteLog("TV background load failed: " + ex.Message);
        }

        try
        {
            amanda?.Dispose();
            amanda = Image.FromFile(Path.Combine(assetsDirectory, "Amanda.png"));
        }
        catch (Exception ex)
        {
            amanda = null;
            WriteLog("Amanda icon load failed: " + ex.Message);
        }

        try { Icon = new Icon(Path.Combine(assetsDirectory, "Amanda.ico")); }
        catch (Exception ex) { WriteLog("Window icon load failed: " + ex.Message); }
    }

    private void ReleaseImages()
    {
        tv?.Dispose();
        tv = null;
        amanda?.Dispose();
        amanda = null;
    }

    private void RegenerateNoiseTexture()
    {
        const int width = 320;
        const int height = 180;
        var next = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        var bounds = new Rectangle(0, 0, width, height);
        BitmapData data = next.LockBits(bounds, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            byte[] pixels = new byte[data.Stride * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int offset = y * data.Stride + x * 4;
                    int level = random.Next(75, 256);
                    pixels[offset] = (byte)level;
                    pixels[offset + 1] = (byte)Math.Clamp(level * random.Next(55, 82) / 100, 0, 255);
                    pixels[offset + 2] = (byte)Math.Clamp(level * random.Next(28, 48) / 100, 0, 255);
                    pixels[offset + 3] = (byte)random.Next(8, 34);
                }
            }
            Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        }
        finally
        {
            next.UnlockBits(data);
        }

        Bitmap? previous = noiseTexture;
        noiseTexture = next;
        previous?.Dispose();
    }


    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;

        if (tv != null)
            g.DrawImage(tv, ClientRectangle);
        else
        {
            using var gradient = new LinearGradientBrush(
                ClientRectangle, Color.FromArgb(8, 28, 125), Color.FromArgb(0, 5, 35), 35);
            g.FillRectangle(gradient, ClientRectangle);
        }

        // A small animated blue-noise layer hides inpainted OSD zones and recreates CRT snow.
        if (noiseTexture != null)
        {
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(noiseTexture, ClientRectangle);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        }

        using (var shade = new SolidBrush(Color.FromArgb(24, 0, 0, 18)))
            g.FillRectangle(shade, ClientRectangle);

        using (var staticBrush = new SolidBrush(Color.FromArgb(20, 175, 220, 255)))
        {
            int particles = Math.Clamp(Width * Height / 3200, 240, 720);
            for (int i = 0; i < particles; i++)
            {
                int w = random.Next(1, 4);
                int h = random.Next(1, 3);
                g.FillRectangle(staticBrush, random.Next(Math.Max(1, Width - w)), random.Next(Math.Max(1, Height - h)), w, h);
            }
        }

        using (var scanline = new Pen(Color.FromArgb(15, 0, 8, 35), 1))
        {
            for (int y = 2; y < Height; y += 5)
                g.DrawLine(scanline, 0, y, Width, y);
        }

        using var title = new Font("Arial", Math.Clamp(Width / 35f, 27, 48), FontStyle.Bold);
        using var subtitle = new Font("Arial", 18, FontStyle.Bold);
        using var center = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        };

        g.DrawString("AMANDA THE ADVENTURE", title, Brushes.White,
            new Rectangle(20, Height / 12, Width - 40, 65), center);
        g.DrawString("PILOT EPISODE COLLECTIONS", subtitle, Brushes.LightSkyBlue,
            new Rectangle(20, Height / 7, Width - 40, 40), center);
        g.DrawString("ESCOLHA UMA VERSÃO", subtitle, Brushes.White,
            new Rectangle(20, Height / 4, Width - 40, 40), center);

        musicButton = new Rectangle(Math.Max(12, Width - 252), 26, 226, 44);
        using (var musicPath = Rounded(musicButton, 12))
        using (var musicFill = new SolidBrush(Color.FromArgb(205, 0, 20, 55)))
        using (var musicOutline = new Pen(musicEnabled ? Color.Cyan : Color.SlateGray, 2))
        using (var musicFont = new Font("Arial", 12, FontStyle.Bold))
        {
            g.FillPath(musicFill, musicPath);
            g.DrawPath(musicOutline, musicPath);
            g.DrawString(musicEnabled ? "♫ MÚSICA: LIGADA (M)" : "♫ MÚSICA: DESLIGADA (M)",
                musicFont, Brushes.White, musicButton, center);
        }

        cards.Clear();
        int gap = Math.Clamp(Width / 65, 12, 24);
        int cardW = Math.Min(210, (Width - 100 - gap * 4) / 5);
        int cardH = Math.Min(260, Height / 3);
        int left = (Width - (cardW * 5 + gap * 4)) / 2;
        int top = (Height - cardH) / 2;

        using var cardFont = new Font("Arial", 22, FontStyle.Bold);
        using var small = new Font("Arial", 12, FontStyle.Bold);

        for (int i = 0; i < versions.Length; i++)
        {
            Rectangle rect = new(left + i * (cardW + gap), top, cardW, cardH);
            cards.Add(rect);

            using var path = Rounded(rect, 16);
            using var fill = new SolidBrush(i == selected
                ? Color.FromArgb(225, 5, 50, 78)
                : Color.FromArgb(195, 0, 12, 25));
            using var outline = new Pen(i == selected ? Color.Cyan : Color.LightSlateGray,
                i == selected ? 4 : 2);

            g.FillPath(fill, path);
            g.DrawPath(outline, path);

            int iconSize = Math.Min(cardW - 35, cardH / 2);
            Rectangle iconRect = new(
                rect.X + (cardW - iconSize) / 2, rect.Y + 28, iconSize, iconSize);

            if (amanda != null)
                g.DrawImage(amanda, iconRect);
            else
            {
                using var fallbackFont = new Font("Arial", 64, FontStyle.Bold);
                g.DrawString("A", fallbackFont, Brushes.White, iconRect, center);
            }

            g.DrawString(versions[i], cardFont, Brushes.White,
                new Rectangle(rect.X, rect.Y + cardH - 80, cardW, 40), center);
            g.DrawString("PILOT EPISODE", small, Brushes.LightBlue,
                new Rectangle(rect.X, rect.Y + cardH - 42, cardW, 25), center);
        }

        using var footer = new Font("Arial", 13, FontStyle.Bold);
        g.DrawString("← → SELECIONAR     ENTER INICIAR     F10 VOLTAR AO SELETOR DURANTE O JOGO     M MÚSICA     F11 JANELA     ESC SAIR",
            footer, Brushes.White, new Rectangle(10, Height - 55, Width - 20, 30), center);
    }

    private static GraphicsPath Rounded(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private void HandleKeys(object? sender, KeyEventArgs e)
    {
        if (gameMode && e.KeyCode == Keys.F10)
        {
            _ = ReturnToVersionMenuAsync();
        }
        else if (e.KeyCode == Keys.F11 || (e.KeyCode == Keys.Enter && e.Alt))
        {
            bool full = FormBorderStyle == FormBorderStyle.None;
            FormBorderStyle = full ? FormBorderStyle.Sizable : FormBorderStyle.None;
            WindowState = full ? FormWindowState.Normal : FormWindowState.Maximized;
            TopMost = !full;
        }
        else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.A ||
                 e.KeyCode == Keys.Up)
        {
            mouseSelectionEnabled = false;
            selected = (selected + versions.Length - 1) % versions.Length;
            SaveSettings();
        }
        else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.D ||
                 e.KeyCode == Keys.Down)
        {
            mouseSelectionEnabled = false;
            selected = (selected + 1) % versions.Length;
            SaveSettings();
        }
        else if (e.KeyCode == Keys.M)
        {
            ToggleMusic();
        }
        else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
        {
            Launch();
        }
        else if ((int)e.KeyCode >= (int)Keys.D1 && (int)e.KeyCode <= (int)Keys.D5)
        {
            mouseSelectionEnabled = false;
            selected = (int)e.KeyCode - (int)Keys.D1;
            SaveSettings();
            Launch();
        }
        else if (e.KeyCode == Keys.Escape)
        {
            Close();
        }

        Invalidate();
        e.Handled = true;
    }

    // Real pointer movement may select a card. Keyboard selection temporarily
    // takes priority so a stale pointer over v1.2 cannot overwrite the chosen version.
    private void HandleMouseMove(object? sender, MouseEventArgs e)
    {
        bool moved = Math.Abs(e.X - lastMousePosition.X) > 2 ||
                     Math.Abs(e.Y - lastMousePosition.Y) > 2;
        lastMousePosition = e.Location;
        if (moved)
            mouseSelectionEnabled = true;

        bool clickable = musicButton.Contains(e.Location) || cards.Any(card => card.Contains(e.Location));
        Cursor = clickable ? Cursors.Hand : Cursors.Default;

        if (!mouseSelectionEnabled || musicButton.Contains(e.Location))
            return;

        for (int i = 0; i < cards.Count; i++)
        {
            if (cards[i].Contains(e.Location) && selected != i)
            {
                selected = i;
                SaveSettings();
                Invalidate();
                break;
            }
        }
    }

    private void HandleMouse(object? sender, MouseEventArgs e)
    {
        if (musicButton.Contains(e.Location))
        {
            ToggleMusic();
            return;
        }

        for (int i = 0; i < cards.Count; i++)
        {
            if (cards[i].Contains(e.Location))
            {
                selected = i;
                SaveSettings();
                Launch();
                return;
            }
        }
    }

    private void ToggleMusic()
    {
        musicEnabled = !musicEnabled;
        SaveSettings();

        if (musicEnabled)
            StartMusic();
        else
            StopMusic();

        Invalidate();
    }

    private void StartMusic()
    {
        string path = Path.Combine(assetsDirectory, "Menu-Music.wav");
        if (!musicEnabled || !File.Exists(path))
        {
            if (!File.Exists(path))
                WriteLog("Menu music file not found: " + path);
            return;
        }

        try
        {
            int error = MciAudio.OpenAndPlay(path);
            if (error != 0)
                WriteLog($"MCI could not start menu music. Error={error}, file={path}");
        }
        catch (Exception ex)
        {
            WriteLog("Menu music start failed: " + ex);
        }
    }

    private void StopMusic()
    {
        try { MciAudio.StopAndClose(); }
        catch (Exception ex) { WriteLog("Menu music stop failed: " + ex.Message); }
    }

    private void Launch()
    {
        string version = versions[selected];
        string root = Path.Combine(AppContext.BaseDirectory, "Games", version);
        string? exe = Directory.Exists(root)
            ? Directory.EnumerateFiles(root, "Amanda The Adventurer.exe", SearchOption.AllDirectories)
                .OrderByDescending(p => new FileInfo(p).Length).FirstOrDefault()
            : null;

        if (exe == null)
        {
            MessageBox.Show($"Não encontrei o executável original de Amanda {version}.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        string workingDirectory = Path.GetDirectoryName(exe)!;
        string dataDirectory = Path.Combine(workingDirectory, "Amanda The Adventurer_Data");
        if (!Directory.Exists(dataDirectory))
        {
            MessageBox.Show($"A pasta de dados da versão {version} não foi encontrada:\n{dataDirectory}",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            WriteLog($"Missing Unity data directory for {version}: {dataDirectory}");
            return;
        }

        try
        {
            StopMusic();
            timer.Stop();
            TopMost = false;
            launchedVersion = version;
            launchedExecutable = exe;
            gameStartedAt = DateTime.UtcNow;
            gameMode = true;
            restoringMenu = false;
            gameWindowAttached = false;
            gameWindowHandle = IntPtr.Zero;
            gameHostPanel.BackColor = Color.Black;
            gameHostPanel.Visible = true;
            gameHostPanel.BringToFront();
            WriteLog($"Starting {version} embedded in the launcher.\nEXE: {exe}\nWorking directory: {workingDirectory}");

            var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = exe,
                    WorkingDirectory = workingDirectory,
                    Arguments = $"-screen-fullscreen 0 -screen-width {Math.Max(800, gameHostPanel.ClientSize.Width)} -screen-height {Math.Max(600, gameHostPanel.ClientSize.Height)}",
                    UseShellExecute = false,
                    CreateNoWindow = false,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    ErrorDialog = false
                },
                EnableRaisingEvents = true
            };

            process.Exited += (_, _) => OnGameExited(process, version, exe, gameStartedAt);
            gameProcess = process;
            if (!process.Start())
                throw new InvalidOperationException("O Windows não iniciou o processo do jogo.");

            attachDeadlineUtc = DateTime.UtcNow.AddSeconds(30);
            attachTimer.Start();
        }
        catch (Exception ex)
        {
            WriteLog($"Could not start {version}: {ex}");
            attachTimer.Stop();
            try
            {
                if (gameProcess != null && !gameProcess.HasExited)
                    gameProcess.Kill(entireProcessTree: true);
            }
            catch { }
            try { gameProcess?.Dispose(); } catch { }
            gameProcess = null;
            gameMode = false;
            gameHostPanel.Visible = false;
            LoadImages();
            RegenerateNoiseTexture();
            timer.Start();
            if (musicEnabled) StartMusic();
            Show();
            Activate();
            MessageBox.Show($"Não consegui iniciar Amanda {version}.\n\n{ex.Message}\n\nRegistro:\n{logPath}",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void TryAttachGameWindow()
    {
        if (!gameMode || restoringMenu || gameWindowAttached || gameProcess == null)
            return;

        try
        {
            if (gameProcess.HasExited)
                return;

            IntPtr window = FindGameWindow(gameProcess);
            if (window != IntPtr.Zero)
            {
                AttachGameWindow(window);
                gameWindowHandle = window;
                gameWindowAttached = true;
                attachTimer.Stop();
                WriteLog($"Embedded Unity window successfully. HWND=0x{window.ToInt64():X}; version={launchedVersion}");
                uint gameThreadId = GetWindowThreadProcessId(window, out _);
                uint launcherThreadId = GetCurrentThreadId();
                bool inputAttached = AttachThreadInput(launcherThreadId, gameThreadId, true);
                try
                {
                    SetForegroundWindow(Handle);
                    SetFocus(window);
                }
                finally
                {
                    if (inputAttached)
                        AttachThreadInput(launcherThreadId, gameThreadId, false);
                }
                return;
            }
        }
        catch (Exception ex)
        {
            WriteLog("Unity window embedding failed: " + ex);
            _ = StopGameAndRestoreMenuAsync("Não consegui integrar a janela do jogo ao aplicativo.\n\n" + ex.Message);
            return;
        }

        if (DateTime.UtcNow >= attachDeadlineUtc)
        {
            attachTimer.Stop();
            _ = StopGameAndRestoreMenuAsync(
                "O jogo iniciou, mas a janela dele não apareceu para o launcher dentro de 30 segundos.");
        }
    }

    private void AttachGameWindow(IntPtr window)
    {
        if (!IsWindow(window))
            throw new InvalidOperationException("A janela principal do jogo não está mais disponível.");

        long style = GetWindowLongPtr(window, GWL_STYLE).ToInt64();
        long exStyle = GetWindowLongPtr(window, GWL_EXSTYLE).ToInt64();
        long childStyle = (style & ~(WS_POPUP | WS_CAPTION | WS_THICKFRAME | WS_SYSMENU |
                                     WS_MINIMIZEBOX | WS_MAXIMIZEBOX)) | WS_CHILD | WS_VISIBLE;
        long childExStyle = (exStyle & ~WS_EX_APPWINDOW) | WS_EX_TOOLWINDOW;

        SetWindowLongPtr(window, GWL_STYLE, new IntPtr(childStyle));
        SetWindowLongPtr(window, GWL_EXSTYLE, new IntPtr(childExStyle));

        Marshal.SetLastPInvokeError(0);
        IntPtr previousParent = SetParent(window, gameHostPanel.Handle);
        int parentError = Marshal.GetLastWin32Error();
        if (previousParent == IntPtr.Zero && parentError != 0)
            throw new InvalidOperationException($"SetParent falhou com erro Win32 {parentError}.");

        if (!SetWindowPos(window, IntPtr.Zero, 0, 0,
            Math.Max(1, gameHostPanel.ClientSize.Width),
            Math.Max(1, gameHostPanel.ClientSize.Height),
            SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED | SWP_SHOWWINDOW))
            throw new InvalidOperationException("O Windows não conseguiu redimensionar a janela integrada.");

        ShowWindow(window, SW_SHOW);
    }

    private void ResizeEmbeddedGameWindow()
    {
        if (!gameWindowAttached || gameWindowHandle == IntPtr.Zero || !IsWindow(gameWindowHandle))
            return;

        _ = SetWindowPos(gameWindowHandle, IntPtr.Zero, 0, 0,
            Math.Max(1, gameHostPanel.ClientSize.Width),
            Math.Max(1, gameHostPanel.ClientSize.Height),
            SWP_NOZORDER | SWP_NOACTIVATE);
    }

    private static IntPtr FindGameWindow(Process process)
    {
        try
        {
            process.Refresh();
            if (process.MainWindowHandle != IntPtr.Zero && IsWindow(process.MainWindowHandle))
                return process.MainWindowHandle;

            int targetPid = process.Id;
            IntPtr fallback = IntPtr.Zero;
            IntPtr unityWindow = IntPtr.Zero;
            EnumWindows((hwnd, _) =>
            {
                GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid != (uint)targetPid || GetWindow(hwnd, GW_OWNER) != IntPtr.Zero)
                    return true;

                var className = new StringBuilder(128);
                _ = GetClassName(hwnd, className, className.Capacity);
                if (className.ToString().Contains("Unity", StringComparison.OrdinalIgnoreCase))
                {
                    unityWindow = hwnd;
                    return false;
                }
                if (fallback == IntPtr.Zero)
                    fallback = hwnd;
                return true;
            }, IntPtr.Zero);

            return unityWindow != IntPtr.Zero ? unityWindow : fallback;
        }
        catch { return IntPtr.Zero; }
    }

    private async Task ReturnToVersionMenuAsync()
    {
        if (!gameMode || restoringMenu)
            return;
        await StopGameAndRestoreMenuAsync(null);
    }

    private async Task StopGameAndRestoreMenuAsync(string? errorMessage)
    {
        if (restoringMenu)
            return;

        restoringMenu = true;
        attachTimer.Stop();
        Process? process = gameProcess;
        IntPtr window = gameWindowHandle;

        if (process != null)
        {
            try
            {
                if (!process.HasExited)
                {
                    if (window != IntPtr.Zero && IsWindow(window))
                        _ = PostMessage(window, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    else
                        _ = process.CloseMainWindow();
                }
            }
            catch (Exception ex) { WriteLog("Graceful game close failed: " + ex.Message); }

            await Task.Run(() =>
            {
                try
                {
                    if (!process.HasExited && !process.WaitForExit(4000))
                        process.Kill(entireProcessTree: true);
                    if (!process.HasExited)
                        process.WaitForExit(5000);
                }
                catch (Exception ex) { WriteLog("Stopping the game process failed: " + ex.Message); }
            });
        }

        RestoreVersionMenu();
        if (!string.IsNullOrWhiteSpace(errorMessage))
            MessageBox.Show(errorMessage + "\n\nO seletor de versões foi reaberto.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void RestoreVersionMenu()
    {
        attachTimer.Stop();
        try
        {
            if (gameWindowHandle != IntPtr.Zero && IsWindow(gameWindowHandle))
            {
                ShowWindow(gameWindowHandle, SW_HIDE);
                _ = SetParent(gameWindowHandle, IntPtr.Zero);
            }
        }
        catch { }

        try { gameProcess?.Dispose(); } catch { }
        gameProcess = null;
        gameWindowHandle = IntPtr.Zero;
        gameWindowAttached = false;
        gameMode = false;
        restoringMenu = false;
        gameHostPanel.Visible = false;
        TopMost = false;
        WindowState = FormWindowState.Maximized;
        LoadImages();
        RegenerateNoiseTexture();
        timer.Start();
        if (musicEnabled) StartMusic();
        Show();
        Activate();
        Invalidate();
    }

    private void OnGameExited(Process process, string version, string exe, DateTime started)
    {
        int exitCode = -1;
        try { exitCode = process.ExitCode; } catch { }
        TimeSpan runtime = DateTime.UtcNow - started;
        string? playerLog = FindRecentUnityPlayerLog(started);
        WriteLog($"Game process ended: {version}; ExitCode={exitCode}; Runtime={runtime.TotalSeconds:0.0}s; EXE={exe}");
        if (playerLog != null)
            WriteLog("Unity Player.log: " + playerLog + Environment.NewLine + ReadLastLines(playerLog, 45));

        try
        {
            if (IsDisposed || !IsHandleCreated)
                return;
            BeginInvoke(new Action(() =>
            {
                if (IsDisposed || restoringMenu || !gameMode)
                    return;

                RestoreVersionMenu();
                if (exitCode != 0 || runtime < TimeSpan.FromSeconds(20))
                {
                    string detail = exitCode != 0
                        ? $"O Windows encerrou o processo com código {exitCode}."
                        : "O processo fechou poucos segundos depois de iniciar.";
                    MessageBox.Show(
                        $"Amanda {version} foi encerrado.\n\n{detail}\n\n" +
                        $"O menu registrou o problema em:\n{logPath}\n" +
                        (playerLog != null ? $"Player.log do Unity: {playerLog}\n\n" : "\n") +
                        "O launcher não altera os arquivos originais do jogo.",
                        Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }));
        }
        catch (Exception ex) { WriteLog("Could not restore menu after game exit: " + ex); }
    }

    private static string? FindRecentUnityPlayerLog(DateTime started)
    {
        try
        {
            string localLow = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "AppData", "LocalLow");
            if (!Directory.Exists(localLow))
                return null;

            return Directory.EnumerateFiles(localLow, "Player.log", SearchOption.AllDirectories)
                .Select(path => new FileInfo(path))
                .Where(info => info.Exists && info.LastWriteTimeUtc >= started.AddSeconds(-2))
                .OrderByDescending(info => info.LastWriteTimeUtc)
                .Select(info => info.FullName)
                .FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    private static string ReadLastLines(string path, int count)
    {
        try
        {
            return string.Join(Environment.NewLine, File.ReadLines(path).TakeLast(count));
        }
        catch (Exception ex)
        {
            return "Could not read Player.log: " + ex.Message;
        }
    }

    private void WriteLog(string message)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
            File.AppendAllText(logPath,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}{Environment.NewLine}");
        }
        catch { }
    }

    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint VK_F10 = 0x79;
    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const long WS_CHILD = 0x40000000L;
    private const long WS_POPUP = unchecked((int)0x80000000);
    private const long WS_CAPTION = 0x00C00000L;
    private const long WS_THICKFRAME = 0x00040000L;
    private const long WS_SYSMENU = 0x00080000L;
    private const long WS_MINIMIZEBOX = 0x00020000L;
    private const long WS_MAXIMIZEBOX = 0x00010000L;
    private const long WS_VISIBLE = 0x10000000L;
    private const long WS_EX_TOOLWINDOW = 0x00000080L;
    private const long WS_EX_APPWINDOW = 0x00040000L;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const int SW_SHOW = 5;
    private const int SW_HIDE = 0;
    private const uint GW_OWNER = 4;
    private const uint WM_CLOSE = 0x0010;

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint virtualKey);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder className, int maxCount);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetParent(IntPtr child, IntPtr newParent);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern int GetWindowLong32(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong32(IntPtr hwnd, int index, int value);

    private static IntPtr GetWindowLongPtr(IntPtr hwnd, int index) =>
        IntPtr.Size == 8 ? GetWindowLongPtr64(hwnd, index) : new IntPtr(GetWindowLong32(hwnd, index));

    private static IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value) =>
        IntPtr.Size == 8 ? SetWindowLongPtr64(hwnd, index, value) :
            new IntPtr(SetWindowLong32(hwnd, index, value.ToInt32()));

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter,
        int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetFocus(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool AttachThreadInput(uint attach, uint attachTo, bool attachState);
    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    private sealed class MenuSettings
    {
        public string? SelectedVersion { get; set; }
        public bool MusicEnabled { get; set; } = true;
    }

    private static class MciAudio
    {
        private const string Alias = "AmandaMenuMusic";
        private static bool opened;

        [DllImport("winmm.dll", EntryPoint = "mciSendStringW", CharSet = CharSet.Unicode)]
        private static extern int MciSendString(string command, StringBuilder? returnValue,
            int returnLength, IntPtr callback);

        public static int OpenAndPlay(string path)
        {
            StopAndClose();

            int open = MciSendString(
                $"open \"{path}\" type waveaudio alias {Alias}", null, 0, IntPtr.Zero);
            if (open != 0)
                return open;

            opened = true;
            int play = MciSendString($"play {Alias}", null, 0, IntPtr.Zero);
            if (play != 0)
                StopAndClose();

            return play;
        }

        // Waveform-audio MCI does not support the digital-video repeat flag.
        // Poll the playback mode and rewind/restart as soon as the WAV ends.
        public static void EnsureLoop()
        {
            if (!opened)
                return;

            var mode = new StringBuilder(64);
            int status = MciSendString($"status {Alias} mode", mode, mode.Capacity, IntPtr.Zero);
            if (status != 0)
                return;

            if (!string.Equals(mode.ToString().Trim(), "playing", StringComparison.OrdinalIgnoreCase))
            {
                int seek = MciSendString($"seek {Alias} to start", null, 0, IntPtr.Zero);
                if (seek == 0)
                    _ = MciSendString($"play {Alias}", null, 0, IntPtr.Zero);
            }
        }

        public static void StopAndClose()
        {
            if (!opened)
                return;

            opened = false;
            _ = MciSendString($"stop {Alias}", null, 0, IntPtr.Zero);
            _ = MciSendString($"close {Alias}", null, 0, IntPtr.Zero);
        }
    }
}

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new Menu());
    }
}
