using System;
using System.Collections;
using System.Linq;
using ShotgunNeko.Contracts;
using UnityEngine;
using UnityEngine.UI;

namespace ShotgunNeko.Night.Editor
{
    public static partial class CampaignPresentationChecks
    {
        static void Accept(UpgradeKind kind, int stack=1)
        {
            Check(player.TryApplyUpgrade(new UpgradeOption(kind, stack)), $"A06 acquire {kind} x{stack}");
        }

        static void ClearLane() => PlayArea(Vector3.zero, Array.Empty<Vector3>(), 12, "Patrol Drone");
        static IEnumerator VerifyFirework(bool checkReuse=true)
        {
            ClearLane();
            Accept(UpgradeKind.AirFireworks);
            Accept(UpgradeKind.CloudStep);
            int cast = city.Enemies.SpawnNormalAt(Intersection+Vector3.forward*5.7f);
            TickAI(22);
            for (int i=0; i<5; ++i) yield return null;
            Check(city.Registry.TryGetRopeTarget(cast,out var marked),"A04 aerial firework setup");
            player.AimAt(marked.Anchor);
            for (int i=0; i<125 && city.Registry.IsLive(cast); i++)
            {
                player.SetInput(Vector2.zero,player.Kicking || i==20,true,false);
                yield return null;
            }
            player.SetInput(Vector2.zero,false,false,false);
            for(int i=0; i<10; i++) yield return null;
            Check(player.AirShotWindow>0 && !player.Grounded && city.Enemies.Kills==1,
                "A04 spring starts the one-second firework window");

            player.SetInput(Vector2.zero,true,false,false);
            yield return null;
            Check(!player.CloudAvailable && player.AirChain==1 && player.RopeCooldownRemaining>0f,
                "A02 launch counts once, cloud is spent and the kick is still on cooldown");
            var origin=Intersection+Vector3.forward*10f;
            int centerId=city.Enemies.SpawnNormalAt(origin);
            int edgeId=city.Enemies.SpawnNormalAt(origin+Vector3.right*2.4f);
            int outsideId=city.Enemies.SpawnNormalAt(origin+Vector3.right*5.8f);
            int blockedId=city.Enemies.SpawnNormalAt(origin+Vector3.left*2.4f);
            var wall=Box("Firework barrier",new Vector3(-1.3f,1.8f,10),new Vector3(.22f,3.6f,2.6f));
            TickAI(20);
            Physics.SyncTransforms();
            Check(city.Registry.TryGetRopeTarget(centerId,out var aim) && city.Registry.IsLive(edgeId) &&
                city.Registry.IsLive(outsideId) && city.Registry.IsLive(blockedId),
                "B03 group, witness and shielded machine are live");
            player.AimAt(aim.Anchor);
            player.SetInput(Vector2.zero,false,false,true);
            yield return null;
            Check(!city.Registry.IsLive(centerId) && !city.Registry.IsLive(edgeId) &&
                city.Registry.IsLive(outsideId) && city.Registry.IsLive(blockedId) && city.Enemies.Kills==3 &&
                player.LastFireworkHits==1 && player.LastVolleyTargets==1 && player.GoldenShellReady,
                $"A05 first air hit splashes only one visible neighbour, contacts {player.LastVolleyTargets}, affected {player.LastFireworkHits}, kills {city.Enemies.Kills}");
            Check(player.CloudAvailable && player.AirChain==2 && player.BestAirChain==2 &&
                player.RopeCooldownRemaining==0f && player.CyclingShot,
                "A02/A05 one air finish restores the rope and cloud while the shot continues cycling");
            for(int i=0;i<9;i++)yield return null;
            Capture("firework");
            player.SetInput(Vector2.zero,true,false,false);
            yield return null;
            Check(!player.CloudAvailable && player.Velocity.y>4 && player.AirChain==2,
                "A05 rewarded cloud is usable and never scores by itself");
            Check(FireworkAt(blockedId, outsideId)==0 && city.Registry.IsLive(blockedId) &&
                city.Registry.IsLive(outsideId),"B03 direct targets take no collateral");
            Check(city.Registry.TryGetRopeTarget(outsideId,out var onward),"A02 an airborne follow-up has another real target");
            player.AimAt(onward.Anchor);
            for(int tick=0;tick<105 && player.AirChain<3;tick++)
            {
                player.SetInput(Vector2.zero,player.ReelingMachine,true,false);
                yield return null;
            }
            player.SetInput(Vector2.zero,false,false,false);
            Check(player.AirChain==3 && !city.Registry.IsLive(outsideId) && player.BestAirChain==3,
                "A02 a second real reel and kick before touching the floor extends the chain");
            yield return null;
            Capture("air-triple");
            for(int tick=0;tick<135 && !player.Grounded;tick++)yield return null;
            Check(player.Grounded && player.AirChain==0 && player.BestAirChain==3,
                "A05 landing closes this chain and keeps its best");
            wall.SetActive(false);
            UnityEngine.Object.Destroy(wall);
            Check(FireworkAt(centerId)==0 && city.Registry.IsLive(blockedId),
                "B03 a stale firework origin cannot apply the impact again");
            if(!checkReuse) yield break;
            ClearLane();
            Check(player.LastFireworkHits==0 && FireworkAt(blockedId)==0,"B03 clearing a city revokes old firework IDs");
        }

        static int FireworkAt(params int[] ids) =>
            city.Registry.BurstFireworks(ids,AlleyPlayer.FireworkRadius,AlleyPlayer.FireworkDamage);

        static IEnumerator VerifyCards()
        {
            var method = typeof(UpgradeOffer).GetMethod("Draw",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            var draw = (Func<int,System.Random,Func<UpgradeKind,int>,bool,UpgradeOffer>)method.CreateDelegate(
                typeof(Func<int,System.Random,Func<UpgradeKind,int>,bool,UpgradeOffer>));
            var random = new System.Random(1772);
            var kinds = (UpgradeKind[])Enum.GetValues(typeof(UpgradeKind));
            int valid = 0;
            var seen = new System.Collections.Generic.HashSet<UpgradeKind>();
            for (int i=1; i<=1500; i++)
            {
                var level = kinds.Select(_ => i%3==0 ? 0 : random.Next(3)).ToArray();
                int ReadLevel(UpgradeKind k) => level[(int)k];
                var offer = draw(i,random,ReadLevel,i%3==0);
                bool mix = i%3!=0 || (offer.Options.Any(o=>o.Group is UpgradeGroup.Rope or UpgradeGroup.Movement) &&
                    offer.Options.Any(o=>o.Group is not (UpgradeGroup.Rope or UpgradeGroup.Movement)) &&
                    offer.Options.Any(o=>o.Kind is UpgradeKind.AirFireworks or UpgradeKind.ScrapDomino));
                if (mix && offer.Options.Count==3 && offer.Options.Select(o=>o.Group).Distinct().Count()==3 &&
                    offer.Options.All(o=>o.CanStack || ReadLevel(o.Kind)==0)) valid++;
                foreach (var option in offer.Options) seen.Add(option.Kind);
            }
            Check(valid==1500 && seen.Count==14,$"B05 {valid}/1500 offers have three groups, all {seen.Count} kinds available");
            ClearLane();
            for (int i=0; i<7; i++) yield return null;
            Accept(UpgradeKind.CloudStep);
            Check(player.CloudAvailable && player.Grounded, "A03 a grounded cat can spend a cloud jump");
            int leaps = 0, beats = 0, ripples = 0, stamps = 0;
            void Tally(string key)
            {
                if (key=="CloudStep") leaps++;
                if (key=="BeatReload") beats++;
                if (key=="KickRipple") ripples++;
                if (key=="FishStamp") stamps++;
            }
            player.Feedback += Tally;
            player.SetInput(Vector2.zero,true,false,false);
            for (int i=0; i<26; i++) yield return null;
            float first = player.Position.y;
            Check(!player.Grounded && player.CloudAvailable && leaps == 0,
                "A03 first press is a regular takeoff");
            player.SetInput(Vector2.right,true,false,false);
            yield return null;
            Check(!player.CloudAvailable && player.Velocity.y > 5f && player.Velocity.x > 2f,
                "A03 cloud carries movement input");
            for (int i=0; i<22; i++)
            {
                player.SetInput(Vector2.zero,i%2==0,false,false);
                yield return null;
                if (i==5) Capture("cloud");
            }
            Check(leaps == 1 && player.Position.y > first + .72f,
                $"A03 repeated presses cannot give a third takeoff. {first:F2} to {player.Position.y:F2} m");
            for (int i=0; i<85 && !player.Grounded; i++) yield return null;
            Check(player.Grounded && player.CloudAvailable && leaps == 1, "A03 ground contact restores a single cloud");

            ClearLane();
            Accept(UpgradeKind.MagazineCapacity, 3);
            Accept(UpgradeKind.BeatReload);
            player.SetInput(Vector2.zero,false,false,false,true);
            yield return null;
            Check(player.Reloading && player.CanBeatReload && !player.BeatReady, "A06 first R starts manual reload");
            player.SetInput(Vector2.zero,false,false,false,true);
            yield return null;
            Check(player.Reloading && !player.CanBeatReload && beats==0, "A06 an early R spends this window without penalty");
            for (int i=0; i<10; i++) yield return null;
            player.SetInput(Vector2.zero,false,false,false,true);
            yield return null;
            Check(!player.CanBeatReload && player.Ammo==2 && beats==0, "A06 pressing repeatedly cannot retry one insertion");
            for (int i=0; i<36 && !player.BeatReady; i++) yield return null;
            for (int i=0; i<3; i++) yield return null;
            Check(player.BeatReady && player.Ammo==3 && Item("Beat reload").gameObject.activeInHierarchy,
                "A06 next insertion has a fresh timing window and a visible meter");
            Capture("reload");
            player.SetInput(Vector2.zero,false,false,false,true);
            yield return null;
            Check(player.Ammo==5 && !player.Reloading && beats==1, "A06 timely R completes the whole magazine once");
            Capture("reload-complete");

            // An actual cast, travel, kick animation, execution and shockwave.
            ClearLane();
            Accept(UpgradeKind.KickRipple);
            int victim = city.Enemies.SpawnNormalAt(Intersection+Vector3.forward*5.7f);
            int nearId = city.Enemies.SpawnNormalAt(Intersection+new Vector3(2.4f,0,5.7f));
            int farId = city.Enemies.SpawnNormalAt(Intersection+new Vector3(-5.4f,0,5.7f));
            TickAI(22);
            var near = LivingMachines().Single(m => m.transform.position.x > Intersection.x+1f);
            var far = LivingMachines().Single(m => m.transform.position.x < Intersection.x-1f);
            Check(city.Registry.TryGetRopeTarget(victim,out var primary) && city.Registry.IsLive(nearId) &&
                city.Registry.IsLive(farId), "B02 three kick fixture targets registered");
            for (int i=0;i<4;i++) yield return null;
            player.AimAt(primary.Anchor);
            for (int i=0;i<125 && city.Registry.IsLive(victim);i++)
            {
                player.SetInput(Vector2.zero,false,true,false);
                yield return null;
            }
            player.SetInput(Vector2.zero,false,false,false);
            yield return null;
            Check(ripples==1 && city.Enemies.Kills==1 && near.Phase==MachinePhase.Staggered && far.Phase!=MachinePhase.Staggered,
                $"A04 execution interrupts only adjacent machines ({ripples} pulses, {near.Phase} and {far.Phase})");
            for (int i=0;i<5;i++) yield return null;
            Capture("ripple");
            TickAI(69);
            Check(near.Phase!=MachinePhase.Staggered, "A04 ripple expires");

            var firework = VerifyFirework();
            while (firework.MoveNext()) yield return firework.Current;

            // AwardCombo is seeded here to isolate stamping from the already
            // exercised combo builder. The volley, target registry and healing are live.
            ClearLane();
            Accept(UpgradeKind.FishStamp);
            Accept(UpgradeKind.LastShell);
            player.TakeDamage(3);
            int wounded = player.Health;
            var grant = typeof(AlleyPlayer).GetMethod("AwardCombo",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            for (int i=0; i<4; i++)
            {
                for (int f=0; f<110 && (player.CyclingShot || player.Ammo==0); f++) yield return null;
                player.MoveToSpawn(new Pose(Intersection + Vector3.up * .04f, Quaternion.identity));
                city.Enemies.BeginStage(Array.Empty<Vector3>(),554+i,new ShotgunNeko.World.WaveSpec
                    { maxAlive=4, machines=new[]{ ActorPrefab("Patrol Drone") }, spawnInterval=100 });
                int front = city.Enemies.SpawnNormalAt(Intersection+new Vector3(-.72f,0,4.4f));
                int side = city.Enemies.SpawnNormalAt(Intersection+new Vector3(.72f,0,4.4f));
                TickAI(22);
                Physics.SyncTransforms();
                grant.Invoke(player, new object[]{3,"test"});
                var center = LivingMachines().Select(m=>m.GetComponent<Collider>().bounds.center).Aggregate((a,b)=>a+b)*.5f;
                player.AimAt(i==1 ? center+Vector3.up*8 : center);
                yield return null;
                player.SetInput(Vector2.zero,false,false,true);
                yield return null;
                int expected = i==0 || i==1 ? 1 : i;
                Check(!player.GoldenShellReady && player.FishStamps==expected%3 && stamps==expected &&
                    player.Health==wounded+(i==3 ? 1:0) &&
                    (i==1 ? city.Registry.IsLive(front) && city.Registry.IsLive(side) : player.LastVolleyTargets==2),
                    $"A06 volley {i+1}, targets {player.LastVolleyTargets}, stamps {player.FishStamps}, HP {player.Health}");
                if (i==2) Capture("stamps");
            }
            player.Feedback -= Tally;
            foreach (UpgradeKind kind in Enum.GetValues(typeof(UpgradeKind)))
                if (player.GetUpgradeLevel(kind)==0) Accept(kind);
            Click("Pause button");
            yield return null;
            Capture("all-powers");
            var icons=display.GetComponentsInChildren<Image>().Where(icon=>icon.name=="Owned icon" && icon.enabled && icon.sprite);
            Check(icons.Select(icon=>icon.sprite).Distinct().Count()==14, "A06 distinct sprites for every kind");
            Check(icons.Select(icon=>icon.sprite.texture).Distinct().Count()==1 &&
                icons.All(icon=>icon.sprite.rect.width>100 && icon.sprite.texture.mipmapCount>1 &&
                    icon.sprite.texture.filterMode!=FilterMode.Point),
                "A06 one filtered atlas for large and compact badges");
            Click("Resume game");
            ClearLane();
            yield return null;
            Check(player.FishStamps==0 && !player.CloudAvailable && !player.CanBeatReload &&
                player.GetUpgradeLevel(UpgradeKind.KickRipple)==0,"A06 no power state crosses a new run");
        }
    }
}
