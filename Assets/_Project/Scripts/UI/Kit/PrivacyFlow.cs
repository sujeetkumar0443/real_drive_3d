using RealDrive.Core;

namespace RealDrive.UI
{
    /// <summary>PROMPT_69: when the privacy popup is due. Splash -> Loading -> Privacy (only until ACCEPT) -> the normal first screen.</summary>
    public static class PrivacyFlow
    {
        /// <summary>True while the current policy version was not accepted on this phone. No services (a screen started alone in the Editor) = nothing to ask, as in <see cref="ProfileFlow"/>.</summary>
        public static bool Needed => GameServices.Instance != null && GameServices.Instance.TryGet(out PrivacyGate gate) && !gate.Accepted;
    }
}