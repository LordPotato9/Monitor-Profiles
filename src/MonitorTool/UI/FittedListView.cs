using System.Runtime.InteropServices;

namespace MonitorTool.UI;

/// <summary>
/// A details list whose columns fill the control exactly. Dividers between
/// columns can be dragged, but the right edge of the last column is fixed so
/// the list can never grow wider than its pane.
/// </summary>
public sealed class FittedListView : ListView
{
    private const int WmNotify = 0x004E;
    private const int HdnDividerDblClickA = -305;
    private const int HdnBeginTrackA = -306;
    private const int HdnEndTrackA = -307;
    private const int HdnTrackA = -308;
    private const int HdnDividerDblClickW = -325;
    private const int HdnBeginTrackW = -326;
    private const int HdnEndTrackW = -327;
    private const int HdnTrackW = -328;

    [StructLayout(LayoutKind.Sequential)]
    private struct NmHdr
    {
        public IntPtr HwndFrom;
        public IntPtr IdFrom;
        public int Code;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NmHeader
    {
        public NmHdr Header;
        public int Item;
        public int Button;
        public IntPtr PItem;
    }

    /// <summary>True while the user is dragging a divider between columns.</summary>
    public bool IsTrackingDivider { get; private set; }

    /// <summary>Raised when the user finishes dragging a divider.</summary>
    public event EventHandler? DividerReleased;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmNotify && m.LParam != IntPtr.Zero)
        {
            NmHdr hdr = Marshal.PtrToStructure<NmHdr>(m.LParam);

            if (Environment.GetEnvironmentVariable("MONITORTOOL_DEBUG") == "1")
            {
                NmHeader header = Marshal.PtrToStructure<NmHeader>(m.LParam);
                System.IO.File.AppendAllText(
                    @"C:\Users\nicko\AppData\Local\Temp\opencode\header.log",
                    $"code={hdr.Code} item={header.Item} columns={Columns.Count}\n");
            }

            if (hdr.Code is HdnBeginTrackA or HdnBeginTrackW)
            {
                if (IsLastColumnEdge(m.LParam))
                {
                    m.Result = new IntPtr(1);
                    return;
                }

                IsTrackingDivider = true;
            }
            else if (hdr.Code is HdnEndTrackA or HdnEndTrackW)
            {
                IsTrackingDivider = false;
                base.WndProc(ref m);
                DividerReleased?.Invoke(this, EventArgs.Empty);
                return;
            }
            else if (hdr.Code is HdnDividerDblClickA or HdnDividerDblClickW or HdnTrackA or HdnTrackW)
            {
                if (IsLastColumnEdge(m.LParam))
                {
                    m.Result = new IntPtr(1);
                    return;
                }
            }

        }

        base.WndProc(ref m);
    }

    private bool IsLastColumnEdge(IntPtr lParam)
    {
        NmHeader header = Marshal.PtrToStructure<NmHeader>(lParam);
        return header.Item >= Columns.Count - 1;
    }
}
