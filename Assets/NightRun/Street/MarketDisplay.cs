using System;
using System.Collections.Generic;
using ShotgunNeko.Contracts;
using ShotgunNeko.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    // The camera renders only the street to the low resolution texture. The overlay stays native.
    [DefaultExecutionOrder(100)]
    public sealed partial class MarketDisplay : MonoBehaviour
    {
        static readonly Vector2 ReferenceResolution = new(960f, 540f);
        public const int DefaultWorldHeight = 540;
        RawImage streetScreen;
        const float CardWidth = 296f, CardGap = 12f;

        [SerializeField] NightArena arena;
        [SerializeField] CityWorld city;
        [SerializeField] Sprite[] upgradeIcons;
        readonly List<AlleyMachine> presentedMachines = new();
        IRunFlow flow;
        AlleyPlayer player;
        Camera worldCamera;
        bool MenuOpen => paused || (arena && arena.MenuOpen);
        readonly Color ink = new(.055f,.085f,.093f,.94f),
            mint = new(.57f,.89f,.78f);
        readonly Key[] numberKeys = {Key.Digit1,Key.Digit2,Key.Digit3,Key.Digit4,Key.Digit5,
            Key.Digit6,Key.Digit7,Key.Digit8,Key.Digit9,Key.Digit0};
        static readonly Key[] PadKeys = {Key.Numpad1,Key.Numpad2,Key.Numpad3};
        int heldAtOffer, offerFrame;
        Font font;
        RectTransform viewport, combat, modal;
        RectTransform aimHud;
        Text stage, score, vitals, ammo, reload, reloadKey, tip, title, subtitle, instructions, ropeCooldown;
        Text midRewardMarker, completionRewardMarker, treatMarker;
        int treatDistance=-1;
        Text[] rewardPins;
        Image hpFill, banner;
        RectTransform comboHud, comboTimerTrack, comboTimer;
        Text comboLabel;
        readonly Image[] comboPips = new Image[3];
        static readonly Color GoldenShellColor = new Color32(255, 217, 90, 255);
        static readonly Color UnlitComboColor = new Color32(107, 115, 111, 255);
        float comboPulseAt = float.NegativeInfinity;
        EnemyEdgeIndicators enemyEdges;
        MachineCombatHud machineHud;
        RectTransform healthPanel, ammoPanel, districtPanel, impactWindow;
        Text recoveryLabel;
        RawImage illustration;
        CanvasGroup modalGroup;
        RectTransform rosterGrid,actionBox;
        RectTransform pauseMenu;
        Text noOwnedUpgrades;
        MarketChoice primary;
        readonly UpgradeCard[] upgradeCards = new UpgradeCard[UpgradeOffer.ChoiceCount];
        static readonly UpgradeKind[] upgradeKinds = (UpgradeKind[])Enum.GetValues(typeof(UpgradeKind));
        readonly OwnedUpgrade[] ownedUpgrades = new OwnedUpgrade[upgradeKinds.Length];
        float toastUntil, phaseStart, reloadHintSince, shotImpactUntil;
        int lastHp = -1, lastAmmo = -1, lastProgress = -1, lastRewardCount = -1;
        int lastRopeCooldownTenth;
        int midRewardDistance = -1, completionRewardDistance = -1;
        bool lastReload, endingCanPlayed, shotKilled;
        bool paused, previousAudioPause, escapeWasDown;
#if !UNITY_EDITOR
        bool hadPointerLock;
#endif
        float previousTimeScale;
        RenderTexture texture;
        RunPhase displayed;
        public RenderTexture WorldTexture => texture;

        struct UpgradeCard
        {
            public RectTransform panel;
            public Image icon, trim, number;
            public Text name, detail, family, note;
            public MarketChoice button;
        }

        struct OwnedUpgrade
        {
            public RectTransform hud, row, icon;
            public Text count, name, detail;
        }

        RectTransform Rect(string name, Transform parent, Vector2 low, Vector2 high, Vector2 a, Vector2 b)
        {
            var rect = new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent,false); rect.anchorMin = low; rect.anchorMax = high;
            rect.offsetMin = a; rect.offsetMax = b;
            return rect;
        }
        static readonly Vector2 BL = Vector2.zero, TR = Vector2.one, TL = Vector2.up, BR = Vector2.right, MID = Vector2.one*.5f;
        RectTransform Panel(string name,Transform parent,Vector2 anchor,float x,float y,float w,float h,Color color)
        {
            var rt = Rect(name,parent,anchor,anchor,new(x,y),new(x+w,y+h));
            var im = rt.gameObject.AddComponent<Image>(); im.color=color; im.raycastTarget=false;
            return rt;
        }
        Text Label(string name, Transform parent,Vector2 a,float x,float y,float w,float h,string value,int size,
            TextAnchor align=TextAnchor.MiddleLeft,bool bold=false)
        {
            var rt=Rect(name,parent,a,a,new(x,y),new(x+w,y+h));
            var t=rt.gameObject.AddComponent<Text>(); t.font=font; t.text=value; t.fontSize=size;
            // Synthesized bold closes the small counters of Korean glyphs at a native 640-pixel viewport.
            t.fontStyle=bold && size>=24?FontStyle.Bold:FontStyle.Normal; t.color=Color.white; t.alignment=align;
            t.raycastTarget=false; t.horizontalOverflow=HorizontalWrapMode.Overflow; t.verticalOverflow=VerticalWrapMode.Overflow;
            return t;
        }
        void Awake()
        {
            flow = arena ? arena : city.Flow;
            player = arena ? arena.Player : (AlleyPlayer)city.Socket.Player;
            worldCamera = arena ? arena.WorldCamera : ((AlleyPlayerSocket)city.Socket).WorldCamera;
            font=Resources.Load<Font>("Market Gothic");
            if(!font) font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var canvas = new GameObject("Screen",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler)).GetComponent<Canvas>();
            canvas.transform.SetParent(transform,false); canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder=20;canvas.pixelPerfect=true;
            canvas.gameObject.AddComponent<GraphicRaycaster>();
#if UNITY_EDITOR
            // The world camera targets a texture, so the editor Game view needs a display camera under the overlay.
            var gameViewCamera = new GameObject("Game view output", typeof(Camera)).GetComponent<Camera>();
            gameViewCamera.transform.SetParent(transform, false);
            gameViewCamera.targetDisplay = canvas.targetDisplay;
            gameViewCamera.depth = worldCamera.depth + 1f;
            gameViewCamera.cullingMask = 0;
            gameViewCamera.clearFlags = CameraClearFlags.SolidColor;
            gameViewCamera.backgroundColor = Color.black;
            gameViewCamera.allowHDR = gameViewCamera.allowMSAA = gameViewCamera.useOcclusionCulling = false;
#endif
            if(!EventSystem.current)
            {
                var events=new GameObject("Market UI input",typeof(EventSystem),typeof(InputSystemUIInputModule));
                events.transform.SetParent(transform,false);
            }
            var scale=canvas.GetComponent<CanvasScaler>(); scale.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scale.referenceResolution=ReferenceResolution; scale.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            var background = Rect("Letterbox", canvas.transform, BL, TR, BL, BL).gameObject.AddComponent<Image>();
            background.color = Color.black;
            background.raycastTarget = false;
            Vector2 halfFrame = ReferenceResolution * .5f;
            viewport = Rect("16 by 9", canvas.transform, MID, MID, -halfFrame, halfFrame);
            streetScreen=Rect("Point enlarged street",viewport,BL,TR,BL,BL).gameObject.AddComponent<RawImage>();
            streetScreen.raycastTarget=false;
            preferences = MarketPreferences.Load();
            ApplyOptions();
            combat=Rect("Combat instruments",viewport,BL,TR,BL,BL);
            BuildGuidance();
            if (city) { BuildBossHud(); BuildWarningHud(); }
            var robotOverlay = Rect("Robot combat feedback", combat, BL, TR, BL, BL);
            robotOverlay.gameObject.AddComponent<RectMask2D>();
            machineHud = robotOverlay.gameObject.AddComponent<MachineCombatHud>();
            machineHud.Initialize(font);
            enemyEdges=Rect("Off-screen enemy indicators",combat,BL,TR,BL,BL).gameObject.AddComponent<EnemyEdgeIndicators>();
            enemyEdges.raycastTarget=false;
            float districtWidth = arena ? 150 : 232;
            districtPanel=Panel("District ticket",combat,TL,18,-64,districtWidth,47,ink);
            stage=Label("District",districtPanel,BL,12,22,districtWidth-24,20,"",17);
            score=Label("Wave",districtPanel,BL,12,3,districtWidth-24,17,"",14);

            healthPanel=Rect("Player health",combat,BL,BL,new(18,16),new(174,66));
            Rect("Heart",healthPanel,BL,BL,new(12,19),new(34,42)).gameObject.AddComponent<MarketHudGlyph>().raycastTarget=false;
            var healthLabel=Label("Health label",healthPanel,BL,43,19,35,22,"체력",14);
            vitals=Label("Health count",healthPanel,BL,78,18,66,26,"10 / 10",19,TextAnchor.MiddleRight);
            Panel("HP track",healthPanel,BL,12,8,132,5,new Color32(73,33,39,255));
            hpFill=Panel("HP",healthPanel,BL,12,8,132,5,new Color32(235,63,70,255)).GetComponent<Image>();
            if(city)
            {
                impactWindow=Panel("Contact protection",healthPanel,BL,12,1,132,4,mint);
                impactWindow.pivot=new Vector2(0f,.5f);
                impactWindow.anchoredPosition=new Vector2(12,3);
                impactWindow.gameObject.SetActive(false);
                recoveryLabel=Label("Protection text",healthPanel,BL,13,45,133,18,"잠시 무적",14);
                recoveryLabel.color=mint;
                var contrast = recoveryLabel.gameObject.AddComponent<Outline>();
                contrast.effectColor=new Color32(7,19,28,246);
                contrast.effectDistance=new Vector2(1,-1);
                recoveryLabel.enabled=false;
            }
            ammoPanel=Rect("Shotgun shells",combat,BR,BR,new(-117,16),new(-18,66));
            var shell=Rect("Shell icon",ammoPanel,BL,BL,new(3,6),new(41,45)).gameObject.AddComponent<MarketHudGlyph>();
            shell.UseCartridge();
            shell.raycastTarget=false;
            BuildPowerMeter();
            ammo=Label("Loaded shells",ammoPanel,BL,45,8,41,34,"2",30,TextAnchor.MiddleRight,true);
            reload=Label("Reload status",ammoPanel,BL,36,2,50,13,"재장전 중",10,TextAnchor.MiddleRight);
            reload.enabled=false;
            reloadKey=Label("Pending auto reload",ammoPanel,BL,-10,51,67,19,"자동 장전",14,TextAnchor.MiddleCenter);
            reloadKey.enabled=false;
            foreach(var label in new[]{healthLabel,vitals,ammo,reload,reloadKey})
            {
                var shadow=label.gameObject.AddComponent<Shadow>();
                shadow.effectColor=new Color(0,0,0,.85f);
                shadow.effectDistance=new(1,-1);
            }
            BuildComboHud();
            tip=Label("Context",combat,BL,180,40,600,23,"",16,TextAnchor.MiddleCenter);
            var messageOutline=tip.gameObject.AddComponent<Outline>();
            messageOutline.effectDistance=new(1,-1);
            messageOutline.effectColor=new Color(0,0,0,.9f);
            if (city)
            {
                treatMarker = BuildWorldMarker("Nearest snack", new Color32(107,246,236,255));
                midRewardMarker = BuildWorldMarker("Mid catnip behind wall", new Color32(133, 247, 126, 255));
                completionRewardMarker = BuildWorldMarker("Completion catnip behind wall", new Color32(255, 220, 122, 255));
                rewardPins=new[] {midRewardMarker,completionRewardMarker};
            }
            aimHud=Rect("Aim feedback",combat,MID,MID,BL,BL);
            reticle=Rect("Reticle",aimHud,MID,MID,new(-28,-28),new(28,28)).gameObject.AddComponent<HuntReticle>();
            reticle.raycastTarget=false;
            ropeCooldown=Label("Rope cooldown",aimHud,MID,19,-10,46,20,"",14);
            ropeCooldown.gameObject.AddComponent<Outline>().effectDistance=new(1,-1);
            ropeCooldown.enabled=false;
            modal=Rect("Story and selection",viewport,BL,TR,BL,BL);
            modalGroup=modal.gameObject.AddComponent<CanvasGroup>();
            banner=modal.gameObject.AddComponent<Image>(); banner.color=new Color(.025f,.052f,.06f,.92f); banner.raycastTarget=false;
            illustration=Rect("Story frame",modal,MID,MID,new(-345,-156),new(-33,156)).gameObject.AddComponent<RawImage>();
            if(arena) illustration.texture = Supper;
            illustration.raycastTarget=false;
            title=Label("Chapter",modal,MID,-390,-159,780,36,"",30,TextAnchor.MiddleCenter,true);
            subtitle=Label("Caption",modal,MID,-446,-189,892,26,"",16,TextAnchor.MiddleCenter);
            actionBox=Panel("Primary action",modal,MID,-146,-79,292,37,new Color(.14f,.21f,.20f));
            actionBox.GetComponent<Image>().raycastTarget=true;
            primary=actionBox.gameObject.AddComponent<MarketChoice>();
            instructions=Label("Action",actionBox,MID,-145,-15,290,30,"",16,TextAnchor.MiddleCenter,true);
            for (int i=0; i<upgradeCards.Length; i++) upgradeCards[i]=BuildCard(i);
            rosterGrid=Rect("Machine buttons",modal,MID,MID,new(-318,-104),new(318,92));
            for(int i=0;arena && i<arena.SpeciesCount;i++)
            {
                int species=i;
                var key=Panel(arena.SpeciesName(i),rosterGrid,TL,i%2*318,-(i/2+1)*36,307,30,new Color(.13f,.20f,.20f));
                key.GetComponent<Image>().raycastTarget=true;
                Label("Key",key,BL,9,2,29,25,((i+1)%10).ToString(),17,TextAnchor.MiddleCenter,true);
                Label("Machine",key,BL,45,2,245,25,arena.SpeciesName(i),17);
                key.gameObject.AddComponent<MarketChoice>().Bind(()=>Select(species));
            }
            if (city) BuildMarketBadges();
            BuildOwnedUpgrades();
            if (city)
            {
                BuildStory();
                BuildSprint();
                BuildExchange();
                BuildPassport();
                BuildLesson();
                BuildPostcard();
            }
            flow.Changed+=DrawPhase;
            if(arena) arena.Notice+=Toast;
            else city.Run.Notice+=Toast;
            player.Feedback+=DrawUpgradeFeedback;
            DrawPhase(flow.Current);
        }
        void Start()
        {
            DrawPhase(flow.Current);
            NightPointer.MarkMenu();
            if (city) StartCoroutine(PrefetchBooks());
        }
        void OnDisable()
        {
            CloseLesson();
            SaveOptions();
            if (paused) SetPaused(false);
        }
#if !UNITY_EDITOR
        void OnApplicationFocus(bool focus)
        {
            if (!focus && player && !player.ExternalInput && displayed == RunPhase.Combat && !MenuOpen)
                SetPaused(true);
        }
#endif
        public bool SetWorldHeight(int height)
        {
            if (height is not (360 or 540 or 720) || !streetScreen || !worldCamera) return false;
            if (texture && texture.height==height) return true;
            int width=height*16/9;
            // Resolve only the edges of the 3D scene. The HUD and illustrated
            // panels are composed separately and keep their native sampling.
            var descriptor = new RenderTextureDescriptor(width,height,RenderTextureFormat.ARGB32,24)
            {
                msaaSamples = city && height>=540 ? 4 : 1
            };
            descriptor.msaaSamples = Mathf.Max(1,SystemInfo.GetRenderTextureSupportedMSAASampleCount(descriptor));
            var next=new RenderTexture(descriptor)
            {
                name=$"Market world {width}x{height}",
                // Smooth fractional scaling, e.g. 960x540 displayed inside a 1280x720 iframe.
                filterMode=city && height>=540 ? FilterMode.Bilinear : FilterMode.Point
            };
            if(!next.Create())
            {
                next.antiAliasing=1;
                if(!next.Create()) { Destroy(next); return false; }
            }
            worldCamera.allowMSAA=next.antiAliasing>1;
            var old=texture;
            texture=next;
            worldCamera.targetTexture=texture;
            worldCamera.aspect=16f/9f;
            streetScreen.texture=texture;
            if(old) { old.Release(); Destroy(old); }
            return true;
        }

        void OnDestroy()
        {
            journal?.Dispose();
            if (marketBadges!=null)
                foreach (var icon in marketBadges) if (icon) Destroy(icon);
            if (menuTexture) Destroy(menuTexture);
            foreach (var book in books) if (book) Destroy(book);
            if(flow!=null) flow.Changed-=DrawPhase;
            if(arena) arena.Notice-=Toast;
            else if(city && city.Run!=null) city.Run.Notice-=Toast;
            if(player) player.Feedback-=DrawUpgradeFeedback;
            if(texture) { if(worldCamera) worldCamera.targetTexture=null; texture.Release(); Destroy(texture); }
        }
        void Toast(string message) { tip.text=message; toastUntil=Time.unscaledTime+2; }
        internal void ShowReviewHint(string message) { tip.text=message; toastUntil=0; }
        void DrawUpgradeFeedback(string message)
        {
            journal?.Record(message);
            RecordGuidance(message);
            RecordPower(message);
            if (message == "공중 폭죽!" && player.LastFireworkHits>0) return;
            if (message == "Upgraded") RefreshOwnedUpgrades();
            if (message == "Combo") comboPulseAt = Time.time;
            if(message is "ShotHit" or "ShotKill")
            {
                shotKilled=message=="ShotKill";
                shotImpactUntil=Time.unscaledTime+(shotKilled ? .17f : .10f);
                return;
            }
            if(message.EndsWith("!",StringComparison.Ordinal)) Toast(message);
        }
        void DrawPhase(RunState state)
        {
            if (lessonPage && state.Phase!=displayed) CloseLesson();
            if (exchangeBox) exchangeBox.gameObject.SetActive(false);
            if (titleSettings && state.Phase != RunPhase.Intro) CloseSettings();
            if (paused && state.Phase != RunPhase.Combat) SetPaused(false);
            if (state.Phase!=RunPhase.Combat) damageCompass.ResetCue();
            if (state.Phase==RunPhase.Combat && state.Stage==1 && displayed is RunPhase.GameOver or RunPhase.Cleared or RunPhase.Intro)
            {
                shownSpring=shownGold=false;
                firstGoldAt=float.NegativeInfinity;
                shownAction=null;
            }
            if (airRibbon && (state.Phase is RunPhase.Cleared or RunPhase.GameOver or RunPhase.Intro || player.AirChain==0))
            {
                displayedChain=0;
                airRibbon.gameObject.SetActive(false);
            }
            displayed=state.Phase; phaseStart=Time.unscaledTime;
#if !UNITY_EDITOR
            hadPointerLock = false;
#endif
            RefreshOwnedUpgrades();
            endingCanPlayed = false;
            shotImpactUntil=0f;
            modalGroup.alpha=displayed==RunPhase.GameOver?0f:1f;
            modalGroup.blocksRaycasts=displayed!=RunPhase.GameOver;
            rosterGrid.gameObject.SetActive(false);
            combat.gameObject.SetActive(displayed==RunPhase.Combat);
            modal.gameObject.SetActive(displayed!=RunPhase.Combat || (arena && arena.MenuOpen));
            int finalStage = arena ? NightArena.StageCount : city.Run.FinalStage;
            string place=city ? MarketLighting.PlaceName(state.Stage) : "시장 골목";
            stage.text=city && city.Run.IsSprint ? $"황금탄 도전  ·  최고 {journal.BestSprint}발" :
                city && city.Run.RouteNumber>1 ? $"{place}  {state.Stage}/{finalStage}   ·   지도 {city.Run.RouteNumber}" :
                $"{place}  {state.Stage:00} / {finalStage:00}";
            lastProgress=lastRewardCount=comparedShots=-1;
            if (city)
            {
                comparison.text="";
                splitRow.gameObject.SetActive(false);
            }
            if(displayed != RunPhase.Combat) { Cursor.lockState=CursorLockMode.None; Cursor.visible=true; }
            bool story=arena && displayed==RunPhase.Cleared && Supper;
            illustration.gameObject.SetActive(story);
            foreach (var card in upgradeCards) card.panel.gameObject.SetActive(false);
            actionBox.gameObject.SetActive(displayed!=RunPhase.ChoosingUpgrade);
            ArrangeCaptions(story);
            if (city)
            {
                PresentChapter(state);
                if(displayed==RunPhase.ChoosingUpgrade) DrawUpgradeOffer(state.Offer);
                return;
            }
            if(displayed==RunPhase.Intro)
            {
                title.text="샷건 네코"; subtitle.text="";
                actionBox.anchoredPosition=new(0,-10);
                instructions.text="게임 시작";
                primary.Bind(()=>flow.TryStartRun());
            }
            else if(displayed==RunPhase.ChoosingUpgrade)
            {
                DrawUpgradeOffer(state.Offer);
            }
            else if(displayed==RunPhase.GameOver)
            {
                title.text="골목이 조용해졌다"; subtitle.text="고양이가 쓰러졌다.";
                instructions.text="Enter  /  다시 시작";
                primary.Bind(()=>flow.TryStartRun());
            }
            else if(displayed==RunPhase.Cleared)
            {
                title.text="드디어 집으로"; subtitle.text="늦은 주인의 뺨에 냥펀치 한 대.";
                instructions.text="Enter  /  다시 플레이";
                primary.Bind(()=>flow.TryStartRun());
            }
        }

        void DrawUpgradeOffer(UpgradeOffer offer)
        {
            DrawExchange(offer);
            offerFrame = Time.frameCount;
            heldAtOffer = CardKeys(Keyboard.current, false);
            title.text="캣닢을 찾았다";
            title.rectTransform.anchoredPosition=new(0,183);
            int chosen = arena ? arena.CatnipRewardsChosen : city.Run.CatnipRewardsChosen;
            subtitle.text=$"캣닢 {chosen+1}/2    ·    클릭 또는 숫자 1, 2, 3으로 한 장 선택";
            subtitle.rectTransform.anchoredPosition=new(0,146);
            primary.Bind(null);
            for (int i=0; i<upgradeCards.Length; i++)
            {
                int index=i;
                var option=offer.Options[i];
                var card=upgradeCards[i];
                int kind=(int)option.Kind;
                int level=player.GetUpgradeLevel(option.Kind);
                card.icon.sprite=UpgradeIcon(kind);
                card.icon.enabled=card.icon.sprite;
                (card.name.text,card.detail.text)=DescribeUpgrade(option,level);
                StyleCard(card, option, level);
                card.button.Bind(()=>flow.TryChooseUpgrade(offer.Id,index));
                card.panel.gameObject.SetActive(true);
            }
        }
        // Compare with the state at presentation, including devices first seen after the offer opened.
        // A held key can't bleed into a second offer. Short press/release pairs still count.
        int CardKeys(Keyboard keys, bool includeTaps)
        {
            if (keys == null) return 0;
            int mask = 0;
            for (int i=0; i<PadKeys.Length; i++)
            {
                var digit = keys[numberKeys[i]];
                var pad = keys[PadKeys[i]];
                if (digit.isPressed || pad.isPressed || includeTaps && (digit.wasPressedThisFrame || pad.wasPressedThisFrame))
                    mask |= 1 << i;
            }
            return mask;
        }
        internal static (string Name, string Detail) DescribeUpgrade(UpgradeOption option, int level) => option.Kind switch
        {
            UpgradeKind.MagazineCapacity => ("장탄수 증가",$"최대 장탄수 +{option.Amount}발"),
            UpgradeKind.KickPump => ("냥펀치 펌프","날아차기 성공 시 한 발 충전\n기다리지 않고 바로 발사"),
            UpgradeKind.AirFireworks => ("공중 폭죽","줄을 놓고 공중에서 12발 산탄\n첫 명중점 주위 기계에 4 피해"),
            UpgradeKind.ScrapDomino => ("고철 도미노",level==0 ? "격추된 기계가 착지하면 충격파\n쓰러진 기계가 한 번 더 연쇄 폭발" : "고철 충격파의 사거리와\n피해가 증가"),
            UpgradeKind.LastShell => ("탄창 바닥 긁기","마지막 한 발의 산탄이\n적 한 마리를 관통"),
            UpgradeKind.RoofLanding => ("옥상에서 냥착륙",level==0 ? "높은 곳에서 착지하면\n주변 일반 기계를 쓰러뜨림" : "착지 충격파의 범위와\n무력화 시간 증가"),
            UpgradeKind.DoubleClack => ("쌍철컥","빈 탄창의 첫 장전에서\n탄 두 발을 한꺼번에 채움"),
            UpgradeKind.NineLives => ("아홉 목숨","웨이브당 한 번 치명상에서 생존\n탄창을 채우고 잠깐 시간이 느려짐"),
            UpgradeKind.AlleyBilliards => ("골목 당구","벽이나 바닥에 맞은 산탄이\n한 번 튕겨 50% 피해"),
            UpgradeKind.WallKick => ("벽차기","로프로 벽에 다가가 점프하면\n벽을 박차고 솟아오름"),
            UpgradeKind.CloudStep => ("구름 발판","공중에서 Space로 한 번 더 점프\n탄 회수나 착지 시 다시 충전"),
            UpgradeKind.KickRipple => ("발차기 파동","날아차기 성공 시 반경 3.6m 안의\n일반 기계를 1초간 무력화"),
            UpgradeKind.FishStamp => ("생선 도장","황금탄을 세 번 명중할 때마다\n체력 1 회복"),
            UpgradeKind.BeatReload => ("박자 장전","장전 중 초록 구간에서 R을 누르면\n탄창을 즉시 가득 채움"),
            _ => ("증강", "")
        };

        Sprite[] marketBadges;

        void BuildMarketBadges()
        {
            var sheet=Resources.Load<Texture2D>("Daybreak/Night Badges");
            if (!sheet) return;
            int columns=4;
            float pitch=sheet.width/(float)columns;
            int count=(int)UpgradeKind.BeatReload+1;
            marketBadges=new Sprite[count];
            for(int i=0;i<count;i++)
            {
                int x=i%columns, y=columns-1-i/columns;
                // The last two illustrations are reserved for the fish and catnip.
                var rect=new Rect(x*pitch+1,y*pitch+1,pitch-2,pitch-2);
                marketBadges[i]=Sprite.Create(sheet,rect,new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);
                marketBadges[i].name=((UpgradeKind)i).ToString();
            }
        }

        Sprite UpgradeIcon(int index)
        {
            if (marketBadges!=null && (uint)index<(uint)marketBadges.Length) return marketBadges[index];
            return upgradeIcons!=null && (uint)index<(uint)upgradeIcons.Length ? upgradeIcons[index] : null;
        }

        void BuildOwnedUpgrades()
        {
            var pauseButton = Panel("Pause button", combat, TR, -120, -42, 102, 25, ink);
            pauseButton.GetComponent<Image>().raycastTarget = true;
            pauseButton.gameObject.AddComponent<MarketChoice>().Bind(TogglePause);
            Label("Pause key", pauseButton, MID, -51, -12, 102, 25, "Esc  일시정지", 14, TextAnchor.MiddleCenter);

            pauseMenu = Rect("Pause menu", viewport, BL, TR, BL, BL);
            pauseMenu.gameObject.AddComponent<Image>().color = new Color(.015f, .03f, .058f, .78f);
            var panel = inventoryPage = Panel("Pause panel", pauseMenu, MID, -376, -246, 752, 492, PanelBlue);
            Panel("Pause trim", panel, TL, 0, -4, 752, 4, Toasted);
            Label("Pause heading", panel, TL, 24, -64, 410, 41, "일시정지", 28, bold: true).color = Paper;
            inventoryHeading=Label("Owned upgrades heading", panel, TL, 25, -101, 420, 24, "보유 증강", 18, bold: true);
            inventoryHeading.color = mint;
            OptionButton("Show settings", panel, 546, -60, 180, 38, "Tab   조작과 설정", () => OpenSettings(true));
            noOwnedUpgrades = Label("No owned upgrades", panel, MID, -320, -12, 640, 32,
                "아직 증강이 없어. 캣닢을 찾아 한 장 골라 봐.", 18, TextAnchor.MiddleCenter);
            noOwnedUpgrades.color = SkyInk;
            if (city)
            {
                noOwnedUpgrades.rectTransform.anchoredPosition=new(0,-167);
                noOwnedUpgrades.fontSize=16;
                BuildPauseGuide();
            }
            OptionButton("Resume game", panel, 546, -479, 180, 36, "Esc   계속하기", () => SetPaused(false), true);
            BuildSettings();

            for (int i = 0; i < ownedUpgrades.Length; i++)
            {
                var hud = Panel($"Owned HUD {upgradeKinds[i]}", combat, TR, -50, -80, 32, 30, ink);
                var icon = Rect("Owned HUD icon", hud, BL, BL, new(3, 2), new(29, 28)).gameObject.AddComponent<Image>();
                icon.sprite = UpgradeIcon(i);
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                icon.enabled = icon.sprite;
                var count = Label("Owned HUD stacks", hud, BR, -26, 0, 24, 15, "", 12, TextAnchor.LowerRight);
                var shadow = count.gameObject.AddComponent<Shadow>();
                shadow.effectColor = Color.black;
                shadow.effectDistance = new Vector2(1f, -1f);

                var row = Panel($"Owned row {upgradeKinds[i]}", panel, TL, 24, -170, 346, 60, FieldBlue);
                var largeIcon = Rect("Owned icon", row, BL, BL, new(8, 8), new(50, 50)).gameObject.AddComponent<Image>();
                largeIcon.sprite = UpgradeIcon(i);
                largeIcon.preserveAspect = true;
                largeIcon.raycastTarget = false;
                largeIcon.enabled = largeIcon.sprite;
                ownedUpgrades[i] = new OwnedUpgrade
                {
                    hud = hud, row = row, count = count, icon = largeIcon.rectTransform,
                    name = Label("Owned name", row, BL, 58, 34, 280, 22, "", 17),
                    detail = Label("Owned effect", row, BL, 58, 2, 280, 31, "", 13)
                };
                ownedUpgrades[i].name.color = Paper;
                ownedUpgrades[i].detail.color = SkyInk;
            }
            pauseMenu.gameObject.SetActive(false);
        }

        void RefreshOwnedUpgrades()
        {
            int owned = 0;
            foreach (var kind in upgradeKinds) if (player.GetUpgradeLevel(kind)>0) owned++;
            bool compact = owned > 10;
            int slot = 0;
            for (int i = 0; i < ownedUpgrades.Length; i++)
            {
                var kind = upgradeKinds[i];
                int level = player.GetUpgradeLevel(kind);
                var item = ownedUpgrades[i];
                item.hud.gameObject.SetActive(level > 0);
                item.row.gameObject.SetActive(level > 0);
                if (level <= 0) continue;
                item.hud.anchoredPosition = new Vector2(-34 - 36 * (slot%8), -65 - 34*(slot/8));
                FitOwned(item,slot,compact);
                item.count.text = level > 1 ? $"×{level}" : "";
                var (name, detail) = DescribeUpgrade(new UpgradeOption(kind, level), 0);
                item.name.text = level > 1 ? $"{name}  ×{level}" : name;
                item.detail.text = OwnedEffect(kind, level, detail);
                slot++;
            }
            noOwnedUpgrades.gameObject.SetActive(slot == 0);
            if (city) SetGuide(slot);
        }

        static string OwnedEffect(UpgradeKind kind, int level, string defaultDetail)
        {
            if (kind == UpgradeKind.AirFireworks)
                return "줄을 놓고 1초 내 첫 공중 사격 · 12발\n주변 3.4m에 4 피해 · 하향 반동 강화";
            if (kind == UpgradeKind.ScrapDomino)
            {
                var (radius, damage) = ScrapDomino.BurstAtRank(level);
                return $"격추된 기계의 착지 충격파가 한 번 연쇄\n반경 {radius:0.##} · 피해 {damage}";
            }
            if (kind == UpgradeKind.RoofLanding)
            {
                var (radius, duration) = AlleyPlayer.RoofLandingAtRank(level);
                return $"높은 곳에서 착지하면 주변 기계 무력화\n반경 {radius:0.##} · {duration:0.##}초";
            }
            return defaultDetail;
        }

        void BuildComboHud()
        {
            comboHud = Rect("Combat combo", ammoPanel, TL, TL, new(-40, 26), new(82, 68));
            comboLabel = Label("Combo action", comboHud, BR, -122, 16, 122, 24, "", 17, TextAnchor.MiddleRight);
            var shadow = comboLabel.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, .9f);
            shadow.effectDistance = new Vector2(1, -1);
            for (int i = 0; i < comboPips.Length; i++)
            {
                var pip = Panel($"Combo pip {i + 1}", comboHud, BR, -84 + i * 29, 7, 26, 6, mint);
                comboPips[i] = pip.GetComponent<Image>();
                var outline = pip.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0, 0, 0, .85f);
                outline.effectDistance = new Vector2(1, -1);
            }
            comboTimerTrack = Panel("Combo timer track", comboHud, BR, -84, 0, 84, 3, ink);
            comboTimer = Panel("Combo time left", comboTimerTrack, BL, 0, 0, 84, 3, mint);
            // A left pivot keeps the countdown aligned with the first pip as its width shrinks.
            comboTimer.pivot = new Vector2(0, .5f);
            comboTimer.anchoredPosition = new Vector2(0, 1.5f);
            comboHud.gameObject.SetActive(false);
        }

        void UpdateComboHud(bool inCombat)
        {
            bool visible = inCombat && player.ComboPoints > 0;
            if (comboHud.gameObject.activeSelf != visible)
            {
                if (!visible) comboLabel.color = Color.white;
                comboHud.gameObject.SetActive(visible);
            }
            if (!visible) return;
            bool ready = player.GoldenShellReady;
            comboLabel.text = ready ? "황금탄 준비" : player.LastComboAction;
            Color lit = ready ? GoldenShellColor : mint;
            comboLabel.color = ready ? lit : Color.white;
            for (int i = 0; i < comboPips.Length; i++)
                comboPips[i].color = i < player.ComboPoints ? lit : UnlitComboColor;
            if (comboTimerTrack.gameObject.activeSelf == ready) comboTimerTrack.gameObject.SetActive(!ready);
            if (!ready) comboTimer.localScale = new Vector3(player.ComboTimeFraction, 1, 1);
            float pulse = 1f - Mathf.Clamp01((Time.time - comboPulseAt) / .16f);
            comboLabel.rectTransform.localScale = Vector3.one * (1f + .07f * pulse);
        }

        void SetPaused(bool value)
        {
            if (paused == value || (value && displayed != RunPhase.Combat)) return;
            if (!value) CloseLesson();
            paused = value;
            if (leaveDialog) leaveDialog.gameObject.SetActive(false);
#if !UNITY_EDITOR
            hadPointerLock = false;
#endif
            if (value)
            {
                previousTimeScale = Time.timeScale;
                previousAudioPause = AudioListener.pause;
                Time.timeScale = 0f;
                AudioListener.pause = true;
                OpenSettings(false);
                RefreshOwnedUpgrades();
            }
            else
            {
                Time.timeScale = previousTimeScale;
                AudioListener.pause = previousAudioPause;
                SaveOptions();
            }
            if (player) player.SetMenuPaused(value);
            if (pauseMenu) pauseMenu.gameObject.SetActive(value);
        }

        void TogglePause()
        {
            if (arena && arena.MenuOpen) ShowRoster();
            else SetPaused(!paused);
        }
        void ShowRoster()
        {
            arena.SetMenu(!arena.MenuOpen);
            if(!arena.MenuOpen){ DrawPhase(arena.Current); return; }
            modal.gameObject.SetActive(true); illustration.gameObject.SetActive(false); ArrangeCaptions(false);
            rosterGrid.gameObject.SetActive(true);
            title.text="골목의 기계들";
            title.rectTransform.anchoredPosition=new(0,140);
            subtitle.text="숫자 키 또는 클릭으로 한 종을 불러온다";
            subtitle.rectTransform.anchoredPosition=new(0,110);
            actionBox.anchoredPosition=new(0,-122);
            instructions.text="M  /  혼합 순찰로 돌아가기";
            primary.Bind(()=>Select(-1));
        }
        void ArrangeCaptions(bool story)
        {
            title.rectTransform.anchoredPosition=story?new(174,41):new(0,63);
            subtitle.rectTransform.anchoredPosition=story?new(174,-2):new(0,6);
            actionBox.anchoredPosition=story?new(174,-59):new(0,-55);
            subtitle.fontSize=story?14:16;
        }
        void Update()
        {
            var keyboard=Keyboard.current;
            bool escapeDown = keyboard != null && keyboard.escapeKey.isPressed;
            bool escape = escapeDown && !escapeWasDown;
            escapeWasDown = escapeDown;
            if (displayed==RunPhase.GameOver)
            {
                // Pointer unlock can move the cursor onto a result button.
                // Ignore the final shot and Escape until the choices are visible.
                float progress=Mathf.InverseLerp(.3f,.85f,Time.unscaledTime-phaseStart);
                modalGroup.alpha=Mathf.SmoothStep(0,1,progress);
                modalGroup.blocksRaycasts=progress>=.55f;
                if (!modalGroup.blocksRaycasts) return;
            }
            if (PostcardInput(keyboard,escape)) return;
            if (LessonInput(keyboard,escape)) return;
            if (PassportInput(keyboard,escape)) return;
            if (NavigationInput(keyboard,escape)) return;
            if (SettingsInput(keyboard, escape)) return;
            if (displayed == RunPhase.Combat)
            {
#if !UNITY_EDITOR
                bool locked = !MenuOpen && player.PointerLocked;
                escape |= !MenuOpen && hadPointerLock && !locked;
                hadPointerLock = locked;
#endif
                if (escape)
                {
                    TogglePause();
                    return;
                }
            }
            if (paused) return;
            float age=Time.unscaledTime-phaseStart;
            if(city) TickChapter();
            if(arena && displayed==RunPhase.Cleared)
            {
                bool second=age>2f;
                illustration.uvRect=new Rect(second?.5f:0f,0f,.5f,.5f);
                if(second) subtitle.text="마침내, 주인이 참치캔을 연다.";
                if (second && !endingCanPlayed)
                {
                    endingCanPlayed = true;
                    (arena ? player.Sound : city.Sounds)?.Play(NightCue.TunaCan, .69f, 30);
                }
            }
            if(keyboard!=null)
            {
                if(displayed!=RunPhase.Combat && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
                {
                    if(displayed!=RunPhase.ChoosingUpgrade)
                    {
                        if(city) StartFromStory(); else flow.TryStartRun();
                    }
                }
                if(displayed==RunPhase.ChoosingUpgrade)
                {
                    var offer=flow.Current.Offer;
                    if(offer!=null && Time.frameCount > offerFrame)
                    {
                        if (city && keyboard.qKey.wasPressedThisFrame && city.Run.TryExchangeOffer(offer.Id)) return;
                        int fresh = CardKeys(keyboard,true) & ~heldAtOffer;
                        heldAtOffer = CardKeys(keyboard,false);
                        for (int i=0; i<offer.Options.Count; i++)
                        {
                            if ((fresh & (1 << i)) == 0) continue;
                            flow.TryChooseUpgrade(offer.Id,i);
                            break;
                        }
                    }
                }
                else if(displayed==RunPhase.Combat && arena)
                {
                    if(keyboard.tabKey.wasPressedThisFrame) ShowRoster();
                    for(int i=0;i<numberKeys.Length;i++) if(keyboard[numberKeys[i]].wasPressedThisFrame) Select(i);
                    if(keyboard.mKey.wasPressedThisFrame) Select(-1);
                }
            }
            if(displayed!=RunPhase.Combat || MenuOpen) return;
            var p=player;
            int cooldownTenth=Mathf.CeilToInt(p.RopeCooldownRemaining*10f);
            if(cooldownTenth!=lastRopeCooldownTenth)
            {
                lastRopeCooldownTenth=cooldownTenth;
                ropeCooldown.enabled=cooldownTenth>0;
                if(ropeCooldown.enabled)ropeCooldown.text=(cooldownTenth*.1f).ToString("0.0",System.Globalization.CultureInfo.InvariantCulture);
            }
            reticle.Track(p,Time.unscaledTime<shotImpactUntil,shotKilled);
            UpdateGuidance();
            TrackPowers();
            if(impactWindow)
            {
                float cover=city.Enemies.ImpactProtection;
                bool shielded=cover>0;
                if(impactWindow.gameObject.activeSelf!=shielded)
                {
                    impactWindow.gameObject.SetActive(shielded);
                    recoveryLabel.enabled=shielded;
                }
                if(shielded) impactWindow.localScale=new Vector3(cover,1f,1f);
            }
            if(lastHp!=p.Health)
            {
                lastHp=p.Health; vitals.text=$"{p.Health} / {p.MaxHealth}";
                float fraction=(float)p.Health/Mathf.Max(1,p.MaxHealth);
                hpFill.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,132f*fraction);
            }
            if(lastAmmo!=p.Ammo || lastReload!=p.Reloading)
            {
                lastAmmo=p.Ammo; lastReload=p.Reloading;
                ammo.text=p.Ammo.ToString();
                reload.enabled=p.Reloading;
                ammo.fontSize=p.Reloading?23:30;
                reloadHintSince=Time.unscaledTime;
            }
            reloadKey.enabled=p.Ammo==0 && !p.Reloading && Mathf.Repeat(Time.unscaledTime-reloadHintSince,.8f)<.50f;
            UpdateWaveObjective();
            if(toastUntil>0 && Time.unscaledTime>toastUntil){ toastUntil=0; tip.text=""; }
        }

        void UpdateWaveObjective()
        {
            int progress = arena ? arena.Kills : Mathf.CeilToInt(city.Run.TimeRemaining);
            int rewardCount = arena ? 0 : city.Run.IsSprint ? journal.GoldenShots : city.Run.CatnipRewardsChosen;
            int ghost = city && city.Run.IsSprint ? journal.Pace.PreviousAt(journal.Seconds) : 0;
            if (lastProgress == progress && lastRewardCount == rewardCount && comparedShots == ghost) return;
            comparedShots=ghost;
            lastProgress = progress;
            lastRewardCount = rewardCount;
            if (arena)
            {
                score.text = $"웨이브 {flow.Current.Wave:00}   •   {progress:00} / 50";
                return;
            }
            if (city.Run.IsSprint)
            {
                score.text = $"남은 {progress:00}초   황금탄 {rewardCount}발";
                DrawPace(rewardCount,ghost);
                return;
            }
            if (progress > 0)
            {
                score.text = $"생존 {progress / 60:00}:{progress % 60:00}   ·   캣닢 {rewardCount}/2";
                return;
            }
            string remaining = $"남은 캣닢 {2 - rewardCount}개";
            if (rewardCount == 1)
                remaining = city.Rewards.TryGetCatnipPosition(false, out _) ? "남은 초록 캣닢 1개" : "남은 금색 캣닢 1개";
            score.text = $"생존 완료   ·   {remaining}";
        }

        Text BuildWorldMarker(string name, Color color)
        {
            var marker = Label(name, combat, BL, 0, 0, 138, 24, "", 15, TextAnchor.MiddleCenter);
            marker.rectTransform.pivot = new Vector2(.5f, .5f);
            marker.color = color;
            var shadow = marker.gameObject.AddComponent<Outline>();
            shadow.effectColor = new Color(.035f, .055f, .06f, .94f);
            shadow.effectDistance = new Vector2(1, -1);
            marker.enabled = false;
            return marker;
        }

        bool PlaceWorldMarker(Text marker, Vector3 world, Vector2 offset)
        {
            Vector3 point = worldCamera.WorldToViewportPoint(world);
            if (point.z <= worldCamera.nearClipPlane || point.x <= 0f || point.x >= 1f ||
                point.y <= 0f || point.y >= 1f) return false;
            Rect screen = combat.rect;
            Vector2 pixel = new Vector2(point.x * screen.width, point.y * screen.height) + offset;
            marker.rectTransform.anchoredPosition = new Vector2(
                Mathf.Clamp(pixel.x, 72f, screen.width - 72f),
                Mathf.Clamp(pixel.y, 85f, screen.height - 25f));
            return true;
        }

        void TrackRewardMarker(Text marker, Vector3? world, string name, ref int lastDistance)
        {
            Vector3 point = world.GetValueOrDefault();
            marker.enabled = world.HasValue && PlaceWorldMarker(marker, point, Vector2.up * 22f) &&
                Physics.Linecast(worldCamera.transform.position, point, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore);
            if (!marker.enabled) return;
            int meters = Mathf.CeilToInt(Vector3.Distance(player.Position, point));
            if (meters == lastDistance) return;
            lastDistance = meters;
            marker.text = $"{name}  {meters}m";
        }

        Vector3? GuideToTreat()
        {
            if (player.Health*2>player.MaxHealth || city.Run.TimeRemaining<=0f ||
                !city.Rewards.TryFindTreat(out var home))
            {
                treatMarker.enabled=false;
                return null;
            }
            if (!PlaceWorldMarker(treatMarker,home,Vector2.up*27f))
            {
                treatMarker.enabled=false;
                return home;
            }
            var pin=treatMarker.rectTransform;
            var p=pin.anchoredPosition;
            var size=combat.rect.size;
            // Reserve the top strip for the boss, leave a band around the
            // reticle and move the label to a second row below a catnip pin.
            p.y=Mathf.Min(p.y,size.y-104f);
            if (Mathf.Abs(p.x-size.x*.5f)<91 && Mathf.Abs(p.y-size.y*.5f)<39)
                p.y=size.y*.5f+47;
            foreach (var marker in rewardPins)
            {
                if (!marker.enabled) continue;
                var delta=p-marker.rectTransform.anchoredPosition;
                if (Mathf.Abs(delta.x)<124 && Mathf.Abs(delta.y)<25)
                    p.y+=p.y<135f ? 29f-delta.y : -29f-delta.y;
            }
            pin.anchoredPosition=p;
            treatMarker.enabled=true;
            int meters=Mathf.CeilToInt(Vector3.Distance(player.Position,home));
            if (meters!=treatDistance)
            {
                treatDistance=meters;
                treatMarker.text=$"+  츄르  {meters}m";
            }
            return home;
        }

        void LateUpdate()
        {
            bool track=displayed==RunPhase.Combat&&!MenuOpen;
            UpdateComboHud(track);
            if(enemyEdges.enabled!=track)enemyEdges.enabled=track;
            if (machineHud.gameObject.activeSelf != track) machineHud.gameObject.SetActive(track);
            if(!track) return;
            // Follow the gameplay ray when the rendered camera is kicked off-axis.
            Vector3 aim = worldCamera.WorldToViewportPoint(worldCamera.transform.position + player.AimDirection);
            aimHud.gameObject.SetActive(!player.Kicking);
            aimHud.anchoredPosition = Vector2.Scale(combat.rect.size, new Vector2(aim.x - .5f, aim.y - .5f));
            Vector3? midReward = null, completionReward = null;
            if(arena) arena.CollectPresentedMachines(presentedMachines);
            else
            {
                city.Enemies.CollectPresentedMachines(presentedMachines);
                if (city.Rewards.TryGetCatnipPosition(false, out var mid)) midReward = mid;
                if (city.Rewards.TryGetCatnipPosition(true, out var completion)) completionReward = completion;
                TrackRewardMarker(midRewardMarker, midReward, "초록 캣닢", ref midRewardDistance);
                TrackRewardMarker(completionRewardMarker, completionReward, "금색 캣닢", ref completionRewardDistance);
            }
            machineHud.Track(worldCamera, presentedMachines, city);
            AlleyMachine boss = null;
            foreach (var machine in presentedMachines)
            {
                if (machine.IsRetiring) continue;
                if (machine.IsBoss) { boss = machine; break; }
            }
            RenderBoss(boss);
            if (city) RenderStreetWarnings();
            enemyEdges.Track(worldCamera,presentedMachines,midReward,completionReward,healthPanel,ammoPanel,districtPanel,
                city, city && (boss || warningPlate.gameObject.activeSelf),city ? GuideToTreat() : null);
        }
        void Select(int species) { arena.SelectSpecies(species); DrawPhase(arena.Current); Toast(arena.SpeciesName(species)); }
    }
}
