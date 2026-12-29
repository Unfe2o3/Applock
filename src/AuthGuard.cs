using System;

namespace AppLock
{
    public enum AuthOutcome
    {
        Success,
        WrongPassword,
        LockedOut
    }

    /// <summary>
    /// Central password attempt tracker. Failed attempts are shared by the
    /// startup prompt, tray unlock prompt and locked-application prompts.
    /// </summary>
    public sealed class AuthGuard
    {
        public const int MaxAttempts = 5;
        public const int LockoutSeconds = 30;

        private readonly ConfigManager _config;
        private int _failedAttempts;
        private DateTime _lockoutUntilUtc = DateTime.MinValue;

        public AuthGuard(ConfigManager config)
        {
            _config = config;
        }

        public int FailedAttempts { get { return _failedAttempts; } }
        public int AttemptsRemaining { get { return Math.Max(0, MaxAttempts - _failedAttempts); } }

        public bool IsLockedOut
        {
            get { return RemainingLockout > TimeSpan.Zero; }
        }

        public TimeSpan RemainingLockout
        {
            get
            {
                TimeSpan remaining = _lockoutUntilUtc - DateTime.UtcNow;
                if (remaining < TimeSpan.Zero)
                {
                    if (_lockoutUntilUtc != DateTime.MinValue)
                    {
                        _lockoutUntilUtc = DateTime.MinValue;
                        _failedAttempts = 0;
                    }
                    return TimeSpan.Zero;
                }
                return remaining;
            }
        }

        public AuthOutcome Verify(string password)
        {
            if (IsLockedOut)
            {
                return AuthOutcome.LockedOut;
            }

            if (_config.VerifyPassword(password))
            {
                _failedAttempts = 0;
                _lockoutUntilUtc = DateTime.MinValue;
                return AuthOutcome.Success;
            }

            _failedAttempts++;
            if (_failedAttempts >= MaxAttempts)
            {
                _failedAttempts = 0;
                _lockoutUntilUtc = DateTime.UtcNow.AddSeconds(LockoutSeconds);
                return AuthOutcome.LockedOut;
            }
            return AuthOutcome.WrongPassword;
        }
    }
}
