using ShotgunNeko.Contracts;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;

namespace ShotgunNeko.Night
{
    public sealed partial class MarketDisplay
    {
        RectTransform lessonPage, lessonBar, playbackButton, retryLesson;
        readonly Image[] lessonStripes=new Image[3];
        readonly Text[] lessonKeys=new Text[3];
        RawImage lessonScreen;
        Text lessonSpeed, lessonGo, playbackKey;
        VideoPlayer lessonPlayer;
        float lessonOpened;
        bool lessonPaused, lessonFailed;

        void BuildLesson()
        {
            var tab=OptionButton("Learn controls",posterRoot,222,-47,91,35,"H  조작법",ShowLesson);
            tab.GetComponent<Image>().color=new Color32(8,30,46,211);
            tab.GetComponent<MarketChoice>().Highlight(HotBlue);
            tab.GetComponentInChildren<Text>().color=SkyInk;
            OptionButton("Study in pause",inventoryPage,388,-60,148,38,"H   조작 시범",ShowLesson);
            retryLesson=OptionButton("Learn again",pageRoot,504,-59,181,38,"H    조작 시범",ShowLesson);
            retryLesson.gameObject.SetActive(false);

            lessonPage=Panel("Control lesson",viewport,BL,0,0,960,540,new Color32(4,16,27,223));
            lessonPage.GetComponent<Image>().raycastTarget=true;
            var page=Panel("Reel",lessonPage,BL,38,27,884,486,PanelBlue);
            Panel("Top rail",page,TL,0,-4,884,4,Toasted);
            Label("Lesson title",page,TL,24,-58,316,39,"첫 황금탄 만들기",26,bold:true).color=Paper;
            lessonSpeed=Label("Reel status",page,TL,291,-58,420,39,"",16);
            lessonSpeed.color=mint;
            OptionButton("Close lesson",page,712,-57,148,38,"Esc   돌아가기",CloseLesson);
            lessonScreen=Rect("First golden round",page,TL,TL,new(24,-381),new(568,-75))
                .gameObject.AddComponent<RawImage>();
            lessonScreen.raycastTarget=false;
            var line=Panel("Film progress",page,TL,24,-385,544,4,KeyBlue);
            lessonBar=Panel("Film elapsed",line,BL,0,0,544,4,Toasted);
            lessonBar.pivot=BL;
            lessonBar.anchoredPosition=BL;
            ButtonRow(0,"Shift 꾹","드론에 줄을 걸어.","첫 조준은 이미 맞아 있어.\n드론을 향해 날아가자.");
            ButtonRow(1,"Space","미리 점프를 눌러.","날아가는 도중에 눌러 두면\n발차기 직후 위로 튀어 올라.");
            ButtonRow(2,"클릭 · E","공중에서 한 발!","1초 안에 다음 드론을 잡으면\n탄을 돌려받고 다음 발은 2배.");
            Label("Game keys",page,TL,24,-423,836,33,
                "WASD   이동           마우스 · 방향키   조준           R   장전           Esc   일시정지           F   전체 화면",16).color=Paper;
            playbackButton=OptionButton("Toggle reel",page,24,-469,170,37,"",ToggleReel);
            playbackKey=playbackButton.GetComponentInChildren<Text>();
            Label("Climb reminder",page,TL,210,-469,413,37,"건물에 줄을 걸고 흔들리다가 Shift를 놓으면 날아가.",16).color=SkyInk;
            lessonGo=OptionButton("Try controls",page,645,-469,215,37,"",TryLesson,true)
                .GetComponentInChildren<Text>();
            lessonPage.gameObject.SetActive(false);

            void ButtonRow(int index,string key,string title,string tip)
            {
                var row=Panel("Move "+index,page,TL,584,-173-index*106,276,98,FieldBlue);
                lessonStripes[index]=Panel("Cue",row,BL,0,0,4,98,KeyBlue).GetComponent<Image>();
                lessonKeys[index]=Label("Lesson key "+index,row,TL,16,-38,88,32,key,18,bold:true);
                Label("Lesson move",row,TL,106,-38,166,32,title,16).color=Paper;
                Label("Lesson note",row,TL,16,-92,254,54,tip,16).color=SkyInk;
            }
        }

        bool CanLearn => city && !titleSettings && !showingIntro && !passportPage.gameObject.activeSelf &&
            !postcard.gameObject.activeSelf &&
            (displayed==RunPhase.Intro || paused && inventoryPage.gameObject.activeInHierarchy &&
             !leaveDialog.gameObject.activeSelf || retryLesson.gameObject.activeInHierarchy && modalGroup.blocksRaycasts);

        void ShowLesson()
        {
            if(!CanLearn || lessonPage.gameObject.activeSelf) return;
            lessonPage.gameObject.SetActive(true);
            lessonPage.SetAsLastSibling();
            lessonGo.text=paused?"Enter   전투 계속":displayed==RunPhase.Intro?"Enter   게임 시작":"Enter   다시 도전";
            lessonFailed=lessonPaused=false;
            lessonOpened=Time.unscaledTime;
            lessonScreen.texture=menuTexture;
            lessonSpeed.text="시범 영상을 준비하고 있어.";
            playbackButton.gameObject.SetActive(false);
            UpdateLessonProgress(-1f);
            // A muted, on-demand clip. Until the first frame is decoded the
            // instructions and poster are already usable, including offline.
            lessonPlayer=lessonScreen.gameObject.AddComponent<VideoPlayer>();
            lessonPlayer.playOnAwake=false;
            lessonPlayer.isLooping=true;
            lessonPlayer.source=VideoSource.Url;
            lessonPlayer.renderMode=VideoRenderMode.APIOnly;
            lessonPlayer.audioOutputMode=VideoAudioOutputMode.None;
            lessonPlayer.timeUpdateMode=VideoTimeUpdateMode.UnscaledGameTime;
            lessonPlayer.errorReceived+=LessonError;
            string uri=Application.streamingAssetsPath.TrimEnd('/')+"/Training/golden.mp4";
            lessonPlayer.url=uri.Contains("://") ? uri : new System.Uri(uri).AbsoluteUri;
            lessonPlayer.Play();
        }

        void LessonError(VideoPlayer source,string _)
        {
            if (source!=lessonPlayer) return;
            lessonFailed=true;
            lessonSpeed.text="영상 없이도 오른쪽 순서대로 연습할 수 있어.";
            lessonScreen.texture=menuTexture;
            playbackButton.gameObject.SetActive(false);
            UpdateLessonProgress(-1f);
        }

        void UpdateLessonProgress(float seconds)
        {
            int index=seconds<0?-1:seconds<3.04f?0:seconds<5.96f?1:2;
            lessonBar.sizeDelta=new Vector2(Mathf.Round(Mathf.Clamp01(seconds/9f)*544),4);
            for(int i=0;i<lessonKeys.Length;i++)
            {
                Color color=i==2?Toasted:mint;
                lessonKeys[i].color=i==index?color:Paper;
                lessonStripes[i].color=i==index?color:KeyBlue;
            }
        }

        void ToggleReel()
        {
            if(!lessonPlayer || lessonFailed || !lessonPlayer.isPrepared || !playbackButton.gameObject.activeSelf) return;
            lessonPaused=!lessonPaused;
            if(lessonPaused) lessonPlayer.Pause();
            else lessonPlayer.Play();
            playbackKey.text=lessonPaused?"Space   재생":"Space   멈춤";
        }

        void CloseLesson()
        {
            if(!lessonPage || !lessonPage.gameObject.activeSelf) return;
            lessonScreen.texture=null;
            if(lessonPlayer)
            {
                lessonPlayer.errorReceived-=LessonError;
                lessonPlayer.Stop();
                Destroy(lessonPlayer);
                lessonPlayer=null;
            }
            lessonPage.gameObject.SetActive(false);
        }

        void TryLesson()
        {
            if(!lessonPage.gameObject.activeSelf) return;
            CloseLesson();
            if(paused) SetPaused(false);
            else if(displayed==RunPhase.Intro || retryLesson.gameObject.activeInHierarchy) StartFromStory();
        }

        bool LessonInput(Keyboard keys,bool escape)
        {
            if(!city || !lessonPage) return false;
            bool toggle=keys!=null && keys.hKey.wasPressedThisFrame;
            if(!lessonPage.gameObject.activeSelf)
            {
                if(!toggle || !CanLearn) return false;
                ShowLesson();
                return true;
            }
            if(escape || toggle) CloseLesson();
            else if(keys!=null && (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame)) TryLesson();
            else if(!lessonFailed && lessonPlayer)
            {
                if(lessonPlayer.isPrepared && lessonPlayer.texture && lessonPlayer.time>.001)
                {
                    if(!playbackButton.gameObject.activeSelf)
                    {
                        lessonSpeed.text="실제 플레이    /    0.4배속";
                        playbackButton.gameObject.SetActive(true);
                        playbackKey.text="Space   멈춤";
                    }
                    lessonScreen.texture=lessonPlayer.texture;
                    if(keys!=null && keys.spaceKey.wasPressedThisFrame) ToggleReel();
                    UpdateLessonProgress((float)lessonPlayer.time);
                }
                else if(!playbackButton.gameObject.activeSelf && Time.unscaledTime-lessonOpened>10f)
                {
                    LessonError(lessonPlayer,"");
                    lessonPlayer.Stop();
                }
            }
            return true;
        }
    }
}
