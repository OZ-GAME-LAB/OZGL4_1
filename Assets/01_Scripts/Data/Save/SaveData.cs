using System;
using System.Collections.Generic;

namespace Data
{
    /// <summary>
    /// 런 저장 파일(run.json)의 내용. 진행 중인 한 판. 게임 오버 / 새로 하기 때 지워진다.
    /// 노드 클리어 시, 그리고 전투 승리 직후(보상 후보 포함) 저장한다.
    /// </summary>
    [Serializable]
    public class RunSaveData
    {
        /// <summary>저장 형식 버전. SaveManager.RunVersion과 다르면 불러오지 않는다.</summary>
        public int version;

        /// <summary>저장 시각 (ISO 8601). 이어 하기 화면 표시용.</summary>
        public string savedAt;

        /// <summary>런 상태 전체 (스탯, 주사위 칸, 골드, 노드, 상점 품목, 콤보, 점수 …).</summary>
        public RunState run;

        /// <summary>
        /// 아직 고르지 않은 보상 후보. 보상 화면에서 껐다 켜도 같은 후보가 나오게 한다.
        /// 비어 있으면 보상 화면이 아닌 상태에서 저장된 것.
        /// </summary>
        public List<RewardOffer> pendingRewards = new List<RewardOffer>();
    }

    /// <summary>
    /// 메타 저장 파일(meta.json)의 내용. 런과 상관없이 계속 남는 값 (최고 점수, 튜토리얼, 설정).
    /// 나중에 칸을 추가해도 예전 파일은 그대로 읽힌다 (없는 칸은 아래 기본값).
    /// </summary>
    [Serializable]
    public class MetaSaveData
    {
        public int version;

        [UnityEngine.Header("기록")]
        public int bestScore;          // 최고 점수 (클리어한 노드 수)

        [UnityEngine.Header("진행")]
        public bool tutorialDone;

        [UnityEngine.Header("설정")]
        public float bgmVolume = 1f;   // 0 ~ 1
        public float sfxVolume = 1f;   // 0 ~ 1
        public int resolutionWidth;    // 0 = 아직 고르지 않음 (지금 화면 크기 그대로 사용)
        public int resolutionHeight;
        public bool tutorialAutoSkip;  // 튜토리얼 자동 스킵

        /// <summary>플레이어가 해상도를 고른 적이 있는지. false면 Screen.SetResolution을 부르지 말 것.</summary>
        public bool HasResolution => resolutionWidth > 0 && resolutionHeight > 0;
    }
}
