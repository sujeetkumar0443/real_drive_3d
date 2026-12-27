namespace RealDrive.Core
{
    /// <summary>Implemented by services that need a per-frame update driven by <see cref="GameServices"/>.</summary>
    public interface ITickable
    {
        void Tick(float unscaledDeltaTime);
    }
}
