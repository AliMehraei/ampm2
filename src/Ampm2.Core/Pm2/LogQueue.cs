using System.Collections.Generic;

namespace Ampm2.Pm2;

/// <summary>
/// Log output waiting for the log view, with a hard limit: the oldest output is dropped first.
/// The view only takes lines while its window is shown, but pm2 keeps sending them, so an unlimited queue grew for as
/// long as the window was hidden with the Logs tab open (live 2026-12-16: 5.76 GB on a Mac).
/// </summary>
public sealed class LogQueue
{
    public const int MaxEvents = 5000;
    /// <summary>One event can hold a large chunk of output, so the text is limited too (16 MB in memory).</summary>
    public const int MaxChars = 8_000_000;

    private readonly Queue<LogEvent> _events = new();
    private long _chars;
    private bool _dropped;

    public int Count { get { lock (_events) return _events.Count; } }
    public bool IsEmpty => Count == 0;
    public long Chars { get { lock (_events) return _chars; } }

    public void Enqueue(LogEvent e)
    {
        lock (_events)
        {
            _events.Enqueue(e);
            _chars += e.Text.Length;
            // the newest event always stays, however large
            while (_events.Count > 1 && (_events.Count > MaxEvents || _chars > MaxChars))
            {
                _chars -= _events.Dequeue().Text.Length;
                _dropped = true;
            }
        }
    }

    public bool TryDequeue(out LogEvent e)
    {
        lock (_events)
        {
            if (!_events.TryDequeue(out e)) return false;
            _chars -= e.Text.Length;
            return true;
        }
    }

    /// <summary>True once after output was dropped: the view then marks the gap.</summary>
    public bool TakeDropped()
    {
        lock (_events) { var d = _dropped; _dropped = false; return d; }
    }

    public void Clear()
    {
        lock (_events) { _events.Clear(); _chars = 0; _dropped = false; }
    }
}
