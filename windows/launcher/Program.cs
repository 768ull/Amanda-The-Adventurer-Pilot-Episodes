using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AmandaLauncher;

internal sealed class Menu : Form
{
    private readonly string[] versions = ["v1", "v1.1", "v1.2", "v1.3", "v1.4.2"];
    private readonly List<Rectangle> cards = [];
    private readonly Random random = new();
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 100 };
    private Image? tv, amanda;
    private int selected;

    public Menu()
    {
        Text = "Amanda The Adventure: Pilot Episode Collections";
        FormBorderStyle = FormBorderStyle.None;
        WindowState = FormWindowState.Maximized;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(0, 8, 20);
        DoubleBuffered = true;
        KeyPreview = true;
        string assets = Path.Combine(AppContext.BaseDirectory, "Assets");
        try { tv = Image.FromFile(Path.Combine(assets, "TV-Static.png")); } catch { }
        try { amanda = Image.FromFile(Path.Combine(assets, "Amanda.png")); } catch { }
        try { Icon = new Icon(Path.Combine(assets, "Amanda.ico")); } catch { }
        timer.Tick += (_, _) => Invalidate();
        timer.Start();
        KeyDown += HandleKeys;
        MouseClick += HandleMouse;
        MouseMove += HandleMouseMove;
        FormClosed += (_, _) => { timer.Stop(); tv?.Dispose(); amanda?.Dispose(); };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        if (tv != null) g.DrawImage(tv, ClientRectangle);
        else
        {
            using var gradient = new LinearGradientBrush(ClientRectangle, Color.Navy, Color.Black, 35);
            g.FillRectangle(gradient, ClientRectangle);
        }
        using (var shade = new SolidBrush(Color.FromArgb(150, 0, 0, 12))) g.FillRectangle(shade, ClientRectangle);
        for (int i = 0; i < Math.Max(150, Width * Height / 14000); i++)
        {
            using var pixel = new SolidBrush(Color.FromArgb(random.Next(15, 65), 175, 220, 255));
            g.FillRectangle(pixel, random.Next(Width), random.Next(Height), random.Next(1, 4), 1);
        }
        using var title = new Font("Arial", Math.Clamp(Width / 35f, 27, 48), FontStyle.Bold);
        using var subtitle = new Font("Arial", 18, FontStyle.Bold);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString("AMANDA THE ADVENTURE", title, Brushes.White, new Rectangle(20, Height / 12, Width - 40, 65), center);
        g.DrawString("PILOT EPISODE COLLECTIONS", subtitle, Brushes.LightSkyBlue, new Rectangle(20, Height / 7, Width - 40, 40), center);
        g.DrawString("ESCOLHA UMA VERSÃO", subtitle, Brushes.White, new Rectangle(20, Height / 4, Width - 40, 40), center);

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
            using var fill = new SolidBrush(i == selected ? Color.FromArgb(225, 5, 50, 78) : Color.FromArgb(195, 0, 12, 25));
            using var outline = new Pen(i == selected ? Color.Cyan : Color.LightSlateGray, i == selected ? 4 : 2);
            g.FillPath(fill, path);
            g.DrawPath(outline, path);
            int iconSize = Math.Min(cardW - 35, cardH / 2);
            Rectangle iconRect = new(rect.X + (cardW - iconSize) / 2, rect.Y + 28, iconSize, iconSize);
            if (amanda != null) g.DrawImage(amanda, iconRect);
            else
            {
                using var fallbackFont = new Font("Arial", 64, FontStyle.Bold);
                g.DrawString("A", fallbackFont, Brushes.White, iconRect, center);
            }
            g.DrawString(versions[i], cardFont, Brushes.White, new Rectangle(rect.X, rect.Y + cardH - 80, cardW, 40), center);
            g.DrawString("PILOT EPISODE", small, Brushes.LightBlue, new Rectangle(rect.X, rect.Y + cardH - 42, cardW, 25), center);
        }
        using var footer = new Font("Arial", 13, FontStyle.Bold);
        g.DrawString("← → SELECIONAR     ENTER INICIAR     F11 / ALT+ENTER MODO JANELA     ESC SAIR",
            footer, Brushes.White, new Rectangle(10, Height - 55, Width - 20, 30), center);
    }

    private static GraphicsPath Rounded(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        int d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private void HandleKeys(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.F11 || (e.KeyCode == Keys.Enter && e.Alt))
        {
            bool full = FormBorderStyle == FormBorderStyle.None;
            FormBorderStyle = full ? FormBorderStyle.Sizable : FormBorderStyle.None;
            WindowState = full ? FormWindowState.Normal : FormWindowState.Maximized;
            TopMost = !full;
        }
        else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.A) selected = (selected + 4) % 5;
        else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.D) selected = (selected + 1) % 5;
        else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) Launch();
        else if ((int)e.KeyCode >= (int)Keys.D1 && (int)e.KeyCode <= (int)Keys.D5)
        {
            selected = (int)e.KeyCode - (int)Keys.D1;
            Launch();
        }
        else if (e.KeyCode == Keys.Escape) Close();
        Invalidate();
    }

    private void HandleMouseMove(object? sender, MouseEventArgs e)
    {
        for (int i = 0; i < cards.Count; i++)
        {
            if (cards[i].Contains(e.Location) && selected != i)
            {
                selected = i;
                Invalidate();
                break;
            }
        }
    }

    private void HandleMouse(object? sender, MouseEventArgs e)
    {
        for (int i = 0; i < cards.Count; i++)
            if (cards[i].Contains(e.Location)) { selected = i; Launch(); return; }
    }

    private void Launch()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "Games", versions[selected]);
        string? exe = Directory.Exists(root)
            ? Directory.EnumerateFiles(root, "*.exe", SearchOption.AllDirectories)
                .Where(p => !Path.GetFileName(p).Contains("UnityCrashHandler", StringComparison.OrdinalIgnoreCase)
                    && !Path.GetFileName(p).Contains("unins", StringComparison.OrdinalIgnoreCase)
                    && !Path.GetFileName(p).Contains("setup", StringComparison.OrdinalIgnoreCase)
                    && !Path.GetFileName(p).Contains("redist", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(p => Path.GetFileNameWithoutExtension(p).Equals("Amanda The Adventurer", StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(p => new FileInfo(p).Length).FirstOrDefault()
            : null;
        if (exe == null)
        {
            MessageBox.Show($"Não encontrei o executável de Amanda {versions[selected]}.", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = true });
            Close();
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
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