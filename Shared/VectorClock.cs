using System;
using System.Collections.Generic;
using System.Linq;

namespace Shared
{
    public class VectorClock
    {
        public string NodeId { get; }
        public Dictionary<string, int> Clock { get; private set; }
        private readonly Stack<Dictionary<string, int>> _history = new();
        private readonly Action<string>? _logger;

        public VectorClock(string nodeId, Action<string>? logger = null)
        {
            NodeId = nodeId ?? throw new ArgumentNullException(nameof(nodeId));
            Clock = new Dictionary<string, int> { [NodeId] = 0 };
            _logger = logger ?? Console.WriteLine;
            LogState("VectorClock initialized");
        }

        public void Increment()
        {
            SaveState();
            Clock[NodeId]++;
            LogState($"Incremented local clock for {NodeId}");
        }

        public void Merge(Dictionary<string, int>? incomingClock)
        {
            if (incomingClock == null) return;

            SaveState();
            bool changed = false;

            foreach (var entry in incomingClock)
            {
                if (!Clock.ContainsKey(entry.Key) || Clock[entry.Key] < entry.Value)
                {
                    Clock[entry.Key] = entry.Value;
                    changed = true;
                }
            }

            if (changed)
            {
                LogState($"Merged clocks from remote node");
            }
        }

        public void Rollback()
        {
            if (_history.Count == 0)
            {
                LogState("Rollback attempted but no history available");
                return;
            }

            var previousState = _history.Peek();
            LogState($"Initiating rollback. Current state: {FormatClock(Clock)}");
            
            Clock = _history.Pop();
            LogState($"Rollback complete. Restored state: {FormatClock(Clock)}");
        }

        public void SimulateErrorAndRollback(string errorReason)
        {
            LogState($"Simulating error condition: {errorReason}");
            Rollback();
        }

        public Dictionary<string, int> GetClockSnapshot() => 
            new Dictionary<string, int>(Clock);

        private void SaveState()
        {
            _history.Push(GetClockSnapshot());
        }

        private void LogState(string message)
        {
            _logger?.Invoke($"[{DateTime.UtcNow:HH:mm:ss.fff}] [{NodeId}] {message}. Current clock: {FormatClock(Clock)}");
        }

        private static string FormatClock(Dictionary<string, int> clock) =>
            string.Join(", ", clock.OrderBy(k => k.Key).Select(kvp => $"{kvp.Key}:{kvp.Value}"));

        public override string ToString() => FormatClock(Clock);
    }
}