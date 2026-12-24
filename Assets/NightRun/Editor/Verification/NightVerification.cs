using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ShotgunNeko.ArtStudies;
using ShotgunNeko.Contracts;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ShotgunNeko.Night.Editor
{
    public static class NightVerification
    {
        internal const string Output = "ArtDrafts/NightRun";
        const string Key = "neko.market.verification.mode";
        static IEnumerator sequence;
        static string activeMode;
        static int frame = -1, failures, checks;
        static double deadline;
        static float previousVolume;
        static NightArena arena;
        static AlleyPlayer player;
        static List<string> log;
        static bool record;
        static readonly HashSet<string> cues = new();

        [MenuItem("Shotgun Neko/Verification/Play contract and traversal checks")]
        public static void RunPlay() => Start("play");
        [MenuItem("Shotgun Neko/Verification/Compare raw and optimized market")]
        public static void RunPerformance() => Start("performance");
        [MenuItem("Shotgun Neko/Verification/Play camera occlusion checks")]
        public static void RunCamera() => Start("camera");
        [MenuItem("Shotgun Neko/Verification/Play robot combat feedback checks")]
        public static void RunRobotFeedback() => Start("robot-feedback");
        [MenuItem("Shotgun Neko/Verification/Play combat combo checks")]
        public static void RunCombo() => Start("combo");

        static void Start(string mode)
        {
            Directory.CreateDirectory(Output);
            EditorSceneManager.OpenScene(NightWebBuild.ArenaScene);
            SessionState.SetString(Key,mode);
            activeMode=mode;frame=-1;
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod] static void Listen(){EditorApplication.update+=Step;}
        static void Step()
        {
            if(!EditorApplication.isPlaying || Time.frameCount < 3 || frame==Time.frameCount)return;
            // Avoid polling the native SessionState string on every measured game frame.
            string mode=activeMode??=SessionState.GetString(Key,"");
            if(mode=="")return;
            frame=Time.frameCount;
            try
            {
                if(sequence==null)
                {
                    previousVolume=AudioListener.volume;
                    AudioListener.volume=0f;
                    arena=Object.FindAnyObjectByType<NightArena>();
                    if(!arena || !arena.Player)throw new Exception("Saved scene did not construct the arena and player.");
                    player=arena.Player; player.ExternalInput=true;
                    log=new List<string>(); cues.Clear(); checks=failures=0;
                    player.Feedback+=Remember; record=false;
                    Time.captureDeltaTime=1f/60f; QualitySettings.vSyncCount=0; Application.targetFrameRate=-1;
                    deadline=EditorApplication.timeSinceStartup+300;
                    sequence = mode switch
                    {
                        "performance" => NightBenchmark.Measure(arena),
                        "camera" => CameraOcclusion(),
                        "robot-feedback" => RobotCombatFeedback(),
                        "combo" => StyleCombo(),
                        _ => Play()
                    };
                }
                if(EditorApplication.timeSinceStartup>deadline)throw new TimeoutException("Verification exceeded 5 minutes.");
                if(!sequence.MoveNext())Finish(mode);
            }
            catch(Exception e)
            {
                Debug.LogException(e);Check(false,"Runner exception",e.ToString());Finish(mode);
            }
        }
        static void Remember(string cue) { if(record)cues.Add(cue); }
        internal static void Check(bool condition,string name,string details="")
        {
            ++checks;if(!condition)++failures;
            string row=(condition?"PASS":"FAIL")+" | "+name+" | "+details;
            log.Add(row); Debug.Log("NEKO_VERIFY "+row);
        }
        static void Finish(string mode)
        {
            SessionState.SetString(Key,"");
            activeMode=null;
            player.Feedback-=Remember;
            Time.captureDeltaTime=0;
            AudioListener.volume=previousVolume;
            File.WriteAllLines(Path.Combine(Output,mode+"-checks.txt"),log);
            Debug.Log($"NEKO_VERIFY_FINISHED mode={mode} passed={checks-failures} failed={failures}");
            sequence=null;
            if(Application.isBatchMode)EditorApplication.Exit(failures==0?0:2);
            else EditorApplication.ExitPlaymode();
        }
        static void ResetRun()
        {
            if(arena.Current.Phase==RunPhase.Combat) player.TakeDamage(int.MaxValue);
            if(!arena.TryStartRun())throw new InvalidOperationException("Unable to reset from "+arena.Current.Phase);
            player.ExternalInput=true;
            player.SetInput(Vector2.zero,false,false,false);
            arena.AutoStart=false;
        }
        static bool FirstTarget(out RopeTarget target) => arena.TryGetRopeTarget(arena.FirstLiveId,out target);
        static Collider HitVolume(int id) => Object.FindObjectsByType<AlleyMachine>(FindObjectsInactive.Exclude)
            .Select(machine=>machine.GetComponentInChildren<Collider>())
            .First(c=>arena.TryGetTargetId(c,out var live)&&live==id);
        internal static void Capture(Camera cam,string relative)
        {
            var previous=RenderTexture.active;var oldTarget=cam.targetTexture;
            var rt=RenderTexture.GetTemporary(640,360,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var image=new Texture2D(640,360,TextureFormat.RGB24,false);
            try
            {
                cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
                image.ReadPixels(new Rect(0,0,640,360),0,0);image.Apply();
                var filename=Path.Combine(Output,relative+".png");Directory.CreateDirectory(Path.GetDirectoryName(filename));
                File.WriteAllBytes(filename,image.EncodeToPNG());
            }
            finally{cam.targetTexture=oldTarget;RenderTexture.active=previous;Object.DestroyImmediate(image);RenderTexture.ReleaseTemporary(rt);}
        }
        static IEnumerator Play()
        {
            if(arena.Current.Phase==RunPhase.Intro)arena.TryStartRun();
            ResetRun();
            for(int i=0;i<12;i++)yield return null;
            Check(player.Health==player.MaxHealth && player.Ammo==2 && player.Capacity==2,"Run baseline",player.Position.ToString("F3"));
            var timed = new (string name,IEnumerator task)[]{("building surfaces",BuildingSurfaces()),("rope cooldown",RopeCooldown()),("wall swing",SwingArc()),("grapple steering and roof ascent",GrappleSteering()),("first crossing",Crossing()),("combat, cover and kick",Combat()),("machine retirement",MachineRetirement()),("jump poses",JumpPoses()),("player pose review",PoseReview()),("catnip beacon",CatnipBeacon()),("run contracts",Contracts()),("weapon cycle",WeaponCycle()),("upgrade effects",UpgradeEffects()),("pickups and cancellation",PickupEdges()),("combat HUD",CombatHud())};
            foreach(var section in timed)
            {
                while(true)
                {
                    bool more;
                    try{more=section.task.MoveNext();}
                    catch(Exception e){Check(false,section.name,e.ToString());break;}
                    if(!more)break;
                    yield return null;
                }
            }
        }

        static IEnumerator CameraOcclusion()
        {
            ResetRun();
            arena.enabled = false;
            var display = Object.FindAnyObjectByType<MarketDisplay>();
            Check(arena.WorldCamera.targetTexture == display.WorldTexture &&
                display.GetComponentsInChildren<Camera>().Any(camera => camera.enabled && !camera.targetTexture && camera.cullingMask == 0),
                "The world keeps its render texture while the editor has a screen output camera");
            Vector3 floor = arena.SpawnPoint + Vector3.up * 40f;
            var stage = new GameObject("Camera occlusion test geometry");
            try
            {
                Box("Floor", floor + Vector3.down * .25f, new Vector3(12f, .5f, 12f));
                var wall = Box("Wall", floor + new Vector3(0f, 1f, -.76f), new Vector3(4f, 2f, .2f));
                player.MoveToSpawn(new Pose(floor + Vector3.up * .05f, Quaternion.identity));
                Vector3 sight = floor + new Vector3(0f, .82f, 15f);
                player.AimAt(sight);
                var camera = arena.WorldCamera.transform;
                var body = player.GetComponentInChildren<AlleyCatPose>().GetComponentInChildren<SkinnedMeshRenderer>();
                for (int i = 0; i < 10; i++) yield return null;
                Check(camera.position.z > wall.bounds.max.z && body.forceRenderingOff,
                    "Camera retracts outside the wall and hides the cat body", camera.position.ToString("F3"));

                var props = player.GetComponentsInChildren<Renderer>(true).Where(r =>
                    r.transform.name == "Cat teaser wand" || r.transform.name == "Feather tassel" ||
                    r.transform.name == "Fishing braid" || r.transform.name == "Night market kerchief" || r.transform.IsChildOf(player.transform.Find("Gun grip"))).ToArray();
                Check(props.Length >= 5 && props.Any(r=>r.name=="Night market kerchief") && props.All(r => r.forceRenderingOff || !r.enabled),
                    "A tight wall hides the held props and idle line together with the body", props.Length.ToString());
                wall.enabled = false;
                float startZ = camera.position.z;
                yield return null;
                Check(camera.position.z < startZ && camera.position.z >= startZ - .81f,
                    "Camera recovers gradually on the first frame away from a corner", camera.position.ToString("F3"));
                float recoverUntil = Time.time + .25f;
                while (Time.time < recoverUntil) yield return null;
                Check(props.All(r => !r.forceRenderingOff && r.enabled),
                    "Carried props are restored when the camera is clear");
                Check(camera.position.z < floor.z - 2f && !body.forceRenderingOff,
                    "Camera returns and restores the cat body after leaving a wall");

                var ceiling = Box("Low ceiling", floor + new Vector3(0f, 1.025f, 0f), new Vector3(8f, .2f, 8f));
                Physics.SyncTransforms();
                player.AimAt(sight + Vector3.up * 28f);
                yield return null;
                Check(camera.position.y + arena.WorldCamera.nearClipPlane < ceiling.bounds.min.y,
                    "Camera stays below a low ceiling even when the eye sphere starts inside it", camera.position.ToString("F3"));

                ceiling.enabled = false;
                player.AimAt(sight - Vector3.up * 28f);
                yield return null;
                Check(camera.position.y - arena.WorldCamera.nearClipPlane > floor.y,
                    "Camera stays above the street when looking steeply upward", camera.position.ToString("F3"));

                player.AimAt(sight);
                recoverUntil = Time.time + .25f;
                while (Time.time < recoverUntil) yield return null;
                Vector3 clearCamera = camera.position;
                int id = arena.SpawnMachine(0, floor + Vector3.right * 4f);
                var hitBox = (BoxCollider)HitVolume(id);
                var renderer = hitBox.GetComponentInParent<AlleyMachine>().GetComponentInChildren<MeshRenderer>();
                var original = renderer.sharedMaterial;
                Vector3 obstruction = Vector3.Lerp(clearCamera, player.Position + Vector3.up * .82f, .45f);
                hitBox.transform.position += obstruction - hitBox.transform.TransformPoint(hitBox.center);
                yield return null;
                Check(renderer.sharedMaterial != original && (camera.position - clearCamera).sqrMagnitude < .001f && !body.forceRenderingOff,
                    "Moving drone fades without pushing the camera or hiding the cat");
                Check(arena.TryGetTargetId(hitBox, out int found) && found == id && arena.TryGetRopeTarget(id, out _) &&
                    arena.ApplyShotgunHit(id, 1) == HitResult.Damaged,
                    "Faded drone keeps its hitbox, rope target and damage handling");

                hitBox.transform.position += Vector3.right * 4f;
                float timeout = Time.unscaledTime + .5f;
                while (renderer.sharedMaterial != original && Time.unscaledTime < timeout) yield return null;
                Check(renderer.sharedMaterial == original, "Drone restores its original material after clearing the camera");

                wall.enabled = true;
                Physics.SyncTransforms();
                Vector3 aimBeforeShake = player.AimDirection;
                int damage = player.TakeDamage(2);
                yield return null;
                var aimHud = display.GetComponentsInChildren<RectTransform>().First(rect => rect.name == "Aim feedback");
                Vector3 viewportAim = arena.WorldCamera.WorldToViewportPoint(camera.position + player.AimDirection);
                Vector2 expectedReticle = Vector2.Scale(((RectTransform)aimHud.parent).rect.size,
                    new Vector2(viewportAim.x - .5f, viewportAim.y - .5f));
                Check(damage == 2 && Vector3.Angle(camera.forward, aimBeforeShake) > .15f &&
                    player.AimDirection == aimBeforeShake && camera.position.z > wall.bounds.max.z &&
                    (aimHud.anchoredPosition - expectedReticle).sqrMagnitude < .01f,
                    "Player damage shakes the view while the camera clears the wall and the reticle tracks the stable aim");

                timeout = Time.unscaledTime + .28f;
                while (Time.unscaledTime < timeout) yield return null;
                Check(Vector3.Angle(camera.forward, aimBeforeShake) < .05f, "The player-hit shake settles back to the original aim");

                wall.enabled = false;
                int ammoBeforeShot = player.Ammo;
                player.SetInput(Vector2.zero, false, false, true);
                yield return null;
                Vector3 renderedLook = Quaternion.Inverse(Quaternion.LookRotation(aimBeforeShake)) * camera.forward;
                Check(player.Ammo == ammoBeforeShot - 1 && renderedLook.y > .003f && player.AimDirection == aimBeforeShake,
                    "Firing kicks the rendered camera up without moving the gameplay aim");
            }
            finally
            {
                Object.Destroy(stage);
                arena.enabled = true;
            }

            BoxCollider Box(string name, Vector3 center, Vector3 size)
            {
                var box = new GameObject(name).AddComponent<BoxCollider>();
                box.transform.SetParent(stage.transform);
                box.transform.position = center;
                box.size = size;
                return box;
            }
        }

        static IEnumerator RobotCombatFeedback()
        {
            ResetRun();
            arena.enabled = false;
            var wall = new GameObject("Robot HUD occlusion test wall").AddComponent<BoxCollider>();
            wall.enabled = false;
            try
            {
                var home = arena.SpawnPoint + Vector3.up * 40f;
                player.MoveToSpawn(new Pose(home, Quaternion.identity));
                player.enabled = false;
                var display = Object.FindAnyObjectByType<MarketDisplay>();
                int id = arena.SpawnMachine(0, home + Vector3.forward * 6f);
                var actor = HitVolume(id).GetComponentInParent<AlleyMachine>();
                player.AimAt(actor.Anchor);
                yield return null;
                Check(HealthBar()?.anchorMax.x == 1f && DamageLabel() == null,
                    "A visible robot starts with a full bar and no damage text");

                var renderer = actor.GetComponentInChildren<MeshRenderer>();
                var properties = new MaterialPropertyBlock();
                arena.ApplyShotgunHit(id, 2);
                yield return null;
                renderer.GetPropertyBlock(properties);
                var tint = properties.GetColor(Shader.PropertyToID("_BaseColor"));
                Check(DamageLabel()?.text == "2" && HealthBar()?.anchorMax.x == (actor.MaxHealth - 2f) / actor.MaxHealth && tint.r > tint.g,
                    "A confirmed hit flashes red, shows applied damage and reduces the bar");

                float waitUntil = Time.time + .15f;
                while (Time.time < waitUntil) yield return null;
                renderer.GetPropertyBlock(properties);
                Check(properties.isEmpty && DamageLabel() != null, "The red flash ends before the damage number");

                wall.size = new Vector3(4f, 4f, .3f);
                wall.transform.position = home + new Vector3(0f, 1f, 3f);
                wall.enabled = true;
                Physics.SyncTransforms();
                yield return null;
                Check(HealthBar() == null && DamageLabel() == null, "Walls hide robot combat feedback");
                wall.enabled = false;

                waitUntil = Time.time + .24f;
                while (Time.time < waitUntil) yield return null;
                arena.ApplyShotgunHit(id, int.MaxValue);
                yield return null;
                Check(actor.IsRetiring && HealthBar() == null && DamageLabel()?.text == (actor.MaxHealth - 2).ToString(),
                    "Lethal damage leaves the final number and removes the bar immediately");

                waitUntil = Time.time + .70f;
                while (Time.time < waitUntil) yield return null;
                Check(DamageLabel() == null, "The last number expires after the robot falls");

                RectTransform HealthBar() => display.GetComponentsInChildren<RectTransform>()
                    .FirstOrDefault(rect => rect.name == "Robot remaining health");
                Text DamageLabel() => display.GetComponentsInChildren<Text>()
                    .FirstOrDefault(label => label.name == "Robot damage number" && label.enabled);
            }
            finally
            {
                Object.Destroy(wall.gameObject);
                player.enabled = true;
                arena.enabled = true;
            }
        }

        static IEnumerator CombatHud()
        {
            ResetRun();
            arena.enabled = false;
            try
            {
                for (int i = 0; i < 12; i++) yield return null;
                var display = Object.FindAnyObjectByType<MarketDisplay>();
                var indicators = display.GetComponentInChildren<EnemyEdgeIndicators>();
                var labels = display.GetComponentsInChildren<Text>(true).Where(label => label.name != "Robot damage number").ToArray();
                var health = labels.Single(label => label.name == "Health count");
                var shells = labels.Single(label => label.name == "Loaded shells");
                var reload = labels.Single(label => label.name == "Reload status");
                var reloadKey = labels.Single(label => label.name == "Pending auto reload");
                var shellIcon = (RectTransform)shells.transform.parent.Find("Shell icon");
                var hpBar = display.GetComponentsInChildren<Image>().Single(image => image.name == "HP");
                Color hpColor = hpBar.color;
                int maxHealth = player.MaxHealth;
                Check(health.text == $"{maxHealth} / {maxHealth}" && shells.text == "2" && !reload.enabled,
                    "Combat HUD shows full health and two loaded shells on restart");
                var combatLayer = display.GetComponentsInChildren<RectTransform>(true)
                    .Single(rect => rect.name == "Combat instruments");
                var combatLabels = labels.Where(label => label.transform.IsChildOf(combatLayer)).ToArray();
                Check(hpColor.r > 2f * Mathf.Max(hpColor.g, hpColor.b) && combatLabels.Contains(health) &&
                    combatLabels.Contains(shells) && combatLabels.All(label => label.color == Color.white),
                    "Health bar is red and the arena combat labels are white at spawn",
                    string.Join(", ",combatLabels.Where(label=>label.color!=Color.white).Select(label=>label.name)));
                Check(labels.Single(label => label.name == "Resume game caption").color == (Color)new Color32(10,31,46,255)
                    && labels.Single(label => label.name == "Pause heading").color == (Color)new Color32(255,244,213,255),
                    "The pause menu uses separate light text on the page and dark text for the primary action");
                var district = labels.Single(label => label.name == "District").transform.parent;
                Check(!district.Find("Ticket stripe") && !health.transform.parent.GetComponent<Graphic>() &&
                    !shells.transform.parent.GetComponent<Graphic>(),
                    "District ticket has no accent stripe and lower HUD has no panel backgrounds");

                var camera = arena.WorldCamera.transform;
                var visible = HitVolume(arena.FirstLiveId).GetComponentInParent<AlleyMachine>();
                var floor = arena.SpawnPoint + Vector3.forward * 8;
                floor.y = 0;
                foreach (var enemy in new[] { new Vector3(-20, 0, 5), new Vector3(20, 0, 5), new Vector3(0, 0, -5) })
                {
                    var actor = HitVolume(arena.SpawnMachine(0, floor)).GetComponentInParent<AlleyMachine>();
                    actor.transform.position += camera.TransformPoint(enemy) - actor.Anchor;
                }
                visible.transform.position += camera.TransformPoint(new Vector3(0, 0, 5)) - visible.Anchor;
                yield return null;
                yield return null;
                Canvas.ForceUpdateCanvases();
                var vertices = indicators.canvasRenderer.GetMesh().vertices;
                Rect frame = indicators.rectTransform.rect;
                Check(vertices.Length == 18 && vertices[0].x < frame.xMin + 12f &&
                    vertices[6].x > frame.xMax - 12f && vertices[12].y < frame.yMin + 12f,
                    "Only off-screen enemies produce edge triangles, pointing left, right and down");

                foreach (var enemy in Object.FindObjectsByType<AlleyMachine>(FindObjectsInactive.Exclude))
                    enemy.transform.position += camera.TransformPoint(new Vector3(0, 0, 5)) - enemy.Anchor;
                yield return null;
                yield return null;
                Canvas.ForceUpdateCanvases();
                var empty = indicators.canvasRenderer.GetMesh();
                Check(!empty || empty.vertexCount == 0, "Triangles disappear when enemies enter the camera frame");

                player.TakeDamage(maxHealth - 1);
                player.SetInput(Vector2.zero, false, false, true);
                yield return null;
                yield return null;
                Check(health.text == $"1 / {maxHealth}" && hpBar.color == hpColor && shells.text == "1",
                    "Combat HUD reflects damage and one spent shell");
                player.Heal(maxHealth - 1);
                for (int i = 0; i < 90 && player.CyclingShot; i++) yield return null;
                player.SetInput(Vector2.zero, false, false, true);
                yield return null;
                yield return null;
                Check(shells.text == "0" && player.CyclingShot && !reload.enabled && reloadKey.enabled &&
                    reloadKey.text == "자동 장전" && reloadKey.rectTransform.offsetMin.y > shellIcon.offsetMax.y,
                    "An empty weapon shows pending auto reload above the shell icon");
                for (int wait = 0; wait < 90 && !player.Reloading; wait++) yield return null;
                Check(player.Reloading && !player.CyclingShot, "Auto reload waits for the shot cycle");
                yield return null;
                Check(health.text == $"{maxHealth} / {maxHealth}" && shells.text == "0" && reload.enabled && !reloadKey.enabled &&
                    reload.text == "재장전 중" && shells.color == Color.white && reload.color == Color.white,
                    "Combat HUD reflects healing, empty weapon and active reload");
                for (int i = 0; i < 40 && player.Ammo == 0; i++) yield return null;
                Check(shells.text == "1" && reload.enabled, "Combat HUD counts an inserted shell during reload");
                for (int i = 0; i < 40 && player.Reloading; i++) yield return null;
                yield return null;
                Check(shells.text == "2" && !reload.enabled && !reloadKey.enabled, "Combat HUD replaces the empty count after reloading");
            }
            finally { arena.enabled = true; }
        }

        static Vector2 Towards(Vector3 destination)
        {
            Vector3 delta=Vector3.ProjectOnPlane(destination-player.Position,Vector3.up);
            Vector3 planar=Vector3.ProjectOnPlane(player.Velocity,Vector3.up);
            var control=Vector3.ClampMagnitude(delta*2.6f-planar*.65f,1);
            var forward=Vector3.ProjectOnPlane(player.AimDirection,Vector3.up).normalized;
            return new Vector2(Vector3.Dot(control,Vector3.Cross(Vector3.up,forward)),Vector3.Dot(control,forward));
        }

        static IEnumerator BuildingSurfaces()
        {
            ResetRun();
            for(int i=0;i<12;i++)yield return null;
            Check(Object.FindObjectsByType<RopeSign>(FindObjectsInactive.Include).Length==0 &&
                player.MaxRopeRange==14f,"The loaded market has zero signs and a 14-unit acquisition range");
            var braid=player.GetComponentsInChildren<LineRenderer>().Single(l=>l.name=="Fishing braid");
            var camera=arena.WorldCamera;
            var street=player.Position;
            var aimPoint=new Vector3(4.4f,2.45f,3.6f);
            player.AimAt(aimPoint);
            if(!Physics.Raycast(camera.transform.position,camera.transform.forward,out var facade,25) ||
                !facade.collider.GetComponentInParent<RopeSwingSurface>() || Mathf.Abs(facade.normal.y)>.15f)
                throw new InvalidOperationException("Wall probe did not face the market facade.");
            player.SetInput(Vector2.zero,false,true,false);
            yield return null;
            Check(player.SurfaceSwing && player.Swinging && player.RopeTargetId==0,
                "Ordinary wall attaches immediately without a registered target ID");
            for(int i=0;i<12;i++)yield return null;
            Check(player.SurfaceSwing &&
                Vector3.Distance(braid.GetPosition(braid.positionCount-1),facade.point)<.08f,
                "Cast extends the visible braid to the aimed collision point",$"point={facade.point:F2}");
            for(int i=0;i<21;i++)yield return null;
            Vector3 towardWall=Vector3.ProjectOnPlane(facade.point-street,Vector3.up).normalized;
            Check(player.SurfaceSwing && Vector3.Dot(player.Position-street,towardWall)>1.35f && player.Velocity.magnitude<=14.05f,
                "A wall attachment accelerates toward the aim point after the cast",$"position={player.Position:F2}");
            if(player.SurfaceSwing)Capture(camera,"BuildingRope/wall-swing");
            player.SetInput(Vector2.zero,false,false,false);
            yield return null;
            Check(!player.Roped && Vector3.Dot(player.Velocity,towardWall)>4f,"Releasing a wall grapple retains the travel momentum",$"velocity={player.Velocity:F2}");

            ResetRun();
            Vector3 roof=arena.Landing.position;
            player.MoveToSpawn(new Pose(roof+new Vector3(2.3f,3.4f,-2.4f),Quaternion.identity));
            player.AimAt(roof-Vector3.up*.12f);
            if(!Physics.Raycast(camera.transform.position,camera.transform.forward,out var top,16) ||
                !top.collider.GetComponentInParent<RopeSwingSurface>() || top.normal.y<.85f)
                throw new InvalidOperationException("Roof probe did not face the top of the building.");
            player.SetInput(Vector2.zero,false,true,false);
            for(int i=0;i<12;i++)yield return null;
            Check(player.SurfaceSwing && player.Swinging && Vector3.Distance(braid.GetPosition(braid.positionCount-1),top.point)<.09f,
                "Roof can be caught while in the air",$"point={top.point:F2}");
            if(player.SurfaceSwing)Capture(camera,"BuildingRope/roof-swing");
            top.collider.enabled=false;
            yield return null;
            Check(!player.Roped,"Disabling the attached building collider drops the rope");
            top.collider.enabled=true;

            ResetRun();
            Bounds topBounds=top.collider.bounds;
            Vector3 corner=new Vector3(topBounds.max.x-.09f,topBounds.max.y,topBounds.min.z+.09f);
            player.MoveToSpawn(new Pose(corner+new Vector3(2.4f,2.4f,-2f),Quaternion.identity));
            player.AimAt(corner-Vector3.up*.015f);
            player.SetInput(Vector2.zero,false,true,false);
            for(int i=0;i<12;i++)yield return null;
            Check(player.SurfaceSwing && Vector3.Distance(braid.GetPosition(braid.positionCount-1),corner)<.23f,
                "The exposed roof corner accepts the exact aimed point");

            ResetRun();
            for(int i=0;i<8;i++)yield return null;
            var cases=new[]{("street",player.Position+new Vector3(0,-1,4)),
                ("open sky",player.Position+new Vector3(0,12,5))};
            foreach(var entry in cases)
            {
                player.AimAt(entry.Item2);
                player.SetInput(Vector2.zero,false,true,false);yield return null;
                Check(!player.Roped,$"No attachment to {entry.Item1}");
                player.SetInput(Vector2.zero,false,false,false);yield return null;
            }

            var obstacle=GameObject.CreatePrimitive(PrimitiveType.Cube);
            obstacle.name="Unmarked cover for building swing";
            obstacle.transform.position=Vector3.Lerp(player.RopeOrigin,facade.point,.43f);
            obstacle.transform.localScale=new Vector3(1.7f,1.7f,1.7f);
            Physics.SyncTransforms();
            player.AimAt(facade.point);
            player.SetInput(Vector2.zero,false,true,false);yield return null;
            Check(!player.Roped,"An unmarked solid blocks the building behind it");
            Object.DestroyImmediate(obstacle);player.SetInput(Vector2.zero,false,false,false);yield return null;

            var distant=GameObject.CreatePrimitive(PrimitiveType.Cube);
            distant.name="Distant swing surface";
            distant.AddComponent<RopeSwingSurface>();
            distant.transform.position=player.Position+Vector3.up*(player.MaxRopeRange+5f)+Vector3.forward*6;
            distant.transform.localScale=Vector3.one*3;
            Physics.SyncTransforms();
            player.AimAt(distant.transform.position);
            player.SetInput(Vector2.zero,false,true,false);yield return null;
            Check(!player.Roped && !player.HasAimTarget,"Distant marked surface does not permit rope attachment");
            Object.DestroyImmediate(distant);

            var boundary=GameObject.CreatePrimitive(PrimitiveType.Cube);
            boundary.name="Acquisition distance boundary";
            boundary.transform.localScale=new Vector3(2,2,.1f);
            boundary.AddComponent<RopeSwingSurface>();
            foreach(float margin in new[]{-.10f,.10f})
            {
                player.MoveToSpawn(new Pose(new Vector3(23,5,-29),Quaternion.identity));
                player.SetInput(Vector2.zero,false,false,false);
                yield return null;
                boundary.transform.position=player.RopeOrigin+Vector3.forward*(player.MaxRopeRange+margin+.05f);
                Physics.SyncTransforms();
                player.AimAt(boundary.transform.position);
                player.SetInput(Vector2.zero,false,true,false);
                yield return null;
                Check(player.SurfaceSwing==(margin<0f),$"14-unit boundary: {player.MaxRopeRange+margin:F1} units");
            }
            Object.DestroyImmediate(boundary);
        }
        static IEnumerator RopeCooldown()
        {
            ResetRun();
            for(int i=0;i<10;i++)yield return null;
            var label=Object.FindAnyObjectByType<MarketDisplay>().GetComponentsInChildren<Text>(true)
                .Single(text=>text.name=="Rope cooldown");
            player.AimAt(player.Position+new Vector3(0f,15f,6f));
            player.SetInput(Vector2.zero,false,true,false);
            yield return null;
            Check(!player.Roped&&player.RopeCooldownRemaining==0f&&!label.enabled,"A miss spends no rope cooldown");
            player.SetInput(Vector2.zero,false,false,false);
            yield return null;

            player.AimAt(arena.PracticeWall);
            player.SetInput(Vector2.zero,false,true,false);
            yield return null;
            bool cast=player.SurfaceSwing;
            player.SetInput(Vector2.zero,false,false,false);
            yield return null;
            Check(cast&&!player.Roped&&player.RopeCooldownRemaining==0f,"Cancelling before contact spends no cooldown");

            player.AimAt(arena.PracticeWall);
            player.SetInput(Vector2.zero,false,true,false);
            for(int i=0;i<24;i++)yield return null;
            Check(player.Roped&&player.RopeCooldownRemaining==0f,"A held rope does not start the reuse timer");
            player.SetInput(Vector2.zero,false,false,false);
            yield return null;
            double release=Time.timeAsDouble;
            Check(!player.Roped&&player.RopeCooldownRemaining>.97f&&label.enabled&&label.text=="1.0"&&label.color==Color.white,
                "A connected rope shows a one-second cooldown on release");

            player.MoveToSpawn(new Pose(arena.SpawnPoint,Quaternion.identity));
            player.AimAt(arena.PracticeWall);
            player.SetInput(Vector2.zero,false,true,false);
            for(int i=0;i<24;i++)yield return null;
            Check(!player.Roped&&player.RopeCooldownRemaining>.5f&&label.enabled&&label.text!="1.0",
                "A new press is blocked during cooldown and the countdown updates");
            bool reattached=false;
            for(int i=0;i<75&&player.RopeCooldownRemaining>0f;i++)
            {
                reattached|=player.Roped;
                yield return null;
            }
            Check(player.RopeCooldownRemaining==0f&&Math.Abs(Time.timeAsDouble-release-1f)<=Time.captureDeltaTime+.001f&&
                !label.enabled&&!player.Roped&&!reattached,"The timer is one second and a held Shift does not reattach on expiry");
            player.SetInput(Vector2.zero,false,false,false);
            yield return null;
            player.AimAt(arena.PracticeWall);
            player.SetInput(Vector2.zero,false,true,false);
            yield return null;
            Check(player.SurfaceSwing,"A fresh press after expiry can attach again");
        }

        static IEnumerator SwingArc()
        {
            ResetRun();
            for(int i=0;i<12;i++)yield return null;
            Vector3 start=player.Position;
            player.AimAt(arena.PracticeWall);
            var worldCamera=arena.WorldCamera;
            if(!Physics.Raycast(worldCamera.transform.position,worldCamera.transform.forward,out var attachment,25))
                throw new InvalidOperationException("Practice wall not visible.");
            Vector3 anchor=attachment.point;
            Vector3 beforeCast=player.RopeOrigin;
            float originalDistance=Vector3.Distance(beforeCast,anchor);
            Vector3 towardAnchor=Vector3.ProjectOnPlane(anchor-start,Vector3.up).normalized;
            player.SetInput(Vector2.zero,false,true,false);
            var frames=new List<string>{"frame,pos_x,pos_y,pos_z,vel_x,vel_y,vel_z,attached"};
            var wand=player.GetComponentsInChildren<Transform>().Single(t=>t.name=="Cat teaser wand");
            var braid=player.GetComponentsInChildren<LineRenderer>().Single(l=>l.name=="Fishing braid");
            var wrists=player.GetComponentsInChildren<Transform>()
                .Where(t=>t.name=="hand.L" || t.name=="hand.R")
                .OrderBy(t=>Vector3.Dot(t.parent.parent.position-player.Position,player.transform.right)).ToArray();
            var leftWrist=wrists[0];
            var rightWrist=wrists[1];
            float GripError()=>Vector3.Distance(wand.position,leftWrist.position+
                (leftWrist.position-leftWrist.parent.position).normalized*.036f);
            Vector3 GripOffset()=>player.transform.InverseTransformDirection(wand.position-leftWrist.parent.parent.position);
            Vector3 carry=GripOffset();
            Check(GripError()<.02f&&carry.x<-.04f&&carry.y<-.08f&&carry.z>.02f,
                "Left paw carries the rod low and forward at idle",$"grip error={GripError():F3}, handle from shoulder={carry:F2}");
            int swingFrames=0;
            int castFrames=0;
            bool woundBack=false, sweptForward=false;
            float windupTurn=0f, forwardTurn=0f;
            float nearest=originalDistance, lift=0f, lowestForearmRise=float.PositiveInfinity, lowestUpperArmRise=float.PositiveInfinity;
            float lowestWandTilt=1f, highestAnchorError=0f;
            float halfSecondDistance=0f, peakSpeed=0f;
            for(int i=0;i<43;i++)
            {
                yield return null;
                Vector3 p=player.Position, v=player.Velocity;
                frames.Add(FormattableString.Invariant($"{i},{p.x:F3},{p.y:F3},{p.z:F3},{v.x:F3},{v.y:F3},{v.z:F3},{player.Swinging}"));
                if(!player.Swinging)continue;
                swingFrames++;
                if(player.MotionLabel=="Cast")
                {
                    castFrames++;
                    float gripForward=GripOffset().z;
                    if(gripForward<-.04f)woundBack=true;
                    if(woundBack&&gripForward>.10f)sweptForward=true;
                    Vector3 shoulders=rightWrist.parent.parent.position-leftWrist.parent.parent.position;
                    float chestYaw=Vector3.SignedAngle(player.transform.right,Vector3.ProjectOnPlane(shoulders,Vector3.up),Vector3.up);
                    windupTurn=Mathf.Min(windupTurn,chestYaw);
                    forwardTurn=Mathf.Max(forwardTurn,chestYaw);
                }
                peakSpeed=Mathf.Max(peakSpeed,v.magnitude);
                if(i==29)halfSecondDistance=Vector3.Dot(p-start,towardAnchor);
                if(i>=15)
                {
                    lowestForearmRise=Mathf.Min(lowestForearmRise,leftWrist.position.y-leftWrist.parent.position.y);
                    lowestUpperArmRise=Mathf.Min(lowestUpperArmRise,leftWrist.parent.position.y-leftWrist.parent.parent.position.y);
                    lowestWandTilt=Mathf.Min(lowestWandTilt,wand.forward.y);
                    highestAnchorError=Mathf.Max(highestAnchorError,Vector3.Distance(braid.GetPosition(braid.positionCount-1),anchor));
                }
                nearest=Mathf.Min(nearest,Vector3.Distance(player.RopeOrigin,anchor));
                lift=Mathf.Max(lift,p.y-start.y);
                if(i==12)
                    player.AimAt(start+Vector3.left*22+Vector3.forward*42+Vector3.up*2.5f);
                if(i%4==0)Capture(arena.WorldCamera,$"Swing/frame-{i:000}");
                if(i==28)
                {
                    var detail=new GameObject("Swing pose review camera").AddComponent<Camera>();
                    detail.CopyFrom(arena.WorldCamera);detail.enabled=false;detail.fieldOfView=37;
                    Vector3 focus=player.Position+Vector3.up*.81f;
                    detail.transform.position=focus+new Vector3(-1.59f,.09f,1.28f);
                    detail.transform.LookAt(focus);
                    Capture(detail,"Swing/raised-arm-detail");
                    Object.DestroyImmediate(detail.gameObject);
                }
            }
            Vector3 atRelease=player.Position, speed=player.Velocity;
            Check(swingFrames>=35 && player.Swinging && nearest<originalDistance-2f,
                "The grapple keeps pulling toward the original point while the camera turns away",$"frames={swingFrames}, distance={originalDistance:F2}->{nearest:F2}, lift={lift:F2}");
            Check(Vector3.Dot(atRelease-start,towardAnchor)>2f && Vector3.Dot(speed,towardAnchor)>5f,
                "Input-free grapple advances toward the aim point", $"position={atRelease:F2}, velocity={speed:F2}");
            Check(halfSecondDistance>.6f&&halfSecondDistance<2.6f&&peakSpeed>8f&&peakSpeed<=14.05f,
                "Pull force ramps after the cast and respects the speed cap",$"first 0.5s={halfSecondDistance:F2}, peak={peakSpeed:F2}");
            Check(castFrames>=10&&castFrames<=15&&woundBack&&sweptForward&&player.MotionLabel=="Swing",
                "Holding Shift sweeps the rod from behind the shoulder to the front once, then holds the swing pose",$"cast frames={castFrames}");
            Check(windupTurn<-12f&&forwardTurn>14f,"The upper body winds back and follows through in opposite directions",
                $"windup={windupTurn:F1} degrees, follow-through={forwardTurn:F1} degrees");
            Check(swingFrames>0&&lowestForearmRise>.035f&&lowestUpperArmRise>.035f&&lowestWandTilt>.60f&&highestAnchorError<.01f,
                "Wrist stays above the elbow and shoulder; rope endpoint stays on the facade",
                $"minimum wrist lift={lowestForearmRise:F3}, elbow lift={lowestUpperArmRise:F3}, upward tilt={lowestWandTilt:F2}, endpoint error={highestAnchorError:F3}");

            player.SetInput(Vector2.zero,false,false,false);
            yield return null;
            Vector3 released=player.Velocity;
            Check(!player.Roped && Mathf.Abs(Vector3.Dot(released-speed,towardAnchor))<.15f && released.y<speed.y,
                "Shift release preserves momentum and resumes free fall",$"{speed:F2} -> {released:F2}");
            for(int i=0;i<14;i++)
            {
                if(i%4==0)Capture(arena.WorldCamera,$"Swing/release-{i:000}");
                yield return null;
            }
            Check(Vector3.Dot(player.Position-atRelease,towardAnchor)>.6f,"Carries toward the former attachment after release",$"position={player.Position:F2}");
            carry=GripOffset();
            Check(GripError()<.02f&&carry.x<-.04f&&carry.y<-.08f&&carry.z>.02f,
                "Release returns the rod to the low left-handed carry",$"grip error={GripError():F3}, handle from shoulder={carry:F2}");
            File.WriteAllLines(Path.Combine(Output,"Swing/trajectory.csv"),frames);

        }
        static IEnumerator GrappleSteering()
        {
            ResetRun();
            for(int i=0;i<12;i++)yield return null;
            Vector3 start=player.Position;
            player.AimAt(arena.PracticeWall);
            var sight=arena.WorldCamera.transform;
            if(!Physics.Raycast(sight.position,sight.forward,out var anchor,25f))
                throw new InvalidOperationException("Practice wall not visible.");
            Vector3 radial=Vector3.ProjectOnPlane(anchor.point-start,Vector3.up).normalized;
            Vector3 tangent=Vector3.Cross(Vector3.up,radial);
            player.SetInput(Vector2.right,false,true,false);
            for(int i=0;i<32;i++)yield return null;
            Vector3 carry=player.Velocity;
            Check(player.Swinging&&Vector3.Dot(carry,tangent)>.95f&&Vector3.Dot(carry,radial)>3f,
                "A strafe builds tangential speed while the grapple pulls toward the anchor",
                $"radial={Vector3.Dot(carry,radial):F2}, tangent={Vector3.Dot(carry,tangent):F2}");
            player.SetInput(Vector2.zero,false,false,false);
            yield return null;
            Check(!player.Roped&&Mathf.Abs(Vector3.Dot(player.Velocity-carry,tangent))<.14f,
                "Releasing leaves the tangential speed intact");

            ResetRun();
            Vector3 roof=arena.Landing.position;
            player.MoveToSpawn(new Pose(new Vector3(.75f,0f,roof.z-.60f),Quaternion.identity));
            for(int i=0;i<7;i++)yield return null;
            var lip=GrappleRoofLip(roof);
            var building=lip.collider.GetComponentInParent<RopeSwingSurface>();
            player.AimAt(lip.point);
            player.SetInput(Vector2.zero,false,true,false);
            yield return null;
            bool attached=player.SurfaceSwing, landed=false, automaticCooldown=false;
            float peak=player.Position.y;
            for(int i=0;i<130;i++)
            {
                peak=Mathf.Max(peak,player.Position.y);
                automaticCooldown|=!player.Roped&&player.RopeCooldownRemaining>0f;
                if(IsStandingOnRoof(building,roof.y))
                {
                    landed=true;
                    break;
                }
                player.SetInput(player.Roped?Vector2.zero:Towards(roof),false,player.Roped,false);
                yield return null;
            }
            Check(attached&&landed&&player.Ammo==2,"Aiming at the roof lip carries the player onto the roof without firing",
                $"peak={peak:F2}, roof={roof.y:F2}, finish={player.Position:F2}, lip={lip.point:F2}");
            Check(automaticCooldown,"Automatic roof release also starts cooldown");
            player.SetInput(Vector2.zero,false,false,false);
        }

        static RaycastHit GrappleRoofLip(Vector3 roof)
        {
            Vector3 aboveStreet=new Vector3(0f,roof.y-.10f,roof.z-.42f);
            if(!Physics.Raycast(aboveStreet,Vector3.left,out var lip,9f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                !lip.collider.GetComponentInParent<RopeSwingSurface>())
                throw new InvalidOperationException("Roof lip not visible from the lane.");
            return lip;
        }

        static bool IsStandingOnRoof(RopeSwingSurface building,float height) =>
            player.Grounded && Mathf.Abs(player.Position.y-height)<.30f &&
            Physics.Raycast(player.Position+Vector3.up*.15f,Vector3.down,out var ground,.50f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
            ground.collider.GetComponentInParent<RopeSwingSurface>()==building;

        static IEnumerator Crossing()
        {
            ResetRun();record=true;cues.Clear();
            Vector3 roof=arena.Landing.position;
            player.MoveToSpawn(new Pose(new Vector3(1.45f,0f,roof.z-.70f),Quaternion.identity));
            for(int i=0;i<8;i++)yield return null;
            var lip=GrappleRoofLip(roof);
            var building=lip.collider.GetComponentInParent<RopeSwingSurface>();
            player.AimAt(lip.point);
            player.SetInput(Vector2.zero,false,true,false);
            yield return null;
            bool attached=player.SurfaceSwing;
            Check(attached,"Aimed grapple across the alley attaches to the roof facade",lip.point.ToString("F2"));
            for(int i=0;i<95&&player.Roped&&player.Position.y<roof.y-1.4f;i++)yield return null;
            Vector3 before=player.Velocity;
            bool releasedOnInput=player.Swinging;
            player.AimAt(player.Position+new Vector3(0,-13f,4f));
            player.SetInput(Towards(roof),false,false,true);
            yield return null;
            Check(releasedOnInput&&!player.Roped&&player.Ammo==1&&player.Velocity.y>before.y,
                "Same-tick grapple release and downward shot adds vertical momentum and costs one shell",
                $"before={before:F2}, after={player.Velocity:F2}, position={player.Position:F2}");
            float peak=player.Position.y;
            bool landed=false;
            for(int i=0;i<120;i++)
            {
                peak=Mathf.Max(peak,player.Position.y);
                if(IsStandingOnRoof(building,roof.y))
                {
                    landed=true;
                    break;
                }
                if(i%12==0)Capture(arena.WorldCamera,$"Traversal/grapple-return-{i:000}");
                player.SetInput(Towards(roof),false,false,false);
                yield return null;
            }
            Check(landed,"Grapple and shotgun rebound land on the opposite roof",
                $"peak={peak:F2}, roof={roof.y:F2}, finish={player.Position:F2}");
            player.SetInput(Vector2.zero,false,false,false);
            for(int i=0;i<80&&player.CyclingShot;i++)yield return null;
            Vector3 firingPosition=player.Position;
            var victim=HitVolume(arena.SpawnMachine(0,firingPosition+Vector3.forward*2.6f+Vector3.up*.08f));
            int recentCalls=arena.HitCalls;
            player.AimAt(victim.bounds.center);
            player.SetInput(Vector2.zero,false,false,true);
            yield return null;
            yield return null;
            Check(player.Ammo==0&&arena.HitCalls>recentCalls,"Remaining round reaches a live drone after landing");
            player.SetInput(Vector2.zero,false,false,false,reloadPressed: true);
            for(int i=0;i<80&&!player.Reloading;i++)yield return null;
            double started=Time.timeAsDouble;
            for(int i=0;i<80&&player.Ammo<2;i++)yield return null;
            Check(player.Ammo==2&&Math.Abs(Time.timeAsDouble-started-.80)<=Time.captureDeltaTime+.001f,
                "Empty magazine refills two shells in 0.80 seconds", $"reload={Time.timeAsDouble-started:F3}s");
            record=false;
        }

        static IEnumerator Combat()
        {
            ResetRun();arena.SelectSpecies(0);
            for(int i=0;i<9;i++)yield return null;
            if(!FirstTarget(out var enemy))throw new Exception("No practice target.");
            var aimId=enemy.Id;
            var hitVolume=HitVolume(aimId);
            player.AimAt(hitVolume.bounds.center);
            Vector3 center=hitVolume.bounds.center;
            string Cast(Vector3 origin,Vector3 direction,float distance)
            {
                var all=Physics.RaycastAll(origin,direction.normalized,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Collide);
                Array.Sort(all,(a,b)=>a.distance.CompareTo(b.distance));
                return string.Join(" / ",all.Take(3).Select(h=>h.collider.name+" "+h.distance.ToString("F3")));
            }
            string diagnostic=$"id={aimId} center={center:F3} viewport={arena.WorldCamera.WorldToViewportPoint(center):F4} muzzle={player.Muzzle:F3} aim={player.AimDirection:F3} cam={arena.WorldCamera.transform.position:F3} sightHits={Cast(arena.WorldCamera.transform.position,player.AimDirection,45)} muzzleToCenter={Cast(player.Muzzle,center-player.Muzzle,45)} behindMuzzle={Cast(player.Position+Vector3.up*.51f,player.Muzzle-player.Position-Vector3.up*.51f,(player.Muzzle-player.Position-Vector3.up*.51f).magnitude)}";
            Capture(arena.WorldCamera,"Combat/volley-sight");
            Vector3 beforeShot = player.Position;
            Vector3 shotHeading = Vector3.ProjectOnPlane(player.AimDirection, Vector3.up).normalized;
            bool startedGrounded = player.Grounded;
            int old=arena.HitCalls;player.SetInput(Vector2.zero,false,false,true);yield return null;yield return null;
            Check(player.Ammo==1&&player.LastVolleyPelletsHit>1&&arena.HitCalls==old+1,"A volley aggregates multiple pellet hits once for one target",$"ammo={player.Ammo} pellets={player.LastVolleyPelletsHit} calls={arena.HitCalls-old} {diagnostic}");
            float backwardDistance = Vector3.Dot(beforeShot - player.Position, shotHeading);
            float backwardSpeed = Vector3.Dot(-player.Velocity, shotHeading);
            Check(startedGrounded && player.Grounded && backwardDistance > .05f && backwardSpeed > 1f,
                "A stationary grounded shot pushes the player backward along the ground",
                $"grounded={startedGrounded}->{player.Grounded}, distance={backwardDistance:F3}, speed={backwardSpeed:F3}");

            var streaks = player.GetComponentsInChildren<LineRenderer>()
                .Where(line => line.enabled && line.name.StartsWith("Shot streak ", StringComparison.Ordinal)).ToArray();
            int visible = streaks.Count(line => line.enabled);
            bool distinctPaths = visible == 6 && streaks.Length == 6 && streaks.All(line => line.useWorldSpace && line.positionCount == 2);
            if (distinctPaths)
            {
                Vector3 origin = streaks[0].GetPosition(0);
                var directions = streaks.Select(line => (line.GetPosition(1) - origin).normalized).ToArray();
                distinctPaths = streaks.All(line => Vector3.Distance(line.GetPosition(0), origin) < .001f)
                    && directions.All(direction => direction != Vector3.zero) && directions.Distinct().Count() == 6
                    && directions.Any(direction => Vector3.Angle(directions[0], direction) > 1f);
            }
            Check(distinctPaths, "One shell shows six diverging streaks from a single muzzle", $"visible={visible}, total={streaks.Length}");

            Check(Mathf.Abs(new SerializedObject(player).FindProperty("spreadDegrees").floatValue-3.1f)<.001f,
                "The scene player uses the wider 3.1 degree spread");

            Transform gunRecoil = player.transform.Find("Gun grip/Gun recoil");
            Check(gunRecoil != null && gunRecoil.localPosition.z < -.04f && (gunRecoil.localRotation * Vector3.forward).y > .15f,
                "The shotgun slides back and raises its muzzle on fire");
            Capture(arena.WorldCamera,"Combat/volley-fired");
            for (int i = 0; i < 7; i++) yield return null;
            Check(visible == 6 && streaks.All(line => !line.enabled), "Pellet streaks disappear shortly after firing");
            for (int i = 0; i < 7; i++) yield return null;
            Check(gunRecoil != null && gunRecoil.localPosition.sqrMagnitude < .0001f && Quaternion.Angle(gunRecoil.localRotation, Quaternion.identity) < 1f,
                "The shotgun settles back at the grip after recoil");

            // Place a real opaque surface across both the camera/attachment test route.
            ResetRun();arena.SelectSpecies(0);
            for(int i=0;i<6;i++)yield return null;
            FirstTarget(out enemy);player.AimAt(enemy.Anchor);
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name="Verification cover";
            wall.transform.position=Vector3.Lerp(player.RopeOrigin,enemy.Anchor,.5f);wall.transform.LookAt(enemy.Anchor);
            wall.transform.localScale=new Vector3(3.5f,3.5f,.18f);Physics.SyncTransforms();
            old=arena.HitCalls;player.SetInput(Vector2.zero,false,true,true);yield return null;yield return null;
            Check(!player.Roped&&arena.HitCalls==old,"Opaque cover blocks rope and gun");
            var cover=wall.GetComponent<Collider>();
            Check(streaks.Length==6&&streaks.All(line=>line.enabled&&
                Vector3.Distance(line.GetPosition(1),cover.ClosestPoint(line.GetPosition(1)))<.005f),
                "Visual pellet paths end at the blocking surface");
            Object.DestroyImmediate(wall);
            player.SetInput(Vector2.zero,false,false,false);yield return null;
            var farId=arena.SpawnMachine(0,new Vector3(0,0,player.Position.z+player.MaxRopeRange+8));
            if(arena.TryGetRopeTarget(farId,out var far)){player.AimAt(far.Anchor);player.SetInput(Vector2.zero,false,true,false);}
            yield return null;yield return null;Check(!player.Roped,"Out-of-range target does not attach");

            for(int attempt=0;attempt<4;attempt++)
            {
                ResetRun();
                if(attempt==3)
                {
                    player.TryApplyUpgrade(new UpgradeOption(UpgradeKind.KickPump,1));
                    player.AimAt(player.Position+new Vector3(0,30,13));
                    player.SetInput(Vector2.zero,false,false,true);
                    yield return null;
                    for(int i=0;i<70&&player.CyclingShot;i++)yield return null;
                    player.MoveToSpawn(new Pose(arena.SpawnPoint,Quaternion.identity));
                }
                arena.SelectSpecies(0);
                for(int i=0;i<25;i++)yield return null;
                FirstTarget(out enemy);int targetId=enemy.Id;
                int originalKills=arena.Kills;int kickFrame=-1;
                int beforeKick=player.Ammo;
                int hookFrames=0;float nearest=float.MaxValue;var start=player.Position;var anchorStart=enemy.Anchor;
                player.AimAt(enemy.Anchor);player.SetInput(Vector2.zero,false,true,false);
                for(int i=0;i<130;i++)
                {
                    if(i==0||player.Roped){if(arena.TryGetRopeTarget(targetId,out var moving))player.AimAt(moving.Anchor);}
                    if(player.Roped)hookFrames++;
                    if(arena.TryGetRopeTarget(targetId,out var live))nearest=Mathf.Min(nearest,Vector3.Distance(live.Anchor,player.RopeOrigin));
                    if(player.Kicking){kickFrame=i;break;}yield return null;
                }
                Check(kickFrame>=0&&arena.Kills==originalKills,"Reached moving drone and began kick before kill ("+attempt+")",
                    $"hookFrames={hookFrames} closest={nearest:F3} kick={kickFrame} start={start:F2} target={anchorStart:F2} p={player.Position:F2}");
                if(kickFrame<0)continue;
                Capture(arena.WorldCamera,"Combat/kick-"+attempt);
                if(attempt is 1 or 2 or 3)
                {
                    player.SetInput(Vector2.zero,true,true,false);
                    yield return null;
                    Check(player.Kicking && player.SpringRemaining==0f,"The kick must finish before a spring is armed "+attempt);
                }
                if(attempt==1){arena.ApplyShotgunHit(targetId,int.MaxValue);arena.SpawnMachine(0,player.Position+Vector3.forward*3);}
                if(attempt==2)player.TakeDamage(int.MaxValue);
                float reuseAfterKick = 0f;
                for(int i=0;i<38;i++)
                {
                    if(arena.ExecutionCalls>0) reuseAfterKick=Mathf.Max(reuseAfterKick,player.RopeCooldownRemaining);
                    yield return null;
                }
                var track=player.GetComponentInChildren<CatKickTrack>(true);track.FinishKick();track.FinishKick();
                if(attempt==0)Check(arena.ExecutionCalls==1&&arena.Kills==originalKills+1&&player.ComboPoints==2,
                    "Repeated kick callbacks award one execution and exactly two combo points");
                if(attempt==0)Check(reuseAfterKick>0f&&reuseAfterKick<=.22f,"A confirmed kick shortens the rope cooldown",$"{reuseAfterKick:F2}s");
                if(attempt==1)Check(arena.ExecutionCalls==0&&!player.Roped&&!arena.TryGetRopeTarget(targetId,out _)&&arena.Kills==originalKills+1,"Despawn and pooled replacement invalidate pending kick and old ID");
                if(attempt==2)Check(arena.ExecutionCalls==0&&arena.Current.Phase==RunPhase.GameOver,"Death cancels pending animation event");
                if(attempt==1 || attempt==2)
                    Check(player.SpringRemaining==0f && player.AirShotWindow==0f && player.Velocity.y<1,
                        "A cancelled execution cannot launch or arm an airborne follow-up "+attempt);
                if(attempt==3)Check(!player.Grounded && player.AirShotWindow>0f && player.Velocity.y>0f,
                    "The kick pump and a queued spring can trigger together on a real execution");
                if(attempt==3)Check(arena.ExecutionCalls==1&&beforeKick==1&&player.Ammo==2&&!player.CyclingShot,
                    "Kick Pump loads one shell after the confirmed execution");
            }
        }

        static IEnumerator MachineRetirement()
        {
            ResetRun();
            var machines=new List<(int id,AlleyMachine actor,Transform housing,MeshRenderer[] renderers,Vector3 scale)>();
            for(int species=0;species<=arena.SpeciesCount;species++)
            {
                int id=arena.SpawnMachine(species,new Vector3(species%2==0 ? -.85f : .85f,0f,16f+species*1.9f));
                var actor=HitVolume(id).GetComponentInParent<AlleyMachine>();
                Transform housing=actor.transform.Find("Housing");
                machines.Add((id,actor,housing,housing.GetComponentsInChildren<MeshRenderer>(),Vector3.one));
            }
            for(int i=0;i<26;i++)yield return null;
            for(int i=0;i<machines.Count;i++)
            {
                var machine=machines[i];
                machines[i]=(machine.id,machine.actor,machine.housing,machine.renderers,machine.housing.localScale);
                if(arena.ApplyShotgunHit(machine.id,int.MaxValue)!=HitResult.Killed)
                    throw new Exception("Lethal hit rejected for "+machine.actor.Kind);
            }
            Check(machines.All(m=>m.actor.IsRetiring&&m.actor.gameObject.activeSelf&&
                m.actor.GetComponentsInChildren<Collider>(true).All(collider=>!collider.enabled)&&!arena.TryGetRopeTarget(m.id,out _)),
                "All regular machines and the boss lose collision and targeting immediately while their bodies remain visible");

            for(int i=0;i<48;i++)yield return null;
            var floors=machines.Select(m=>m.renderers.Min(r=>r.bounds.min.y)).ToArray();
            Check(machines.All(m=>m.actor.gameObject.activeSelf&&m.housing.localScale==m.scale)&&
                floors.All(y=>Mathf.Abs(y)<.045f),
                "All machines rest on the street at their original scale before despawning",
                $"lowest points {floors.Min():F3} to {floors.Max():F3}");
            Check(machines.All(m=>m.actor.Kind is MachineKind.Patrol or MachineKind.Post
                ? Vector3.Dot(m.actor.transform.up,Vector3.up)>.95f
                : Vector3.Dot(m.actor.transform.up,Vector3.up)<.30f),
                "Flat flyers settle low while the other machines remain tipped over");
            var poses=machines.Select(m=>m.actor.transform.position).ToArray();
            for(int i=0;i<15;i++)yield return null;
            Check(machines.Select((m,i)=>m.actor.gameObject.activeSelf&&
                Vector3.Distance(m.actor.transform.position,poses[i])<.01f).All(still=>still),
                "Bodies hold their grounded poses before removal");
            for(int i=0;i<72;i++)yield return null;
            Check(machines.All(m=>!m.actor.gameObject.activeSelf),"Retired bodies deactivate for pooling");
            int newId=arena.SpawnMachine(0,new Vector3(0f,0f,12f));
            var reused=HitVolume(newId).GetComponentInParent<AlleyMachine>();
            Check(reused.Phase==MachinePhase.Appearing&&Quaternion.Angle(reused.transform.rotation,Quaternion.identity)<.1f&&
                reused.GetComponent<BoxCollider>().enabled&&machines.All(m=>!arena.TryGetRopeTarget(m.id,out _)),
                "Pooled machine wakes upright with a fresh target ID");

            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/NightRun/Enemies/Prefabs/Patrol Drone.prefab");
            var sample=Object.Instantiate(prefab).GetComponent<AlleyMachine>();
            try
            {
                var child=new GameObject("Supplemental solid collider");
                child.transform.SetParent(sample.transform,false);
                child.layer=2;
                var solid=child.AddComponent<BoxCollider>();
                var disabled=child.AddComponent<SphereCollider>();
                disabled.enabled=false;
                var floor=new Vector3(0,0,20);
                sample.Wake(floor,123);
                var ray=new Ray(child.transform.position-Vector3.right,Vector3.right);
                Physics.SyncTransforms();
                bool canHitAlive=Physics.Raycast(ray,2f,1<<child.layer,QueryTriggerInteraction.Ignore);
                sample.Retire();
                Physics.SyncTransforms();
                Check(canHitAlive&&sample.gameObject.activeSelf&&!solid.enabled&&
                    !Physics.Raycast(ray,2f,1<<child.layer,QueryTriggerInteraction.Ignore),
                    "Extra solid child colliders cannot block a ray while the retired body is visible");
                sample.Wake(floor,124);
                Physics.SyncTransforms();
                Check(solid.enabled&&!disabled.enabled&&Physics.Raycast(ray,2f,1<<child.layer,QueryTriggerInteraction.Ignore),
                    "Pool reuse restores authored child collider states");
            }
            finally{Object.DestroyImmediate(sample.gameObject);}
        }

        static IEnumerator CatnipBeacon()
        {
            ResetRun();
            for(int i=0;i<10;i++)yield return null;
            int generation=arena.Generation, surviving=arena.FirstLiveId;
            Vector3 floor=new Vector3(.15f,0f,19f);
            for(int i=0;i<7;i++)arena.ApplyShotgunHit(arena.SpawnMachine(0,floor),int.MaxValue);
            Check(arena.Kills==7&&arena.CatnipCount==0,"No mid-wave catnip before the eighth ordinary kill");
            int eighth=arena.SpawnMachine(0,floor);
            arena.ApplyShotgunHit(eighth,int.MaxValue);
            bool dropped=arena.TryGetCatnipPosition(false,out var position);
            var beam=arena.transform.Find("Mid-wave catnip beacon/Core").GetComponent<LineRenderer>();
            Check(dropped&&arena.CatnipCount==1&&arena.Kills==8&&arena.BossSpawnCount==0&&
                !arena.TryGetCatnipPosition(true,out _)&&arena.Current.Phase==RunPhase.Combat,
                "The eighth kill in wave one drops one catnip and leaves combat active");
            Check(beam.isVisible || beam.gameObject.activeInHierarchy,"The mid-wave beacon activates with its drop");
            Check(beam.GetPosition(1).y>=40f&&Vector3.Distance(beam.transform.position,position)<.65f,
                "The catnip beam rises above the roofs from the pickup position");
            player.AimAt(position+Vector3.up*3f);
            Capture(arena.WorldCamera,"Catnip/distant-white-green-beam");
            Check(!arena.TryCollectCatnip(),"A visible beam at a distance still requires walking to the catnip");
            player.MoveToSpawn(new Pose(position-Vector3.up*.48f,Quaternion.identity));
            for(int i=0;i<3;i++)yield return null;
            var offer=arena.Current.Offer;
            Check(offer!=null&&!beam.gameObject.activeInHierarchy&&arena.CatnipCount==0,
                "Physical pickup opens an offer and switches off the beam");
            Check(offer!=null&&arena.TryChooseUpgrade(offer.Id,offer.Options[0].Kind==UpgradeKind.NineLives?1:0)&&!arena.TryChooseUpgrade(offer.Id,1)&&
                arena.Current.Phase==RunPhase.Combat&&arena.Current.Stage==1&&arena.Generation==generation&&arena.Kills==8&&
                arena.CatnipRewardsChosen==1&&arena.TryGetRopeTarget(surviving,out _),
                "The first choice returns to the same wave, retaining its kills and live targets");
            arena.ApplyShotgunHit(arena.SpawnMachine(0,floor),int.MaxValue);
            Check(arena.CatnipCount==0,"Further ordinary kills cannot repeat the mid-wave drop");
        }

        static IEnumerator Contracts()
        {
            ResetRun();int deathCount=0;Action onDied=()=>deathCount++;player.Died+=onDied;
            int hp=player.Health;
            Check(player.TakeDamage(1)==1&&player.Health==hp-1&&player.Heal(3)==1&&player.Heal(3)==0,"Actual healing amount and max-health cap");
            int startGeneration=arena.Generation;
            int historicTarget=0, historicOffer=0;
            for(int stage=1;stage<=10;stage++)
            {
                // Contract stimulation accelerates a full run while every kill goes through the real IWorldTargets implementation.
                var ground=arena.SpawnPoint+Vector3.forward*6;ground.y=0;
                for(int i=0;i<49;i++)
                {
                    var id=arena.SpawnMachine(i%10,ground);
                    if(arena.ApplyShotgunHit(id,int.MaxValue)!=HitResult.Killed)throw new Exception("Expected unique regular kill in stage "+stage);
                    if(i%12==11)yield return null;
                }
                var first=arena.SpawnMachine(0,ground);var other=arena.SpawnMachine(1,ground);
                arena.ApplyShotgunHit(first,int.MaxValue);arena.ApplyShotgunHit(other,int.MaxValue);
                if(stage==1)Check(arena.BossSpawnCount==1&&arena.Kills==51&&arena.CatnipCount==1,
                    "49 then two same-tick kills schedule one boss without another mid-wave drop");
                var boss=Object.FindObjectsByType<AlleyMachine>(FindObjectsInactive.Exclude)
                    .First(m=>m.IsBoss&&arena.TryGetTargetId(m.GetComponentInChildren<Collider>(),out _));
                var bossCollider=boss.GetComponentInChildren<Collider>();arena.TryGetTargetId(bossCollider,out var bossId);
                if(stage==1)Check(arena.TryExecute(bossId,boss.Anchor)==ExecutionResult.Immune,"Boss is rope-execution immune");
                arena.ApplyShotgunHit(bossId,int.MaxValue);
                if(stage==1)Check(arena.CatnipCount==2&&arena.Current.Phase==RunPhase.Combat&&arena.ApplyShotgunHit(bossId,50)==HitResult.Rejected,
                    "Boss drops exactly one catnip even while the mid-wave catnip is available");
                for(int reward=0;reward<2;reward++)
                {
                    bool firstReward=reward==0;
                    bool bossReward=firstReward==(stage%2==0);
                    if(!arena.TryGetCatnipPosition(bossReward,out var drop))throw new Exception("Wave "+stage+" is missing a reward");
                    int ammo=player.Ammo, capacity=player.Capacity, generation=arena.Generation, kills=arena.Kills;
                    player.MoveToSpawn(new Pose(drop-Vector3.up*.48f,Quaternion.identity));
                    for(int i=0;i<3;i++)yield return null;
                    var offer=arena.Current.Offer;
                    if(offer==null)throw new Exception("Physical approach did not open an offer in wave "+stage);
                    Check(offer.Options.Count==3&&offer.Options.Select(option=>option.Kind).Distinct().Count()==3&&
                        offer.Options.All(option=>option.CanStack||player.GetUpgradeLevel(option.Kind)==0),
                        $"Wave {stage} reward {reward+1} draws three distinct eligible upgrades");
                    int choice=(stage+reward+1)%3;
                    var selected=offer.Options[choice];
                    var priorLevels=offer.Options.ToDictionary(option=>option.Kind, option=>player.GetUpgradeLevel(option.Kind));
                    bool inspectCards=stage==1&&firstReward;
                    bool accepted;
                    Image[] icons=null;
                    if(inspectCards)
                    {
                        Check(!arena.TryChooseUpgrade(offer.Id,-1)&&!arena.TryChooseUpgrade(offer.Id,3)&&
                            !arena.TryChooseUpgrade(offer.Id+888,0),"Invalid offer and index retain active offer");
                        var display=Object.FindAnyObjectByType<MarketDisplay>();
                        var cardText=display.GetComponentsInChildren<Text>(true)
                            .Where(text=>text.isActiveAndEnabled&&(text.name=="Upgrade name"||text.name=="Upgrade effect")).ToArray();
                        Check(cardText.Length==6&&cardText.All(label=>label.text.All(ch=>char.IsWhiteSpace(ch)||label.font.HasCharacter(ch))&&
                            label.preferredHeight<=label.rectTransform.rect.height+.5f),"Three reward cards have supported glyphs and fit their panels");
                        Font font=Resources.Load<Font>("Market Gothic");
                        const int firstHangul=0xac00, hangulCount=0xd7a3-firstHangul+1;
                        Check(font&&Enumerable.Range(firstHangul,hangulCount).All(value=>font.HasCharacter((char)value)),
                            "The bundled UI font covers all 11,172 modern Hangul syllables");
                        icons=display.GetComponentsInChildren<Image>(true).Where(image=>image.name=="Upgrade icon").ToArray();
                        var spriteNames=new[]{"magazine","kick-pump","air-fireworks","scrap-domino","last-shell","roof-landing",
                            "double-clack","nine-lives","alley-billiards","wall-kick","cloud-step","kick-ripple","fish-stamp","beat-reload"};
                        Check(icons.Length==3&&icons.Select((image,index)=>image.isActiveAndEnabled&&image.sprite&&
                            image.sprite.name==spriteNames[(int)offer.Options[index].Kind]&&image.sprite.texture.width==32&&
                            image.sprite.texture.height==32&&image.sprite.texture.filterMode==FilterMode.Point).All(valid=>valid),
                            "Catnip pickup shows three matching Point-filtered cards");
                        var button=icons[choice].GetComponentInParent<MarketChoice>();
                        var click=new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
                            {button=UnityEngine.EventSystems.PointerEventData.InputButton.Left};
                        button.OnPointerDown(click);
                        button.OnPointerClick(click);
                        accepted=arena.CatnipRewardsChosen==1;
                        historicTarget=first;
                        historicOffer=offer.Id;
                    }
                    else accepted=arena.TryChooseUpgrade(offer.Id,choice);
                    bool replay=arena.TryChooseUpgrade(offer.Id,0);
                    int capacityIncrease=selected.Kind==UpgradeKind.MagazineCapacity ? selected.Amount : 0;
                    Check(accepted&&!replay&&player.Ammo==ammo&&player.Capacity==capacity+capacityIncrease&&
                        offer.Options.All(option=>player.GetUpgradeLevel(option.Kind)==priorLevels[option.Kind]+
                            (option.Kind==selected.Kind ? selected.Amount : 0)),
                        $"Wave {stage} reward {reward+1} applies only the selected upgrade and preserves loaded shells");
                    if(inspectCards)Check(icons.All(icon=>!icon.isActiveAndEnabled),"All three upgrade cards hide when combat resumes");
                    if(firstReward)
                    {
                        Check(arena.Current.Stage==stage&&arena.Current.Phase==RunPhase.Combat&&arena.Generation==generation&&
                            arena.Kills==kills&&arena.CatnipCount==1&&arena.CatnipRewardsChosen==1,
                            $"Wave {stage} can pick { (bossReward?"boss":"mid-wave") } catnip first and keep the other");
                    }
                }
                if(stage<10&&(arena.Kills!=0||arena.CatnipCount!=0||arena.CatnipRewardsChosen!=0))
                    throw new Exception("Next wave did not reset kills and rewards.");
            }
            Check(arena.Current.Phase==RunPhase.Cleared&&arena.Current.Stage==10&&arena.Generation==startGeneration+9,"Tenth stage clears once");
            Check(arena.TryStartRun()&&player.Capacity==2&&player.Ammo==2&&player.Health==player.MaxHealth&&arena.Current.Stage==1,"Restart resets health, ammo and stage");
            Check(((UpgradeKind[])Enum.GetValues(typeof(UpgradeKind))).All(kind=>player.GetUpgradeLevel(kind)==0),"Restart clears every unlocked upgrade");
            Check(!arena.TryGetRopeTarget(historicTarget,out _)&&!arena.TryChooseUpgrade(historicOffer,0),"Old target and UI callbacks cannot cross city or run");
            player.TakeDamage(int.MaxValue);player.TakeDamage(1);
            Check(deathCount==1&&arena.Current.Phase==RunPhase.GameOver,"Death published once");player.Died-=onDied;
        }

        static IEnumerator WeaponCycle()
        {
            ResetRun();
            Check(player.TryApplyUpgrade(new UpgradeOption(UpgradeKind.MagazineCapacity,1)), "Magazine upgrade grants a slot to the weapon cycle test");
            for(int i=0;i<8;i++)yield return null;
            player.SetInput(Vector2.zero,false,false,true);yield return null;
            double shotAt=Time.timeAsDouble;
            player.SetInput(Vector2.zero,false,false,true);yield return null;
            Check(player.Ammo==1&&player.RecoilingShot&&!player.SpinningShot&&!player.Reloading,
                "An early click during recoil consumes no shell");
            for(int i=0;i<45&&player.RecoilingShot;i++)yield return null;
            double spinAt=Time.timeAsDouble;
            Check(player.CyclingShot&&player.SpinningShot&&!player.Reloading,"The spin starts after recoil");
            for(int i=0;i<45&&player.SpinningShot;i++)yield return null;
            double holdAt=Time.timeAsDouble;
            Check(player.CyclingShot&&!player.SpinningShot&&!player.Reloading,"After the flip the gun holds its resting pose");
            player.SetInput(Vector2.zero,false,false,true);yield return null;
            Check(player.Ammo==1&&player.CyclingShot,"A click during the final hold consumes no shell");
            for(int i=0;i<90&&player.CyclingShot;i++)yield return null;
            double readyAt=Time.timeAsDouble;
            double frameTolerance=Time.captureDeltaTime+.001;
            const double expectedSpin=.490;
            const double expectedRecoilAndHold=.255;
            Check(Math.Abs(readyAt-shotAt-1)<.001&&
                Math.Abs(spinAt-shotAt-expectedRecoilAndHold)<frameTolerance&&
                Math.Abs(holdAt-spinAt-expectedSpin)<frameTolerance&&
                Math.Abs(readyAt-holdAt-expectedRecoilAndHold)<frameTolerance,
                "Shot cycle lasts one second with a faster spin and equal recoil and hold durations",
                $"recoil={spinAt-shotAt:F3}s spin={holdAt-spinAt:F3}s hold={readyAt-holdAt:F3}s");
            player.SetInput(Vector2.zero,false,false,true);yield return null;
            Check(player.Ammo==0&&player.CyclingShot&&!player.Reloading,"Last shot starts its recoil and flip with an empty magazine");
            for(int i=0;i<90&&player.CyclingShot;i++)yield return null;
            Check(player.Ammo==0&&player.Reloading,"An empty weapon starts its first shell automatically when the shot cycle ends");
            player.SetInput(Vector2.zero,false,false,true);yield return null;
            Check(player.Ammo==0&&!player.CyclingShot&&player.Reloading,"Click during reload leaves the magazine empty");
            for(int i=0;i<45&&player.Ammo==0;i++)yield return null;
            Check(player.Ammo==1&&player.Reloading,"The first shell is usable before the upgraded magazine is full");
            player.SetInput(Vector2.zero,false,false,true);yield return null;
            Check(player.Ammo==0&&player.RecoilingShot&&!player.Reloading,"A shot cancels the current shell insertion and uses the loaded round");
            var loadedAt=new List<double>();
            Action<string> countShells=cue=>{if(cue=="ShellLoaded") loadedAt.Add(Time.timeAsDouble);};
            player.Feedback+=countShells;
            for(int i=0;i<90&&player.CyclingShot;i++)yield return null;
            Check(player.Ammo==0&&player.Reloading,"Spending the only loaded shell restarts auto reload after cycling");
            for(int i=0;i<90&&player.Reloading;i++)yield return null;
            player.Feedback-=countShells;
            Check(player.Ammo==3&&loadedAt.Count==3&&Math.Abs(loadedAt[1]-loadedAt[0]-.40)<.001&&
                Math.Abs(loadedAt[2]-loadedAt[1]-.40)<.001,
                "Auto reload fills every slot, with shells inserted 0.40 seconds apart");
            player.SetInput(Vector2.zero,false,false,false,reloadPressed: true);yield return null;
            Check(player.Ammo==3&&!player.Reloading,"Reload input leaves a full magazine ready to fire");
            int consumed=0;
            for(int i=0;i<3;i++)
            {
                for(int wait=0;wait<90&&player.CyclingShot;wait++)yield return null;
                int was=player.Ammo;
                player.SetInput(Vector2.zero,false,false,true);yield return null;
                if(player.Ammo==was-1)consumed++;
            }
            Check(consumed==3,"Upgraded magazine fires three shots at the configured interval");

            ResetRun();
            player.SetInput(Vector2.zero,false,false,true);yield return null;
            for(int i=0;i<90&&player.CyclingShot;i++)yield return null;
            Check(player.Ammo==1&&!player.Reloading,"A partially loaded magazine stays available for another shot");
            player.SetInput(Vector2.zero,false,false,false,reloadPressed: true);yield return null;
            Check(player.Ammo==1&&player.Reloading,"R still tops up a partially loaded magazine");
        }

        static IEnumerator WallKick()
        {
            foreach (bool owned in new[]{false, true})
            {
                ResetRun();
                if (owned)
                {
                    player.TryApplyUpgrade(new UpgradeOption(UpgradeKind.WallKick, 1));
                    player.TryApplyUpgrade(new UpgradeOption(UpgradeKind.AirFireworks, 1));
                }
                for (int i=0; i<12; i++) yield return null;
                player.AimAt(new Vector3(4.4f, 2.45f, 3.6f));
                var camera = arena.WorldCamera.transform;
                if (!Physics.Raycast(camera.position, camera.forward, out var facade, 25f) ||
                    !facade.collider.GetComponentInParent<RopeSwingSurface>())
                    throw new InvalidOperationException("Wall-kick fixture could not find the facade");
                player.SetInput(Vector2.zero, false, true, false);
                yield return null;
                for (int i=0; i<100 && player.SurfaceSwing && Vector3.Distance(player.RopeOrigin, facade.point)>1.85f; i++)
                    yield return null;
                bool approached = player.SurfaceSwing && Vector3.Distance(player.RopeOrigin, facade.point)<=1.85f;
                player.SetInput(Vector2.zero, true, true, false);
                for (int i=0; i<5; i++) yield return null;
                bool kicked = !player.Roped && player.RopeCooldownRemaining>0f &&
                    player.Velocity.y>5f && Vector3.Dot(player.Velocity, facade.normal)>5f;
                Check(approached && kicked==owned, owned ? "Buffered Space launches up and away from the hooked wall" :
                    "Approaching the same wall without Wall Kick does not launch the cat");
                if (!owned) continue;
                int victim=SpawnShotTarget(0, 1);
                player.SetInput(Vector2.zero, false, false, true);
                yield return null;
                yield return null;
                Check(player.GetComponentsInChildren<LineRenderer>().Count(line=>line.enabled&&line.name.StartsWith("Shot streak "))==12 &&
                    !arena.TryGetRopeTarget(victim, out _) && player.ComboPoints==2,
                    "A wall-kick Fireworks kill awards two combo points");
            }
        }

        static IEnumerator AlleyBilliards()
        {
            Vector3 origin = new Vector3(0, 100, 0);
            var floor = new GameObject("Verification ricochet floor").AddComponent<BoxCollider>();
            var stop = new GameObject("Verification ricochet backstop").AddComponent<BoxCollider>();
            floor.center = origin + new Vector3(0, -.5f, 4f);
            floor.size = new Vector3(16, 1, 16);
            stop.center = origin + new Vector3(0, 2, 6);
            stop.size = new Vector3(8, 6, .2f);
            try
            {
                for (int trial=0; trial<4; trial++)
                {
                    bool owned=trial!=0, blocked=trial==2;
                    ResetRun();
                    if (owned) player.TryApplyUpgrade(new UpgradeOption(UpgradeKind.AlleyBilliards, 1));
                    stop.enabled = blocked;
                    player.MoveToSpawn(new Pose(origin+Vector3.up*3f, Quaternion.identity));
                    int id = arena.SpawnMachine(arena.SpeciesCount, origin+Vector3.forward*7f);
                    var target = (BoxCollider)HitVolume(id);
                    var actor = target.GetComponentInParent<AlleyMachine>();
                    bool lethalReflection=trial==3;
                    arena.ApplyShotgunHit(id, actor.MaxHealth-(lethalReflection ? 3 : 4));
                    Vector3 size = target.size;
                    try
                    {
                        target.size = new Vector3(4f, 4f, .25f);
                        actor.transform.position += origin+new Vector3(0, 2.6f, 7)-target.bounds.center;
                        Physics.SyncTransforms();
                        player.AimAt(origin+Vector3.forward*4f);
                        int calls=arena.HitCalls;
                        player.SetInput(Vector2.zero, false, false, true);
                        yield return null;
                        yield return null;
                        var traces = player.GetComponentsInChildren<LineRenderer>()
                            .Where(line=>line.enabled && line.name.StartsWith("Shot streak ")).ToArray();
                        bool tracesMatch=traces.Length==6 && traces.All(line=>line.positionCount==(owned ? 3 : 2) &&
                            Mathf.Abs(line.GetPosition(1).y-origin.y)<.03f &&
                            (!blocked || Mathf.Abs(line.GetPosition(2).z-stop.bounds.min.z)<.03f));
                        if (lethalReflection)
                            Check(tracesMatch && !arena.TryGetRopeTarget(id,out _) && player.ComboPoints==2,
                                "A reflected kill awards two points once per target");
                        else if (owned && !blocked)
                            Check(tracesMatch && player.LastVolleyPelletsHit==6 && arena.HitCalls==calls+1 &&
                                player.ComboPoints==0 && arena.ApplyShotgunHit(id, 1)==HitResult.Killed,
                                "Six reflected pellets deal exactly three combined damage");
                        else Check(tracesMatch && arena.HitCalls==calls, blocked ?
                            "Once-reflected pellets stop at the second wall before reaching the target" :
                            "Pellets stop at the floor without Alley Billiards");
                    }
                    finally { target.size=size; }
                }
            }
            finally { Object.DestroyImmediate(floor.gameObject); Object.DestroyImmediate(stop.gameObject); }
        }

        static int SpawnShotTarget(int species, int health)
        {
            Vector3 aim=player.Position+Vector3.up*.65f+Vector3.forward*2.25f;
            int id=arena.SpawnMachine(species, aim);
            var volume=HitVolume(id);
            var actor=volume.GetComponentInParent<AlleyMachine>();
            if (actor.MaxHealth<health) throw new InvalidOperationException("Combo target has insufficient health");
            actor.transform.position+=aim-volume.bounds.center;
            if (health<actor.MaxHealth) arena.ApplyShotgunHit(id,actor.MaxHealth-health);
            Physics.SyncTransforms();
            player.AimAt(aim);
            return id;
        }

        static IEnumerator StyleCombo()
        {
            bool active=arena.enabled;
            arena.enabled=false;
            try
            {
                ResetRun();
                arena.ApplyShotgunHit(arena.FirstLiveId,int.MaxValue);
                var roster=new SerializedObject(arena).FindProperty("roster");
                int heavy=Enumerable.Range(0,arena.SpeciesCount).First(i=>
                    ((GameObject)roster.GetArrayElementAtIndex(i).objectReferenceValue).GetComponent<AlleyMachine>().MaxHealth>=7);
                var comboLabel=Object.FindAnyObjectByType<MarketDisplay>().GetComponentsInChildren<Text>(true)
                    .Single(label=>label.name=="Combo action");
                var goldenFlash=player.GetComponentsInChildren<LineRenderer>(true).Single(line=>line.name=="Golden muzzle flash");
                int normal=SpawnShotTarget(heavy,7);
                player.SetInput(Vector2.zero,false,false,true);
                yield return null;
                yield return null;
                Check(player.LastVolleyPelletsHit==6 && arena.TryGetRopeTarget(normal,out _) && player.ComboPoints==0,
                    "A six-pellet ordinary hit deals no combo points before the target dies");
                arena.ApplyShotgunHit(normal,int.MaxValue);

                for (int shot=1; shot<=4; shot++)
                {
                    for (int i=0;i<150&&(player.CyclingShot||player.Ammo==0);i++) yield return null;
                    int ammo=player.Ammo;
                    int victim=SpawnShotTarget(shot==4 ? heavy : 0, shot==4 ? 7 : 1);
                    player.SetInput(Vector2.zero,false,false,true);
                    yield return null;
                    yield return null;
                    Check(!arena.TryGetRopeTarget(victim,out _),$"Combo shot {shot} destroys its target");
                    if (shot<3)
                        Check(player.ComboPoints==shot && !player.GoldenShellReady && player.ComboTimeFraction>.9f &&
                            comboLabel.isActiveAndEnabled && comboLabel.text==player.LastComboAction && comboLabel.text.Length>0,
                            $"Ordinary lethal shot {shot} refreshes the four-second timer");
                    if (shot==1)
                    {
                        var buttons=Object.FindAnyObjectByType<MarketDisplay>().GetComponentsInChildren<MarketChoice>(true);
                        void Click(string name)
                        {
                            var button=buttons.Single(item=>item.name==name);
                            var click=new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current);
                            button.OnPointerDown(click);
                            button.OnPointerClick(click);
                        }
                        Click("Pause button");
                        float pausedFraction=player.ComboTimeFraction;
                        for (int i=0;i<25;i++) yield return null;
                        Check(Time.timeScale==0f && pausedFraction==player.ComboTimeFraction && player.ComboPoints==1,
                            "The pause menu freezes the combo clock");
                        Click("Resume game");
                        // Prepare the normal mid-wave pickup without adding player combo points.
                        for (int kill=arena.Kills;kill<8;kill++)
                            arena.ApplyShotgunHit(arena.SpawnMachine(0,arena.SpawnPoint+Vector3.forward*6),int.MaxValue);
                        if (!arena.TryGetCatnipPosition(false,out var drop)) throw new InvalidOperationException("Missing combo test catnip");
                        player.MoveToSpawn(new Pose(drop-Vector3.up*.48f,Quaternion.identity));
                        if (!arena.TryCollectCatnip()) throw new InvalidOperationException("Combo test catnip was not collected");
                        float before=player.ComboTimeFraction;
                        for (int i=0;i<25;i++) yield return null;
                        Check(player.ComboPoints==1 && before>0f && player.ComboTimeFraction==before,
                            "The upgrade offer freezes the existing combo clock");
                        var offer=arena.Current.Offer;
                        int index=Enumerable.Range(0,offer.Options.Count).First(i=>offer.Options[i].Kind!=UpgradeKind.NineLives);
                        arena.TryChooseUpgrade(offer.Id,index);
                    }
                    else if (shot==3)
                        Check(player.GoldenShellReady && player.Ammo==ammo && comboLabel.text=="황금탄 준비" && !goldenFlash.enabled,
                            "Reaching three points loads one shell after spending the trigger shot");
                    else if (shot==4)
                        Check(!player.GoldenShellReady && player.ComboPoints==0 && player.Ammo==ammo-1 && goldenFlash.enabled,
                            "The double-damage golden shot kills a seven-HP target and awards no new points");
                }
                for (int i=0;i<150&&(player.CyclingShot||player.Ammo==0);i++) yield return null;
                SpawnShotTarget(0,1);
                player.SetInput(Vector2.zero,false,false,true);
                yield return null;
                yield return null;
                for (int i=0;i<248;i++) yield return null;
                Check(player.ComboPoints==0 && player.ComboTimeFraction==0f && !player.GoldenShellReady,
                    "Unspent combo points expire after four seconds of combat");
                SpawnShotTarget(0,1);
                player.SetInput(Vector2.zero,false,false,true);
                yield return null;
                yield return null;
                Check(player.ComboPoints==1,"An ordinary kill starts a new chain after the timeout");
                for (int kill=arena.Kills;kill<50;kill++)
                    arena.ApplyShotgunHit(arena.SpawnMachine(0,arena.SpawnPoint+Vector3.forward*6),int.MaxValue);
                var boss=Object.FindObjectsByType<AlleyMachine>(FindObjectsInactive.Exclude).Single(machine=>machine.IsBoss&&!machine.IsRetiring);
                arena.TryGetTargetId(boss.GetComponentInChildren<Collider>(),out int bossId);
                arena.ApplyShotgunHit(bossId,int.MaxValue);
                if (!arena.TryGetCatnipPosition(true,out var bossDrop)) throw new InvalidOperationException("Missing transition catnip");
                player.MoveToSpawn(new Pose(bossDrop-Vector3.up*.48f,Quaternion.identity));
                arena.TryCollectCatnip();
                var finalOffer=arena.Current.Offer;
                int safeChoice=Enumerable.Range(0,finalOffer.Options.Count).First(i=>finalOffer.Options[i].Kind!=UpgradeKind.NineLives);
                Check(player.ComboPoints==1 && arena.TryChooseUpgrade(finalOffer.Id,safeChoice) && arena.Current.Stage==2 &&
                    player.ComboPoints==0 && !player.GoldenShellReady,"Changing districts clears the previous combo");
                arena.ApplyShotgunHit(arena.FirstLiveId,int.MaxValue);
                for (int i=0;i<150&&(player.CyclingShot||player.Ammo==0);i++) yield return null;
                SpawnShotTarget(0,1);
                player.SetInput(Vector2.zero,false,false,true);
                yield return null;
                yield return null;
                Check(player.ComboPoints==1,"A new district can start its own combo");
                player.TakeDamage(int.MaxValue);
                Check(player.ComboPoints==0 && !player.GoldenShellReady,"Death clears the current chain");
                ResetRun();
                Check(player.ComboPoints==0 && player.ComboTimeFraction==0f && !player.GoldenShellReady,
                    "A fresh run begins without inherited combo or golden ammunition");
            }
            finally {arena.enabled=active;}
        }

        static IEnumerator UpgradeEffects()
        {
            arena.enabled=false;
            try
            {
                var combo = StyleCombo();
                while (combo.MoveNext()) yield return null;
                var wallKick = WallKick();
                while (wallKick.MoveNext()) yield return null;
                var billiards = AlleyBilliards();
                while (billiards.MoveNext()) yield return null;
                ResetRun();
                var doubleClack=new UpgradeOption(UpgradeKind.DoubleClack,1);
                Check(player.TryApplyUpgrade(doubleClack)&&!player.TryApplyUpgrade(doubleClack),"Single-unlock upgrades reject duplicates");
                player.AimAt(player.Position+new Vector3(0,30,13));
                player.SetInput(Vector2.zero,false,false,true);
                yield return null;
                for(int i=0;i<90&&player.CyclingShot;i++)yield return null;
                player.SetInput(Vector2.zero,false,false,true);
                yield return null;
                Check(player.Ammo==0,"Double Clack fixture empties the weapon");
                player.SetInput(Vector2.zero,false,false,false,reloadPressed: true);
                for(int i=0;i<130&&player.Ammo==0;i++)yield return null;
                Check(player.Ammo==2&&!player.Reloading,"Double Clack inserts the first two shells together");

                ResetRun();
                player.TryApplyUpgrade(new UpgradeOption(UpgradeKind.LastShell,1));
                player.AimAt(player.Position+new Vector3(0,30,13));
                player.SetInput(Vector2.zero,false,false,true);
                yield return null;
                for(int i=0;i<90&&player.CyclingShot;i++)yield return null;
                var lane=arena.SpawnPoint+Vector3.forward*3f;
                lane.y=0;
                player.MoveToSpawn(new Pose(arena.SpawnPoint,Quaternion.identity));
                var front=HitVolume(arena.SpawnMachine(1,lane));
                var rear=HitVolume(arena.SpawnMachine(1,lane+Vector3.forward*1.4f));
                player.AimAt(front.bounds.center);
                rear.GetComponentInParent<AlleyMachine>().transform.position+=
                    front.bounds.center+(front.bounds.center-player.Muzzle).normalized*1.4f-rear.bounds.center;
                Physics.SyncTransforms();
                int calls=arena.HitCalls;
                player.SetInput(Vector2.zero,false,false,true);
                yield return null;
                yield return null;
                Check(player.Ammo==0&&player.LastVolleyTargets>=2&&arena.HitCalls>=calls+2,
                    "The last shell damages both machines along a penetrated path");

                ResetRun();
                player.TryApplyUpgrade(new UpgradeOption(UpgradeKind.AirFireworks,1));
                for(int i=0;i<12;i++)yield return null;
                player.AimAt(arena.PracticeWall);
                player.SetInput(Vector2.zero,false,true,false);
                for(int i=0;i<34;i++)yield return null;
                bool swung=player.SurfaceSwing&&!player.Grounded;
                player.AimAt(player.Position+new Vector3(0,-12,7));
                player.SetInput(Vector2.zero,false,false,true);
                yield return null;
                yield return null;
                Check(swung&&player.GetComponentsInChildren<LineRenderer>().Count(line=>line.enabled&&
                    line.name.StartsWith("Shot streak ",StringComparison.Ordinal))==12,
                    "One airborne release shot shows twelve fireworks pellet paths");

                for(int attempt=0;attempt<2;attempt++)
                {
                    ResetRun();
                    for(int i=0;i<12;i++)yield return null;
                    arena.ApplyShotgunHit(arena.FirstLiveId, int.MaxValue);
                    bool afterSwing=attempt==0;
                    if(afterSwing)
                    {
                        player.AimAt(arena.PracticeWall);
                        player.SetInput(Vector2.zero,false,true,false);
                        for(int i=0;i<34;i++)yield return null;
                    }
                    bool fixtureReady=afterSwing ? player.SurfaceSwing&&!player.Grounded : player.Grounded;
                    int id=arena.SpawnMachine(0,player.Position+Vector3.forward*3f);
                    var target=HitVolume(id);
                    Vector3 aim=player.Position+new Vector3(0f,.54f,3f);
                    var actor=target.GetComponentInParent<AlleyMachine>();
                    actor.transform.position+=aim-target.bounds.center;
                    arena.ApplyShotgunHit(id,actor.MaxHealth-1);
                    Physics.SyncTransforms();
                    player.AimAt(aim);
                    player.SetInput(Vector2.zero,false,false,true);
                    yield return null;
                    yield return null;
                    Check(fixtureReady&&!arena.TryGetRopeTarget(id,out _)&&player.Ammo==(afterSwing?2:1),
                        afterSwing?"An airborne swing kill refunds the shell":"A grounded kill still spends one shell",
                        $"ready={fixtureReady}, ammo={player.Ammo}, volley targets={player.LastVolleyTargets}");
                }

                ResetRun();
                player.TryApplyUpgrade(new UpgradeOption(UpgradeKind.RoofLanding,1));
                lane=arena.SpawnPoint+Vector3.forward*2f;lane.y=0;
                var staggered=HitVolume(arena.SpawnMachine(1,lane)).GetComponentInParent<AlleyMachine>();
                player.MoveToSpawn(new Pose(arena.SpawnPoint+Vector3.up*4f,Quaternion.identity));
                yield return null;
                for(int i=0;i<120&&!player.Grounded;i++)yield return null;
                Check(player.Grounded&&staggered.Phase==MachinePhase.Staggered,"A four-unit landing staggers a nearby ordinary machine",
                    $"grounded={player.Grounded} player={player.Position:F2} target={staggered.Anchor:F2} phase={staggered.Phase}");

                ResetRun();
                lane=arena.SpawnPoint+Vector3.forward*5f;lane.y=0;
                var domino=new int[4];
                var actors=new AlleyMachine[domino.Length];
                for(int i=0;i<domino.Length;i++)
                {
                    // Ground machines keep the chain fixture clear of the vertical blast boundary.
                    domino[i]=arena.SpawnMachine(2,lane+Vector3.forward*(i*2.1f));
                    var actor=HitVolume(domino[i]).GetComponentInParent<AlleyMachine>();
                    actors[i]=actor;
                    var settings=new SerializedObject(actor);
                    settings.FindProperty("tuning").FindPropertyRelative("speed").floatValue=0f;
                    settings.ApplyModifiedPropertiesWithoutUndo();
                    if(actor.MaxHealth>1)arena.ApplyShotgunHit(domino[i],actor.MaxHealth-1);
                }
                player.TryApplyUpgrade(new UpgradeOption(UpgradeKind.ScrapDomino,1));
                arena.ApplyShotgunHit(domino[0],int.MaxValue);
                Check(arena.TryGetRopeTarget(domino[1],out _),"Domino damage waits for the defeated machine to land");
                arena.enabled=true;
                for(int i=0;i<155;i++)yield return null;
                arena.enabled=false;
                Check(!arena.TryGetRopeTarget(domino[1],out _)&&!arena.TryGetRopeTarget(domino[2],out _)&&
                    arena.TryGetRopeTarget(domino[3],out _),"Domino kills can echo once and stop after that echo",
                    string.Join(", ",actors.Select((actor,i)=>$"{i} {actor.Phase} {actor.transform.position:F2} registered={arena.TryGetRopeTarget(domino[i],out _)}")));

                ResetRun();
                player.TryApplyUpgrade(new UpgradeOption(UpgradeKind.NineLives,1));
                player.SetInput(Vector2.zero,false,false,true);
                yield return null;
                float timeScale=Time.timeScale;
                Check(player.TakeDamage(int.MaxValue)==player.MaxHealth-1&&player.Health==1&&player.Ammo==player.Capacity&&
                    Time.timeScale<timeScale&&player.TakeDamage(1)==0,"Nine Lives keeps one health, fills the weapon, and absorbs same-window damage");
                double expiry=EditorApplication.timeSinceStartup+2;
                while(Time.timeScale<timeScale&&EditorApplication.timeSinceStartup<expiry)yield return null;
                Check(Mathf.Approximately(Time.timeScale,timeScale)&&player.TakeDamage(1)==1&&
                    arena.Current.Phase==RunPhase.GameOver,"Nine Lives restores time and cannot trigger again in the wave");
            }
            finally{arena.enabled=true;}
        }

        static IEnumerator PickupEdges()
        {
            var settings=new SerializedObject(arena);
            var chance=settings.FindProperty("treatChance");
            float original=chance.floatValue;
            try
            {
                chance.floatValue=0;settings.ApplyModifiedPropertiesWithoutUndo();ResetRun();
                Check(!arena.TreatAvailable,"Treat at 0% placement probability");
                chance.floatValue=1;settings.ApplyModifiedPropertiesWithoutUndo();ResetRun();
                Check(arena.TreatAvailable,"Treat at 100% placement probability");
                player.MoveToSpawn(new Pose(arena.TreatPosition-Vector3.up*.34f,Quaternion.identity));
                for(int i=0;i<3;i++)yield return null;
                Check(arena.TreatAvailable,"Full-health cat leaves treat in place");
                player.TakeDamage(1);yield return null;yield return null;
                Check(!arena.TreatAvailable&&player.Health==player.MaxHealth,"Physical collection at 9/10 consumes one treat and heals one");
                var here=arena.SpawnPoint+Vector3.forward*9;
                for(int n=0;n<50;n++)arena.ApplyShotgunHit(arena.SpawnMachine(n%10,here),int.MaxValue);
                var boss=Object.FindObjectsByType<AlleyMachine>(FindObjectsInactive.Exclude)
                    .First(m=>m.IsBoss&&arena.TryGetTargetId(m.GetComponentInChildren<Collider>(),out _));
                arena.TryGetTargetId(boss.GetComponentInChildren<Collider>(),out var target);
                arena.ApplyShotgunHit(target,int.MaxValue);int gen=arena.Generation;
                player.TakeDamage(int.MaxValue);
                Check(!arena.TryCollectCatnip()&&arena.Current.Phase==RunPhase.GameOver&&arena.Generation==gen&&arena.TryExecute(target,boss.Anchor)==ExecutionResult.Rejected,
                    "Death before catnip blocks stale pickup, boss callback and city transition");
            }
            finally{settings.Update();chance=settings.FindProperty("treatChance");chance.floatValue=original;settings.ApplyModifiedPropertiesWithoutUndo();}
        }

        static IEnumerator JumpPoses()
        {
            foreach(bool running in new[]{false,true})
            {
                ResetRun();
                player.AimAt(player.Position+Vector3.forward*16f+Vector3.up*.8f);
                Vector2 move=running?Vector2.up:Vector2.zero;
                player.SetInput(move,false,false,false);
                for(int i=0;i<23;i++)yield return null;

                var pose=player.GetComponentInChildren<AlleyCatPose>();
                var shin=pose.GetComponentsInChildren<Transform>().First(t=>t.name=="shin.L");
                var foot=shin.GetComponentsInChildren<Transform>().First(t=>t.name=="foot.L");
                float startHeight=player.Position.y, peakHeight=startHeight, kneeBend=0f;
                float load=0f, landing=0f, airSpeed=0f;
                bool rose=false, fell=false, recovered=false;
                player.SetInput(move,true,false,false);
                for(int frame=0;frame<83;frame++)
                {
                    yield return null;
                    peakHeight=Mathf.Max(peakHeight,player.Position.y);
                    if(!player.Grounded)
                    {
                        if(player.MotionLabel=="Rise")rose=true;
                        if(player.MotionLabel=="Fall")fell=true;
                        if(rose)
                        {
                            kneeBend=Mathf.Max(kneeBend,Vector3.Angle(shin.position-shin.parent.position,foot.position-shin.position));
                            airSpeed=Mathf.Max(airSpeed,player.Velocity.z);
                        }
                    }
                    else if(!rose) load=Mathf.Max(load,-pose.transform.localPosition.y);
                    else if(player.MotionLabel=="Land") landing=Mathf.Max(landing,-pose.transform.localPosition.y);
                    if(fell&&landing>.05f&&player.Grounded&&player.MotionLabel==(running?"Run":"Idle"))recovered=true;
                }
                string name=running?"Running jump":"Standing jump";
                Check(rose&&fell&&recovered&&load>.04f&&landing>.05f&&kneeBend>65f&&peakHeight-startHeight>1.15f,
                    name+" compresses, tucks its knees, and recovers after landing",
                    $"load={load:F2}, knee bend={kneeBend:F0}, landing={landing:F2}, peak={peakHeight-startHeight:F2}");
                if(running)Check(airSpeed>5.7f,"Running jump carries ground momentum into the ascent",$"speed={airSpeed:F2}");
                player.SetInput(Vector2.zero,false,false,false);
            }
        }

        static IEnumerator PoseReview()
        {
            ResetRun();
            var seen=new HashSet<string>();
            var cam=new GameObject("Pose review camera").AddComponent<Camera>();
            cam.CopyFrom(arena.WorldCamera);cam.enabled=false;cam.targetTexture=null;
            double deathClock=0;
            try
            {
                for(int tick=0;tick<3000;tick++)
                {
                    Vector2 movement=tick>=24&&tick<49?Vector2.up*(tick<35?.35f:1f):Vector2.zero;
                    if(tick==8)player.AimAt(player.Position+Vector3.forward*10);
                    if(tick==320)player.TakeDamage(1);
                    if(tick==350)player.Heal(3);
                    if(tick==400){deathClock=EditorApplication.timeSinceStartup;player.TakeDamage(int.MaxValue);}
                    player.SetInput(movement,tick==54,false,tick==125||tick==186,reloadPressed:tick==200);
                    var mood=player.MotionLabel;
                    bool show=mood!="Down"||deathClock>0&&EditorApplication.timeSinceStartup-deathClock>.75;
                    if(mood=="Reload")show=player.ReloadProgress>.66f;
                    if(mood=="Pickup")show=tick>=355;
                    if(mood=="Hurt")show=tick>=323;
                    if(tick>3 && show && seen.Add(mood))
                    {
                        Vector3 mid=player.Position+Vector3.up*.45f;
                        Vector3 viewOffset=mood=="Reload"?new Vector3(-1.48f,.29f,1.35f):new Vector3(1.38f,.38f,1.53f);
                        Vector3 cameraOffset=player.transform.TransformDirection(viewOffset);
                        cam.transform.position=mid+cameraOffset;
                        cam.transform.LookAt(mid);cam.fieldOfView=42;
                        Capture(cam,"PlayerActions/"+mood);
                    }
                    if(seen.Contains("Down"))break;
                    yield return null;
                }
                foreach(string mood in new[]{"Idle","Walk","Run","Jump","Rise","Fall","Land","Fire","Flip","ShotIdle","Reload","Hurt","Pickup","Down"})
                    Check(seen.Contains(mood),"3D pose visible through runtime transition: "+mood);
            }
            finally{Object.DestroyImmediate(cam.gameObject);}
        }
    }
}
