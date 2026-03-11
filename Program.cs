using System.Diagnostics;
using System.Security.Principal;
using FileLockFinder;

// ─────────────────────────────────────────────────────────
//  FileLockFinder — Find who's locking your files/folders
// ─────────────────────────────────────────────────────────

Console.OutputEncoding = System.Text.Encoding.UTF8;

PrintBanner();

// ── Require Administrator ────────────────────────────
if (!ScanEngine.IsAdmin)
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine("  ✗ This tool must be run as Administrator.");
    Console.ResetColor();
    Console.ForegroundColor = ConsoleColor.DarkGray;
    Console.WriteLine("    Attempting to restart elevated...\n");
    Console.ResetColor();

    try
    {
        var exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "FileLockFinder.exe");
        var startInfo = new System.Diagnostics.ProcessStartInfo
        {
            FileName = exePath,
            Arguments = string.Join(' ', args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a)),
            UseShellExecute = true,
            Verb = "runas"
        };
        System.Diagnostics.Process.Start(startInfo);
    }
    catch (System.ComponentModel.Win32Exception)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine("  ✗ Elevation was cancelled. Exiting.");
        Console.ResetColor();
    }
    return 1;
}

// ── Determine mode ──────────────────────────────────────
// --monitor / -m / no args → monitor mode (listen for dialogs)
// <path>                   → direct scan mode

bool debugMode = args.Any(a => a.Equals("--debug", StringComparison.OrdinalIgnoreCase)
                             || a.Equals("-d", StringComparison.OrdinalIgnoreCase));
var filteredArgs = args.Where(a => !a.StartsWith("-", StringComparison.OrdinalIgnoreCase)).ToArray();

bool monitorMode = filteredArgs.Length == 0
    || args.Any(a => a.Equals("--monitor", StringComparison.OrdinalIgnoreCase)
                  || a.Equals("-m", StringComparison.OrdinalIgnoreCase));

string? directPath = filteredArgs.Length > 0 && !monitorMode
    ? string.Join(' ', filteredArgs)
    : null;

// If user passed a path, also check if it looks like a real path vs a flag
if (directPath != null && (directPath.StartsWith("-") || directPath.StartsWith("/")))
{
    if (directPath.Equals("--help", StringComparison.OrdinalIgnoreCase)
        || directPath.Equals("-h", StringComparison.OrdinalIgnoreCase)
        || directPath.Equals("/?", StringComparison.OrdinalIgnoreCase))
    {
        PrintUsage();
        return 0;
    }
    monitorMode = true;
    directPath = null;
}

if (monitorMode)
    return RunMonitorMode(debugMode);
else
    return RunDirectMode(directPath!);

// ═════════════════════════════════════════════════════════
//  MONITOR MODE — listen for "File/Folder In Use" dialogs
// ═════════════════════════════════════════════════════════
static int RunMonitorMode(bool debugMode)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("  ● MONITOR MODE — Listening for \"File/Folder In Use\" dialogs...");
    Console.ResetColor();
    Console.ForegroundColor = ConsoleColor.DarkGray;
    Console.WriteLine("    The tool will automatically detect when Windows shows a lock dialog");
    Console.WriteLine("    and immediately tell you which process is holding the lock.");
    Console.WriteLine();
    Console.WriteLine("    Try deleting a file/folder that's in use — I'll catch it!");
    Console.ResetColor();
    Console.ForegroundColor = ConsoleColor.Cyan;
    Console.WriteLine("    ─────────────────────────────────────────────────────────");
    Console.ResetColor();

    if (debugMode)
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("    🐛 DEBUG MODE ON — will log all detected windows");
        Console.ResetColor();
    }

    Console.ForegroundColor = ConsoleColor.DarkGray;
    Console.WriteLine("    Press Ctrl+C to stop monitoring.\n");
    Console.ResetColor();

    using var watcher = new DialogWatcher(debugMode);
    var scanLock = new object();

    watcher.OnLockedPathDetected += (path) =>
    {
        lock (scanLock)
        {
            Console.ForegroundColor = ConsoleColor.Magenta;
            Console.WriteLine("\n  ╔════════════════════════════════════════════════════════╗");
            Console.WriteLine("  ║  🔔  LOCK DIALOG DETECTED!                            ║");
            Console.WriteLine("  ╚════════════════════════════════════════════════════════╝");
            Console.ResetColor();

            var results = ScanEngine.ScanAndPrint(path, debugMode);
            if (results.Count > 0)
            {
                ProcessActions.ShowMenu(results, path);
            }

            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine("\n    ─── Resuming monitor... waiting for next dialog ───\n");
            Console.ResetColor();

            // Allow re-detection of the same dialog if it reappears
            watcher.ResetProcessedDialogs();
        }
    };

    watcher.OnDialogDetectedNoPath += (title, dialogText) =>
    {
        lock (scanLock)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"\n  ⚠ Detected \"{title}\" dialog but couldn't extract path automatically.");
            Console.ResetColor();
            Console.ForegroundColor = ConsoleColor.DarkGray;
            string preview = dialogText.Replace("\r", "").Replace("\n", " ");
            if (preview.Length > 200) preview = preview[..200] + "...";
            Console.WriteLine($"    Dialog text: {preview}");
            Console.ResetColor();
            Console.ForegroundColor = ConsoleColor.White;
            Console.Write("    Enter the path manually: ");
            Console.ResetColor();

            // Note: this blocks the scan lock, which is fine — user is interacting
            string? manualPath = Console.ReadLine()?.Trim().Trim('"');
            if (!string.IsNullOrWhiteSpace(manualPath))
            {
                string fullPath = Path.GetFullPath(manualPath);
                if (File.Exists(fullPath) || Directory.Exists(fullPath))
                {
                    var results = ScanEngine.ScanAndPrint(fullPath, debugMode);
                    if (results.Count > 0)
                        ProcessActions.ShowMenu(results, fullPath);
                }
                else
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine($"    Path not found: {fullPath}");
                    Console.ResetColor();
                }
            }

            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine("\n    ─── Resuming monitor... ───\n");
            Console.ResetColor();

            watcher.ResetProcessedDialogs();
        }
    };

    // Handle Ctrl+C gracefully
    Console.CancelKeyPress += (_, e) =>
    {
        e.Cancel = true;
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("\n  Stopping monitor...");
        Console.ResetColor();
        watcher.Stop();
    };

    // Start the watcher (hooks + message pump on its own STA thread)
    watcher.Start();

    // Keep the app alive while the watcher runs
    Thread.Sleep(Timeout.Infinite);
    return 0;
}

// ═════════════════════════════════════════════════════════
//  DIRECT MODE — scan a specific path
// ═════════════════════════════════════════════════════════
static int RunDirectMode(string targetPath)
{
    targetPath = Path.GetFullPath(targetPath.Trim('"'));

    if (!File.Exists(targetPath) && !Directory.Exists(targetPath))
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"  Path not found: {targetPath}");
        Console.ResetColor();
        return 1;
    }

    bool keepScanning = true;
    while (keepScanning)
    {
        var processList = ScanEngine.ScanAndPrint(targetPath);

        if (processList.Count == 0)
        {
            keepScanning = false;
        }
        else
        {
            ProcessActions.ShowMenu(processList, targetPath);
            // If ShowMenu returns, it means re-scan was requested
        }
    }

    return 0;
}

// ═════════════════════════════════════════════════════════
//  Helpers
// ═════════════════════════════════════════════════════════

static void PrintBanner()
{
    Console.ForegroundColor = ConsoleColor.Cyan;
    Console.WriteLine(@"
  ╔═══════════════════════════════════════════════════════╗
    ║         🔍  FileLockFinder  v1.0.0                   ║
  ║  Find which processes are locking your files/folders  ║
  ╚═══════════════════════════════════════════════════════╝");
    Console.ResetColor();
    Console.WriteLine();
}

static void PrintUsage()
{
    Console.ForegroundColor = ConsoleColor.White;
    Console.WriteLine("  USAGE:");
    Console.ResetColor();
    Console.WriteLine();
    Console.WriteLine("    FileLockFinder.exe                 Monitor mode (default)");
    Console.WriteLine("                                       Listens for Windows \"In Use\" dialogs");
    Console.WriteLine("                                       and automatically identifies the locker.");
    Console.WriteLine();
    Console.WriteLine("    FileLockFinder.exe <path>          Scan a specific file or folder");
    Console.WriteLine();
    Console.WriteLine("    FileLockFinder.exe --monitor       Explicitly start monitor mode");
    Console.WriteLine("    FileLockFinder.exe -m              Same as --monitor");
    Console.WriteLine();
    Console.WriteLine("    FileLockFinder.exe --debug         Monitor mode with debug logging");
    Console.WriteLine("    FileLockFinder.exe -d              Same as --debug");
    Console.WriteLine();
    Console.WriteLine("    FileLockFinder.exe --help          Show this help");
    Console.WriteLine();
    Console.ForegroundColor = ConsoleColor.DarkGray;
    Console.WriteLine("    Tip: Run as Administrator for full detection capabilities.");
    Console.ResetColor();
}
