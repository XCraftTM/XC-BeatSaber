#nullable enable
using System;

namespace XC.Core.Api
{
    /// <summary>
    /// Live on/off state of one module. Changes apply immediately, without a scene
    /// change: components react to <see cref="EnabledChanged"/>, patches check
    /// <see cref="IsEnabled"/>.
    /// </summary>
    public interface IXcModuleState
    {
        /// <summary>Module id.</summary>
        string ModuleId { get; }

        /// <summary>True while the module is enabled and has not failed.</summary>
        bool IsEnabled { get; }

        /// <summary>Raised on every change; the argument is the new <see cref="IsEnabled"/>.</summary>
        event Action<bool>? EnabledChanged;

        /// <summary>
        /// Reports an unrecoverable error. The module is switched off until the game
        /// restarts (AGENTS.md rule 11).
        /// </summary>
        void ReportFailure(string where, Exception exception);
    }

    /// <summary>
    /// Typed variant for injection: <c>IXcModuleState&lt;MyModule&gt;</c> always
    /// resolves to the state of that module, even though all modules share containers.
    /// </summary>
    /// <typeparam name="TModule">The module's <see cref="IXcModule"/> class.</typeparam>
    public interface IXcModuleState<TModule> : IXcModuleState where TModule : IXcModule
    {
    }
}
