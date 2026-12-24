using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ShotgunNeko.Contracts;
using ShotgunNeko.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ShotgunNeko.Night.Editor
{
    // Presentation and input regression checks. Progression below deliberately advances the clock
    // and places the player on pickups to reach UI states. It does not measure the difficulty.
    public static partial class CampaignPresentationChecks
    {
        const string Key="ShotgunNeko.CampaignPresentation";
        static IEnumerator run;
        static int frame=-1, count;
        static double timeout;
        static float oldVolume;
        static string folder;
        static CityWorld city;
        static AlleyPlayer player;
        static MarketDisplay display;
        static Canvas canvas;
        static bool? active;
        static readonly List<string> notes = new();

        [MenuItem("Shotgun Neko/Verification/Check campaign presentation")]
        public static void Run() => Launch(false);

        [MenuItem("Shotgun Neko/Verification/Check street tactics")]
        public static void RunTactics() => Launch(true);

        static void Launch(bool tactics)
        {
            EditorSceneManager.OpenScene(NightWebBuild.CampaignScene);
            SessionState.SetBool(Key,true);
            SessionState.SetBool(Key+".tactics",tactics);
            active=true;
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod] static void Register() => EditorApplication.update+=Tick;
        static void Tick()
        {
            if(!EditorApplication.isPlaying || Time.frameCount<5 || frame==Time.frameCount)return;
            active??=SessionState.GetBool(Key,false);
            if(active!=true)return;
            frame=Time.frameCount;
            try
            {
                if(run==null)
                {
                    oldVolume=AudioListener.volume;
                    AudioListener.volume=0f;
                    Time.captureDeltaTime=1f/60;
                    folder=Environment.GetEnvironmentVariable("NEKO_CAPTURE_DIR")??"Builds/Verification/Presentation";
                    Directory.CreateDirectory(folder);
                    city=Object.FindAnyObjectByType<CityWorld>();
                    player=(AlleyPlayer)city.Socket.Player;
                    display=Object.FindAnyObjectByType<MarketDisplay>();
                    canvas=display.GetComponentInChildren<Canvas>();
                    count=0;
                    notes.Clear();
                    timeout=EditorApplication.timeSinceStartup+160;
                    run=Environment.GetCommandLineArgs().Contains("-nekoBackyards") ? VerifyBackyards() :
                        Environment.GetCommandLineArgs().Contains("-nekoFlightLesson") ? VerifyOpening() :
                        SessionState.GetBool(Key+".tactics",false) ? VerifyTactics() : Verify();
                }
                if(EditorApplication.timeSinceStartup>timeout)throw new TimeoutException("Presentation timed out");
                if(!run.MoveNext())Finish(true);
            }
            catch(Exception e)
            {
                Debug.LogException(e);
                notes.Add("FAIL "+e);
                Finish(false);
            }
        }

        static void Finish(bool ok)
        {
            active=false;
            SessionState.SetBool(Key,false);
            run=null;
            Time.captureDeltaTime=0;
            AudioListener.volume=oldVolume;
            if(!string.IsNullOrEmpty(folder))File.WriteAllLines(Path.Combine(folder,"checks.txt"),notes);
            Debug.Log($"NEKO_PRESENTATION finished={ok} checks={count}");
            if (Application.isBatchMode)EditorApplication.Exit(ok?0:1);
            else EditorApplication.ExitPlaymode();
        }

        static void Check(bool success,string name)
        {
            if(!success)throw new InvalidOperationException(name);
            notes.Add("PASS "+name);
            count++;
        }

        static RectTransform Item(string name) =>
            display.GetComponentsInChildren<RectTransform>(true).First(ui=>ui.name==name);
        static string Read(string name)=>Item(name).GetComponent<Text>().text;
        static bool Soundtrack(string name, bool loop = true) => city.GetComponentsInChildren<AudioSource>()
            .Any(s => s.clip && s.clip.name == name && s.loop == loop && s.spatialBlend == 0f);
        static void Click(string name)
        {
            var target=Item(name).gameObject;
            Check(target.activeInHierarchy,"Active button "+name);
            var data=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left};
            ExecuteEvents.Execute(target,data,ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(target,data,ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(target,data,ExecuteEvents.pointerClickHandler);
        }

        static IEnumerator Verify()
        {
            Check(city.Flow.Current.Phase==RunPhase.Intro,"Start in Intro");
            Check(Item("Shotgun Neko").GetComponent<RawImage>().texture && Item("First leap").GetComponent<RawImage>().texture,"Key art loaded");
            Capture("title");
            var lesson=VerifyLesson(false);
            while(lesson.MoveNext())yield return lesson.Current;
            if(Environment.GetEnvironmentVariable("NEKO_ALBUM")=="1") CaptureCovers();
            Click("Stamp book");
            yield return null;
            Check(city.Flow.Current.Phase==RunPhase.Intro && Item("Cat passport").gameObject.activeInHierarchy &&
                Item("Stamp icon").GetComponent<RawImage>().texture,"A06 souvenir book from title is separate from play");
            if (Application.isBatchMode)
            {
                Check(Read("Book count")=="0 / 6","A06 batch starts with a clean book");
                Click("Dye 1");
                Check(Read("Scarf tip").Contains("1개 남") && Read("Dye 0 caption").Contains("착용 중"),
                    "A07 picking a locked accessory preserves the equipped colour");
            }
            Capture("book");
            Click("Close passport");
            Click("Title settings");
            yield return null;
            Check(Item("Settings").gameObject.activeInHierarchy && !Item("Show inventory").gameObject.activeInHierarchy &&
                city.Flow.Current.Phase==RunPhase.Intro, "The title opens settings without entering combat");
            Capture("settings");
            Click("Decrease 0");
            Click("Increase 1");
            Click("Decrease 2");
            Click("Decrease 3");
            Click("Decrease 3");
            Click("Decrease 4");
            Click("Decrease 5");
            Click("Decrease 6");
            Check(display.WorldTexture.height==360 && Mathf.Approximately(player.LookScale,1.1f) && player.InvertedLook &&
                  player.MotionScale==0f && Read("Value 4")=="90%" && Read("Value 5")=="60%" && Read("Value 6")=="끄기",
                  "Camera, audio and guidance controls respond");
            Click("Reset options");
            Click("Close settings");
            yield return null;
            Check(!Item("Pause menu").gameObject.activeSelf && display.WorldTexture.height==MarketDisplay.DefaultWorldHeight &&
                player.LookScale==1f && !player.InvertedLook && player.MotionScale==1f,"Reset controls without starting a run");
            Click("Read prologue");
            yield return null;
            Check(city.Flow.Current.Phase==RunPhase.Intro && Item("Comic frame").gameObject.activeInHierarchy,"Prologue keeps the city at rest");
            Check(Soundtrack("Dinner Bell", false), "Story theme starts on intentional input");
            var storyFont = Item("Story chapter").GetComponent<Text>().font;
            Check("‹›".All(c => storyFont.HasCharacter(c)) && Read("Earlier panel caption").Contains("‹")
                && Read("Later panel caption").Contains("›"), "A06 story navigation uses chevrons available in the web font");
            Capture("prologue");
            Click("Hold panel");
            var readAt=Time.unscaledTime;
            while(Time.unscaledTime<readAt+2.40f)yield return null;
            Check(Read("Story headline")=="텅 비었다." && Read("Hold panel caption").Contains("재생") &&
                Time.timeScale==1 && !AudioListener.pause,"A06 reading pauses the panel, not global time");
            Click("Later panel");
            // Editor batch rendering can run faster than the real story clock.
            readAt=Time.unscaledTime;
            while (Time.unscaledTime<readAt+.113f) yield return null;
            Check(Item("Market shutter 2").gameObject.activeInHierarchy && Read("Story headline").Contains("사람"),
                "A07 optional panel turn covers only the outgoing picture");
            Capture("shutters");
            while(Time.unscaledTime<readAt+.36f)yield return null;
            Check(!Item("Market shutter 2").gameObject.activeInHierarchy && Read("Story chapter").Contains("02"),
                "A07 shutters retire completely");
            Capture("read-2");
            Click("Later panel");
            readAt=Time.unscaledTime;
            while(Time.unscaledTime<readAt+.36f)yield return null;
            Check(Read("Later panel caption").Contains("처음"),"A06 last panel offers a loop");
            Capture("read-3");
            Click("Earlier panel");
            Click("Earlier panel");
            Check(Read("Story headline")=="텅 비었다." && city.Flow.Current.Phase==RunPhase.Intro,
                "A06 manual turns can replay the first panel");
            Click("Primary action");
            for (int i=0;i<7;i++)yield return null;
            Check(city.Flow.Current.Phase==RunPhase.Combat && !Item("Story controls").gameObject.activeSelf &&
                !Item("Market shutter 2").gameObject.activeSelf,"Start mid-prologue");
            Check(player.HasAimTarget && player.AimKind==TargetKind.Machine,"Opening view frames a valid machine");
            Check(city.GetComponentsInChildren<AudioSource>().Any(s=>s.loop && s.clip),"District ambience assigned");
            Check(Soundtrack("Lantern Sprint"),"First market music");
            Check(Read("Action key")=="Shift 꾹","The opening recommends a rope without blocking control");
            Capture("drone");
            var kerchief=player.GetComponentsInChildren<MeshFilter>().Single(m=>m.name=="Night market kerchief");
            var cloth=kerchief.sharedMesh;
            var resting=cloth.vertices;
            Check(cloth.vertexCount<=400 && kerchief.GetComponent<Collider>()==null && cloth.bounds.size.magnitude<1.2f,
                "A07 fitted costume uses a single small visual mesh");
            Click("Pause button");
            float frozen=city.Run.TimeRemaining;
            yield return null;
            Check(Item("First combo").gameObject.activeInHierarchy && Read("Guide goal").Contains("3점")
                && Read("No owned upgrades").Contains("캣닢"),"A06 campaign pause teaches the sequence before the first pick");
            Capture("pause-guide");
            lesson=VerifyLesson(true);
            while(lesson.MoveNext())yield return lesson.Current;
            Click("Show settings");
            Click("Increase 0");
            yield return null;
            Check(Time.timeScale==0f && AudioListener.pause && frozen==city.Run.TimeRemaining &&
                display.WorldTexture.height==720,"Changing resolution keeps the clock and sound paused");
            Capture("paused-settings");
            Check(resting.SequenceEqual(cloth.vertices),"A07 cloth freezes under pause");
            Click("Reset options");
            Click("Show inventory");
            Check(Item("Pause panel").gameObject.activeInHierarchy && Time.timeScale==0f,"Back to inventory without unpausing");
            Click("Resume game");
            yield return null;
            Check(!player.InputSuspended && Time.timeScale==1f && !AudioListener.pause,"Resume after settings");
            foreach(int h in new[]{360,540,720,MarketDisplay.DefaultWorldHeight})
            {
                Check(display.SetWorldHeight(h) && display.WorldTexture.height==h &&
                    display.WorldTexture.width==h*16/9 && Camera.main.targetTexture==display.WorldTexture,
                    "Change world texture in place "+h);
                yield return null;
                int aa=display.WorldTexture.antiAliasing;
                Check(Camera.main.allowMSAA==(aa>1) && (h>360 || aa==1) &&
                    display.WorldTexture.filterMode==(h>=540 ? FilterMode.Bilinear : FilterMode.Point),
                    $"A08 width {display.WorldTexture.width} resolved with {aa} sample(s)");
                Capture("view-"+h);
            }
            Check(!display.SetWorldHeight(0) && display.WorldTexture.height==MarketDisplay.DefaultWorldHeight,
                "Reject invalid height without destroying the working texture");
            player.ExternalInput=true;
            int kickTicks = 0;
            for (int i=0;i<130 && city.Enemies.Kills==0;i++)
            {
                if (player.Kicking) kickTicks++;
                player.SetInput(Vector2.zero,i==22,true,false);
                if (i==22)
                {
                    Check(Read("Action key")=="Space" && Read("Action hint").Contains("발차기"),"A real rope connection teaches the spring");
                    Capture("line");
                }
                if (kickTicks==7)Capture("tuck");
                if (kickTicks==17)Capture("kick");
                yield return null;
            }
            player.SetInput(Vector2.zero,false,false,false);
            Check(city.Enemies.Kills==1 && player.ComboPoints==2,"Hold rope through first execution");
            Capture("executed");
            Check(resting.Zip(cloth.vertices,(a,b)=>(a-b).magnitude).Max()>.05f &&
                cloth.vertices.All(p=>p.sqrMagnitude<.33f),"A07 cloth swings during the kick and stays on the rig");
            for(int i=0;i<11;i++)
            {
                if(i==5) Capture("kick-impact");
                yield return null;
            }
            Check(!player.Grounded && player.Velocity.y>3f && player.AirShotWindow>0f && player.SpringRemaining==0f,
                "A press on the way in springs off the confirmed drone once");
            Capture("spring");
            Check(city.Run.TryGetPracticeTargetPoint(out var second) && city.Enemies.LiveCount == 1,
                "Confirmed opening kick offers one follow-up in the next open lane");
            Check(Read("Action key")=="좌클릭","The spring teaches its one-shot refund");
            for (int i=0; i<15; i++) yield return null;
            Capture("vault");
            Check(city.Run.TryGetPracticeTargetPoint(out var lifted) && lifted.y>second.y+.35f,
                "B04 second training drone lifts into the same open lane during the spring");
            player.AimAt(lifted);
            int refunds=0;
            void Tally(string key) { if (key=="AirRefund") refunds++; }
            player.Feedback+=Tally;
            player.SetInput(Vector2.zero,false,false,true);
            yield return null;
            player.Feedback-=Tally;
            Check(player.GoldenShellReady && player.Ammo==2 && refunds==1 && city.Enemies.Kills==2,
                "A real airborne follow-up confirms a refund, a kill and a golden shell");
            Check(player.AirChain==2 && player.BestAirChain==2 && Read("Air total").Contains("2연계") &&
                player.RopeCooldownRemaining==0,"A02 confirmed opening follow-up resets the rope and counts two air actions");
            Check(Read("Action key")=="황금탄","Ready feedback follows the actual third combo point");
            Capture("air-gold");
            for(int i=0;i<4;i++)yield return null;
            Capture("air-sparks");
            player.TakeDamage(player.Health);
            float receiptReady=Time.unscaledTime+.9f;
            while(Time.unscaledTime<receiptReady)yield return null;
            Click("View stamps");
            yield return null;
            Check(Read("Seal 0")!="도전 중" && (!Application.isBatchMode ||
                Read("Book count")=="1 / 6" && Read("Seal 0")=="새 도장!" && Read("Seal 1")=="도전 중"),
                "A06 a kick earns one stamp on defeat, a two-chain does not earn three");
            Click("Dye 1");
            Check(Read("Dye 1 caption").Contains("착용 중"),"A07 first stamp unlocks mint");
            Capture("book-first");
            Click("Close passport");
            Click("Primary action");
            for(int i=0;i<5;i++)yield return null;
            var dyed=kerchief.GetComponent<MeshRenderer>().sharedMaterial.mainTexture as Texture2D;
            Check(dyed && dyed.GetPixel(1,0).g>dyed.GetPixel(1,0).r && player.Ammo==2 && player.Health==player.MaxHealth,
                "A07 wearing mint changes the live fabric palette without changing the starting loadout");
            Capture("wear");
            Check(player.BestAirChain==0 && player.AirChain==0 && !Item("Air chain").gameObject.activeInHierarchy,
                "A06 retry clears both the air tally and its ribbon");
            Check(city.Run.TryGetPracticeTargetPoint(out var initial),"Retry re-arms the exercise");
            player.AimAt(initial);
            for(int i=0;i<135 && city.Enemies.Kills==0;i++)
            {
                player.SetInput(Vector2.zero,false,true,false);
                yield return null;
            }
            player.SetInput(Vector2.zero,false,false,false);
            for(int i=0;i<375 && city.Run.OpeningPractice;i++)yield return null;
            Check(!city.Run.OpeningPractice && player.ComboPoints==2 && player.ComboTimeFraction>.95f,"Opening combo survives the safe period");
            int id=city.Enemies.SpawnNormalAt(player.Position+Vector3.forward*3.5f);
            if(city.Registry.TryGetRopeTarget(id,out var victim))
            {
                player.AimAt(victim.Anchor);
                player.SetInput(Vector2.zero,false,false,true);
                yield return null;
                Check(player.GoldenShellReady,"Follow-up earns the golden round");
                Capture("ready");
                for(int i=0;i<64;i++)yield return null;
                player.SetInput(Vector2.zero,false,false,true);
                yield return null;
                Check(!player.GoldenShellReady,"Golden round was actually fired");
                Capture("gold");
            }
            else throw new InvalidOperationException("Missing follow-up");
            player.TakeDamage(player.Health);
            float end=Time.unscaledTime+1;
            while(Time.unscaledTime<end)yield return null;
            Check(city.Run.Current.Phase==RunPhase.GameOver && Read("First district best").Contains("1발"),"Failure records first-stage gold");
            Check(Soundtrack("One More Paw", false), "Defeat sting ends without looping");
            Capture("defeat");
            Click("Learn again");
            yield return null;
            Check(Read("Try controls caption").Contains("다시 도전") && city.Run.Current.Phase==RunPhase.GameOver,
                "A06 a failed run can review the sequence without losing the receipt");
            Capture("review-after-fall");
            Click("Close lesson");
            yield return null;
            Check(Read("First district best").Contains("1발") && Item("View stamps").gameObject.activeInHierarchy,
                "A06 a cancelled review keeps this same run");
            Click("View postcard");
            yield return null;
            Check(Read("Postcard value 0")=="1발" && Read("Run outcome").Contains("수색 중단") &&
                Read("Destination").Contains("지도 01") && Item("Run illustration").GetComponent<RawImage>().texture,
                "A06 campaign postcard uses the latest run and the active map");
            Capture("postcard");
            var print=display.CapturePostcard();
            Check(print!=null && print.Length>40000,"A06 create a nonempty postcard without the controls");
            File.WriteAllBytes(Path.Combine(folder,"postcard-file.png"),print);
            Click("Close postcard");
            Check(display.CapturePostcard()==null && city.Run.Current.Phase==RunPhase.GameOver && !Item("Postcard").gameObject.activeSelf &&
                !Item("Run illustration").GetComponent<RawImage>().texture,"A06 closing the postcard releases its picture and leaves the receipt alone");
            Click("View stamps");
            Check(Read("Seal 0")=="획득" && (!Application.isBatchMode || Read("Book count")=="1 / 6"),
                "A06 repeating a kick cannot pay twice");
            Click("Dye 0");
            Click("Close passport");
            Click("Primary action");
            yield return null;
            Check(player.Ammo==2 && player.Health==player.MaxHealth,"Restart restores ammo and health");
            for (int wave=1;wave<=city.Run.FinalStage;wave++)
            {
                Check(city.Run.Current.Stage==wave,"Entered district "+wave);
                Check(Soundtrack(wave is 2 or 4 ? "Canal Cats" : "Lantern Sprint"), "District music " + wave);
                for(int i=0;i<15;i++)yield return null;
                Capture("district-"+wave);
                if(Environment.GetEnvironmentVariable("NEKO_ALBUM")=="1")CaptureRoofline(wave);
                var catchIt = VerifyCatch(wave);
                while(catchIt.MoveNext()) yield return catchIt.Current;
                player.AimAt(player.Position+Vector3.forward*8+Vector3.up*3);
                yield return null;
                if(wave==1 || wave==3) Capture("sky-"+wave);
                city.Run.Tick(city.Run.BossStartSeconds-(city.Run.WaveDuration-city.Run.TimeRemaining)+.04f,Time.time);
                for(int i=0;i<5;i++)yield return null;
                int boss=city.Enemies.StageBossId;
                Check(Soundtrack("Shutter Chase"), "Boss music " + wave);
                Check(city.Registry.TryGetRopeTarget(boss,out var champion),"Visible boss registered "+wave);
                player.AimAt(champion.Anchor);
                yield return null;
                if(wave==1 || wave==5) Capture("boss-"+wave);
                bool final = wave == city.Run.FinalStage;
                if (!final) city.Run.Tick(city.Run.TimeRemaining+.02f,Time.time);
                else Check(city.Rewards.TryGetCatnipPosition(true,out _) && city.Run.TimeRemaining > 42f,
                    "The last golden leaf arrives with the compactor");
                for(int slot=0;slot<2;slot++)
                {
                    if(city.Run.Current.Offer==null)
                    {
                        Check(city.Rewards.TryGetCatnipPosition(slot==1,out var reward),"Reward "+wave+" / "+slot);
                        player.MoveToSpawn(new Pose(reward-Vector3.up*.5f,Quaternion.identity));
                        yield return null;
                    }
                    var offer=city.Run.Current.Offer;
                    Check(offer!=null && offer.Options.Count==3,"Three choices "+wave+" / "+slot);
                    if(wave==1 || wave==5) Capture($"cards-{wave}-{slot}");
                    Click("Upgrade card "+(1+(wave+slot)%3));
                    Check(!city.Flow.TryChooseUpgrade(offer.Id,0),"No double choice "+wave+" / "+slot);
                    yield return null;
                }
                if (final)
                {
                    Check(city.Run.Current.Phase==RunPhase.Combat && city.Run.CatnipRewardsChosen==2 &&
                        city.Registry.IsLive(boss) && city.Run.TimeRemaining > 42f,"The tenth card is usable in the final fight");
                    Capture("last-stand");
                    city.Run.Tick(city.Run.TimeRemaining+.02f,Time.time);
                }
                Check(!city.Registry.TryGetRopeTarget(boss,out _),"Stale target rejected "+wave);
                if(wave==4)
                {
                    Click("Pause button");
                    yield return null;
                    Check(!Item("First combo").gameObject.activeInHierarchy,"A06 inventory replaces the guide after a pick");
                    Capture("pause");
                    Click("Resume game");
                }
            }
            Check(city.Flow.Current.Phase==RunPhase.Cleared && city.Run.CatnipForRescue==0,"Survive after ten upgrades to see Cleared");
            Check(Soundtrack("Dinner Bell", false), "Reunion music");
            Click("Earlier panel");
            Check(Read("Story chapter").Contains("03") && !Item("Next map").gameObject.activeInHierarchy,
                "A06 epilogue can be read in either direction without triggering a restart");
            Click("Later panel");
            Click("Hold panel");
            // Exercise a two-digit run, as in the complete browser replay.
            var chain = typeof(AlleyPlayer).GetProperty(nameof(AlleyPlayer.BestAirChain));
            int savedChain = player.BestAirChain;
            chain.SetValue(player,12);
            string previous="";
            for (int i=0;i<4;i++)
            {
                while(Read("Story headline")==previous)yield return null;
                previous=Read("Story headline");
                readAt=Time.unscaledTime;
                while(Time.unscaledTime<readAt+.36f)yield return null;
                Capture("end-"+i);
            }
            Check(Read("Story headline").Contains("성공") && Read("First district best").Contains("0발")
                && !Item("Story controls").gameObject.activeSelf,"Closing panels reach reset journal");
            Check(city.FishCaught==4 && Read("Scene").Contains("물고기 4마리") &&
                !Read("Story chapter").Contains("물고기"),"A06 sign count leaves room for the boss stamps");
            var heading = Item("Story chapter").GetComponent<Text>();
            var stamps = Item("Boss stamps");
            float gap = heading.rectTransform.InverseTransformPoint(stamps.TransformPoint(stamps.rect.min)).x
                - heading.rectTransform.rect.xMin;
            Check(heading.text.Contains("12연계") && heading.preferredWidth + 12 <= gap,
                "A06 two-digit air record clears the first boss stamp by at least 12 pixels");
            chain.SetValue(player,savedChain);
            Click("View stamps");
            Check(Read("Seal 4")!="도전 중" && Read("Seal 5")!="도전 중",
                "A06 confirm all four signs and the rescue on the same receipt");
            Click("Dye 2");
            Check(Read("Dye 2 caption").Contains("착용 중"),"A07 three stamps unlock grape");
            Capture("book-fish");
            Click("Dye 0");
            Click("Close passport");
            Click("Primary action");
            yield return null;
            Check(city.Run.Current.Stage==1 && city.Flow.Current.Phase==RunPhase.Combat && player.ComboPoints==0,"Second run starts cleanly");
            Check(city.FishCaught==0 && !city.TryGetFishSign(out _),"B06 a fresh run retires every fish and receipt");
            VerifyDelivery();
            var tests = VerifyMedal(false);
            while(tests.MoveNext()) yield return tests.Current;
            tests = VerifyMedal(true);
            while(tests.MoveNext()) yield return tests.Current;
            tests = VerifySprint();
            while(tests.MoveNext()) yield return tests.Current;
            tests = VerifyRoutes();
            while(tests.MoveNext()) yield return tests.Current;
            tests = VerifyLastStamps();
            while(tests.MoveNext()) yield return tests.Current;
        }

        static void VerifyDelivery()
        {
            // Leave the player at the spawn, skip combat and test both reward orders.
            // No teleports or direct writes to the pickup objects during this pass.
            int cleared = 0;
            void CountEnding(RunState state) { if (state.Phase == RunPhase.Cleared) cleared++; }
            city.Run.Changed += CountEnding;
            try
            {
                for (int stage = 1; stage < city.Run.FinalStage; stage++)
                {
                    city.Run.Tick(city.Run.TimeRemaining + .01f, Time.time);
                    Check(city.Rewards.CatnipCount == 2 && city.Enemies.LiveCount == 0, "Both leaves wait after survival " + stage);
                    for (int leaf = 0; leaf < 2; leaf++)
                    {
                        for (int frame = 0; frame < 190 && city.Run.Current.Offer == null; frame++)
                            city.Run.Tick(1f/60f, Time.time + frame/60f);
                        var offer = city.Run.Current.Offer;
                        Check(offer != null && city.Rewards.CatnipCount == 1 - leaf &&
                              city.Run.TryChooseUpgrade(offer.Id, 1) && !city.Run.TryChooseUpgrade(offer.Id, 2),
                            $"Leaf {leaf+1} reaches an idle cat exactly once in {stage}");
                    }
                }
                city.Run.Tick(city.Run.BossStartSeconds + .01f, Time.time);
                Check(city.Run.LastStand && city.Rewards.CatnipCount == 2, "Both final leaves can wait during the last fight");
                city.Run.Tick(city.Run.TimeRemaining + .01f, Time.time);
                city.Run.Tick(30f, Time.time);
                Check(cleared == 1 && city.Run.CatnipForRescue == 2 && city.Rewards.CatnipCount == 0 &&
                    city.Run.Current.Phase == RunPhase.Cleared && city.Run.Current.Offer == null,
                    "A long final frame folds uncollected leaves into one ending without offering a useless upgrade");
            }
            finally { city.Run.Changed -= CountEnding; }
        }

        // Batch mode has no Game View to capture. Render the same overlay into a temporary
        // camera at the reference size and restore all layers before returning to play.
        static void Capture(string name, int width=960, int height=540, bool jpeg=false)
        {
            if (Environment.GetEnvironmentVariable("NEKO_ALBUM")=="1" && name is "drone" or "spring" or "kick" or "line")
                CaptureCast(name);
            var ct=canvas.transform;
            var children=ct.GetComponentsInChildren<Transform>(true);
            var layers=children.Select(t=>t.gameObject.layer).ToArray();
            var oldMode=canvas.renderMode;
            var oldCamera=canvas.worldCamera;
            var oldTarget=RenderTexture.active;
            var oldDistance=canvas.planeDistance;
            var oldScale=canvas.scaleFactor;
            var cam=new GameObject("Presentation camera").AddComponent<Camera>();
            cam.enabled=false;
            cam.clearFlags=CameraClearFlags.SolidColor;
            cam.backgroundColor=Color.black;
            cam.cullingMask=1<<5;
            cam.orthographic=true;
            cam.orthographicSize=height*.5f;
            cam.allowMSAA=false;
            cam.allowHDR=false;
            var texture=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var screen=new Texture2D(width,height,TextureFormat.RGB24,false);
            try
            {
                foreach(var child in children)child.gameObject.layer=5;
                cam.targetTexture=texture;
                canvas.renderMode=RenderMode.ScreenSpaceCamera;
                canvas.planeDistance=2;
                canvas.worldCamera=cam;
                canvas.scaleFactor=1;
                Canvas.ForceUpdateCanvases();
                cam.Render();
                RenderTexture.active=texture;
                screen.ReadPixels(new Rect(0,0,width,height),0,0);
                screen.Apply();
                File.WriteAllBytes(Path.Combine(folder,name+(jpeg ? ".jpg" : ".png")),jpeg ? screen.EncodeToJPG(97) : screen.EncodeToPNG());
            }
            finally
            {
                for (int i=0;i<children.Length;i++)if(children[i])children[i].gameObject.layer=layers[i];
                canvas.renderMode=oldMode;
                canvas.worldCamera=oldCamera;
                canvas.planeDistance=oldDistance;
                canvas.scaleFactor=oldScale;
                cam.targetTexture=null;
                RenderTexture.active=oldTarget;
                RenderTexture.ReleaseTemporary(texture);
                Object.DestroyImmediate(screen);
                Object.DestroyImmediate(cam.gameObject);
            }
        }
    }
}
