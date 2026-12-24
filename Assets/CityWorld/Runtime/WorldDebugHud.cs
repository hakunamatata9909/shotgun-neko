using ShotgunNeko.Contracts;
using ShotgunNeko.Night;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ShotgunNeko.World
{
    /// <summary>
    /// A06 HUD의 테스트 대역. A의 실제 HUD가 IRunFlow만으로 붙을 수 있을 때까지 B 씬을 조작하기 위한 임시 화면이다.
    /// 표시 중인 offerId로만 선택을 요청한다.
    /// </summary>
    public sealed class WorldDebugHud : MonoBehaviour
    {
        [SerializeField] CityWorld world;
        GUIStyle label, banner, choice;

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !world) return;
            var flow = world.Flow;
            var state = flow.Current;
            bool confirm = keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame;
            if (state.Phase == RunPhase.ChoosingUpgrade && state.Offer != null)
            {
                if (confirm || keyboard.digit1Key.wasPressedThisFrame) flow.TryChooseUpgrade(state.Offer.Id, 0);
                else if (keyboard.digit2Key.wasPressedThisFrame) flow.TryChooseUpgrade(state.Offer.Id, 1);
                else if (keyboard.digit3Key.wasPressedThisFrame) flow.TryChooseUpgrade(state.Offer.Id, 2);
            }
            else if (confirm && state.Phase != RunPhase.Combat) flow.TryStartRun();
        }

        void OnGUI()
        {
            if (!world) return;
            if (label == null)
            {
                var font = Resources.Load<Font>("Market Gothic");
                if (!font) font = GUI.skin.font;
                label = new GUIStyle(GUI.skin.label) { font = font, fontSize = 18, richText = true };
                banner = new GUIStyle(label) { fontSize = 30, alignment = TextAnchor.MiddleCenter };
                choice = new GUIStyle(GUI.skin.button) { font = font, fontSize = 16, wordWrap = true };
            }
            var state = world.Flow.Current;
            var enemies = world.Enemies;
            GUI.Label(new Rect(16, 12, 900, 28),
                $"스테이지 {state.Stage:00}/{world.Run.FinalStage:00}   웨이브 {state.Wave:00}   남은 시간 {Mathf.CeilToInt(world.Run.TimeRemaining)}초" +
                $"   적 {enemies.LiveCount}   츄르 {world.Rewards.TreatCount}" +
                (world.Rewards.CatnipCount > 0 ? $"   캣닢 {world.Rewards.CatnipCount}개" : ""), label);
            GUI.Label(new Rect(16, 40, 900, 28), world.Socket.StatusLine, label);
            var center = new Rect(0, Screen.height * .5f - 70, Screen.width, 140);
            switch (state.Phase)
            {
                case RunPhase.Intro: GUI.Label(center, "간식 시간이 지났다\n<size=18>Enter  /  골목으로</size>", banner); break;
                case RunPhase.GameOver: GUI.Label(center, "고양이가 쓰러졌다\n<size=18>Enter  /  다시 시작</size>", banner); break;
                case RunPhase.Cleared: GUI.Label(center, "주인을 되찾았다\n<size=18>Enter  /  다시 플레이</size>", banner); break;
                case RunPhase.ChoosingUpgrade:
                    DrawChoices(state.Offer);
                    break;
                case RunPhase.Combat:
                    GUI.DrawTexture(new Rect(Screen.width * .5f - 2, Screen.height * .5f - 2, 4, 4), Texture2D.whiteTexture);
                    break;
            }
        }

        void DrawChoices(UpgradeOffer offer)
        {
            var header = new Rect(0, Screen.height * .5f - 116, Screen.width, 72);
            GUI.Label(header, $"캣닢을 찾았다\n<size=16>이번 웨이브 {world.Run.CatnipRewardsChosen + 1}/2 · 클릭 또는 1·2·3으로 선택</size>", banner);
            if (offer == null) return;
            float width = Mathf.Min(300, (Screen.width - 24f - 12f * (offer.Options.Count - 1)) / offer.Options.Count);
            float first = (Screen.width - width * offer.Options.Count - 12 * (offer.Options.Count - 1)) * .5f;
            for (int i = 0; i < offer.Options.Count; i++)
            {
                var option = offer.Options[i];
                var (name, detail) = MarketDisplay.DescribeUpgrade(option, world.Socket.Player.GetUpgradeLevel(option.Kind));
                var card = new Rect(first + i * (width + 12), Screen.height * .5f - 36, width, 112);
                if (GUI.Button(card, $"{i + 1}  {name}\n\n{detail}", choice))
                {
                    world.Flow.TryChooseUpgrade(offer.Id, i);
                    return;
                }
            }
        }
    }
}
