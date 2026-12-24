using ShotgunNeko.Contracts;
using UnityEngine;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    // The menu, illustrated panels and scorecard live in the campaign's existing modal.
    // They never transition the world independently of IRunFlow.
    public sealed partial class MarketDisplay
    {
        static readonly Color32 Midnight = new(10,31,46,255);
        static readonly Color32 Toasted = new(255,193,80,255);
        static readonly Color32 Paper = new(255,244,213,255);
        static readonly Color32 SkyInk = new(151,196,205,255);
        PressureStamps pressureStamps;
        RectTransform posterRoot, pageRoot, numberGrid;
        Text pageNumber, pageTitle, pageText, pageTip, pageStamp, ledgerSummary;
        Text[] results;
        RawImage pageImage;
        MarketChoice storyButton;
        Text storyButtonLabel;
        SearchJournal journal;
        int panelIndex = -1;
        float panelTime;
        bool showingIntro, showingEnding;

        void BuildStory()
        {
            journal = new SearchJournal(city);
            posterRoot = Rect("Night market", modal, BL,TR,BL,BL);
            var keyArt = Rect("First leap",posterRoot,BL,TR,BL,BL).gameObject.AddComponent<RawImage>();
            menuTexture = Unpack("First Leap");
            keyArt.texture = menuTexture;
            keyArt.raycastTarget = false;
            var logo = Rect("Shotgun Neko",posterRoot,TL,TL,new(48,-329),new(330,-47)).gameObject.AddComponent<RawImage>();
            logo.texture=Resources.Load<Texture2D>("Daybreak/Title Mark");
            logo.raycastTarget=false;
            Label("Roman title",posterRoot,TL,38,-354,304,24,"S H O T G U N    N E K O",15,TextAnchor.MiddleCenter).color=Paper;
            var storyKey=Panel("Read prologue",posterRoot,TL,64,-519,149,37,new Color32(10,27,42,197));
            storyKey.GetComponent<Image>().raycastTarget=true;
            storyButton=storyKey.gameObject.AddComponent<MarketChoice>();
            storyButtonLabel=Label("Prologue key",storyKey,MID,-74,-16,148,32,"P    프롤로그",16,TextAnchor.MiddleCenter);
            storyButton.Bind(BeginPrologue);
            var settings = OptionButton("Title settings", posterRoot, 222, -519, 91, 37, "Tab  설정", ShowTitleSettings);
            settings.GetComponent<Image>().color = new Color32(10, 27, 42, 197);
            settings.GetComponent<MarketChoice>().Highlight(HotBlue);

            pageRoot=Panel("Market story",modal,BL,0,0,960,540,Midnight);
            Panel("Top edge",pageRoot,TL,0,-5,960,5,Toasted);
            Panel("Page shadow",pageRoot,BL,61,68,390,390,new Color32(4,17,28,255));
            Panel("Photo rim",pageRoot,BL,56,76,390,390,Paper);
            pageImage=Rect("Comic frame",pageRoot,BL,BL,new(61,81),new(441,461)).gameObject.AddComponent<RawImage>();
            pageImage.raycastTarget=false;
            pageStamp=Label("Scene",pageRoot,BL,43,31,416,32,"",18,TextAnchor.MiddleCenter);
            pageStamp.color=Toasted;

            pageNumber=Label("Story chapter",pageRoot,BL,504,427,423,30,"",17);
            pageNumber.color=Toasted;
            Panel("Chapter rule",pageRoot,BL,504,416,391,2,new Color32(62,87,98,255));
            pageTitle=Label("Story headline",pageRoot,BL,502,347,426,56,"",34,TextAnchor.MiddleLeft,true);
            pageTitle.color=Paper;
            pageText=Label("Story caption",pageRoot,BL,504,260,412,72,"",21);
            pageText.lineSpacing=1.2f;
            pageText.color=Paper;
            pageTip=Label("Next idea",pageRoot,BL,504,148,410,47,"",16);
            pageTip.color=SkyInk;

            numberGrid=Rect("Run totals",pageRoot,BL,BL,new(504,213),new(900,350));
            results=new Text[4];
            string[] labels={"기계 처치","날아차기","황금탄 발사","공중 탄 회수"};
            for (int i=0;i<4;i++)
            {
                float x = (i%2)*201;
                float y = 84-(i/2)*63;
                var row=Panel("Receipt",numberGrid,BL,x,y,190,55,new Color32(22,52,66,255));
                Label("Event",row,BL,11,0,104,55,labels[i],15).color=SkyInk;
                results[i]=Label("Total",row,BL,98,0,81,55,"",23,TextAnchor.MiddleRight,true);
                results[i].color=Paper;
            }
            ledgerSummary=Label("First district best",numberGrid,BL,0,-22,410,34,"",15);
            ledgerSummary.color=Toasted;
            pressureStamps=Rect("Boss stamps",numberGrid,BL,BL,new(229,212),new(394,246))
                .gameObject.AddComponent<PressureStamps>();
            var glints=Rect("Lantern sparks",posterRoot,BL,TR,BL,BL).gameObject.AddComponent<FireflyField>();
            glints.raycastTarget=false;
            BuildReader();
            actionBox.SetAsLastSibling();
            actionBox.sizeDelta=new Vector2(252,51);
            actionBox.GetComponent<Image>().color=Color.clear;
            var plate=Rect("Play plate",actionBox,BL,TR,BL,BL);
            plate.SetAsFirstSibling();
            plate.gameObject.AddComponent<MarketActionPlate>();
            instructions.fontSize=21;
            instructions.color=Midnight;
            instructions.rectTransform.anchoredPosition=new(-11,2);
            Label("Enter hint",actionBox,MID,55,-11,60,26,"ENTER",13,TextAnchor.MiddleCenter).color=Paper;
            posterRoot.gameObject.SetActive(false);
            pageRoot.gameObject.SetActive(false);
        }

        void PresentChapter(RunState state)
        {
            HideReader();
            journal.OnPhase(state);
            passportPage.gameObject.SetActive(false);
            receiptBook.gameObject.SetActive(false);
            souvenirKey.gameObject.SetActive(false);
            retryLesson.gameObject.SetActive(false);
            if(postcard.gameObject.activeSelf)ClosePostcard();
            if (state.Phase==RunPhase.Intro) DrawBookButton(false);
            if (state.Phase==RunPhase.Combat && state.Stage==1) player.DyeScarf(journal.Passport.Colour);
            backToTitle.gameObject.SetActive(false);
            newMap.gameObject.SetActive(false);
            sprintCaption.text=journal.BestSprint>0 ? $"G   60초 도전   ·   최고 {journal.BestSprint}발" : "G    60초 황금탄 도전";
            showingIntro=showingEnding=false;
            panelIndex=-1;
            bool intro=state.Phase==RunPhase.Intro;
            bool end=state.Phase is RunPhase.Cleared or RunPhase.GameOver;
            title.enabled=subtitle.enabled=!(intro||end);
            posterRoot.gameObject.SetActive(intro);
            pageRoot.gameObject.SetActive(end);
            illustration.gameObject.SetActive(false);
            numberGrid.gameObject.SetActive(false);
            if (intro)
            {
                actionBox.anchoredPosition=new(-291,-133);
                instructions.text="게임 시작";
                primary.Bind(StartFromStory);
            }
            else if (end)
            {
                actionBox.anchoredPosition=new(151,-169);
                primary.Bind(StartFromStory);
                if (city.Run.IsSprint) ShowReceipt(state.Phase==RunPhase.Cleared);
                else if (state.Phase==RunPhase.Cleared)
                {
                    showingEnding=true;
                    panelTime=Time.unscaledTime;
                    instructions.text="기록 보기";
                    ShowPanel(0);
                }
                else ShowReceipt(false);
            }
            if (state.Phase == RunPhase.Combat)
            {
                tip.text="";
                toastUntil=0f;
            }
        }

        void StartFromStory()
        {
            if (titleSettings) return;
            if (showingEnding)
            {
                ShowReceipt(true);
                return;
            }
            if (city.Run.IsSprint) city.Run.TryStartSprint();
            else flow.TryStartRun();
        }

        void BeginPrologue()
        {
            if (displayed!=RunPhase.Intro) return;
            player.Sound?.StoryScore();
            posterRoot.gameObject.SetActive(false);
            pageRoot.gameObject.SetActive(true);
            panelTime=Time.unscaledTime;
            showingIntro=true;
            panelIndex=-1;
            actionBox.anchoredPosition=new(151,-169);
            ShowPanel(0);
        }

        void TickChapter()
        {
            if (posterRoot.gameObject.activeSelf)
                storyButtonLabel.color=storyButton.Hovered?Toasted:Paper;
            if (!showingIntro && !showingEnding) return;
            ReadPanel();
        }

        void SetFrame(Texture2D book, int index)
        {
            pageImage.texture=book;
            // Leave a narrow margin around the atlas dividers even at non-integer scales.
            pageImage.uvRect=new Rect((index%2)*.5f+.007f,index<2?.507f:.007f,.486f,.486f);
        }

        void ShowPanel(int index)
        {
            if (panelIndex == index) return;
            TurnPanel(index);
            panelIndex=index;
            pageNumber.text=(showingIntro?"프롤로그":"에필로그")+"     "+(index+1).ToString("00")+" / 03";
            pageText.gameObject.SetActive(true);
            if (showingIntro)
            {
                SetFrame(index==2?Supper:Closing,index==2?1:index);
                (pageStamp.text,pageTitle.text,pageText.text)=index switch
                {
                    0 => ("저녁밥 시간   /   부엌","텅 비었다.","밥그릇도, 집사 자리도.\n분명 금방 온다고 했는데."),
                    1 => ("같은 시각   /   시장 끝 생선 가게","“아직 사람 있어요!”","순찰 드론이 문을 잠가 버렸다.\n집사도, 참치캔도 안에 있다."),
                    _ => ("출동   /   다섯 골목 건너","기다려라, 집사.","낚싯대와 샷건을 챙겼다.\n오늘은 내가 마중 나간다.")
                };
                pageTip.text="다섯 골목을 돌파해 집사를 구하자.";
            }
            else
            {
                SetFrame(index==0?Closing:Supper,index==2?3:2);
                (pageStamp.text,pageTitle.text,pageText.text)=index switch
                {
                    0 => ("다섯 번째 골목   /   영업 종료","“나 데리러 왔어?”","셔터가 올라갔다.\n집사가 활짝 웃었다."),
                    1 => ("늦은 저녁의 대가","냥펀치!","“미안, 미안. 많이 기다렸지?”"),
                    _ => ("오늘의 메뉴   /   참치","딸깍.","온 시장이 잠잠해졌다.\n세상에서 제일 반가운 소리.")
                };
                pageTip.text=journal.LastBoss?"마지막 압축기까지 쓰러뜨리고 집사 구출!":"집사와 함께 집으로.";
                if (index == 2 && city.Run.CatnipForRescue > 0)
                    pageTip.text = $"남은 캣닢 {city.Run.CatnipForRescue}개도 집사 손에 쏙.";
                if (index==1) player.Sound?.Play(NightCue.GrappleKick,.28f,30);
                if (index==2) player.Sound?.Play(NightCue.TunaCan,.74f,30);
            }
        }

        void ShowReceipt(bool won)
        {
            HideReader();
            showingEnding=false;
            if (!won && Extra) SetFrame(Extra,0);
            else if (won && journal.LastBoss && Extra) SetFrame(Extra,journal.Bosses>=5?3:2);
            else SetFrame(Closing,won?3:0);
            backToTitle.gameObject.SetActive(true);
            DrawBookButton(true);
            souvenirKey.gameObject.SetActive(true);
            retryLesson.gameObject.SetActive(true);
            pressureStamps.gameObject.SetActive(true);
            pressureStamps.Set(journal.BossMask,journal.Stage);
            pageTitle.text=won ? "집사 구출 성공!" : journal.LastThreat??"다시, 골목으로.";
            pageNumber.text=player.BestAirChain>=2 ?
                $"{journal.Stage}구역   /   공중 최고 {player.BestAirChain}연계" :
                $"수색 일지    /    {journal.Stage:00}번째 골목";
            int seconds=Mathf.FloorToInt(journal.Seconds+.001f);
            pageStamp.text=city.FishCaught>0 ?
                $"생존 {seconds/60:00}:{seconds%60:00}   /   압축기 {journal.Bosses}회   /   물고기 {city.FishCaught}마리" :
                $"생존 {seconds/60:00}:{seconds%60:00}     /     압축기 격파 {journal.Bosses}회";
            numberGrid.gameObject.SetActive(true);
            pageText.gameObject.SetActive(false);
            results[0].text=journal.Kills.ToString();
            results[1].text=journal.Kicks.ToString();
            results[2].text=journal.GoldenShots.ToString();
            results[3].text=journal.AirRefunds.ToString();
            ledgerSummary.text=$"첫 골목 황금탄   {journal.FirstGold}발    /    최고 {journal.BestFirstGold}발"+(journal.NewBest?"    신기록!":"");
            pageTip.text=won ? journal.Bosses>=5 ? "압축기 다섯 대! 오늘은 통생선 한 상이다."
                : journal.LastBoss ? "마지막 압축기까지 격파! 집사가 건넨 금메달."
                : "내일 간식 시간엔 늦지 마, 집사." : journal.NextTip;
            actionBox.anchoredPosition=new(151,-169);
            instructions.text=won?"한 판 더":"다시 시작";
            if (city.Run.IsSprint) SprintReceipt(won);
            else if (city.Run.CanStartNextRoute)
            {
                newMap.gameObject.SetActive(true);
                routeCaption.text=$"N    다른 골목으로 출발       지도 {city.Run.RouteNumber}  ›  {city.Run.NextRouteNumber}";
            }
        }
    }
}
