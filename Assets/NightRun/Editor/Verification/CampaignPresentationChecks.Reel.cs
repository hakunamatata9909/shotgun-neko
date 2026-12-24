using System.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace ShotgunNeko.Night.Editor
{
    public static partial class CampaignPresentationChecks
    {
        static IEnumerator VerifyLesson(bool paused)
        {
            var initial=city.Flow.Current.Phase;
            float frozen=city.Run.TimeRemaining;
            var screen=Item("First golden round").GetComponent<RawImage>();
            Check(!screen.GetComponent<VideoPlayer>(),"A06 tutorial has no player until requested");
            Click(paused?"Study in pause":"Learn controls");
            yield return null;
            Check(Item("Control lesson").gameObject.activeInHierarchy && screen.texture,
                "A06 no blank frame before local video decode");
            var decoder=screen.GetComponent<VideoPlayer>();
            double limit=EditorApplication.timeSinceStartup+8;
            while(decoder && decoder.time<.6 && EditorApplication.timeSinceStartup<limit &&
                !Read("Reel status").Contains("없이도")) yield return null;
            Capture(paused?"lesson-in-pause":"lesson");
            Check(Read("Reel status").Contains("0.4") && decoder && decoder.time>.4 &&
                screen.texture==decoder.texture,"A06 local lesson decoded using unscaled time");
            Click("Toggle reel");
            yield return null;
            Check(Read("Toggle reel caption").Contains("재생") && decoder.isPaused,"A06 pause demonstration independently");
            Click("Toggle reel");
            yield return null;
            Check(Read("Toggle reel caption").Contains("멈춤"),"A06 restart demonstration");
            Click("Close lesson");
            yield return null;
            Check(!screen.GetComponent<VideoPlayer>() && !screen.texture &&
                !Item("Control lesson").gameObject.activeSelf && city.Flow.Current.Phase==initial &&
                (!paused || (Time.timeScale==0 && frozen==city.Run.TimeRemaining)),
                "A06 leave the lesson in the original state and release the decoder");
        }
    }
}
