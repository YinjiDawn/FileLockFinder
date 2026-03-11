using System.Diagnostics;
using System.Security.Principal;

namespace FileLockFinder;

/// <summary>
/// Centralized scan engine that can be called from both interactive CLI and monitor mode.
/// </summary>
internal static class ScanEngine
{
    public static bool IsAdmin { get; } = new WindowsPrincipal(WindowsIdentity.GetCurrent())
        .IsInRole(WindowsBuiltInRole.Administrator);

    /// <summary>
    /// Scan for all processes locking the given path and print results.
    /// Returns the list of locking processes found.
    /// </summary>
    public static List<LockingProcess> ScanAndPrint(string targetPath, bool debug = false)
    {
        targetPath = Path.GetFullPath(targetPath);
        bool isDirectory = Directory.Exists(targetPath);

        Console.ForegroundColor = ConsoleColor.White;
        Console.WriteLine($"\n  Target: {targetPath}");
        Console.WriteLine($"  Type:   {(isDirectory ? "Directory" : "File")}");
        Console.ResetColor();

        Console.WriteLine();
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("  ─── Scanning for locking processes... ───");
        Console.ResetColor();

        var allProcesses = new Dictionary<int, LockingProcess>();
        var sw = Stopwatch.StartNew();

        // Method 1: Restart Manager
        if (!isDirectory)
        {
            Console.Write("  [1/2] Restart Manager scan... ");
            var rmResults = RestartManagerFinder.FindLockingProcesses(targetPath);
            foreach (var p in rmResults)
                allProcesses.TryAdd(p.ProcessId, p);
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"found {rmResults.Count} process(es)");
            Console.ResetColor();
        }
        else
        {
            Console.Write("  [1/2] Restart Manager scan (directory)... ");
            int rmTotal = 0;
            try
            {
                // Scan all files inside the directory
                foreach (var file in Directory.EnumerateFiles(targetPath, "*", SearchOption.AllDirectories))
                {
                    var rmResults = RestartManagerFinder.FindLockingProcesses(file);
                    foreach (var p in rmResults)
                    {
                        if (allProcesses.TryAdd(p.ProcessId, p))
                            rmTotal++;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.Write($"(partial — {ex.Message}) ");
                Console.ResetColor();
            }
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"found {rmTotal} process(es)");
            Console.ResetColor();
        }

        // Method 2: NT Handle scan
        if (IsAdmin)
        {
            Console.Write("  [2/3] System handle scan... ");
            var handleResults = HandleFinder.FindLockingProcesses(targetPath, debug);
            int newFinds = 0;
            foreach (var p in handleResults)
            {
                if (allProcesses.TryAdd(p.ProcessId, p))
                    newFinds++;
            }
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"found {handleResults.Count} handle(s) ({newFinds} new)");
            Console.ResetColor();
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine("  [2/3] System handle scan... skipped (requires Administrator)");
            Console.ResetColor();
        }

        // Method 3: WMI / Process-based detection (works without admin)
        // If nothing found so far, try additional heuristics
        if (allProcesses.Count == 0)
        {
            Console.Write("  [3/3] Process working-directory scan... ");
            int wdFinds = 0;
            try
            {
                var procs = Process.GetProcesses();
                foreach (var proc in procs)
                {
                    try
                    {
                        // Check if a process has a module loaded from the target path
                        foreach (ProcessModule mod in proc.Modules)
                        {
                            if (mod.FileName != null &&
                                mod.FileName.StartsWith(targetPath, StringComparison.OrdinalIgnoreCase))
                            {
                                if (allProcesses.TryAdd(proc.Id, new LockingProcess
                                {
                                    ProcessId = proc.Id,
                                    ProcessName = proc.ProcessName,
                                    ApplicationType = "Module",
                                    ExecutablePath = LockingProcess.GetProcessPath(proc.Id)
                                }))
                                    wdFinds++;
                                break;
                            }
                        }
                    }
                    catch { /* access denied or process exited */ }
                }
            }
            catch { }
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"found {wdFinds} process(es)");
            Console.ResetColor();
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine("  [3/3] Process working-directory scan... skipped (already found lockers)");
            Console.ResetColor();
        }

        sw.Stop();
        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.WriteLine($"\n  Scan completed in {sw.ElapsedMilliseconds}ms");
        Console.ResetColor();

        var processList = allProcesses.Values.ToList();

        if (processList.Count == 0)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("\n  ✓ No locking processes found! The path should be free.");
            Console.ResetColor();
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"\n  ✗ Found {processList.Count} process(es) locking this path:\n");
            Console.ResetColor();
            PrintProcessTable(processList);
        }

        return processList;
    }

    public static void PrintProcessTable(List<LockingProcess> processes)
    {
        Console.ForegroundColor = ConsoleColor.DarkCyan;
        Console.WriteLine("  ┌──────────┬────────────────────────────┬────────────────┐");
        Console.WriteLine("  │   PID    │  Process Name              │  Type          │");
        Console.WriteLine("  ├──────────┼────────────────────────────┼────────────────┤");
        Console.ResetColor();

        foreach (var proc in processes)
        {
            string pidStr = proc.ProcessId.ToString().PadRight(8);
            string nameStr = Truncate(proc.ProcessName, 26).PadRight(26);
            string typeStr = Truncate(proc.ApplicationType, 14).PadRight(14);

            Console.Write("  │ ");
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.Write(pidStr);
            Console.ResetColor();
            Console.Write(" │ ");
            Console.ForegroundColor = ConsoleColor.White;
            Console.Write(nameStr);
            Console.ResetColor();
            Console.Write(" │ ");
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.Write(typeStr);
            Console.ResetColor();
            Console.WriteLine(" │");

            if (!string.IsNullOrEmpty(proc.ExecutablePath))
            {
                string pathStr = Truncate(proc.ExecutablePath, 58);
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.WriteLine($"  │   └─ {pathStr,-59}│");
                Console.ResetColor();
            }
        }

        Console.ForegroundColor = ConsoleColor.DarkCyan;
        Console.WriteLine("  └──────────┴────────────────────────────┴────────────────┘");
        Console.ResetColor();
    }

    private static string Truncate(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        return value.Length <= maxLength ? value : value[..(maxLength - 2)] + "..";
    }
}
