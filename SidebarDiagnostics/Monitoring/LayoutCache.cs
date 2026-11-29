using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using SidebarDiagnostics.Framework;
using SidebarDiagnostics.Utilities;

namespace SidebarDiagnostics.Monitoring
{
    public sealed class LayoutCacheDocument
    {
        public int Version { get; set; } = 1;
        public List<CachedSection> Sections { get; set; } = new List<CachedSection>();
    }

    public sealed class CachedSection
    {
        public MonitorType Type { get; set; }
        public string Title { get; set; }
        public bool HasHeadlinePlaceholder { get; set; }
        public List<CachedMonitor> Monitors { get; set; } = new List<CachedMonitor>();
    }

    public sealed class CachedMonitor
    {
        public string Name { get; set; }
        public bool ShowName { get; set; }
        public bool HasDriveBar { get; set; }
        public bool HasThroughputRow { get; set; }
        public List<CachedMetric> Metrics { get; set; } = new List<CachedMetric>();
    }

    public sealed class CachedMetric
    {
        public string Label { get; set; }
        public bool HasBar { get; set; }
        public bool IsHeadline { get; set; }
    }

    public sealed class SkeletonMetric : BaseMetric
    {
        private readonly bool _hasBar;

        public SkeletonMetric(string label, bool hasBar, bool isHeadline = false)
            : base(MetricKey.CPULoad, DataType.Percent, label ?? string.Empty, true, 0d)
        {
            _hasBar = hasBar;
            IsHeadline = isHeadline;
            PlaceholderWidth = ComputePlaceholderWidth(label);
        }

        public override bool HasBar => _hasBar;

        public override bool IsNumeric => false;

        public bool IsHeadline { get; }

        public double PlaceholderWidth { get; }

        private static double ComputePlaceholderWidth(string label)
        {
            if (string.IsNullOrEmpty(label))
            {
                return 42d;
            }

            // Deterministic subtle width variety (34..54 DIP) so skeleton rows look natural
            int hash = 17;
            for (int i = 0; i < label.Length; i++)
            {
                hash = unchecked(hash * 31 + label[i]);
            }

            int step = Math.Abs(hash) % 5; // 0..4
            return 34d + step * 5d;
        }
    }

    public sealed class SkeletonMonitor : BaseMonitor
    {
        public SkeletonMonitor(string id, string name, bool showName, bool hasDriveBar, bool hasThroughputRow, SkeletonMetric[] allMetrics)
            : base(id, name ?? string.Empty, showName)
        {
            HasDriveBar = hasDriveBar;
            HasThroughputRow = hasThroughputRow;
            SkeletonMetrics = allMetrics ?? Array.Empty<SkeletonMetric>();

            var modernList = new List<SkeletonMetric>(SkeletonMetrics.Length);
            for (int i = 0; i < SkeletonMetrics.Length; i++)
            {
                if (!SkeletonMetrics[i].IsHeadline)
                {
                    modernList.Add(SkeletonMetrics[i]);
                }
            }

            ModernSkeletonMetrics = modernList.ToArray();
            Metrics = SkeletonMetrics;
            RefreshHasVisibleContent();
        }

        public bool HasDriveBar { get; }

        public bool HasThroughputRow { get; }

        public SkeletonMetric[] SkeletonMetrics { get; }

        public SkeletonMetric[] ModernSkeletonMetrics { get; }

        protected override bool ComputeHasVisibleContent()
        {
            return true;
        }
    }

    // Persists only the structural layout of visible sections (header text, hardware name line,
    // and metric labels) to %LOCALAPPDATA%\SideMon\layout-cache.json so startup can render
    // instant skeletons while LibreHardwareMonitor initializes in the background.
    // Never stores live values, IP addresses, or account names.
    public static class LayoutCache
    {
        private static readonly object _lock = new object();

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        private static readonly Regex Ipv4Pattern = new Regex(
            @"\b(?:(?:25[0-5]|2[0-4]\d|[01]?\d\d?)\.){3}(?:25[0-5]|2[0-4]\d|[01]?\d\d?)\b",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex Ipv6Pattern = new Regex(
            @"(?:[0-9a-fA-F]{1,4}:){2,7}[0-9a-fA-F]{0,4}",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex EmailPattern = new Regex(
            @"[^\s@]+@[^\s@]+\.[^\s@]+",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public static Func<string> PathProvider { get; set; } = () => Paths.LayoutCacheFile;

        public static void ResetForTests(Func<string> pathProvider = null)
        {
            lock (_lock)
            {
                PathProvider = pathProvider ?? (() => Paths.LayoutCacheFile);
            }
        }

        public static bool ContainsSensitiveText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            return Ipv4Pattern.IsMatch(text) || Ipv6Pattern.IsMatch(text) || EmailPattern.IsMatch(text);
        }

        private static string SanitizeText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            string trimmed = text.Trim();
            if (ContainsSensitiveText(trimmed))
            {
                return null;
            }

            return trimmed;
        }

        public static LayoutCacheDocument BuildDocument(MonitorManager manager)
        {
            if (manager == null)
            {
                return null;
            }

            return BuildDocument(manager.MonitorPanels);
        }

        public static LayoutCacheDocument BuildDocument(MonitorPanel[] panels)
        {
            if (panels == null || panels.Length == 0)
            {
                return null;
            }

            var doc = new LayoutCacheDocument { Version = 1 };

            for (int p = 0; p < panels.Length; p++)
            {
                MonitorPanel panel = panels[p];
                if (panel == null || panel.IsSkeleton || !panel.HasVisibleContent)
                {
                    continue;
                }

                // AI Usage renders immediately from usage-cache.json, never from layout-cache.json,
                // guaranteeing account names / plans are never written here.
                if (panel.PanelType == MonitorType.AIUsage)
                {
                    continue;
                }

                string title = SanitizeText(panel.Title);
                if (string.IsNullOrEmpty(title))
                {
                    continue;
                }

                var section = new CachedSection
                {
                    Type = panel.PanelType,
                    Title = title,
                    HasHeadlinePlaceholder = panel.HasHeadlineMetric
                };

                iMonitor[] monitors = panel.Monitors;
                if (monitors != null)
                {
                    for (int m = 0; m < monitors.Length; m++)
                    {
                        iMonitor mon = monitors[m];
                        if (mon == null || !mon.HasVisibleContent || mon is UsageMonitor)
                        {
                            continue;
                        }

                        var cachedMon = BuildCachedMonitor(panel, mon);
                        if (cachedMon != null)
                        {
                            section.Monitors.Add(cachedMon);
                        }
                    }
                }

                if (section.Monitors.Count > 0)
                {
                    doc.Sections.Add(section);
                }
            }

            return doc.Sections.Count > 0 ? doc : null;
        }

        private static CachedMonitor BuildCachedMonitor(MonitorPanel panel, iMonitor mon)
        {
            if (mon is DriveMonitor dm)
            {
                var cm = new CachedMonitor
                {
                    Name = SanitizeText(dm.Name),
                    ShowName = !string.IsNullOrEmpty(dm.Name),
                    HasDriveBar = dm.HasModernDriveBar
                };

                iMetric[] extra = dm.ModernExtraMetrics;
                if (extra != null)
                {
                    for (int i = 0; i < extra.Length; i++)
                    {
                        AddCachedMetric(cm, extra[i], false);
                    }
                }

                return cm;
            }

            if (mon is NetworkMonitor nm)
            {
                var cm = new CachedMonitor
                {
                    Name = nm.ShowName ? SanitizeText(nm.Name) : null,
                    ShowName = nm.ShowName && !string.IsNullOrEmpty(SanitizeText(nm.Name)),
                    HasThroughputRow = nm.HasThroughputRow
                };

                iMetric[] nonThroughput = nm.NonThroughputMetrics;
                if (nonThroughput != null)
                {
                    for (int i = 0; i < nonThroughput.Length; i++)
                    {
                        AddCachedMetric(cm, nonThroughput[i], false);
                    }
                }

                return (cm.HasThroughputRow || cm.Metrics.Count > 0) ? cm : null;
            }

            if (mon is FanMonitor)
            {
                var cm = new CachedMonitor
                {
                    Name = null,
                    ShowName = false
                };

                iMetric[] metrics = mon.Metrics;
                if (metrics != null)
                {
                    for (int i = 0; i < metrics.Length; i++)
                    {
                        AddCachedMetric(cm, metrics[i], false);
                    }
                }

                return cm.Metrics.Count > 0 ? cm : null;
            }

            if (mon is DeviceMonitor)
            {
                var cm = new CachedMonitor
                {
                    Name = null,
                    ShowName = false
                };

                iMetric[] metrics = mon.Metrics;
                if (metrics != null)
                {
                    for (int i = 0; i < metrics.Length; i++)
                    {
                        AddCachedMetric(cm, metrics[i], false, forceHasBar: false);
                    }
                }

                return cm.Metrics.Count > 0 ? cm : null;
            }

            // Generic BaseMonitor (CPU, GPU, RAM, Motherboard, Battery)
            string hwName = mon.ShowName ? SanitizeText(mon.ModernSubtitle ?? mon.Name) : null;
            var generic = new CachedMonitor
            {
                Name = hwName,
                ShowName = mon.ShowName && !string.IsNullOrEmpty(hwName)
            };

            iMetric headline = panel.HeadlineMetric;
            iMetric[] modernMetrics = mon.ModernMetrics;
            if (modernMetrics != null && modernMetrics.Length > 0)
            {
                if (headline != null && headline.IsVisible)
                {
                    AddCachedMetric(generic, headline, true);
                }

                for (int i = 0; i < modernMetrics.Length; i++)
                {
                    if (ReferenceEquals(modernMetrics[i], headline))
                    {
                        continue;
                    }

                    AddCachedMetric(generic, modernMetrics[i], false);
                }
            }
            else if (mon.Metrics != null)
            {
                for (int i = 0; i < mon.Metrics.Length; i++)
                {
                    bool isHeadline = headline != null && ReferenceEquals(mon.Metrics[i], headline);
                    AddCachedMetric(generic, mon.Metrics[i], isHeadline);
                }
            }

            return (generic.ShowName || generic.Metrics.Count > 0) ? generic : null;
        }

        private static void AddCachedMetric(CachedMonitor target, iMetric metric, bool isHeadline, bool? forceHasBar = null)
        {
            if (metric == null || !metric.IsVisible)
            {
                return;
            }

            string label = SanitizeText(metric.Label);
            if (string.IsNullOrEmpty(label))
            {
                return;
            }

            target.Metrics.Add(new CachedMetric
            {
                Label = label,
                HasBar = forceHasBar ?? metric.HasBar,
                IsHeadline = isHeadline
            });
        }

        public static void Save(MonitorManager manager)
        {
            LayoutCacheDocument doc = BuildDocument(manager);
            if (doc != null)
            {
                SaveDocument(doc);
            }
        }

        public static void Save(MonitorPanel[] panels)
        {
            LayoutCacheDocument doc = BuildDocument(panels);
            if (doc != null)
            {
                SaveDocument(doc);
            }
        }

        public static void SaveDocument(LayoutCacheDocument doc)
        {
            if (doc == null || doc.Sections == null || doc.Sections.Count == 0)
            {
                return;
            }

            lock (_lock)
            {
                try
                {
                    string path = PathProvider?.Invoke();
                    if (string.IsNullOrEmpty(path))
                    {
                        return;
                    }

                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    string json = JsonSerializer.Serialize(doc, JsonOptions);
                    string tmp = path + ".tmp";
                    File.WriteAllText(tmp, json, Encoding.UTF8);
                    File.Move(tmp, path, true);
                }
                catch
                {
                    // Cache persistence is best-effort and must never fail startup/reload
                }
            }
        }

        public static LayoutCacheDocument Load()
        {
            lock (_lock)
            {
                try
                {
                    string path = PathProvider?.Invoke();
                    if (string.IsNullOrEmpty(path) || !File.Exists(path))
                    {
                        return null;
                    }

                    string json = File.ReadAllText(path, Encoding.UTF8);
                    if (string.IsNullOrWhiteSpace(json))
                    {
                        return null;
                    }

                    LayoutCacheDocument doc = JsonSerializer.Deserialize<LayoutCacheDocument>(json, JsonOptions);
                    if (doc == null || doc.Sections == null || doc.Sections.Count == 0)
                    {
                        return null;
                    }

                    return doc;
                }
                catch
                {
                    return null;
                }
            }
        }

        public static MonitorPanel[] BuildSkeletonPanels(LayoutCacheDocument doc)
        {
            if (doc == null || doc.Sections == null || doc.Sections.Count == 0)
            {
                return Array.Empty<MonitorPanel>();
            }

            var panels = new List<MonitorPanel>(doc.Sections.Count);

            for (int s = 0; s < doc.Sections.Count; s++)
            {
                CachedSection sec = doc.Sections[s];
                if (sec == null || sec.Type == MonitorType.AIUsage || string.IsNullOrWhiteSpace(sec.Title))
                {
                    continue;
                }

                var skelMonitors = new List<iMonitor>();
                if (sec.Monitors != null)
                {
                    for (int m = 0; m < sec.Monitors.Count; m++)
                    {
                        CachedMonitor cm = sec.Monitors[m];
                        if (cm == null)
                        {
                            continue;
                        }

                        var metrics = new List<SkeletonMetric>();
                        if (cm.Metrics != null)
                        {
                            for (int k = 0; k < cm.Metrics.Count; k++)
                            {
                                CachedMetric mk = cm.Metrics[k];
                                if (mk == null || string.IsNullOrWhiteSpace(mk.Label))
                                {
                                    continue;
                                }

                                metrics.Add(new SkeletonMetric(mk.Label, mk.HasBar, mk.IsHeadline));
                            }
                        }

                        if (!cm.HasDriveBar && !cm.HasThroughputRow && metrics.Count == 0 && !cm.ShowName)
                        {
                            continue;
                        }

                        skelMonitors.Add(new SkeletonMonitor(
                            "skel_" + sec.Type + "_" + m,
                            cm.Name,
                            cm.ShowName && !string.IsNullOrWhiteSpace(cm.Name),
                            cm.HasDriveBar,
                            cm.HasThroughputRow,
                            metrics.ToArray()));
                    }
                }

                if (skelMonitors.Count == 0)
                {
                    continue;
                }

                string iconData = MonitorManager.GetClassicIconPathData(sec.Type);
                var panel = MonitorPanel.CreateSkeleton(
                    sec.Type,
                    sec.Title,
                    iconData,
                    sec.HasHeadlinePlaceholder,
                    skelMonitors.ToArray());

                panels.Add(panel);
            }

            return panels.ToArray();
        }
    }
}
