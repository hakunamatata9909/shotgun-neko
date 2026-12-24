using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ShotgunNeko.ArtStudies;
using ShotgunNeko.Contracts;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShotgunNeko.Night.Editor
{
    public static class NightStreetChecks
    {
        const string Flag = "market.supplemental.street";
        const string Output = "ArtDrafts/NightRun/Street-checks.txt";
        static NightArena arena;
        static AlleyPlayer player;
        static readonly List<string> rows = new();
        static int failures;

        [MenuItem("Shotgun Neko/Verification/Street, pickups and shuffled facade routes")]
        public static void Run()
        {
            EditorSceneManager.OpenScene(NightSceneBuilder.ScenePath);
            SessionState.SetBool(Flag,true);
            EditorApplication.EnterPlaymode();
        }
        [InitializeOnLoadMethod] static void Listen() => EditorApplication.update += StartChecks;
        static void StartChecks()
        {
            if(!SessionState.GetBool(Flag,false)||!Application.isPlaying||Time.frameCount<4)return;
            SessionState.SetBool(Flag,false);
            failures=0;rows.Clear();
            try
            {
                arena=Object.FindAnyObjectByType<NightArena>();
                if(!arena) throw new Exception("Saved scene has no NightArena");
                player=arena.Player;player.ExternalInput=true;arena.AutoStart=false;
                rows.Add($"Unity {Application.unityVersion} Play Mode | saved scene {NightSceneBuilder.ScenePath}");
                rows.Add("NightArena review implementation of IWorldTargets/IRunFlow; AlleyPlayer IPlayer/ITraversalRules. Team B production integration is independent.");
                Check(arena is IWorldTargets && arena is IRunFlow && player is IPlayer && player is ITraversalRules &&
                    arena.SpeciesCount==10 && arena.WorldCamera,"Serialized player, camera, ten machines and both contract facades");
                Reset(7,0);
                Check(!arena.TreatAvailable,"0% churu on map entry");
                ClearOne();
                Check(!arena.TreatAvailable && arena.CatnipCount==0,"A regular death below the reward threshold makes neither churu nor catnip");
                Reset(7,1);
                Check(arena.TreatAvailable,"100% churu on map entry");
                Warp(arena.TreatPosition);
                Check(!arena.TryCollectTreat()&&arena.TreatAvailable&&player.Health==player.MaxHealth,"Full HP leaves churu available");
                int taken=player.TakeDamage(1);
                Check(taken==1&&arena.TryCollectTreat()&&player.Health==player.MaxHealth&&!arena.TreatAvailable&&!arena.TryCollectTreat(),
                    "One missing HP restored; churu consumed once");
                int boss=ReachBoss();
                Check(arena.TryGetRopeTarget(boss,out var target)&&arena.TryExecute(boss,target.Anchor)==ExecutionResult.Immune,
                    "Live stage boss rejects an otherwise eligible execution with Immune");
                int gains=0; Action<RunState> received = s=>{ if(s.Phase==RunPhase.ChoosingUpgrade)gains++; };
                arena.Changed+=received;
                Check(arena.ApplyShotgunHit(boss,1000)==HitResult.Killed&&arena.TryExecute(boss,target.Anchor)==ExecutionResult.Rejected&&
                    arena.ApplyShotgunHit(boss,1000)==HitResult.Rejected&&arena.CatnipCount==2&&arena.BossSpawnCount==1,
                    "Repeated boss hits and execution yield both the preserved mid-wave drop and one boss catnip");
                if(!arena.TryGetCatnipPosition(true,out var bossDrop))throw new Exception("Boss catnip position missing");
                player.TakeDamage(int.MaxValue);
                Warp(bossDrop);
                Check(arena.Current.Phase==RunPhase.GameOver&&arena.CatnipCount==0&&!arena.TryCollectCatnip()&&gains==0&&!arena.TryChooseUpgrade(1,0),
                    "Death before catnip leaves GameOver; deferred pickup and selection rejected");
                arena.Changed-=received;
                foreach(int seed in new[]{7,1887,6151}) CheckSeed(seed);
            }
            catch(Exception ex) {Check(false,ex.ToString());}
            Directory.CreateDirectory(Path.GetDirectoryName(Output));
            File.WriteAllLines(Output,rows);
            Debug.Log($"STREET_CHECKS_FINISHED {rows.Count} rows, failures={failures}");
            if(Application.isBatchMode)EditorApplication.Exit(failures==0?0:2);
            else EditorApplication.ExitPlaymode();
        }
        static void Check(bool okay,string message)
        {
            if(!okay)failures++;
            rows.Add((okay?"PASS":"FAIL")+" | "+message);
            if(!okay)Debug.LogError("STREET "+message);
        }
        static void Reset(int seed,float chance)
        {
            if(arena.Current.Phase==RunPhase.Combat)player.TakeDamage(int.MaxValue);
            var so=new SerializedObject(arena);
            so.FindProperty("treatChance").floatValue=chance;
            so.FindProperty("citySeed").intValue=seed;
            so.ApplyModifiedPropertiesWithoutUndo();
            if(!arena.TryStartRun())throw new Exception("Run start failed from "+arena.Current.Phase);
        }
        static void Warp(Vector3 point) => player.MoveToSpawn(new Pose(point,Quaternion.identity));
        static void ClearOne()
        {
            int id=arena.SpawnMachine(0,new Vector3(0,0,44));
            if(arena.ApplyShotgunHit(id,999)!=HitResult.Killed)throw new Exception("Fresh machine rejected a lethal shot");
        }
        static int ReachBoss()
        {
            int threshold=arena.Current.Stage==1?8:20;
            while(arena.Kills<threshold-1)ClearOne();
            Check(!arena.TryGetCatnipPosition(false,out _),$"Wave {arena.Current.Stage}: no mid-wave catnip one kill before {threshold}");
            ClearOne();
            Check(arena.TryGetCatnipPosition(false,out _)&&arena.CatnipCount==1,$"Wave {arena.Current.Stage}: exactly one mid-wave drop at {threshold} kills");
            while(arena.Kills<49)ClearOne();
            ClearOne();ClearOne();
            if(arena.BossSpawnCount!=1||arena.CatnipCount!=1)throw new Exception("49+2 deaths did not schedule one boss and retain the mid-wave catnip");
            foreach(var machine in Object.FindObjectsByType<AlleyMachine>())
                if(machine.IsBoss && arena.TryGetTargetId(machine.GetComponent<BoxCollider>(),out int id))return id;
            throw new Exception("Stage boss not registered");
        }
        static void CheckSeed(int seed)
        {
            Reset(seed,1);
            int previousOffer=0, expectedCapacity=2;
            for(int stage=1;stage<=10;stage++)
            {
                if(arena.Current.Stage!=stage||arena.Current.Wave!=1)throw new Exception("Unexpected stage/wave in transition");
                var buildings=Object.FindObjectsByType<RopeSwingSurface>();
                if(Object.FindObjectsByType<RopeSign>().Length!=0)throw new Exception("A retired sign is present");
                if(previousOffer!=0 && arena.TryChooseUpgrade(previousOffer,0))throw new Exception("Old offer survived");
                var off=new List<GameObject>();
                foreach(var machine in Object.FindObjectsByType<AlleyMachine>())
                {
                    off.Add(machine.gameObject);
                    machine.gameObject.SetActive(false);
                }
                Physics.SyncTransforms();
                var graph=FixedGraph(buildings);
                Check(graph.reached==buildings.Length, $"Seed {seed} stage {stage}: {graph.reached}/{buildings.Length} buildings reachable from spawn through sampled facades; directed traversable edges {graph.edges}{graph.missing}");
                foreach(var obj in off)obj.SetActive(true);
                Physics.SyncTransforms();
                int boss=ReachBoss();
                if(arena.ApplyShotgunHit(boss,999)!=HitResult.Killed)throw new Exception("Boss hit rejected");
                for(int reward=0;reward<2;reward++)
                {
                    if(!arena.TryGetCatnipPosition(reward==1,out var drop))throw new Exception("Reward position missing");
                    Warp(drop);
                    if(!arena.TryCollectCatnip())throw new Exception("Valid catnip not collected");
                    var offer=arena.Current.Offer;
                    if(offer.Options.Count!=3||offer.Options.Select(o=>o.Kind).Distinct().Count()!=3)throw new Exception("Expected three distinct rewards");
                    int choice=(stage+reward)%3;
                    var option=offer.Options[choice];
                    if(option.Kind==UpgradeKind.MagazineCapacity)expectedCapacity+=option.Amount;
                    if(!arena.TryChooseUpgrade(offer.Id,choice)||arena.TryChooseUpgrade(offer.Id,(choice+1)%3))throw new Exception("Offer consumption inconsistent");
                    if(reward==0&&(arena.Current.Stage!=stage||arena.CatnipRewardsChosen!=1||arena.CatnipCount!=1))
                        throw new Exception("The first reward did not preserve the current wave");
                    previousOffer=offer.Id;
                }
                if(stage<10&& (arena.Kills!=0||arena.BossSpawnCount!=0||
                    arena.TryGetRopeTarget(boss,out _)||player.Capacity!=expectedCapacity))throw new Exception("New city state or IDs incorrect");
            }
            Check(arena.Current.Phase==RunPhase.Cleared&&player.Capacity==expectedCapacity,$"Seed {seed}: twenty rewards across ten waves, old callbacks rejected, ending reached");
        }
        static (int reached,int edges,string missing) FixedGraph(RopeSwingSurface[] buildings)
        {
            var points=new List<(Vector3 body,Vector3 anchor,RopeSwingSurface owner)>();
            foreach(var building in buildings)
            foreach(float offset in new[]{-2.1f,0f,2.1f})
            foreach(float y in new[]{1.45f,2.55f})
            {
                float dir=Mathf.Sign(building.transform.position.x);
                Vector3 origin=new(0,y,building.transform.position.z+offset);
                if(Physics.Raycast(origin,Vector3.right*dir,out var hit,12,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                    hit.collider.GetComponentInParent<RopeSwingSurface>()==building)
                    points.Add((hit.point+hit.normal*(player.PlayerRadius+.24f),hit.point,building));
            }
            int start=points.Count;
            points.Add((player.Position+Vector3.up*(player.PlayerHeight*.5f+.07f),Vector3.zero,null));
            var visited=new bool[start+1];
            var queue=new Queue<int>();queue.Enqueue(start);visited[start]=true;
            var found=new HashSet<RopeSwingSurface>();
            int links=0;
            while(queue.Count>0)
            {
                int from=queue.Dequeue();
                for(int to=0;to<start;to++)
                {
                    if(from==to)continue;
                    Vector3 line=points[to].anchor-points[from].body;
                    if(line.magnitude>player.MaxRopeRange)continue;
                    if(Obstructed(Physics.RaycastAll(points[from].body,line.normalized,line.magnitude-.035f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)))continue;
                    Vector3 travel=points[to].body-points[from].body;
                    float radius=player.PlayerRadius;
                    Vector3 half=Vector3.up*(player.PlayerHeight*.5f-radius);
                    if(Obstructed(Physics.CapsuleCastAll(points[from].body-half,points[from].body+half,radius,travel.normalized,
                        travel.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)))continue;
                    links++;
                    if(!visited[to]){found.Add(points[to].owner);visited[to]=true;queue.Enqueue(to);}
                }
            }
            var absent=new List<string>();
            foreach(var building in buildings)if(!found.Contains(building))absent.Add(building.name);
            return(found.Count,links,absent.Count>0?" | missing "+string.Join(", ",absent):"");
        }
        static bool Obstructed(RaycastHit[] hits)
        {
            foreach(var hit in hits)
                if(!hit.collider.transform.IsChildOf(player.transform))return true;
            return false;
        }
    }
}
