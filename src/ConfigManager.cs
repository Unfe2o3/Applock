using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Serialization;

namespace AppLock
{
    public sealed class ConfigManager
    {
        private const int DefaultIterations = 210000;
        private const int SaltSize = 16;
        private const int HashSize = 32;

        private readonly object _sync = new object();
        private readonly string _directory;
        private readonly string _configPath;
        private readonly XmlSerializer _serializer = new XmlSerializer(typeof(AppLockConfig));
        private AppLockConfig _config;

        public bool RecoveredFromCorruption { get; private set; }
        public string ConfigPath { get { return _configPath; } }
        public string DataDirectory { get { return _directory; } }

        public ConfigManager()
            : this(ResolveDefaultDirectory(), true)
        {
        }

        /// <summary>
        /// Explicit base directory. Data is stored in <baseDirectory>\AppLock.
        /// Used by tests and the optional APPLOCK_DATA_DIR override.
        /// </summary>
        public ConfigManager(string baseDirectory)
            : this(ResolveExplicitDirectory(baseDirectory), true)
        {
        }

        private ConfigManager(string dataDirectory, bool exactDirectory)
        {
            _directory = dataDirectory;
            _configPath = Path.Combine(_directory, "config.xml");
            Directory.CreateDirectory(_directory);
            _config = LoadOrCreate();
        }

        private static string ResolveExplicitDirectory(string baseDirectory)
        {
            if (string.IsNullOrEmpty(baseDirectory))
            {
                baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            }
            return Path.Combine(baseDirectory, "AppLock");
        }

        /// <summary>
        /// Chooses a writable configuration directory. Normally this is
        /// %LOCALAPPDATA%\AppLock. Some locked-down machines deny programs
        /// write access to AppData; then the newest readable existing config
        /// is migrated to the first writable location, falling back to
        /// <exe folder>\AppLock and finally %TEMP%\AppLock.
        /// </summary>
        private static string ResolveDefaultDirectory()
        {
            List<string> candidates = BuildCandidateDirectories();
            if (candidates.Count == 0)
            {
                throw new InvalidOperationException("找不到可用的配置目录。");
            }

            string overrideDirectory = Environment.GetEnvironmentVariable("APPLOCK_DATA_DIR");
            if (!string.IsNullOrWhiteSpace(overrideDirectory))
            {
                if (!IsDirectoryWritable(candidates[0]))
                {
                    throw new InvalidOperationException("APPLOCK_DATA_DIR 指定的配置目录不可写：\n" + candidates[0]);
                }
                return candidates[0];
            }

            List<KeyValuePair<string, DateTime>> existing = new List<KeyValuePair<string, DateTime>>();
            foreach (string directory in candidates)
            {
                string configFile = Path.Combine(directory, "config.xml");
                try
                {
                    if (File.Exists(configFile))
                    {
                        existing.Add(new KeyValuePair<string, DateTime>(directory, File.GetLastWriteTimeUtc(configFile)));
                    }
                }
                catch (Exception)
                {
                }
            }
            existing.Sort(delegate(KeyValuePair<string, DateTime> left, KeyValuePair<string, DateTime> right)
            {
                return right.Value.CompareTo(left.Value);
            });

            if (existing.Count > 0)
            {
                string newestDirectory = existing[0].Key;
                if (IsDirectoryWritable(newestDirectory))
                {
                    return newestDirectory;
                }

                // The newest config exists but its folder is read-only for
                // this process. Preserve it by copying it to a writable place.
                string fallback = FirstWritableDirectory(candidates);
                if (fallback == null)
                {
                    throw BuildNoWritableDirectoryException(candidates);
                }
                TryCopyConfig(Path.Combine(newestDirectory, "config.xml"), Path.Combine(fallback, "config.xml"));
                return fallback;
            }

            string writable = FirstWritableDirectory(candidates);
            if (writable == null)
            {
                throw BuildNoWritableDirectoryException(candidates);
            }
            return writable;
        }

        private static List<string> BuildCandidateDirectories()
        {
            List<string> candidates = new List<string>();
            string overrideDirectory = Environment.GetEnvironmentVariable("APPLOCK_DATA_DIR");
            if (!string.IsNullOrWhiteSpace(overrideDirectory))
            {
                AddCandidate(candidates, Path.Combine(overrideDirectory, "AppLock"));
                return candidates;
            }

            AddUnderBase(candidates, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AppLock");
            AddUnderBase(candidates, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AppLock");
            AddUnderBase(candidates, AppDomain.CurrentDomain.BaseDirectory, "AppLock");
            AddUnderBase(candidates, Path.GetTempPath(), "AppLock");
            return candidates;
        }

        private static void AddUnderBase(List<string> candidates, string baseDirectory, string leaf)
        {
            if (string.IsNullOrWhiteSpace(baseDirectory))
            {
                return;
            }
            AddCandidate(candidates, Path.Combine(baseDirectory, leaf));
        }

        private static void AddCandidate(List<string> candidates, string directory)
        {
            try
            {
                string fullPath = Path.GetFullPath(directory);
                foreach (string existing in candidates)
                {
                    if (string.Equals(existing, fullPath, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }
                }
                candidates.Add(fullPath);
            }
            catch (Exception)
            {
            }
        }

        private static string FirstWritableDirectory(List<string> candidates)
        {
            foreach (string directory in candidates)
            {
                if (IsDirectoryWritable(directory))
                {
                    return directory;
                }
            }
            return null;
        }

        private static bool IsDirectoryWritable(string directory)
        {
            string probeFile = null;
            try
            {
                Directory.CreateDirectory(directory);
                probeFile = Path.Combine(directory, ".write-test-" + Guid.NewGuid().ToString("N") + ".tmp");
                using (FileStream stream = new FileStream(probeFile, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.WriteByte(0x41);
                    stream.Flush();
                }
                File.Delete(probeFile);
                return true;
            }
            catch (Exception)
            {
                try
                {
                    if (probeFile != null && File.Exists(probeFile))
                    {
                        File.Delete(probeFile);
                    }
                }
                catch (Exception)
                {
                }
                return false;
            }
        }

        private static void TryCopyConfig(string sourceFile, string targetFile)
        {
            try
            {
                File.Copy(sourceFile, targetFile, true);
            }
            catch (Exception)
            {
                // If migration fails, the chosen directory still starts with
                // an empty config instead of preventing startup.
            }
        }

        private static InvalidOperationException BuildNoWritableDirectoryException(List<string> candidates)
        {
            string message = "无法创建或写入配置目录。已尝试：\n";
            foreach (string directory in candidates)
            {
                message += "· " + directory + "\n";
            }
            message += "请把 AppLock.exe 放到可写目录（例如桌面上的独立文件夹）后重试，或设置环境变量 APPLOCK_DATA_DIR 指向一个可写目录。";
            return new InvalidOperationException(message);
        }

        private AppLockConfig LoadOrCreate()
        {
            if (!File.Exists(_configPath))
            {
                return new AppLockConfig();
            }

            try
            {
                using (FileStream stream = new FileStream(_configPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (XmlReader reader = XmlReader.Create(stream))
                {
                    AppLockConfig loaded = (AppLockConfig)_serializer.Deserialize(reader);
                    Normalize(loaded);
                    return loaded;
                }
            }
            catch (Exception)
            {
                try
                {
                    string backup = _configPath + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    File.Move(_configPath, backup);
                    RecoveredFromCorruption = true;
                }
                catch (Exception)
                {
                }
                return new AppLockConfig();
            }
        }

        private static void Normalize(AppLockConfig config)
        {
            if (config.LockedApps == null)
            {
                config.LockedApps = new List<LockedApp>();
            }
            if (config.PasswordIterations < 10000)
            {
                config.PasswordIterations = DefaultIterations;
            }
            if (config.Version < 1)
            {
                config.Version = 1;
            }

            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            List<LockedApp> clean = new List<LockedApp>();
            foreach (LockedApp app in config.LockedApps)
            {
                if (app == null || string.IsNullOrWhiteSpace(app.Path))
                {
                    continue;
                }
                try
                {
                    app.Path = Path.GetFullPath(app.Path.Trim());
                }
                catch (Exception)
                {
                    continue;
                }
                if (seen.ContainsKey(app.Path))
                {
                    continue;
                }
                seen[app.Path] = true;
                if (string.IsNullOrEmpty(app.Id))
                {
                    app.Id = Guid.NewGuid().ToString("N");
                }
                if (string.IsNullOrWhiteSpace(app.Name))
                {
                    app.Name = Path.GetFileNameWithoutExtension(app.Path);
                }
                if (app.AddedAtUtc == default(DateTime))
                {
                    app.AddedAtUtc = DateTime.UtcNow;
                }
                if (!config.HasPassword)
                {
                    app.Enabled = false;
                }
                clean.Add(app);
            }
            config.LockedApps = clean;
        }

        public bool HasPassword
        {
            get
            {
                lock (_sync)
                {
                    return _config.HasPassword;
                }
            }
        }

        public AppLockConfig GetSnapshot()
        {
            lock (_sync)
            {
                return _config.Clone();
            }
        }

        public List<LockedApp> GetEnabledApps(out bool hasPassword)
        {
            lock (_sync)
            {
                hasPassword = _config.HasPassword;
                List<LockedApp> list = new List<LockedApp>();
                if (!hasPassword)
                {
                    return list;
                }
                foreach (LockedApp app in _config.LockedApps)
                {
                    if (app.Enabled)
                    {
                        list.Add(app.Clone());
                    }
                }
                return list;
            }
        }

        public void SetPassword(string password)
        {
            if (string.IsNullOrEmpty(password) || password.Length < 4)
            {
                throw new ArgumentException("主密码至少需要 4 个字符。");
            }
            if (password.Length > 64)
            {
                throw new ArgumentException("主密码不能超过 64 个字符。");
            }

            byte[] salt = new byte[SaltSize];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(salt);
            }

            byte[] hash;
            using (Rfc2898DeriveBytes kdf = new Rfc2898DeriveBytes(password, salt, DefaultIterations, HashAlgorithmName.SHA256))
            {
                hash = kdf.GetBytes(HashSize);
            }

            Mutate(delegate(AppLockConfig cfg)
            {
                cfg.PasswordIterations = DefaultIterations;
                cfg.PasswordSalt = Convert.ToBase64String(salt);
                cfg.PasswordHash = Convert.ToBase64String(hash);
                cfg.LockedApps = cfg.LockedApps ?? new List<LockedApp>();
            });
        }

        public bool VerifyPassword(string password)
        {
            string saltText;
            string hashText;
            int iterations;
            lock (_sync)
            {
                if (!_config.HasPassword)
                {
                    return false;
                }
                saltText = _config.PasswordSalt;
                hashText = _config.PasswordHash;
                iterations = _config.PasswordIterations;
            }

            try
            {
                byte[] salt = Convert.FromBase64String(saltText);
                byte[] expected = Convert.FromBase64String(hashText);
                if (salt.Length < 8 || expected.Length < 16 || iterations < 10000)
                {
                    return false;
                }
                byte[] actual;
                using (Rfc2898DeriveBytes kdf = new Rfc2898DeriveBytes(password ?? "", salt, iterations, HashAlgorithmName.SHA256))
                {
                    actual = kdf.GetBytes(expected.Length);
                }
                return FixedTimeEquals(actual, expected);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool FixedTimeEquals(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }
            int difference = 0;
            for (int i = 0; i < left.Length; i++)
            {
                difference |= left[i] ^ right[i];
            }
            return difference == 0;
        }

        public void AddApps(IList<LockedApp> apps)
        {
            if (apps == null || apps.Count == 0)
            {
                return;
            }
            Mutate(delegate(AppLockConfig cfg)
            {
                foreach (LockedApp app in apps)
                {
                    LockedApp copy = app.Clone();
                    copy.Path = System.IO.Path.GetFullPath(copy.Path);
                    bool duplicate = false;
                    foreach (LockedApp existing in cfg.LockedApps)
                    {
                        if (string.Equals(existing.Path, copy.Path, StringComparison.OrdinalIgnoreCase))
                        {
                            duplicate = true;
                            break;
                        }
                    }
                    if (!duplicate)
                    {
                        if (string.IsNullOrEmpty(copy.Id))
                        {
                            copy.Id = Guid.NewGuid().ToString("N");
                        }
                        copy.Enabled = true;
                        cfg.LockedApps.Add(copy);
                    }
                }
            });
        }

        public void RemoveApp(string id)
        {
            Mutate(delegate(AppLockConfig cfg)
            {
                for (int i = cfg.LockedApps.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(cfg.LockedApps[i].Id, id, StringComparison.Ordinal))
                    {
                        cfg.LockedApps.RemoveAt(i);
                    }
                }
            });
        }

        public void SetAppEnabled(string id, bool enabled)
        {
            Mutate(delegate(AppLockConfig cfg)
            {
                foreach (LockedApp app in cfg.LockedApps)
                {
                    if (string.Equals(app.Id, id, StringComparison.Ordinal))
                    {
                        if (enabled && !cfg.HasPassword)
                        {
                            throw new InvalidOperationException("请先设置主密码。");
                        }
                        app.Enabled = enabled;
                    }
                }
            });
        }

        public void SetAutoStart(bool enabled)
        {
            Mutate(delegate(AppLockConfig cfg)
            {
                cfg.AutoStart = enabled;
            });
        }

        private void Mutate(Action<AppLockConfig> change)
        {
            lock (_sync)
            {
                AppLockConfig working = _config.Clone();
                change(working);
                Normalize(working);
                SaveLocked(working);
                _config = working;
            }
        }

        private void SaveLocked(AppLockConfig config)
        {
            string temp = _configPath + ".tmp";
            try
            {
                XmlWriterSettings settings = new XmlWriterSettings();
                settings.Indent = true;
                settings.IndentChars = "  ";
                settings.Encoding = new System.Text.UTF8Encoding(false);
                settings.NewLineChars = Environment.NewLine;

                using (FileStream stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                using (XmlWriter writer = XmlWriter.Create(stream, settings))
                {
                    _serializer.Serialize(writer, config);
                    writer.Flush();
                    stream.Flush(true);
                }

                if (File.Exists(_configPath))
                {
                    try
                    {
                        File.Replace(temp, _configPath, null);
                    }
                    catch (Exception)
                    {
                        File.Copy(temp, _configPath, true);
                        File.Delete(temp);
                    }
                }
                else
                {
                    File.Move(temp, _configPath);
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(temp))
                    {
                        File.Delete(temp);
                    }
                }
                catch (Exception)
                {
                }
            }
        }
    }
}
