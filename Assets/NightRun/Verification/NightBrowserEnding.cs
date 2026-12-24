#if UNITY_WEBGL && NEKO_WEB_VERIFY_ENDING && !UNITY_EDITOR
using System.Collections;
using System.Linq;
using ShotgunNeko.Contracts;
using UnityEngine;

namespace ShotgunNeko.Night
{
    // Compiled exclusively into the separate verification player. The distributable omits this type.
    // Uses public game contracts; no direct writes to kills, stage, offer, or live health.
    public sealed class NightBrowserEnding : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (!Application.absoluteURL.Contains("neko-end-run=1")) return;
            new GameObject("Browser contract progression").AddComponent<NightBrowserEnding>();
        }
        IEnumerator Start()
        {
            var arena=FindAnyObjectByType<NightArena>();
            if(!arena)yield break;
            for(int i=0;i<90;i++)yield return null;
            if(arena.Current.Phase==RunPhase.Intro)arena.TryStartRun();
            var player=arena.Player;
            for(int stage=1;stage<=10;stage++)
            {
                if(arena.Current.Stage!=stage || arena.Current.Phase!=RunPhase.Combat)yield break;
                Vector3 pen=arena.SpawnPoint+Vector3.forward*7;pen.y=0;
                for(int i=0;i<50;i++)
                {
                    int target=arena.SpawnMachine(i%10,pen);
                    if(arena.ApplyShotgunHit(target,10000)!=HitResult.Killed)yield break;
                    if(i%4==3)yield return null;
                }
                if(arena.Kills<50 || arena.BossSpawnCount!=1)yield break;
                int bossId=0;
                foreach(var machine in FindObjectsByType<AlleyMachine>(FindObjectsInactive.Exclude))
                    if(machine.IsBoss && arena.TryGetTargetId(machine.GetComponentInChildren<Collider>(),out bossId))break;
                if(bossId<=0 || arena.ApplyShotgunHit(bossId,10000)!=HitResult.Killed || arena.CatnipCount!=2)yield break;
                for(int reward=0;reward<2;reward++)
                {
                    if(!arena.TryGetCatnipPosition(reward==1,out var drop))yield break;
                    player.MoveToSpawn(new Pose(drop-Vector3.up*.48f,Quaternion.identity));
                    for(int i=0;i<3;i++)yield return null;
                    var offer=arena.Current.Offer;
                    if(offer==null || offer.Options.Count!=3 || offer.Options.Select(option=>option.Kind).Distinct().Count()!=3 ||
                        !arena.TryChooseUpgrade(offer.Id,(stage+reward)%3))yield break;
                    Debug.Log($"NEKO_CONTRACT_REWARD {stage} {reward+1}");
                }
                Debug.Log("NEKO_CONTRACT_STAGE "+stage);
                for(int i=0;i<3;i++)yield return null;
            }
            if(arena.Current.Phase==RunPhase.Cleared)Debug.Log("NEKO_CONTRACT_CLEARED");
        }
    }
}
#endif
