using System;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Katarune.Avatar
{
    // The Unity thread never waits for either end of the pipe. Only the reader
    // applies back pressure. A lost terminal reply invalidates the entire link.
    internal sealed class AvatarControlTransport : IDisposable
    {
        [Serializable] private sealed class Hello
        {
            public string type = "hello";
            public int protocol = 1;
            public string connectionId;
        }

        private readonly BlockingCollection<string> _incoming = new(256);
        private readonly BlockingCollection<string> _outgoing = new(256);
        private readonly CancellationTokenSource _lifetime = new();
        private volatile NamedPipeClientStream _pipe;
        private volatile bool _connected;
        private int _closed;

        public bool Connected => _connected && !Closed;
        public bool Closed => Volatile.Read(ref _closed) != 0;
        public bool Managed { get; private set; }

        public void Start(string pipeName)
        {
            var id = Environment.GetEnvironmentVariable("KATARUNE_AVATAR_CONNECTION");
            Managed = !string.IsNullOrEmpty(id);
            if (Managed) _outgoing.Add(JsonUtility.ToJson(new Hello { connectionId = id }));
            _ = Task.Run(() => Connect(pipeName));
        }

        public bool TryReceive(out string line) => _incoming.TryTake(out line);

        // Leave space for results and playback notifications. Snapshots retry
        // from the latest revision, diagnostics have their own fallback.
        public bool TryPublish(string line) => Connected && _outgoing.Count < 64 && _outgoing.TryAdd(line);

        public void Send(string line)
        {
            if (Connected && !_outgoing.TryAdd(line)) Dispose();
        }

        private void Connect(string pipeName)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                _pipe = pipe;
                if (Closed) return;
                pipe.Connect(15000);
                if (Closed) return;
                _connected = true;
                _ = Task.Run(() => WriteMessages(pipe));
                using var reader = new StreamReader(pipe, new UTF8Encoding(false, true), false, 4096, true);
                var line = new StringBuilder();
                while (!Closed)
                {
                    var value = reader.Read();
                    if (value < 0) break;
                    if (value == '\n')
                    {
                        _incoming.Add(line.ToString(), _lifetime.Token);
                        line.Clear();
                    }
                    else
                    {
                        if (line.Length >= 64 * 1024 * 1024) throw new IOException("Avatar request too large.");
                        line.Append((char)value);
                    }
                }
            }
            catch (Exception) { /* Both I/O loops signal failure by closing the channel. */ }
            finally { Dispose(); }
        }

        private void WriteMessages(Stream pipe)
        {
            try
            {
                using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, true) { AutoFlush = true };
                foreach (var message in _outgoing.GetConsumingEnumerable(_lifetime.Token)) writer.WriteLine(message);
            }
            catch (Exception) { Dispose(); }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _closed, 1) != 0) return;
            _lifetime.Cancel();
            // Closing a pipe with a pending write can block on Windows.
            _ = Task.Run(() => _pipe?.Dispose());
        }
    }
}
