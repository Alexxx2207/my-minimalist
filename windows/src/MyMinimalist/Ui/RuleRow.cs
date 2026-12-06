using System;
using System.Drawing;
using System.Windows.Forms;

namespace MyMinimalist.Ui;

/// <summary>One rule in the list: name and state on the first line, timing and sites below. Click to edit.</summary>
internal sealed class RuleRow : Control
{
    private const TextFormatFlags OneLine = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;

    private readonly string name;
    private readonly string state;
    private readonly string timing;
    private readonly string sites;
    private readonly bool locked;
    private readonly int pad;
    private readonly int boldHeight;
    private readonly int smallHeight;
    private bool hover;

    public RuleRow(string name, string state, string timing, string sites, bool locked, int width, Action open)
    {
        this.name = name;
        this.state = (locked ? "🔒 " : "") + state;
        this.timing = timing;
        this.sites = sites;
        this.locked = locked;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
        BackColor = Theme.Paper;
        ForeColor = Theme.Ink;
        Margin = new Padding(0);
        TabStop = true;
        AccessibleRole = AccessibleRole.PushButton;
        AccessibleName = $"{name}, {this.state}. {timing}. {sites}";

        pad = LogicalToDeviceUnits(10);
        boldHeight = TextRenderer.MeasureText("Ag", Theme.Bold).Height;
        smallHeight = TextRenderer.MeasureText("Ag", Theme.Small).Height;
        Size = new Size(width, pad * 2 + boldHeight + 2 + smallHeight * 2);

        Click += (_, _) => open();
        KeyDown += (_, e) =>
        {
            if (e.KeyCode is Keys.Enter or Keys.Space) open();
        };
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(hover || Focused ? Theme.Hover : BackColor);
        var inner = Width - pad * 2;

        var stateWidth = Math.Min(TextRenderer.MeasureText(g, state, Theme.Small).Width, inner / 2);
        var y = pad;
        TextRenderer.DrawText(g, state, Theme.Small, new Rectangle(pad + inner - stateWidth, y, stateWidth, boldHeight),
            locked ? Theme.Ink : Theme.Dim, OneLine | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, name, Theme.Bold, new Rectangle(pad, y, inner - stateWidth - pad, boldHeight), Theme.Ink, OneLine);
        y += boldHeight + 2;
        TextRenderer.DrawText(g, timing, Theme.Small, new Rectangle(pad, y, inner, smallHeight), Theme.Dim, OneLine);
        y += smallHeight;
        TextRenderer.DrawText(g, sites, Theme.Small, new Rectangle(pad, y, inner, smallHeight), Theme.Dim, OneLine);

        using var line = new Pen(Theme.Line);
        g.DrawLine(line, 0, Height - 1, Width, Height - 1);
    }
}
