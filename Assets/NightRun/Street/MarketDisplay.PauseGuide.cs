using UnityEngine;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    public sealed partial class MarketDisplay
    {
        RectTransform pauseGuide;
        Text inventoryHeading,guideGoal;

        void BuildPauseGuide()
        {
            pauseGuide=Rect("First combo",inventoryPage,TL,TL,new(24,-395),new(728,-110));
            guideGoal=Label("Guide goal",pauseGuide,TL,0,-36,704,36,"",18);
            guideGoal.color=Paper;
            Step(0,"Shift 꾹","드론에 줄 걸기","드론을 겨눈 채 가까워질 때까지 당기면 날아차기!",mint);
            Step(1,"Space","발차기로 도약","줄에 매달려 갈 때 미리 눌러 둬. 발차기 성공 후 바로 뛰어올라.",Paper);
            Step(2,"클릭 · E","공중에서 한 발","도약 후 1초 안에 한 기 더 잡으면 탄이 돌아오고 다음 발은 피해 2배.",Toasted);
        }

        void Step(int index,string key,string verb,string text, Color color)
        {
            var line=Panel("Combo step "+index,pauseGuide,TL,0,-117-index*82,704,76,FieldBlue);
            var plate=Panel("Shortcut",line,BL,14,14,104,48,color);
            Label("Input",plate,MID,-52,-24,104,48,key,19,TextAnchor.MiddleCenter).color=Midnight;
            Label("Move",line,BL,137,39,554,27,verb,19).color=color;
            Label("Explanation",line,BL,137,10,554,26,text,16).color=Paper;
        }

        void SetGuide(int owned)
        {
            bool empty=owned==0;
            bool sprint=city.Run.IsSprint;
            bool intro=empty && city.Run.Current.Stage==1;
            pauseGuide.gameObject.SetActive(intro);
            inventoryHeading.text=intro ? "첫 황금탄을 만드는 법" : "보유 증강";
            if (!empty) return;
            guideGoal.text=sprint ?
                $"60초 황금탄 도전     황금탄 {journal.GoldenShots}발 발사    /    완주 최고 {journal.BestSprint}발" :
                "날아차기 2점에 처치 1점. 4초 안에 3점을 모으면 황금탄을 얻어.";
            if (sprint && journal.Pace.HasOpponent)
                guideGoal.text=$"완주 최고 {journal.Pace.PreviousTotal}발     이 시각 {journal.Pace.PreviousAt(journal.Seconds)}발     이번 도전 {journal.GoldenShots}발";
            noOwnedUpgrades.text=sprint ? "이 도전에서는 증강 없이 황금탄을 쏜 횟수로 겨뤄." :
                "아직 증강이 없어. 초록 기둥을 따라가서 캣닢을 찾아 봐.";
        }

        static void FitOwned(OwnedUpgrade item,int slot,bool compact)
        {
            // Avoid scaling Korean glyphs to a fractional size. At most ten choices
            // are available in the campaign, while a review can grant all fourteen.
            int h=compact ? 44 : 60;
            item.row.sizeDelta=new(346,h);
            item.row.anchoredPosition=new(197+(slot%2)*358,compact ? -131-(slot/2)*46 : -143-(slot/2)*64);
            item.name.fontSize=compact ? 15 : 17;
            item.detail.fontSize=compact ? 12 : 14;
            item.name.rectTransform.anchoredPosition=new(198,compact ? 34 : 48);
            item.detail.rectTransform.anchoredPosition=new(198,compact ? 14 : 19);
            item.icon.anchoredPosition=new(29,h*.5f);
            item.icon.sizeDelta=Vector2.one*(compact ? 37 : 46);
        }
    }
}

