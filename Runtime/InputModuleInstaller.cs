using GameCore.Abstractions;
using GameCore.Kernel;

namespace GameCore.Inputs
{
    /// <summary>
    /// Registers <see cref="IInputService"/>.
    /// <code>container.Install(new InputModuleInstaller(settings)); ... Core.Get&lt;IInputService&gt;().Context = InputContext.Gameplay;</code>
    /// </summary>
    public sealed class InputModuleInstaller : IModuleInstaller
    {
        private readonly GameCoreInputSettings _settings;

        public InputModuleInstaller(GameCoreInputSettings settings = null) => _settings = settings;

        public void Install(ServiceContainer container)
        {
            container.RegisterSingleton<IInputService>(scope =>
            {
                scope.TryResolve<IUIService>(out var ui);
                scope.TryResolve<IUIFocusService>(out var focus);
                scope.TryResolve<IStorageService>(out var storage);
                scope.TryResolve<ILogService>(out var log);
                return new InputService(_settings, scope.Resolve<IEventBus>(), ui, focus, storage, log);
            });
        }
    }
}
