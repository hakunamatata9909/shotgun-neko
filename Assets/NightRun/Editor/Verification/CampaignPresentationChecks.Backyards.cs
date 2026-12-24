using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ShotgunNeko.World;
using UnityEngine;

namespace ShotgunNeko.Night.Editor
{
    public static partial class CampaignPresentationChecks
    {
        // Look for street-level positions that the cat can land on from a roof,
        // but which cannot see a single street crossing through the back alleys.
        static IEnumerator VerifyBackyards()
        {
            Check(city.Run.TryStartRun(),"B06 start live map inspection");
            city.enabled=false;
            player.ExternalInput=true;
            var source=Object.FindAnyObjectByType<GeneratedCityStage>();
            bool all=System.Environment.GetCommandLineArgs().Contains("-nekoFullSurvey");
            int trials=0,lost=0;
            for(int route=1;route<=(all?RunDirector.RouteCount:1);route++)
            for(int district=1;district<=city.Run.FinalStage;district++)
            {
                city.Enemies.Clear();
                city.Registry.Clear();
                player.BeginRun(new Pose(Intersection,Quaternion.identity));
                var layout=source.Build(district,RunDirector.SeedFor(RunDirector.RouteSeed(1887,route),district));
                var roads=layout.EnemySpawns;
                var blocked=new List<Vector3>();
                var path=new StringBuilder();
                int checkedCells=0;
                float x0=roads.Min(t=>t.x)-3f, z0=roads.Min(t=>t.z)-3f;
                float x1=roads.Max(t=>t.x)+3f, z1=roads.Max(t=>t.z)+3f;
                for(float z=z1;z>=z0;z-=.75f)
                {
                    for(float x=x0;x<=x1;x+=.75f)
                    {
                        var ground=new Vector3(x,layout.Spawn.position.y-.05f,z);
                        if(Physics.CheckCapsule(ground+Vector3.up*.31f,ground+Vector3.up*.75f,.28f,
                            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                        {
                            path.Append('#');
                            continue;
                        }
                        checkedCells++;
                        bool visible=false;
                        foreach(var p in roads)
                        {
                            var delta=ground-p;
                            if (delta.sqrMagnitude>17.6f*17.6f)continue;
                            if(delta.sqrMagnitude<.25f || !Physics.SphereCast(p+Vector3.up*.79f,.19f,delta.normalized,
                                out _,delta.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                            {
                                visible=true;
                                break;
                            }
                        }
                        char code=visible?'.':'!';
                        if(!visible)blocked.Add(ground);
                        path.Append(code);
                    }
                    path.AppendLine();
                }
                string grid=path.ToString();
                File.WriteAllText(Path.Combine(folder,$"district-{route}-{district}.txt"),grid);
                int reached=Reachable(grid);
                Check(reached==checkedCells,
                    $"B06 map {route} district {district} disconnected floor sites {checkedCells-reached}/{checkedCells}");
                Debug.Log($"SIGHT_SCAN route={route} district={district} samples={checkedCells} hidden={blocked.Count} crossings={roads.Count} xMin={x0:F2} zMax={z1:F2}");
                var chosen=new List<Vector3>();
                foreach(var p in blocked.OrderByDescending(b=>roads.Min(r=>(r-b).sqrMagnitude)))
                {
                    if (chosen.Count>=5) break;
                    if(chosen.Any(q=>(q-p).sqrMagnitude<9f*9f))continue;
                    chosen.Add(p);
                    player.BeginRun(new Pose(p+Vector3.up*.03f,Quaternion.identity));
                    city.Enemies.BeginStage(roads,73,new WaveSpec
                    {
                        machines=new[]{ActorPrefab("Patrol Drone")},maxAlive=3,spawnInterval=100
                    },district);
                    foreach(var road in roads.Where(r=>(r-p).sqrMagnitude>5f*5f)
                        .OrderBy(r=>(r-p).sqrMagnitude).Take(3)) city.Enemies.SpawnNormalAt(road);
                    var hunters=LivingMachines();
                    Check(hunters.Length==3,"B04 scout formation of three");
                    int i=0;
                    for (;i<600;i++)
                    {
                        TickAI(1);
                        if (hunters.Any(m=>m.Phase==MachinePhase.Warning))break;
                    }
                    ++trials;
                    if(i==600)lost++;
                    Debug.Log($"SIGHT_CHASE route={route} district={district} cat={p:F2} frames={i} ends={string.Join(";",hunters.Select(m=>m.transform.position.ToString("F1")))}");
                }
                yield return null;
            }
            Debug.Log($"SIGHT_END unreachable={lost} trials={trials}");
            Check(lost==0,"B04 all sampled back alleys allow a pursuit");
        }

        static int Reachable(string grid)
        {
            var rows=grid.Split(new[]{'\r','\n'},System.StringSplitOptions.RemoveEmptyEntries);
            int width=rows[0].Length, height=rows.Length;
            var open=new bool[width*height];
            for(int y=0;y<height;y++)
                for(int x=0;x<width;x++) open[y*width+x]=rows[y][x]!='#';
            var fringe=new Queue<int>();
            int start=System.Array.IndexOf(open,true);
            if (start<0) return 0;
            Visit(start);
            int count=0;
            while(fringe.Count!=0)
            {
                int i=fringe.Dequeue();
                ++count;
                if (i%width!=0) Visit(i-1);
                if (i%width+1<width) Visit(i+1);
                if (i>=width) Visit(i-width);
                if (i+width<open.Length) Visit(i+width);
            }
            return count;

            void Visit(int k)
            {
                if(!open[k])return;
                open[k]=false;
                fringe.Enqueue(k);
            }
        }
    }
}
