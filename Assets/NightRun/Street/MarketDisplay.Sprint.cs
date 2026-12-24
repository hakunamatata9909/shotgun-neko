using ShotgunNeko.Contracts;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    public sealed partial class MarketDisplay
    {
        Text sprintCaption, routeCaption;
        RectTransform newMap;
        RectTransform leaveDialog, backToTitle;

        readonly Text[] splits=new Text[3];
        RectTransform splitRow;
        Text comparison;
        int comparedShots;

        void BuildPace()
        {
            comparison=Label("Live pace",districtPanel,BL,142,3,77,17,"",14,TextAnchor.MiddleRight);
            splitRow=Rect("Minute splits",pageRoot,BL,BL,new(504,24),new(893,63));
            for(int i=0;i<3;i++)
            {
                var tile=Panel("Split "+i,splitRow,BL,i*131,0,127,39,FieldBlue);
                splits[i]=Label("Time "+i,tile,BL,0,1,127,37,"",15,TextAnchor.MiddleCenter);
            }
            splitRow.gameObject.SetActive(false);
        }

        void DrawPace(int shots,int ghost)
        {
            if (!journal.Pace.HasOpponent)
            {
                comparison.text=shots>=3?"완주하자!":"목표 3발";
                comparison.color=shots>=3?mint:Toasted;
                return;
            }
            int delta=shots-ghost;
            comparison.text=delta>0?$"{delta}발 앞섬":delta<0?$"{-delta}발 뒤처짐":"동률";
            comparison.color=delta>0?mint:delta<0?Toasted:SkyInk;
        }

        void DrawSplits()
        {
            splitRow.gameObject.SetActive(true);
            var pace=journal.Pace;
            for(int i=0;i<3;i++)
            {
                int time=(i+1)*20;
                var label=splits[i];
                if (journal.Seconds+.001f<time)
                {
                    label.text=$"{time}초    —";
                    label.color=SkyInk;
                    continue;
                }
                int shots=pace.CurrentAt(time), delta=shots-pace.PreviousAt(time);
                string gap=!pace.HasOpponent?"":delta>0?$"  +{delta}":delta<0?$"  {delta}":"  =";
                label.text=$"{time}초   {shots}발{gap}";
                label.color=!pace.HasOpponent?Paper:delta>0?mint:delta<0?Toasted:SkyInk;
            }
        }

        void BuildSprint()
        {
            BuildPace();
            var entry = OptionButton("Golden minute",posterRoot,64,-474,249,38,"",StartSprint);
            entry.GetComponent<Image>().color = new Color32(11,45,62,240);
            entry.GetComponent<MarketChoice>().Highlight(HotBlue);
            sprintCaption = entry.GetComponentInChildren<Text>();
            sprintCaption.color = mint;
            backToTitle = OptionButton("Back to title",pageRoot,774,-459,119,42,"첫 화면",BackToTitle);
            backToTitle.gameObject.SetActive(false);

            newMap = OptionButton("Next map",pageRoot,504,-516,389,39,"",ChangeMap);
            newMap.GetComponent<Image>().color=new Color32(15,49,63,255);
            routeCaption = newMap.GetComponentInChildren<Text>();
            routeCaption.color=mint;
            newMap.gameObject.SetActive(false);

            OptionButton("Leave run",inventoryPage,26,-479,154,36,"첫 화면으로",() => ConfirmLeave(true));
            leaveDialog = Rect("Leave confirmation", pauseMenu, BL, TR, BL, BL);
            var backdrop = leaveDialog.gameObject.AddComponent<Image>();
            backdrop.color = new Color32(4,14,25,226);
            backdrop.raycastTarget = true;
            var dialog = Panel("Leave panel",leaveDialog,MID,-220,-99,440,198,PanelBlue);
            Panel("Exit stripe", dialog, TL,0,-4,440,4,Toasted);
            Label("Leave heading",dialog,TL,24,-66,392,40,"이번 판을 그만둘까?",25,TextAnchor.MiddleCenter,true).color = Paper;
            Label("Unsaved progress",dialog,TL,20,-102,400,30,"진행 중인 기록과 증강은 사라져.",17,TextAnchor.MiddleCenter).color = SkyInk;
            OptionButton("Quit to title",dialog,26,-173,176,43,"첫 화면으로",BackToTitle);
            OptionButton("Cancel leaving",dialog,212,-173,202,43,"Esc   돌아가기",() => ConfirmLeave(false),true);
            leaveDialog.gameObject.SetActive(false);
        }

        void ConfirmLeave(bool open)
        {
            leaveDialog.gameObject.SetActive(open);
            inventoryPage.gameObject.SetActive(!open);
        }

        void BackToTitle()
        {
            if (displayed == RunPhase.Combat && !paused) return;
            city.Run.TryReturnToTitle();
        }

        void ChangeMap()
        {
            if (newMap.gameObject.activeInHierarchy && !showingEnding)
                city.Run.TryStartNextRoute();
        }

        void StartSprint()
        {
            if (displayed == RunPhase.Intro && !titleSettings && !showingIntro)
                city.Run.TryStartSprint();
        }

        bool NavigationInput(Keyboard keyboard, bool escape)
        {
            if (!city || titleSettings) return false;
            if (leaveDialog && leaveDialog.gameObject.activeSelf)
            {
                if (escape) ConfirmLeave(false);
                return true;
            }
            if (newMap.gameObject.activeInHierarchy && keyboard!=null && keyboard.nKey.wasPressedThisFrame)
            {
                ChangeMap();
                return true;
            }
            if (escape && showingIntro)
            {
                PresentChapter(flow.Current);
                player.Sound?.StopScore();
                return true;
            }
            if (escape && backToTitle.gameObject.activeInHierarchy)
            {
                BackToTitle();
                return true;
            }
            if (displayed==RunPhase.Intro && !showingIntro && keyboard != null)
            {
                if (keyboard.gKey.wasPressedThisFrame) StartSprint();
                else if (keyboard.pKey.wasPressedThisFrame) BeginPrologue();
                else if (keyboard.tabKey.wasPressedThisFrame) ShowTitleSettings();
                else return false;
                return true;
            }
            return false;
        }

        void SprintReceipt(bool won)
        {
            pressureStamps.gameObject.SetActive(false);
            DrawSplits();
            if (won)
            {
                SetFrame(Extra,1);
                pageTitle.text = $"황금탄 {journal.GoldenShots}발!";
                if(journal.Pace.HasOpponent)
                    pageTip.text=$"20초마다 누적 발수와 이전 최고 기록의 차이를 봐.";
                else if(journal.GoldenShots>0)
                    pageTip.text="다시 도전하면 같은 시간의 내 기록과 겨뤄.";
                else pageTip.text="날아차기로 콤보 두 칸을 한 번에 채워 봐.";
            }
            pageNumber.text = "60초 황금탄 도전    /    노을시장";
            ledgerSummary.text = $"이번 도전   {journal.GoldenShots}발    /    완주 최고 {journal.BestSprint}발" +
                (journal.NewBest ? "    신기록!" : "");
            instructions.text = "다시 도전";
        }
    }
}
