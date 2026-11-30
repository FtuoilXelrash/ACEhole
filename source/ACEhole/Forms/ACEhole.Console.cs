using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ACEhole
{
    public partial class Main_Win
    {
        private const int ConsoleBatch       = 300;
        private const int ConsoleBacklog     = 3000;
        private const int ConsoleLineLimit   = 5000;
        private const int ConsoleLineTrim    = 500;
        private const int SetRedrawMessage   = 0x000B;

        private readonly ConcurrentQueue<(string Line, Color Color)> _consoleQueue = new ConcurrentQueue<(string, Color)>();
        private System.Windows.Forms.Timer _consoleTimer;
        private int  _consolePending;
        private int  _consoleLines;
        private int  _consoleSkipped;
        private bool _consoleFollow;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        private void SetupConsoleQueue()
        {
            _consoleTimer = new System.Windows.Forms.Timer { Interval = 100 };
            _consoleTimer.Tick += (s, e) => FlushConsole();
            _consoleTimer.Start();
        }

        private void AppendConsole(string line, Color color)
        {
            _consoleQueue.Enqueue((line, color));

            if (Interlocked.Increment(ref _consolePending) <= ConsoleBacklog) return;

            if (_consoleQueue.TryDequeue(out _))
            {
                Interlocked.Decrement(ref _consolePending);
                Interlocked.Increment(ref _consoleSkipped);
            }
        }

        private void FlushConsole()
        {
            if (consoleRTB.IsDisposed || _consoleQueue.IsEmpty) return;

            _consoleFollow = consoleRTB.SelectionStart >= consoleRTB.TextLength - 1;
            bool paused = consoleRTB.IsHandleCreated;
            if (paused) SendMessage(consoleRTB.Handle, SetRedrawMessage, IntPtr.Zero, IntPtr.Zero);

            try
            {
                int skipped = Interlocked.Exchange(ref _consoleSkipped, 0);
                if (skipped > 0)
                    DoAppendLine($"[ACEhole] {skipped:N0} lines were not shown, to keep up. The log files have the server's output.",
                        Color.FromArgb(255, 193, 7));

                for (int i = 0; i < ConsoleBatch && _consoleQueue.TryDequeue(out var entry); i++)
                {
                    Interlocked.Decrement(ref _consolePending);
                    ShowConsoleLine(entry.Line, entry.Color);
                }
            }
            finally
            {
                if (paused) SendMessage(consoleRTB.Handle, SetRedrawMessage, (IntPtr)1, IntPtr.Zero);
                if (_consoleFollow) { consoleRTB.SelectionStart = consoleRTB.TextLength; consoleRTB.ScrollToCaret(); }
                consoleRTB.Invalidate();
            }
        }

        private void DoAppendLine(string line, Color color)
        {
            if (_consoleLines >= ConsoleLineLimit) TrimConsole();

            consoleRTB.SelectionStart  = consoleRTB.TextLength;
            consoleRTB.SelectionLength = 0;
            consoleRTB.SelectionColor  = Color.FromArgb(100, 100, 100);
            consoleRTB.AppendText($"({Logger.GetDisplayTimestamp()}) | ");

            consoleRTB.SelectionStart  = consoleRTB.TextLength;
            consoleRTB.SelectionLength = 0;
            consoleRTB.SelectionColor  = color;
            consoleRTB.AppendText(line + Environment.NewLine);

            _consoleLines++;
        }

        private void TrimConsole()
        {
            var text = consoleRTB.Text;
            int end = -1;

            for (int i = 0; i < ConsoleLineTrim; i++)
            {
                int next = text.IndexOf('\n', end + 1);
                if (next < 0) break;
                end = next;
            }

            _consoleLines = Math.Max(0, _consoleLines - ConsoleLineTrim);
            if (end < 0) return;

            consoleRTB.ReadOnly = false;
            consoleRTB.Select(0, end + 1);
            consoleRTB.SelectedText = "";
            consoleRTB.ReadOnly = true;
        }
    }
}
