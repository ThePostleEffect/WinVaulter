using System;
using System.ComponentModel;
using System.Windows.Media;

namespace WinVaulter;

/// <summary>
/// Represents a window that has been swallowed by the Vault.
/// </summary>
public class VaultedWindow : INotifyPropertyChanged
{
    public IntPtr Hwnd { get; }
    public string Title { get; }
    public string ProcessName { get; }
    public NativeMethods.WINDOWPLACEMENT Placement { get; }
    public int OriginalExStyle { get; }
    public ImageSource? Icon { get; }

    public string DisplayText => $"{Title}  [{ProcessName}]";

    public VaultedWindow(IntPtr hwnd, string title, string processName,
                         NativeMethods.WINDOWPLACEMENT placement, int originalExStyle,
                         ImageSource? icon)
    {
        Hwnd = hwnd;
        Title = title;
        ProcessName = processName;
        Placement = placement;
        OriginalExStyle = originalExStyle;
        Icon = icon;
    }

#pragma warning disable CS0067
    public event PropertyChangedEventHandler? PropertyChanged;
#pragma warning restore CS0067
}
