#nullable enable
using System;
using System.Collections.Concurrent;

namespace XC.Voice.Session
{
    /// <summary>Marshals background HTTP/platform callbacks onto the Unity main thread.</summary>
    internal sealed class VoiceMainThreadQueue
    {
        private readonly ConcurrentQueue<Action> _actions = new ConcurrentQueue<Action>();

        public void Post(Action action) => _actions.Enqueue(action);

        public void Drain(Action<Exception>? onError = null)
        {
            while (_actions.TryDequeue(out Action? action))
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    onError?.Invoke(ex);
                }
            }
        }
    }
}
