using System;
using System.Collections.Generic;
using ShotgunNeko.Contracts;
using UnityEngine;

namespace ShotgunNeko.Night
{
    // A's playable review scene. B can supply its production encounter through the same contracts.
    public sealed class NightArena : MonoBehaviour, IRunFlow, IWorldTargets
    {
        internal const int StageCount = 10;
        [SerializeField] AlleyPlayer player;
        [SerializeField] Camera worldCamera;
        [SerializeField] GameObject cat, gun;
        [SerializeField] GameObject[] roster;
        [SerializeField] Transform spawn, landing, machinePen;
        [SerializeField] Transform[] districtBlocks, feedingSpots;
        [SerializeField] GameObject catnipVisual, treatVisual;
        [SerializeField, Range(0, 1)] float treatChance = .75f;
        [SerializeField] int citySeed = 1887;
        [SerializeField, Min(1)] int wavePopulation = 4;
        [SerializeField] float pickupReach = 1.35f;

        sealed class MachineSlot
        {
            public int species, id, hp;
            public int dominoRank;
            public bool dominoEcho;
            public AlleyMachine actor;
            public Collider[] colliders;
        }
        const int FirstWaveDropKills = 8, LaterWaveDropKills = 20, BossSummonKills = 50;
        readonly List<MachineSlot> slots = new();
        readonly Dictionary<int, MachineSlot> living = new();
        readonly Dictionary<Collider,int> colliderIds = new();
        readonly RaycastHit[] sightHits = new RaycastHit[32];
        readonly System.Random rewardRandom = new();
        UpgradeShockwaves shockwaves;
        CatnipDrop midWaveCatnip, bossCatnip;
        Material catnipBeamMaterial;
        Vector3[] blockHomes;
        int nextId, spawnSequence, selected = -1, stageBossId;
        bool bossScheduled, acceptingOffer;
        float reinforcementDelay, introTime;
        Vector3 treatHome;
        Action<int> receiveDamage;
        System.Random stageRandom;
        NightAudio sounds;
        public AlleyPlayer Player => player;
        public Camera WorldCamera => worldCamera;
        public int Kills { get; private set; }
        public int BossSpawnCount { get; private set; }
        public int LiveCount => living.Count;
        public int CatnipCount => (midWaveCatnip?.Available == true ? 1 : 0) + (bossCatnip?.Available == true ? 1 : 0);
        public int CatnipRewardsChosen { get; private set; }
        public int Generation { get; private set; }
        public int SelectedSpecies => selected;
        public int SpeciesCount => roster.Length - 1;
        public int FirstLiveId { get { foreach (var slot in slots) if (slot.id != 0) return slot.id; return 0; } }
        public int LastHitId { get; private set; }
        public int HitCalls { get; private set; }
        public int ExecutionCalls { get; private set; }
        public bool MenuOpen { get; private set; }
        public bool AutoStart { get; set; } = true;
        public Vector3 SpawnPoint => spawn.position;
        public Vector3 PracticeWall => new Vector3(4.4f,2.45f,3.6f);
        public Transform Landing => landing;
        public Vector3 TreatPosition => treatHome;
        public bool TreatAvailable => treatVisual.activeSelf;
        public RunState Current { get; private set; } = new(RunPhase.Intro,1,1);
        public event Action<RunState> Changed;
        public event Action<string> Notice;
        public string SpeciesName(int index) => index < 0 ? "혼합 순찰" : roster[index].GetComponent<AlleyMachine>().DisplayName;

        internal void CollectPresentedMachines(List<AlleyMachine> machines)
        {
            machines.Clear();
            foreach (var slot in slots)
                if (slot.actor && slot.actor.gameObject.activeInHierarchy && (slot.id != 0 || slot.actor.HasDamagePopup))
                    machines.Add(slot.actor);
        }

        void Awake()
        {
            shockwaves = new UpgradeShockwaves(transform);
            receiveDamage = amount => player.TakeDamage(amount);
            sounds = gameObject.AddComponent<NightAudio>();
            player.Sound = sounds;
            blockHomes = Array.ConvertAll(districtBlocks, b => b.localPosition);
            foreach (var building in districtBlocks)
                if (!building.TryGetComponent<RopeSwingSurface>(out _)) building.gameObject.AddComponent<RopeSwingSurface>();
            player.Configure(this, this, worldCamera, cat, gun);
            player.Died += OnPlayerDied;
            catnipVisual.SetActive(false);
            var midWaveVisual = Instantiate(catnipVisual, transform);
            midWaveVisual.name = "Mid-wave catnip";
            catnipBeamMaterial = CatnipDrop.CreateBeaconMaterial();
            midWaveCatnip = new CatnipDrop(midWaveVisual, transform, catnipBeamMaterial, false);
            bossCatnip = new CatnipDrop(catnipVisual, transform, catnipBeamMaterial, true);
            treatVisual.SetActive(false);
        }
        void OnDestroy()
        {
            if (player) player.Died -= OnPlayerDied;
            shockwaves?.Dispose();
            if (catnipBeamMaterial) Destroy(catnipBeamMaterial);
        }
        void OnPlayerDied()
        {
            if (Current.Phase != RunPhase.Combat) return;
            SetMenu(false);
            midWaveCatnip.Hide();
            bossCatnip.Hide();
            SetPhase(RunPhase.GameOver);
        }
        void SetPhase(RunPhase phase, UpgradeOffer offer = null, bool resumeDistrict = false)
        {
            Current = new RunState(phase, Current.Stage, 1, offer);
            if (phase == RunPhase.Combat)
            {
                if (!resumeDistrict) sounds.StartDistrict();
            }
            else
            {
                shockwaves.Clear();
                sounds.ClearWorldEffects();
                if (phase != RunPhase.ChoosingUpgrade) sounds.StopAmbience();
            }
            Changed?.Invoke(Current);
        }
        public void SetMenu(bool open)
        {
            MenuOpen = open && Current.Phase == RunPhase.Combat;
            player.InputSuspended = MenuOpen;
            if (MenuOpen)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }
        public bool TryStartRun()
        {
            if (Current.Phase != RunPhase.Intro && Current.Phase != RunPhase.GameOver && Current.Phase != RunPhase.Cleared) return false;
            selected = -1;
            PrepareStreet(1);
            player.BeginRun(new Pose(spawn.position,spawn.rotation));
            SetPhase(RunPhase.Combat);
            player.AimAt(PracticeWall);
            SpawnMachine(NextSpecies(), new Vector3(.35f,0,5.4f));
            reinforcementDelay = 4;
            return true;
        }

        void PrepareStreet(int stage)
        {
            Generation++;
            foreach (var slot in slots)
            {
                slot.id = slot.dominoRank = 0;
                slot.actor.gameObject.SetActive(false);
            }
            living.Clear(); colliderIds.Clear();
            midWaveCatnip.Hide(); bossCatnip.Hide(); treatVisual.SetActive(false);
            bossScheduled = false; Kills = 0; BossSpawnCount = 0; spawnSequence = 0;
            CatnipRewardsChosen = 0; stageBossId = 0; LastHitId = 0; HitCalls = 0; ExecutionCalls = 0;
            SetMenu(false);
            Current = new RunState(Current.Phase,stage,1);
            stageRandom = new System.Random(citySeed + stage * 431);
            for (int i = 0; i < districtBlocks.Length; i++) districtBlocks[i].localPosition = blockHomes[i];
            // Preserve the first crossing. Shuffle whole frontage modules on each side.
            if (stage > 1)
                for (int i = districtBlocks.Length - 1; i >= 4; --i)
                {
                    int j = 2 + i % 2 + 2 * stageRandom.Next((i - (2 + i % 2)) / 2 + 1);
                    (districtBlocks[i].localPosition, districtBlocks[j].localPosition) =
                        (districtBlocks[j].localPosition, districtBlocks[i].localPosition);
                }
            if (feedingSpots.Length > 0 && stageRandom.NextDouble() < treatChance)
            {
                treatHome = feedingSpots[stageRandom.Next(feedingSpots.Length)].position + Vector3.up * .36f;
                treatVisual.transform.position = treatHome;
                treatVisual.SetActive(true);
            }
            Physics.SyncTransforms();
        }
        public void SelectSpecies(int species)
        {
            if (species < -1 || species >= roster.Length || Current.Phase != RunPhase.Combat) return;
            selected = species;
            // Practice switches cannot award a kill, invalidate a boss or consume a pending stage reward.
            if (!bossScheduled)
            {
                foreach (var slot in slots)
                    if (slot.id != 0) { Unregister(slot); slot.actor.gameObject.SetActive(false); }
                Vector3 forward = Vector3.ProjectOnPlane(worldCamera.transform.forward, Vector3.up).normalized;
                Vector3 pos = player.Position + forward * 5;
                pos.x = Mathf.Clamp(pos.x,-1.6f,1.6f); pos.z = Mathf.Clamp(pos.z,-7,57); pos.y = 0;
                SpawnMachine(species < 0 ? NextSpecies() : species,pos);
                reinforcementDelay = 1.7f;
            }
            SetMenu(false);
            Notice?.Invoke(SpeciesName(species));
        }
        int NextSpecies() => (spawnSequence++ + 3 * (Current.Stage-1)) % SpeciesCount;
        Vector3 NearbyFloor()
        {
            float x = Mathf.Lerp(-1.7f,1.7f,(float)stageRandom.NextDouble());
            float ahead = Mathf.Lerp(6,11,(float)stageRandom.NextDouble());
            return new Vector3(x,0,Mathf.Clamp(player.Position.z + (player.Position.z > 49 ? -ahead : ahead),-7,61));
        }
        public int SpawnMachine(int species, Vector3 floorPosition)
        {
            if (Current.Phase != RunPhase.Combat || species < 0 || species >= roster.Length) return 0;
            MachineSlot slot = null;
            foreach(var candidate in slots)
                if (candidate.species == species && candidate.id == 0 && !candidate.actor.gameObject.activeSelf)
                { slot = candidate; break; }
            if (slot == null)
            {
                var actor = Instantiate(roster[species], machinePen).GetComponent<AlleyMachine>();
                slot = new MachineSlot {species = species,actor = actor,colliders = actor.GetComponentsInChildren<Collider>(true)};
                slots.Add(slot);
            }
            slot.actor.gameObject.SetActive(true);
            slot.id = ++nextId;
            slot.actor.Wake(floorPosition, citySeed + slot.id * 13);
            slot.hp = slot.actor.MaxHealth;
            slot.actor.BeginHealthDisplay(slot.hp);
            living.Add(slot.id,slot);
            foreach(var col in slot.colliders) colliderIds[col] = slot.id;
            Physics.SyncTransforms();
            return slot.id;
        }
        void Unregister(MachineSlot slot)
        {
            living.Remove(slot.id);
            foreach (var col in slot.colliders) colliderIds.Remove(col);
            slot.id = 0;
        }
        public bool TryGetTargetId(Collider col, out int targetId)
        {
            targetId = default;
            return col && col.enabled && col.gameObject.activeInHierarchy && colliderIds.TryGetValue(col,out targetId);
        }
        public bool TryGetRopeTarget(int id, out RopeTarget target)
        {
            if (living.TryGetValue(id,out var slot) && slot.actor.gameObject.activeInHierarchy)
            {
                target = new RopeTarget(id,slot.actor.IsBoss ? TargetKind.Boss : TargetKind.Machine,slot.actor.Anchor);
                return true;
            }
            target = default;
            return false;
        }
        public HitResult ApplyShotgunHit(int id, int damage)
        {
            if (damage <= 0 || Current.Phase != RunPhase.Combat || !living.TryGetValue(id,out var slot)) return HitResult.Rejected;
            LastHitId = id; HitCalls++;
            HitResult result = DamageMachine(slot, damage, player.GetUpgradeLevel(UpgradeKind.ScrapDomino));
            if (result == HitResult.Damaged) sounds.PlayAt(NightCue.EnemyHit, slot.actor.Anchor, .44f, 106);
            return result;
        }

        HitResult DamageMachine(MachineSlot slot, int damage, int dominoRank, bool dominoEcho = false)
        {
            int appliedDamage = Mathf.Min(slot.hp, damage);
            slot.hp -= appliedDamage;
            slot.actor.ShowDamage(appliedDamage, slot.hp);
            if (slot.hp == 0)
            {
                Defeat(slot, dominoRank, dominoEcho);
                return HitResult.Killed;
            }
            slot.actor.React(false);
            return HitResult.Damaged;
        }
        public ExecutionResult TryExecute(int id,Vector3 origin)
        {
            if (Current.Phase != RunPhase.Combat || !living.TryGetValue(id,out var slot)) return ExecutionResult.Rejected;
            var ray = slot.actor.Anchor - origin;
            float d = ray.magnitude;
            if (d > player.ExecutionReach) return ExecutionResult.Rejected;
            if (d > .001f)
            {
                int n = Physics.RaycastNonAlloc(origin,ray/d,sightHits,d,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                if(n == sightHits.Length) return ExecutionResult.Rejected;
                for(int i=0;i<n;i++)
                {
                    var hit = sightHits[i].collider;
                    if(hit.transform.IsChildOf(player.transform) || (colliderIds.TryGetValue(hit,out int target) && target == id)) continue;
                    return ExecutionResult.Rejected;
                }
            }
            if(slot.actor.IsBoss) return ExecutionResult.Immune;
            ExecutionCalls++;
            slot.actor.React(true);
            slot.actor.ShowDamage(slot.hp, 0);
            Defeat(slot);
            return ExecutionResult.Executed;
        }
        void Defeat(MachineSlot slot, int dominoRank = 0, bool dominoEcho = false)
        {
            Vector3 last = slot.actor.Anchor;
            bool boss = slot.actor.IsBoss;
            bool isStageBoss = slot.id == stageBossId;
            Unregister(slot);
            slot.actor.Retire();
            slot.dominoRank = boss ? 0 : dominoRank;
            slot.dominoEcho = dominoEcho;
            sounds.PlayAt(NightCue.EnemyDestroyed, last, boss ? .53f : .43f, 74);
            if (boss)
            {
                // An exhibit boss cannot bypass the 50-defeat stage gate.
                if (!isStageBoss) return;
                bossCatnip.Show(slot.actor.RetirementImpact);
                Notice?.Invoke("보스 캣닢이 떨어졌다!");
                return;
            }
            Kills++;
            if (Kills == (Current.Stage == 1 ? FirstWaveDropKills : LaterWaveDropKills))
            {
                midWaveCatnip.Show(slot.actor.RetirementImpact);
                Notice?.Invoke("캣닢이 떨어졌다!");
            }
            if (Kills < BossSummonKills || bossScheduled) return;
            bossScheduled = true;
            BossSpawnCount++;
            stageBossId = SpawnMachine(SpeciesCount, NearbyFloor());
            Notice?.Invoke("골목 압축기 등장");
        }
        public bool TryGetCatnipPosition(bool boss, out Vector3 position)
        {
            var drop = boss ? bossCatnip : midWaveCatnip;
            bool available = drop?.Available == true;
            position = available ? drop.Position : default;
            return available;
        }

        public bool TryCollectCatnip()
        {
            if (Current.Phase != RunPhase.Combat || !player.IsAlive) return false;
            float midDistance = midWaveCatnip.Available ? (player.Position - midWaveCatnip.Position).sqrMagnitude : float.PositiveInfinity;
            float bossDistance = bossCatnip.Available ? (player.Position - bossCatnip.Position).sqrMagnitude : float.PositiveInfinity;
            if (Mathf.Min(midDistance, bossDistance) > pickupReach * pickupReach) return false;
            var collected = midDistance <= bossDistance ? midWaveCatnip : bossCatnip;
            collected.Hide();
            SetMenu(false);
            bool firstReward = Current.Stage == 1 && CatnipRewardsChosen == 0;
            SetPhase(RunPhase.ChoosingUpgrade, UpgradeOffer.Draw(++nextId, rewardRandom, player.GetUpgradeLevel, firstReward));
            sounds.Play(NightCue.Catnip, .57f, 42);
            return true;
        }

        public void StaggerMachines(Vector3 origin, float radius, float duration)
        {
            if (Current.Phase != RunPhase.Combat || radius <= 0f || duration <= 0f) return;
            shockwaves.Show(origin, radius, new Color(.44f, .96f, .85f));
            sounds.PlayAt(NightCue.BossImpact, origin, .42f, 45);
            foreach (var slot in slots)
                if (slot.id != 0 && !slot.actor.IsBoss && BlastReaches(origin, slot.actor.Anchor, radius))
                    slot.actor.Stagger(duration);
        }

        public int BurstFireworks(ReadOnlySpan<int> directHits, float radius, int damage)
        {
            if (Current.Phase != RunPhase.Combat || directHits.IsEmpty || radius <= 0 || damage <= 0 ||
                !living.TryGetValue(directHits[0],out var source)) return 0;
            int count=0;
            Vector3 origin=source.actor.Anchor;
            Physics.SyncTransforms();
            // A fiftieth kill can add the boss to the pool. Never enumerate a
            // changing collection or include a new spawn in this impact.
            int end=slots.Count;
            for (int i=0; i<end && Current.Phase==RunPhase.Combat; ++i)
            {
                var slot=slots[i];
                if (slot.id==0 || slot.actor.IsBoss || directHits.IndexOf(slot.id)>=0 ||
                    !BlastReaches(origin,slot.actor.Anchor,radius)) continue;
                DamageMachine(slot,damage,0);
                count++;
            }
            return count;
        }

        bool BlastReaches(Vector3 origin, Vector3 target, float radius)
        {
            Vector3 offset = target - origin;
            if (Mathf.Abs(offset.y) > 2.25f || offset.x * offset.x + offset.z * offset.z > radius * radius) return false;
            Vector3 start = origin + Vector3.up * .25f;
            Vector3 ray = target - start;
            float length = ray.magnitude;
            if (length < .01f) return true;
            int count = Physics.RaycastNonAlloc(start, ray / length, sightHits, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == sightHits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var collider = sightHits[i].collider;
                if (!colliderIds.ContainsKey(collider) && !collider.transform.IsChildOf(player.transform)) return false;
            }
            return true;
        }

        void TickDomino()
        {
            for (int source = 0; source < slots.Count; source++)
            {
                var fallen = slots[source];
                if (fallen.dominoRank == 0 || !fallen.actor.RetirementLanded) continue;
                int rank = fallen.dominoRank;
                fallen.dominoRank = 0;
                Vector3 origin = fallen.actor.RetirementImpact;
                var (radius, damage) = ScrapDomino.BurstAtRank(rank);
                shockwaves.Show(origin, radius, ScrapDomino.RingColor);
                sounds.PlayAt(NightCue.BossImpact, origin, .42f, 48);
                Notice?.Invoke("고철 도미노!");
                for (int i = 0; i < slots.Count; i++)
                {
                    var nearby = slots[i];
                    if (nearby.id == 0 || !BlastReaches(origin, nearby.actor.Anchor, radius)) continue;
                    DamageMachine(nearby, damage, fallen.dominoEcho ? 0 : rank, dominoEcho: true);
                }
            }
        }

        public bool TryCollectTreat()
        {
            if(Current.Phase != RunPhase.Combat || !treatVisual.activeSelf || Vector3.Distance(player.Position,treatHome) > pickupReach ||
                player.Heal(3) == 0) return false;
            treatVisual.SetActive(false);
            Notice?.Invoke("츄르로 체력 회복");
            return true;
        }
        public bool TryChooseUpgrade(int id,int index)
        {
            var offer = Current.Offer;
            if(acceptingOffer || Current.Phase != RunPhase.ChoosingUpgrade || offer == null || offer.Id != id ||
                (uint)index >= (uint)offer.Options.Count || !player.IsAlive) return false;
            acceptingOffer = true;
            try
            {
                if(!player.TryApplyUpgrade(offer.Options[index])) return false;
                if (++CatnipRewardsChosen < 2)
                {
                    SetPhase(RunPhase.Combat, resumeDistrict: true);
                    return true;
                }
                if(Current.Stage == StageCount) { SetPhase(RunPhase.Cleared); return true; }
                PrepareStreet(Current.Stage + 1);
                player.MoveToSpawn(new Pose(spawn.position,spawn.rotation));
                SetPhase(RunPhase.Combat);
                SpawnMachine(NextSpecies(),NearbyFloor());
                reinforcementDelay = 2; return true;
            }
            finally { acceptingOffer = false; }
        }
        void Update()
        {
            if(Current.Phase == RunPhase.Intro && AutoStart)
            {
                introTime += Time.unscaledDeltaTime;
                if(introTime > 4.2f) TryStartRun();
            }
            if(Current.Phase != RunPhase.Combat || MenuOpen) return;
            float dt = Time.deltaTime;
            if(dt <= 0f) return;
            TickDomino();
            shockwaves.Tick(dt);
            for (int i=0;i<slots.Count && Current.Phase==RunPhase.Combat;i++)
            {
                if (slots[i].id == 0) continue;
                var actor = slots[i].actor;
                var previous = actor.Phase;
                actor.TickMotion(dt, player.Position, receiveDamage);
                if (actor.Phase == previous || Current.Phase != RunPhase.Combat) continue;
                if (actor.Phase == MachinePhase.Warning)
                    sounds.PlayAt(actor.IsBoss ? NightCue.BossWarning : NightCue.DroneWarning, actor.Anchor,
                        actor.IsBoss ? .38f : .50f, 36);
                else if (actor.IsBoss && actor.Phase == MachinePhase.Acting)
                    sounds.PlayAt(NightCue.BossImpact, actor.Anchor, .49f, 42);
            }
            if(Current.Phase != RunPhase.Combat) return;
            if(CatnipCount > 0)
            {
                midWaveCatnip.Animate(Time.time);
                bossCatnip.Animate(Time.time);
                if(TryCollectCatnip()) return;
            }
            if(treatVisual.activeSelf) { FloatPickup(treatVisual.transform,treatHome); TryCollectTreat(); }
            reinforcementDelay -= dt;
            int density = selected < 0 ? wavePopulation : 1;
            if(!bossScheduled && reinforcementDelay <= 0 && LiveCount < density)
            {
                SpawnMachine(selected < 0 ? NextSpecies() : selected,NearbyFloor());
                reinforcementDelay = 2.65f;
            }
            if(player.Position.y < -5 || Mathf.Abs(player.Position.x) > 46 || Mathf.Abs(player.Position.z) > 90)
                player.MoveToSpawn(new Pose(spawn.position,spawn.rotation));
        }
        static void FloatPickup(Transform item, Vector3 home)
        {
            item.position = home + Vector3.up * (Mathf.Sin(Time.time*3)*.09f);
            item.rotation = Quaternion.Euler(0,Time.time*60,12);
        }
    }
}
