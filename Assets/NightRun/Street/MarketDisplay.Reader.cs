using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    public sealed partial class MarketDisplay
    {
        static readonly float[] IntroBeats={0f,2.25f,4.6f,7f};
        static readonly float[] EndBeats={0f,2.05f,3.55f,5.75f};
        readonly RawImage[] shutters=new RawImage[3];
        readonly Image[] progressBars=new Image[3];
        RectTransform reader;
        Text holdLabel, nextLabel;
        float frozenAt, curtainTime;
        bool holding,openingShutters;
        UnityEngine.Rect outgoing;
        float[] Beats => showingIntro ? IntroBeats : EndBeats;
        float StoryClock => holding ? frozenAt : Time.unscaledTime-panelTime;

        void BuildReader()
        {
            reader=Rect("Story controls",pageRoot,BL,TR,BL,BL);
            OptionButton("Earlier panel",reader,504,-337,108,36,"‹   이전",()=>StepPanel(-1));
            holdLabel=OptionButton("Hold panel",reader,619,-337,161,36,"",HoldPanel)
                .GetComponentInChildren<Text>();
            nextLabel=OptionButton("Later panel",reader,787,-337,108,36,"",()=>StepPanel(1))
                .GetComponentInChildren<Text>();
            for(int i=0;i<3;i++)
            {
                var rail=Panel("Chapter "+i,reader,BL,504+i*133,415,125,4,KeyBlue);
                progressBars[i]=Panel("Reading "+i,rail,BL,0,0,125,4,Toasted).GetComponent<Image>();
                var slab=Rect("Market shutter "+i,pageImage.transform,TL,TL,BL,BL);
                var veil=slab.gameObject.AddComponent<RawImage>();
                veil.raycastTarget=false;
                shutters[i]=veil;
                Panel("Brass edge",slab,BL,0,0,Mathf.Round((i+1)*380f/3f)-Mathf.Round(i*380f/3f),4,
                    i==1 ? Toasted : mint);
            }
            HideReader();
        }

        void HideReader()
        {
            holding=false;
            reader.gameObject.SetActive(false);
            ClearShutters();
        }

        void ClearShutters()
        {
            openingShutters=false;
            foreach (var shutter in shutters)
            {
                shutter.gameObject.SetActive(false);
                shutter.texture=null;
            }
        }

        bool UsingPreviousPanel(Texture image) =>
            image && openingShutters && shutters[0].texture==image;

        void TurnPanel(int index)
        {
            if (panelIndex<0)
            {
                holding=false;
                frozenAt=0f;
                reader.gameObject.SetActive(true);
                holdLabel.text="Space   멈춤";
            }
            else if (preferences.motion!=0 && pageImage.texture)
            {
                // Use the old panel itself. Only a rectangular crop is revealed,
                // with a 1:1 match between the drawn and sampled region.
                outgoing=pageImage.uvRect;
                curtainTime=Time.unscaledTime;
                openingShutters=true;
                foreach(var shutter in shutters) shutter.texture=pageImage.texture;
            }
            nextLabel.text=index==2 ? "처음   ›" : "다음   ›";
            DrawProgress(Beats[index]);
            AnimateShutters();
        }

        void AnimateShutters()
        {
            if (!openingShutters) return;
            float elapsed=Time.unscaledTime-curtainTime;
            float stagger=preferences.motion==1?.012f:.035f;
            if (elapsed>.19f+2*stagger)
            {
                ClearShutters();
                return;
            }
            for(int i=0;i<shutters.Length;i++)
            {
                float t=Mathf.SmoothStep(1f,0f,Mathf.Clamp01((elapsed-i*stagger)/.19f));
                float h=Mathf.Round(380*t);
                var wall=shutters[i];
                wall.gameObject.SetActive(h>=4);
                if (h<4) continue;
                float left=Mathf.Round(i*380f/3f), right=Mathf.Round((i+1)*380f/3f);
                wall.rectTransform.offsetMin=new Vector2(left,-h);
                wall.rectTransform.offsetMax=new Vector2(right,0);
                wall.uvRect=new UnityEngine.Rect(outgoing.x+left/380* outgoing.width,
                    outgoing.yMax-h/380*outgoing.height,(right-left)/380*outgoing.width,h/380*outgoing.height);
            }
        }

        void DrawProgress(float elapsed)
        {
            var beats=Beats;
            for(int i=0;i<progressBars.Length;i++)
            {
                float fraction=Mathf.InverseLerp(beats[i],beats[i+1],elapsed);
                progressBars[i].rectTransform.sizeDelta=new Vector2(Mathf.Round(fraction*125f),4f);
            }
        }

        void StepPanel(int step)
        {
            if (!showingIntro && !showingEnding) return;
            int index=(panelIndex+step+3)%3;
            // A manual turn always leaves enough time to read this panel.
            frozenAt=Beats[index];
            holding=true;
            holdLabel.text="Space   재생";
            ShowPanel(index);
            DrawProgress(frozenAt);
        }

        void HoldPanel()
        {
            if (!showingIntro && !showingEnding) return;
            if (holding) panelTime=Time.unscaledTime-frozenAt;
            else frozenAt=Mathf.Min(StoryClock,Beats[panelIndex+1]-.001f);
            holding=!holding;
            holdLabel.text=holding?"Space   재생":"Space   멈춤";
        }

        void ReadPanel()
        {
            var keys=Keyboard.current;
            if(keys!=null)
            {
                if (keys.leftArrowKey.wasPressedThisFrame) StepPanel(-1);
                else if (keys.rightArrowKey.wasPressedThisFrame) StepPanel(1);
                else if (keys.spaceKey.wasPressedThisFrame) HoldPanel();
            }
            float elapsed=StoryClock;
            var beats=Beats;
            if (elapsed>=beats[3])
            {
                if (showingIntro) PresentChapter(flow.Current);
                else ShowReceipt(true);
                return;
            }
            ShowPanel(elapsed<beats[1]?0:elapsed<beats[2]?1:2);
            DrawProgress(elapsed);
            AnimateShutters();
        }
    }
}
