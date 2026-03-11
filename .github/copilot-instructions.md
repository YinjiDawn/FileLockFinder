# FileLockFinder - Copilot Instructions

## Project Overview
- **Language:** C# (.NET 8, Windows-specific)
- **Type:** Console application / portable CLI tool
- **Target:** `net8.0-windows` with `win-x64` runtime identifier
- **Purpose:** Find which Windows processes are locking a file or folder

## Architecture
- **Monitor mode (default):** Uses Win32 `SetWinEventHook` to detect "File/Folder In Use" dialogs automatically
- **Direct mode:** User passes a path as a CLI argument
- Uses Windows Restart Manager API (`rstrtmgr.dll`) for file lock detection
- Uses NT API (`ntdll.dll` — `NtQuerySystemInformation`, `NtQueryObject`) for system handle enumeration
- Uses User32 window event hooks (`SetWinEventHook`, `GetWindowText`, `EnumChildWindows`) for dialog detection
- All native calls are P/Invoke declarations in `NativeMethods.cs`
- Scan logic is centralized in `ScanEngine.cs` (used by both modes)
- Dialog monitoring is in `DialogWatcher.cs`
- Published as a self-contained, single-file, trimmed portable EXE

## Key Conventions
- Use top-level statements in `Program.cs`
- All P/Invoke signatures go in `NativeMethods.cs`
- Each detection method is in its own static class (`RestartManagerFinder`, `HandleFinder`)
- Console output uses color-coded formatting with Unicode box-drawing characters
- Critical system processes must never be killed (see `ProcessActions.IsCriticalProcess`)

## Build & Publish
```bash
dotnet build
dotnet publish -c Release
```
