using System;
using System.Collections.Generic;
using Core;
using Cysharp.Text;
using Data;
using UnityEngine;

namespace DiceHero.GameSystem.Intro
{
    /// <summary>
    /// 스토리 시트 한 줄(StoryData.id)에 붙는 "연출 정보". 글은 시트에서 오고, 여기에는 시트에 없는 것만 적는다.
    /// 항목이 없는 줄은 이전 배경을 그대로 쓰고 글만 바뀐다.
    /// </summary>
    [Serializable]
    public sealed class StoryVisualEntry
    {
        [Tooltip("Story 시트의 Id (예: INTRO_01). 이 줄부터 아래 배경으로 바뀐다.")]
        public string storyId;

        [Tooltip("비워 두면 배경은 그대로, 글만 바뀐다.")]
        public Sprite background;

        [Min(0f)] public float backgroundFadeSeconds = 0.6f;

        [Tooltip("켜면 이전 줄을 지우지 않고 아래에 이어서 쌓는다.")]
        public bool appendToPrevious;

        [Tooltip("0이면 세트 기본값. 글자 수/초.")]
        [Min(0f)] public float charsPerSecond;

        [Tooltip("0이면 세트 기본값. 이 줄을 다 출력한 뒤 머무는 시간(초).")]
        [Min(0f)] public float holdSeconds;
    }

    /// <summary>
    /// 스토리 시트(Intro / Ending 등) 재생용 연출 세트: 줄별 배경 + 재생 속도 기본값.
    /// 인트로용, 엔딩용으로 각각 하나씩 만들어 쓴다. (Create ▸ DiceHero ▸ Story Visual Set)
    /// </summary>
    [CreateAssetMenu(fileName = "StoryVisualSet", menuName = "DiceHero/Story Visual Set")]
    public sealed class StoryVisualSet : ScriptableObject
    {
        [Header("기본값 (항목에서 0으로 두면 이 값 사용)")]
        [Min(1f)] public float defaultCharsPerSecond = 20f;
        [Min(0f)] public float defaultHoldSeconds = 1.2f;

        [Header("전체")]
        public bool allowSkip = true;
        [Min(0f)] public float startFadeSeconds = 0.5f;
        [Min(0f)] public float endHoldSeconds = 1.0f;
        [Min(0f)] public float endFadeSeconds = 0.5f;

        [Header("줄별 연출")]
        public StoryVisualEntry[] entries;

        private Dictionary<string, StoryVisualEntry> _map;

        private void OnEnable() => _map = null;
        private void OnValidate()
        {
            _map = null;
            if (defaultCharsPerSecond < 1f) defaultCharsPerSecond = 1f;
        }

        public bool TryGet(string storyId, out StoryVisualEntry entry)
        {
            entry = null;
            if (string.IsNullOrEmpty(storyId)) return false;

            if (_map == null)
            {
                _map = new Dictionary<string, StoryVisualEntry>(entries != null ? entries.Length : 0);
                if (entries != null)
                {
                    for (int i = 0; i < entries.Length; i++)
                    {
                        var e = entries[i];
                        if (e != null && !string.IsNullOrEmpty(e.storyId)) _map[e.storyId] = e;
                    }
                }
            }
            return _map.TryGetValue(storyId, out entry);
        }

        public float GetCharsPerSecond(StoryVisualEntry e) => e != null && e.charsPerSecond > 0f ? e.charsPerSecond : defaultCharsPerSecond;
        public float GetHold(StoryVisualEntry e) => e != null && e.holdSeconds > 0f ? e.holdSeconds : defaultHoldSeconds;

        /// <summary>시트에 없는 Id를 가리키는 항목을 경고 (시트 수정 후 오타 / 삭제 확인용).</summary>
        public void WarnUnknownIds(IReadOnlyList<StoryData> rows)
        {
            if (entries == null) return;
            for (int i = 0; i < entries.Length; i++)
            {
                var e = entries[i];
                if (e == null || string.IsNullOrEmpty(e.storyId)) continue;

                bool found = false;
                for (int r = 0; r < rows.Count && !found; r++) found = rows[r].id == e.storyId;
                if (!found) Utils.LogWarning(ZString.Format("[Story] 연출 세트 '{0}'의 Id '{1}'이 이번 재생 줄에 없습니다.", name, e.storyId));
            }
        }
    }
}
