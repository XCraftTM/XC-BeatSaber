#nullable enable
using System;
using Zenject;

namespace XC.TestHarness
{
    /// <summary>Tells the host which scene containers exist right now.</summary>
    internal sealed class ContextRegistration : IInitializable, IDisposable
    {
        private readonly HarnessHost _host;
        private readonly DiContainer _container;
        private readonly string _name;

        public ContextRegistration(HarnessHost host, DiContainer container, string name)
        {
            _host = host;
            _container = container;
            _name = name;
        }

        public void Initialize() => _host.RegisterContext(_name, _container);

        public void Dispose() => _host.UnregisterContext(_name, _container);
    }
}
