namespace DynastyWarfare.Core
{
    /// <summary>
    /// Common lifecycle contract for future feature modules.
    /// Modules must not assume game objects are available before their chosen
    /// NML/game lifecycle stage has been reached.
    /// </summary>
    internal interface IFeatureModule
    {
        string Id { get; }
        void Initialize();
        void Shutdown();
    }
}
