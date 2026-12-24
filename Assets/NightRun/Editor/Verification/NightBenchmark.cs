using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShotgunNeko.Night.Editor
{
    internal static class NightBenchmark
    {
        const int Warmup=42, Frames=128, Seed=1887;
        static readonly Action<int> IgnoreDamage = _=>{};
        sealed class Counters : IDisposable
        {
            public ProfilerRecorder draws=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count");
            public ProfilerRecorder triangles=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Triangles Count");
            public ProfilerRecorder gc=ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame");
            public ProfilerRecorder main=ProfilerRecorder.StartNew(ProfilerCategory.Internal,"Main Thread");
            public void Dispose(){draws.Dispose();triangles.Dispose();gc.Dispose();main.Dispose();}
        }
        sealed class SampleSet
        {
            public readonly double[] interval=new double[Frames], draws=new double[Frames], tris=new double[Frames],
                gc=new double[Frames],cpu=new double[Frames];
        }
        static double Read(ProfilerRecorder r)=>r.Valid?r.LastValue:-1;
        static double Metric(double[] data,double quantile)
        {
            var sorted=(double[])data.Clone();Array.Sort(sorted);
            return sorted[(int)Math.Ceiling(quantile*sorted.Length)-1];
        }
        internal static IEnumerator Measure(NightArena arena)
        {
            var player=arena.Player;
            if(arena.Current.Phase!=ShotgunNeko.Contracts.RunPhase.Combat)arena.TryStartRun();
            player.ExternalInput=true;arena.enabled=false;
            foreach(var actor in Object.FindObjectsByType<AlleyMachine>())actor.gameObject.SetActive(false);
            var phases=new[]{("roof-movement",0),("animated-duel",1),("five-machines",5),("mixed-ten",10)};
            var rows=new List<string>{"condition,pass,mesh_mode,enemies,seed,warmup,samples,frame_median_ms,frame_p95_ms,gc_median_bytes,gc_p95_bytes,draws_median,submitted_triangles_median,main_thread_counter_median_ms,active_machine_renderers,active_machine_triangles"};
            var camera=arena.WorldCamera;
            var meta=string.Join("\n",new[]{"Unity "+Application.unityVersion+"; "+SystemInfo.operatingSystem,SystemInfo.processorType,SystemInfo.graphicsDeviceName,
                $"Batch Editor Play Mode; {MarketDisplay.DefaultWorldHeight}p default world RenderTexture, uncapped, fixed 1/60 simulation; frame intervals use wall clock. Static seed 1887. ABBA order in every condition. Each phase is replayed on this build with both geometry variants. GPU duration unavailable. GC/counters include Editor overhead."});
            Directory.CreateDirectory(Path.Combine(NightVerification.Output,"Performance"));
            File.WriteAllText(Path.Combine(NightVerification.Output,"Performance/environment.txt"),meta);
            using(var stats=new Counters())
            foreach(var phase in phases)
            for(int pass=0;pass<4;pass++)
            {
                bool combined=pass==1||pass==2;
                NightSceneBuilder.SetBuildingBatching(combined);
                if(!MarketCatAuthoring.SetBenchmarkMesh(player,combined))
                    throw new InvalidOperationException("The paired comparison requires both original and optimized player meshes.");
                player.MoveToSpawn(new Pose(arena.SpawnPoint,Quaternion.identity));
                var actors=new List<AlleyMachine>();
                int actorTris=0,actorRenderers=0;
                for(int i=0;i<phase.Item2;i++)
                {
                    int index=i%10;
                    GameObject m=combined?Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(MachineAuthoring.PrefabPath(index))):MachineAuthoring.CreateBaseline(index);
                    var actor=m.GetComponent<AlleyMachine>();actors.Add(actor);
                    Vector3 home=arena.SpawnPoint+new Vector3(((i%3)-1)*1.45f,0,6+2*(i/3));home.y=0;
                    actor.Wake(home,Seed+13*i);
                    foreach(var render in m.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if(!render.enabled)continue;
                        var mesh=render.GetComponent<MeshFilter>()?.sharedMesh; if(!mesh)continue;
                        ++actorRenderers;for(int j=0;j<mesh.subMeshCount;j++)actorTris+=(int)(mesh.GetIndexCount(j)/3);
                    }
                }
                var samples=new SampleSet();double last=EditorApplication.timeSinceStartup;
                for(int tick=0;tick<Warmup+Frames;tick++)
                {
                    float x=Mathf.Sin(tick*.04f);
                    // Identical scripted lateral movement and camera direction; no pointer input or random attacks.
                    player.AimAt(arena.SpawnPoint+new Vector3(.5f,1.7f,13));
                    player.SetInput(new Vector2(x*.28f,0),tick==45,false,false);
                    for(int i=0;i<actors.Count;i++)actors[i].TickMotion(1f/60f,player.Position,IgnoreDamage);
                    yield return null;
                    double now=EditorApplication.timeSinceStartup;
                    if(tick>=Warmup)
                    {
                        int n=tick-Warmup;samples.interval[n]=(now-last)*1000;
                        samples.draws[n]=Read(stats.draws);samples.tris[n]=Read(stats.triangles);
                        samples.gc[n]=Read(stats.gc);samples.cpu[n]=Read(stats.main);
                    }
                    last=now;
                }
                if(phase.Item2==10&&pass<2)NightVerification.Capture(camera,"Performance/"+(combined?"optimized":"original"));
                foreach(var actor in actors)Object.DestroyImmediate(actor.gameObject);
                var row=string.Join(",",phase.Item1,pass+1,combined?"optimized":"original",phase.Item2,Seed,Warmup,Frames,
                    Metric(samples.interval,.5).ToString("F4",CultureInfo.InvariantCulture),Metric(samples.interval,.95).ToString("F4",CultureInfo.InvariantCulture),
                    Metric(samples.gc,.5),Metric(samples.gc,.95),Metric(samples.draws,.5),Metric(samples.tris,.5),
                    (Metric(samples.cpu,.5)/1e6).ToString("F4",CultureInfo.InvariantCulture),actorRenderers,actorTris);
                rows.Add(row);File.WriteAllLines(Path.Combine(NightVerification.Output,"Performance/paired.csv"),rows);
                Debug.Log("NEKO_BENCH "+row);
                NightVerification.Check(Metric(samples.interval,.5)>0&&Metric(samples.draws,.5)>0,"Captured "+phase.Item1+" paired run "+(pass+1),row);
                yield return null;
            }
            NightSceneBuilder.SetBuildingBatching(true);
        }
    }
}
