using UnityEngine;

namespace RealDrive.Core
{
    public enum AudioBus { Music, Sfx }

    public interface IAudioService
    {
        /// <summary>Master x bus volume currently in effect (0..1).</summary>
        float GetEffectiveVolume(AudioBus bus);
        /// <summary>Bus volume only (0..1). Master volume is already applied through AudioListener.volume.</summary>
        float GetBusVolume(AudioBus bus);
        /// <summary>Pauses/resumes all gameplay audio (pause menu). UI sounds keep playing.</summary>
        void SetPaused(bool paused);
        /// <summary>A loose clip (generated beeps) on a pooled voice.</summary>
        void PlayOneShot(AudioClip clip, float volume = 1f);
        void PlayMusic(AudioClip clip);
        void StopMusic();

        void PlaySfx(SfxId id, float volume = 1f, float pitch = 1f);
        /// <summary>Starts a looping voice and returns its handle (0 = no voice free or clip missing). spatialBlend &gt; 0 = a 3D voice.</summary>
        int PlayLoop(SfxId id, float volume, float pitch = 1f, float spatialBlend = 0f);
        /// <summary>False when the handle is no longer playing (stopped, or its voice was taken): start it again if still wanted.</summary>
        bool SetLoop(int handle, float volume, float pitch);
        void SetLoopPosition(int handle, Vector3 position);
        void StopLoop(int handle, float fadeSeconds = 0f);

        /// <summary>True between <see cref="BeginDrive"/> and <see cref="EndDrive"/>: the driving view is up.</summary>
        bool DriveActive { get; }
        /// <summary>Engine start sound and city ambience. Does nothing when already driving (a car swap does not restart the engine).</summary>
        void BeginDrive();
        /// <summary>Stops every loop and plays the engine stop sound (level end, leaving the driving scene).</summary>
        void EndDrive();
        /// <summary>Engine voices quieter while a result screen is open.</summary>
        void SetEngineDuck(bool duck);
    }
}
