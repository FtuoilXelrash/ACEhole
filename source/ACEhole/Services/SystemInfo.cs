using System;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace ACEhole
{
    public class SystemSample
    {
        public double? CpuPercent      { get; set; }
        public long?   TotalMemory     { get; set; }
        public long?   AvailableMemory { get; set; }
        public long?   DiskTotal       { get; set; }
        public long?   DiskFree        { get; set; }
        public string  DiskName        { get; set; } = "";
        public double? NetworkIn       { get; set; }
        public double? NetworkOut      { get; set; }
    }

    public class SystemInfo
    {
        private static readonly TimeSpan DiskRefresh = TimeSpan.FromSeconds(30);

        private ulong    _lastIdle;
        private ulong    _lastBusyTotal;
        private long     _lastReceived;
        private long     _lastSent;
        private DateTime _lastNetwork = DateTime.MinValue;
        private DateTime _lastDisk    = DateTime.MinValue;
        private string   _diskRoot    = "";
        private long?    _diskTotal;
        private long?    _diskFree;

        public SystemSample Read(string serverPath)
        {
            var sample = new SystemSample();
            ReadMemory(sample);
            ReadCpu(sample);
            ReadDisk(sample, serverPath);
            ReadNetwork(sample);
            return sample;
        }

        public static string Size(long bytes)
        {
            if (bytes >= 1L << 40) return $"{bytes / (double)(1L << 40):0.##} TB";
            if (bytes >= 1L << 30) return $"{bytes / (double)(1L << 30):0.##} GB";
            if (bytes >= 1L << 20) return $"{bytes / (double)(1L << 20):N0} MB";
            return $"{bytes / 1024.0:N0} KB";
        }

        private static void ReadMemory(SystemSample sample)
        {
            var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
            if (!GlobalMemoryStatusEx(ref status)) return;

            sample.TotalMemory     = (long)status.TotalPhysical;
            sample.AvailableMemory = (long)status.AvailablePhysical;
        }

        private void ReadCpu(SystemSample sample)
        {
            if (!GetSystemTimes(out ulong idle, out ulong kernel, out ulong user)) return;

            ulong total = kernel + user;
            if (_lastBusyTotal != 0 && total > _lastBusyTotal)
            {
                double busy = 1.0 - (idle - _lastIdle) / (double)(total - _lastBusyTotal);
                sample.CpuPercent = Math.Max(0, Math.Min(100, busy * 100.0));
            }
            _lastIdle      = idle;
            _lastBusyTotal = total;
        }

        private void ReadDisk(SystemSample sample, string serverPath)
        {
            try
            {
                var root = string.IsNullOrWhiteSpace(serverPath) ? "" : Path.GetPathRoot(serverPath) ?? "";

                if (root != _diskRoot || DateTime.UtcNow - _lastDisk >= DiskRefresh)
                {
                    _diskRoot  = root;
                    _lastDisk  = DateTime.UtcNow;
                    _diskTotal = null;
                    _diskFree  = null;

                    if (root.Length >= 2 && root[1] == ':')
                    {
                        var drive = new DriveInfo(root);
                        if (drive.IsReady)
                        {
                            _diskTotal = drive.TotalSize;
                            _diskFree  = drive.AvailableFreeSpace;
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                _diskTotal = null;
                _diskFree  = null;
            }

            sample.DiskName  = _diskRoot;
            sample.DiskTotal = _diskTotal;
            sample.DiskFree  = _diskFree;
        }

        private void ReadNetwork(SystemSample sample)
        {
            try
            {
                long received = 0, sent = 0;
                foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up ||
                        adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        adapter.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                        continue;

                    var statistics = adapter.GetIPStatistics();
                    received += statistics.BytesReceived;
                    sent     += statistics.BytesSent;
                }

                var now = DateTime.UtcNow;
                if (_lastNetwork != DateTime.MinValue)
                {
                    double seconds = (now - _lastNetwork).TotalSeconds;
                    if (seconds > 0 && received >= _lastReceived && sent >= _lastSent)
                    {
                        sample.NetworkIn  = (received - _lastReceived) / seconds;
                        sample.NetworkOut = (sent - _lastSent) / seconds;
                    }
                }
                _lastReceived = received;
                _lastSent     = sent;
                _lastNetwork  = now;
            }
            catch (NetworkInformationException)
            {
                _lastNetwork = DateTime.MinValue;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatus
        {
            public uint  Length;
            public uint  MemoryLoad;
            public ulong TotalPhysical;
            public ulong AvailablePhysical;
            public ulong TotalPageFile;
            public ulong AvailablePageFile;
            public ulong TotalVirtual;
            public ulong AvailableVirtual;
            public ulong AvailableExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    }
}
