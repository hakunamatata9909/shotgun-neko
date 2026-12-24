using ShotgunNeko.Contracts;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    public sealed partial class MarketDisplay
    {
        static readonly string[] Keepsakes={
            "첫 날아차기","구름 산책","고철 수집가",
            "황금 60초","오늘도 만선","집사 찾았다!"
        };
        static readonly string[] Goals={
            "기계에 줄을 걸어 발차기 성공","착지 전에 공중 3연계 달성","골목 압축기 한 대 격파",
            "60초 도전에서 황금탄 3발 쏘고 완주","한 판에 황금 물고기 4마리 수집","새벽시장까지 살아남기"
        };
        static readonly string[] Dyes={"딸기","박하","포도","밤하늘"};
        RectTransform passportPage,receiptBook;
        Text titleBookLabel,receiptBookLabel,passportTally,passportDetail;
        readonly RawImage[] souvenirs=new RawImage[6];
        readonly Text[] stampNames=new Text[6],stampStates=new Text[6];
        readonly Text[] wearLabels=new Text[4];

        void BuildPassport()
        {
            var book=OptionButton("Stamp book",posterRoot,64,-47,149,35,"",OpenPassport);
            book.GetComponent<Image>().color=new Color32(8,30,46,211);
            titleBookLabel=book.GetComponentInChildren<Text>();
            titleBookLabel.color=SkyInk;
            receiptBook=OptionButton("View stamps",pageRoot,56,-59,390,38,"",OpenPassport);
            receiptBookLabel=receiptBook.GetComponentInChildren<Text>();
            passportPage=Panel("Cat passport",modal,BL,0,0,960,540,new Color32(5,18,31,221));
            passportPage.GetComponent<Image>().raycastTarget=true;
            var leaf=Panel("Keepsakes",passportPage,BL,62,26,836,488,PanelBlue);
            Panel("Flap",leaf,TL,0,-4,836,4,Toasted);
            Label("Book name",leaf,TL,26,-63,238,48,"네코의 도장첩",28,bold:true).color=Paper;
            passportTally=Label("Book count",leaf,TL,221,-61,97,40,"",19);
            Label("Book rule",leaf,TL,306,-61,333,40,"성공하거나 쓰러지면 도장을 받아.",15).color=SkyInk;
            passportTally.color=mint;
            OptionButton("Close passport",leaf,660,-58,150,38,"Esc    돌아가기",ClosePassport);
            var sheet=Resources.Load<Texture2D>("Daybreak/Market Stamps");
            if(sheet) sheet.mipMapBias=-.26f;
            for(int i=0;i<souvenirs.Length;i++)
            {
                var card=Panel("Keepsake "+i,leaf,TL,26+(i%3)*264,-196-i/3*129,256,121,FieldBlue);
                var icon=Rect("Stamp icon",card,BL,BL,new(12,42),new(82,112)).gameObject.AddComponent<RawImage>();
                icon.texture=sheet;
                // The die cuts in the centre column sit slightly left of the
                // mathematical grid. Use the transparent gutters as the cuts.
                float left=i%3==0 ? 0 : i%3==1 ? 493 : 1011;
                icon.uvRect=new Rect(left/1536f,(1-i/3)*.5f,510f/1536f,.5f);
                icon.raycastTarget=false;
                souvenirs[i]=icon;
                stampNames[i]=Label("Mark "+i,card,TL,94,-47,160,33,Keepsakes[i],19);
                stampStates[i]=Label("Seal "+i,card,TL,95,-72,153,24,"",15);
                Label("How "+i,card,BL,3,6,250,33,Goals[i],14,TextAnchor.MiddleCenter).color=Paper;
            }
            Label("Choose scarf",leaf,TL,26,-374,157,41,"목수건 고르기",20).color=Paper;
            passportDetail=Label("Scarf tip",leaf,TL,178,-373,625,38,"",15,TextAnchor.MiddleRight);
            passportDetail.color=SkyInk;
            for(int i=0;i<wearLabels.Length;i++)
            {
                int slot=i;
                var tab=OptionButton("Dye "+i,leaf,26+198*i,-460,190,78,"",()=>Wear(slot));
                Panel("Dye swatch",tab,TL,7,-24,176,17,MarketScarf.Sample(i,1));
                Panel("Edge stitch",tab,TL,155,-24,8,17,MarketScarf.Sample(i,2));
                wearLabels[i]=tab.GetComponentInChildren<Text>();
                wearLabels[i].rectTransform.offsetMax=new Vector2(190,52);
            }
            passportPage.gameObject.SetActive(false);
        }

        void DrawBookButton(bool result)
        {
            var page=journal.Passport;
            titleBookLabel.text=$"B    도장첩   {page.Count} / 6";
            if (!result) return;
            receiptBook.gameObject.SetActive(true);
            receiptBookLabel.color=page.Added>0 ? Toasted : SkyInk;
            receiptBookLabel.text=page.Added>0
                ? $"도장 {page.Added}개 획득!      B    도장첩 보기     {page.Count} / 6"
                : $"B    도장첩 보기      {page.Count} / 6";
        }

        bool CanOpenPassport => city && !titleSettings && !showingIntro && !showingEnding &&
            (displayed==RunPhase.Intro || receiptBook.gameObject.activeInHierarchy && modalGroup.blocksRaycasts);

        void OpenPassport()
        {
            if(!CanOpenPassport) return;
            passportPage.gameObject.SetActive(true);
            var page=journal.Passport;
            passportTally.text=$"{page.Count} / 6";
            for (int i=0;i<souvenirs.Length;i++)
            {
                bool seen=page.Has(i), recent=page.IsFresh(i) && displayed!=RunPhase.Intro;
                souvenirs[i].color=seen ? Color.white : new Color(.37f,.52f,.62f,.54f);
                stampNames[i].color=seen ? Paper : SkyInk;
                stampStates[i].text=recent?"새 도장!":seen?"획득":"도전 중";
                stampStates[i].color=recent ? Toasted : seen ? mint : SkyInk;
            }
            RefreshDyes();
        }

        void ClosePassport() => passportPage.gameObject.SetActive(false);

        void Wear(int index)
        {
            if (!passportPage.gameObject.activeSelf) return;
            var page=journal.Passport;
            if (!page.Pick(index,!player.ExternalInput))
            {
                passportDetail.text=$"{Dyes[index]} 목수건까지 도장 {MarketPassport.Required(index)-page.Count}개 남았어.";
                return;
            }
            player.DyeScarf(index);
            RefreshDyes();
        }

        void RefreshDyes()
        {
            var page=journal.Passport;
            passportDetail.text="도장 1개, 3개, 6개를 모으면 새로운 색이 열려.    1~4  선택";
            for (int i=0;i<wearLabels.Length;i++)
            {
                bool open=page.CanWear(i), active=page.Colour==i;
                wearLabels[i].text=Dyes[i]+(active?"   ·   착용 중":open?"   ·   입기":$"   ·   도장 {MarketPassport.Required(i)}개");
                wearLabels[i].color=active?Toasted:open?Paper:SkyInk;
            }
        }

        bool PassportInput(Keyboard keys,bool escape)
        {
            if (!city) return false;
            bool toggle=keys!=null && keys.bKey.wasPressedThisFrame;
            if (!passportPage.gameObject.activeSelf)
            {
                if (!toggle || !CanOpenPassport) return false;
                OpenPassport();
                return true;
            }
            if (escape || toggle) ClosePassport();
            else if (keys!=null)
            {
                if (keys.digit1Key.wasPressedThisFrame) Wear(0);
                if (keys.digit2Key.wasPressedThisFrame) Wear(1);
                if (keys.digit3Key.wasPressedThisFrame) Wear(2);
                if (keys.digit4Key.wasPressedThisFrame) Wear(3);
            }
            return true;
        }
    }
}
