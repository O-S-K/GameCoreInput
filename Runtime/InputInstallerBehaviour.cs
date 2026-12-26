using GameCore.Kernel;
using UnityEngine;

namespace GameCore.Inputs
{
    /// <summary>Scene installer: add next to your AppBootstrapper / GameCoreRoot. Settings are optional.</summary>
    [AddComponentMenu("GameCore/Input Installer")]
    public sealed class InputInstallerBehaviour : MonoModuleInstaller
    {
        [SerializeField] private GameCoreInputSettings _settings;

        public override void Install(ServiceContainer container) => container.Install(new InputModuleInstaller(_settings));
    }
}
