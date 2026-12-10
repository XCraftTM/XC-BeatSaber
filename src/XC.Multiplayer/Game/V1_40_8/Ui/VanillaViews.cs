#nullable enable
using System.Linq;
using UnityEngine;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8.Ui
{
    /// <summary>
    /// Finds the game's own menu view controllers (scene objects of the main menu).
    /// </summary>
    /// <remarks>
    /// They are bound by ZenjectBinding components in the menu scene, which code cannot
    /// see; vanilla classes inject them, so they normally resolve. The scene search is a
    /// fallback. Instances are shared with vanilla multiplayer, which is never active at
    /// the same time as the XC lobby.
    /// </remarks>
    internal sealed class VanillaViews
    {
        private readonly DiContainer _container;

        public VanillaViews(DiContainer container) => _container = container;

        public T Get<T>() where T : Object
        {
            T? found = _container.TryResolve<T>();
            if (found == null)
            {
                found = Resources.FindObjectsOfTypeAll<T>()
                    .FirstOrDefault(o => !(o is Component c) || c.gameObject.scene.IsValid());
            }

            if (found == null)
            {
                throw new System.InvalidOperationException($"{typeof(T).Name} not found in the menu (game update?)");
            }

            return found;
        }
    }
}
