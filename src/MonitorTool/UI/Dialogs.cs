using MonitorTool.Core.Models;

namespace MonitorTool.UI;

/// <summary>A small dialog that asks for a single line of text.</summary>
public sealed class NameDialog : Form
{
    private readonly TextBox _input = new();

    public NameDialog(string caption, string prompt, string initialValue = "")
    {
        Text = caption;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Surface;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9f);
        ClientSize = new Size(380, 148);
        KeyPreview = true;

        var label = new Label
        {
            Text = prompt,
            ForeColor = Theme.TextDim,
            AutoSize = true,
            Location = new Point(18, 20),
        };

        _input.Text = initialValue;
        _input.Location = new Point(18, 46);
        _input.Size = new Size(344, 26);
        _input.BackColor = Theme.Background;
        _input.ForeColor = Theme.Text;
        _input.BorderStyle = BorderStyle.FixedSingle;

        var ok = new Button
        {
            Text = "Save",
            DialogResult = DialogResult.OK,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Accent,
            ForeColor = Color.White,
            Size = new Size(96, 32),
            Location = new Point(266, 96),
        };
        ok.FlatAppearance.BorderSize = 0;

        var cancel = new Button
        {
            Text = "Cancel",
            DialogResult = DialogResult.Cancel,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.SurfaceAlt,
            ForeColor = Theme.Text,
            Size = new Size(96, 32),
            Location = new Point(158, 96),
        };
        cancel.FlatAppearance.BorderColor = Theme.Border;

        Controls.Add(label);
        Controls.Add(_input);
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;

        Shown += (_, _) =>
        {
            _input.Focus();
            _input.SelectAll();
        };
    }

    /// <summary>The text the user typed.</summary>
    public string Value => _input.Text;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.KeyCode == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
        }
    }
}

/// <summary>
/// Lets the user pick which displays take part in a layout. Displays that are only
/// remembered can be ticked as well, they join the layout as soon as they are
/// powered on.
/// </summary>
public sealed class LayoutDialog : Form
{
    private readonly CheckedListBox _list = new();
    private readonly List<ProfileEntry> _ordered = new();
    private readonly string _name;

    public LayoutDialog(DisplayProfile profile, DisplaySnapshot? snapshot = null)
    {
        _name = profile.Name;
        Text = "Edit layout";
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Surface;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9f);
        ClientSize = new Size(540, 420);
        MinimumSize = new Size(500, 340);

        var heading = new Label
        {
            Text = "Displays in this layout",
            Font = new Font("Segoe UI Semibold", 9.5f),
            ForeColor = Theme.Text,
            AutoSize = true,
            Location = new Point(18, 18),
        };

        var hint = new Label
        {
            Text = "Unticked displays are switched off. Remembered displays join as soon as they are powered on.",
            ForeColor = Theme.TextDim,
            AutoSize = true,
            Location = new Point(18, 42),
        };

        _list.Location = new Point(18, 68);
        _list.Size = new Size(504, 268);
        _list.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
        _list.BackColor = Theme.Background;
        _list.ForeColor = Theme.Text;
        _list.BorderStyle = BorderStyle.FixedSingle;
        _list.CheckOnClick = true;
        _list.IntegralHeight = false;

        foreach (ProfileEntry entry in profile.Entries)
        {
            _ordered.Add(entry);

            // The same model can be known on more than one output, the output tells
            // the two apart.
            MonitorInfo? monitor = snapshot?.Monitors.FirstOrDefault(
                m => string.Equals(m.Id, entry.MonitorId, StringComparison.OrdinalIgnoreCase));

            string port = monitor?.Port is { Length: > 0 } known ? $" ({known})" : string.Empty;

            // The live monitor knows the rate it runs at, the profile keeps the
            // rate from the moment the layout was saved.
            double refresh = entry.RefreshRate;
            if (monitor is not null && monitor.RefreshRate > 0)
            {
                refresh = monitor.RefreshRate;
            }

            string rate = refresh > 0 ? $" @ {refresh:0.#} Hz" : string.Empty;

            string label = entry.Enabled
                ? $"{entry.Name}{port}   -   {entry.Width}x{entry.Height}{rate}{(entry.CloneGroup is null ? string.Empty : "   (mirrored)")}"
                : $"{entry.Name}{port}   -   switched off";

            int index = _list.Items.Add(label, entry.Enabled);
            _list.SetItemChecked(index, entry.Enabled);
        }

        var ok = new Button
        {
            Text = "Save",
            DialogResult = DialogResult.OK,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Accent,
            ForeColor = Color.White,
            Size = new Size(96, 32),
            Location = new Point(426, 372),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
        };
        ok.FlatAppearance.BorderSize = 0;

        var cancel = new Button
        {
            Text = "Cancel",
            DialogResult = DialogResult.Cancel,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.SurfaceAlt,
            ForeColor = Theme.Text,
            Size = new Size(96, 32),
            Location = new Point(320, 372),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
        };
        cancel.FlatAppearance.BorderColor = Theme.Border;

        Controls.Add(heading);
        Controls.Add(hint);
        Controls.Add(_list);
        Controls.Add(ok);
        Controls.Add(cancel);

        AcceptButton = ok;
        CancelButton = cancel;
    }

    /// <summary>The edited layout.</summary>
    public DisplayProfile Result { get; private set; } = new();

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (DialogResult == DialogResult.OK)
        {
            var entries = new List<ProfileEntry>();

            for (int i = 0; i < _list.Items.Count; i++)
            {
                ProfileEntry entry = _ordered[i];
                entry.Enabled = _list.GetItemChecked(i);
                entries.Add(entry);
            }

            Result = new DisplayProfile
            {
                Name = _name,
                Entries = entries,
            };
        }

        base.OnFormClosing(e);
    }
}
