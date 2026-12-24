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
    private const int WmSetCursor = 0x0020;
    private const int LvmGetHeader = 0x101F;
    private const int HtClient = 1;
    private const int HdnItemChangedA = -301;
    private const int HdnDividerDblClickA = -305;
    private const int HdnBeginTrackA = -306;
    private const int HdnEndTrackA = -307;
    private const int HdnTrackA = -308;
    private const int HdnItemChangedW = -321;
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

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private HeaderCursorFilter? _headerFilter;
    private bool _ensuringHeaderFilter;
    private bool _inRefit;

    /// <summary>True while the user is dragging a divider between columns.</summary>
    public bool IsTrackingDivider { get; private set; }

    /// <summary>Raised when a column width changes during a divider drag.</summary>
    public event EventHandler? DividerMoved;

    /// <summary>Raised when the user finishes dragging a divider.</summary>
    public event EventHandler? DividerReleased;

    /// <summary>
    /// The full width of the native header control, including the few pixels
    /// outside the ListView's own client rect. Fitting the columns to this
    /// width avoids an unpainted strip at the right of the header.
    /// </summary>
    internal int HeaderClientWidth
    {
        get
        {
            if (!IsHandleCreated)
            {
                return ClientSize.Width;
            }

            IntPtr header = NativeMethods.SendMessage(Handle, LvmGetHeader, IntPtr.Zero, IntPtr.Zero);
            if (header == IntPtr.Zero || !NativeMethods.GetClientRect(header, out Rect rect))
            {
                return ClientSize.Width;
            }

            return rect.Right - rect.Left;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        EnsureHeaderFilter();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        _headerFilter?.ReleaseHandle();
        _headerFilter = null;
        base.OnHandleDestroyed(e);
    }

    private void EnsureHeaderFilter()
    {
        if (_ensuringHeaderFilter || !IsHandleCreated)
        {
            return;
        }

        _ensuringHeaderFilter = true;
        try
        {
            IntPtr header = NativeMethods.SendMessage(Handle, LvmGetHeader, IntPtr.Zero, IntPtr.Zero);
            if (header != IntPtr.Zero && _headerFilter?.Handle != header)
            {
                _headerFilter?.ReleaseHandle();
                _headerFilter = new HeaderCursorFilter(this, header);
            }
        }
        finally
        {
            _ensuringHeaderFilter = false;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (_headerFilter is null || _headerFilter.Handle == IntPtr.Zero)
        {
            EnsureHeaderFilter();
        }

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
            else if (hdr.Code is HdnItemChangedA or HdnItemChangedW)
            {
                base.WndProc(ref m);
                if (!_inRefit)
                {
                    _inRefit = true;
                    try
                    {
                        DividerMoved?.Invoke(this, EventArgs.Empty);
                    }
                    finally
                    {
                        _inRefit = false;
                    }
                }

                return;
            }
        }

        base.WndProc(ref m);
    }

    private bool IsLastColumnEdge(IntPtr lParam)
    {
        NmHeader header = Marshal.PtrToStructure<NmHeader>(lParam);
        return header.Item >= Columns.Count - 1;
    }

    /// <summary>Shows the normal arrow over the fixed right edge of the header.</summary>
    private sealed class HeaderCursorFilter : NativeWindow
    {
        private readonly FittedListView _list;

        public HeaderCursorFilter(FittedListView list, IntPtr header)
        {
            _list = list;
            AssignHandle(header);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmSetCursor && (m.LParam.ToInt32() & 0xFFFF) == HtClient && _list.Columns.Count > 0)
            {
                int lastEdge = 0;
                for (int i = 0; i < _list.Columns.Count; i++)
                {
                    lastEdge += _list.Columns[i].Width;
                }

                if (NativeMethods.GetWindowRect(Handle, out Rect rect) && NativeMethods.GetCursorPos(out System.Drawing.Point pt))
                {
                    if (pt.X - rect.Left >= lastEdge - 10)
                    {
                        Cursor.Current = Cursors.Default;
                        m.Result = new IntPtr(1);
                        return;
                    }
                }
            }

            base.WndProc(ref m);
        }
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool GetClientRect(IntPtr hWnd, out Rect rect);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out System.Drawing.Point point);
    }
}
