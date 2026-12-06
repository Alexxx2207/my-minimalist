using System;
using System.Drawing;
using System.Windows.Forms;

namespace MyMinimalist.Ui;

/// <summary>
/// The "Not now." card shown when a blocked site was open. It floats on top without taking the keyboard focus,
/// so the browser behind it still gets the keys that close the tab. Click it or wait a few seconds.
/// </summary>
internal sealed class NotNowForm : Form
{
    private const int WS_EX_TOPMOST = 0x00000008;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    private static NotNowForm? current;
    private readonly Timer closeTimer = new() { Interval = 5000 };

    private NotNowForm(BlockMessage message)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Theme.Ink;
        ForeColor = Theme.Paper;
        Padding = new Padding(LogicalToDeviceUnits(32));
        AutoScaleMode = AutoScaleMode.None;

        var width = LogicalToDeviceUnits(460);
        var layout = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            BackColor = Theme.Ink,
        };
        layout.Controls.Add(Theme.Text("Not now.", width, Theme.Heading, Theme.Paper, new Padding(0, 0, 0, 10)));
        layout.Controls.Add(Theme.Text(message.Title, width, Theme.Bold, Theme.Paper));
        layout.Controls.Add(Theme.Text(message.Detail, width, Theme.Body, Color.FromArgb(200, 200, 200)));
        Controls.Add(layout);

        var size = layout.GetPreferredSize(new Size(width, 0));
        ClientSize = new Size(width + Padding.Horizontal, size.Height + Padding.Vertical);
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 3);

        foreach (Control control in new Control[] { this, layout })
        {
            control.Click += (_, _) => Close();
        }
        foreach (Control label in layout.Controls)
        {
            label.Click += (_, _) => Close();
        }
        closeTimer.Tick += (_, _) => Close();
        closeTimer.Start();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            return parameters;
        }
    }

    /// <summary>Shows <paramref name="message"/>, replacing a card that's still up. Call on the UI thread.</summary>
    public static void Present(BlockMessage message)
    {
        current?.Close();
        current = new NotNowForm(message);
        current.FormClosed += (sender, _) =>
        {
            if (ReferenceEquals(sender, current)) current = null;
        };
        current.Show();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) closeTimer.Dispose();
        base.Dispose(disposing);
    }
}
