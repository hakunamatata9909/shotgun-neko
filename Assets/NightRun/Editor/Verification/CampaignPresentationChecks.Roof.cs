using System.Collections;
using System.Linq;
using UnityEngine;

namespace ShotgunNeko.Night.Editor
{
    public static partial class CampaignPresentationChecks
    {
        static IEnumerator VerifyRoofTiming()
        {
            var block=Box("Training roof",Vector3.up*2.15f,new Vector3(7,4.3f,7));
            block.AddComponent<RopeSwingSurface>();
            // Compare a premature press against reacting 200 ms after the actual HUD cue.
            for(int trial=0;trial<2;trial++)
            {
                PlayArea(Vector3.up*4.3f,new[]{Vector3.forward*6f},1,"Patrol Drone");
                city.Enemies.SpawnNormalAt(Intersection+Vector3.forward*6f);
                var drone=LivingMachines().Single();
                player.SetInput(Vector2.zero,false,false,false);
                player.AimAt(Intersection+Vector3.forward*10f+Vector3.up*2.2f);
                for(int n=0;n<6;n++) yield return null;
                int hp=player.Health;
                UntilPhase(drone,MachinePhase.RoofWarning,260);
                yield return null;
                int cue=-1,press=-1;
                float peak=0;
                for (int tick=0;tick<70 && drone.Phase==MachinePhase.RoofWarning;tick++)
                {
                    if (cue<0 && Read("Street response").Contains("SPACE") &&
                        Item("Street warning").gameObject.activeInHierarchy)
                    {
                        cue=tick;
                        if (trial==1) Capture("roof-evade");
                    }
                    bool jump=trial==0 ? tick==0 : cue>=0 && tick==cue+12;
                    if (jump) press=tick;
                    player.SetInput(Vector2.zero,jump,false,false);
                    yield return null;
                    TickAI(1);
                    peak=Mathf.Max(peak,player.Position.y-4.3f);
                }
                Debug.Log($"ROOF_TIMING trial={trial} cue={cue} press={press} peak={peak:F2} height={player.Position.y-4.3f:F2} damage={hp-player.Health}");
                Check(peak>.8f && press>=0 && hp-player.Health==(trial==0 ? 1 : 0) &&
                    drone.Phase==MachinePhase.RoofImpact && (trial==0 || cue>=0),
                    "A01/B04 timed roof jump response "+trial);
            }
            // Above a clear street a flyer exposes itself during the warning.
            // An awning prevents this route. The floor marker still works.
            for(int trial=0;trial<4;trial++)
            {
                Vector3 street=Vector3.forward*12f;
                string kind=trial==1 ? "Post Glider" : "Patrol Drone";
                var cover=trial==2 ? Box("Over street",new Vector3(0,3.1f,10.2f),new Vector3(13,.18f,12)) : null;
                PlayArea(Vector3.up*4.3f,new[]{street},1,kind);
                int id=city.Enemies.SpawnNormalAt(Intersection+street);
                var drone=LivingMachines().Single();
                player.SetInput(Vector2.zero,false,false,false);
                for (int n=0;n<4;n++) yield return null;
                UntilPhase(drone,MachinePhase.RoofWarning,260);
                var from=drone.transform.position;
                TickAI(25);
                Physics.SyncTransforms();
                Vector3 above=drone.transform.position;
                bool lifted=above.y>5f;
                Debug.Log($"ROOF_FLIGHT trial={trial} from={from} above={above}");
                Check(lifted==(trial!=2) && Vector3.ProjectOnPlane(above-from,Vector3.up).sqrMagnitude<.001f,
                    "B02 open flight only, no horizontal teleport "+trial);
                player.AimAt(drone.Anchor);
                yield return null;
                if(trial==0)
                {
                    Capture("rooftop-patrol");
                    Check(player.HasAimTarget && player.AimKind==ShotgunNeko.Contracts.TargetKind.Machine,
                        "A04 raised machine can be caught by the regular rope");
                    Check(city.Registry.ApplyShotgunHit(id,1)==ShotgunNeko.Contracts.HitResult.Damaged &&
                        drone.Phase==MachinePhase.Staggered,"B04 interrupt a roof mark before impact");
                    TickAI(47);
                    Check(city.Registry.IsLive(id) && drone.transform.position.y<2f &&
                        player.Health==player.MaxHealth,"B02 interrupted flight returns to the street with the same ID");
                }
                else if(trial==3)
                {
                    player.SetInput(Vector2.zero,false,false,true);
                    yield return null;
                    player.SetInput(Vector2.zero,false,false,false);
                    yield return null;
                    bool broken=drone.Phase==MachinePhase.Staggered || !city.Registry.IsLive(id);
                    Debug.Log($"ROOF_FIRE hits={player.LastVolleyPelletsHit} ammo={player.Ammo} state={drone.Phase} hp={player.Health}");
                    TickAI(45);
                    Check(player.Ammo==1 && player.LastVolleyPelletsHit>0 && broken &&
                        player.Health==player.MaxHealth,"A03 ordinary direct hit stops the visible spotter and the mark");
                }
                else
                {
                    UntilPhase(drone,MachinePhase.RoofImpact);
                    Check(player.Health==player.MaxHealth-1,"B04 one unchanged roof impact "+trial);
                    UntilPhase(drone,MachinePhase.Tracking);
                    Check((drone.transform.position-from).sqrMagnitude<.001f,"B02 return down the same clear path "+trial);
                }
                if(cover){cover.SetActive(false);Object.Destroy(cover);}
            }
            block.SetActive(false);
            Object.Destroy(block);

            // Aim steeply down while backed against a rooftop structure. Record
            // the shortest orbit, including the corner shared by the two walls.
            var platform=Box("Occupied roof",Vector3.up*2.15f,new Vector3(8,4.3f,8));
            var east=Box("Stairs to the right",new Vector3(.85f,6,0),new Vector3(1,5,7));
            var rear=Box("Stairs behind",new Vector3(0,6,-.85f),new Vector3(7,5,1));
            var lens=System.Array.Find(Object.FindObjectsByType<Camera>(), c=>c.targetTexture) ?? Camera.main;
            GameObject overhang=null;
            for (int test=0;test<4;test++)
            {
                PlayArea(Vector3.up*4.3f,System.Array.Empty<Vector3>(),1,"Patrol Drone");
                player.SetInput(Vector2.zero,false,false,false);
                for (int i=0;i<10;i++)yield return null;
                float angle=60f+Mathf.Min(test,2)*12;
                if(test==3)overhang=Box("Low roof",new Vector3(0,6.3f,0),new Vector3(4,.2f,4));
                var pitch=typeof(AlleyPlayer).GetField("pitch",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                pitch.SetValue(player,angle);
                for(int i=0;i<12;i++)yield return null;
                float y=lens.transform.position.y-player.Position.y;
                Debug.Log($"ROOF_VIEW pitch={angle} lens={lens.transform.position-player.Position} height={y:F2}");
                Capture("corner-"+test);
                var p=lens.transform.position-player.Position;
                Check(p.x<.24f && p.z>-.24f && (test<3 ? y>2.6f : y<1.8f && y>.6f) &&
                    Vector3.Angle(lens.transform.forward,player.AimDirection)<.01f,
                    "A01 upward camera slide respects the ceiling and aim "+test);
            }
            foreach(var part in new[]{east,rear,platform,overhang})
            {
                part.SetActive(false);
                Object.Destroy(part);
            }
        }
    }
}

