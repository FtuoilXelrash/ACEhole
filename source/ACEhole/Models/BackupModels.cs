using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace ACEhole
{
    public enum BackupScheduleType
    {
        Manual,
        Minutes,
        Hourly,
        Daily,
        Weekly
    }

    public class BackupDatabase
    {
        public string Name  { get; set; } = "";
        public string Login { get; set; } = "";
    }

    public class BackupJob
    {
        public Guid   Id          { get; set; } = Guid.NewGuid();
        public string Name        { get; set; } = "Nightly Backup";
        public bool   Enabled     { get; set; } = true;
        public string Destination { get; set; } = "";

        public List<BackupDatabase> Databases    { get; set; } = new List<BackupDatabase>();
        public bool                 ServerFolder { get; set; } = true;
        public bool                 ModsFolder   { get; set; } = true;
        public bool                 DatFiles     { get; set; } = false;
        public List<string>         ExtraFolders { get; set; } = new List<string>();
        public List<string>         Excludes     { get; set; } = new List<string>();

        public BackupScheduleType Schedule        { get; set; } = BackupScheduleType.Daily;
        public int                IntervalMinutes { get; set; } = 60;
        public int                MinutePastHour  { get; set; } = 0;
        public string             TimeOfDay       { get; set; } = "04:00";
        public List<DayOfWeek>    Days            { get; set; } = new List<DayOfWeek>();
        public bool               RunMissed       { get; set; } = false;

        public int KeepDays  { get; set; } = 0;
        public int KeepCount { get; set; } = 0;

        public bool StopServer  { get; set; } = false;
        public int  WarnMinutes { get; set; } = 5;

        public bool RunBeforeStart   { get; set; } = false;
        public bool RunAfterShutdown { get; set; } = false;

        public bool AlertOnSuccess { get; set; } = false;
        public bool AlertOnFailure { get; set; } = true;

        public DateTime  CreatedAt     { get; set; } = DateTime.Now;
        public DateTime? LastRun       { get; set; }
        public DateTime? LastSuccess   { get; set; }
        public string    LastResult    { get; set; } = "";
        public string    LastMessage   { get; set; } = "";
        public long      LastSizeBytes { get; set; }

        [JsonIgnore]
        public DateTime Anchor { get; set; } = DateTime.MinValue;

        public TimeSpan GetTimeOfDay()
            => TimeSpan.TryParse(TimeOfDay, out var time) && time >= TimeSpan.Zero && time < TimeSpan.FromDays(1)
                ? time
                : new TimeSpan(4, 0, 0);

        public BackupJob Clone()
        {
            var copy = JsonConvert.DeserializeObject<BackupJob>(JsonConvert.SerializeObject(this),
                new JsonSerializerSettings { ObjectCreationHandling = ObjectCreationHandling.Replace });
            copy.Anchor = Anchor;
            return copy;
        }
    }

    public class BackupSettings
    {
        public string          DumpToolPath      { get; set; } = "";
        public bool            RetryFailed       { get; set; } = true;
        public int             RetryCount        { get; set; } = 3;
        public int             RetryDelayMinutes { get; set; } = 10;
        public bool            SchedulerPaused   { get; set; } = false;
        public List<BackupJob> Jobs              { get; set; } = new List<BackupJob>();
    }

    public class BackupResult
    {
        public bool         Success      { get; set; }
        public bool         Cancelled    { get; set; }
        public int          Files        { get; set; }
        public int          Databases    { get; set; }
        public int          Skipped      { get; set; }
        public int          Removed      { get; set; }
        public long         Bytes        { get; set; }
        public TimeSpan     Duration     { get; set; }
        public string       Message      { get; set; } = "";
        public string       ZipPath      { get; set; }
        public List<string> SkippedFiles { get; } = new List<string>();
    }

    public class BackupException : Exception
    {
        public BackupException(string message) : base(message) { }
    }
}
