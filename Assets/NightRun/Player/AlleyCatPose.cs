using System;
using ShotgunNeko.Contracts;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShotgunNeko.Night
{
    public sealed class AlleyCatPose : MonoBehaviour
    {
        const float CastDuration = .24f, CarryReturnDuration = .20f;
        const float HangRodDuration = .19f, RegripRodDuration = .115f, LowerRodDuration = .20f;
        const float PalmOffset = .036f;
        const float PelletTraceLifetime = .10f;
        const float LandingDuration = .20f;
        const int Head=0, Chest=1, ArmR=2, ElbowR=3, HandR=4, ArmL=5, ElbowL=6, HandL=7,
            ThighR=8, ShinR=9, FootR=10, ThighL=11, ShinL=12, FootL=13, Tail=14, TailEnd=15, Spine=16;
        static readonly string[] Names = { "head","chest","upper_arm.R","forearm.R","hand.R","upper_arm.L",
            "forearm.L","hand.L","thigh.R","shin.R","foot.R","thigh.L","shin.L","foot.L","tail.01","tail.03","spine" };
        static readonly int Speed = Animator.StringToHash("Speed");
        readonly Transform[] bones = new Transform[Names.Length];
        readonly Quaternion[] sampled = new Quaternion[Names.Length];
        AlleyPlayer owner;
        Animator animator;
        Transform gun, gunRecoil, model;
        Renderer[] bodyRenderers = Array.Empty<Renderer>(), carriedRenderers = Array.Empty<Renderer>();
        Renderer wandRenderer, featherRenderer;
        Vector3 closeLineOrigin;
        bool bodyHiddenForCamera;
        SkinnedMeshRenderer leverMesh;
        MarketScarf scarf;
        AlleyFishingRod rod;
        CatKickTrack kick;
        LineRenderer[] pelletTraces;
        LineRenderer cable, goldenMuzzleFlash;
        Material lineMaterial, tracerMaterial;
        bool applied;
        Vector3? pelletTraceOrigin;
        bool suppressPelletTraces, enhancedPellets, goldenShot;
        int visiblePellets;
        enum ReloadPose { Carry, HangRod, InsertShells, RegripRod, LowerRod }
        ReloadPose reloadPose;
        float clock, castTime=10f, releaseTime=10f, jumpTime=10f, landTime=10f, hurtTime=10f, pickupTime=10f;
        float deathTime=10f, locomotion, bank, recoilAim, previousYaw, firingPose;
        float reloadPark, reloadPoseTime, reloadWeaponPose, castStartPark;
        int visualShells;
        float gaitWeight, airPitch, turnLag, swingBodyPitch, swingBodyRoll;
        float jumpPace, landingStrength;
        Vector2 ropeLean;
        Vector3 lineEnd, returnFrom, castTarget, lastLeftPalm, regripFrom, castPalmFrom, reloadTorso;
        bool lineWasHooked, rodReleased, jumping, rightPawLeads;
        int previousPawContact = -1;
        public string MotionLabel { get; private set; } = "Idle";
        float CarryReturn => rodReleased ? Mathf.Clamp01(releaseTime / CarryReturnDuration) :
            owner.Roped ? 0f : Mathf.Clamp01((castTime - CastDuration) / CarryReturnDuration);
        internal bool UsingRod => owner.Roped || CarryReturn < 1f;
        Vector3 VisibleMuzzle => gunRecoil ? gunRecoil.TransformPoint(leverMesh ? new Vector3(0f,.0403f,.517f) : new Vector3(0f,0f,.43f)) : owner.Muzzle;

        public void Configure(AlleyPlayer player, GameObject modelPrefab, GameObject gunPrefab, int pelletCount)
        {
            owner = player;
            if (modelPrefab != null)
            {
                model = Instantiate(modelPrefab, transform).transform;
                model.localPosition = Vector3.zero;
                model.localRotation = Quaternion.identity;
                bodyRenderers = model.GetComponentsInChildren<Renderer>(true);
                animator = model.GetComponentInChildren<Animator>();
                if (animator != null)
                {
                    animator.applyRootMotion = false;
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    animator.Rebind();
                    animator.Play("Base Layer.Locomotion",0,.075f);
                    animator.Update(0);
                    animator.speed = 0f;
                }
                var hierarchy = model.GetComponentsInChildren<Transform>(true);
                for (int i=0; i<Names.Length; i++)
                    foreach (var item in hierarchy)
                        if (item.name == Names[i]) { bones[i] = item; break; }
                Transform toe = Array.Find(hierarchy,t => t.name=="toe.L");
                if (toe != null && bones[FootL] != null)
                {
                    Vector3 face = Vector3.ProjectOnPlane(toe.position-bones[FootL].position,Vector3.up);
                    if (face.sqrMagnitude > .00001f)
                        model.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(face,owner.transform.forward,Vector3.up),Vector3.up)*model.rotation;
                }
                if (bones[HandR] != null && Vector3.Dot(bones[HandR].position - transform.position, transform.right)<0)
                {
                    Swap(ArmR,ArmL); Swap(ElbowR,ElbowL); Swap(HandR,HandL);
                    Swap(ThighR,ThighL); Swap(ShinR,ShinL); Swap(FootR,FootL);
                }
            }
            if (gunPrefab != null)
            {
                // Keep the model's FBX axis correction and its hand-driven grip separate.
                // Animator sampling briefly restores the forearm before the additive pass.
                gun = new GameObject("Gun grip").transform;
                gun.SetParent(owner.transform,false);
                gunRecoil = new GameObject("Gun recoil").transform;
                gunRecoil.SetParent(gun, false);
                var weaponArt = Instantiate(gunPrefab, gunRecoil, false);
                carriedRenderers = weaponArt.GetComponentsInChildren<Renderer>(true);
                leverMesh = weaponArt.GetComponentInChildren<SkinnedMeshRenderer>();
                if (leverMesh && (!leverMesh.sharedMesh || leverMesh.sharedMesh.blendShapeCount == 0)) leverMesh = null;
            }
            if (model && bones[Chest] && bones[ArmL] && bones[ArmR])
            {
                var neck = Array.Find(model.GetComponentsInChildren<Transform>(true),part=>part.name=="neck");
                var cotton = Shader.Find("Shotgun Neko/Market Paint");
                if (neck && cotton) scarf=new MarketScarf(transform,neck,bones[Chest],bones[ArmL],bones[ArmR],cotton);
            }
            rod = new AlleyFishingRod(transform);
            wandRenderer = rod.Root.GetComponent<Renderer>();
            featherRenderer = rod.Tassel.GetComponent<Renderer>();
            var driver = new GameObject("Kick · performance event");
            driver.transform.SetParent(transform,false);
            kick = driver.AddComponent<CatKickTrack>();
            kick.Initialize();
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            lineMaterial = new Material(shader){ name="Fishing braid · sea glass" };
            lineMaterial.SetColor("_BaseColor", new Color(.38f,.89f,.78f));
            tracerMaterial = new Material(shader){ name="Shotgun pellet streaks" };
            tracerMaterial.SetColor("_BaseColor",new Color(1f,.72f,.33f));
            cable = CreateLine("Fishing braid",lineMaterial,4,.022f,.015f);
            pelletTraces = new LineRenderer[pelletCount];
            for (int i=0;i<pelletTraces.Length;i++)
                pelletTraces[i]=CreateLine($"Shot streak {i+1}",tracerMaterial,2,.017f,.008f);
            goldenMuzzleFlash=CreateLine("Golden muzzle flash",tracerMaterial,2,.12f,.025f);
            ResetPerformance();
            Pose(0f,Vector2.zero,owner.transform.eulerAngles.y,0f,owner.transform.eulerAngles.y,Vector3.zero,true,RunPhase.Intro);
        }

        internal void UpdateCameraClearance(float distance, Transform eye)
        {
            // Give the orbit room to recover before showing the body again at a corner.
            bool hide = distance < (bodyHiddenForCamera ? .86f : .70f);
            if (hide) closeLineOrigin = eye.TransformPoint(-.12f, -.09f, .24f);
            if (bodyHiddenForCamera == hide) return;
            bodyHiddenForCamera = hide;
            foreach (var renderer in bodyRenderers) renderer.forceRenderingOff = hide;
            foreach (var renderer in carriedRenderers) renderer.forceRenderingOff = hide;
            wandRenderer.forceRenderingOff = hide;
            scarf?.Hide(hide);
        }

        void Swap(int a,int b) { Transform t=bones[a]; bones[a]=bones[b]; bones[b]=t; }

        LineRenderer CreateLine(string lineName, Material material, int count, float startWidth, float endWidth)
        {
            var go = new GameObject(lineName);
            go.transform.SetParent(transform,false);
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.useWorldSpace = true;
            line.positionCount = count;
            line.startWidth = startWidth;
            line.endWidth = endWidth;
            line.numCapVertices = 0;
            line.numCornerVertices = 0;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            return line;
        }

        internal void DyeScarf(int colour) => scarf?.Dye(colour);

        public void ResetPerformance()
        {
            CancelKick();
            scarf?.Reset();
            castTime=releaseTime=jumpTime=landTime=hurtTime=pickupTime=deathTime=10f;
            bank=locomotion=recoilAim=clock=firingPose=0f;
            reloadPark=reloadWeaponPose=castStartPark=0f;
            reloadPose=ReloadPose.Carry;
            reloadPoseTime=0f;
            visualShells=0;
            reloadTorso=Vector3.zero;
            gaitWeight=airPitch=turnLag=swingBodyPitch=swingBodyRoll=0f;
            ropeLean=Vector2.zero;
            lineWasHooked=rodReleased=jumping=false;
            jumpPace=landingStrength=0f;
            previousPawContact = -1;
            suppressPelletTraces=false;
            pelletTraceOrigin=null;
            foreach (var streak in pelletTraces) streak.enabled=false;
            goldenMuzzleFlash.enabled=false;
            if (gunRecoil != null) gunRecoil.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            previousYaw=owner.transform.eulerAngles.y;
            transform.localRotation=Quaternion.identity;
            transform.localPosition=Vector3.zero;
        }

        public void Prepare(float dt, bool inCombat)
        {
            // Remove last frame's additive pose before the Animator samples the next
            // locomotion pose. This also protects unkeyed bones and stationary frames.
            if (applied)
            {
                for (int i=0;i<bones.Length;i++) if (bones[i]!=null) bones[i].localRotation=sampled[i];
                applied=false;
            }
            if (owner.IsAlive && owner.Kicking) return;
            if (animator != null)
            {
                Vector3 v = owner.Velocity;
                float speed = new Vector2(v.x,v.z).magnitude;
                locomotion = Mathf.MoveTowards(locomotion, speed, dt*19f);
                animator.SetFloat(Speed, Mathf.InverseLerp(1f,6.4f,locomotion));
                animator.speed = inCombat && owner.IsAlive && owner.Grounded && !owner.Roped ? Mathf.Clamp(locomotion*.35f,0f,1.7f) : 0f;
            }
        }

        public void Cast(Vector3 endpoint)
        {
            castTime=0f;
            castTarget=endpoint;
            rodReleased=false;
            castStartPark=reloadPark;
            castPalmFrom=lastLeftPalm;
        }
        public void Release() { releaseTime=0f; rodReleased=true; }
        internal void TakeOff()
        {
            jumping=true;
            jumpTime=0f;
            landTime=LandingDuration;
            Vector3 travel=Vector3.ProjectOnPlane(owner.Velocity,Vector3.up);
            jumpPace=Mathf.InverseLerp(.8f,5.7f,travel.magnitude);
            rightPawLeads=bones[FootR]&&bones[FootL]&&
                Vector3.Dot(bones[FootR].position-bones[FootL].position,owner.transform.forward)>0f;
        }

        internal void Land(float downwardSpeed)
        {
            landingStrength=Mathf.InverseLerp(2.2f,7.2f,downwardSpeed);
            jumping=false;
            landTime=0f;
        }
        public void Hurt() { hurtTime=0f; }
        public void Pickup() { pickupTime=0f; }
        public void Die() { deathTime=0f; }
        internal void Fire(Vector3[] pelletEnds,Vector3?[] bounces,int count,bool muzzleBlocked,bool enhanced,bool golden=false)
        {
            pelletTraceOrigin=null;
            suppressPelletTraces=muzzleBlocked;
            visiblePellets=count;
            enhancedPellets=enhanced;
            goldenShot=golden;
            Color tint = enhanced ? new Color(1f,.90f,.57f) : new Color(1f,.72f,.33f);
            tracerMaterial.SetColor("_BaseColor",golden ? new Color(1f,.85f,.12f) : tint);
            for (int i=0;i<count;i++)
            {
                var streak=pelletTraces[i];
                var bounce=bounces[i];
                streak.positionCount=bounce.HasValue?3:2;
                if (bounce.HasValue) streak.SetPosition(1,bounce.Value);
                streak.SetPosition(streak.positionCount-1,pelletEnds[i]);
            }
        }

        void UpdatePelletTraces(bool recoiling)
        {
            float age=owner.ShotRecoilElapsed;
            float lifetime=goldenShot ? .14f : PelletTraceLifetime;
            bool visible=recoiling && !suppressPelletTraces && age<lifetime;
            bool flash=visible && goldenShot && age<.055f;
            if (goldenMuzzleFlash.enabled!=flash) goldenMuzzleFlash.enabled=flash;
            if (!visible && !pelletTraces[0].enabled) return;
            if (visible && !pelletTraceOrigin.HasValue)
            {
                pelletTraceOrigin = VisibleMuzzle;
                owner.Sparks?.Fire(pelletTraceOrigin.Value, owner.AimDirection, goldenShot, enhancedPellets);
            }
            if (flash)
            {
                Vector3 origin=pelletTraceOrigin.Value;
                Vector3 toPellet=pelletTraces[0].GetPosition(1)-origin;
                goldenMuzzleFlash.SetPosition(0,origin);
                goldenMuzzleFlash.SetPosition(1,origin+Vector3.ClampMagnitude(toPellet,.34f));
                goldenMuzzleFlash.startWidth=Mathf.Lerp(.12f,.025f,age/.055f);
            }
            float fade=1f-Blend(age,.045f,lifetime);
            float retreat=Blend(age,.035f,lifetime)*.72f;
            float width=goldenShot?2f:enhancedPellets?1.35f:1f;
            for (int i=0;i<pelletTraces.Length;i++)
            {
                var streak=pelletTraces[i];
                bool draw=visible && i<visiblePellets;
                if (streak.enabled!=draw) streak.enabled=draw;
                if (!draw) continue;
                streak.SetPosition(0,Vector3.Lerp(pelletTraceOrigin.Value,streak.GetPosition(1),retreat));
                streak.startWidth=.017f*fade*width;
                streak.endWidth=.008f*fade*width;
            }
        }
        public void StartKick(int generation,Action<int> onComplete)
        {
            if (animator!=null) animator.speed=0;
            kick.Begin(generation,onComplete);
        }
        public void CancelKick() { if (kick!=null) kick.StopKick(); }

        Vector3 Palm(int hand,int forearm)
        {
            Vector3 direction = bones[forearm]!=null ? (bones[hand].position-bones[forearm].position).normalized : transform.forward;
            return bones[hand].position+direction*PalmOffset;
        }

        void Rotate(int joint,Vector3 worldAxis,float degrees)
        {
            if (bones[joint]!=null) bones[joint].rotation=Quaternion.AngleAxis(degrees,worldAxis)*bones[joint].rotation;
        }

        void RotateInFacing(int joint,Quaternion facing,Vector3 degrees)
        {
            if (!bones[joint]) return;
            Quaternion delta=facing*Quaternion.Euler(degrees)*Quaternion.Inverse(facing);
            bones[joint].rotation=delta*bones[joint].rotation;
        }

        void AimBone(int joint,int next,Vector3 direction,float weight)
        {
            if (bones[joint]==null || bones[next]==null) return;
            Vector3 old=bones[next].position-bones[joint].position;
            if (old.sqrMagnitude<.000001f) return;
            bones[joint].rotation=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(old,direction),weight)*bones[joint].rotation;
        }

        static float Pulse(float age,float length) => 1f-Mathf.SmoothStep(0f,1f,Mathf.Clamp01(age/length));

        static float Blend(float value,float start,float end) => Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(start,end,value));

        void PlaceLeftPalm(Vector3 target,Vector3 elbowPole) => PlaceLimb(ArmL,ElbowL,HandL,target,elbowPole,PalmOffset);

        void PlaceLimb(int upperJoint,int hinge,int end,Vector3 target,Vector3 bendHint,float endOffset=0f)
        {
            if (!bones[upperJoint] || !bones[hinge] || !bones[end]) return;
            Vector3 origin=bones[upperJoint].position;
            float upper=Vector3.Distance(origin,bones[hinge].position);
            float lower=Vector3.Distance(bones[hinge].position,bones[end].position)+endOffset;
            Vector3 reach=target-origin;
            Vector3 axis=reach.sqrMagnitude>.000001f ? reach.normalized : transform.forward;
            float distance=Mathf.Clamp(reach.magnitude,Mathf.Abs(upper-lower)+.001f,upper+lower-.001f);
            float along=(upper*upper+distance*distance-lower*lower)/(2f*distance);
            Vector3 bend=Vector3.ProjectOnPlane(bendHint,axis).normalized;
            Vector3 hingeOffset=axis*along+bend*Mathf.Sqrt(Mathf.Max(0f,upper*upper-along*along));
            AimBone(upperJoint,hinge,hingeOffset,1f);
            AimBone(hinge,end,origin+axis*distance-bones[hinge].position,1f);
        }

        void PlantPaw(int thigh,int shin,int foot,Vector3 kneeDirection,float depth)
        {
            if (!bones[foot]) return;
            Quaternion sole=bones[foot].rotation;
            PlaceLimb(thigh,shin,foot,bones[foot].position+Vector3.up*depth,kneeDirection);
            bones[foot].rotation=sole;
        }

        void PoseJumpLeg(int thigh,int shin,int foot,Vector3 forward,Vector3 outward,float lead,float push,float tuck,float reach)
        {
            Vector3 launch=Vector3.down-forward*(.36f+jumpPace*.57f-lead*.22f)+outward*.10f;
            Vector3 folded=Vector3.up*(.20f+lead*.43f)+forward*(.92f+lead*.24f)+outward*.18f;
            Vector3 falling=Vector3.down+forward*(.30f+lead*.36f)+outward*.13f;
            Vector3 leg=Vector3.Slerp(Vector3.Lerp(Vector3.down,launch,push),folded,tuck);
            AimBone(thigh,shin,Vector3.Slerp(leg,falling,reach),.96f);

            Vector3 lower=Vector3.Slerp(Vector3.down-forward*(.20f+push*.48f),-forward*(1.15f-lead*.24f)+Vector3.down*.65f,tuck);
            AimBone(shin,foot,Vector3.Slerp(lower,Vector3.down-forward*.12f,reach),.95f);
            Rotate(foot,Vector3.Cross(Vector3.up,forward),-push*12f+tuck*10f-reach*5f);
        }

        void AdvanceReloadPose(float dt,bool alive)
        {
            if (!alive || UsingRod)
            {
                reloadPose=ReloadPose.Carry;
                reloadPark=reloadPoseTime=0f;
                visualShells=0;
                if (!alive) reloadWeaponPose=0f;
                return;
            }

            bool loading=owner.ShowingReload;
            bool preparing=owner.PreparingReload;
            if (loading && visualShells==0) visualShells=owner.ReloadInsertionsNeeded;
            if ((preparing || loading) && reloadPose==ReloadPose.Carry) reloadPose=ReloadPose.HangRod;
            bool interrupted=owner.CyclingShot && !preparing;

            switch (reloadPose)
            {
                case ReloadPose.HangRod:
                    if (interrupted)
                    {
                        visualShells=0;
                        reloadPose=ReloadPose.LowerRod;
                        break;
                    }
                    reloadPark=Mathf.MoveTowards(reloadPark,1f,dt/HangRodDuration);
                    if (reloadPark>=1f && visualShells>0)
                    {
                        reloadPose=ReloadPose.InsertShells;
                        reloadPoseTime=0f;
                    }
                    break;
                case ReloadPose.InsertShells:
                    reloadPoseTime+=dt;
                    if (interrupted || reloadPoseTime>=visualShells*owner.ReloadShellDuration)
                    {
                        regripFrom=lastLeftPalm;
                        reloadPose=ReloadPose.RegripRod;
                        reloadPoseTime=0f;
                        visualShells=0;
                    }
                    break;
                case ReloadPose.RegripRod:
                    reloadPoseTime+=dt;
                    if (reloadPoseTime>=RegripRodDuration) reloadPose=ReloadPose.LowerRod;
                    break;
                case ReloadPose.LowerRod:
                    reloadPark=Mathf.MoveTowards(reloadPark,0f,dt/LowerRodDuration);
                    if (reloadPark<=0f) reloadPose=ReloadPose.Carry;
                    break;
            }
        }

        void UpdateReloadTorso(float dt,float shellTime)
        {
            float reachBehind=reloadPose switch
            {
                ReloadPose.HangRod => Blend(reloadPark,.10f,.85f),
                ReloadPose.InsertShells when shellTime<1f => 1f-Blend(shellTime,0f,.29f),
                ReloadPose.RegripRod => Blend(reloadPoseTime,0f,RegripRodDuration),
                ReloadPose.LowerRod => Blend(reloadPark,.12f,1f),
                _ => 0f
            };
            float progress=Mathf.Repeat(shellTime,1f);
            float reachForShell=Blend(progress,.04f,.28f)*(1f-Blend(progress,.30f,.54f));
            float seatShell=Blend(progress,.29f,.67f)*(1f-Blend(progress,.76f,1f));
            Vector3 target=new Vector3(
                reloadWeaponPose*6f-reachBehind*7f+reachForShell*7f+seatShell*15f,
                -reachBehind*19f+reachForShell*7f-seatShell*11f,
                reachBehind*9f+reachForShell*6f-seatShell*5f);
            reloadTorso=Vector3.Lerp(reloadTorso,target,1f-Mathf.Exp(-dt*24f));
        }

        public void Pose(float delta, Vector2 intent,float facing,float pitch,float viewYaw,Vector3 anchor,bool alive,RunPhase phase)
        {
            float dt=Mathf.Max(0f,delta);
            if (!alive || phase==RunPhase.Cleared) dt=Time.unscaledDeltaTime;
            float actionDelta=phase==RunPhase.Combat && !owner.InputSuspended ? Mathf.Min(dt,.075f) : 0f;
            clock+=dt;
            castTime+=dt; releaseTime+=dt; jumpTime+=actionDelta; landTime+=actionDelta; hurtTime+=dt; pickupTime+=dt; deathTime+=dt;
            bool recoiling = alive && owner.RecoilingShot;
            float turnRate=dt>.0001f ? Mathf.DeltaAngle(previousYaw,facing)/dt : 0f;
            previousYaw=facing;
            bank=Mathf.MoveTowards(bank,Mathf.Clamp(-turnRate*.042f,-11f,11f)-intent.x*4f,dt*64f);
            float shot = recoiling ? Pulse(owner.ShotRecoilElapsed, owner.ShotRecoilDuration) : 0f;
            float hurt=Pulse(hurtTime,.28f);
            float happy=pickupTime<.5f ? Mathf.Sin(pickupTime*Mathf.PI*4f)*Pulse(pickupTime,.5f) : 0f;
            bool air=!owner.Grounded && alive;
            bool hooked=owner.Roped && alive;
            bool swinging=owner.Swinging && alive;
            bool kicking=owner.Kicking && alive;
            if (!alive || hooked) jumping=false;
            float prepare=!air && alive && !hooked ? Blend(owner.JumpPreparation,0f,.8f) : 0f;
            bool jumpAir=jumping && air && !kicking;
            float push=jumpAir ? Pulse(jumpTime,.14f) : 0f;
            float reach=jumpAir ? Blend(-owner.Velocity.y,.30f,5.2f)*Blend(jumpTime,.14f,.27f) : 0f;
            float knees=jumpAir ? Blend(jumpTime,.055f,.25f)*(1f-reach) : 0f;
            float land=!air && alive && !hooked ? landingStrength*Blend(landTime,0f,.043f)*
                (1f-Blend(landTime,.06f,LandingDuration)) : 0f;
            float crouch=Mathf.Max(prepare*.075f,land*.090f);
            float jumpBalance=push*.65f+knees*.70f+reach*.42f;
            PlayPawContact(alive && !air && !hooked && !kicking && phase == RunPhase.Combat);
            if (lineWasHooked && !hooked)
            {
                returnFrom=lineEnd;
                Release();
            }
            lineWasHooked=hooked;
            float kickProgress=kicking ? kick.progress : 0f;
            float tuck=kicking ? Mathf.Sin(Mathf.PI*Mathf.Clamp01(kickProgress/.51f)) : 0f;
            float strike=kicking ? Blend(kickProgress,.29f,.58f)*(1f-Blend(kickProgress,.79f,1f)*.65f) : 0f;
            AdvanceReloadPose(actionDelta,alive);
            float shellTime=reloadPose==ReloadPose.InsertShells ? reloadPoseTime/owner.ReloadShellDuration : 0f;
            float reloadProgress=Mathf.Repeat(shellTime,1f);
            float reload=Blend(reloadProgress,0f,.37f)*(1f-Blend(reloadProgress,.74f,1f));
            float reloadReady=reloadPose==ReloadPose.InsertShells ? 1f :
                reloadPose==ReloadPose.HangRod ? Blend(reloadPark,.60f,1f)*.65f : 0f;
            reloadWeaponPose=Mathf.MoveTowards(reloadWeaponPose,reloadReady,actionDelta*10f);
            UpdateReloadTorso(alive ? actionDelta : dt,shellTime);
            bool firing=alive && (recoiling || owner.SpinningShot);
            firingPose=Mathf.MoveTowards(firingPose,firing ? 1f : 0f,dt*(firing ? 48f : 9f));
            float flip = alive && owner.SpinningShot ? owner.ShotSpinProgress : 0f;
            float flipLift = Mathf.Sin(Mathf.PI * flip);
            float death=alive ? 0f : Mathf.SmoothStep(0f,1f,deathTime/.58f);
            float breath=Mathf.Sin(clock*3.3f);
            Quaternion bodyFacing=Quaternion.Euler(0f,facing,0f);
            Vector3 forward=bodyFacing*Vector3.forward;
            Vector3 right=bodyFacing*Vector3.right;
            transform.localPosition=Vector3.up*(breath*.007f-crouch-push*.038f-death*.075f+tuck*.045f+strike*.12f)
                +Vector3.forward*(strike*.14f-tuck*.045f);
            float swingPitch=swinging ? -15f : hooked&&!kicking ? -6f : 0f;
            float swingRoll=swinging ? Mathf.Clamp(Vector3.Dot(owner.Velocity,right)*1.6f,-15f,15f) : 0f;
            swingBodyPitch=Mathf.MoveTowards(swingBodyPitch,swingPitch,dt*145f);
            swingBodyRoll=Mathf.MoveTowards(swingBodyRoll,swingRoll,dt*115f);
            transform.localRotation=Quaternion.Euler(swingBodyPitch+tuck*12f-strike*15f,tuck*22f-strike*26f,
                bank+swingBodyRoll+death*76f+strike*11f-tuck*6f);
            for (int i=0;i<bones.Length;i++) if (bones[i]!=null) sampled[i]=bones[i].localRotation;
            applied=true;

            float gaitTarget=alive && !air && !hooked && phase==RunPhase.Combat ? Mathf.InverseLerp(.35f,5.5f,locomotion) : 0f;
            gaitWeight=Mathf.MoveTowards(gaitWeight,gaitTarget,dt*8f);
            float stride=0f;
            if (bones[FootR] && bones[FootL])
            {
                float step=Vector3.Dot(bones[FootR].position-bones[FootL].position,forward);
                stride=Mathf.Clamp(step*4.8f,-1f,1f)*gaitWeight;
            }
            float forwardLean=Mathf.Clamp(Vector3.Dot(owner.Velocity,forward)/6.4f,-.55f,1f)*gaitWeight;
            turnLag=Mathf.MoveTowards(turnLag,Mathf.Clamp(-turnRate*.024f,-12f,12f),dt*105f);
            airPitch=Mathf.MoveTowards(airPitch,air&&!hooked ? Mathf.Clamp(-owner.Velocity.y*1.5f,-11f,11f) : 0f,dt*90f);
            Vector3 pull=hooked ? (anchor-owner.RopeOrigin).normalized : Vector3.zero;
            ropeLean=Vector2.MoveTowards(ropeLean,new Vector2(Vector3.Dot(pull,right),Vector3.Dot(pull,forward)),dt*6f);

            // The chest leads the windup and follow-through while the left paw still aims the cast.
            float castWeight=1f-Blend(CarryReturn,0f,1f);
            float windup=Blend(castTime,0f,.085f)*(1f-Blend(castTime,.085f,.152f))*castWeight;
            float followThrough=Blend(castTime,.085f,.152f)*(1f-Blend(castTime,.16f,.27f))*castWeight;
            float castFocus=Blend(castTime,0f,.065f)*(1f-Blend(castTime,.17f,.28f))*castWeight;
            float carryMotion=1f-castFocus*.92f;
            float pullMotion=1f-castFocus*.67f;
            Vector3 torso=new Vector3(
                breath*1.5f+forwardLean*13f*carryMotion+airPitch+ropeLean.y*8f*pullMotion-windup*10f+followThrough*18f
                    -shot*22f-flipLift*5f+prepare*19f-push*9f+knees*17f+reach*7f+land*22f+hurt*-12f+happy*-7f+strike*-18f,
                (stride*17f+turnLag)*carryMotion+ropeLean.x*14f*pullMotion-windup*29f+followThrough*30f+shot*14f+flipLift*8f,
                (stride*7f+turnLag*.25f)*carryMotion-ropeLean.x*13f*pullMotion-windup*8f+followThrough*7f-shot*5f)+reloadTorso;
            float spineShare=bones[Spine] ? .36f : 0f;
            RotateInFacing(Spine,bodyFacing,torso*spineShare);
            RotateInFacing(Chest,bodyFacing,torso*(1f-spineShare));
            Vector3 head=new Vector3(Mathf.Clamp(pitch*.29f,-17f,18f)+hurt*10f+happy*9f-torso.x*.52f+reloadTorso.x*.46f,
                -torso.y*.68f+ropeLean.x*5f+reloadTorso.y*.33f,-torso.z*.72f);
            RotateInFacing(Head,bodyFacing,head);
            Rotate(Tail,Vector3.up,Mathf.Sin(clock*3.1f)*9f-bank*.8f-strike*39f+tuck*28f);
            Rotate(TailEnd,Vector3.up,Mathf.Sin(clock*3.1f-.75f)*9f-strike*17f+tuck*18f);
            Rotate(Tail,right,air ? -12f-push*16f+knees*9f : 3f+land*14f);

            Vector3 aim=(Quaternion.Euler(pitch,viewYaw,0f)*Vector3.forward);
            float reloadArms=alive ? reloadWeaponPose*(1f-firingPose) : 0f;
            Vector3 carryArm=Vector3.down+right*.33f-forward*(.12f+stride*.68f);
            Vector3 carryForearm=Vector3.down*.76f+right*.13f+forward*(.39f-stride*.74f);
            carryArm=Vector3.Slerp(carryArm,Vector3.down*.67f+right*.64f+forward*.40f,jumpBalance);
            carryForearm=Vector3.Slerp(carryForearm,Vector3.down*.55f+right*.18f+forward*.77f,jumpBalance);
            Vector3 aimedArm=forward*(.80f+flipLift*.15f)+right*(.31f+flipLift*.23f)+Vector3.down*(.56f-flipLift*.30f);
            Vector3 aimedForearm=aim*.88f+right*(.13f+flipLift*.20f)+Vector3.up*(.06f+flipLift*.80f);
            Vector3 upperTarget=Vector3.Slerp(carryArm,aimedArm,firingPose);
            Vector3 lowerTarget=Vector3.Slerp(carryForearm,aimedForearm,firingPose);
            AimBone(ArmR,ElbowR,Vector3.Slerp(upperTarget,Vector3.down+right*.19f,reloadArms),.91f);
            AimBone(ElbowR,HandR,Vector3.Slerp(lowerTarget,forward*.83f-right*.58f+Vector3.up*.50f,reloadArms),.94f);
            Rotate(ArmR,right,-shot*13f);
            Rotate(HandR,right,-flipLift*32f);
            if (jumpAir)
            {
                float lead=rightPawLeads ? jumpPace : -jumpPace;
                PoseJumpLeg(ThighR,ShinR,FootR,forward,right,lead,push,knees,reach);
                PoseJumpLeg(ThighL,ShinL,FootL,forward,-right,-lead,push,knees,reach);
            }
            else if (air||kicking)
            {
                float rise=air ? Mathf.Clamp(owner.Velocity.y*.085f,-.6f,1f) : 0f;
                Vector3 attack=(anchor-owner.RopeOrigin).normalized;
                AimBone(ThighR,ShinR,Vector3.Slerp(Vector3.down+forward*(.14f+rise*.24f+tuck*2.2f),
                    attack+right*.1f+Vector3.up*.5f,strike),kicking ? 1f : .78f);
                AimBone(ShinR,FootR,Vector3.Slerp(Vector3.down+forward*(-.28f-rise*.24f-tuck*1.6f),
                    attack+Vector3.up*.36f,strike),kicking ? 1f : .7f);
                AimBone(ThighL,ShinL,Vector3.down+forward*(-.26f+rise*.2f),.65f);
                AimBone(ShinL,FootL,Vector3.down-forward*(.26f+Mathf.Max(0,rise)*.46f+strike*.54f),.72f);
            }
            else if (crouch>.001f)
            {
                PlantPaw(ThighR,ShinR,FootR,forward+right*.18f,crouch);
                PlantPaw(ThighL,ShinL,FootL,forward-right*.18f,crouch);
            }
            if (gun!=null)
            {
                Vector3 palm=bones[HandR]!=null ? Palm(HandR,ElbowR) : owner.Position+right*.20f+Vector3.up*.50f;
                float targetPitch=Mathf.Clamp(pitch,-64f,72f);
                recoilAim=firing ? targetPitch : Mathf.MoveTowards(recoilAim,targetPitch,dt*360f);
                Quaternion carry=Quaternion.Euler(29f+stride*11f+death*42f,facing+14f-stride*7f,-8f+stride*8f+death*25f);
                Quaternion aimed=Quaternion.Euler(recoilAim,viewYaw,0f);
                Quaternion load=Quaternion.Euler(-21f-reload*6f,facing-35f,-19f-reload*5f);
                Quaternion pose=Quaternion.Slerp(Quaternion.Slerp(carry,aimed,firingPose),load,reloadArms);
                Quaternion spin = Quaternion.AngleAxis(-360f * Mathf.SmoothStep(0f, 1f, flip), Vector3.right);
                gun.SetPositionAndRotation(palm+right*(.008f+flipLift*.028f),pose * spin);
                float weaponKick = recoiling ? Pulse(owner.ShotRecoilElapsed,.19f) : 0f;
                gunRecoil.SetLocalPositionAndRotation(Vector3.back*(weaponKick*.095f),Quaternion.Euler(-weaponKick*22f,0f,0f));
                if (leverMesh != null) leverMesh.SetBlendShapeWeight(0,reload*100f);
            }
            UpdatePelletTraces(recoiling);
            PoseLeftHand(forward,right,aim,anchor,hooked,stride,shellTime,jumpBalance);
            if (bones[HandL]) lastLeftPalm=transform.InverseTransformPoint(Palm(HandL,ElbowL));
            UpdateCable(hooked,anchor,forward,right);
            scarf?.Pose(actionDelta,owner.Velocity,turnRate,hooked||kicking,land);

            MotionLabel=!alive ? "Down" : kicking ? "Kick" : reloadPose==ReloadPose.InsertShells ? "Reload" :
                owner.CyclingShot ? (recoiling ? "Fire" : owner.SpinningShot ? "Flip" : "ShotIdle") :
                hurtTime<.23f ? "Hurt" : pickupTime<.50f ? "Pickup" : castTime<CastDuration&&!rodReleased ? "Cast" : swinging ? "Swing" : hooked ? "Reel" :
                releaseTime<.22f ? "Release" : prepare>0f || jumpAir && jumpTime<.09f ? "Jump" : air ? (owner.Velocity.y>0f ? "Rise" : "Fall") :
                landTime<LandingDuration && landingStrength>.05f ? "Land" : locomotion>4.5f ? "Run" : locomotion>.4f ? "Walk" : "Idle";
        }

        void PoseLeftHand(Vector3 forward,Vector3 right,Vector3 aim,Vector3 anchor,bool hooked,float stride,float shellTime,float jumpBalance)
        {
            Vector3 shoulder=bones[ArmL] ? bones[ArmL].position : owner.Position+Vector3.up*.60f-right*.17f;
            Vector3 stowedGrip=shoulder-forward*.164f+Vector3.up*.051f-right*.035f;
            Vector3 stowedDirection=(Vector3.down*.73f+right*.64f-forward*.24f).normalized;
            float lift=stride*stride;
            Vector3 carryGrip=shoulder-right*(.071f+lift*.011f)
                +Vector3.down*(.125f-stride*.025f-jumpBalance*.085f)+forward*(.047f+stride*.082f+jumpBalance*.037f);
            Vector3 carryDirection=(forward*.8f+Vector3.up*(.56f+stride*.22f)-right*(.34f+stride*.12f)).normalized;
            // Follow the sampled upper arm near the ribs while the paw keeps its grip on the rod.
            Vector3 carryPole=-right*(.26f+lift*.10f)-forward*(.74f+stride*.23f)+Vector3.down*.45f;
            if (bones[ElbowL])
            {
                Vector3 animatedArm=(bones[ElbowL].position-shoulder).normalized;
                carryPole=Vector3.Lerp(carryPole.normalized,animatedArm,gaitWeight*.36f);
            }
            Vector3 transferPole=-right*.75f-forward*.52f;
            if (!UsingRod)
            {
                Vector3 guide=shoulder-right*.147f+Vector3.up*.035f-forward*.025f;
                Vector3 transferGrip=Vector3.Lerp(carryGrip,guide,Blend(reloadPark,0f,.55f));
                transferGrip=Vector3.Lerp(transferGrip,stowedGrip,Blend(reloadPark,.42f,1f));
                Vector3 guideDirection=(-right*.77f+Vector3.up*.29f-forward*.51f).normalized;
                Vector3 transferDirection=Vector3.Slerp(carryDirection,guideDirection,Blend(reloadPark,0f,.55f));
                transferDirection=Vector3.Slerp(transferDirection,stowedDirection,Blend(reloadPark,.42f,1f));
                Vector3 hand=transferGrip;
                bool onBack=reloadPose==ReloadPose.InsertShells || reloadPose==ReloadPose.RegripRod;
                if (reloadPose==ReloadPose.InsertShells)
                {
                    Vector3 pickup=shoulder-right*.083f+forward*.045f-Vector3.up*.23f;
                    Vector3 port=gun ? gun.TransformPoint(new Vector3(-.045f,.003f,.105f)) : shoulder+forward*.20f+right*.22f;
                    float insertion=Mathf.Repeat(shellTime,1f);
                    hand=shellTime<1f ? Vector3.Lerp(stowedGrip,pickup,Blend(insertion,0f,.28f)) : pickup;
                    hand=Vector3.Lerp(hand,port,Blend(insertion,.26f,.72f));
                    if (shellTime<visualShells-1) hand=Vector3.Lerp(hand,pickup,Blend(insertion,.78f,1f));
                }
                else if (reloadPose==ReloadPose.RegripRod)
                    hand=Vector3.Lerp(transform.TransformPoint(regripFrom),stowedGrip,Blend(reloadPoseTime,0f,RegripRodDuration));
                PlaceLeftPalm(hand,Vector3.Lerp(carryPole,transferPole,Blend(reloadPark,0f,.62f)));
                Vector3 gripPosition=onBack ? stowedGrip : bones[HandL] ? Palm(HandL,ElbowL) : hand;
                rod.Root.SetPositionAndRotation(gripPosition,Quaternion.LookRotation(transferDirection,right));
                return;
            }

            float pickUp=castStartPark>=1f ? .062f : 0f;
            if (castTime<pickUp)
            {
                PlaceLeftPalm(Vector3.Lerp(transform.TransformPoint(castPalmFrom),stowedGrip,Blend(castTime,0f,pickUp)),transferPole);
                rod.Root.SetPositionAndRotation(stowedGrip,Quaternion.LookRotation(stowedDirection,right));
                return;
            }

            float draw=Blend(castTime,pickUp,.10f);
            float throwLine=Blend(castTime,.10f,.17f);
            float settle=Blend(castTime,.17f,CastDuration);
            float lower=Blend(CarryReturn,0f,1f);
            Vector3 lineAim=hooked ? (anchor-owner.RopeOrigin).normalized : aim;
            Vector3 drawGrip=shoulder-forward*.095f+Vector3.up*.24f-right*.095f;
            Vector3 throwGrip=shoulder+forward*.21f+Vector3.up*.13f-right*.10f;
            Vector3 raisedGrip=shoulder+forward*.045f+Vector3.up*.25f-right*.095f;
            Vector3 initialGrip=Vector3.Lerp(carryGrip,stowedGrip,castStartPark);
            Vector3 grip=Vector3.Lerp(initialGrip,drawGrip,draw);
            grip=Vector3.Lerp(grip,throwGrip,throwLine);
            grip=Vector3.Lerp(grip,raisedGrip,settle);
            grip=Vector3.Lerp(grip,carryGrip,lower);
            Vector3 initialDirection=Vector3.Slerp(carryDirection,stowedDirection,castStartPark);
            Vector3 direction=Vector3.Slerp(initialDirection,(-forward+Vector3.up*.48f).normalized,draw);
            direction=Vector3.Slerp(direction,(lineAim+Vector3.up*.50f+forward*.15f).normalized,throwLine);
            direction=Vector3.Slerp(direction,(Vector3.up*.88f+forward*.34f-right*.29f+lineAim*.22f).normalized,settle);
            direction=Vector3.Slerp(direction,carryDirection,lower);
            Vector3 initialPole=Vector3.Lerp(carryPole,transferPole,castStartPark);
            Vector3 raisedPole=Vector3.Lerp(initialPole,-right+Vector3.up*.19f,draw);
            Vector3 pole=Vector3.Lerp(raisedPole,carryPole,lower);
            PlaceLeftPalm(grip,pole);
            Vector3 palm=bones[HandL] ? Palm(HandL,ElbowL) : grip;
            rod.Root.SetPositionAndRotation(palm,Quaternion.LookRotation(direction,right));
        }

        void PlayPawContact(bool onFoot)
        {
            float speed = owner.GroundTravelSpeed;
            if (!onFoot || owner.InputSuspended || !animator || animator.speed <= 0f || speed < .65f)
            {
                previousPawContact = -1;
                return;
            }

            // Both walk and run clips plant alternate paws at the start and midpoint of the cycle.
            int contact = Mathf.FloorToInt(animator.GetCurrentAnimatorStateInfo(0).normalizedTime * 2f);
            if (previousPawContact >= 0 && contact > previousPawContact)
                owner.Sound?.Play(NightCue.Footstep, Mathf.Lerp(.42f, .64f, Mathf.InverseLerp(1f, 6.4f, speed)), 120);
            previousPawContact = contact;
        }

        void UpdateCable(bool hooked,Vector3 anchor,Vector3 forward,Vector3 right)
        {
            const float returnDuration = .19f;
            Vector3 start=rod.Tip;
            float swing=Mathf.Sin(clock*6.5f) * (.027f + Mathf.Min(locomotion*.004f,.028f));
            Vector3 rest=start+Vector3.down*.13f+right*(swing-.075f)+forward*.025f;
            float park=Mathf.SmoothStep(0f,1f,reloadPark);
            rest=Vector3.Lerp(rest,start+right*.07f+Vector3.up*.03f,park);
            bool retrieving=!hooked && releaseTime<returnDuration;
            float travel=Blend(castTime,.09f,AlleyPlayer.SurfaceLatchDelay);
            if (hooked) lineEnd=Vector3.Lerp(rest,anchor,travel);
            else if (retrieving) lineEnd=Vector3.LerpUnclamped(returnFrom,rest,Mathf.SmoothStep(0f,1f,releaseTime/returnDuration));
            else if (!rodReleased && castTime < .31f) lineEnd=Vector3.Lerp(rest,castTarget,travel * (1f-Blend(castTime,.16f,.31f)));
            else lineEnd=rest;

            // The ferrule is the final vertex of the visible rope. The feather blades dangle below it.
            float roll=hooked?17f:Mathf.Lerp(Mathf.Sin(clock*7f)*11f + (retrieving?24f:0f),58f,park);
            rod.Tassel.SetPositionAndRotation(lineEnd,Quaternion.LookRotation(forward,Vector3.up)*Quaternion.Euler(6f,15f,roll));
            // Do not leave floating props when the camera is forced inside the cat.
            // Keep an attached rope readable in a corner, emerging below the eye.
            bool close = bodyHiddenForCamera;
            featherRenderer.forceRenderingOff = close && (!hooked || travel < 1f);
            cable.enabled = !close || (hooked && travel >= 1f);
            if (close && hooked) start = closeLineOrigin;
            float droop=hooked ? .04f : Mathf.Min(.09f,Vector3.Distance(start,lineEnd)*.13f);
            cable.SetPosition(0,start);
            cable.SetPosition(1,Vector3.Lerp(start,lineEnd,.33f)+Vector3.down*droop);
            cable.SetPosition(2,Vector3.Lerp(start,lineEnd,.66f)+Vector3.down*droop);
            cable.SetPosition(3,lineEnd);
        }

        void OnDestroy()
        {
            rod?.Dispose();
            scarf?.Dispose();
            if (lineMaterial!=null) Destroy(lineMaterial);
            if (tracerMaterial!=null) Destroy(tracerMaterial);
        }
    }
}
