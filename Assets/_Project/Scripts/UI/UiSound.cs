using RealDrive.Core;
using UnityEngine;

namespace RealDrive.UI
{
    public enum UiSoundRole { Normal, Back, Confirm, Toggle, Locked, Silent }

    /// <summary>Says which sound a button makes when its name does not (<see cref="UiClickSound.TryRole"/>). A disabled button always makes the error sound; Silent means the screen plays its own.</summary>
    public sealed class UiSound : MonoBehaviour
    {
        public UiSoundRole role;

        public SfxId Sound(bool enabled)
        {
            if (!enabled) return SfxId.UiError;
            switch (role)
            {
                case UiSoundRole.Back: return SfxId.UiBack;
                case UiSoundRole.Confirm: return SfxId.UiConfirm;
                case UiSoundRole.Toggle: return SfxId.UiToggle;
                case UiSoundRole.Locked: return SfxId.UiError;
                default: return SfxId.UiClick;
            }
        }
    }
}
