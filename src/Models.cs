using System;
using System.Collections.Generic;
using System.Xml.Serialization;

namespace AppLock
{
    public sealed class LockedApp
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Path { get; set; }
        public bool MatchByName { get; set; }
        public bool Enabled { get; set; }
        public DateTime AddedAtUtc { get; set; }

        public LockedApp Clone()
        {
            LockedApp copy = new LockedApp();
            copy.Id = Id;
            copy.Name = Name;
            copy.Path = Path;
            copy.MatchByName = MatchByName;
            copy.Enabled = Enabled;
            copy.AddedAtUtc = AddedAtUtc;
            return copy;
        }
    }

    [XmlRoot("AppLockConfig")]
    public sealed class AppLockConfig
    {
        public int Version { get; set; }
        public string PasswordSalt { get; set; }
        public string PasswordHash { get; set; }
        public int PasswordIterations { get; set; }
        public bool AutoStart { get; set; }
        public List<LockedApp> LockedApps { get; set; }

        public AppLockConfig()
        {
            Version = 1;
            PasswordSalt = "";
            PasswordHash = "";
            PasswordIterations = 210000;
            LockedApps = new List<LockedApp>();
        }

        [XmlIgnore]
        public bool HasPassword
        {
            get { return !string.IsNullOrEmpty(PasswordHash) && !string.IsNullOrEmpty(PasswordSalt); }
        }

        public AppLockConfig Clone()
        {
            AppLockConfig copy = new AppLockConfig();
            copy.Version = Version;
            copy.PasswordSalt = PasswordSalt;
            copy.PasswordHash = PasswordHash;
            copy.PasswordIterations = PasswordIterations;
            copy.AutoStart = AutoStart;
            copy.LockedApps = new List<LockedApp>();
            if (LockedApps != null)
            {
                foreach (LockedApp app in LockedApps)
                {
                    if (app != null)
                    {
                        copy.LockedApps.Add(app.Clone());
                    }
                }
            }
            return copy;
        }
    }

    public sealed class PendingAppLaunch
    {
        public int ProcessId { get; set; }
        public string Path { get; set; }
        public string Name { get; set; }
        public bool WasSuspended { get; set; }
    }
}
