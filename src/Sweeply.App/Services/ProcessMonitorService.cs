using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Sweeply.App.Helpers;
using Sweeply.App.Models;

namespace Sweeply.App.Services
{
    public class ProcessMonitorService
    {
        private static readonly HashSet<string> ProtectedNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "system", "idle", "registry", "memory compression", "memcompression", "smss", "csrss", "wininit",
            "winlogon", "services", "lsass", "lsaiso", "svchost", "dwm", "fontdrvhost", "sihost", "taskhostw",
            "ctfmon", "explorer", "startmenuexperiencehost", "shellexperiencehost", "searchhost", "runtimebroker",
            "textinputhost", "securityhealthservice", "securityhealthsystray", "msmpeng", "nissrv", "wudfhost",
            "spoolsv", "audiodg", "conhost", "dllhost", "lockapp", "logonui", "userinit", "wmiprvse", "sweeply"
        };

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private class MEMORYSTATUSEX
        {
            public uint dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        public static bool IsProtectedName(string processName)
        {
            return ProtectedNames.Contains((processName ?? string.Empty).Replace(".exe", string.Empty, StringComparison.OrdinalIgnoreCase));
        }

        public SystemMemoryInfo GetMemoryInfo()
        {
            var info = new MEMORYSTATUSEX();
            if (!GlobalMemoryStatusEx(info))
                return new SystemMemoryInfo();
            return new SystemMemoryInfo
            {
                TotalBytes = (long)info.ullTotalPhys,
                AvailableBytes = (long)info.ullAvailPhys
            };
        }

        public async Task<List<ProcessInfoItem>> GetTopProcessesAsync(int top, CancellationToken token)
        {
            return await Task.Run(async () =>
            {
                int mySession = Process.GetCurrentProcess().SessionId;
                var first = new Dictionary<int, (TimeSpan Cpu, Process Proc)>();

                foreach (var p in Process.GetProcesses())
                {
                    try
                    {
                        if (p.Id == 0 || p.Id == 4) { p.Dispose(); continue; }
                        first[p.Id] = (SafeCpu(p), p);
                    }
                    catch { p.Dispose(); }
                }

                var sw = Stopwatch.StartNew();
                await Task.Delay(700, token);
                double elapsedMs = Math.Max(1, sw.Elapsed.TotalMilliseconds);

                var list = new List<ProcessInfoItem>();
                int cores = Environment.ProcessorCount;
                int myPid = Environment.ProcessId;

                foreach (var kv in first)
                {
                    var p = kv.Value.Proc;
                    try
                    {
                        p.Refresh();
                        if (p.HasExited) continue;

                        double cpu = 0;
                        TimeSpan now = SafeCpu(p);
                        if (now > kv.Value.Cpu)
                            cpu = (now - kv.Value.Cpu).TotalMilliseconds / elapsedMs / cores * 100.0;

                        string title = string.Empty;
                        try { title = p.MainWindowTitle ?? string.Empty; } catch { }

                        DateTime start = DateTime.MinValue;
                        try { start = p.StartTime.ToUniversalTime(); } catch { }

                        bool prot = IsProtectedName(p.ProcessName) || p.Id == myPid || p.SessionId != mySession;
                        string status = p.Id == myPid ? "Ten program"
                            : p.SessionId != mySession ? "Systemowy (sesja 0)"
                            : IsProtectedName(p.ProcessName) ? "Chroniony"
                            : string.Empty;

                        long mem = p.WorkingSet64;
                        list.Add(new ProcessInfoItem
                        {
                            Pid = p.Id,
                            Name = p.ProcessName,
                            WindowTitle = title,
                            MemoryBytes = mem,
                            FormattedMemory = FormatHelper.FormatBytes(mem),
                            CpuPercent = cpu,
                            CpuText = $"{cpu:0.0}%",
                            IsProtected = prot,
                            StatusText = status,
                            StartTimeUtc = start
                        });
                    }
                    catch { }
                    finally
                    {
                        p.Dispose();
                    }
                }

                token.ThrowIfCancellationRequested();
                return list.OrderByDescending(x => x.MemoryBytes).Take(Math.Max(1, top)).ToList();
            }, token);
        }

        private static TimeSpan SafeCpu(Process p)
        {
            try { return p.TotalProcessorTime; }
            catch { return TimeSpan.Zero; }
        }

        public async Task<(bool Success, string Message)> CloseProcessAsync(ProcessInfoItem item)
        {
            if (item == null)
                return (false, "Nie wybrano procesu.");

            if (item.IsProtected || IsProtectedName(item.Name))
                return (false, $"Proces '{item.Name}' jest chroniony i nie może byc zamknięty z poziomu programu.");

            return await Task.Run(async () =>
            {
                Process? proc = null;
                try
                {
                    proc = Process.GetProcessById(item.Pid);

                    if (proc.ProcessName != item.Name)
                        return (false, $"PID {item.Pid} należy teraz do innego procesu. Odśwież listę.");

                    try
                    {
                        if (item.StartTimeUtc != DateTime.MinValue && Math.Abs((proc.StartTime.ToUniversalTime() - item.StartTimeUtc).TotalSeconds) > 2)
                            return (false, $"PID {item.Pid} został ponownie użyty przez inny proces. Odśwież listę.");
                    }
                    catch { }

                    if (proc.SessionId != Process.GetCurrentProcess().SessionId || proc.SessionId == 0)
                        return (false, "Proces systemowy lub z innej sesji - pominięto.");

                    bool hasWindow = false;
                    try { hasWindow = proc.MainWindowHandle != IntPtr.Zero; } catch { }

                    if (hasWindow)
                    {
                        try { proc.CloseMainWindow(); } catch { }
                        if (await WaitExitAsync(proc, 3000))
                            return (true, $"Zamknięto '{item.Name}' (PID {item.Pid}).");
                    }

                    proc.Kill(false);
                    if (await WaitExitAsync(proc, 4000))
                        return (true, $"Zakończono '{item.Name}' (PID {item.Pid}).");

                    return (false, $"Proces '{item.Name}' nie zakończył się w wyznaczonym czasie.");
                }
                catch (ArgumentException)
                {
                    return (true, $"Proces '{item.Name}' juz nie działa.");
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    return (false, $"Brak uprawnien do zamknięcia '{item.Name}': {ex.Message}");
                }
                catch (InvalidOperationException)
                {
                    return (true, $"Proces '{item.Name}' juz nie działa.");
                }
                catch (Exception ex)
                {
                    return (false, $"Nie udało się zamknąć '{item.Name}': {ex.Message}");
                }
                finally
                {
                    proc?.Dispose();
                }
            });
        }

        private static async Task<bool> WaitExitAsync(Process proc, int timeoutMs)
        {
            try
            {
                using var cts = new CancellationTokenSource(timeoutMs);
                await proc.WaitForExitAsync(cts.Token);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch
            {
                return proc.HasExited;
            }
        }
    }
}
