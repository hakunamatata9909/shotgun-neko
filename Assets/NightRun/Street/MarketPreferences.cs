using System;
using UnityEngine;

namespace ShotgunNeko.Night
{
    [Serializable]
    internal sealed class MarketPreferences
    {
        const string Key = "neko.market.options.v1";
        public int height = MarketDisplay.DefaultWorldHeight;
        public int sensitivity = 100, motion = 2, effects = 10, music = 7;
        public bool invert, hints = true;

        public static MarketPreferences Load()
        {
            var value = new MarketPreferences();
            if (Application.isBatchMode || !PlayerPrefs.HasKey(Key)) return value;
            try { JsonUtility.FromJsonOverwrite(PlayerPrefs.GetString(Key), value); }
            catch (ArgumentException) { return new MarketPreferences(); }
            if (value.height is not (360 or 540 or 720)) value.height = MarketDisplay.DefaultWorldHeight;
            value.sensitivity = Mathf.Clamp(value.sensitivity, 30, 220);
            value.motion = Mathf.Clamp(value.motion, 0, 2);
            value.effects = Mathf.Clamp(value.effects, 0, 10);
            value.music = Mathf.Clamp(value.music, 0, 10);
            return value;
        }

        public void Save()
        {
            if (Application.isBatchMode) return;
            try
            {
                PlayerPrefs.SetString(Key, JsonUtility.ToJson(this));
                PlayerPrefs.Save();
            }
            catch (PlayerPrefsException)
            {
                // Browsers with storage blocked can keep the current session's settings.
                Debug.LogWarning("시장 설정을 현재 탭에서만 사용합니다.");
            }
        }
    }
}
