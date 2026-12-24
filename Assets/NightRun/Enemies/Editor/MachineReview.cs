using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ShotgunNeko.Night.Editor
{
    public static class MachineReview
    {
        const string Run = "NightMachineReview";
        const float Step = 1f / 60f;
        const string Output = MachineAuthoring.Evidence;
        public static void RunPlayReview()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SessionState.SetBool(Run,true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Attach()
        {
            EditorApplication.update -= Review;
            EditorApplication.update += Review;
        }
        static void Review()
        {
            if (!SessionState.GetBool(Run,false) || !Application.isPlaying || Time.frameCount<3) return;
            SessionState.SetBool(Run,false);
            int result=0;
            try { Capture(); }
            catch(Exception e){ Debug.LogException(e); result=1; }
            if(Application.isBatchMode) EditorApplication.Exit(result);
        }

        public static void Capture()
        {
            Directory.CreateDirectory(Output);
            string beforeDir=Path.Combine(Output,"Before");
            string afterDir=Path.Combine(Output,"Roster");
            string telegraphDir=Path.Combine(Output,"Telegraphs");
            string attacksDir=Path.Combine(Output,"Attacks");
            Directory.CreateDirectory(beforeDir);Directory.CreateDirectory(afterDir);
            Directory.CreateDirectory(telegraphDir);Directory.CreateDirectory(attacksDir);
            var go=new GameObject("Machine review camera");
            var camera=go.AddComponent<Camera>();
            camera.enabled=false;
            camera.orthographic=true; camera.aspect=16f/9;
            camera.backgroundColor=new Color(.32f,.38f,.40f);
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.nearClipPlane=.01f; camera.farClipPlane=40; camera.allowHDR=false; camera.allowMSAA=false;
            var sun=new GameObject("Soft key").AddComponent<Light>();
            sun.type=LightType.Directional; sun.intensity=1.45f; sun.color=new Color(1,.94f,.82f);
            sun.transform.rotation=Quaternion.LookRotation(new Vector3(.4f,-.93f,-.8f));
            RenderSettings.sun=sun; RenderSettings.ambientMode=AmbientMode.Flat;
            RenderSettings.ambientLight=new Color(.71f,.78f,.82f);
            var stage = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stage.name = "Neutral attack preview floor";
            stage.transform.SetPositionAndRotation(new Vector3(0f, -.08f, 0f), Quaternion.identity);
            stage.transform.localScale = new Vector3(30f, .16f, 30f);
            Object.DestroyImmediate(stage.GetComponent<Collider>());
            var floorMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            floorMaterial.SetColor("_BaseColor", new Color(.15f, .19f, .22f));
            stage.GetComponent<MeshRenderer>().sharedMaterial = floorMaterial;
            stage.SetActive(false);
            string[] ids=MachineAuthoring.Names;
            var log=new StringBuilder("species,phases,damageEvents,pooledReset,aimRaysPassed,maeRgb8,beforeAfterChangedOver8Percent,followUpDamageEvents,counterplay\n");
            try
            {
                for(int i=0;i<ids.Length;i++)
                {
                    string file=(i+1).ToString("00")+" - "+ids[i]+".png";
                    var before=MachineAuthoring.CreateBaseline(i);
                    var after=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(MachineAuthoring.PrefabPath(i)));
                    var a=before.GetComponent<AlleyMachine>();
                    var b=after.GetComponent<AlleyMachine>();
                    try
                    {
                        after.SetActive(false); a.Wake(Vector3.zero,11);
                        Vector3 player=new Vector3(0,0,2.0f);
                        for(int frame=0;frame<23;frame++)a.TickMotion(Step,player,null);
                        var bounds=BoundsOf(before);
                        Vector3 aim=bounds.center;
                        camera.transform.position=aim+new Vector3(2.7f,1.65f,4.4f);
                        camera.transform.LookAt(aim);
                        camera.orthographicSize=Mathf.Max(.6f,Mathf.Max(bounds.extents.y+.27f*bounds.extents.z,
                            .64f*(bounds.extents.x+.45f*bounds.extents.z)))*1.28f;
                        var pre=Render(camera,Path.Combine(beforeDir,file));
                        before.SetActive(false);
                        b.Wake(Vector3.zero,11);
                        int verifiedRays=0;
                        for(int frame=0;frame<23;frame++)
                        {
                            b.TickMotion(Step,player,null);
                            verifiedRays+=CheckAnchor(b);
                        }
                        var post=Render(camera,Path.Combine(afterDir,file));
                        long total=0;int changed=0;
                        for(int p=0;p<pre.Length;p++)
                        {
                            int dr=Math.Abs(pre[p].r-post[p].r),dg=Math.Abs(pre[p].g-post[p].g),db=Math.Abs(pre[p].b-post[p].b);
                            total+=dr+dg+db;
                            if(Math.Max(dr,Math.Max(dg,db))>8)changed++;
                        }
                        stage.SetActive(true);
                        int seen = ReviewAttack(b, player, camera, Path.Combine(telegraphDir, file),
                            Path.Combine(attacksDir, file), ref verifiedRays);
                        int followUpHits = 0;
                        if (b.IsBoss)
                        {
                            string followUpFile = Path.GetFileNameWithoutExtension(file) + " - Charge.png";
                            ReviewAttack(b, player, camera, Path.Combine(telegraphDir, followUpFile),
                                Path.Combine(attacksDir, followUpFile), ref verifiedRays);
                            followUpHits = 1;
                        }
                        stage.SetActive(false);

                        string counterplay = ReviewCounterplay(b, player);
                        CheckPooledReset(b, player);
                        log.AppendLine(string.Join(",",ids[i],seen,1,"PASS",verifiedRays,
                            ((double)total/(pre.Length*3)).ToString("F5",CultureInfo.InvariantCulture),
                            (100d*changed/pre.Length).ToString("F5",CultureInfo.InvariantCulture),followUpHits,counterplay));
                    }
                    finally { Object.DestroyImmediate(before);Object.DestroyImmediate(after); }
                }
                Debug.Log("MACHINE_REVIEW_PLAY_PASS "+ids.Length+"\n"+log);
            }
            finally
            {
                File.WriteAllText(Path.Combine(Output,"Machine Motion and Visual Audit.csv"),log.ToString());
                Object.DestroyImmediate(go);Object.DestroyImmediate(sun.gameObject);
                Object.DestroyImmediate(stage);Object.DestroyImmediate(floorMaterial);
            }
        }

        static int ReviewAttack(AlleyMachine machine, Vector3 player, Camera camera, string telegraphPath,
            string attackPath, ref int verifiedRays)
        {
            const int required = (1 << (int)MachinePhase.Tracking) | (1 << (int)MachinePhase.Warning) |
                (1 << (int)MachinePhase.Acting) | (1 << (int)MachinePhase.Recovering);
            int seen = 1 << (int)machine.Phase;
            int phaseFrames = 0, hits = 0;
            int activeCaptureFrame = machine.Kind == MachineKind.Vent ? 24 : 14;
            bool warned = false, attacked = false;
            Quaternion facing = Quaternion.identity;
            Action<int> onHit = amount =>
            {
                if (amount <= 0 || machine.Phase != MachinePhase.Acting)
                    throw new InvalidOperationException(machine.DisplayName + " dealt damage outside its active attack");
                hits++;
            };
            for (int frame = 0; frame < 480; frame++)
            {
                var previous = machine.Phase;
                Physics.SyncTransforms();
                machine.TickMotion(Step, player, onHit);
                verifiedRays += CheckAnchor(machine);
                seen |= 1 << (int)machine.Phase;
                phaseFrames = previous == machine.Phase ? phaseFrames + 1 : 0;

                if (machine.Phase == MachinePhase.Warning && phaseFrames == 32)
                {
                    var lines = AttackLines(machine);
                    if (!LineIsVisible(lines, "Attack outline") || LineIsVisible(lines, "Attack front"))
                        throw new InvalidOperationException(machine.DisplayName + " warning has incorrect effect state");
                    if (lines.Any(line => line.name == "Attack outline" && line.positionCount > 20))
                        activeCaptureFrame = machine.IsBoss ? 29 : 20;
                    facing = machine.transform.rotation;
                    CaptureAttack(camera, machine.gameObject, lines, facing, telegraphPath);
                    warned = true;
                }
                if (machine.Phase == MachinePhase.Acting && phaseFrames == activeCaptureFrame)
                {
                    var lines = AttackLines(machine);
                    if (!LineIsVisible(lines, "Attack outline") || !LineIsVisible(lines, "Attack front"))
                        throw new InvalidOperationException(machine.DisplayName + " active attack has incorrect effect state");
                    CaptureAttack(camera, machine.gameObject, lines, facing, attackPath);
                    attacked = true;
                }
                if (machine.Phase == MachinePhase.Recovering && previous == MachinePhase.Acting) break;
            }
            if ((seen & required) != required || hits != 1 || !warned || !attacked || AnyAttackLineVisible(machine))
                throw new InvalidOperationException(machine.DisplayName + $" phases={seen} hits={hits} warning={warned} active={attacked}");
            return seen;
        }

        static string ReviewCounterplay(AlleyMachine machine, Vector3 player)
        {
            if (machine.Kind != MachineKind.Beacon && machine.Kind != MachineKind.Signal) return "";

            machine.Wake(Vector3.zero, 11);
            AdvanceToWarning(machine, player);
            bool usesCover = machine.Kind == MachineKind.Signal;
            GameObject cover = null;
            if (usesCover)
            {
                cover = new GameObject("Signal beam obstruction");
                Vector3 midpoint = Vector3.Lerp(machine.Anchor, player + Vector3.up * .45f, .5f);
                Vector3 towardPlayer = Vector3.ProjectOnPlane(player - machine.transform.position, Vector3.up);
                cover.transform.SetPositionAndRotation(midpoint, Quaternion.LookRotation(towardPlayer));
                cover.AddComponent<BoxCollider>().size = new Vector3(4f, 4f, .16f);
            }
            else
                player += Vector3.right * 7f;

            try
            {
                Physics.SyncTransforms();
                int hits = 0;
                Action<int> onHit = _ => hits++;
                for (int frame = 0; frame < 180 && machine.Phase != MachinePhase.Recovering; frame++)
                    machine.TickMotion(Step, player, onHit);
                if (machine.Phase != MachinePhase.Recovering || hits != 0)
                    throw new InvalidOperationException(machine.DisplayName + $" counterplay phase={machine.Phase} hits={hits}");
            }
            finally
            {
                if (cover) Object.DestroyImmediate(cover);
            }
            return usesCover ? "COVER PASS" : "EVADE PASS";
        }

        static void CheckPooledReset(AlleyMachine machine, Vector3 player)
        {
            machine.Wake(Vector3.zero, 11);
            AdvanceToWarning(machine, player);
            if (!AnyAttackLineVisible(machine)) throw new InvalidOperationException(machine.DisplayName + " missing effect before retire");
            machine.React(false);
            machine.TickMotion(Step, player, null);
            machine.React(true);
            machine.Retire();

            var hitBox = machine.GetComponent<BoxCollider>();
            if (hitBox.enabled || !machine.IsRetiring || AnyAttackLineVisible(machine))
                throw new InvalidOperationException(machine.DisplayName + " retire state");
            machine.Wake(Vector3.zero, 11);
            if (machine.IsRetiring || !hitBox.enabled || machine.Phase != MachinePhase.Appearing || AnyAttackLineVisible(machine))
                throw new InvalidOperationException(machine.DisplayName + " pool reset");
        }

        static void AdvanceToWarning(AlleyMachine machine, Vector3 player)
        {
            for (int frame = 0; frame < 300 && machine.Phase != MachinePhase.Warning; frame++)
            {
                Physics.SyncTransforms();
                machine.TickMotion(Step, player, null);
            }
            if (machine.Phase != MachinePhase.Warning)
                throw new InvalidOperationException(machine.DisplayName + " could not start a new warning");
        }

        static LineRenderer[] AttackLines(AlleyMachine machine) => Array.FindAll(machine.GetComponentsInChildren<LineRenderer>(true),
            line => line.name.StartsWith("Attack ", StringComparison.Ordinal));

        static bool LineIsVisible(LineRenderer[] lines, string name) => Array.Exists(lines,
            line => line.name == name && line.enabled && line.gameObject.activeInHierarchy && line.positionCount > 1);

        static bool AnyAttackLineVisible(AlleyMachine machine) => Array.Exists(AttackLines(machine),
            line => line.enabled && line.gameObject.activeInHierarchy);

        static void CaptureAttack(Camera camera, GameObject actor, LineRenderer[] lines, Quaternion facing, string path)
        {
            Bounds bounds = BoundsOf(actor);
            foreach (var line in lines)
            {
                if (!line.enabled || !line.gameObject.activeInHierarchy) continue;
                for (int i = 0; i < line.positionCount; i++)
                {
                    Vector3 point = line.GetPosition(i);
                    bounds.Encapsulate(line.useWorldSpace ? point : line.transform.TransformPoint(point));
                }
            }

            Vector3 offset = facing * new Vector3(2.8f, 6.5f, 4.7f);
            camera.transform.SetPositionAndRotation(bounds.center + offset, Quaternion.LookRotation(-offset));
            float halfHeight = ProjectExtent(camera.transform.up, bounds.extents);
            float halfWidth = ProjectExtent(camera.transform.right, bounds.extents);
            camera.orthographicSize = Mathf.Max(1.5f, Mathf.Max(halfHeight, halfWidth / camera.aspect) * 1.12f);
            Render(camera, path, 960, 540);
        }

        static float ProjectExtent(Vector3 axis, Vector3 extents) =>
            Vector3.Dot(new Vector3(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z)), extents);
        static readonly Vector3[] AimViews = { new Vector3(0,.02f,1), new Vector3(1,.25f,-.4f),
            new Vector3(-1,-.18f,.7f), new Vector3(.2f,1,-.25f) };
        static int CheckAnchor(AlleyMachine machine)
        {
            var box=machine.GetComponent<BoxCollider>();
            Physics.SyncTransforms();
            foreach(var view in AimViews)
            {
                var origin=machine.Anchor+view.normalized*5f;
                var ray=new Ray(origin,(machine.Anchor-origin).normalized);
                if(!box.Raycast(ray,out _,5f)) throw new Exception(machine.DisplayName+" unpickable anchor in "+machine.Phase);
            }
            return AimViews.Length;
        }
        static Bounds BoundsOf(GameObject root)
        {
            var renderers=root.GetComponentsInChildren<MeshRenderer>();
            var b=renderers[0].bounds;
            foreach(var renderer in renderers)b.Encapsulate(renderer.bounds);
            return b;
        }
        static Color32[] Render(Camera camera,string path,int width=640,int height=360)
        {
            var rt=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var prior=RenderTexture.active;
            var pixels=new Texture2D(width,height,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=rt; camera.Render(); RenderTexture.active=rt;
                pixels.ReadPixels(new Rect(0,0,width,height),0,0);pixels.Apply();
                File.WriteAllBytes(path,pixels.EncodeToPNG()); return pixels.GetPixels32();
            }
            finally { camera.targetTexture=null; RenderTexture.active=prior;RenderTexture.ReleaseTemporary(rt);Object.DestroyImmediate(pixels); }
        }
    }
}
