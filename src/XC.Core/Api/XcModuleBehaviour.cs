#nullable enable
using System;
using Zenject;

namespace XC.Core.Api
{
    /// <summary>
    /// Base class for module logic that can be switched on and off at runtime.
    /// Bind subclasses with <c>Container.BindInterfacesAndSelfTo&lt;T&gt;().AsSingle()</c>.
    /// </summary>
    /// <remarks>
    /// <see cref="OnModuleEnabled"/> runs when the context starts (if the module is
    /// enabled) and whenever the player switches the module on;
    /// <see cref="OnModuleDisabled"/> runs when it is switched off or the context is
    /// destroyed. Exceptions in either switch the module off instead of breaking the game.
    /// </remarks>
    /// <typeparam name="TModule">The module this behaviour belongs to.</typeparam>
    public abstract class XcModuleBehaviour<TModule> : IInitializable, IDisposable where TModule : IXcModule
    {
        private bool _active;

        /// <summary>Creates the behaviour; the state is injected.</summary>
        protected XcModuleBehaviour(IXcModuleState<TModule> state)
        {
            State = state;
        }

        /// <summary>State of the owning module.</summary>
        protected IXcModuleState<TModule> State { get; }

        /// <inheritdoc />
        public void Initialize()
        {
            State.EnabledChanged += OnEnabledChanged;
            OnEnabledChanged(State.IsEnabled);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            State.EnabledChanged -= OnEnabledChanged;
            OnEnabledChanged(false);
        }

        /// <summary>Start doing the work: subscribe to events, show UI, ...</summary>
        protected abstract void OnModuleEnabled();

        /// <summary>Undo everything <see cref="OnModuleEnabled"/> did.</summary>
        protected abstract void OnModuleDisabled();

        private void OnEnabledChanged(bool enabled)
        {
            if (enabled == _active)
            {
                return;
            }

            _active = enabled;
            try
            {
                if (enabled)
                {
                    OnModuleEnabled();
                }
                else
                {
                    OnModuleDisabled();
                }
            }
            catch (Exception ex)
            {
                State.ReportFailure($"{GetType().Name}.{(enabled ? nameof(OnModuleEnabled) : nameof(OnModuleDisabled))}", ex);
            }
        }
    }
}
