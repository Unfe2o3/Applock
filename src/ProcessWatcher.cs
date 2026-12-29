using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace AppLock
{
    /// <summary>
    /// Watches for launches of protected executables at a short interval.
    /// Brand-new matching processes are suspended before they can finish
    /// starting, then surfaced to the UI for a password decision.
    /// All process bookkeeping is guarded by a single lock.
    /// </summary>
    public sealed class ProcessWatcher : IDisposable
    {
        private sealed class ProcessRecord
        {
            public int Pid;
            public long StartTicks;
            public string Path;
        }

        private sealed class PendingRecord
        {
            public int Pid;
            public long StartTicks;
            public string Path;
            public string Name;
            public bool WasSuspended;
        }

        private const int PollMilliseconds = 100;

        private readonly ConfigManager _config;
        private readonly object _gate = new object();
        private readonly Dictionary<int, ProcessRecord> _seen = new Dictionary<int, ProcessRecord>();
        private readonly List<PendingRecord> _pending = new List<PendingRecord>();
        private readonly Dictionary<string, HashSet<int>> _unlocked =
            new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
        private readonly ManualResetEvent _stop = new ManualResetEvent(false);
        private readonly int _ownPid = Process.GetCurrentProcess().Id;

        private Thread _thread;
        private volatile bool _running;
        private bool _disposed;

        public ProcessWatcher(ConfigManager config)
        {
            _config = config;
        }

        public int PendingCount
        {
            get
            {
                lock (_gate)
                {
                    return _pending.Count;
                }
            }
        }

        public void Start()
        {
            lock (_gate)
            {
                if (_running || _disposed)
                {
                    return;
                }
                _running = true;
                _thread = new Thread(ScanLoop);
                _thread.IsBackground = true;
                _thread.Name = "AppLock.ProcessWatcher";
                _thread.Start();
            }
        }

        private void ScanLoop()
        {
            while (_running)
            {
                try
                {
                    ScanOnce();
                }
                catch (Exception)
                {
                    // A single failed scan must never stop protection.
                }
                try
                {
                    if (_stop.WaitOne(PollMilliseconds))
                    {
                        break;
                    }
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
            }
        }

        private void ScanOnce()
        {
            lock (_gate)
            {
                if (!_running)
                {
                    return;
                }

                bool hasPassword;
                List<LockedApp> entries = _config.GetEnabledApps(out hasPassword);
                PruneLocked(entries);
                if (!hasPassword || entries.Count == 0)
                {
                    return;
                }

                foreach (LockedApp entry in entries)
                {
                    string processName = Path.GetFileNameWithoutExtension(entry.Path);
                    Process[] candidates;
                    try
                    {
                        candidates = Process.GetProcessesByName(processName);
                    }
                    catch (Exception)
                    {
                        continue;
                    }

                    foreach (Process process in candidates)
                    {
                        using (process)
                        {
                            try
                            {
                                int pid = process.Id;
                                if (pid == _ownPid)
                                {
                                    continue;
                                }

                                long ticks;
                                try
                                {
                                    ticks = process.StartTime.ToUniversalTime().Ticks;
                                }
                                catch (Exception)
                                {
                                    continue;
                                }

                                ProcessRecord existing;
                                if (_seen.TryGetValue(pid, out existing))
                                {
                                    if (existing.StartTicks == ticks)
                                    {
                                        continue;
                                    }
                                    ForgetPidLocked(pid);
                                }

                                string actualPath;
                                try
                                {
                                    actualPath = process.MainModule.FileName;
                                }
                                catch (Exception)
                                {
                                    continue;
                                }
                                if (string.IsNullOrEmpty(actualPath))
                                {
                                    continue;
                                }
                                actualPath = NormalizePath(actualPath);
                                if (!MatchesEntry(entry, actualPath))
                                {
                                    continue;
                                }

                                HashSet<int> authorized;
                                if (_unlocked.TryGetValue(actualPath, out authorized) && authorized.Count > 0)
                                {
                                    _seen[pid] = new ProcessRecord { Pid = pid, StartTicks = ticks, Path = actualPath };
                                    authorized.Add(pid);
                                    continue;
                                }

                                bool alive;
                                try
                                {
                                    alive = !process.HasExited;
                                }
                                catch (Exception)
                                {
                                    alive = false;
                                }
                                if (!alive)
                                {
                                    continue;
                                }

                                int suspendedThreads = NativeMethods.SuspendProcess(process);
                                bool wasSuspended = suspendedThreads > 0;
                                if (!wasSuspended)
                                {
                                    try
                                    {
                                        if (process.HasExited)
                                        {
                                            continue;
                                        }
                                    }
                                    catch (Exception)
                                    {
                                        continue;
                                    }
                                }

                                _seen[pid] = new ProcessRecord { Pid = pid, StartTicks = ticks, Path = actualPath };
                                _pending.Add(new PendingRecord
                                {
                                    Pid = pid,
                                    StartTicks = ticks,
                                    Path = actualPath,
                                    Name = entry.Name,
                                    WasSuspended = wasSuspended
                                });
                            }
                            catch (Exception)
                            {
                                // Ignore processes that exit or deny inspection.
                            }
                        }
                    }
                }
            }
        }

        private void PruneLocked(List<LockedApp> entries)
        {
            List<int> dead = new List<int>();
            foreach (KeyValuePair<int, ProcessRecord> pair in _seen)
            {
                if (!IsAlive(pair.Key, pair.Value.StartTicks))
                {
                    dead.Add(pair.Key);
                }
            }
            foreach (int pid in dead)
            {
                ForgetPidLocked(pid);
            }

            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                PendingRecord pending = _pending[i];
                bool alive = IsAlive(pending.Pid, pending.StartTicks);
                if (!alive || !IsPathProtected(pending.Path, entries))
                {
                    if (alive && !IsPathProtected(pending.Path, entries))
                    {
                        ResumeProcessById(pending.Pid, pending.StartTicks);
                    }
                    _pending.RemoveAt(i);
                    _seen.Remove(pending.Pid);
                }
            }

            List<string> unlockedKeys = new List<string>(_unlocked.Keys);
            foreach (string path in unlockedKeys)
            {
                HashSet<int> pids = _unlocked[path];
                if (!IsPathProtected(path, entries))
                {
                    _unlocked.Remove(path);
                    continue;
                }
                List<int> deadAuthorized = new List<int>();
                foreach (int pid in pids)
                {
                    ProcessRecord record;
                    if (!_seen.TryGetValue(pid, out record) || !IsAlive(pid, record.StartTicks))
                    {
                        deadAuthorized.Add(pid);
                    }
                }
                foreach (int pid in deadAuthorized)
                {
                    pids.Remove(pid);
                }
                if (pids.Count == 0)
                {
                    _unlocked.Remove(path);
                }
            }
        }

        private void ForgetPidLocked(int pid)
        {
            _seen.Remove(pid);
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                if (_pending[i].Pid == pid)
                {
                    _pending.RemoveAt(i);
                }
            }
            List<string> emptyKeys = new List<string>();
            foreach (KeyValuePair<string, HashSet<int>> pair in _unlocked)
            {
                pair.Value.Remove(pid);
                if (pair.Value.Count == 0)
                {
                    emptyKeys.Add(pair.Key);
                }
            }
            foreach (string key in emptyKeys)
            {
                _unlocked.Remove(key);
            }
        }

        public bool TryPeekPending(out PendingAppLaunch launch)
        {
            lock (_gate)
            {
                if (_pending.Count > 0)
                {
                    PendingRecord record = _pending[0];
                    launch = new PendingAppLaunch
                    {
                        ProcessId = record.Pid,
                        Path = record.Path,
                        Name = record.Name,
                        WasSuspended = record.WasSuspended
                    };
                    return true;
                }
            }
            launch = null;
            return false;
        }

        /// <summary>
        /// Called after a correct password. Every waiting instance of this
        /// executable is resumed and the executable stays unlocked until all
        /// of its currently running instances have exited.
        /// </summary>
        public void ApprovePath(string path)
        {
            path = NormalizePath(path);
            lock (_gate)
            {
                HashSet<int> authorized;
                if (!_unlocked.TryGetValue(path, out authorized))
                {
                    authorized = new HashSet<int>();
                    _unlocked[path] = authorized;
                }

                for (int i = _pending.Count - 1; i >= 0; i--)
                {
                    PendingRecord pending = _pending[i];
                    if (!string.Equals(pending.Path, path, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    Process process = TryOpenAlive(pending.Pid, pending.StartTicks);
                    if (process != null)
                    {
                        using (process)
                        {
                            NativeMethods.ResumeProcess(process);
                            authorized.Add(pending.Pid);
                            _seen[pending.Pid] = new ProcessRecord
                            {
                                Pid = pending.Pid,
                                StartTicks = pending.StartTicks,
                                Path = pending.Path
                            };
                        }
                    }
                    else
                    {
                        _seen.Remove(pending.Pid);
                    }
                    _pending.RemoveAt(i);
                }

                if (authorized.Count == 0)
                {
                    _unlocked.Remove(path);
                }
            }
        }

        /// <summary>
        /// Called after a wrong password, cancellation or prompt dismissal.
        /// Every waiting instance of this executable is terminated.
        /// </summary>
        public void DenyPath(string path)
        {
            path = NormalizePath(path);
            lock (_gate)
            {
                for (int i = _pending.Count - 1; i >= 0; i--)
                {
                    PendingRecord pending = _pending[i];
                    if (!string.Equals(pending.Path, path, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    Process process = TryOpenAlive(pending.Pid, pending.StartTicks);
                    bool terminated = false;
                    if (process != null)
                    {
                        using (process)
                        {
                            try
                            {
                                process.Kill();
                                terminated = true;
                            }
                            catch (Exception)
                            {
                                // The process may already be gone or be protected.
                            }
                        }
                    }
                    if (!terminated && !IsAlive(pending.Pid, pending.StartTicks))
                    {
                        _seen.Remove(pending.Pid);
                    }
                    _pending.RemoveAt(i);
                }
                HashSet<int> authorized;
                if (_unlocked.TryGetValue(path, out authorized) && authorized.Count == 0)
                {
                    _unlocked.Remove(path);
                }
            }
        }

        /// <summary>
        /// Runs a config mutation while the watcher is paused so newly added
        /// entries can be baselined atomically.
        /// </summary>
        public void RunWithScanPaused(Action action)
        {
            lock (_gate)
            {
                action();
            }
        }

        /// <summary>
        /// Treats currently running instances of an executable as already
        /// authorized. Used when an app is added or enabled, so a running
        /// instance is not frozen at the moment it is added to the list.
        /// </summary>
        public void BaselineCurrentProcesses(string path)
        {
            path = NormalizePath(path);
            string processName = Path.GetFileNameWithoutExtension(path);
            lock (_gate)
            {
                Process[] candidates;
                try
                {
                    candidates = Process.GetProcessesByName(processName);
                }
                catch (Exception)
                {
                    return;
                }
                foreach (Process process in candidates)
                {
                    using (process)
                    {
                        try
                        {
                            int pid = process.Id;
                            if (pid == _ownPid)
                            {
                                continue;
                            }
                            string actualPath = NormalizePath(process.MainModule.FileName);
                            if (!string.Equals(actualPath, path, StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }
                            long ticks = process.StartTime.ToUniversalTime().Ticks;
                            _seen[pid] = new ProcessRecord { Pid = pid, StartTicks = ticks, Path = actualPath };
                            HashSet<int> authorized;
                            if (!_unlocked.TryGetValue(actualPath, out authorized))
                            {
                                authorized = new HashSet<int>();
                                _unlocked[actualPath] = authorized;
                            }
                            authorized.Add(pid);
                        }
                        catch (Exception)
                        {
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Releases pending and authorized instances matching an entry that
        /// has just been removed or disabled. Instances still covered by
        /// another enabled entry remain protected.
        /// </summary>
        public void ReleaseForEntry(LockedApp entry)
        {
            if (entry == null)
            {
                return;
            }
            lock (_gate)
            {
                bool hasPassword;
                List<LockedApp> remaining = _config.GetEnabledApps(out hasPassword);

                for (int i = _pending.Count - 1; i >= 0; i--)
                {
                    PendingRecord pending = _pending[i];
                    if (!MatchesEntry(entry, pending.Path) || IsPathProtected(pending.Path, remaining))
                    {
                        continue;
                    }
                    ResumeProcessById(pending.Pid, pending.StartTicks);
                    _pending.RemoveAt(i);
                    _seen.Remove(pending.Pid);
                }

                List<string> keys = new List<string>(_unlocked.Keys);
                foreach (string path in keys)
                {
                    if (!MatchesEntry(entry, path) || IsPathProtected(path, remaining))
                    {
                        continue;
                    }
                    _unlocked.Remove(path);
                    List<int> seenToRemove = new List<int>();
                    foreach (KeyValuePair<int, ProcessRecord> pair in _seen)
                    {
                        if (string.Equals(pair.Value.Path, path, StringComparison.OrdinalIgnoreCase))
                        {
                            seenToRemove.Add(pair.Key);
                        }
                    }
                    foreach (int pid in seenToRemove)
                    {
                        _seen.Remove(pid);
                    }
                }
            }
        }

        private static bool MatchesEntry(LockedApp entry, string actualPath)
        {
            if (entry.MatchByName)
            {
                return string.Equals(Path.GetFileName(entry.Path), Path.GetFileName(actualPath), StringComparison.OrdinalIgnoreCase);
            }
            return string.Equals(NormalizePath(entry.Path), actualPath, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsPathProtected(string actualPath, List<LockedApp> entries)
        {
            foreach (LockedApp entry in entries)
            {
                if (MatchesEntry(entry, actualPath))
                {
                    return true;
                }
            }
            return false;
        }

        private static string NormalizePath(string path)
        {
            try
            {
                return Path.GetFullPath(path.Trim());
            }
            catch (Exception)
            {
                return path;
            }
        }

        private static bool IsAlive(int pid, long startTicks)
        {
            Process process = TryOpenAlive(pid, startTicks);
            if (process == null)
            {
                return false;
            }
            process.Dispose();
            return true;
        }

        private static Process TryOpenAlive(int pid, long startTicks)
        {
            try
            {
                Process process = Process.GetProcessById(pid);
                if (process.HasExited)
                {
                    process.Dispose();
                    return null;
                }
                long actual = process.StartTime.ToUniversalTime().Ticks;
                if (actual != startTicks)
                {
                    process.Dispose();
                    return null;
                }
                return process;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void ResumeProcessById(int pid, long startTicks)
        {
            Process process = TryOpenAlive(pid, startTicks);
            if (process == null)
            {
                return;
            }
            using (process)
            {
                NativeMethods.ResumeProcess(process);
            }
        }

        /// <summary>
        /// Stops watching. Any process still waiting for a password decision is
        /// resumed so a closed AppLock never leaves a program frozen.
        /// </summary>
        public void Shutdown()
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }
                _running = false;
                _disposed = true;
                _stop.Set();
            }

            Thread thread = _thread;
            if (thread != null && thread != Thread.CurrentThread && thread.IsAlive)
            {
                thread.Join(1500);
            }

            lock (_gate)
            {
                for (int i = _pending.Count - 1; i >= 0; i--)
                {
                    PendingRecord pending = _pending[i];
                    ResumeProcessById(pending.Pid, pending.StartTicks);
                    _seen.Remove(pending.Pid);
                }
                _pending.Clear();
                _unlocked.Clear();
            }
            if (thread == null || !thread.IsAlive)
            {
                _stop.Dispose();
            }
        }

        public void Dispose()
        {
            Shutdown();
        }
    }
}
