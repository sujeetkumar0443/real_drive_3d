namespace RealDrive.Core
{
    /// <summary>One-line access to the audio service for event code. Silent when there are no services (tests, a scene opened on its own).</summary>
    public static class Sfx
    {
        public static IAudioService Service
        {
            get
            {
                IAudioService a = null;
                if (GameServices.Instance != null) GameServices.Instance.TryGet(out a);
                return a;
            }
        }

        public static void Play(SfxId id, float volume = 1f, float pitch = 1f) => Service?.PlaySfx(id, volume, pitch);
    }
}
