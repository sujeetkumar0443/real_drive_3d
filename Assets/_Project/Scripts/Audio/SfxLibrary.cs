using RealDrive.Core;
using UnityEngine;

namespace RealDrive.Audio
{
    /// <summary>The clips of the game, indexed by <see cref="SfxId"/>. Built by Real Drive > Audio > Set Up Sounds (Resources/SfxLibrary).</summary>
    public sealed class SfxLibrary : ScriptableObject
    {
        public const string ResourceName = "SfxLibrary";
        public AudioClip[] clips = new AudioClip[0];
        [Header("Music (empty = silence)")]
        public AudioClip menuMusic;
        public AudioClip gameplayMusic;

        public AudioClip Get(SfxId id) => (int)id < clips.Length ? clips[(int)id] : null;
    }
}
