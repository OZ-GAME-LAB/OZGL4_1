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
    /// 메타 저장 파일(meta.json)의 내용. 런과 상관없이 계속 남는 기록 (최고 점수).
    /// 소리·화면·배속·튜토리얼 자동 넘기기 같은 설정은 여기가 아니라 GameSettings가 저장한다.
    /// 나중에 칸을 추가해도 예전 파일은 그대로 읽힌다 (없는 칸은 아래 기본값).
    /// </summary>
    [Serializable]
    public class MetaSaveData
    {
        public int version;

        public int bestScore;   // 최고 점수 (클리어한 노드 수)

        // 캐릭터 해금 조건용 기록 (UnlockRecorder가 남김)
        public int bestLoopCleared;   // 클리어한 최고 루프
        public int bestDamage;        // 플레이어가 한 번에 준 최대 피해
        public bool endingReached;    // 엔딩에 도달한 적이 있는지

        // 캐릭터 해금 (CharacterUnlocks가 관리). 옛 파일에는 없어도 빈 값으로 읽힌다.
        public List<string> unlockedCharacters = new List<string>();     // 열린 캐릭터 ID
        public List<string> unrevealedCharacters = new List<string>();   // 열렸지만 해금 연출을 아직 안 본 ID
        public string lastCharacterId = "";                              // 마지막으로 고른 캐릭터

        // 도감 (CodexRecords가 관리). 한 번이라도 가져 본 것(몬스터는 만난 것)의 ID.
        public List<string> codexDice = new List<string>();
        public List<string> codexItems = new List<string>();
        public List<string> codexMonsters = new List<string>();
    }
}
