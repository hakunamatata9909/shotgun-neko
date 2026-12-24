using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    public sealed partial class MarketDisplay
    {
        static readonly Color32 PanelBlue = new(10, 31, 47, 252);
        static readonly Color32 KeyBlue = new(30, 63, 79, 255);
        static readonly Color32 HotBlue = new(43, 102, 113, 255);
        static readonly Color32 FieldBlue = new(16, 43, 58, 255);
        static readonly string[] optionNames =
        {
            "화면 해상도", "마우스 감도", "상하 반전", "카메라 연출", "효과음", "배경 음악", "첫 골목 도움말"
        };
        static readonly string[] optionTips =
        {
            "느리면 해상도를 낮춰 봐. 글자 크기는 유지돼.",
            "한 번 움직일 때 시선이 돌아가는 속도야.",
            "켜면 마우스를 위로 밀 때 아래를 봐.",
            "흔들림과 줌, 발차기 시점, 이야기 전환 효과를 조절해.",
            "기계의 공격 예고와 타격음, 시장 소리를 조절해.",
            "음악을 끄려면 0%까지 낮춰 줘.",
            "조작 안내만 숨겨. 체력과 캣닢 위치는 계속 보여."
        };
        readonly Text[] settingsValues = new Text[optionNames.Length];
        readonly Image[] settingsLines = new Image[optionNames.Length];
        RectTransform optionsPage, inventoryPage, tabToInventory;
        MarketPreferences preferences;
        bool titleSettings, optionsDirty;
        int selectedLine;
        Text settingsHelp, settingsExit;

        RectTransform OptionButton(string name, Transform parent, float x, float y, float w, float h,
            string caption, Action clicked, bool accent = false)
        {
            var target = Panel(name, parent, TL, x, y, w, h, accent ? Toasted : KeyBlue);
            target.GetComponent<Image>().raycastTarget = true;
            var choice = target.gameObject.AddComponent<MarketChoice>();
            choice.Bind(clicked);
            choice.Highlight(accent ? Paper : HotBlue);
            Label(name + " caption", target, BL, 0, 1, w, h, caption, 16, TextAnchor.MiddleCenter, accent)
                .color = accent ? Midnight : Paper;
            return target;
        }

        void BuildSettings()
        {
            optionsPage = Panel("Settings", pauseMenu, MID, -376, -246, 752, 492, PanelBlue);
            var body = optionsPage;
            Panel("Options trim", body, TL, 0, -4, 752, 4, Toasted);
            Label("Settings heading", body, TL, 27, -61, 355, 44, "조작과 설정", 28, bold: true).color = Paper;
            tabToInventory = OptionButton("Show inventory", body, 546, -60, 180, 38,
                "Tab   보유 증강", () => OpenSettings(false));

            Panel("Input guide", body, TL, 26, -395, 282, 314, FieldBlue);
            string[] keys = { "WASD", "마우스", "좌클릭", "R", "Shift 꾹", "Space", "1  2  3", "Esc" };
            string[] actions = { "이동", "조준 · 방향키도 가능", "발사 · E도 가능", "재장전", "로프 걸기", "점프 · 발차기 후 도약", "증강 선택", "멈춤 · 계속하기" };
            for (int i = 0; i < keys.Length; i++)
            {
                float y = -123 - i * 37;
                Panel("Key background", body, TL, 39, y, 83, 29, KeyBlue);
                Label("Key legend", body, TL, 39, y + 1, 83, 29, keys[i], 15, TextAnchor.MiddleCenter).color = mint;
                Label("Key use", body, TL, 134, y + 1, 169, 29, actions[i], 15).color = Paper;
            }

            for (int i = 0; i < optionNames.Length; i++)
            {
                int row = i;
                float y = -122 - 45 * i;
                var line = Panel("Setting " + row, body, TL, 326, y, 400, 41, FieldBlue);
                settingsLines[row] = line.GetComponent<Image>();
                settingsLines[row].raycastTarget = true;
                line.gameObject.AddComponent<MarketChoice>().Bind(() => SelectSetting(row));
                Label("Label", line, BL, 13, 1, 151, 39, optionNames[row], 16).color = Paper;
                OptionButton("Decrease " + row, line, 169, -37, 36, 33, "<", () => AdjustSetting(row, -1));
                settingsValues[row] = Label("Value " + row, line, BL, 206, 1, 151, 39,
                    "", 16, TextAnchor.MiddleCenter);
                OptionButton("Increase " + row, line, 358, -37, 36, 33, ">", () => AdjustSetting(row, 1));
            }

            settingsHelp = Label("Selected setting", body, TL, 27, -432, 700, 31, "", 15);
            settingsHelp.color = SkyInk;
            OptionButton("Reset options", body, 26, -479, 124, 36, "기본값 복원", ResetSettings);
            Label("Navigate options", body, TL, 161, -479, 342, 36, "방향키로 선택 · 좌우로 변경", 14).color = SkyInk;
            var close = OptionButton("Close settings", body, 546, -479, 180, 36, "", CloseSettings, true);
            settingsExit = close.GetComponentInChildren<Text>();
            optionsPage.gameObject.SetActive(false);
        }

        void ShowTitleSettings()
        {
            if (displayed != Contracts.RunPhase.Intro || showingIntro) return;
            titleSettings = true;
            pauseMenu.gameObject.SetActive(true);
            OpenSettings(true);
        }

        void OpenSettings(bool open)
        {
            optionsPage.gameObject.SetActive(open);
            inventoryPage.gameObject.SetActive(!open);
            if (!open) { SaveOptions(); return; }
            tabToInventory.gameObject.SetActive(!titleSettings);
            settingsExit.text = titleSettings ? "Esc   돌아가기" : "Esc   계속하기";
            SelectSetting(0);
            UpdateOptions();
        }

        void CloseSettings()
        {
            SaveOptions();
            if (!titleSettings) { SetPaused(false); return; }
            titleSettings = false;
            pauseMenu.gameObject.SetActive(false);
            OpenSettings(false);
        }

        void SaveOptions()
        {
            if (!optionsDirty) return;
            preferences.Save();
            optionsDirty = false;
        }

        void ApplyOptions()
        {
            player.SetViewControls(preferences.sensitivity / 100f,
                preferences.motion == 0 ? 0f : preferences.motion == 1 ? .34f : 1f, preferences.invert);
            var sound = city ? city.Sounds : player.Sound;
            if (sound) sound.SetMix(preferences.effects / 10f, preferences.music / 10f);
            if (SetWorldHeight(preferences.height)) return;
            if (texture) preferences.height = texture.height;
            else if (SetWorldHeight(360)) preferences.height = 360;
            else Debug.LogError("게임 화면을 만들 수 없습니다.");
        }

        void UpdateOptions()
        {
            settingsValues[0].text = $"{preferences.height * 16 / 9} × {preferences.height}";
            settingsValues[1].text = $"{preferences.sensitivity}%";
            settingsValues[2].text = preferences.invert ? "켜기" : "끄기";
            settingsValues[3].text = preferences.motion switch { 0 => "끄기", 1 => "약하게", _ => "기본" };
            settingsValues[4].text = preferences.effects * 10 + "%";
            settingsValues[5].text = preferences.music * 10 + "%";
            settingsValues[6].text = preferences.hints ? "켜기" : "끄기";
        }

        void ResetSettings()
        {
            preferences = new MarketPreferences();
            ApplyOptions();
            UpdateOptions();
            optionsDirty = true;
        }

        void SelectSetting(int row)
        {
            selectedLine = (row + settingsValues.Length) % settingsValues.Length;
            for (int i = 0; i < settingsLines.Length; i++)
            {
                settingsLines[i].color = i == selectedLine ? new Color32(35, 77, 91, 255) : FieldBlue;
                settingsValues[i].color = i == selectedLine ? Toasted : mint;
            }
            settingsHelp.text = optionTips[selectedLine];
        }

        void AdjustSetting(int row, int direction)
        {
            SelectSetting(row);
            switch (row)
            {
                case 0: preferences.height = Mathf.Clamp(preferences.height + 180 * direction, 360, 720); break;
                case 1: preferences.sensitivity = Mathf.Clamp(preferences.sensitivity + 10 * direction, 30, 220); break;
                case 2: preferences.invert = !preferences.invert; break;
                case 3: preferences.motion = Mathf.Clamp(preferences.motion + direction, 0, 2); break;
                case 4: preferences.effects = Mathf.Clamp(preferences.effects + direction, 0, 10); break;
                case 5: preferences.music = Mathf.Clamp(preferences.music + direction, 0, 10); break;
                case 6: preferences.hints = !preferences.hints; break;
            }
            ApplyOptions();
            UpdateOptions();
            optionsDirty = true;
        }

        bool SettingsInput(Keyboard keys, bool escape)
        {
            if (!paused && !titleSettings) return false;
            if (escape) { CloseSettings(); return true; }
            if (keys == null) return true;
            if (paused && keys.tabKey.wasPressedThisFrame)
            {
                OpenSettings(!optionsPage.gameObject.activeSelf);
                return true;
            }
            if (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame)
            {
                CloseSettings();
                return true;
            }
            if (!optionsPage.gameObject.activeSelf) return true;
            if (keys.upArrowKey.wasPressedThisFrame) SelectSetting(selectedLine - 1);
            if (keys.downArrowKey.wasPressedThisFrame) SelectSetting(selectedLine + 1);
            if (keys.leftArrowKey.wasPressedThisFrame) AdjustSetting(selectedLine, -1);
            if (keys.rightArrowKey.wasPressedThisFrame) AdjustSetting(selectedLine, 1);
            return true;
        }
    }
}
