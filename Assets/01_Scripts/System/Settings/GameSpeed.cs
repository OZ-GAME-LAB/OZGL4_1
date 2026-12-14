using UnityEngine;

namespace DiceHero.GameSystem.Settings
{
    /// <summary>
    /// 게임 배속 (Time.timeScale). 일시정지가 필요하면 timeScale을 직접 0으로 만들지 말고 SetPaused를 쓴다.
    /// (직접 만지면 풀 때 배속이 1로 돌아간다.)
    /// 배속이 적용되려면 연출 대기가 "Scaled" 시간이어야 한다 (UniTask DelayType.DeltaTime, DOTween 기본값).
    /// </summary>
    public static class GameSpeed
    {
        private static float _multiplier = 1f;
        private static bool _paused;

        public static float Multiplier => _multiplier;
        public static bool IsPaused => _paused;

        public static void Set(float multiplier)
        {
            _multiplier = Mathf.Max(0.1f, multiplier);
            Apply();
        }

        public static void SetPaused(bool paused)
        {
            _paused = paused;
            Apply();
        }

        public static void Apply() => Time.timeScale = _paused ? 0f : _multiplier;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()   // 도메인 리로드를 끈 에디터 대비
        {
            _multiplier = 1f;
            _paused = false;
        }
    }
}
