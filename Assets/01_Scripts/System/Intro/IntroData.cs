using System;
using UnityEngine;

namespace DiceHero.GameSystem.Intro
{
    public enum IntroTextMode : byte
    {
        Replace = 0,   // 줄이 바뀔 때마다 이전 글을 지우고 새로 출력
        Append = 1     // 이전 줄 아래에 이어서 쌓는다
    }

    /// <summary>인트로 한 장면 = 배경 이미지 1장 + 글 여러 줄. 장면 수 / 줄 수에 제한은 없다.</summary>
    [Serializable]
    public sealed class IntroSlide
    {
        [Tooltip("비워 두면 이전 배경을 그대로 쓴다 (같은 배경에서 글만 이어갈 때).")]
        public Sprite background;

        [Min(0f)] public float backgroundFadeSeconds = 0.6f;

        [Header("DT_Story 자동 연동")]
        [Tooltip("체크하면 DT_Story 테이블에서 조건에 맞는 줄을 Order 순으로 불러온다 (없으면 아래 Lines 사용).")]
        public bool useStoryTable = true;

        [Tooltip("예: Intro (비워 두면 타입 필터 안 함)")]
        public string storyType = "Intro";

        [Tooltip("예: INTRO_ 로 시작하는 Id만 가져온다 (비워 두면 Id 접두사 필터 안 함)")]
        public string storyIdPrefix = "INTRO_";

        [Tooltip("한 줄씩 자동으로 출력된다. 리치 텍스트 태그(<b>, <color>)도 사용 가능.")]
        [TextArea(1, 4)] public string[] lines;

        public IntroTextMode textMode = IntroTextMode.Replace;

        [Tooltip("0이면 IntroData 기본값. 글자 수/초. 게임 배속과 무관하게 1배속 시간으로 진행.")]
        [Min(0f)] public float charsPerSecond;

        [Tooltip("0이면 IntroData 기본값. 한 줄 출력이 끝난 뒤 머무는 시간(초).")]
        [Min(0f)] public float lineHoldSeconds;

        [Tooltip("0이면 IntroData 기본값. 마지막 줄 뒤(글이 없으면 장면 전체) 머무는 시간(초).")]
        [Min(0f)] public float slideHoldSeconds;
    }

    /// <summary>
    /// 인트로 구성 데이터. Create ▸ DiceHero ▸ Intro Data로 만들고 장면을 추가하기만 하면 된다.
    /// </summary>
    [CreateAssetMenu(fileName = "IntroData", menuName = "DiceHero/Intro Data")]
    public sealed class IntroData : ScriptableObject
    {
        [Header("기본값 (장면에서 0으로 두면 이 값 사용)")]
        [Min(1f)] public float defaultCharsPerSecond = 20f;
        [Min(0f)] public float defaultLineHoldSeconds = 1.2f;
        [Min(0f)] public float defaultSlideHoldSeconds = 1.0f;

        [Header("전체")]
        public bool allowSkip = true;
        [Min(0f)] public float startFadeSeconds = 0.5f;
        [Min(0f)] public float endFadeSeconds = 0.5f;

        [Header("장면")]
        public IntroSlide[] slides;

        public int SlideCount => slides != null ? slides.Length : 0;

        public float GetCharsPerSecond(IntroSlide s) => s.charsPerSecond > 0f ? s.charsPerSecond : defaultCharsPerSecond;
        public float GetLineHold(IntroSlide s) => s.lineHoldSeconds > 0f ? s.lineHoldSeconds : defaultLineHoldSeconds;
        public float GetSlideHold(IntroSlide s) => s.slideHoldSeconds > 0f ? s.slideHoldSeconds : defaultSlideHoldSeconds;

        private void OnValidate()
        {
            if (defaultCharsPerSecond < 1f) defaultCharsPerSecond = 1f;
        }
    }
}