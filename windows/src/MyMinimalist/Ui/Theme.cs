using System;
using System.Drawing;
using System.Windows.Forms;

namespace MyMinimalist.Ui;

/// <summary>The look: black on white, text first, one accent (black). Mirrors the Android app.</summary>
internal static class Theme
{
    public static readonly Font Body = new("Segoe UI", 10f);
    public static readonly Font Small = new("Segoe UI", 9f);
    public static readonly Font Bold = new("Segoe UI Semibold", 10.5f);
    public static readonly Font Heading = new("Segoe UI Light", 26f);
    public static readonly Font Title = new("Segoe UI Light", 20f);
    public static readonly Font SectionFont = new("Segoe UI Semibold", 8.25f);

    public static readonly Color Ink = Color.Black;
    public static readonly Color Paper = Color.White;
    public static readonly Color Dim = Color.FromArgb(105, 105, 105);
    public static readonly Color Line = Color.FromArgb(228, 228, 228);
    public static readonly Color Hover = Color.FromArgb(244, 244, 244);
    public static readonly Color Danger = Color.FromArgb(176, 0, 32);

    /// <summary>A wrapping label <paramref name="width"/> pixels wide at most.</summary>
    public static Label Text(string text, int width, Font? font = null, Color? color = null, Padding? margin = null) => new()
    {
        Text = text,
        AutoSize = true,
        MaximumSize = new Size(width, 0),
        Font = font ?? Body,
        ForeColor = color ?? Ink,
        Margin = margin ?? new Padding(0, 0, 0, 4),
        UseMnemonic = false,
    };

    public static Label DimText(string text, int width, Padding? margin = null) => Text(text, width, Small, Dim, margin);

    public static Label Section(string title, int width) =>
        Text(title.ToUpperInvariant(), width, SectionFont, Dim, new Padding(0, 22, 0, 8));

    public static Button Button(string text, Action onClick, bool primary = false)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Ink : Paper,
            ForeColor = primary ? Paper : Ink,
            Font = Body,
            Padding = new Padding(12, 3, 12, 3),
            Margin = new Padding(0, 6, 8, 6),
            Cursor = Cursors.Hand,
            UseMnemonic = false,
        };
        button.FlatAppearance.BorderColor = Ink;
        button.FlatAppearance.BorderSize = 1;
        button.Click += (_, _) => onClick();
        return button;
    }

    public static LinkLabel Link(string text, Action onClick, Font? font = null)
    {
        var link = new LinkLabel
        {
            Text = text,
            AutoSize = true,
            Font = font ?? Small,
            LinkColor = Ink,
            ActiveLinkColor = Dim,
            VisitedLinkColor = Ink,
            LinkBehavior = LinkBehavior.HoverUnderline,
            Margin = new Padding(0, 2, 14, 2),
            UseMnemonic = false,
        };
        link.LinkClicked += (_, _) => onClick();
        return link;
    }

    /// <summary>A checkbox drawn as a black-or-white toggle button (days of the week, presets).</summary>
    public static CheckBox Toggle(string text, bool on, Size? fixedSize = null)
    {
        var toggle = new CheckBox
        {
            Text = text,
            Appearance = Appearance.Button,
            FlatStyle = FlatStyle.Flat,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = Small,
            Checked = on,
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 6, 6),
            UseMnemonic = false,
        };
        if (fixedSize is { } size)
        {
            toggle.AutoSize = false;
            toggle.Size = size;
        }
        else
        {
            toggle.AutoSize = true;
            toggle.Padding = new Padding(8, 1, 8, 1);
        }
        toggle.FlatAppearance.BorderColor = Ink;
        toggle.FlatAppearance.CheckedBackColor = Ink;
        toggle.CheckedChanged += (_, _) => PaintToggle(toggle);
        toggle.EnabledChanged += (_, _) => PaintToggle(toggle);
        PaintToggle(toggle);
        return toggle;
    }

    private static void PaintToggle(CheckBox toggle)
    {
        toggle.ForeColor = toggle.Checked ? Paper : Ink;
        toggle.BackColor = toggle.Checked ? Ink : Paper;
        toggle.FlatAppearance.BorderColor = toggle.Enabled ? Ink : Line;
    }

    public static FlowLayoutPanel Row(int width) => new()
    {
        FlowDirection = FlowDirection.LeftToRight,
        WrapContents = true,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        MaximumSize = new Size(width, 0),
        Margin = new Padding(0),
    };

    public static FlowLayoutPanel Column(int width) => new()
    {
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        MaximumSize = new Size(width, 0),
        Margin = new Padding(0),
    };
}
