# WinVaulter

A tiny WPF utility that lets you temporarily "vault" any desktop window. Drag a window's title bar over the glowing void, drop it, and WinVaulter removes it from Alt+Tab, hides it, and remembers its placement so you can pop it back out later. Perfect for keeping your workspace tidy without closing apps or losing their state.

## Features

- **Always-on-top vault widget** that docks near the bottom-right corner of the primary display.
- **Drag-and-drop capture**: hold a window's title bar and release while hovering over the vault to store it.
- **Window hygiene:** filters out system shells, cloaked/UWP frames, child windows, duplicates, and empty titles so you only vault real apps.
- **Placement + style preservation:** remembers the original `WINDOWPLACEMENT` and extended styles, hiding the window via `WS_EX_TOOLWINDOW` so it disappears from Alt+Tab and the taskbar without killing the process.
- **Expandable vault list:** click the box to reveal a list of stored windows with icons and process names; single-click (or double-click) to restore.
- **Auto-cleanup:** closed windows are pruned automatically, and everything is restored if you exit WinVaulter.
- **Graceful error handling:** dispatcher exceptions are surfaced in a dialog instead of crashing silently.

## Requirements

- Windows 10/11 with desktop composition enabled.
- [.NET 8 SDK](https://dotnet.microsoft.com/download) (or Visual Studio 2022 17.8+ with .NET 8 workload).

## Getting started

```bash
# Clone the repo
git clone https://github.com/ThePostleEffect/WinVaulter.git
cd WinVaulter

# Restore & build
 dotnet build

# or run straight from the CLI
 dotnet run
```

Alternatively, open `WinVaulter.csproj` in Visual Studio and press **F5**.

## Using WinVaulter

1. Launch the app. A small chrome-less widget labeled **VAULT** appears (by default near the bottom-right of your primary monitor).
2. Drag any top-level window by its title bar; while still holding the mouse button, hover over the vault's dark opening.
3. Release the mouse button. WinVaulter hides the window, removes it from Alt+Tab, and adds it to the stored list.
4. Click the vault body to expand/collapse the stored list. Single-click (or double-click) an entry to restore that window; the vault automatically removes it from the list.
5. Click the **X** in the title bar to close WinVaulter—any stored windows are restored before the app exits.

## Project layout

```
WinVaulter/
├── App.xaml              # Application entry + resources
├── App.xaml.cs           # Dispatcher exception handler
├── MainWindow.xaml       # Vault UI and visuals
├── MainWindow.xaml.cs    # Capture/restore logic and mouse tracking
├── NativeMethods.cs      # Win32 interop layer
├── VaultedWindow.cs      # View-model for stored windows
└── WinVaulter.csproj     # .NET 8 WPF project definition
```

## Development notes

- All window capture logic lives in `MainWindow.xaml.cs`. If you need persistence across sessions, this is where to serialize/deserialize `_vaultedWindows`.
- `NativeMethods` centralizes the Win32 interop surface (mouse hooks, `WindowFromPoint`, cloaking detection, placement, etc.). Expand it here if new P/Invokes are required.
- The UI uses pure XAML styles/gradients—no external asset pipeline. Feel free to reskin the vault by editing `MainWindow.xaml`.

## Roadmap ideas

- Persist vaulted windows across restarts.
- Configurable hotkeys (e.g., summon vault, quick-restore last window).
- Multi-monitor awareness + custom positioning.
- Visual/audio feedback when a window is captured or restored.

---

Built with ❤️ by [ThePostleEffect](https://github.com/ThePostleEffect).
