using System.Runtime.InteropServices;

namespace MonitorTool.UI;

/// <summary>
/// A details list whose columns always fill the control. Dividers between
/// columns are dragged by this class so every column is refit live during the
/// drag; the right edge of the last column has no divider at all.
/// </summary>
public sealed class FittedListView : ListView
{
    private const int WmNotify = 0x004E;
    private const int WmSetCursor = 0x0020;
    private const int WmLeftButtonDown = 0x0201;
    private const int WmMouseMove = 0x0200;
    private const int WmLeftButtonUp = 0x0202;
    private const int LvmGetHeader = 0x101F;
    private const int HtClient = 1;
    private const int HdnDividerDblClickA = -305;
    private const int HdnBeginTrackA = -306;
    private const int HdnEndTrackA = -307;
    private const int HdnTrackA = -308;
    private const int HdnDividerDblClickW = -325;
    private const int HdnBeginTrackW = -326;
    private const int HdnEndTrackW = -327;
    private const int HdnTrackW = -328;

    private const int DividerHitRadius = 5;
    private const int OuterEdgeHitRadius = 10;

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

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;

        public Point(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    private HeaderDragFilter? _headerFilter;
    private bool _ensuringHeaderFilter;

    /// <summary>Raised while an internal divider is being dragged.</summary>
    public event EventHandler<ColumnDragEventArgs>? ColumnDragged;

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
                _headerFilter = new HeaderDragFilter(this, header);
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

            // Native tracking is replaced by HeaderDragFilter's live refit.
            if (hdr.Code is HdnBeginTrackA or HdnBeginTrackW or HdnTrackA or HdnTrackW
                or HdnDividerDblClickA or HdnDividerDblClickW or HdnEndTrackA or HdnEndTrackW)
            {
                m.Result = new IntPtr(1);
                return;
            }
        }

        base.WndProc(ref m);
    }

    private int[] ColumnEdges()
    {
        int[] edges = new int[Columns.Count + 1];
        for (int i = 0; i < Columns.Count; i++)
        {
            edges[i + 1] = edges[i] + Columns[i].Width;
        }

        return edges;
    }

    public sealed class ColumnDragEventArgs : EventArgs
    {
        public int Column { get; init; }
        public int DesiredWidth { get; init; }
    }

    /// <summary>Handles divider dragging, cursor and clicks on the header window.</summary>
    private sealed class HeaderDragFilter : NativeWindow
    {
        private readonly FittedListView _list;
        private int _dragColumn = -1;
        private int _dragStartX;
        private int[] _dragStartWidths = Array.Empty<int>();

        public HeaderDragFilter(FittedListView list, IntPtr header)
        {
            _list = list;
            AssignHandle(header);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmLeftButtonDown)
            {
                int x = ClientX(m);
                int hit = HitDivider(x);
                if (hit == -1)
                {
                    // Outer right edge: swallow the click so native tracking
                    // cannot start. Other header clicks behave normally.
                    if (IsOuterEdge(x))
                    {
                        m.Result = new IntPtr(1);
                        return;
                    }
                }
                else
                {
                    _dragColumn = hit;
                    _dragStartX = x;
                    _dragStartWidths = new int[_list.Columns.Count];
                    for (int i = 0; i < _dragStartWidths.Length; i++)
                    {
                        _dragStartWidths[i] = _list.Columns[i].Width;
                    }

                    NativeMethods.SetCapture(Handle);
                    m.Result = new IntPtr(1);
                    return;
                }
            }
            else if (m.Msg == WmMouseMove && _dragColumn >= 0)
            {
                int desired = _dragStartWidths[_dragColumn] + ClientX(m) - _dragStartX;
                _list.ColumnDragged?.Invoke(
                    _list,
                    new ColumnDragEventArgs { Column = _dragColumn, DesiredWidth = desired });
                m.Result = new IntPtr(1);
                return;
            }
            else if (m.Msg == WmLeftButtonUp && _dragColumn >= 0)
            {
                _dragColumn = -1;
                NativeMethods.ReleaseCapture();
                m.Result = new IntPtr(1);
                return;
            }
            else if (m.Msg == WmSetCursor && (m.LParam.ToInt32() & 0xFFFF) == HtClient && _list.Columns.Count > 1)
            {
                // WM_SETCURSOR's lParam carries the hit-test code, not mouse
                // coordinates; compute the header-local X from the cursor.
                Point origin = new Point(0, 0);
                NativeMethods.ClientToScreen(Handle, ref origin);
                int x = Cursor.Position.X - origin.X;
                int hit = HitDivider(x);
                Cursor.Current = hit >= 0 ? Cursors.SizeWE : Cursors.Default;
                m.Result = new IntPtr(1);
                return;
            }

            base.WndProc(ref m);
        }

        /// <summary>Index of the column left of an internal divider, or -1.</summary>
        private int HitDivider(int x)
        {
            int[] edges = _list.ColumnEdges();
            for (int i = 1; i < edges.Length - 1; i++)
            {
                if (Math.Abs(x - edges[i]) <= DividerHitRadius)
                {
                    return i - 1;
                }
            }

            return -1;
        }

        private bool IsOuterEdge(int x)
        {
            int[] edges = _list.ColumnEdges();
            int outer = edges[edges.Length - 1];
            return x >= outer - OuterEdgeHitRadius;
        }

        private static int ClientX(Message m)
        {
            return unchecked((short)(m.LParam.ToInt64() & 0xFFFF));
        }
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool GetClientRect(IntPtr hWnd, out Rect rect);

        [DllImport("user32.dll")]
        public static extern bool ClientToScreen(IntPtr hWnd, ref Point point);

        [DllImport("user32.dll")]
        public static extern IntPtr SetCapture(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();
    }
}
