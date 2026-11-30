using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace ACEhole
{
    public sealed class SingleInstance : IDisposable
    {
        private const int AnyProcess = -1;

        private readonly Mutex           _mutex;
        private readonly EventWaitHandle _showRequest;
        private RegisteredWaitHandle     _wait;

        public bool IsFirst { get; }

        public SingleInstance(string name)
        {
            _mutex = new Mutex(false, $@"Global\{name}.Instance", out bool createdNew);
            IsFirst = createdNew;
            _showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Global\{name}.Show");
        }

        public void SignalFirst()
        {
            AllowSetForegroundWindow(AnyProcess);
            _showRequest.Set();
        }

        public void Listen(Action onShowRequest)
        {
            _wait = ThreadPool.RegisterWaitForSingleObject(
                _showRequest, (_, timedOut) => onShowRequest(), null, Timeout.Infinite, false);
        }

        public void Dispose()
        {
            _wait?.Unregister(null);
            _showRequest.Dispose();
            _mutex.Dispose();
        }

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int processId);
    }
}
