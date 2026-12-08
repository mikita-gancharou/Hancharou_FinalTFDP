using Racing.Race;
using UnityEngine;

namespace Racing.Audio
{
    /// <summary>
    /// Menu feedback: a tick when the highlight moves, a switch when an option changes, a chime
    /// on confirm and a short blip on back. One flat source that survives scene loads and plays
    /// while the race is paused.
    /// </summary>
    public static class MenuSound
    {
        static AudioClip move, change, accept, back;
        static AudioSource source;

        public static void Configure(RaceAssets assets)
        {
            if (assets == null)
                return;
            move = assets.uiMove;
            change = assets.uiChange;
            accept = assets.uiAccept;
            back = assets.uiBack;
        }

        public static void Move() => Play(move, 0.5f);
        public static void Change() => Play(change, 0.45f);
        public static void Accept() => Play(accept, 0.6f);
        public static void Back() => Play(back, 0.55f);

        static void Play(AudioClip clip, float volume)
        {
            if (clip == null)
                return;
            if (source == null)
            {
                var go = new GameObject("Menu Sound");
                Object.DontDestroyOnLoad(go);
                source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.ignoreListenerPause = true;
            }

            source.PlayOneShot(clip, volume);
        }
    }
}
