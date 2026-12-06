using System;
using System.Drawing;
using System.Windows.Forms;

namespace MyMinimalist.Ui;

/// <summary>Asks for "forever" to be typed before something permanent.</summary>
internal sealed class ForeverDialog : Form
{
    public ForeverDialog(string message)
    {
        Text = "Block forever?";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Paper;
        Font = Theme.Body;
        AutoScaleMode = AutoScaleMode.None;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(LogicalToDeviceUnits(20));

        var width = LogicalToDeviceUnits(400);
        var layout = Theme.Column(width + 8);
        layout.Controls.Add(Theme.Text("Block forever?", width, Theme.Title, margin: new Padding(0, 0, 0, 10)));
        layout.Controls.Add(Theme.Text(message + " Type “forever” to confirm.", width));

        var input = new TextBox { Width = width, Font = Theme.Body, Margin = new Padding(0, 10, 0, 6) };
        layout.Controls.Add(input);

        var buttons = Theme.Row(width);
        var confirm = Theme.Button("Block forever", () => DialogResult = DialogResult.OK, primary: true);
        confirm.Enabled = false;
        var cancel = Theme.Button("Cancel", () => DialogResult = DialogResult.Cancel);
        buttons.Controls.Add(confirm);
        buttons.Controls.Add(cancel);
        layout.Controls.Add(buttons);
        Controls.Add(layout);

        input.TextChanged += (_, _) =>
            confirm.Enabled = input.Text.Trim().Equals("forever", StringComparison.OrdinalIgnoreCase);
        AcceptButton = confirm;
        CancelButton = cancel;
    }
}
