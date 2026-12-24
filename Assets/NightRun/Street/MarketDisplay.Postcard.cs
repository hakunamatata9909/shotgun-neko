using ShotgunNeko.Contracts;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace ShotgunNeko.Night
{
    public sealed partial class MarketDisplay
    {
        RectTransform souvenirKey, postcard, postcardPrint, savePostcard;
        Text cardRoute, cardStatus, cardTitle, cardChallenge, saveTip;
        RawImage postcardPhoto, cardEmblem;
        readonly Text[] cardScores=new Text[4];
#if UNITY_WEBGL && !UNITY_EDITOR
        float nextSave;
#endif

        void BuildPostcard()
        {
            souvenirKey=OptionButton("View postcard",pageRoot,698,-59,197,38,"C    기록 엽서",OpenPostcard);
            souvenirKey.GetComponentInChildren<Text>().color=mint;
            souvenirKey.gameObject.SetActive(false);
            postcard=Panel("Postcard",viewport,BL,0,0,960,540,new Color32(3,16,29,255));
            postcard.GetComponent<Image>().raycastTarget=true;

            var sheet=postcardPrint=Panel("Record card",postcard,TL,64,-480,832,468,Paper);
            Panel("Ink field",sheet,BL,5,5,822,458,Midnight);
            Panel("Paper edge",sheet,BL,5,452,822,11,Toasted);
            Panel("Photo paper",sheet,BL,25,71,361,361,Paper);
            postcardPhoto=Rect("Run illustration",sheet,BL,BL,new(30,76),new(381,427))
                .gameObject.AddComponent<RawImage>();
            postcardPhoto.raycastTarget=false;
            cardStatus=Label("Run outcome",sheet,BL,15,13,381,51,"",19,TextAnchor.MiddleCenter);
            cardStatus.color=Paper;

            Label("Postmark",sheet,TL,412,-66,286,39,"샷건 네코    /    SHOTGUN NEKO",17).color=Toasted;
            cardRoute=Label("Destination",sheet,TL,412,-108,280,39,"",18);
            cardRoute.color=mint;
            cardEmblem=Rect("Postage",sheet,TL,TL,new(698,-131),new(806,-23))
                .gameObject.AddComponent<RawImage>();
            cardEmblem.raycastTarget=false;
            cardEmblem.texture=souvenirs[0].texture;
            Panel("Divider",sheet,TL,412,-145,392,2,KeyBlue);
            cardTitle=Label("Market nickname",sheet,TL,410,-218,398,72,"",36,bold:true);
            cardTitle.color=Paper;
            string[] stats={"황금탄 발사","최고 공중 연계","날아차기","기계 처치"};
            for (int i=0;i<4;i++)
            {
                var frame=Panel("Postcard score",sheet,TL,412+200*(i%2),-300-85*(i/2),192,78,FieldBlue);
                Label("Category",frame,TL,13,-33,166,27,stats[i],16).color=SkyInk;
                cardScores[i]=Label("Postcard value "+i,frame,BL,12,6,165,42,"",26,TextAnchor.MiddleRight,true);
                cardScores[i].color=i==0 ? Toasted : Paper;
            }
            cardChallenge=Label("Route detail",sheet,BL,412,15,393,49,"",17);
            cardChallenge.color=mint;
            OptionButton("Close postcard",postcard,64,-529,151,38,"Esc   돌아가기",ClosePostcard);
            saveTip=Label("Save tip",postcard,TL,232,-529,472,38,"",15);
            saveTip.color=SkyInk;
            savePostcard=OptionButton("Save postcard",postcard,728,-529,168,38,"S    PNG 저장",SavePrint,true);
            postcard.gameObject.SetActive(false);
        }

        // A local souvenir. Its caption is derived from this run, never from
        // a previous best. The card is separate from the persistent stamp collection.
        void OpenPostcard()
        {
            if (!souvenirKey.gameObject.activeInHierarchy || !modalGroup.blocksRaycasts ||
                passportPage.gameObject.activeSelf || postcard.gameObject.activeSelf) return;
            bool sprint=city.Run.IsSprint, won=displayed==RunPhase.Cleared;
            int seconds=Mathf.FloorToInt(journal.Seconds+.001f);
            var clock=$"{seconds/60:00}:{seconds%60:00}";
            cardStatus.text=(sprint ? (won?"60초 완주":"도전 종료") : (won?"집사 구출 성공":"수색 중단"))+"     /     "+clock;
            cardRoute.text=sprint?"60초 황금탄 도전    ·    노을시장":
                $"지도 {city.Run.RouteNumber:00}     /     {journal.Stage:00}번째 골목";
            int air=player.BestAirChain;
            int icon;
            (cardTitle.text,icon)=
                sprint && won && journal.GoldenShots>=3 ? ("황금빛 질주",3) :
                !sprint && journal.Bosses>=5 ? ("압축기 완전 정복",2) :
                !sprint && city.FishCaught>=4 ? ("오늘도 만선",4) :
                !sprint && won ? ("집사 구출 대장",5) :
                air>=5 ? ("옥상 곡예사",1) :
                journal.Bosses>0 ? ("고철 수집가",2) :
                air>=3 ? ("구름 산책자",1) :
                journal.Kicks>0 ? ("날아차기 선수",0) :
                sprint && won ? ("노을시장 완주자",3) :
                ("골목 탐험가",1);
            cardEmblem.uvRect=souvenirs[icon].uvRect;
            cardScores[0].text=journal.GoldenShots+"발";
            cardScores[1].text=air+"연계";
            cardScores[2].text=journal.Kicks+"회";
            cardScores[3].text=journal.Kills+"대";
            if(sprint)
            {
                string At(int at) => seconds<at ? "—" : journal.Pace.CurrentAt(at)+"발";
                cardChallenge.text=$"20초  {At(20)}       40초  {At(40)}       60초  {At(60)}";
            }
            else cardChallenge.text=$"압축기 {journal.Bosses}대 격파     /     황금 물고기 {city.FishCaught}마리";
            postcardPhoto.texture=pageImage.texture;
            postcardPhoto.uvRect=pageImage.uvRect;
            postcard.gameObject.SetActive(true);
            postcard.SetAsLastSibling();
            bool canSave=false;
#if UNITY_WEBGL && !UNITY_EDITOR
            canSave=NekoPrintAvailable()!=0;
#endif
            savePostcard.gameObject.SetActive(canSave);
            saveTip.text=canSave?"그림과 이번 판 기록만 이 기기에 저장해.":"이 화면을 캡처해서 기록을 남길 수 있어.";
        }

        void ClosePostcard()
        {
            postcard.gameObject.SetActive(false);
            postcardPhoto.texture=null;
#if UNITY_WEBGL && !UNITY_EDITOR
            nextSave=0f;
#endif
        }

        bool PostcardInput(Keyboard keys,bool escape)
        {
            if(!city || !postcard)return false;
            bool toggle=keys!=null && keys.cKey.wasPressedThisFrame;
            if(!postcard.gameObject.activeSelf)
            {
                if(!toggle || !souvenirKey.gameObject.activeInHierarchy || passportPage.gameObject.activeSelf) return false;
                OpenPostcard();
                return true;
            }
            if(escape || toggle)ClosePostcard();
            else if(keys!=null && keys.sKey.wasPressedThisFrame)SavePrint();
            return true;
        }

        void SavePrint()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if(!savePostcard.gameObject.activeInHierarchy || Time.unscaledTime<nextSave) return;
            nextSave=Time.unscaledTime+.7f;
            var bytes=CapturePostcard();
            bool saved=bytes!=null && NekoPrintCard(bytes,bytes.Length)!=0;
            saveTip.text=saved?"저장이 막히면 화면 캡처로 남겨 줘.":"이 창에서는 화면 캡처로 남길 수 있어.";
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int NekoPrintAvailable();
        [DllImport("__Internal")] static extern int NekoPrintCard(byte[] png,int length);
#endif

        // Render a copy of just the print, independent of CSS size, letterboxing,
        // gameplay resolution, menu controls and the WebGL back buffer lifetime.
        public byte[] CapturePostcard()
        {
            if(!postcardPrint || !postcardPrint.gameObject.activeInHierarchy)return null;
            const int width=1664,height=936;
            var previous=RenderTexture.active;
            var rig=new GameObject("Postcard capture");
            var target=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var paper=new Texture2D(width,height,TextureFormat.RGB24,false);
            var view=rig.AddComponent<Camera>();
            view.enabled=false;
            try
            {
                rig.transform.position=Vector3.down*3000f;
                view.targetTexture=target;
                view.orthographic=true;
                view.orthographicSize=height*.5f;
                view.clearFlags=CameraClearFlags.SolidColor;
                view.backgroundColor=Midnight;
                view.cullingMask=1<<5;
                view.farClipPlane=6f;
                view.allowHDR=view.allowMSAA=false;

                var output=new GameObject("Postcard sheet",typeof(RectTransform),typeof(Canvas)).GetComponent<Canvas>();
                output.transform.SetParent(rig.transform,false);
                output.renderMode=RenderMode.ScreenSpaceCamera;
                output.worldCamera=view;
                output.planeDistance=2;
                output.pixelPerfect=true;
                output.scaleFactor=2;
                var clone=Instantiate(postcardPrint,output.transform,false);
                clone.anchorMin=clone.anchorMax=MID;
                clone.anchoredPosition=Vector2.zero;
                foreach(var item in output.GetComponentsInChildren<Transform>()) item.gameObject.layer=5;
                Canvas.ForceUpdateCanvases();
                view.Render();
                RenderTexture.active=target;
                paper.ReadPixels(new UnityEngine.Rect(0,0,width,height),0,0,false);
                var strip=paper.GetPixel(1140,916);
                if(strip.r<.4f || strip.g<.24f)return null;
                return ImageConversion.EncodeToPNG(paper);
            }
            finally
            {
                RenderTexture.active=previous;
                view.targetTexture=null;
                rig.SetActive(false);
                RenderTexture.ReleaseTemporary(target);
                Destroy(paper);
                Destroy(rig);
            }
        }
    }
}
