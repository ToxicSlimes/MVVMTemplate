using UnityEngine;

namespace Core.Infrastructure.Services.Audio
{
    public class AudioSourceWrapper
    {
        public AudioSource Source { get; }
        public bool IsActive { get; set; }
        internal int Request { get; private set; }
        internal bool IsMusic { get; private set; }
        internal bool IsPending { get; set; }

        internal void Reserve(bool isMusic)
        {
            Request++;
            IsActive = IsPending = true;
            IsMusic = isMusic;
        }

        public AudioSourceWrapper(AudioSource source)
        {
            Source = source;
        }

        public void Tick()
        {
            if (IsActive && (Source == null || (!IsPending && !Source.isPlaying)))
                IsActive = false;
        }

        public void Stop()
        {
            Request++;
            IsActive = IsPending = IsMusic = false;
            if (Source == null) return;
            Source.Stop();
            Source.clip = null;
            Source.loop = false;
        }
    }
}
