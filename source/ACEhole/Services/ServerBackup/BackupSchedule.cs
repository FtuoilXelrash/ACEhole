using System;
using System.Linq;

namespace ACEhole
{
    public static class BackupSchedule
    {
        public static DateTime? NextRun(BackupJob job)
        {
            if (!job.Enabled || job.Schedule == BackupScheduleType.Manual) return null;

            var reference = job.CreatedAt;
            if (job.LastRun.HasValue && job.LastRun.Value > reference) reference = job.LastRun.Value;
            if (job.Anchor > reference) reference = job.Anchor;

            switch (job.Schedule)
            {
                case BackupScheduleType.Minutes:
                    return reference.AddMinutes(Math.Max(1, job.IntervalMinutes));

                case BackupScheduleType.Hourly:
                {
                    var next = new DateTime(reference.Year, reference.Month, reference.Day, reference.Hour, 0, 0)
                        .AddMinutes(Math.Clamp(job.MinutePastHour, 0, 59));
                    while (next <= reference) next = next.AddHours(1);
                    return next;
                }

                case BackupScheduleType.Daily:
                {
                    var next = reference.Date + job.GetTimeOfDay();
                    if (next <= reference) next = next.AddDays(1);
                    return next;
                }

                case BackupScheduleType.Weekly:
                {
                    for (int i = 0; i <= 7; i++)
                    {
                        var day = reference.Date.AddDays(i);
                        if (!job.Days.Contains(day.DayOfWeek)) continue;
                        var next = day + job.GetTimeOfDay();
                        if (next > reference) return next;
                    }
                    return null;
                }
            }

            return null;
        }

        public static string Describe(BackupJob job)
        {
            var time = job.GetTimeOfDay().ToString(@"hh\:mm");

            switch (job.Schedule)
            {
                case BackupScheduleType.Minutes:
                    return $"Every {Math.Max(1, job.IntervalMinutes)} min";
                case BackupScheduleType.Hourly:
                    return $"Hourly at :{Math.Clamp(job.MinutePastHour, 0, 59):D2}";
                case BackupScheduleType.Daily:
                    return $"Daily at {time}";
                case BackupScheduleType.Weekly:
                    var order = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
                        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday };
                    var names = order.Where(job.Days.Contains).Select(d => d.ToString().Substring(0, 3));
                    return $"{string.Join(", ", names)} at {time}";
                default:
                    return "Manual only";
            }
        }

        public static string When(BackupJob job)
        {
            var events = new System.Collections.Generic.List<string>();
            if (job.RunBeforeStart) events.Add("before start-up");
            if (job.RunAfterShutdown) events.Add("after shutdown");

            if (events.Count == 0) return Describe(job);

            var text = string.Join(" and ", events);
            return job.Schedule == BackupScheduleType.Manual
                ? char.ToUpperInvariant(text[0]) + text.Substring(1)
                : $"{Describe(job)}, {text}";
        }

        public static string Contents(BackupJob job)
        {
            var databases = job.Databases.Select(d => d.Name).ToList();
            var files = new[] { (job.ServerFolder, "Server"), (job.ModsFolder, "Mods"), (job.DatFiles, "DAT") }
                .Where(f => f.Item1).Select(f => f.Item2).ToList();
            if (job.ExtraFolders.Count > 0) files.Add($"{job.ExtraFolders.Count} extra");

            var parts = new System.Collections.Generic.List<string>();
            if (databases.Count > 3) parts.Add($"DB: {databases.Count} databases");
            else if (databases.Count > 0) parts.Add("DB: " + string.Join(", ", databases));
            if (files.Count > 0) parts.Add("Files: " + string.Join(", ", files));
            return parts.Count == 0 ? "Nothing" : string.Join("; ", parts);
        }

        public static string Validate(BackupJob job, System.Collections.Generic.IEnumerable<BackupJob> others)
        {
            if (string.IsNullOrWhiteSpace(job.Name)) return "Enter a name for the job.";
            if (string.IsNullOrWhiteSpace(job.Destination)) return "Choose a backup folder.";
            if (!System.IO.Path.IsPathFullyQualified(job.Destination)) return "The backup folder must be a full path.";

            if (others.Any(o => o.Id != job.Id &&
                    string.Equals(BackupEngine.SafeName(o.Name), BackupEngine.SafeName(job.Name), StringComparison.OrdinalIgnoreCase)))
                return "Another job already has this name.";

            if (job.Databases.Count == 0 && !job.ServerFolder && !job.ModsFolder && !job.DatFiles && job.ExtraFolders.Count == 0)
                return "Select something to back up.";

            if (job.ExtraFolders.Any(f => !System.IO.Path.IsPathFullyQualified(f))) return "Each extra folder must be a full path.";

            if ((job.Schedule == BackupScheduleType.Daily || job.Schedule == BackupScheduleType.Weekly) &&
                !(TimeSpan.TryParseExact(job.TimeOfDay, new[] { @"h\:mm", @"hh\:mm" }, null, out var time) && time < TimeSpan.FromDays(1)))
                return "Enter the time as hours and minutes, such as 04:00 or 16:30.";

            if (job.Schedule == BackupScheduleType.Weekly && job.Days.Count == 0) return "Choose at least one day.";

            if (job.StopServer && (job.RunBeforeStart || job.RunAfterShutdown))
                return "A job that stops the server cannot also run at server start-up or shutdown.";

            return null;
        }
    }
}
