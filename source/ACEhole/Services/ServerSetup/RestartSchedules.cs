using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace ACEhole
{
    public class RestartSchedule
    {
        public Guid            Id          { get; set; } = Guid.NewGuid();
        public bool            Enabled     { get; set; } = true;
        public List<DayOfWeek> Days        { get; set; } = new List<DayOfWeek>();
        public string          TimeOfDay   { get; set; } = "04:00";
        public int             WarnMinutes { get; set; } = 5;
        public string          Message     { get; set; } = "";
        public DateTime?       LastHandled { get; set; }

        public static List<DayOfWeek> EveryDay() => Enum.GetValues(typeof(DayOfWeek)).Cast<DayOfWeek>().ToList();
    }

    public class RestartStore
    {
        private readonly string _path;

        public List<RestartSchedule> Items { get; private set; } = new List<RestartSchedule>();

        public string Error { get; private set; }

        public RestartStore(string path)
        {
            _path = path;

            try
            {
                if (File.Exists(path))
                    Items = JsonConvert.DeserializeObject<List<RestartSchedule>>(File.ReadAllText(path),
                        new JsonSerializerSettings { ObjectCreationHandling = ObjectCreationHandling.Replace })
                        ?? new List<RestartSchedule>();

                Items.RemoveAll(item => item == null);
                foreach (var item in Items)
                {
                    item.Days    ??= new List<DayOfWeek>();
                    item.Message ??= "";
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                Items = new List<RestartSchedule>();
                Error = $"Restart schedules could not be read: {ex.Message}";
            }
        }

        public void Save()
        {
            if (Error != null) throw new IOException(Error);

            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            ModCatalog.Write(_path, JsonConvert.SerializeObject(Items, Formatting.Indented, new StringEnumConverter()));
        }
    }

    public interface IRestartTarget
    {
        bool   Running  { get; }
        bool   Counting { get; }
        bool   Held     { get; }
        string Restart(int seconds, string message);
    }

    public class RestartScheduler
    {
        private static readonly TimeSpan Grace = TimeSpan.FromMinutes(1);

        private readonly RestartStore   _store;
        private readonly IRestartTarget _target;

        public event Action<string> Logged;

        public RestartScheduler(RestartStore store, IRestartTarget target)
        {
            _store = store;
            _target = target;
        }

        public static bool TryTime(string text, out TimeSpan time)
            => TimeSpan.TryParseExact(text, new[] { @"h\:mm", @"hh\:mm" }, null, out time) && time < TimeSpan.FromDays(1);

        public static DateTime? Next(RestartSchedule schedule, DateTime after)
        {
            if (!schedule.Enabled || !TryTime(schedule.TimeOfDay, out var time)) return null;

            for (int day = 0; day <= 8; day++)
            {
                var date = after.Date.AddDays(day);
                if (!schedule.Days.Contains(date.DayOfWeek)) continue;

                var when = date + time;
                if (when > after && when != schedule.LastHandled) return when;
            }

            return null;
        }

        public static string Validate(RestartSchedule schedule)
        {
            if (schedule.Days.Count == 0) return "Choose at least one day.";
            if (!TryTime(schedule.TimeOfDay, out _)) return "Enter the time as hours and minutes, such as 04:00 or 16:30.";
            return null;
        }

        public static void SkipPassed(RestartSchedule schedule, DateTime now)
        {
            if (!TryTime(schedule.TimeOfDay, out var time)) return;

            foreach (var when in new[] { now.Date.AddDays(-1) + time, now.Date + time })
                if (when <= now && when > now - Grace && schedule.Days.Contains(when.DayOfWeek))
                    schedule.LastHandled = when;
        }

        public void Tick(DateTime now)
        {
            foreach (var schedule in _store.Items.ToList())
            {
                var when = Next(schedule, now - Grace);
                if (when == null || now < when.Value.AddMinutes(-Math.Max(0, schedule.WarnMinutes))) continue;

                schedule.LastHandled = when;
                Save();

                var label = $"Scheduled restart for {when.Value:HH:mm}";

                if (_target.Held) Log($"{label} skipped: a backup has the server stopped or waiting.");
                else if (!_target.Running) Log($"{label} skipped: the server is not running.");
                else if (_target.Counting) Log($"{label} skipped: a shutdown is already counting down.");
                else
                {
                    var seconds = Math.Max(0, (int)Math.Round((when.Value - now).TotalSeconds));
                    var problem = _target.Restart(seconds, schedule.Message);
                    Log(problem == null ? $"{label} started." : $"{label} skipped: {problem}");
                }
            }
        }

        private void Save()
        {
            try
            {
                _store.Save();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log($"Restart schedules could not be saved: {ex.Message}");
            }
        }

        private void Log(string text) => Logged?.Invoke(text);
    }
}
