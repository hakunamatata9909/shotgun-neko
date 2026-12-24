using System.Linq;
using UnityEngine;

namespace ShotgunNeko.Night.Editor
{
    public static partial class CampaignPresentationChecks
    {
        // Trace straight and oblique approaches with the cat near solid walls.
        // These use the normal pursuit map and movement motors, not a mock agent.
        static void VerifyWallPursuit()
        {
            var back=Box("Closed end of street",new Vector3(0,2,-.77f),new Vector3(25,4,1));
            var side=Box("Corner to the left",new Vector3(-.77f,2,4),new Vector3(1,4,10));
            var block=Box("Turn into the alley",new Vector3(4,2,3f),new Vector3(4,4,7.9f));
            int warnings=0;
            try
            {
                for(int trial=0;trial<5;trial++)
                {
                    bool bend=trial>=3;
                    bool boss=trial==2 || trial==4;
                    side.SetActive(trial>0);
                    block.SetActive(bend);
                    Physics.SyncTransforms();
                    Vector3 source=bend ? new Vector3(9,0,1) : new Vector3(0,0,13);
                    var corners=bend ? new[]{new Vector3(9,0,1),new Vector3(9,0,9),new Vector3(1,0,9)} :
                        new[]{new Vector3(.44f,0,7),new Vector3(.44f,0,15),new Vector3(8,0,7)};
                    PlayArea(Vector3.zero,corners,1,"Patrol Drone");
                    if(boss) city.Enemies.SpawnStageBoss(Intersection+source);
                    else city.Enemies.SpawnNormalAt(Intersection+source);
                    var hunter=LivingMachines().Single();
                    var obstacles=new[]{back,side,block}.Where(g=>g.activeSelf)
                        .Select(g=>g.GetComponent<Collider>().bounds).ToArray();
                    bool hitWall=false;
                    float min=100;
                    int i=0;
                    for(;i<600;i++)
                    {
                        TickAI(1);
                        var p=hunter.transform.position-Intersection;
                        // Only the finite wall segment is solid. The open lane
                        // beyond its end is a legal approach from the side.
                        foreach (Bounds bounds in obstacles)
                            if (bounds.Contains(hunter.transform.position+Vector3.up*.21f))
                            {
                                if (!hitWall) Debug.LogWarning($"WALL_CLIP trial={trial} t={i} pos={p:F3} obstacle={bounds}");
                                hitWall=true;
                            }
                        p.y=0;
                        min=Mathf.Min(min,p.magnitude);
                        if (hunter.Phase==MachinePhase.Warning)
                        {
                            warnings++;
                            break;
                        }
                    }
                    Debug.Log($"WALL_TRAIL trial={trial} t={i/60f:F2} boss={boss} closest={min:F2} wall={hitWall} end={hunter.transform.position-Intersection:F2}");
                    Check(!hitWall,"B04 walls remain solid while tracking "+trial);
                }
            }
            finally
            {
                foreach(var wall in new[]{back,side,block})
                {
                    wall.SetActive(false);
                    Object.Destroy(wall);
                }
                Physics.SyncTransforms();
            }
            Check(warnings==5,$"B04 both sizes close on the cat at a wall or the end of an alley. Approaches={warnings}/5");
        }
    }
}
