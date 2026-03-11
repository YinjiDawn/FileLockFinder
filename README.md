# 🔍 FileLockFinder

Find which Windows processes are locking a file or folder. Designed for the "File In Use" / "Folder In Use" dialogs where Windows gives you no clue what's holding the lock.

## Features

- **🔔 Auto-detect mode** — monitors for Windows "In Use" dialogs and scans automatically
- **Dual detection engine**
  - **Restart Manager API** (official Microsoft API)
  - **NT handle scan** (low-level system handle enumeration)
- **Files + folders** — directory scans include all files inside
- **Safety guard** — refuses to kill critical system processes
- **Auto-closes the lock dialog** after handling it
- **Portable single EXE** — no install, no dependencies

## Usage

### Monitor Mode (Default)
```
FileLockFinder.exe
```
Runs in the background and listens for "File In Use" / "Folder In Use" dialogs. When detected, it scans and shows results immediately.

### Direct Scan Mode
```
FileLockFinder.exe "C:\Path\To\Locked\Folder"
FileLockFinder.exe C:\Path\To\Locked\File.txt
```

### Help
```
FileLockFinder.exe --help
```

### Run as Administrator (Recommended)
The NT handle scan requires elevation. Without admin rights, Restart Manager still works for many cases.

## What Happens When a Lock Is Found

Example output:

```
  🔔  LOCK DIALOG DETECTED!

  Target: C:\Projects\MyLockedFolder
  Type:   Directory

  ✗ Found 2 process(es) locking this path:

  ┌──────────┬────────────────────────────┬────────────────┐
  │   PID    │  Process Name              │  Type          │
  ├──────────┼────────────────────────────┼────────────────┤
  │ 12345    │ notepad                    │ RmMainWindow   │
  │ 6789     │ explorer                   │ RmExplorer     │
  └──────────┴────────────────────────────┴────────────────┘

  ⚠ Kill 2 process(es)? [y/N]:
```

If you answer **Y**, the tool kills all locking processes and closes the lock dialog window.

## How It Works

### Monitor Mode
Uses `SetWinEventHook` plus a periodic poll to detect dialog windows. It parses the window title and child controls to identify lock dialogs, extracts a path if possible, then triggers a scan.

### Restart Manager Scan
Uses the Windows Restart Manager API to query which processes are using a file. This is the same approach used by tools like Process Explorer.

### NT Handle Scan (Admin)
Enumerates system handles with `NtQuerySystemInformation`, resolves each handle name via `NtQueryObject`, and matches against the target path. This catches directory handles and other cases RM can miss.

## Build & Publish

### Build
```bash
dotnet build
```

### Publish (Single EXE)
```bash
dotnet publish -c Release
```

Output goes to:
```
bin/Release/net8.0-windows/win-x64/publish/FileLockFinder.exe
```

## Project Structure

```
FileLockFinder/
├── Program.cs              # CLI flow, mode selection
├── NativeMethods.cs        # P/Invoke declarations
├── DialogWatcher.cs        # In-use dialog detection
├── ScanEngine.cs           # Scan orchestration
├── RestartManagerFinder.cs # Restart Manager detection
├── HandleFinder.cs         # NT handle enumeration
├── LockingProcess.cs       # Data model
├── ProcessActions.cs       # Kill-all confirmation prompt
└── FileLockFinder.csproj   # Project file
```
