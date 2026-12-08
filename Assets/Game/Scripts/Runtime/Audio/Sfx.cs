using UnityEngine;

namespace Racing.Audio
{
    /// <summary>One-shot sounds from a small pool of sources, placed in the world or flat.</summary>
    public static class Sfx
    {
        const int PoolSize = 20;
        static AudioSource[] pool;
        static int next;

        public static void Play(AudioClip clip, Vector3 position, float volume = 1f, float pitch = 1f) =>
            PlayInternal(clip, position, volume, pitch, 1f);

        public static void Play2D(AudioClip clip, float volume = 1f, float pitch = 1f) =>
            PlayInternal(clip, Vector3.zero, volume, pitch, 0f);

        static void PlayInternal(AudioClip clip, Vector3 position, float volume, float pitch, float spatial)
        {
            if (clip == null || volume <= 0.01f)
                return;
            EnsurePool();
            var source = pool[next];
            next = (next + 1) % PoolSize;
            source.transform.position = position;
            source.spatialBlend = spatial;
            source.pitch = pitch;
            source.volume = Mathf.Clamp01(volume);
            source.clip = clip;
            source.Play();
        }

        static void EnsurePool()
        {
            if (pool != null && pool[0] != null)
                return;
            var root = new GameObject("Sfx Pool");
            Object.DontDestroyOnLoad(root);
            pool = new AudioSource[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var go = new GameObject("Sfx");
                go.transform.SetParent(root.transform);
                var source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = 5f;
                source.maxDistance = 160f;
                source.dopplerLevel = 0.3f;
                pool[i] = source;
            }
        }
    }
}
