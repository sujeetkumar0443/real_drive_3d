using UnityEngine;

namespace RealDrive.Audio
{
    /// <summary>One looping music track at a time, changed with a 1 s crossfade. Its two sources are only created when there is a track to play.</summary>
    public sealed class MusicPlayer : MonoBehaviour
    {
        public const float CrossfadeSeconds = 1f;
        AudioSource[] _src;
        int _current;
        float _volume = 1f, _mix = 1f;   // _mix: 0 = the other source, 1 = the current one

        public AudioClip Clip => _src != null ? _src[_current].clip : null;

        public void SetVolume(float volume) { _volume = volume; Apply(); }

        /// <summary>null = fade out.</summary>
        public void Play(AudioClip clip)
        {
            if (clip == Clip) return;
            if (_src == null)
            {
                _src = new AudioSource[2];
                for (int i = 0; i < 2; i++)
                {
                    _src[i] = gameObject.AddComponent<AudioSource>();
                    _src[i].playOnAwake = false; _src[i].loop = true; _src[i].volume = 0f;   // not ignoreListenerPause: the music pauses and resumes with the game
                }
            }
            _current ^= 1; _mix = 0f;
            _src[_current].clip = clip;
            if (clip != null) _src[_current].Play();
            Apply();
        }

        public void Tick(float dt)
        {
            if (_src == null || _mix >= 1f) return;
            _mix = Mathf.MoveTowards(_mix, 1f, dt / CrossfadeSeconds);
            Apply();
            if (_mix >= 1f) _src[_current ^ 1].Stop();
        }

        void Apply()
        {
            if (_src == null) return;
            _src[_current].volume = _volume * _mix;
            _src[_current ^ 1].volume = _volume * (1f - _mix);
        }
    }
}
