using System.Collections;
using System.Linq;
using ShotgunNeko.Contracts;
using ShotgunNeko.World;
using UnityEngine;

namespace ShotgunNeko.Night.Editor
{
    public static partial class CampaignPresentationChecks
    {
        static IEnumerator VerifyTreatGuide()
        {
            PlayArea(Vector3.zero,System.Array.Empty<Vector3>(),1,"Patrol Drone");
            var field=city.Rewards;
            var near=Intersection+new Vector3(1f,.36f,8f);
            var behind=Intersection+new Vector3(-3f,.36f,-18f);
            field.PlaceTreats(new[]{behind,near},1f,new System.Random(75));
            player.AimAt(Intersection+Vector3.forward*10);
            var mark=Item("Nearest snack").GetComponent<UnityEngine.UI.Text>();
            for(int i=0;i<4;i++) yield return null;
            Check(!mark.enabled && field.TreatCount==2,"B05 full health leaves recovery sites unmarked");
            player.TakeDamage(player.MaxHealth/2);
            for(int i=0;i<4;i++) yield return null;
            Check(mark.enabled && mark.text.Contains("츄르  9m"),"A06 flag the closest snack at half health ("+mark.text+")");
            var center=(Vector2)mark.rectTransform.parent.GetComponent<RectTransform>().rect.size*.5f;
            Vector2 delta=mark.rectTransform.anchoredPosition-center;
            Check(Mathf.Abs(delta.x)>85f || Mathf.Abs(delta.y)>36f,"A06 keep the reticle clear");
            Capture("treat");
            player.MoveToSpawn(new Pose(near-Vector3.up*.33f,Quaternion.identity));
            int h=player.Health;
            Check(field.CollectTreats()==1 && player.Health==h+field.TreatHeal && field.CollectTreats()==0 &&
                field.TreatCount==1,"A05/B05 one actual heal consumes just the touched snack");
            yield return null;
            Check(!mark.enabled,"A06 hide the marker when a treat restores health above half");
            player.TakeDamage(field.TreatHeal);
            for(int i=0;i<6;i++)yield return null;
            Canvas.ForceUpdateCanvases();
            var indicators=display.GetComponentInChildren<EnemyEdgeIndicators>();
            var geo=indicators.canvasRenderer.GetMesh();
            Check(!mark.enabled && geo && geo.vertexCount==22,
                $"A06 arrow and a plus for the remaining offscreen snack ({(geo?geo.vertexCount:0)} vertices)");
            Capture("treat-edge");
            field.ClearTreats();
            yield return null;
            Canvas.ForceUpdateCanvases();
            geo=indicators.canvasRenderer.GetMesh();
            Check(!mark.enabled && (!geo || geo.vertexCount==0),"B05 removing the site removes its arrow");
        }

        static (int helper, int drone, AlleyMachine worker) NeedService(bool hurt = true)
        {
            player.BeginRun(new Pose(Intersection+Vector3.up*.04f,Quaternion.identity));
            city.Enemies.BeginStage(System.Array.Empty<Vector3>(),520,new WaveSpec
            {
                machines=new[] {ActorPrefab("Sign Mender"),ActorPrefab("Patrol Drone")},
                maxAlive=2, spawnInterval=99
            },stage:2);
            int source=city.Enemies.SpawnNormalAt(Intersection+new Vector3(-1.55f,0,8));
            int target=city.Enemies.SpawnNormalAt(Intersection+new Vector3(1.55f,0,9.5f));
            if (hurt) city.Registry.ApplyShotgunHit(target,3);
            TickAI(33);
            return (source,target,LivingMachines().Single(m=>m.Kind==MachineKind.Mender));
        }

        static bool ActiveLine(AlleyMachine worker) => worker.GetComponentsInChildren<LineRenderer>()
            .Any(line=>line.enabled && line.name=="Attack outline" && line.positionCount==13);

        static IEnumerator VerifyServices()
        {
            var intact = NeedService(false);
            Check(intact.worker.Phase == MachinePhase.Tracking && !ActiveLine(intact.worker),
                "B04 menders do not stall near an undamaged machine");
            var (helper,drone,worker) = NeedService();
            Check(worker.Phase==MachinePhase.Mending && ActiveLine(worker) &&
                city.Enemies.TryGetHealth(drone,out int before) && before==1,
                "B04 repair channel has a visible lead and no advance heal");
            player.AimAt(Intersection+Vector3.up+Vector3.forward*6f);
            TickAI(19);
            yield return null;
            Capture("mending");
            TickAI(54);
            Check(city.Enemies.TryGetHealth(drone,out int after) && after==3 && !ActiveLine(worker),
                $"B04 uninterrupted repair restored 2 HP once, now {after}");
            city.Registry.ApplyShotgunHit(drone,1);
            TickAI(175);
            Check(city.Enemies.TryGetHealth(drone,out int left) && left==2 && worker.Phase!=MachinePhase.Mending,
                "B04 one helper and one receiver cannot create a healing loop");

            (helper,drone,worker) = NeedService();
            Check(city.Registry.ApplyShotgunHit(helper,1)==HitResult.Damaged && !ActiveLine(worker),
                "B04 shooting the mender interrupts the channel immediately");
            TickAI(90);
            Check(city.Enemies.TryGetHealth(drone,out left) && left==1,
                "B04 a broken channel cannot deliver deferred HP");

            (helper,drone,worker) = NeedService();
            var shutter = Box("Insulating stall",new Vector3(0,1.8f,8),new Vector3(.36f,3.6f,10));
            TickAI(1);
            Check(!ActiveLine(worker) && worker.Phase!=MachinePhase.Mending,
                "B04 a stall between the machines breaks the cable");
            shutter.SetActive(false);
            Object.Destroy(shutter);
            (helper,drone,worker) = NeedService();
            Check(city.Registry.ApplyShotgunHit(drone,2)==HitResult.Killed && !ActiveLine(worker),
                "B04 the receiver cannot survive a fatal hit");
            int old = drone;
            (helper,drone,worker) = NeedService(false);
            TickAI(78);
            Check(drone!=old && !city.Registry.IsLive(old) && city.Enemies.TryGetHealth(drone,out int hp) && hp==4,
                "B02 reusing machines cannot revive the old registration");

            PlayArea(Vector3.zero,System.Array.Empty<Vector3>(),1,"Post Glider");
            int tracker=city.Enemies.SpawnNormalAt(Intersection+Vector3.back*7f);
            var glider=LivingMachines().Single();
            var cut=typeof(AlleyMachine).GetMethod("StartCutoffStrike",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            cut.Invoke(glider,new object[]{Intersection+Vector3.forward*2.35f,.81f});
            TickAI(31);
            yield return null;
            Capture("intercept");
            Check(Item("Street warning").gameObject.activeInHierarchy && Read("Street hazard")=="길목 차단" &&
                Signs(glider)==1,"B04 off-camera glider shows its fixed landing zone and matching clock");
            city.Registry.ApplyShotgunHit(tracker,12);
            yield return null;
            Check(!Item("Street warning").gameObject.activeInHierarchy && Signs(glider)==0,
                "B04 destroying the attacker clears the warning and ground patch");

            PlayArea(Vector3.zero,System.Array.Empty<Vector3>(),1,"Post Glider");
            city.Enemies.SpawnNormalAt(Intersection+Vector3.back*6f);
            glider=LivingMachines().Single();
            cut.Invoke(glider,new object[]{Intersection,.81f});
            int health = player.Health;
            int jumpAt = -1;
            for (int i=0; i<54; i++)
            {
                if (jumpAt < 0 && Read("Street response").Contains("SPACE"))
                {
                    Capture("jump-intercept");
                    jumpAt = i+12;
                }
                player.SetInput(Vector2.zero,i==jumpAt,false,false);
                TickAI(1);
                yield return null;
            }
            Check(jumpAt>=12 && player.Health==health && glider.Phase==MachinePhase.CutoffImpact,
                $"A06 a 200 ms reaction to the street jump hint avoids damage, frame {jumpAt}");

            PlayArea(Vector3.zero,System.Array.Empty<Vector3>(),1,"Patrol Drone");
            player.AimAt(Intersection+Vector3.up+Vector3.forward*5f);
            for (int n=0; n<16; ++n) yield return null;
            city.Enemies.SpawnNormalAt(Intersection+Vector3.left*3f);
            var ghost=LivingMachines().Single();
            var volume = ghost.GetComponentInChildren<BoxCollider>();
            var part = ghost.GetComponentInChildren<MeshRenderer>();
            var original=part.sharedMaterial;
            var position = Vector3.Lerp(Camera.main.transform.position,player.Position+Vector3.up*.82f,.65f);
            ghost.transform.position+=position-volume.transform.TransformPoint(volume.center);
            yield return null;
            yield return null;
            Capture("foreground");
            Check(part.sharedMaterial!=original && part.sharedMaterial.renderQueue>2500 &&
                part.sharedMaterial.shader.name.EndsWith("Machine Camera Fade"),
                "A01 foreground drone uses a translucent silhouette");
            ghost.transform.position+=Vector3.right*4f;
            float timeout=Time.unscaledTime+.5f;
            while (Time.unscaledTime<timeout && part.sharedMaterial!=original) yield return null;
            Check(part.sharedMaterial==original, "A01 foreground silhouette clears after moving away");

            PlayArea(Vector3.zero,System.Array.Empty<Vector3>(),6,"Post Glider");
            for (int n=0; n<6; n++)
                city.Enemies.SpawnNormalAt(Intersection+Vector3.left*(8f+n*.02f));
            yield return null;
            Canvas.ForceUpdateCanvases();
            var directions=display.GetComponentInChildren<EnemyEdgeIndicators>();
            var arrowMesh=directions.canvasRenderer.GetMesh();
            int vertices=arrowMesh ? arrowMesh.vertexCount : 0;
            Check(vertices==6,$"A06 six threats on the same side share a single arrow ({vertices} vertices)");
        }
    }
}
