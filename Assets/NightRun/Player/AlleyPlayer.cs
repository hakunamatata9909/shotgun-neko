using System;
using ShotgunNeko.Contracts;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ShotgunNeko.Night
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public sealed partial class AlleyPlayer : MonoBehaviour, IPlayer, ITraversalRules
    {
        const float WeaponTimeEpsilon = .00001f;
        const float JumpWindupSeconds = .045f;
        const float ShotSpinFraction = 7f / 13f / 1.10f;
        const float RecoilAndHoldFraction = (1f - ShotSpinFraction) * .5f;
        const float ShotShakeSeconds = .17f, HitShakeSeconds = .24f, MaxShakeDegrees = 4.5f;

        [Header("Movement")]
        [SerializeField, Min(.1f)] float runSpeed = 6.4f;
        [SerializeField, Min(.1f)] float groundAcceleration = 46f;
        [SerializeField, Min(.1f)] float airAcceleration = 10f;
        [SerializeField, Min(.1f)] float jumpSpeed = 6.8f;
        [SerializeField, Min(.1f)] float gravity = 17f;
        [Header("Fishing line")]
        [SerializeField, Min(1f)] float maxRopeRange = 14f;
        [SerializeField, Min(0f)] float ropeCooldownSeconds = 1f;
        [SerializeField, Min(.1f)] float executionReach = 1.2f;
        [SerializeField, Min(.1f)] float reelSpeed = 13f;
        [SerializeField, Min(.1f)] float reelAcceleration = 40f;
        [SerializeField, Min(0f)] float ropeSlackAllowance = 2f;
        [Header("Surface grapple")]
        [SerializeField, Min(.1f)] float surfacePullAcceleration = 30f;
        [SerializeField, Min(.1f)] float surfacePullSpeed = 14f;
        [SerializeField, Min(0f)] float surfaceAirControl = 8f;
        [SerializeField, Range(.1f,1f)] float surfaceGravityScale = .45f;
        [SerializeField, Min(.85f)] float wallKickReach = 1.65f;
        [SerializeField, Min(.1f)] float wallKickOutwardSpeed = 8.5f;
        [SerializeField, Min(.1f)] float wallKickUpwardSpeed = 10.5f;
        [Header("Arcade shotgun")]
        [SerializeField, Min(.1f)] float recoilSpeed = 6.6f;
        [SerializeField, Min(.15f)] float shotCycleSeconds = 1f;
        [SerializeField, Min(.05f)] float reloadSeconds = .40f;
        [SerializeField, Min(1f)] float shotRange = 46f;
        [SerializeField, Range(0f,8f)] float spreadDegrees = 3.1f;
        [SerializeField, Min(1)] int damagePerPellet = 1;
        [Header("View")]
        [SerializeField, Min(.01f)] float mouseSensitivity = .12f;
        [SerializeField, Min(.2f)] float cameraDistance = 2.45f;
        [SerializeField] float shoulderOffset = .44f;
        [SerializeField] float eyeHeight = .82f;
        [SerializeField, Range(0f, 5f)] float shotShakeDegrees = 2.4f;
        [SerializeField, Range(0f, 5f)] float hitShakeDegrees = 2.8f;
        [SerializeField, Min(1)] int maxHealth = 10;

        static readonly Vector2[] PelletOffsets = {
            Vector2.zero, new Vector2(.91f,.32f), new Vector2(-.63f,.74f),
            new Vector2(.23f,-.92f), new Vector2(-.88f,-.43f), new Vector2(.35f,.84f),
            new Vector2(1.14f,-.21f), new Vector2(.69f,-.87f), new Vector2(-.26f,-1.12f),
            new Vector2(-1.11f,.18f), new Vector2(-.14f,1.13f), new Vector2(.19f,.41f)
        };
        const int StandardPellets = 6;
        const float RopePressWindow = .15f, ShotPressWindow = .12f;
        const int GoldenShellPoints = 3;
        const float ComboWindowSeconds = 4f;
        const float SwingShotWindow = 1f, KickRopeCooldown = .22f, RescueSeconds = .75f;
        const float SpringWindow = .42f, SpringHeightSpeed = 8.9f, SpringTravelSpeed = 7.2f;
        internal const float SurfaceLatchDelay = .16f;
        readonly int[] upgrades = new int[Enum.GetValues(typeof(UpgradeKind)).Length];
        readonly int[] struckIds = new int[PelletOffsets.Length * 2];
        readonly int[] struckHalfDamage = new int[PelletOffsets.Length * 2];
        readonly bool[] struckWithBounce = new bool[PelletOffsets.Length * 2];
        readonly Vector3[] pelletTraceEnds = new Vector3[PelletOffsets.Length];
        readonly Vector3?[] pelletBounces = new Vector3?[PelletOffsets.Length];
        readonly RaycastHit[] hits = new RaycastHit[32];
        readonly RaycastHit[] crowdedHits = new RaycastHit[128];
        readonly AlleyCameraOcclusion cameraOcclusion = new();
        CharacterController body;
        IWorldTargets targets;
        IRunFlow flow;
        Camera view;
        AlleyCatPose cat;
        Vector3 velocity;
        float yaw, pitch, bodyYaw, fireCycleLeft, reloadLeft, groundGrace, jumpBuffer, jumpWindup;
        float swingShotLeft, airPeak, rescueLeft, normalTimeScale, rescueTimeScale;
        float wallKickShotLeft, comboTimeLeft;
        float springLeft, kickView, normalFov, speedFov;
        float lastOrbitLength = float.PositiveInfinity;
        float lookScale = 1f, motionScale = 1f;
        bool invertLook;
        public float LookScale => lookScale;
        public float MotionScale => motionScale;
        public bool InvertedLook => invertLook;
        bool springQueued;
        float shotShakeUntil, hitShakeUntil, hitShakeStrength, hitShakeSide = 1f;
        Vector2 moveInput;
        bool jumpEdge, fireEdge, reloadEdge, ropeHeld, previousRope, wasGrounded;
        bool ropePressQueued, shotPressQueued;
        Vector2 heldLook;
        float lookHold;
        bool configured, inputSuspended, menuPaused, reloadPending;
        float nextCameraFloorDiagnostic, nextPlayerFallDiagnostic;
        int ropeId, kickGeneration;
        int rescuedOnStage, lastStage;
        Vector3 ropeAnchor;
        Collider swingSurface;
        Vector3 localSurfacePoint;
        Vector3 localSurfaceNormal;
        float surfacePullAge, ropeCooldownLeft;
        bool surfacePull;
        RunPhase lastPhase;
        static bool ShowsCombatWorld(RunPhase phase) => phase is RunPhase.Combat or RunPhase.ChoosingUpgrade;
        public bool ExternalInput { get; set; }
        public bool InputSuspended
        {
            get => inputSuspended || menuPaused;
            set
            {
                inputSuspended = value;
                if (value) { ClearInput(); Detach(false); }
                Sound?.SetReloadPaused(value || lastPhase != RunPhase.Combat || (cat != null && cat.UsingRod));
                if (configured && !ExternalInput)
                    NightPointer.SetCombat(!InputSuspended && flow != null && flow.Current.Phase == RunPhase.Combat);
            }
        }

        internal void SetMenuPaused(bool paused)
        {
            menuPaused = paused;
            if (paused)
            {
                moveInput = Vector2.zero;
                jumpEdge = fireEdge = reloadEdge = false;
                ropePressQueued = shotPressQueued = false;
                springQueued = false;
                ClearCameraShake();
            }
            if (configured && !ExternalInput)
                NightPointer.SetCombat(!InputSuspended && lastPhase == RunPhase.Combat);
        }

        internal void SetViewControls(float look, float motion, bool invert)
        {
            lookScale = Mathf.Clamp(look, .25f, 2.5f);
            motionScale = Mathf.Clamp01(motion);
            invertLook = invert;
            if (motionScale == 0f)
            {
                ClearCameraShake();
                kickView = speedFov = 0f;
                if (view && normalFov > 0f) view.fieldOfView = normalFov;
            }
        }
        public float MaxRopeRange => maxRopeRange;
        public float ExecutionReach => executionReach;
        public float PlayerRadius => body != null ? body.radius : .24f;
        public float PlayerHeight => body != null ? body.height : .92f;
        public float GroundRunSpeed => runSpeed;
        public int MaxHealth => maxHealth;
        public int Ammo { get; private set; } = 2;
        public int Capacity { get; private set; } = 2;
        public int Health { get; private set; } = 10;
        public bool IsAlive => Health > 0;
        public Vector3 Position => transform.position;
        public Vector3 Velocity => velocity;
        internal float GroundTravelSpeed { get; private set; }
        public bool Grounded => body != null && body.enabled && body.isGrounded;
        internal float JumpPreparation => jumpWindup > 0f ? 1f - jumpWindup / JumpWindupSeconds : 0f;
        public int RopeTargetId => ropeId;
        public bool ReelingMachine { get; private set; }
        public bool Roped => ropeId > 0 || SurfaceSwing;
        public float RopeCooldownRemaining => ropeCooldownLeft;
        public bool SurfaceSwing => swingSurface is not null;
        public bool Swinging => Roped && surfacePull;
        public int ComboPoints { get; private set; }
        public float ComboTimeFraction => comboTimeLeft / ComboWindowSeconds;
        public bool GoldenShellReady => ComboPoints == GoldenShellPoints;
        public string LastComboAction { get; private set; } = string.Empty;
        public bool Kicking { get; private set; }
        public bool CyclingShot => fireCycleLeft > 0f;
        internal float ShotRecoilDuration => shotCycleSeconds * RecoilAndHoldFraction;
        float ShotHoldDuration => shotCycleSeconds * RecoilAndHoldFraction;
        float ShotSpinDuration => shotCycleSeconds * ShotSpinFraction;
        public bool RecoilingShot => fireCycleLeft - (shotCycleSeconds - ShotRecoilDuration) > WeaponTimeEpsilon;
        public bool SpinningShot => !RecoilingShot && fireCycleLeft - ShotHoldDuration > WeaponTimeEpsilon;
        internal float ShotRecoilElapsed => Mathf.Clamp(shotCycleSeconds - fireCycleLeft, 0f, ShotRecoilDuration);
        internal float ShotSpinProgress => SpinningShot
            ? Mathf.Clamp01(1f - (fireCycleLeft - ShotHoldDuration) / ShotSpinDuration)
            : 0f;
        public bool Reloading => reloadLeft > 0f;
        public float ReloadProgress => Reloading ? 1f - reloadLeft / reloadSeconds : 0f;
        internal bool ShowingReload => Reloading && !cat.UsingRod;
        internal bool PreparingReload => reloadPending && CyclingShot && !RecoilingShot && !SpinningShot;
        internal float ReloadShellDuration => reloadSeconds;
        internal int ReloadInsertionsNeeded => Capacity - Ammo -
            (Ammo == 0 && Capacity >= 2 && GetUpgradeLevel(UpgradeKind.DoubleClack) > 0 ? 1 : 0);
        public string MotionLabel => cat != null ? cat.MotionLabel : "Idle";
        public int LastVolleyTargets { get; private set; }
        public int LastVolleyPelletsHit { get; private set; }
        public Vector3 RopeOrigin => Position + Vector3.up * .53f - transform.right * .13f;
        // Ballistics use the raised firing position even while the visible gun is down.
        public Vector3 Muzzle => Position + Vector3.up * .52f +
            Quaternion.Euler(0f, yaw, 0f) * Vector3.right * .19f + AimDirection * .46f;
        public Vector3 AimDirection => Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;
        internal Collider AimCollider { get; private set; }
        public bool HasAimTarget { get; private set; }
        public bool PointerLocked => NightPointer.Locked;
        public event Action Died;
        public event Action<string> Feedback;
        internal NightAudio Sound { get; set; }
        internal MarketSparks Sparks { get; private set; }
        // The campaign socket supplies the opening exercise. Practice arenas and replay drivers
        // own their own aim, and never have to know about the generated city.
        internal Func<bool> OpeningPractice { get; set; }
        internal Func<Vector3?> OpeningTarget { get; set; }
        int openingAimFrames;
        bool firstMoveReported;
        public TargetKind? AimKind { get; private set; }
        public int AirChain { get; private set; }
        public int BestAirChain { get; private set; }
        public float AirShotWindow => Grounded ? 0f : swingShotLeft;
        public float SpringRemaining => springLeft;

        void Awake() => EnsureController();

        void EnsureController()
        {
            if (body != null) return;
            body = GetComponent<CharacterController>();
            body.height = .92f;
            body.radius = .24f;
            body.center = new Vector3(0f, .46f, 0f);
            body.stepOffset = .22f;
            body.slopeLimit = 55f;
            body.skinWidth = .025f;
            body.minMoveDistance = 0f;
            // Camera clearance, sight and muzzle casts must skip the shooter's own capsule.
            gameObject.layer = 2;
        }

        public void Configure(IWorldTargets world, IRunFlow run, Camera camera, GameObject catPrefab, GameObject gunPrefab)
        {
            EnsureController();
            if (flow != null) flow.Changed -= OnPhase;
            cameraOcclusion.Clear();
            cameraOcclusion.Prepare();
            ClearCameraShake();
            targets = world;
            flow = run;
            lastOrbitLength = float.PositiveInfinity;
            view = camera;
            if (view) normalFov = view.fieldOfView;
            if (Application.isPlaying) Sparks ??= new MarketSparks(transform);
            if (cat == null)
            {
                var visuals = new GameObject("Marmalade · performance");
                visuals.transform.SetParent(transform, false);
                cat = visuals.AddComponent<AlleyCatPose>();
                cat.Configure(this, catPrefab, gunPrefab, PelletOffsets.Length);
            }
            yaw = bodyYaw = transform.eulerAngles.y;
            pitch = 6f;
            configured = true;
            if (flow != null)
            {
                flow.Changed += OnPhase;
                OnPhase(flow.Current);
            }
            PlaceCamera();
        }

        void OnDestroy()
        {
            if (flow != null) flow.Changed -= OnPhase;
            cameraOcclusion.Dispose();
            Sparks?.Dispose();
            if (configured && !ExternalInput) NightPointer.Dispose();
        }

        void OnDisable()
        {
            ClearInput();
            cameraOcclusion.Clear();
            ClearCameraShake();
            EndRescue();
        }

        void OnPhase(RunState state)
        {
            if (state.Stage != lastStage || state.Phase is RunPhase.Intro or RunPhase.GameOver or RunPhase.Cleared)
                ClearCombo();
            if (!ShowsCombatWorld(state.Phase)) cameraOcclusion.Clear();
            if (state.Phase != RunPhase.Combat)
            {
                if (state.Phase != RunPhase.GameOver) ClearCameraShake();
                Sparks?.Clear();
                EndRescue();
            }
            if (state.Phase != RunPhase.Combat || lastPhase != RunPhase.Combat)
            {
                ClearInput();
                Detach(false);
                if (state.Phase == RunPhase.Combat && state.Stage != lastStage) ropeCooldownLeft = 0f;
                if (!ExternalInput)
                {
                    NightPointer.SetCombat(state.Phase == RunPhase.Combat && !InputSuspended);
                }
            }
            if (state.Phase == RunPhase.ChoosingUpgrade && lastPhase != state.Phase) cat?.Pickup();
            Sound?.SetReloadPaused(state.Phase != RunPhase.Combat || InputSuspended || (cat != null && cat.UsingRod));
            lastPhase = state.Phase;
            lastStage = state.Stage;
        }

        // The device and replay drivers submit the same commands, consumed once in Update.
        public void SetInput(Vector2 move, bool jumpPressed, bool holdRope, bool firePressed, bool reloadPressed = false)
        {
            if (menuPaused) return;
            moveInput = Vector2.ClampMagnitude(move, 1f);
            jumpEdge |= jumpPressed;
            fireEdge |= firePressed;
            reloadEdge |= reloadPressed;
            ropeHeld = holdRope;
        }

        void ClearInput()
        {
            moveInput = heldLook = Vector2.zero;
            lookHold = 0f;
            jumpEdge = fireEdge = reloadEdge = ropeHeld = previousRope = false;
            ropePressQueued = shotPressQueued = false;
            jumpWindup = jumpBuffer = 0f;
            springQueued = false;
            springLeft = 0f;
        }

        void ReadDevices()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) NightPointer.Release();
            if (shotPressQueued && !NightPointer.AcceptsFire) shotPressQueued = false;
            bool firePressed = NightPointer.ReadFirePressed();
            Vector2 delta = NightPointer.ReadLookDelta();
            if (delta.sqrMagnitude > 0f) openingAimFrames = 0;
            float gain = mouseSensitivity * lookScale;
            yaw += delta.x * gain;
            pitch = Mathf.Clamp(pitch - delta.y * gain * (invertLook ? -1f : 1f), -82f, 86f);
            if (keyboard == null)
            {
                SetInput(Vector2.zero, false, false, firePressed);
                return;
            }
            // An embedded web player can forbid mouse capture. Arrow taps
            // do fine adjustments, while a continuous press can turn all the way.
            Vector2 turn = new Vector2(
                (keyboard.rightArrowKey.isPressed ? 1 : 0) - (keyboard.leftArrowKey.isPressed ? 1 : 0),
                (keyboard.upArrowKey.isPressed ? 1 : 0) - (keyboard.downArrowKey.isPressed ? 1 : 0));
            if (turn == Vector2.zero || Vector2.Dot(turn, heldLook) <= 0) lookHold = 0;
            heldLook = turn;
            if (turn.sqrMagnitude > 0)
            {
                openingAimFrames = 0;
                float dt = Mathf.Min(.05f,Time.deltaTime);
                float speed = Mathf.SmoothStep(38f,174f,Mathf.InverseLerp(.075f,.39f,lookHold));
                lookHold += dt;
                yaw += speed * turn.x * dt;
                pitch = Mathf.Clamp(pitch - speed * turn.y * dt * .62f, -82f,86f);
            }
            firePressed |= keyboard.eKey.wasPressedThisFrame;
            float x = (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0);
            float y = (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0);
            SetInput(new Vector2(x,y), keyboard.spaceKey.wasPressedThisFrame,
                keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed, firePressed, keyboard.rKey.wasPressedThisFrame);
        }

        public void AimAt(Vector3 world)
        {
            if (view == null) return;
            Vector3 pivot = Position + Vector3.up * eyeHeight;
            Vector3 initial = world - pivot;
            if (initial.sqrMagnitude < .0001f) return;
            yaw = Mathf.Atan2(initial.x, initial.z) * Mathf.Rad2Deg;
            pitch = -Mathf.Atan2(initial.y, new Vector2(initial.x, initial.z).magnitude) * Mathf.Rad2Deg;
            for (int i = 0; i < 4; i++)
            {
                PlaceCamera();
                Vector3 direction = world - view.transform.position;
                yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
                pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(direction.normalized.y, -1f, 1f)) * Mathf.Rad2Deg, -82f, 86f);
            }
            PlaceCamera();
        }

        void PlaceCamera(bool render = false)
        {
            if (view == null) return;
            Quaternion orbit = Quaternion.Euler(pitch, yaw, 0f);
            // A sweep starting inside a wall misses it. Reach the eye from inside the player capsule first.
            Vector3 center = transform.TransformPoint(body.center);
            Vector3 eyeOffset = Position + Vector3.up * eyeHeight - center;
            float eyeDistance = cameraOcclusion.WorldClearance(center, eyeOffset.normalized, eyeOffset.magnitude);
            Vector3 pivot = center + eyeOffset.normalized * eyeDistance;
            // No shot can be fired during the strike. Move the rendered camera to
            // the side of the line for this brief beat. All aim rays stay unchanged.
            float side = render ? Mathf.SmoothStep(0f, 1f, kickView) * motionScale : 0f;
            if (side > 0f)
                orbit = Quaternion.Euler(pitch + side * 5.5f, yaw - side * 41f, 0f);
            Vector3 arm = orbit * new Vector3(shoulderOffset - side * .22f, .10f - side * .2f, -cameraDistance + side * .4f);
            float length = arm.magnitude;
            Vector3 dir = arm / length;
            length = cameraOcclusion.WorldClearance(pivot, dir, length);
            // Looking down on an open rooftop, a wall behind the shoulder
            // can collapse the camera all the way to the cat's feet. Retain
            // the vertical part of the orbit by sliding up that wall. Check
            // both the slide and the new line of sight for overhangs.
            float rise = (arm.y - length * dir.y) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(30f, 58f, pitch));
            if (rise > .025f)
            {
                Vector3 wall = dir * length;
                float lift = cameraOcclusion.WorldClearance(pivot + wall, Vector3.up, rise);
                Vector3 raised = wall + Vector3.up * lift;
                float distance = raised.magnitude;
                if (distance > length + .01f)
                {
                    Vector3 candidate = raised / distance;
                    if (cameraOcclusion.WorldClearance(pivot, candidate, distance) >= distance - .001f)
                    {
                        dir = candidate;
                        length = distance;
                    }
                }
            }
            // Collide immediately, but ease out of narrow doorways. Read the same cap
            // for every aim query this frame and advance it only once in LateUpdate.
            if (motionScale > 0f && lastOrbitLength < length)
                length = Mathf.Min(length, lastOrbitLength + 16f * Mathf.Min(Time.deltaTime, .05f));
            Vector3 cameraPosition = pivot + length * dir;
            if (Grounded && cameraPosition.y < Position.y && cameraOcclusion.FloorAboveCamera(cameraPosition, Position.y, out float floor))
            {
                LogTraversalDepth("Camera floor guard", cameraPosition, ref nextCameraFloorDiagnostic);
                length = Mathf.Clamp((floor + AlleyCameraOcclusion.ClearanceRadius - pivot.y) / dir.y, 0f, length);
                cameraPosition = pivot + length * dir;
            }
            // Gameplay rays use the stable orbit. Shake is applied to the rendered camera after clearance.
            view.transform.SetPositionAndRotation(cameraPosition, render ? orbit * CameraShake() : orbit);
            if (!render) return;
            if (ShowsCombatWorld(lastPhase)) cameraOcclusion.UpdateForeground(cameraPosition, pivot);
            lastOrbitLength = length;
            cat.UpdateCameraClearance(length, view.transform);
        }

        Quaternion CameraShake()
        {
            Vector3 angles = Vector3.zero;
            float now = Time.unscaledTime;
            if (now >= shotShakeUntil && now >= hitShakeUntil) return Quaternion.identity;
            float shot = (shotShakeUntil - now) / ShotShakeSeconds;
            if (shot > 0f)
            {
                float phase = (1f - shot) * 2f * Mathf.PI;
                float strength = shotShakeDegrees * shot * shot;
                angles.x -= strength * Mathf.Cos(phase);
                angles.z += strength * .22f * Mathf.Sin(phase);
            }
            float hit = (hitShakeUntil - now) / HitShakeSeconds;
            if (hit > 0f)
            {
                float phase = (1f - hit) * 4f * Mathf.PI;
                float strength = hitShakeStrength * hit * hit;
                angles.y += hitShakeSide * strength * Mathf.Cos(phase);
                angles.z += hitShakeSide * strength * .70f * Mathf.Cos(phase + .5f);
            }
            return Quaternion.Euler(Vector3.ClampMagnitude(angles, MaxShakeDegrees) * motionScale);
        }

        void ShakeFromHit(int damage)
        {
            hitShakeUntil = Time.unscaledTime + HitShakeSeconds;
            hitShakeSide = -hitShakeSide;
            hitShakeStrength = hitShakeDegrees * Mathf.Lerp(1f, 1.45f, Mathf.InverseLerp(1f, 5f, damage));
        }

        void ClearCameraShake()
        {
            bool hadShake = shotShakeUntil > 0f || hitShakeUntil > 0f;
            shotShakeUntil = hitShakeUntil = 0f;
            if (hadShake && view) view.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
        }

        void LogTraversalDepth(string cause, Vector3 cameraPosition, ref float nextLog)
        {
            if (!Debug.isDebugBuild || !Application.isPlaying || Time.unscaledTime < nextLog) return;
            nextLog = Time.unscaledTime + 2f;
            Debug.LogWarning($"{cause}: stage={lastStage} player={Position:F3} camera={cameraPosition:F3} " +
                $"velocity={velocity:F3} grounded={Grounded}", this);
        }

        void Update()
        {
            if (menuPaused) return;
            if (rescueLeft > 0f)
            {
                if (Time.unscaledDeltaTime >= rescueLeft) EndRescue();
                else rescueLeft -= Time.unscaledDeltaTime;
            }
            if (!configured || view == null) return;
            cat.Prepare(Time.deltaTime, !InputSuspended && flow != null && flow.Current.Phase == RunPhase.Combat);
            if (!IsAlive || flow == null || flow.Current.Phase != RunPhase.Combat)
            {
                ClearInput();
                return;
            }
            if (InputSuspended) { ClearInput(); return; }
            if (openingAimFrames > 0)
            {
                // The play button can run after the world's spawn tick. Allow exactly one more
                // update in that case, and never correct a player's own mouse movement.
                openingAimFrames--;
                if (!ExternalInput && OpeningTarget?.Invoke() is Vector3 target)
                {
                    AimAt(target);
                    openingAimFrames = 0;
                }
            }
            if (!ExternalInput) ReadDevices();
            float dt = Mathf.Min(Time.deltaTime, .075f);
            if (dt <= 0f) return;
            if (ComboPoints > 0 && !GoldenShellReady && OpeningPractice?.Invoke() != true)
            {
                comboTimeLeft -= Time.deltaTime;
                if (comboTimeLeft <= 0f) ClearCombo();
            }
            wallKickShotLeft = Mathf.Max(0f, wallKickShotLeft - Time.deltaTime);
            PlaceCamera();
            Ray sight = new Ray(view.transform.position, view.transform.forward);
            bool surfaceFound = FirstSurface(sight, shotRange + cameraDistance, out var aimHit);
            AimCollider = surfaceFound ? aimHit.collider : null;
            var ropeHit = SignCast(sight,aimHit);
            HasAimTarget = TryGetRopeAim(ropeHit, out var point, out int aimedId, out bool fixedPoint);
            if (!HasAimTarget) AimKind = null;
            swingShotLeft = Mathf.Max(0f, swingShotLeft - dt);
            if (ConsumeRopePress(dt)) TryAttach(sight, ropeHit, point, aimedId, fixedPoint);
            groundGrace = Grounded ? .095f : Mathf.Max(0f, groundGrace - dt);
            jumpBuffer = jumpEdge ? .12f : Mathf.Max(0f, jumpBuffer - dt);
            bool releasedSwing = !ropeHeld && previousRope && Swinging;
            bool launched = TrySpring(dt) || TryKickOffWall(dt) || TryStepOnCloud();
            if (!ropeHeld && previousRope && !Kicking) Detach(true);
            previousRope = ropeHeld;
            bool fired = ConsumeShotPress(dt);
            Vector3 shotImpulse = fired ? Fire(sight, surfaceFound, aimHit, launched) : Vector3.zero;
            TickMotion(dt, releasedSwing || launched, shotImpulse);
            jumpEdge = fireEdge = reloadEdge = false;
            // The supported streets sit at y=0. A deeper fall is recovered by the run flow.
            if (Position.y < -.35f) LogTraversalDepth("Player below street", view.transform.position, ref nextPlayerFallDiagnostic);
            if (Position.y < -22f) TakeDamage(Health);
        }

        void LateUpdate()
        {
            if (!configured || view == null || menuPaused) return;
            float dt = Mathf.Min(.075f, Time.deltaTime);
            kickView = Mathf.MoveTowards(kickView, Kicking ? 1f : 0f, dt * (Kicking ? 4f : 6f));
            if (RecoilingShot || (Roped && !Kicking) || lastPhase != RunPhase.Combat) kickView = 0f;
            float rush = lastPhase == RunPhase.Combat && !Grounded && !Kicking ?
                5f * Mathf.InverseLerp(7f, 15f, velocity.magnitude) : 0f;
            speedFov = Mathf.MoveTowards(speedFov, rush, dt * 19f);
            view.fieldOfView = normalFov + speedFov * motionScale;
            PlaceCamera(render: true);
            cat.Pose(Time.deltaTime, moveInput, bodyYaw, pitch, yaw, ropeAnchor, IsAlive, lastPhase);
            if (lastPhase == RunPhase.Combat)
            {
                Sparks?.Trail(Position + Vector3.up * .32f, velocity, !Grounded && velocity.sqrMagnitude > 90f &&
                    (Roped || swingShotLeft > 0f));
                Sparks?.Render(view);
            }
        }

        bool ConsumeRopePress(float dt)
        {
            if (!ropeHeld || Roped || Kicking) ropePressQueued = false;
            else if (!previousRope && ropeCooldownLeft <= RopePressWindow)
            {
                // A Shift held across a menu or respawn is not a fresh device press.
                var keyboard = Keyboard.current;
                ropePressQueued = ExternalInput || (keyboard != null &&
                    (keyboard.leftShiftKey.wasPressedThisFrame || keyboard.rightShiftKey.wasPressedThisFrame));
            }
            ropeCooldownLeft = ropeCooldownLeft > dt + .0001f ? ropeCooldownLeft - dt : 0f;
            if (!ropePressQueued || ropeCooldownLeft > 0f) return false;
            ropePressQueued = false;
            return true;
        }

        bool ConsumeShotPress(float dt)
        {
            if (reloadEdge && !fireEdge) TryBeatReload();
            if (reloadEdge && Ammo < Capacity) reloadPending = true;
            if (Kicking || Ammo == 0 || Reloading || reloadPending) shotPressQueued = false;
            else if (fireEdge && CyclingShot && fireCycleLeft <= ShotPressWindow) shotPressQueued = true;
            bool wantsShot = !Kicking && Ammo > 0 && (fireEdge || shotPressQueued);
            if (!(wantsShot && Reloading)) AdvanceWeapon(dt, wantsShot);
            if (!wantsShot || CyclingShot) return false;
            shotPressQueued = false;
            return true;
        }

        bool FirstSurface(Ray ray, float length, out RaycastHit first, int ignoredTarget = 0)
        {
            first = default;
            var buffer = hits;
            int count = Physics.RaycastNonAlloc(ray, buffer, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            if (count == buffer.Length)
            {
                buffer = crowdedHits;
                count = Physics.RaycastNonAlloc(ray, buffer, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
                if (count == buffer.Length)
                {
                    buffer = Physics.RaycastAll(ray, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
                    count = buffer.Length;
                }
            }
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                ref RaycastHit hit = ref buffer[i];
                if (hit.distance >= nearest) continue;
                if (hit.collider.isTrigger || ignoredTarget > 0)
                {
                    int id = 0;
                    bool registered = targets != null && targets.TryGetTargetId(hit.collider, out id);
                    if ((hit.collider.isTrigger && !registered) || (registered && id == ignoredTarget)) continue;
                }
                nearest = hit.distance;
                first = hit;
            }
            return !float.IsPositiveInfinity(nearest);
        }

        bool ClearTo(Vector3 origin, Vector3 point, int acceptedId)
        {
            Vector3 gap = point - origin;
            float length = gap.magnitude;
            if (length < .04f || !FirstSurface(new Ray(origin, gap / length), length - .035f, out var seen)) return true;
            return acceptedId != 0 && targets != null && targets.TryGetTargetId(seen.collider, out var id) && id == acceptedId;
        }

        bool TryGetRopeAim(RaycastHit hit, out Vector3 point, out int id, out bool fixedPoint)
        {
            point = default;
            id = 0;
            fixedPoint = false;
            var collider = hit.collider;
            if (!collider) return false;
            if (targets != null && targets.TryGetTargetId(collider, out id))
            {
                if (!targets.TryGetRopeTarget(id, out var target)) return false;
                point = target.Anchor;
                AimKind = target.Kind;
                fixedPoint = target.Kind == TargetKind.Sign;
            }
            else
            {
                var building = collider.GetComponentInParent<RopeSwingSurface>();
                if (collider.isTrigger || !building || !building.isActiveAndEnabled) return false;
                point = hit.point;
                AimKind = null;
                fixedPoint = true;
            }
            Vector3 origin = RopeOrigin;
            return (point-origin).sqrMagnitude <= maxRopeRange*maxRopeRange && ClearTo(origin, point, id);
        }

        void TryAttach(Ray sight, RaycastHit hit, Vector3 point, int id, bool fixedPoint)
        {
            if (Roped || Kicking || ropeCooldownLeft > 0f) return;
            Sound?.Play(NightCue.RodCast, .31f);
            if (!HasAimTarget)
            {
                Vector3 origin = RopeOrigin;
                Vector3 gap = Vector3.ClampMagnitude((hit.collider ? hit.point : sight.GetPoint(maxRopeRange + cameraDistance)) - origin, maxRopeRange);
                Vector3 end = FirstSurface(new Ray(origin, gap.normalized), gap.magnitude, out var obstacle)
                    ? obstacle.point : origin + gap;
                cat.Cast(end);
                return;
            }
            cat.Cast(point);
            springLeft = 0f;
            springQueued = false;
            ReelingMachine = AimKind == TargetKind.Machine;
            ropeId = id;
            ropeAnchor = point;
            if (id == 0)
            {
                swingSurface = hit.collider;
                localSurfacePoint = swingSurface.transform.InverseTransformPoint(point);
                localSurfaceNormal = swingSurface.transform.InverseTransformDirection(hit.normal);
            }
            surfacePull = fixedPoint;
            surfacePullAge = 0f;
            if (!fixedPoint) Sound?.PlayAt(NightCue.RopeAttach, point, .63f, 48);
            Feedback?.Invoke("Hook");
        }

        bool TrySpring(float dt)
        {
            // Space during the kick is an intention only. The registry must confirm the
            // same generation's execution before we can launch, even on a pooled actor.
            if (ReelingMachine)
            {
                springQueued |= jumpEdge;
                jumpBuffer = 0f;
                return false;
            }
            if (springLeft <= 0f || Roped) return false;
            if (!springQueued && !jumpEdge)
            {
                springLeft = Mathf.Max(0f, springLeft - dt);
                return false;
            }
            springLeft = groundGrace = jumpWindup = jumpBuffer = 0f;
            springQueued = false;
            Vector3 wish = new(moveInput.x, 0f, moveInput.y);
            // With no direction, give the cat room to look back at the lane.
            Vector3 planar = wish.sqrMagnitude > .04f ? wish.normalized * SpringTravelSpeed : Vector3.back * 3f;
            velocity = Quaternion.Euler(0f, yaw, 0f) * planar + Vector3.up * SpringHeightSpeed;
            wallKickShotLeft = 0f;
            swingShotLeft = SwingShotWindow;
            cat.TakeOff();
            Sparks?.Burst(Position);
            Sound?.Play(NightCue.RopeRelease, .42f, 43);
            ExtendAirChain();
            Feedback?.Invoke("Spring");
            return true;
        }

        bool TryKickOffWall(float dt)
        {
            if (jumpBuffer <= 0f || !SurfaceSwing || GetUpgradeLevel(UpgradeKind.WallKick) == 0 ||
                surfacePullAge + dt < SurfaceLatchDelay || !RefreshAnchor(out _)) return false;
            if ((ropeAnchor - RopeOrigin).sqrMagnitude > wallKickReach * wallKickReach) return false;
            Vector3 normal = swingSurface.transform.TransformDirection(localSurfaceNormal);
            if (Mathf.Abs(normal.y) > .55f || !ClearTo(RopeOrigin, ropeAnchor, 0)) return false;

            // A buffered press may land on the very tick the cast latches, before its automatic release.
            surfacePullAge = Mathf.Max(surfacePullAge, SurfaceLatchDelay);
            Detach(true);
            Vector3 outward = Vector3.ProjectOnPlane(normal, Vector3.up).normalized;
            velocity += outward * Mathf.Max(0f, wallKickOutwardSpeed - Vector3.Dot(velocity, outward));
            velocity.y = Mathf.Max(velocity.y, wallKickUpwardSpeed);
            jumpBuffer = jumpWindup = groundGrace = 0f;
            swingShotLeft = SwingShotWindow;
            wallKickShotLeft = SwingShotWindow;
            cat.TakeOff();
            Sparks?.Burst(Position);
            Sound?.PlayAt(NightCue.GrappleKick, ropeAnchor, .45f, 40);
            Feedback?.Invoke("벽차기!");
            return true;
        }

        void Detach(bool effect)
        {
            if (!Roped && !Kicking) return;
            // A cast that was interrupted before the line became taut costs no cooldown.
            if (!surfacePull || surfacePullAge >= SurfaceLatchDelay) ropeCooldownLeft = ropeCooldownSeconds;
            if (effect && surfacePull && surfacePullAge >= SurfaceLatchDelay && !Grounded)
            {
                swingShotLeft = SwingShotWindow;
            }
            ropeId = 0;
            ReelingMachine = false;
            swingSurface = null;
            surfacePull = false;
            surfacePullAge = 0f;
            Kicking = false;
            springQueued = false;
            ++kickGeneration;
            cat?.CancelKick();
            if (effect)
            {
                cat?.Release();
                Sound?.Play(NightCue.RopeRelease, .46f);
                Feedback?.Invoke("Release");
            }
        }

        void TickMotion(float dt, bool releasedSwing, Vector3 shotImpulse)
        {
            bool standing = Grounded;
            Quaternion heading = Quaternion.Euler(0f, yaw, 0f);
            Vector3 intent = heading * new Vector3(moveInput.x, 0f, moveInput.y);
            if (standing && velocity.y < 0f) velocity.y = Roped ? 0f : -2f;
            if (jumpBuffer > 0f && groundGrace > 0f && jumpWindup <= 0f && !Kicking)
            {
                jumpBuffer = groundGrace = 0f;
                jumpWindup = JumpWindupSeconds;
            }
            if (jumpWindup > 0f)
            {
                jumpWindup -= dt;
                if (jumpWindup <= 0f)
                {
                    velocity.y = Mathf.Max(velocity.y, jumpSpeed);
                    cat.TakeOff();
                }
            }
            Vector3 lateral = new Vector3(velocity.x, 0f, velocity.z);
            if (standing && !Roped && !releasedSwing)
                lateral = Vector3.MoveTowards(lateral, intent * runSpeed, groundAcceleration * dt);
            else if (!Swinging && moveInput.sqrMagnitude > .001f)
            {
                float deficit = runSpeed - Vector3.Dot(lateral, intent.normalized);
                if (deficit > 0f) lateral += intent * Mathf.Min(airAcceleration * dt, deficit);
            }
            velocity.x = lateral.x;
            velocity.z = lateral.z;
            // Apply recoil after movement input. A shot can boost a jump as soon as it launches.
            if (standing && velocity.y <= 0f) shotImpulse.y = 0f;
            velocity += shotImpulse;
            if (Roped) AdvanceRope(dt, intent);
            else velocity.y -= gravity * dt;
            Vector3 displacement = velocity * dt;
            float downwardSpeed = -velocity.y;
            Vector3 beforeMove = Position;
            airPeak = standing ? beforeMove.y : Mathf.Max(airPeak, beforeMove.y);
            CollisionFlags flags = body.Move(displacement);
            Vector3 travel = Position - beforeMove;
            travel.y = 0f;
            if (!firstMoveReported && !ExternalInput && moveInput.sqrMagnitude > .01f && travel.sqrMagnitude > .000001f)
            {
                firstMoveReported = true;
                NightPointer.MarkMove();
            }
            GroundTravelSpeed = standing && Grounded ? travel.magnitude / dt : 0f;
            if ((flags & CollisionFlags.Below) != 0 && velocity.y < 0f) velocity.y = Roped ? 0f : -2f;
            if ((flags & CollisionFlags.Above) != 0 && velocity.y > 0f) velocity.y = 0f;
            if (Grounded && !wasGrounded)
            {
                AirChain = 0;
                cloudSpent = false;
                swingShotLeft = wallKickShotLeft = 0f;
                cat.Land(downwardSpeed);
                if (downwardSpeed > 3f) Sparks?.Dust(Position, Mathf.InverseLerp(1.5f, 8f, downwardSpeed));
                if (downwardSpeed > 2.8f) Sound?.Play(NightCue.Landing, .34f);
                int rank = GetUpgradeLevel(UpgradeKind.RoofLanding);
                if (rank > 0 && downwardSpeed > 5f && airPeak - Position.y >= 2.8f)
                {
                    var (radius, duration) = RoofLandingAtRank(rank);
                    targets?.StaggerMachines(Position, radius, duration);
                    Feedback?.Invoke("옥상에서 냥착륙!");
                }
            }
            wasGrounded = Grounded;
            bodyYaw = Mathf.MoveTowardsAngle(bodyYaw, yaw, dt * 520f);
            transform.rotation = Quaternion.Euler(0f, bodyYaw, 0f);
        }

        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.normal.y > .55f || hit.normal.y < -.55f) return;
            float inward = Vector3.Dot(velocity, hit.normal);
            if (inward < 0f) velocity -= hit.normal * inward;
        }

        void AdvanceRope(float dt, Vector3 intent)
        {
            if (!RefreshAnchor(out var target))
            {
                Detach(true);
                velocity.y -= gravity * dt;
                return;
            }
            Vector3 gap = ropeAnchor - RopeOrigin;
            float distance = gap.magnitude;
            if (distance > maxRopeRange + ropeSlackAllowance || !ClearTo(RopeOrigin, ropeAnchor, ropeId))
            {
                Detach(true);
                velocity.y -= gravity * dt;
                return;
            }
            if (Swinging)
            {
                ApplySurfacePull(dt, intent, gap, distance);
                return;
            }
            if (target.Kind == TargetKind.Machine && distance <= executionReach && !Kicking)
            {
                Kicking = true;
                springQueued |= jumpEdge;
                jumpWindup = jumpBuffer = 0f;
                cat.StartKick(++kickGeneration, OnKickAnimationEnded);
                Feedback?.Invoke("Kick");
            }
            if (Kicking)
            {
                // Match the moving anchor without pushing the capsule through the target.
                velocity = gap.normalized * Mathf.Clamp((distance - .80f) * 14f, -4f, reelSpeed);
                return;
            }
            float speed = Mathf.Min(reelSpeed, Mathf.Max(0f, distance - .38f) * 7f);
            velocity = Vector3.MoveTowards(velocity, gap.normalized * speed, reelAcceleration * dt);
        }

        bool RefreshAnchor(out RopeTarget target)
        {
            target = default;
            if (SurfaceSwing)
            {
                if (!swingSurface || !swingSurface.enabled || !swingSurface.gameObject.activeInHierarchy) return false;
                ropeAnchor = swingSurface.transform.TransformPoint(localSurfacePoint);
                return true;
            }
            if (targets == null || !targets.TryGetRopeTarget(ropeId, out target)) return false;
            ropeAnchor = target.Anchor;
            return true;
        }

        void ApplySurfacePull(float dt, Vector3 intent, Vector3 gap, float distance)
        {
            float previousAge = surfacePullAge;
            surfacePullAge += dt;
            if (surfacePullAge < SurfaceLatchDelay)
            {
                if (!Grounded) velocity.y -= gravity * dt;
                return;
            }
            if (previousAge < SurfaceLatchDelay)
            {
                Sound?.PlayAt(NightCue.RopeAttach, ropeAnchor, .63f, 48);
                Sparks?.Burst(ropeAnchor);
            }
            if (distance <= .85f)
            {
                Detach(true);
                if (!Grounded) velocity.y -= gravity * dt;
                return;
            }

            Vector3 toward = gap / distance;
            float ramp = Mathf.Lerp(.35f, 1f, Mathf.InverseLerp(SurfaceLatchDelay, SurfaceLatchDelay + .24f, surfacePullAge));
            float inwardSpeed = Vector3.Dot(velocity, toward);
            float pull = Mathf.Clamp(surfacePullSpeed - inwardSpeed, 0f, surfacePullAcceleration * ramp * dt);
            float speedLimit = Mathf.Max(surfacePullSpeed, velocity.magnitude);
            // The reel only adds velocity along the line; input steers across that line.
            velocity += toward * pull + Vector3.ProjectOnPlane(intent, toward) * (surfaceAirControl * dt);
            if (!Grounded || gap.y <= .25f)
                velocity.y -= gravity * Mathf.Lerp(1f, surfaceGravityScale, Mathf.InverseLerp(.20f, 1.20f, gap.y)) * dt;
            velocity = Vector3.ClampMagnitude(velocity, speedLimit);
        }

        void OnKickAnimationEnded(int generation)
        {
            if (!Kicking || generation != kickGeneration || !IsAlive || flow.Current.Phase != RunPhase.Combat) return;
            int id = ropeId;
            Vector3 origin = RopeOrigin;
            bool requestedSpring = springQueued;
            Detach(false);
            if (!targets.TryGetRopeTarget(id, out var target) || (target.Anchor - origin).sqrMagnitude > executionReach * executionReach) return;
            if (targets.TryExecute(id, origin) == ExecutionResult.Executed)
            {
                if (flow.Current.Phase != RunPhase.Combat || !IsAlive) return;
                springLeft = SpringWindow;
                springQueued = requestedSpring;
                ropeCooldownLeft = Mathf.Min(ropeCooldownLeft, KickRopeCooldown);
                Sound?.PlayAt(NightCue.GrappleKick, target.Anchor, .45f, 40);
                Sparks?.Hit(Vector3.Lerp(target.Anchor, origin, .40f), true, kick:true);
                Feedback?.Invoke("Executed");
                StrikeRipple(target.Anchor);
                if (GetUpgradeLevel(UpgradeKind.KickPump) > 0)
                {
                    if (Ammo < Capacity) Ammo++;
                    fireCycleLeft = reloadLeft = 0f;
                    reloadPending &= Ammo < Capacity;
                    Sound?.CancelReload();
                    Sound?.Play(NightCue.Reload, .52f, 35);
                    Feedback?.Invoke("냥펀치 펌프!");
                }
                else Feedback?.Invoke("날아차기 성공 · 로프 대기 단축!");
                AwardCombo(2, "날아차기");
            }
        }

        void AdvanceWeapon(float dt, bool wantsShot)
        {
            if (CyclingShot)
            {
                fireCycleLeft -= dt;
                if (fireCycleLeft > WeaponTimeEpsilon) return;
                fireCycleLeft = 0f;
            }

            if (!reloadPending || (wantsShot && Ammo > 0)) return;
            bool usingRod = cat.UsingRod;
            Sound?.SetReloadPaused(usingRod);
            if (usingRod) return;

            if (!Reloading)
            {
                StartReloadShell();
                return;
            }

            reloadLeft -= dt;
            if (reloadLeft > WeaponTimeEpsilon) return;
            float carry = Mathf.Max(0f, -reloadLeft);
            reloadLeft = 0f;
            bool doubleClack = Ammo == 0 && Capacity >= 2 && GetUpgradeLevel(UpgradeKind.DoubleClack) > 0;
            Ammo += doubleClack ? 2 : 1;
            Feedback?.Invoke("ShellLoaded");
            if (doubleClack)
            {
                Sound?.Play(NightCue.Reload, .44f, 43);
                Feedback?.Invoke("ShellLoaded");
                Feedback?.Invoke("쌍철컥!");
            }
            reloadPending = Ammo < Capacity;
            if (!reloadPending)
            {
                Sound?.CancelReload();
                Feedback?.Invoke("Reloaded");
            }
            else if (!wantsShot) StartReloadShell(carry);
        }

        void StartReloadShell(float elapsed = 0f)
        {
            beatTried = false;
            reloadLeft = Mathf.Max(WeaponTimeEpsilon, reloadSeconds - elapsed);
            Sound?.PlayReload(reloadSeconds, elapsed);
            Feedback?.Invoke("ReloadStarted");
        }

        Vector3 Fire(Ray sight, bool surface, RaycastHit centerHit, bool launched)
        {
            // The controller still reports the previous grounded state on the launch tick.
            bool airborne = launched || !Grounded;
            bool swingShot = swingShotLeft > 0f && airborne;
            bool wallKickShot = wallKickShotLeft > 0f && airborne;
            bool goldenShot = GoldenShellReady;
            if (goldenShot) ClearCombo();
            bool fireworks = swingShot && GetUpgradeLevel(UpgradeKind.AirFireworks) > 0;
            swingShotLeft = 0f;
            bool pierce = Ammo == 1 && GetUpgradeLevel(UpgradeKind.LastShell) > 0;
            bool billiards = GetUpgradeLevel(UpgradeKind.AlleyBilliards) > 0;
            int pelletCount = fireworks ? PelletOffsets.Length : StandardPellets;
            reloadLeft = 0f;
            Sound?.CancelReload();
            fireCycleLeft = shotCycleSeconds;
            Sound?.PlayShotgun(goldenShot);
            --Ammo;
            shotShakeUntil = Time.unscaledTime + ShotShakeSeconds;
            LastVolleyTargets = LastVolleyPelletsHit = 0;
            Vector3 muzzle = Muzzle;
            Vector3 targetPoint = surface ? centerHit.point : sight.GetPoint(shotRange);
            Vector3 forward = targetPoint - muzzle;
            forward = Vector3.Dot(forward, sight.direction) > .015f ? forward.normalized : sight.direction;
            Quaternion cone = Quaternion.LookRotation(forward, Vector3.up);
            float spread = Mathf.Tan(spreadDegrees * Mathf.Deg2Rad);
            // Check from the body as well as from the tip when the prop overlaps cover.
            Vector3 shoulder = Position + Vector3.up * .51f;
            Vector3 toMuzzle = muzzle - shoulder;
            bool blocked = FirstSurface(new Ray(shoulder, toMuzzle.normalized), toMuzzle.magnitude, out var blocker);
            for (int i = 0; i < pelletCount; i++)
            {
                if (blocked)
                {
                    if (targets != null && targets.TryGetTargetId(blocker.collider, out int id))
                        RecordPelletHit(id, false);
                    pelletBounces[i] = null;
                    pelletTraceEnds[i] = blocker.point;
                    continue;
                }
                Vector2 offset = PelletOffsets[i] * spread;
                Vector3 dir = cone * new Vector3(offset.x, offset.y, 1f).normalized;
                pelletTraceEnds[i] = TracePellet(new Ray(muzzle, dir), pierce, billiards, out pelletBounces[i]);
            }
            LastFireworkHits = 0;
            if (fireworks) LaunchFirework();
            bool hitTarget = false, killedTarget = false, refund = false;
            int volleyPoints = 0;
            bool bankedKill = false;
            for (int i = 0; i < LastVolleyTargets; i++)
            {
                int id = struckIds[i];
                bool located = targets.TryGetRopeTarget(id, out var target);
                bool ordinary = swingShot && !refund && located && target.Kind == TargetKind.Machine;
                // Round half-HP upward once per target, after all direct and banked pellets.
                int damage = goldenShot ? struckHalfDamage[i] : (struckHalfDamage[i] + 1) / 2;
                var result = targets.ApplyShotgunHit(id, damage);
                if (located && result != HitResult.Rejected)
                    Sparks?.Hit(Vector3.MoveTowards(target.Anchor, muzzle, .32f), result == HitResult.Killed, boss:target.Kind==TargetKind.Boss);
                hitTarget |= result != HitResult.Rejected;
                if (result != HitResult.Killed) continue;
                killedTarget = true;
                refund |= ordinary;
                if (!goldenShot)
                {
                    volleyPoints += struckWithBounce[i] || wallKickShot ? 2 : 1;
                    bankedKill |= struckWithBounce[i];
                }
            }
            if (refund)
            {
                // One confirmed airborne finish can start another swing before landing.
                // A simultaneous splash or second victim never grants another charge.
                if (Ammo < Capacity) Ammo++;
                ropeCooldownLeft = 0f;
                cloudSpent = false;
                ExtendAirChain();
            }
            if (volleyPoints > 0)
                AwardCombo(volleyPoints, bankedKill ? "도탄 처치" : wallKickShot ? "벽차기 처치" : "처치");
            reloadPending = Ammo == 0;
            cat.Fire(pelletTraceEnds, pelletBounces, pelletCount, blocked, fireworks || pierce, goldenShot);
            Feedback?.Invoke("Shot");
            if (goldenShot) Feedback?.Invoke("GoldenShot");
            if (goldenShot && hitTarget) StampFish();
            if (hitTarget) Feedback?.Invoke(killedTarget ? "ShotKill" : "ShotHit");
            if (fireworks) Feedback?.Invoke("공중 폭죽!");
            if (pierce) Feedback?.Invoke("탄창 바닥 긁기!");
            if (refund)
            {
                Feedback?.Invoke("AirRefund");
                Feedback?.Invoke("공중 처치 · 탄약 1발 회수!");
            }
            return -sight.direction * (fireworks && sight.direction.y < -.25f ? recoilSpeed * 1.45f : recoilSpeed);
        }

        Vector3 TracePellet(Ray ray, bool pierce, bool billiards, out Vector3? bouncePoint)
        {
            const float surfaceOffset = .001f;
            float remaining = shotRange;
            int piercedId = 0;
            bouncePoint = null;
            RaycastHit hit;
            while (FirstSurface(ray, remaining, out hit, piercedId))
            {
                if (targets != null && targets.TryGetTargetId(hit.collider, out int id))
                {
                    RecordPelletHit(id, bouncePoint.HasValue);
                    if (!pierce || piercedId != 0) break;
                    piercedId = id;
                    continue;
                }
                if (!billiards || bouncePoint.HasValue || hit.normal.y < -.1f || hit.distance + surfaceOffset >= remaining)
                    break;

                bouncePoint = hit.point;
                Vector3 reflected = Vector3.Reflect(ray.direction, hit.normal);
                ray = new Ray(hit.point + reflected * surfaceOffset, reflected);
                remaining -= hit.distance + surfaceOffset;
            }
            float visibleRange = Mathf.Min(remaining, 22f);
            if (hit.collider && (hit.distance <= visibleRange || bouncePoint.HasValue)) return hit.point;
            return ray.GetPoint(visibleRange);
        }

        void RecordPelletHit(int id, bool reflected)
        {
            int slot = 0;
            while (slot < LastVolleyTargets && struckIds[slot] != id) slot++;
            if (slot == LastVolleyTargets)
            {
                struckIds[slot] = id;
                struckHalfDamage[slot] = 0;
                struckWithBounce[slot] = false;
                ++LastVolleyTargets;
            }
            struckHalfDamage[slot] += damagePerPellet * (reflected ? 1 : 2);
            struckWithBounce[slot] |= reflected;
            ++LastVolleyPelletsHit;
        }

        void ExtendAirChain()
        {
            if (!IsAlive || flow.Current.Phase!=RunPhase.Combat) return;
            AirChain++;
            BestAirChain=Mathf.Max(BestAirChain,AirChain);
        }

        void AwardCombo(int points, string action)
        {
            if (GoldenShellReady || !IsAlive || flow.Current.Phase != RunPhase.Combat) return;
            ComboPoints = Mathf.Min(GoldenShellPoints, ComboPoints + points);
            comboTimeLeft = ComboWindowSeconds;
            LastComboAction = action;
            if (GoldenShellReady)
            {
                if (Ammo < Capacity) Ammo++;
                if (Ammo == Capacity && reloadPending)
                {
                    reloadPending = false;
                    reloadLeft = 0f;
                    Sound?.CancelReload();
                }
                Sound?.Play(NightCue.Upgrade, .45f, 42);
                Sparks?.Burst(Position + Vector3.up * .37f, golden:true);
            }
            Feedback?.Invoke("Combo");
        }

        void ClearCombo()
        {
            ComboPoints = 0;
            comboTimeLeft = 0f;
            LastComboAction = string.Empty;
        }

        internal void DyeScarf(int colour) => cat?.DyeScarf(colour);

        public void BeginRun(Pose spawn)
        {
            BestAirChain=0;
            ClearCombo();
            FishStamps = 0;
            beatTried = false;
            openingAimFrames = 2;
            HasAimTarget = false;
            AimCollider = null;
            AimKind = null;
            Capacity = Ammo = 2;
            Health = maxHealth;
            Array.Clear(upgrades, 0, upgrades.Length);
            rescuedOnStage = 0;
            EndRescue();
            fireCycleLeft = reloadLeft = 0f;
            reloadPending = false;
            Sound?.CancelReload();
            MoveToSpawn(spawn);
            ropeCooldownLeft = 0f;
            cat?.ResetPerformance();
        }

        public void MoveToSpawn(Pose spawn)
        {
            AirChain=0;
            LastVolleyTargets = LastVolleyPelletsHit = LastFireworkHits = 0;
            cloudSpent = false;
            lastOrbitLength = float.PositiveInfinity;
            EnsureController();
            cameraOcclusion.Clear();
            ClearCameraShake();
            Detach(false);
            ClearInput();
            velocity = Vector3.zero;
            groundGrace = 0f;
            kickView = speedFov = 0f;
            Sparks?.Clear();
            if (view) view.fieldOfView = normalFov;
            GroundTravelSpeed = 0f;
            wasGrounded = false;
            airPeak = spawn.position.y;
            swingShotLeft = wallKickShotLeft = 0f;
            body.enabled = false;
            transform.SetPositionAndRotation(spawn.position, spawn.rotation);
            body.enabled = true;
            bodyYaw = yaw = spawn.rotation.eulerAngles.y;
            pitch = 6f;
            Physics.SyncTransforms();
            PlaceCamera();
        }

        public int TakeDamage(int amount)
        {
            if (amount <= 0 || !IsAlive || flow == null || flow.Current.Phase != RunPhase.Combat || rescueLeft > 0f) return 0;
            int stage = flow.Current.Stage;
            if (amount >= Health && rescuedOnStage != stage && GetUpgradeLevel(UpgradeKind.NineLives) > 0)
            {
                int lost = Health - 1;
                Health = 1;
                Ammo = Capacity;
                fireCycleLeft = reloadLeft = 0f;
                reloadPending = false;
                rescuedOnStage = stage;
                normalTimeScale = Time.timeScale;
                rescueTimeScale = normalTimeScale * .4f;
                rescueLeft = RescueSeconds;
                Time.timeScale = rescueTimeScale;
                Sound?.CancelReload();
                Sound?.Play(NightCue.Upgrade, .62f, 30);
                ShakeFromHit(lost);
                cat?.Hurt();
                Feedback?.Invoke("아홉 목숨!");
                return lost;
            }
            int change = Mathf.Min(Health, amount);
            Health -= change;
            ShakeFromHit(change);
            cat?.Hurt();
            Sound?.Play(NightCue.PlayerHit, .30f, 34);
            Feedback?.Invoke("Hit");
            if (!IsAlive)
            {
                ClearCombo();
                Detach(false);
                ClearInput();
                velocity = Vector3.zero;
                fireCycleLeft = reloadLeft = 0f;
                reloadPending = false;
                Sound?.CancelReload();
                cat?.Die();
                Died?.Invoke();
            }
            return change;
        }

        public int Heal(int amount)
        {
            if (amount <= 0 || !IsAlive || flow == null || flow.Current.Phase != RunPhase.Combat) return 0;
            int change = Mathf.Min(amount, maxHealth - Health);
            Health += change;
            if (change > 0)
            {
                cat?.Pickup();
                Sparks?.Burst(Position + Vector3.up * .28f, heal:true);
                Sound?.Play(NightCue.Churu, .5f);
                Feedback?.Invoke("Healed");
            }
            return change;
        }

        void EndRescue()
        {
            if (rescueLeft <= 0f) return;
            if (Mathf.Approximately(Time.timeScale, rescueTimeScale)) Time.timeScale = normalTimeScale;
            rescueLeft = 0f;
        }

        public int GetUpgradeLevel(UpgradeKind kind)
        {
            int index = (int)kind;
            return (uint)index < (uint)upgrades.Length ? upgrades[index] : 0;
        }

        internal static (float Radius, float Duration) RoofLandingAtRank(int rank)
        {
            int extra = Mathf.Min(rank, 10) - 1;
            return (3.25f + .4f * extra, 1.2f + .1f * extra);
        }

        public bool TryApplyUpgrade(UpgradeOption option)
        {
            int index = (int)option.Kind;
            if (!IsAlive || (uint)index >= (uint)upgrades.Length || option.Amount <= 0) return false;
            int level = upgrades[index];
            if (option.Amount > int.MaxValue - level || (!option.CanStack && (level != 0 || option.Amount != 1))) return false;
            if (option.Kind == UpgradeKind.MagazineCapacity)
            {
                if (option.Amount > int.MaxValue - Capacity) return false;
                Capacity += option.Amount;
            }
            upgrades[index] = level + option.Amount;
            cat?.Pickup();
            Sound?.Play(NightCue.Upgrade, .45f, 42);
            Feedback?.Invoke("Upgraded");
            return true;
        }
    }
}
