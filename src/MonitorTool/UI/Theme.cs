using System.Drawing.Drawing2D;
using MonitorTool.Core.Models;

namespace MonitorTool.UI;

/// <summary>The colours and helpers that give the window its dark look.</summary>
public static class Theme
{
    public static readonly Color Background = Color.FromArgb(0x12, 0x15, 0x1A);
    public static readonly Color Surface = Color.FromArgb(0x1A, 0x1F, 0x27);
    public static readonly Color SurfaceAlt = Color.FromArgb(0x21, 0x27, 0x31);
    public static readonly Color Border = Color.FromArgb(0x2C, 0x34, 0x40);
    public static readonly Color Text = Color.FromArgb(0xE7, 0xEA, 0xF0);
    public static readonly Color TextDim = Color.FromArgb(0x93, 0x9E, 0xAE);
    public static readonly Color TextFaint = Color.FromArgb(0x63, 0x6D, 0x7C);
    public static readonly Color Accent = Color.FromArgb(0x4C, 0x8D, 0xFF);
    public static readonly Color AccentDark = Color.FromArgb(0x2B, 0x56, 0xA8);
    public static readonly Color Success = Color.FromArgb(0x3D, 0xD6, 0x8C);
    public static readonly Color Warning = Color.FromArgb(0xF5, 0xA5, 0x24);
    public static readonly Color Danger = Color.FromArgb(0xF0, 0x44, 0x38);
    public static readonly Color Idle = Color.FromArgb(0x64, 0x74, 0x8B);

    /// <summary>The colour that describes what a monitor is doing.</summary>
    public static Color ForState(MonitorState state) => state switch
    {
        MonitorState.Active => Success,
        MonitorState.Idle => Accent,
        _ => Idle,
    };

    /// <summary>Draws a filled circle, used as the status marker of a monitor.</summary>
    public static void DrawDot(Graphics graphics, Color color, Rectangle bounds, bool filled)
    {
        int size = 9;
        int x = bounds.Left + (bounds.Width - size) / 2;
        int y = bounds.Top + (bounds.Height - size) / 2;

        using var brush = new SolidBrush(color);
        using var pen = new Pen(color);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;

        if (filled)
        {
            graphics.FillEllipse(brush, x, y, size, size);
        }
        else
        {
            graphics.DrawEllipse(pen, x, y, size, size);
        }
    }

    /// <summary>Rounds the corners of a button.</summary>
    public static void PaintRounded(Graphics graphics, Rectangle bounds, Color fill, Color border, int radius = 6)
    {
        using GraphicsPath path = RoundedPath(bounds, radius);
        using var brush = new SolidBrush(fill);
        using var pen = new Pen(border);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.FillPath(brush, path);
        graphics.DrawPath(pen, path);
    }

    /// <summary>Builds a rounded rectangle path.</summary>
    public static GraphicsPath RoundedPath(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();

        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return path;
        }

        int diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();

        return path;
    }
}
