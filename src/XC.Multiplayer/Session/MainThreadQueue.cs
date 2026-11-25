#nullable enable
using System;
using System.Collections.Concurrent;

namespace XC.Multiplayer.Session
{
    /// <summary>
    /// Hands results of background work (HTTP requests) back to the Unity main thread.
    /// Unity objects and the session must only be touched from the main thread.
    /// </summary>
    internal sealed class MainThreadQueue
    {
        private readonly ConcurrentQueue<Action> _actions = new ConcurrentQueue<Action>();

        public void Post(Action action) => _actions.Enqueue(action);

        /// <summary>Runs everything queued so far; call from a Tick.</summary>
        public void Drain()
        {
            while (_actions.TryDequeue(out Action? action))
            {
                action();
            }
        }
    }
}
