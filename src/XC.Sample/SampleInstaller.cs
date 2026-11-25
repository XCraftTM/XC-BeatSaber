#nullable enable
using Zenject;

namespace XC.Sample
{
    /// <summary>Binds <see cref="SampleGreeter"/> wherever the module is installed.</summary>
    internal sealed class SampleInstaller : Installer
    {
        public override void InstallBindings() => Container.BindInterfacesTo<SampleGreeter>().AsSingle();
    }
}
