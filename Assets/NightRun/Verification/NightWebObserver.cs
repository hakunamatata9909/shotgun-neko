#if UNITY_WEBGL && NEKO_WEB_OBSERVE && !UNITY_EDITOR
using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ShotgunNeko.Night
{
    // Read-only browser verification. Installed only when explicitly requested in the URL.
    public sealed class NightWebObserver : MonoBehaviour
    {
        NightArena arena;
        AlleyPlayer player;
        Camera worldCamera;
        float nextSample;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (!Application.absoluteURL.Contains("neko-observe=1")) return;
            new GameObject("Input verification reader").AddComponent<NightWebObserver>();
        }

        void Update()
        {
            if (Time.unscaledTime < nextSample) return;
            nextSample = Time.unscaledTime + 0.25f;
            if (!arena) arena = FindAnyObjectByType<NightArena>();
            if (!arena || !arena.Player) return;
            if (!player) { player = arena.Player; player.Feedback += Feedback; }
            if (!worldCamera) worldCamera = Camera.main;
            Vector3 p = player.Position;
            Vector3 wallView = worldCamera ? worldCamera.WorldToViewportPoint(arena.PracticeWall) : Vector3.zero;
            Vector3 dir=worldCamera ? worldCamera.transform.forward : Vector3.forward;
            var row = FormattableString.Invariant(
                $"NEKO_WEB phase={arena.Current.Phase} stage={arena.Current.Stage} kills={arena.Kills} live={arena.LiveCount} hp={player.Health} ammo={player.Ammo} rope={(player.SurfaceSwing ? -1 : player.RopeTargetId)} grounded={(player.Grounded?1:0)} lock={(player.PointerLocked?1:0)} p={p.x:F2},{p.y:F2},{p.z:F2} view={dir.x:F3},{dir.y:F3},{dir.z:F3} wall={wallView.x:F3},{wallView.y:F3},{wallView.z:F2} motion={player.MotionLabel} cooldown={player.RopeCooldownRemaining:F2} catnip={arena.CatnipCount} rewards={arena.CatnipRewardsChosen}");
            Debug.Log(row);
            if (lastSpecies != arena.SelectedSpecies)
            {
                lastSpecies = arena.SelectedSpecies;
                Debug.Log("NEKO_SELECTED " + lastSpecies);
            }
        }

        void OnDestroy() { if (player) player.Feedback -= Feedback; }
        void Feedback(string cue) { Debug.Log("NEKO_INPUT " + cue); }
        int lastSpecies = -99;
    }
}
#endif
