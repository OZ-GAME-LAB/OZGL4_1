using System;
using UnityEngine;

namespace DiceHero.GameSystem.Settings
{
    public enum AudioChannel : byte { Master = 0, Bgm = 1, Vfx = 2 }

    /// <summary>선택지 목록. 단계를 바꾸고 싶으면 여기 배열만 고친다.</summary>
    public static class SettingsOptions
    {
        /// <summary>
        /// 해상도 4단계 (기준 화면 640x360의 정수배만: 1·2·3·4배). 창 모드에서만 쓰인다.
        /// 모니터보다 큰 단계는 GameSettings.IsResolutionAvailable이 막아 선택지에서 건너뛴다.
        /// </summary>
        public static readonly Vector2Int[] Resolutions =
        {
            new Vector2Int(640, 360),
            new Vector2Int(1280, 720),
            new Vector2Int(1920, 1080),
            new Vector2Int(2560, 1440),
        };

        /// <summary>게임 배속 4단계.</summary>
        public static readonly float[] GameSpeeds = { 1f, 1.5f, 2f, 4f };

        public const int UnsetResolution = -1;   // 첫 실행: 모니터에 들어가는 가장 큰 단계로 정한다
    }

    /// <summary>저장되는 설정 값. JsonUtility로 그대로 저장된다.</summary>
    [Serializable]
    public sealed class SettingsData
    {
        public int version = 1;

        public float master = 1f;
        public float bgm = 0.8f;
        public float vfx = 0.8f;

        public int resolutionIndex = SettingsOptions.UnsetResolution;
        [System.Obsolete("전체화면 옵션 제거됨. 예전 저장 파일 호환용으로만 남김")] public bool fullscreen;

        public bool tutorialAutoSkip;
        public bool introAutoSkip;
        public int gameSpeedIndex;

        /// <summary>깨졌거나 범위를 벗어난 값을 기본 범위로 되돌린다.</summary>
        public void Sanitize()
        {
            master = Clamp01(master, 1f);
            bgm = Clamp01(bgm, 0.8f);
            vfx = Clamp01(vfx, 0.8f);

            if (resolutionIndex < SettingsOptions.UnsetResolution || resolutionIndex >= SettingsOptions.Resolutions.Length)
                resolutionIndex = SettingsOptions.UnsetResolution;
            if (gameSpeedIndex < 0 || gameSpeedIndex >= SettingsOptions.GameSpeeds.Length) gameSpeedIndex = 0;
        }

        private static float Clamp01(float v, float fallback)
            => float.IsNaN(v) || float.IsInfinity(v) ? fallback : Mathf.Clamp01(v);
    }
}
