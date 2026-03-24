using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WinVaulter;

public partial class MainWindow : Window
{
    // ── State ────────────────────────────────────────────────────────
    private readonly ObservableCollection<VaultedWindow> _vaultedWindows = new();
    private IntPtr _myHwnd;
    private bool _isExpanded;

    // ── Mouse tracking state machine ─────────────────────────────────
    private readonly DispatcherTimer _mouseTracker;
    private bool _wasMouseDown;

    // ── System class names to reject ─────────────────────────────────
    private static readonly string[] SystemClasses =
    {
        "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
        "Progman", "WorkerW",
        "DV2ControlHost", "Windows.UI.Core.CoreWindow",
        "MultitaskingViewFrame", "ForegroundStaging",
        "ApplicationFrameWindow" // UWP frame — often cloaked
    };

    public MainWindow()
    {
        InitializeComponent();

        VaultList.ItemsSource = _vaultedWindows;
        _vaultedWindows.CollectionChanged += (_, _) => UpdateUI();

        // Mouse polling timer: 50ms interval
        _mouseTracker = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(50)
        };
        _mouseTracker.Tick += MouseTracker_Tick;

        Loaded += OnLoaded;
        Closing += OnClosing;

        UpdateUI();
    }

    // ── Lifecycle ────────────────────────────────────────────────────

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Grab our own HWND so we never swallow ourselves
        _myHwnd = new WindowInteropHelper(this).Handle;

        // Position in bottom-right area of primary screen
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 20;
        Top = workArea.Bottom - 160;

        _mouseTracker.Start();
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _mouseTracker.Stop();
        RestoreAllWindows();
    }

    // ── UI Interactions ──────────────────────────────────────────────

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Allow dragging the vault around the desktop
        if (e.ClickCount == 1)
        {
            e.Handled = true;
            DragMove();
        }
    }

    private void VaultBox_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Toggle expanded panel — but not if we clicked the title bar (drag)
        // or the close button. Only toggle when clicking the void/body area.
        if (e.OriginalSource is System.Windows.Controls.TextBlock tb && tb.Text == "X")
            return;

        // Don't toggle on title bar drag
        var pos = e.GetPosition(VaultBox);
        if (pos.Y < 22) return; // title bar zone

        ToggleExpand();
    }

    private void CloseButton_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        Close();
    }

    private void VaultList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (VaultList.SelectedItem is VaultedWindow vw)
            RestoreWindow(vw);
    }

    private void VaultList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        // Single-click restore for convenience
        if (VaultList.SelectedItem is VaultedWindow vw)
        {
            // Delay slightly to avoid issues with selection events
            Dispatcher.BeginInvoke(() =>
            {
                RestoreWindow(vw);
                VaultList.SelectedItem = null;
            }, DispatcherPriority.Background);
        }
    }

    private void ToggleExpand()
    {
        _isExpanded = !_isExpanded;
        ListPanel.Visibility = _isExpanded ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateUI()
    {
        int count = _vaultedWindows.Count;
        CountBadge.Text = $"{count} stored";
        ExpandHint.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyLabel.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        DropHint.Text = count == 0 ? "Drop\nwindows\nhere" : $"{count}\nstored";
    }

    // ── Mouse Tracking (Drag Detection by Screen Position) ───────────

    private void MouseTracker_Tick(object? sender, EventArgs e)
    {
        bool isDown = NativeMethods.IsLeftMouseDown();

        if (isDown)
        {
            _wasMouseDown = true;

            // While mouse is down, show hover glow if cursor is over the void
            NativeMethods.GetCursorPos(out var pt);
            bool overVoid = IsCursorOverVoid(pt.X, pt.Y);
            HoverGlow.Opacity = overVoid ? 1.0 : 0.0;
        }
        else
        {
            HoverGlow.Opacity = 0;

            if (_wasMouseDown)
            {
                // Mouse was just released!
                _wasMouseDown = false;
                OnMouseReleased();
            }
        }

        // Periodic cleanup: remove entries whose windows no longer exist
        PruneDeadWindows();
    }

    private void OnMouseReleased()
    {
        NativeMethods.GetCursorPos(out var cursorPos);

        // Check if cursor is over our vault's void opening
        if (!IsCursorOverVoid(cursorPos.X, cursorPos.Y))
            return;

        // Find the window that was being dragged (the one under the cursor)
        // We need to temporarily hide ourselves to see what's underneath
        IntPtr targetHwnd = FindEligibleWindowUnderCursor(cursorPos);

        if (targetHwnd == IntPtr.Zero)
            return;

        SwallowWindow(targetHwnd);
    }

    private bool IsCursorOverVoid(int screenX, int screenY)
    {
        // Get the void opening's screen coordinates
        try
        {
            var voidTopLeft = VoidOpening.PointToScreen(new Point(0, 0));
            var voidSize = new Size(VoidOpening.ActualWidth, VoidOpening.ActualHeight);

            var voidRect = new Rect(voidTopLeft, voidSize);
            return voidRect.Contains(new Point(screenX, screenY));
        }
        catch
        {
            return false;
        }
    }

    private IntPtr FindEligibleWindowUnderCursor(NativeMethods.POINT cursorPos)
    {
        // WindowFromPoint gives us the window directly under the cursor,
        // which might be our own vault. We need the window *behind* us.
        // Strategy: use WindowFromPoint, then walk up to GA_ROOT.
        // If it's us, we need to find the dragged window differently.

        IntPtr rawHwnd = NativeMethods.WindowFromPoint(cursorPos);
        IntPtr rootHwnd = NativeMethods.GetAncestor(rawHwnd, NativeMethods.GA_ROOT);

        // If we got our own window, try to find what's behind us
        if (rootHwnd == _myHwnd || rawHwnd == _myHwnd)
        {
            // Temporarily hide ourselves, find the window, then re-show
            NativeMethods.ShowWindow(_myHwnd, NativeMethods.SW_HIDE);
            System.Threading.Thread.Sleep(20);

            rawHwnd = NativeMethods.WindowFromPoint(cursorPos);
            rootHwnd = NativeMethods.GetAncestor(rawHwnd, NativeMethods.GA_ROOT);

            NativeMethods.ShowWindow(_myHwnd, NativeMethods.SW_SHOW);

            // If still got nothing useful, bail
            if (rootHwnd == IntPtr.Zero || rootHwnd == _myHwnd)
                return IntPtr.Zero;
        }

        // Validate the window
        if (IsEligibleWindow(rootHwnd))
            return rootHwnd;

        return IntPtr.Zero;
    }

    // ── Window Filtering ─────────────────────────────────────────────

    private bool IsEligibleWindow(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero || hWnd == _myHwnd)
            return false;

        if (!NativeMethods.IsWindow(hWnd) || !NativeMethods.IsWindowVisible(hWnd))
            return false;

        // No empty titles
        string title = NativeMethods.GetWindowTitle(hWnd);
        if (string.IsNullOrWhiteSpace(title))
            return false;

        // Must not be a child window
        int style = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_STYLE);
        if ((style & (int)NativeMethods.WS_CHILD) != 0)
            return false;

        // Skip cloaked windows (virtual desktop / UWP)
        if (NativeMethods.IsCloaked(hWnd))
            return false;

        // Skip known system window classes
        string className = NativeMethods.GetWindowClassName(hWnd);
        if (SystemClasses.Any(sc => className.Equals(sc, StringComparison.OrdinalIgnoreCase)))
            return false;

        // Already in our vault?
        if (_vaultedWindows.Any(vw => vw.Hwnd == hWnd))
            return false;

        return true;
    }

    // ── Swallow / Restore ────────────────────────────────────────────

    private void SwallowWindow(IntPtr hWnd)
    {
        string title = NativeMethods.GetWindowTitle(hWnd);
        string processName = NativeMethods.GetProcessName(hWnd);

        // Save placement
        var placement = NativeMethods.GetPlacement(hWnd);

        // Save original extended style
        int originalExStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);

        // Try to get the window icon
        ImageSource? icon = GetWindowIcon(hWnd);

        // Remove from Alt-Tab / taskbar by adding WS_EX_TOOLWINDOW and removing WS_EX_APPWINDOW
        int newExStyle = (originalExStyle | (int)NativeMethods.WS_EX_TOOLWINDOW) & ~(int)NativeMethods.WS_EX_APPWINDOW;
        NativeMethods.SetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE, newExStyle);

        // Hide the window
        NativeMethods.ShowWindow(hWnd, NativeMethods.SW_HIDE);

        var entry = new VaultedWindow(hWnd, title, processName, placement, originalExStyle, icon);
        _vaultedWindows.Add(entry);

        // Auto-expand if this is the first entry
        if (_vaultedWindows.Count == 1 && !_isExpanded)
            ToggleExpand();
    }

    private void RestoreWindow(VaultedWindow vw)
    {
        if (!NativeMethods.IsWindow(vw.Hwnd))
        {
            _vaultedWindows.Remove(vw);
            return;
        }

        // Restore original extended style
        NativeMethods.SetWindowLong(vw.Hwnd, NativeMethods.GWL_EXSTYLE, vw.OriginalExStyle);

        // Restore placement (position, size, state)
        var placement = vw.Placement;
        NativeMethods.SetWindowPlacement(vw.Hwnd, ref placement);

        // Show the window
        NativeMethods.ShowWindow(vw.Hwnd, NativeMethods.SW_SHOW);

        // If it was normal/maximized, restore that state
        if (placement.showCmd == 1 || placement.showCmd == 3) // SW_SHOWNORMAL or SW_SHOWMAXIMIZED
            NativeMethods.ShowWindow(vw.Hwnd, (int)placement.showCmd);

        NativeMethods.SetForegroundWindow(vw.Hwnd);

        _vaultedWindows.Remove(vw);

        // Auto-collapse if empty
        if (_vaultedWindows.Count == 0 && _isExpanded)
            ToggleExpand();
    }

    private void RestoreAllWindows()
    {
        foreach (var vw in _vaultedWindows.ToList())
        {
            if (NativeMethods.IsWindow(vw.Hwnd))
            {
                NativeMethods.SetWindowLong(vw.Hwnd, NativeMethods.GWL_EXSTYLE, vw.OriginalExStyle);
                var placement = vw.Placement;
                NativeMethods.SetWindowPlacement(vw.Hwnd, ref placement);
                NativeMethods.ShowWindow(vw.Hwnd, NativeMethods.SW_SHOW);
            }
        }
        _vaultedWindows.Clear();
    }

    private void PruneDeadWindows()
    {
        var dead = _vaultedWindows.Where(vw => !NativeMethods.IsWindow(vw.Hwnd)).ToList();
        foreach (var d in dead)
            _vaultedWindows.Remove(d);
    }

    // ── Icon extraction ──────────────────────────────────────────────

    // P/Invoke for icon extraction via WM_GETICON / GetClassLongPtr
    private const int WM_GETICON = 0x007F;
    private const int ICON_SMALL = 0;
    private const int ICON_BIG = 1;
    private const int ICON_SMALL2 = 2;
    private const int GCLP_HICON = -14;
    private const int GCLP_HICONSM = -34;

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetClassLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static ImageSource? GetWindowIcon(IntPtr hWnd)
    {
        try
        {
            // Try to get the small icon first via WM_GETICON
            IntPtr hIcon = SendMessage(hWnd, WM_GETICON, ICON_SMALL2, 0);
            if (hIcon == IntPtr.Zero)
                hIcon = SendMessage(hWnd, WM_GETICON, ICON_SMALL, 0);
            if (hIcon == IntPtr.Zero)
                hIcon = SendMessage(hWnd, WM_GETICON, ICON_BIG, 0);
            if (hIcon == IntPtr.Zero)
                hIcon = GetClassLongPtr(hWnd, GCLP_HICONSM);
            if (hIcon == IntPtr.Zero)
                hIcon = GetClassLongPtr(hWnd, GCLP_HICON);

            if (hIcon == IntPtr.Zero)
                return null;

            var bitmapSource = Imaging.CreateBitmapSourceFromHIcon(
                hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            bitmapSource.Freeze();
            return bitmapSource;
        }
        catch
        {
            return null;
        }
    }
}
