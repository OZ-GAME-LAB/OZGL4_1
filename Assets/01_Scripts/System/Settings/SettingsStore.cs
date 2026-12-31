using Core;
using UnityEngine;

namespace DiceHero.GameSystem.Settings
{
    /// <summary>설정 저장 / 불러오기 (PlayerPrefs + JSON). 런 세이브와는 따로 저장한다.</summary>
    public static class SettingsStore
    {
        private const string Key = "dicehero.settings";

        public static SettingsData Load()
        {
            var data = new SettingsData();
            string json = PlayerPrefs.GetString(Key, "");
            if (string.IsNullOrEmpty(json)) return data;

            try { JsonUtility.FromJsonOverwrite(json, data); }
            catch (System.Exception e)
            {
                Utils.LogWarning("[Settings] 저장된 설정이 깨져 기본값을 씁니다: " + e.Message);
                data = new SettingsData();
            }
            data.Sanitize();
            return data;
        }

        public static void Delete()
        {
            PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.Save();
        }

        public static void Save(SettingsData data)
        {
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
        }
    }
}
