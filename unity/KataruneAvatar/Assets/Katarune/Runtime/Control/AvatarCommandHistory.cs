using System;
using System.Collections.Generic;

namespace Katarune.Avatar
{
    // This ledger is scoped to one transport. Duplicate requests in flight
    // share the original completion. Completed commands replay only the reply.
    internal sealed class AvatarCommandHistory
    {
        private const int Limit = 256;
        private readonly HashSet<string> _running = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _results = new(StringComparer.Ordinal);
        private readonly Queue<string> _order = new();
        private int _characters;

        internal bool Begin(string id, out string replay)
        {
            if (_results.TryGetValue(id, out replay) || _running.Contains(id)) return false;
            if (_running.Count >= Limit) throw new InvalidOperationException("角色请求队列已满。");
            return _running.Add(id);
        }

        internal bool Complete(string id, string result)
        {
            if (!_running.Remove(id)) return false;
            _results.Add(id, result);
            _order.Enqueue(id);
            _characters += result.Length;
            while (_order.Count > Limit || _characters > 4 * 1024 * 1024)
            {
                var oldest = _order.Dequeue();
                _characters -= _results[oldest].Length;
                _results.Remove(oldest);
            }
            return true;
        }
    }
}
