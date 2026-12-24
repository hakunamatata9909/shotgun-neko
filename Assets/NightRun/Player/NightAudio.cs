using System;
using UnityEngine;

namespace ShotgunNeko.Night
{
    internal enum NightCue
    {
        ShotgunFire, Reload, RodCast, RopeAttach, RopeRelease,
        EnemyHit, EnemyDestroyed, PlayerHit, DroneWarning, Landing,
        GrappleKick, BossWarning, BossImpact, Churu, Catnip, Upgrade,
        AlleyAmbience, TunaCan, Footstep
    }

    [DisallowMultipleComponent]
    internal sealed partial class NightAudio : MonoBehaviour
    {
        const int VoiceCount = 10;
        const float EffectHeadroom = .8f;
        readonly AudioSource[] voices = new AudioSource[VoiceCount];
        readonly float[] gains = new float[VoiceCount];
        float effectsVolume = 1f, musicVolume = .7f;
        internal void SetMix(float effects, float music)
        {
            effectsVolume = Mathf.Clamp01(effects);
            musicVolume = Mathf.Clamp01(music);
            if (ambience) ambience.volume = .18f * effectsVolume;
            if (reload) reload.volume = .43f * EffectHeadroom * effectsVolume;
            for (int i = 0; i < voices.Length; i++)
                if (voices[i]) voices[i].volume = gains[i] * effectsVolume;
        }
        readonly NightCue[] voiceCues = new NightCue[VoiceCount];
        AudioClip[][] library;
        int[] nextVariant;
        float[] nextCueTime;
        AudioSource ambience, reload;
        bool reloadPaused;

        void Awake()
        {
            var cues = (NightCue[])Enum.GetValues(typeof(NightCue));
            library = new AudioClip[cues.Length][];
            nextVariant = new int[cues.Length];
            nextCueTime = new float[cues.Length];
            foreach (var cue in cues)
            {
                string folder = cue is NightCue.ShotgunFire or NightCue.Reload
                    ? "NightAudio/CurrentWeapon/"
                    : "NightAudio/";
                var clips = Resources.LoadAll<AudioClip>(folder + cue);
                Array.Sort(clips, (left, right) => string.CompareOrdinal(left.name, right.name));
                library[(int)cue] = clips;
            }

            ambience = CreateSource("Alley ambience");
            ambience.loop = true;
            ambience.priority = 160;
            reload = CreateSource("Lever-action reload");
            reload.priority = 48;
            for (int i = 0; i < voices.Length; i++)
                voices[i] = CreateSource($"Sound effect {i + 1}");
        }

        AudioSource CreateSource(string name)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(transform, false);
            var source = holder.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.dopplerLevel = 0;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2f;
            source.maxDistance = 23f;
            return source;
        }

        AudioClip Next(NightCue cue)
        {
            int index = (int)cue;
            var clips = library[index];
            if (clips.Length == 0) return null;
            int variant = nextVariant[index];
            nextVariant[index] = (variant + 1) % clips.Length;
            return clips[variant];
        }

        internal void Play(NightCue cue, float volume, int priority = 96) =>
            PlayVoice(cue, volume, priority, 0f, Vector3.zero);

        internal void PlayAt(NightCue cue, Vector3 position, float volume, int priority = 96) =>
            PlayVoice(cue, volume, priority, 1f, position);

        internal void PlayShotgun(bool golden) =>
            PlayVoice(NightCue.ShotgunFire, golden ? .72f : .63f, 24, 0f, Vector3.zero, golden ? .83f : 1f);

        void PlayVoice(NightCue cue, float volume, int priority, float spatialBlend, Vector3 position, float pitch = 1f)
        {
            float repeatDelay = cue switch
            {
                NightCue.EnemyHit => .10f,
                NightCue.EnemyDestroyed => .24f,
                NightCue.PlayerHit => .20f,
                NightCue.DroneWarning => .55f,
                _ => 0f
            };
            if (Time.time < nextCueTime[(int)cue]) return;

            int slot = FindVoice(cue, priority, repeatDelay > 0f);
            if (slot < 0) return;
            var clip = Next(cue);
            if (!clip) return;
            var voice = voices[slot];
            voice.Stop();
            voice.clip = clip;
            voice.priority = priority;
            voice.pitch = pitch;
            gains[slot] = volume * EffectHeadroom;
            voice.volume = gains[slot] * effectsVolume;
            voice.spatialBlend = spatialBlend;
            if (spatialBlend > 0f) voice.transform.position = position;
            voice.Play();
            voiceCues[slot] = cue;
            nextCueTime[(int)cue] = Time.time + repeatDelay;
        }

        int FindVoice(NightCue cue, int priority, bool reuseCue)
        {
            int free = -1, quieterPriority = -1;
            for (int i = 0; i < voices.Length; i++)
            {
                var candidate = voices[i];
                if (!candidate.isPlaying)
                {
                    if (free < 0) free = i;
                    continue;
                }
                if (reuseCue && voiceCues[i] == cue) return i;
                if (candidate.priority > priority &&
                    (quieterPriority < 0 || candidate.priority > voices[quieterPriority].priority))
                    quieterPriority = i;
            }
            return free >= 0 ? free : quieterPriority;
        }

        internal void PlayReload(float duration, float elapsed)
        {
            for (int i = 0; i < voices.Length; i++)
                if (voiceCues[i] == NightCue.ShotgunFire && voices[i].isPlaying) voices[i].Stop();

            var clip = Next(NightCue.Reload);
            if (!clip) return;
            reload.Stop();
            reload.clip = clip;
            reload.pitch = Mathf.Clamp(clip.length / duration, .5f, 3f);
            reload.volume = .43f * EffectHeadroom * effectsVolume;
            reload.time = Mathf.Min(clip.length - 1f / clip.frequency, elapsed * reload.pitch);
            reload.Play();
            reloadPaused = false;
        }

        internal void SetReloadPaused(bool paused)
        {
            if (reloadPaused == paused) return;
            reloadPaused = paused;
            if (paused) reload.Pause();
            else reload.UnPause();
        }

        internal void CancelReload() => reload.Stop();

        internal void StartDistrict()
        {
            ClearWorldEffects();
            Array.Clear(nextCueTime, 0, nextCueTime.Length);
            ambience.Stop();
            ambience.clip = Next(NightCue.AlleyAmbience);
            ambience.volume = .18f * effectsVolume;
            if (ambience.clip) ambience.Play();
        }

        internal void StopAmbience() => ambience.Stop();

        internal void ClearWorldEffects()
        {
            foreach (var voice in voices)
                if (voice.spatialBlend > 0f) voice.Stop();
        }
    }
}
