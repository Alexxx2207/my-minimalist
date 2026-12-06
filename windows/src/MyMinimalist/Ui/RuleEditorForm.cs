using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MyMinimalist.Core;
using MyMinimalist.Ipc;

namespace MyMinimalist.Ui;

/// <summary>
/// Create or edit a rule. While a rule is running it is locked: sites and channels can be added and Shorts blocked,
/// but nothing removed or unblocked, and the timing can't change. The service checks this again on save; the editor just doesn't offer what would be refused.
/// </summary>
internal sealed class RuleEditorForm : Form
{
    private readonly ServiceState state;
    private readonly Rule? existing;
    private readonly bool locked;
    private readonly HashSet<string> lockedDomains;
    private readonly SortedSet<string> domains = new(StringComparer.Ordinal);
    private readonly HashSet<string> lockedChannels;
    private readonly List<string> channels = [];
    private readonly int width;

    private readonly TextBox nameBox;
    private readonly RadioButton scheduleChoice;
    private readonly RadioButton lifetimeChoice;
    private readonly CheckBox[] dayToggles = new CheckBox[7];
    private readonly DateTimePicker startPicker;
    private readonly DateTimePicker endPicker;
    private readonly Label scheduleHint;
    private readonly FlowLayoutPanel schedulePanel;
    private readonly Label lifetimeHint;
    private readonly List<(Preset Preset, CheckBox Toggle)> presetToggles = [];
    private readonly TextBox siteBox;
    private readonly Label siteError;
    private readonly FlowLayoutPanel siteList;
    private readonly CheckBox shortsToggle;
    private readonly TextBox channelBox;
    private readonly Label channelError;
    private readonly FlowLayoutPanel channelList;
    private readonly Label errorLabel;
    private bool syncing;
    private bool lookingUp;

    public RuleEditorForm(ServiceState state, Rule? existing)
    {
        this.state = state;
        this.existing = existing;
        var policy = state.Policy();
        locked = existing is not null && policy.IsLocked(existing);
        lockedDomains = locked ? existing!.Domains.ToHashSet(StringComparer.Ordinal) : [];
        if (existing is not null) domains.UnionWith(existing.Domains);
        lockedChannels = locked ? existing!.Channels.ToHashSet(StringComparer.Ordinal) : [];
        if (existing is not null) channels.AddRange(existing.Channels);

        Text = existing is null ? "New rule" : "Edit rule";
        Icon = AppIcon.Get();
        BackColor = Theme.Paper;
        ForeColor = Theme.Ink;
        Font = Theme.Body;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(LogicalToDeviceUnits(540), LogicalToDeviceUnits(720));
        MinimumSize = new Size(LogicalToDeviceUnits(420), LogicalToDeviceUnits(400));

        var root = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(LogicalToDeviceUnits(24), LogicalToDeviceUnits(16), LogicalToDeviceUnits(24), LogicalToDeviceUnits(24)),
        };
        width = ClientSize.Width - root.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth;

        root.Controls.Add(Theme.Text(Text, width, Theme.Title, margin: new Padding(0, 0, 0, 8)));
        if (locked)
        {
            var until = policy.ActiveUntil(existing!);
            var lockText = existing!.Kind == RuleKind.Lifetime ? "🔒 Locked for good."
                : until is DateTime u ? $"🔒 Locked until {Format.Moment(u, policy.Now)}."
                : "🔒 Locked while the clock is untrusted.";
            root.Controls.Add(Theme.DimText(lockText + " You can add to it, but not remove anything or change the timing.", width));
        }

        // Name
        root.Controls.Add(Theme.Section("Name", width));
        nameBox = new TextBox { Text = existing?.Name ?? "", Width = width, PlaceholderText = "e.g. Work focus", Margin = new Padding(0, 0, 0, 4) };
        root.Controls.Add(nameBox);

        // When
        root.Controls.Add(Theme.Section("When", width));
        var kindRow = Theme.Row(width);
        scheduleChoice = KindChoice("Daily schedule", existing?.Kind != RuleKind.Lifetime);
        lifetimeChoice = KindChoice("Lifetime", existing?.Kind == RuleKind.Lifetime);
        kindRow.Controls.Add(scheduleChoice);
        kindRow.Controls.Add(lifetimeChoice);
        root.Controls.Add(kindRow);

        lifetimeHint = Theme.DimText("Blocked forever. A lifetime rule can never be removed or weakened.", width);
        root.Controls.Add(lifetimeHint);

        schedulePanel = Theme.Column(width);
        var dayRow = Theme.Row(width);
        var days = existing?.Schedule?.Days ?? Schedule.Weekdays;
        var toggleSize = new Size(LogicalToDeviceUnits(52), LogicalToDeviceUnits(30));
        for (var i = 0; i < 7; i++)
        {
            var isoDay = i + 1;
            dayToggles[i] = Theme.Toggle(Format.DayShort(isoDay), days.Contains(isoDay), toggleSize);
            dayToggles[i].Enabled = !locked;
            dayRow.Controls.Add(dayToggles[i]);
        }
        schedulePanel.Controls.Add(dayRow);

        var timeRow = Theme.Row(width);
        startPicker = TimePicker(existing?.Schedule?.StartMinute ?? 9 * 60);
        endPicker = TimePicker(existing?.Schedule?.EndMinute ?? 17 * 60);
        timeRow.Controls.Add(Theme.Text("From", LogicalToDeviceUnits(60), margin: new Padding(0, 7, 6, 0)));
        timeRow.Controls.Add(startPicker);
        timeRow.Controls.Add(Theme.Text("to", LogicalToDeviceUnits(40), margin: new Padding(12, 7, 6, 0)));
        timeRow.Controls.Add(endPicker);
        schedulePanel.Controls.Add(timeRow);

        scheduleHint = Theme.DimText("", width);
        schedulePanel.Controls.Add(scheduleHint);
        if (!locked)
        {
            var quick = Theme.Row(width);
            quick.Controls.Add(Theme.Link("Work hours", () => SetSchedule(Schedule.Weekdays, 9 * 60, 17 * 60)));
            quick.Controls.Add(Theme.Link("Evenings", () => SetSchedule(Schedule.EveryDay, 20 * 60, 7 * 60)));
            quick.Controls.Add(Theme.Link("All day", () => SetSchedule(Schedule.EveryDay, 0, 0)));
            schedulePanel.Controls.Add(quick);
        }
        root.Controls.Add(schedulePanel);

        // Sites
        root.Controls.Add(Theme.Section("Sites", width));
        root.Controls.Add(Theme.DimText("Each site is blocked together with all its subdomains. Presets include a site's other addresses.", width));
        var presetRow = Theme.Row(width);
        foreach (var preset in Presets.All)
        {
            var toggle = Theme.Toggle(preset.Name, false);
            toggle.CheckedChanged += (_, _) => PresetToggled(preset, toggle.Checked);
            presetToggles.Add((preset, toggle));
            presetRow.Controls.Add(toggle);
        }
        presetRow.Margin = new Padding(0, 6, 0, 6);
        root.Controls.Add(presetRow);

        var addRow = Theme.Row(width);
        siteBox = new TextBox { Width = width - LogicalToDeviceUnits(80), PlaceholderText = "Add a website, e.g. news.example.com", Margin = new Padding(0, 7, 8, 0) };
        siteBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            AddSite();
        };
        addRow.Controls.Add(siteBox);
        addRow.Controls.Add(Theme.Button("Add", AddSite));
        root.Controls.Add(addRow);
        siteError = Theme.Text("", width, Theme.Small, Theme.Danger);
        root.Controls.Add(siteError);
        siteList = Theme.Column(width);
        root.Controls.Add(siteList);

        // YouTube: Shorts and channels. The rest of YouTube keeps working.
        root.Controls.Add(Theme.Section("YouTube", width));
        root.Controls.Add(Theme.DimText("Block parts of YouTube and keep the rest. To block all of it, add the YouTube preset above.", width));
        shortsToggle = Theme.Toggle("Block Shorts", existing?.BlockShorts == true);
        shortsToggle.Enabled = !(locked && existing!.BlockShorts);
        shortsToggle.Margin = new Padding(0, 8, 0, 2);
        root.Controls.Add(shortsToggle);
        root.Controls.Add(Theme.DimText("youtube.com/shorts is left like a blocked site, however it's opened.", width));

        root.Controls.Add(Theme.Text("Channels", width, Theme.Bold, margin: new Padding(0, 14, 0, 2)));
        root.Controls.Add(Theme.DimText(
            "When a browser shows one of their videos or their channel page, the tab is closed or goes back. " +
            "Add a channel by its @handle (under its name on its channel page), or paste a link to the channel or to " +
            "one of its videos. A plain name works too, but blocks only its videos.", width));
        var addChannelRow = Theme.Row(width);
        channelBox = new TextBox { Width = width - LogicalToDeviceUnits(80), PlaceholderText = "@handle, name or link", Margin = new Padding(0, 7, 8, 0) };
        channelBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            AddChannel();
        };
        addChannelRow.Controls.Add(channelBox);
        addChannelRow.Controls.Add(Theme.Button("Add", AddChannel));
        root.Controls.Add(addChannelRow);
        channelError = Theme.Text("", width, Theme.Small, Theme.Danger);
        root.Controls.Add(channelError);
        channelList = Theme.Column(width);
        root.Controls.Add(channelList);

        // Save
        errorLabel = Theme.Text("", width, Theme.Body, Theme.Danger, new Padding(0, 12, 0, 0));
        root.Controls.Add(errorLabel);
        var actions = Theme.Row(width);
        actions.Margin = new Padding(0, 10, 0, 0);
        actions.Controls.Add(Theme.Button("Save", AttemptSave, primary: true));
        if (existing is not null && policy.CanDelete(existing))
        {
            actions.Controls.Add(Theme.Button("Delete rule", DeleteRule));
        }
        actions.Controls.Add(Theme.Button("Cancel", () => DialogResult = DialogResult.Cancel));
        root.Controls.Add(actions);

        Controls.Add(root);

        scheduleChoice.CheckedChanged += (_, _) => UpdateKind();
        startPicker.ValueChanged += (_, _) => UpdateHint();
        endPicker.ValueChanged += (_, _) => UpdateHint();
        UpdateKind();
        UpdateHint();
        RenderSites();
        RenderChannels();
    }

    private RadioButton KindChoice(string text, bool selected)
    {
        var choice = new RadioButton
        {
            Text = text,
            Checked = selected,
            Enabled = !locked,
            Appearance = Appearance.Button,
            FlatStyle = FlatStyle.Flat,
            AutoSize = true,
            Padding = new Padding(10, 2, 10, 2),
            Margin = new Padding(0, 0, 6, 6),
            Font = Theme.Small,
            Cursor = Cursors.Hand,
        };
        choice.FlatAppearance.BorderColor = Theme.Ink;
        choice.FlatAppearance.CheckedBackColor = Theme.Ink;
        void Restyle()
        {
            choice.ForeColor = choice.Checked ? Theme.Paper : Theme.Ink;
            choice.BackColor = choice.Checked ? Theme.Ink : Theme.Paper;
        }
        choice.CheckedChanged += (_, _) => Restyle();
        Restyle();
        return choice;
    }

    private DateTimePicker TimePicker(int minute) => new()
    {
        Format = DateTimePickerFormat.Custom,
        CustomFormat = Format.TimePattern,
        ShowUpDown = true,
        Value = DateTime.Today.AddMinutes(minute),
        Width = LogicalToDeviceUnits(110),
        Enabled = !locked,
        Margin = new Padding(0, 4, 0, 4),
    };

    private static int MinuteOf(DateTimePicker picker) => picker.Value.Hour * 60 + picker.Value.Minute;

    private IEnumerable<int> SelectedDays() =>
        Enumerable.Range(1, 7).Where(isoDay => dayToggles[isoDay - 1].Checked);

    private void SetSchedule(IReadOnlyList<int> days, int start, int end)
    {
        for (var i = 0; i < 7; i++) dayToggles[i].Checked = days.Contains(i + 1);
        startPicker.Value = DateTime.Today.AddMinutes(start);
        endPicker.Value = DateTime.Today.AddMinutes(end);
    }

    private void UpdateKind()
    {
        SuspendLayout();
        schedulePanel.Visible = scheduleChoice.Checked;
        lifetimeHint.Visible = !scheduleChoice.Checked;
        ResumeLayout();
    }

    private void UpdateHint()
    {
        int start = MinuteOf(startPicker), end = MinuteOf(endPicker);
        scheduleHint.Text = start == end ? "24 hours from the start time."
            : end < start ? "Runs past midnight into the next day."
            : "";
        scheduleHint.Visible = scheduleHint.Text.Length > 0;
    }

    private void PresetToggled(Preset preset, bool on)
    {
        if (syncing) return;
        if (on) domains.UnionWith(preset.Domains);
        else domains.ExceptWith(preset.Domains.Where(d => !lockedDomains.Contains(d)));
        RenderSites();
    }

    private void AddSite()
    {
        var site = Domains.NormalizeEntry(siteBox.Text);
        if (site is null)
        {
            siteError.Text = siteBox.Text.Trim().Length == 0 ? "" : "That doesn't look like a web address.";
            return;
        }
        // A whole site is blocked, never a single page. Without this, "youtube.com/shorts" would quietly become
        // "youtube.com" and block all of YouTube, which a lifetime rule makes permanent.
        if (Domains.Parse(siteBox.Text) is { } address && address.Path != "/")
        {
            if (YouTube.IsShorts(address))
            {
                shortsToggle.Checked = true;
                siteError.Text = "";
                siteBox.Text = "";
                return;
            }
            siteError.Text = YouTube.OnPage(address) is not null || YouTube.VideoId(siteBox.Text) is not null
                ? "To block a YouTube channel, add it under YouTube below."
                : $"Only whole sites can be blocked, not single pages. To block all of {site}, type just {site}.";
            return;
        }
        siteError.Text = "";
        siteBox.Text = "";
        domains.Add(site);
        RenderSites();
    }

    private void RenderSites()
    {
        syncing = true;
        foreach (var (preset, toggle) in presetToggles)
        {
            var selected = preset.Domains.All(domains.Contains);
            toggle.Checked = selected;
            toggle.Enabled = !(selected && preset.Domains.Any(lockedDomains.Contains));
        }
        syncing = false;

        RenderList(siteList, domains, lockedDomains.Contains, site =>
        {
            domains.Remove(site);
            RenderSites();
        });
    }

    private void RenderChannels() =>
        RenderList(channelList, channels, lockedChannels.Contains, channel =>
        {
            channels.Remove(channel);
            RenderChannels();
        });

    /// <summary>One row per item, each with "remove", or 🔒 if the rule is locked and had it already.</summary>
    private void RenderList(FlowLayoutPanel list, IEnumerable<string> items, Func<string, bool> isLocked, Action<string> remove)
    {
        list.SuspendLayout();
        foreach (var control in list.Controls.Cast<Control>().ToList()) control.Dispose();
        var rowHeight = LogicalToDeviceUnits(28);
        foreach (var item in items.ToList())
        {
            var row = new Panel { Width = width, Height = rowHeight, Margin = new Padding(0) };
            var label = new Label { Text = item, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
            Control action = isLocked(item)
                ? new Label { Text = "🔒", AutoSize = true, TextAlign = ContentAlignment.MiddleRight, Padding = new Padding(0, 5, 4, 0) }
                : Theme.Link("remove", () => remove(item));
            action.Dock = DockStyle.Right;
            row.Controls.Add(label);
            row.Controls.Add(action);
            list.Controls.Add(row);
        }
        list.ResumeLayout();
    }

    private async void AddChannel()
    {
        if (lookingUp) return;
        var typed = channelBox.Text.Trim();
        if (typed.Length == 0)
        {
            channelError.Text = "";
            return;
        }

        var channel = YouTube.ParseInput(typed);
        if (channel is null && YouTube.VideoId(typed) is { } videoId)
        {
            // A video link: add the channel that made it.
            lookingUp = true;
            channelError.ForeColor = Theme.Dim;
            channelError.Text = "Finding the channel that made this video…";
            VideoOwner? owner;
            try
            {
                owner = await VideoOwners.Shared.FindAsync(videoId);
            }
            finally
            {
                lookingUp = false;
            }
            if (IsDisposed) return;
            channelError.ForeColor = Theme.Danger;
            channelError.Text = "";
            if (owner is null)
            {
                channelError.Text = "YouTube didn't say which channel made this video. Add the channel by its @handle instead.";
                return;
            }
            channel = owner.Handle ?? owner.Name;
        }
        if (channel is null)
        {
            channelError.Text = typed.Contains("youtube.com/", StringComparison.OrdinalIgnoreCase)
                ? "That link doesn't name a channel. Open the channel and copy the @handle under its name."
                : "That doesn't look like a channel name or @handle.";
            return;
        }

        channelError.Text = "";
        channelBox.Text = "";
        var added = channel;
        if (!channels.Any(c => YouTube.Same(c, added))) channels.Add(added);
        channels.Sort(StringComparer.OrdinalIgnoreCase);
        RenderChannels();
    }

    private Rule Build()
    {
        var kind = lifetimeChoice.Checked ? RuleKind.Lifetime : RuleKind.Schedule;
        var presetNames = Presets.All.Where(p => p.Domains.All(domains.Contains)).Select(p => p.Name).Take(2).ToList();
        var name = nameBox.Text.Trim();
        if (name.Length == 0)
        {
            name = presetNames.Count > 0 ? string.Join(" & ", presetNames)
                : domains.Count == 0 && channels.Count == 0 && shortsToggle.Checked ? "YouTube Shorts"
                : domains.Count == 0 && (channels.Count > 0 || shortsToggle.Checked) ? "YouTube"
                : "Focus";
        }
        return new Rule(
            id: existing?.Id ?? Guid.NewGuid().ToString(),
            name: name,
            kind: kind,
            schedule: kind == RuleKind.Schedule ? new Schedule(SelectedDays(), MinuteOf(startPicker), MinuteOf(endPicker)) : null,
            domains: domains,
            createdAt: existing?.CreatedAt ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            channels: channels,
            blockShorts: shortsToggle.Checked);
    }

    private void AttemptSave()
    {
        errorLabel.Text = "";
        var rule = Build();
        if (rule.IsEmpty)
        {
            errorLabel.Text = "Add a site or a channel, or block Shorts.";
            return;
        }
        if (rule.Kind == RuleKind.Schedule && rule.Schedule!.DayMask == 0)
        {
            errorLabel.Text = "Pick at least one day.";
            return;
        }
        if (rule.Kind == RuleKind.Lifetime && (existing is null || !existing.Equals(rule)))
        {
            using var confirm = new ForeverDialog(
                "A lifetime rule can never be removed or weakened, not even by you later. While it exists, " +
                "my minimalist can't be switched off or uninstalled.");
            if (confirm.ShowDialog(this) != DialogResult.OK) return;
        }
        else if (rule.Kind == RuleKind.Schedule && !locked && rule.Schedule!.IsActive(state.Now))
        {
            var until = rule.Schedule.ActiveUntil(state.Now);
            var answer = MessageBox.Show(this,
                "The rule is active immediately" +
                (until is DateTime u ? $" and stays locked until {Format.Moment(u, state.Now)}" : "") +
                ". You won't be able to remove it before then.",
                "This starts right now", MessageBoxButtons.OKCancel, MessageBoxIcon.None);
            if (answer != DialogResult.OK) return;
        }
        Commit(rule);
    }

    private void Commit(Rule rule)
    {
        UseWaitCursor = true;
        var result = ServiceClient.Save(rule);
        UseWaitCursor = false;
        switch (result)
        {
            case "saved":
                DialogResult = DialogResult.OK;
                break;
            case "empty":
                errorLabel.Text = "Add a site or a channel, or block Shorts.";
                break;
            case "locked":
                errorLabel.Text = "This rule is locked right now and can only be tightened.";
                break;
            case "invalid":
                errorLabel.Text = "Something in this rule isn't valid. Check the sites and channels.";
                break;
            default:
                errorLabel.Text = "The blocking service isn't responding. Nothing was saved.";
                break;
        }
    }

    private void DeleteRule()
    {
        if (existing is null) return;
        var answer = MessageBox.Show(this, $"Delete “{existing.Name}”?", "Delete rule", MessageBoxButtons.OKCancel, MessageBoxIcon.None);
        if (answer != DialogResult.OK) return;
        switch (ServiceClient.Delete(existing.Id))
        {
            case "deleted":
            case "notfound":
                DialogResult = DialogResult.OK;
                break;
            case "locked":
                errorLabel.Text = "This rule is locked right now.";
                break;
            default:
                errorLabel.Text = "The blocking service isn't responding. Nothing was deleted.";
                break;
        }
    }
}
