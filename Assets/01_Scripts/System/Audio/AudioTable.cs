using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiceHero.GameSystem.Audio
{
    /// <summary>
    /// 사운드 표. 종류마다 어떤 파일을 어떤 크기로 낼지 정한다. Play 중에 바꿔도 다음 재생부터 바로 반영된다.
    /// 위치는 05_Audio/Resources/AudioTable.asset (이름을 바꾸면 못 찾는다).
    /// </summary>
    public sealed class AudioTable : ScriptableObject
    {
        public const string ResourceName = "AudioTable";

        [Serializable]
        public sealed class SfxEntry
        {
            [HideInInspector] public string label;   // Inspector 목록 제목
            [HideInInspector] public SfxId id;
            [Tooltip("여러 개 넣으면 무작위로 하나. 비우면 무음.")]
            public AudioClip[] clips = Array.Empty<AudioClip>();
            [Range(0f, 1f)] public float volume = 0.8f;
            [Tooltip("재생할 때마다 음 높이를 이만큼 무작위로 흔든다 (0 = 항상 같음).")]
            [Range(0f, 0.5f)] public float pitchRandom;
            [Tooltip("이 시간(초) 안에 같은 소리를 다시 내지 않는다.")]
            [Min(0f)] public float minInterval = 0.05f;
            [Tooltip("부른 뒤 이만큼(초) 늦게 낸다. 연출 타이밍 맞추기용.")]
            [Min(0f)] public float delay;
        }

        [Serializable]
        public sealed class BgmEntry
        {
            [HideInInspector] public string label;
            [HideInInspector] public BgmId id;
            [Tooltip("비우면 무음. 단, 인트로는 타이틀 음악을, 중간 보스·보스·상점은 일반 전투 음악을 대신 쓴다.")]
            public AudioClip clip;
            [Range(0f, 1f)] public float volume = 0.6f;
            public bool loop = true;
        }

        [Serializable]
        public sealed class ButtonRule
        {
            [Tooltip("버튼의 Hierarchy 경로에 이 글자가 들어 있으면 적용 (예: Reward_Popup/Root/Cards). 위에서부터 먼저 맞는 것을 쓴다.")]
            public string pathContains;
            public SfxId hover = SfxId.Hover;
            public SfxId click = SfxId.Click;
        }

        [Header("배경음")]
        [Tooltip("음악이 바뀔 때 겹쳐 넘어가는 시간(초)")]
        [Min(0f)] public float bgmFadeSeconds = 0.8f;
        public List<BgmEntry> bgm = new List<BgmEntry>();

        [Header("효과음")]
        public List<SfxEntry> sfx = new List<SfxEntry>();

        [Header("버튼 (모든 버튼에 자동으로 붙는다. 여기는 기본음과 다르게 낼 버튼만)")]
        [Tooltip("누른 순간 구매·거절 같은 결과 소리가 나면 클릭음은 자동으로 생략되므로 따로 적지 않아도 된다.")]
        public List<ButtonRule> buttonRules = new List<ButtonRule>();

        [Header("인트로")]
        [Tooltip("몇 글자마다 타자 소리를 낼지 (0 = 소리 없음)")]
        [Min(0)] public int introCharsPerSfx = 3;

        [Header("전투 연출 시간 (Canvas의 BattlePresentationDirector와 같은 값)")]
        [Tooltip("총합 공개 → BLACK JACK!! / BUST!! 문구까지 (Reveal Seconds)")]
        [Min(0f)] public float revealSeconds = 0.8f;
        [Tooltip("문구 하나가 떠 있는 시간 (Banner Seconds)")]
        [Min(0f)] public float bannerSeconds = 0.9f;
        [Tooltip("행동 공개 시간 (Action Reveal Seconds)")]
        [Min(0f)] public float actionRevealSeconds = 0.8f;
        [Tooltip("콤보 배율 시간 (Calc Step Seconds)")]
        [Min(0f)] public float calcStepSeconds = 0.6f;

        public SfxEntry Find(SfxId id)
        {
            for (int i = 0; i < sfx.Count; i++) if (sfx[i].id == id) return sfx[i];
            return null;
        }

        public BgmEntry Find(BgmId id)
        {
            for (int i = 0; i < bgm.Count; i++) if (bgm[i].id == id) return bgm[i];
            return null;
        }

        /// <summary>실제로 틀 항목. 비어 있으면 대신 쓸 음악(인트로 → 타이틀, 보스·상점 → 일반 전투). 그것도 없으면 null.</summary>
        public BgmEntry Resolve(BgmId id)
        {
            BgmEntry entry = Find(id);
            if (entry != null && entry.clip != null) return entry;

            switch (id)
            {
                case BgmId.Intro: entry = Find(BgmId.Title); break;
                case BgmId.MidBoss:
                case BgmId.Boss:
                case BgmId.Shop: entry = Find(BgmId.Battle); break;
                default: return null;
            }
            return entry != null && entry.clip != null ? entry : null;
        }

        /// <summary>이 경로의 버튼에 적용할 규칙. 없으면 null (기본 호버·클릭음).</summary>
        public ButtonRule FindRule(string path)
        {
            for (int i = 0; i < buttonRules.Count; i++)
            {
                string key = buttonRules[i].pathContains;
                if (!string.IsNullOrEmpty(key) && path.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0) return buttonRules[i];
            }
            return null;
        }
    }
}
