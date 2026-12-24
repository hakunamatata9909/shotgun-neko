#if UNITY_WEBGL && !UNITY_EDITOR
#define NEKO_WEB_AUDIO
#endif
using System.Collections;
using UnityEngine;
#if NEKO_WEB_AUDIO
using System.Runtime.InteropServices;
#elif !UNITY_EDITOR
using UnityEngine.Networking;
#endif

namespace ShotgunNeko.Night
{
    /// <summary>Music is fetched separately so loading a late district never delays first input.</summary>
    internal sealed partial class NightAudio
    {
        enum Track { Opening, Water, Fight, Reunion, TryAgain, Count }
        const float ScoreLevel = .42f;
        float requestedFocus = 1f;
#if NEKO_WEB_AUDIO
        [DllImport("__Internal")] static extern void NekoScoreInit(string folder);
        [DllImport("__Internal")] static extern void NekoScorePrepare(int id);
        [DllImport("__Internal")] static extern void NekoScorePlay(int id, int loop, float rate);
        [DllImport("__Internal")] static extern void NekoScoreMix(float level, int paused);
        [DllImport("__Internal")] static extern void NekoScoreDispose();
        bool musicReady, musicPaused;
        float previousLevel = -1f;
#else
#if UNITY_EDITOR
        static readonly string[] TrackNames = { "Lantern Sprint", "Canal Cats", "Shutter Chase", "Dinner Bell", "One More Paw" };
#else
        static readonly string[] TrackNames = { "lantern", "canal", "press", "dinner", "retry" };
        readonly bool[] loading = new bool[(int)Track.Count];
#endif
        readonly AudioClip[] songs = new AudioClip[(int)Track.Count];
        readonly AudioSource[] beds = new AudioSource[2];
        readonly float[] bedLevels = new float[2];
        int activeBed = -1;
        float focus = 1f;
        Track requested = Track.Count;
        bool looping;
        float tempo = 1f;
#endif

        internal void DistrictScore(int stage)
        {
            ChangeScore(stage is 2 or 4 ? Track.Water : Track.Opening, true,
                stage switch { 3 => 1.025f, 4 => 1.046f, 5 => 1.055f, _ => 1f });
        }

        internal void BossScore(bool final) => ChangeScore(Track.Fight, true, final ? 1.033f : 1f);
        internal void StoryScore() => ChangeScore(Track.Reunion, false, 1f);
        internal void ResultScore(bool won) => ChangeScore(won ? Track.Reunion : Track.TryAgain, false, 1f);
        internal void DuckScore(bool reading) => requestedFocus = reading ? .33f : 1f;

        internal void StopScore()
        {
#if NEKO_WEB_AUDIO
            if (musicReady) NekoScorePlay(-1, 0, 1f);
#else
            requested = Track.Count;
            activeBed = -1;
#endif
        }

        internal void WarmOpening()
        {
#if !UNITY_EDITOR
#if NEKO_WEB_AUDIO
            InitWebMusic();
#endif
            StartCoroutine(WarmTracks());
#endif
        }

#if !UNITY_EDITOR
        IEnumerator WarmTracks()
        {
            Request(Track.Opening);
            yield return new WaitForSecondsRealtime(3f);
            Request(Track.TryAgain);
            yield return new WaitForSecondsRealtime(5f);
            Request(Track.Fight);
            yield return new WaitForSecondsRealtime(7f);
            Request(Track.Water);
            yield return new WaitForSecondsRealtime(8f);
            Request(Track.Reunion);
        }

#endif

#if NEKO_WEB_AUDIO
        void InitWebMusic()
        {
            if (musicReady) return;
            NekoScoreInit(Application.streamingAssetsPath.TrimEnd('/') + "/Score/");
            musicReady = true;
            Update();
        }

        void Request(Track track) => NekoScorePrepare((int)track);

        void ChangeScore(Track track, bool loop, float rate)
        {
            requestedFocus = 1f;
            InitWebMusic();
            NekoScorePlay((int)track, loop ? 1 : 0, rate);
        }

        void Update()
        {
            if (!musicReady) return;
            float level = requestedFocus * ScoreLevel * musicVolume;
            bool pause = AudioListener.pause;
            if (Mathf.Approximately(level, previousLevel) && pause == musicPaused) return;
            previousLevel = level;
            musicPaused = pause;
            NekoScoreMix(level, pause ? 1 : 0);
        }

        void OnDestroy()
        {
            if (musicReady) NekoScoreDispose();
        }
#else
#if !UNITY_EDITOR
        void Request(Track track)
        {
            int index = (int)track;
            if (songs[index] || loading[index]) return;
            loading[index] = true;
            StartCoroutine(LoadSong(track));
        }

        IEnumerator LoadSong(Track track)
        {
            int index = (int)track;
            string uri = Application.streamingAssetsPath.TrimEnd('/') + "/Score/" + TrackNames[index] + ".mp3";
            if (!uri.Contains("://")) uri = new System.Uri(uri).AbsoluteUri;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (attempt > 0) yield return new WaitForSecondsRealtime(1f);
                using var request = UnityWebRequestMultimedia.GetAudioClip(uri, AudioType.MPEG);
                request.timeout = 10;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success) continue;
                var clip = DownloadHandlerAudioClip.GetContent(request);
                if (!clip) continue;
                double limit = Time.realtimeSinceStartupAsDouble + 4d;
                while (clip.loadState == AudioDataLoadState.Loading && Time.realtimeSinceStartupAsDouble < limit)
                    yield return null;
                if (clip.loadState != AudioDataLoadState.Loaded)
                {
                    Destroy(clip);
                    continue;
                }
                clip.name = TrackNames[index];
                songs[index] = clip;
                loading[index] = false;
                // The opening may finish downloading after the story or after a restart.
                if (track == requested) PlayScore(clip);
                yield break;
            }
            loading[index] = false;
            Debug.LogWarning("Music unavailable for " + TrackNames[index] + ". Gameplay continues.");
        }

        void OnDestroy()
        {
            foreach (var song in songs) if (song) Destroy(song);
        }
#endif

        void ChangeScore(Track track, bool loop, float rate)
        {
            requestedFocus = 1f;
            int index = (int)track;
            if (requested == track && tempo == rate && loop && songs[index]) return;
            requested = track;
            looping = loop;
            tempo = rate;
#if UNITY_EDITOR
            if (!songs[index]) songs[index] = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(
                "Assets/NightRun/Score/" + TrackNames[index] + ".wav");
            if (!songs[index]) { Debug.LogWarning("Missing score " + track); return; }
#else
            if (!songs[index])
            {
                // Fade the previous cue even when a missing file has to be retried.
                activeBed = -1;
                Request(track);
                return;
            }
#endif
            PlayScore(songs[index]);
        }

        void PlayScore(AudioClip clip)
        {
            activeBed = activeBed == 0 ? 1 : 0;
            if (!beds[activeBed]) beds[activeBed] = CreateSource("Score " + activeBed);
            var bed = beds[activeBed];
            bed.Stop();
            bed.spatialBlend = 0f;
            bed.priority = 76;
            bed.loop = looping;
            bed.clip = clip;
            bed.pitch = tempo;
            bedLevels[activeBed] = looping ? .02f : .57f;
            bed.volume = ScoreLevel * bedLevels[activeBed] * musicVolume * focus;
            bed.Play();
        }

        void Update()
        {
            if (AudioListener.pause) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, .08f);
            focus = Mathf.MoveTowards(focus, requestedFocus, 4f * dt);
            for (int i = 0; i < beds.Length; i++)
            {
                var bed = beds[i];
                if (!bed || !bed.clip) continue;
                bool active = i == activeBed;
                bedLevels[i] = Mathf.MoveTowards(bedLevels[i], active ? 1f : 0f, dt * (active ? 2.8f : 3.6f));
                float level = bedLevels[i] * ScoreLevel * musicVolume * focus;
                if (!Mathf.Approximately(bed.volume, level)) bed.volume = level;
                if (!active && bedLevels[i] <= 0f)
                {
                    bed.Stop();
                    bed.clip = null;
                }
            }
        }
#endif
    }
}
