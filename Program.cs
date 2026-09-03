using System.Runtime.InteropServices;
using System.Text.Json;

namespace MonitorProfiles;

// ---------- Win32 CCD API ----------
[StructLayout(LayoutKind.Sequential)]
public struct LUID { public uint Low; public int High; }

[StructLayout(LayoutKind.Sequential)]
public struct Rational { public uint Num; public uint Den; }

[StructLayout(LayoutKind.Sequential)]
public struct PathSource
{
    public LUID AdapterId; public uint Id; public uint ModeIdx; public uint Flags;
}

[StructLayout(LayoutKind.Sequential)]
public struct PathTarget
{
    public LUID AdapterId; public uint Id; public uint ModeIdx;
    public uint OutputTech; public uint Rotation; public uint Scaling;
    public Rational Refresh; public uint ScanLine; public int Available; public uint Flags;
}

[StructLayout(LayoutKind.Sequential)]
public struct PathInfo { public PathSource Source; public PathTarget Target; public uint Flags; }

[StructLayout(LayoutKind.Sequential)]
public struct ModeInfo
{
    public uint InfoType; public uint Id; public LUID AdapterId;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 48)] public byte[] Data;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct TargetDeviceName
{
    public uint Type; public uint Size; public LUID AdapterId; public uint Id;
    public uint Flags; public uint OutputTech; public ushort EdidMfg; public ushort EdidProd;
    public uint Connector;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string FriendlyName;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DevicePath;
}

static class Native
{
    public const uint QDC_ONLY_ACTIVE_PATHS = 2;
    public const uint SDC_USE_SUPPLIED = 0x20, SDC_VALIDATE = 0x40, SDC_APPLY = 0x80,
        SDC_SAVE_DB = 0x200, SDC_ALLOW_CHANGES = 0x400;

    [DllImport("user32.dll")]
    public static extern int GetDisplayConfigBufferSizes(uint f, out uint p, out uint m);

    [DllImport("user32.dll")]
    public static extern int QueryDisplayConfig(uint f, ref uint np, [Out] PathInfo[] p,
        ref uint nm, [Out] ModeInfo[] m, IntPtr topo);

    [DllImport("user32.dll")]
    public static extern int SetDisplayConfig(uint np, PathInfo[] p, uint nm,
        ModeInfo[] m, uint flags);

    [DllImport("user32.dll")]
    public static extern int DisplayConfigGetDeviceInfo(ref TargetDeviceName n);
}

// ---------- Profile model ----------
public class Profile
{
    public string Name { get; set; } = "";
    public PathInfo[] Paths { get; set; } = [];
    public ModeInfo[] Modes { get; set; } = [];
    // "adapterLow:adapterHigh:targetId" -> monitor device path (stable across reboots)
    public Dictionary<string, string> Targets { get; set; } = new();
}

static class Display
{
    static string Key(LUID a, uint id) => $"{a.Low}:{a.High}:{id}";

    public static (PathInfo[], ModeInfo[]) Query()
    {
        Check(Native.GetDisplayConfigBufferSizes(Native.QDC_ONLY_ACTIVE_PATHS, out var np, out var nm));
        var paths = new PathInfo[np]; var modes = new ModeInfo[nm];
        Check(Native.QueryDisplayConfig(Native.QDC_ONLY_ACTIVE_PATHS, ref np, paths, ref nm, modes,
            IntPtr.Zero));
        return (paths[..(int)np], modes[..(int)nm]);
    }

    static string? DevicePath(LUID adapter, uint id)
    {
        var n = new TargetDeviceName { Type = 2, AdapterId = adapter, Id = id };
        n.Size = (uint)Marshal.SizeOf<TargetDeviceName>();
        return Native.DisplayConfigGetDeviceInfo(ref n) == 0 ? n.DevicePath : null;
    }

    public static Profile Capture(string name)
    {
        var (paths, modes) = Query();
        var p = new Profile { Name = name, Paths = paths, Modes = modes };
        foreach (var path in paths)
        {
            var k = Key(path.Target.AdapterId, path.Target.Id);
            if (!p.Targets.ContainsKey(k) &&
                DevicePath(path.Target.AdapterId, path.Target.Id) is { Length: > 0 } dp)
                p.Targets[k] = dp;
        }
        return p;
    }

    public static void Apply(Profile p)
    {
        // Adapter LUIDs change between reboots: remap saved IDs to current ones
        var (cur, _) = Query();
        var curByPath = new Dictionary<string, (LUID, uint)>();
        foreach (var c in cur)
            if (DevicePath(c.Target.AdapterId, c.Target.Id) is { Length: > 0 } dp)
                curByPath.TryAdd(dp, (c.Target.AdapterId, c.Target.Id));

        var luidMap = new Dictionary<string, LUID>();
        var paths = (PathInfo[])p.Paths.Clone();
        var modes = (ModeInfo[])p.Modes.Clone();
        for (int i = 0; i < paths.Length; i++)
        {
            if (!p.Targets.TryGetValue(Key(paths[i].Target.AdapterId, paths[i].Target.Id),
                    out var dp) || !curByPath.TryGetValue(dp, out var now)) continue;
            luidMap[$"{paths[i].Target.AdapterId.Low}:{paths[i].Target.AdapterId.High}"] = now.Item1;
            paths[i].Target.AdapterId = now.Item1;
            paths[i].Target.Id = now.Item2;
            paths[i].Source.AdapterId = now.Item1;
        }
        for (int i = 0; i < modes.Length; i++)
            if (luidMap.TryGetValue($"{modes[i].AdapterId.Low}:{modes[i].AdapterId.High}", out var l))
                modes[i].AdapterId = l;

		uint strict = Native.SDC_APPLY | Native.SDC_USE_SUPPLIED | Native.SDC_SAVE_DB;
		int r = Native.SetDisplayConfig((uint)paths.Length, paths, (uint)modes.Length, modes, strict);
		if (r != 0) // fall back only if the exact config is rejected
			r = Native.SetDisplayConfig((uint)paths.Length, paths, (uint)modes.Length, modes,
                strict | Native.SDC_ALLOW_CHANGES);
        Check(r);
    }

    static void Check(int r)
    {
        if (r != 0) throw new Exception($"Display API error {r}");
    }
}

// ---------- Storage ----------
static class Store
{
    static readonly string File = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "MonitorProfiles", "profiles.json");
    static readonly JsonSerializerOptions Opt = new() { IncludeFields = true, WriteIndented = true };

    public static List<Profile> Load() => System.IO.File.Exists(File)
        ? JsonSerializer.Deserialize<List<Profile>>(System.IO.File.ReadAllText(File), Opt) ?? []
        : [];

    public static void Save(List<Profile> p)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        System.IO.File.WriteAllText(File, JsonSerializer.Serialize(p, Opt));
    }
}

// ---------- GUI ----------
class MainForm : Form
{
    readonly List<Profile> profiles = Store.Load();
    readonly ListBox list = new() { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 11) };
    readonly TextBox nameBox = new() { PlaceholderText = "New profile name…", Dock = DockStyle.Fill };

    public MainForm()
    {
        Text = "Monitor Profiles"; Width = 420; Height = 400;
        StartPosition = FormStartPosition.CenterScreen;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(8) };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var saveRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        saveRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        saveRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        saveRow.Controls.Add(nameBox, 0, 0);
        saveRow.Controls.Add(Btn("Save Current Setup", SaveCurrent), 1, 0);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        actions.Controls.Add(Btn("Apply", ApplySelected));
        actions.Controls.Add(Btn("Delete", DeleteSelected));

        layout.Controls.Add(list, 0, 0);
        layout.Controls.Add(saveRow, 0, 1);
        layout.Controls.Add(actions, 0, 2);
        Controls.Add(layout);

        list.DoubleClick += (_, _) => ApplySelected();
        Refresh();
    }

    static Button Btn(string text, Action a)
    {
        var b = new Button { Text = text, AutoSize = true, Padding = new Padding(6, 3, 6, 3) };
        b.Click += (_, _) => a();
        return b;
    }

    new void Refresh()
    {
        list.Items.Clear();
        foreach (var p in profiles) list.Items.Add(p.Name);
    }

    void SaveCurrent()
    {
        var name = nameBox.Text.Trim();
        if (name == "") { MessageBox.Show("Enter a name first."); return; }
        try
        {
            profiles.RemoveAll(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            profiles.Add(Display.Capture(name));
            Store.Save(profiles); Refresh(); nameBox.Clear();
        }
        catch (Exception e) { MessageBox.Show(e.Message, "Error"); }
    }

    void ApplySelected()
    {
        if (list.SelectedIndex < 0) return;
        try { Display.Apply(profiles[list.SelectedIndex]); }
        catch (Exception e) { MessageBox.Show(e.Message, "Apply failed"); }
    }

    void DeleteSelected()
    {
        if (list.SelectedIndex < 0) return;
        profiles.RemoveAt(list.SelectedIndex);
        Store.Save(profiles); Refresh();
    }
}

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // CLI: MonitorProfiles.exe "Profile Name"  -> apply and exit
        if (args.Length > 0)
        {
            var p = Store.Load().FirstOrDefault(x =>
                x.Name.Equals(args[0], StringComparison.OrdinalIgnoreCase));
            if (p == null) { MessageBox.Show($"Profile '{args[0]}' not found."); return; }
            try { Display.Apply(p); } catch (Exception e) { MessageBox.Show(e.Message); }
            return;
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}