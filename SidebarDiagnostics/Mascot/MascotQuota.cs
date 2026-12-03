using System;
using System.Collections.Generic;
using System.Linq;
using SidebarDiagnostics.Monitoring;

namespace SidebarDiagnostics.Mascot
{
    // The three providers the mascot shows, in display order. The ids are the
    // UsageRegistry ids, so the mascot reads exactly what the sidebar collected.
    public static class MascotProviders
    {
        public const string Codex = "AIUsage_Codex";
        public const string Claude = "AIUsage_Claude";
        public const string Agy = "AIUsage_Agy";

        public static readonly IReadOnlyList<KeyValuePair<string, string>> All = new[]
        {
            new KeyValuePair<string, string>(Codex, "Codex"),
            new KeyValuePair<string, string>(Claude, "Claude Code"),
            new KeyValuePair<string, string>(Agy, "Gemini (agy)")
        };
    }

    // What the mascot needs to know about one provider at one moment. Built from a
    // UsageSnapshot (real data) or by the demo source; never carries credentials.
    public sealed class MascotProviderData
    {
        // false = the provider is not ticked in Settings > AI CLI Usage: it is never polled
        public bool Enabled { get; set; }

        // a poll is running right now
        public bool Fetching { get; set; }

        // a poll has completed at least once (or the disk cache seeded a value)
        public bool HasAttempt { get; set; }

        public UsageStatus Status { get; set; }

        public IReadOnlyList<UsageWindow> Windows { get; set; } = Array.Empty<UsageWindow>();

        // time of the reading the windows come from
        public DateTimeOffset? LastGoodAt { get; set; }
    }

    // Read side of the existing SideMon collection. The mascot never fetches by
    // itself: PollIfDue only asks the shared UsageRegistry, whose per-provider gate
    // (5-minute floor, back-off, Retry-After, one fetch in flight) is the same one
    // the sidebar uses, so both views together still make one query per interval.
    public interface IMascotQuotaSource
    {
        bool IsDemo { get; }

        MascotProviderData Get(string providerId);

        void PollIfDue(string providerId);
    }

    public sealed class RegistryQuotaSource : IMascotQuotaSource
    {
        public bool IsDemo => false;

        public MascotProviderData Get(string providerId)
        {
            bool _enabled = IsEnabled(providerId, out _);
            UsageSnapshot _s = UsageRegistry.GetSnapshot(providerId);

            return new MascotProviderData()
            {
                Enabled = _enabled,
                Fetching = _enabled && UsageRegistry.IsFetching(providerId),
                HasAttempt = _s.HasAttempt || _s.Status == UsageStatus.Cached,
                Status = _s.Status,
                Windows = _s.Windows ?? Array.Empty<UsageWindow>(),
                LastGoodAt = _s.LastGoodAt
            };
        }

        public void PollIfDue(string providerId)
        {
            // only providers the user enabled are ever polled, exactly like the sidebar
            if (!IsEnabled(providerId, out HardwareConfig _config))
            {
                return;
            }

            IUsageProvider _provider = UsageRegistry.Find(providerId);
            if (_provider == null)
            {
                return;
            }

            // same custom path the sidebar pushes (no-op when unchanged)
            UsageRegistry.SetCustomPath(providerId, _config.CustomPath);
            UsageRegistry.PollIfDue(_provider);
        }

        private static bool IsEnabled(string providerId, out HardwareConfig config)
        {
            config = null;
            MonitorConfig[] _monitors = Framework.Settings.Instance.MonitorConfig;
            MonitorConfig _usage = _monitors?.FirstOrDefault(m => m != null && m.Type == MonitorType.AIUsage);

            if (_usage == null || !_usage.Enabled || _usage.Hardware == null)
            {
                return false;
            }

            config = _usage.Hardware.FirstOrDefault(h => h != null && string.Equals(h.ID, providerId, StringComparison.Ordinal));
            return config != null && config.Enabled;
        }
    }

    // Fictitious data for step 1 of the validation: different quotas, an alert, a
    // stale reading and missing data. Cycles through scenarios so every pose shows up.
    public sealed class DemoQuotaSource : IMascotQuotaSource
    {
        private readonly DateTimeOffset _start = DateTimeOffset.Now;

        public bool IsDemo => true;

        public int Scenario => (int)((DateTimeOffset.Now - _start).TotalSeconds / 8) % 4;

        public void PollIfDue(string providerId) { }

        public MascotProviderData Get(string providerId)
        {
            DateTimeOffset _now = DateTimeOffset.Now;
            int _sc = Scenario;

            switch (providerId)
            {
                case MascotProviders.Codex:
                    return new MascotProviderData()
                    {
                        Enabled = true,
                        HasAttempt = true,
                        Fetching = _sc == 1,
                        Status = UsageStatus.Ok,
                        LastGoodAt = _now.AddMinutes(-2),
                        Windows = new[]
                        {
                            new UsageWindow() { Kind = UsageKind.FiveHour, UsedPercent = 34, ResetsAt = _now.AddHours(2.4) },
                            new UsageWindow() { Kind = UsageKind.Weekly, UsedPercent = 61, ResetsAt = _now.AddDays(3.2) }
                        }
                    };

                case MascotProviders.Claude:
                    return new MascotProviderData()
                    {
                        Enabled = true,
                        HasAttempt = true,
                        // scenario 2: the last poll failed, the previous reading is kept (stale)
                        Status = _sc == 2 ? UsageStatus.Error : UsageStatus.Ok,
                        LastGoodAt = _now.AddMinutes(_sc == 2 ? -47 : -1),
                        Windows = new[]
                        {
                            new UsageWindow() { Kind = UsageKind.FiveHour, UsedPercent = _sc == 0 ? 42 : 86, ResetsAt = _now.AddMinutes(95) },
                            new UsageWindow() { Kind = UsageKind.Weekly, UsedPercent = 40, ResetsAt = _now.AddDays(5.5) }
                        }
                    };

                default:
                    // Gemini (agy): never produced a reading -> "Indisponível", never 0%
                    return new MascotProviderData()
                    {
                        Enabled = true,
                        HasAttempt = _sc == 3,
                        Status = _sc == 3 ? UsageStatus.Error : UsageStatus.Ok,
                        Windows = Array.Empty<UsageWindow>()
                    };
            }
        }
    }
}
