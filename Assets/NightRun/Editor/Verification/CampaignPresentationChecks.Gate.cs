using System.Collections;
using System.Linq;
using UnityEngine;

namespace ShotgunNeko.Night.Editor
{
    public static partial class CampaignPresentationChecks
    {
        static IEnumerator VerifyLastGate()
        {
            for(int trial=0;trial<6;trial++)
            {
                var press=OfferBoss(5);
                int id=city.Enemies.StageBossId;
                int hp=player.Health;
                yield return null;
                Check(press.BossMove==CompactorMove.DoublePulse && Signs(press)==1 &&
                    Read("Compactor name").Contains("최종"),
                    $"B08 final district opens the double wave {trial}. Move={press.BossMove}, signs={Signs(press)}, hud={Read("Compactor name")}");
                var sheet=press.GetComponentsInChildren<MeshRenderer>().Single(r=>r.enabled && r.name=="Pressure mark 0");
                var center=sheet.transform.position;
                var route=sheet.transform.forward;
                var goal=center+route*5.6f;
                var wall=trial==5 ? Box("Test awning",new Vector3(0,1.5f,3),new Vector3(4,3,.6f)) : null;
                int first=-1,second=-1;
                float high=0;
                bool reached=false;
                for(int tick=0;tick<260 && !press.Exposed;tick++)
                {
                    Vector2 cmd=Vector2.zero;
                    if (trial==1 && !reached)
                    {
                        Vector3 forward=Vector3.ProjectOnPlane(player.AimDirection,Vector3.up).normalized;
                        Vector3 offset=Vector3.ProjectOnPlane(goal-player.Position,Vector3.up);
                        cmd=new Vector2(Vector3.Dot(offset,Vector3.Cross(Vector3.up,forward)),Vector3.Dot(offset,forward));
                        cmd=Vector2.ClampMagnitude(cmd*.95f,1f);
                        reached=offset.magnitude<.34f;
                    }
                    if (trial>=2 && Read("Compactor timing").Contains("SPACE"))
                    {
                        if (first<0)
                        {
                            Check(Read("Compactor timing").Contains("첫 번째"),"A06 first jump cue is numbered");
                            first=tick+12;
                        }
                        else if (trial==2 && tick>first+32 && second<0)
                        {
                            Check(Read("Compactor timing").Contains("두 번째"),"A06 second jump cue is numbered");
                            second=tick+12;
                        }
                    }
                    player.SetInput(cmd,tick==first||tick==second,false,false);
                    yield return null;
                    TickAI(1);
                    high=Mathf.Max(high,player.Position.y);
                    if (tick==36 && trial==0) Capture("gate-tell");
                    if (tick==100 && trial==1) Capture("gate-safe");
                    if (tick==117 && trial==0) Capture("gate-wave");
                    if (tick==187 && trial==2) Capture("gate-return");
                    if (tick==167 && trial==3)
                    {
                        Check(first>0 && player.Health==hp,"B08 first wave cleared before cancelling the second");
                        Check(city.Registry.ApplyShotgunHit(id,999)==ShotgunNeko.Contracts.HitResult.Killed,
                            "B03 cancel an active second wave at the source");
                        hp=player.Health; // capture after any one-off compactor recovery
                        break;
                    }
                }
                Debug.Log($"FINAL_GATE trial={trial} peaks={high:F2} first={first} second={second} reached={reached} hits={hp-player.Health}");
                if (trial==3)
                {
                    TickAI(90);
                    Check(!city.Registry.IsLive(id) && Signs(press)==0 && player.Health==hp,
                        "B03/B08 retirement during the second wave clears the active mark and no further hit lands");
                    continue;
                }
                if (trial==4) Check(first>0 && player.Health==hp-2,"B08 the second wave hits on its own after the first is avoided");
                if (trial==5)
                {
                    Check(first<0 && player.Health==hp,"B08 no jump prompt or damage behind a wall");
                    Object.Destroy(wall);
                    yield return null;
                }
                Check(press.Exposed && Signs(press)==0 && Vector3.Dot(route,sheet.transform.forward)>.995f &&
                    (center-sheet.transform.position).sqrMagnitude<.01f, "B08 both waves hold the initial direction and retire together "+trial);
                if (trial==0)
                    Check(player.Health==hp-2,"B08 standing in both waves never doubles the penalty");
                if (trial==1)
                    Check(reached && player.Health==hp && high<.15f,"B08 walking into the open wedge avoids both fronts");
                if (trial==2)
                    Check(first>=12 && second>first+60 && high>.86f && player.Health==hp,
                        "A01/A06 two jumps with a 200 ms response time clear the two fronts");
            }
        }
    }
}

