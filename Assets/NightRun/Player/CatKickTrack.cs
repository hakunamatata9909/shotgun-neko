using System;
using UnityEngine;

namespace ShotgunNeko.Night
{
    // This clip drives the leg pose and sends its completion from Unity's animation
    // system. A culled renderer cannot interrupt the offscreen execution contract.
    public sealed class CatKickTrack : MonoBehaviour
    {
        public float progress;
        Animation playback;
        AnimationClip clip;
        Action<int> completed;
        int token;
        bool armed;
        const float Duration = .41f;
        const string ClipName = "Tuck · strike · recover";

        public void Initialize()
        {
            playback = gameObject.AddComponent<Animation>();
            playback.playAutomatically = false;
            playback.cullingType = AnimationCullingType.AlwaysAnimate;
            clip = new AnimationClip { legacy = true, name = ClipName, frameRate = 60f, wrapMode = WrapMode.Once };
            clip.SetCurve("", typeof(CatKickTrack), nameof(progress), AnimationCurve.Linear(0f, 0f, Duration, 1f));
            clip.AddEvent(new AnimationEvent { time = Duration, functionName = nameof(FinishKick) });
            playback.AddClip(clip, ClipName);
        }

        public void Begin(int generation, Action<int> onComplete)
        {
            StopKick();
            token = generation;
            completed = onComplete;
            armed = true;
            playback.Play(ClipName, PlayMode.StopAll);
        }

        public void StopKick()
        {
            armed = false;
            completed = null;
            progress = 0f;
            if (playback != null) playback.Stop();
        }

        public void FinishKick()
        {
            if (!armed) return;
            armed = false;
            var callback = completed;
            completed = null;
            callback?.Invoke(token);
        }

        void OnDestroy() { if (clip != null) Destroy(clip); }
    }
}
