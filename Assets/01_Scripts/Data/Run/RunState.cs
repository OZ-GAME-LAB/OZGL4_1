using System;
using System.Collections.Generic;
using UnityEngine;

namespace Data
{
    /// <summary>
    /// 지금 진행 중인 한 판(런)의 상태. Config가 "처음 값"이라면 이건 "지금 값".
    ///
    /// - 값은 함수로만 바꾼다. 최대치 / 최솟값 검사가 함수 안에 들어 있다.
    /// - 값이 바뀌면 OnChanged가 호출된다 (UI 갱신용).
    /// - 이 클래스를 JsonUtility로 그대로 저장하면 세이브 파일이 된다 (노드 클리어 시 저장 예정).
    ///   그래서 SO 참조 없이 ID(문자열)와 숫자만 들고 있다.
    ///
    /// 넣지 않는 것: 이번 전투의 카운터 사용 횟수, 적 HP(전투 시스템이 관리),
    ///               보스 디버프로 줄어든 공격력(전투 계산에서만 적용),
    ///               최고 점수 / 설정 / 튜토리얼 완료(런과 별도로 저장).
    /// </summary>
    [Serializable]
    public class RunState
    {
        // ───────────────────────── 저장되는 값 ─────────────────────────

        [Header("스탯")]
        [SerializeField] private int hp;
        [SerializeField] private int maxHp;
        [SerializeField] private int atk;
        [SerializeField] private int counterCount;      // 전투당 카운터 사용 가능 횟수

        [Header("인벤토리")]
        [SerializeField] private int slotCount;
        [SerializeField] private List<string> diceIds = new List<string>();
        [SerializeField] private int gold;

        [Header("진행")]
        [SerializeField] private int loop;              // 1부터
        [SerializeField] private int nodeIndex;         // 루프 안에서 0부터
        [SerializeField] private LoopPhase phase;
        [SerializeField] private int combo;             // 연속 블랙잭 횟수 (전투가 끝나도 유지)
        [SerializeField] private int clearedNodes;      // 점수 = 클리어한 노드 수 (상점 포함)
        [SerializeField] private List<string> usedBossIds = new List<string>();

        /// <summary>값이 하나라도 바뀌면 호출. UI는 이걸 듣고 다시 그리면 된다.</summary>
        public event Action OnChanged;

        // ───────────────────────── 읽기 ─────────────────────────

        public int Hp => hp;
        public int MaxHp => maxHp;
        public int Atk => atk;
        public int CounterCount => counterCount;
        public int SlotCount => slotCount;
        public IReadOnlyList<string> DiceIds => diceIds;
        public int DiceCount => diceIds.Count;
        public int Gold => gold;
        public int Loop => loop;
        public int NodeIndex => nodeIndex;
        public LoopPhase Phase => phase;
        public int Combo => combo;
        public int Score => clearedNodes;
        public IReadOnlyList<string> UsedBossIds => usedBossIds;

        public bool IsDead => hp <= 0;
        public bool IsInventoryFull => diceIds.Count >= slotCount;

        /// <summary>현재 진행도의 목표 숫자 (11 → 16 → 21).</summary>
        public int TargetNumber => GameData.GetTargetNumber(loop, phase);

        /// <summary>
        /// 지금 콤보의 블랙잭 배율. 콤보 0이면 1배, 1이면 2배, 2이면 2.25배 … 최대 3배.
        /// </summary>
        public float ComboMultiplier
        {
            get
            {
                if (combo <= 0) return 1f;
                var cfg = GameData.Config;
                return Mathf.Min(cfg.comboBase + cfg.comboStep * (combo - 1), cfg.comboMax);
            }
        }

        // ───────────────────────── 생성 ─────────────────────────

        /// <summary>Config 값으로 새 런을 만든다.</summary>
        public static RunState CreateNew()
        {
            var cfg = GameData.Config;
            var run = new RunState
            {
                maxHp = cfg.startHP,
                hp = cfg.startHP,
                atk = cfg.startATK,
                counterCount = cfg.startCounter,
                slotCount = cfg.startSlot,
                gold = 0,
                loop = 1,
                nodeIndex = 0,
                phase = LoopPhase.Start,
                combo = 0,
                clearedNodes = 0,
            };

            foreach (var id in cfg.startDice)
            {
                if (run.diceIds.Count >= run.slotCount) break;
                run.diceIds.Add(id);
            }
            return run;
        }

        // ───────────────────────── 체력 ─────────────────────────

        /// <summary>데미지. HP는 0 아래로 내려가지 않는다. IsDead로 게임 오버 확인.</summary>
        public void TakeDamage(int amount)
        {
            if (amount <= 0) return;
            hp = Mathf.Max(0, hp - amount);
            Changed();
        }

        /// <summary>회복. 최대 HP를 넘지 않는다.</summary>
        public void Heal(int amount)
        {
            if (amount <= 0 || IsDead) return;
            hp = Mathf.Min(maxHp, hp + amount);
            Changed();
        }

        /// <summary>최대 HP 증가 (보상). 늘어난 만큼 현재 HP도 같이 오른다.</summary>
        public void AddMaxHp(int amount)
        {
            if (amount <= 0) return;
            maxHp += amount;
            hp += amount;
            Changed();
        }

        // ───────────────────────── 스탯 ─────────────────────────

        public void AddAtk(int amount)
        {
            if (amount == 0) return;
            atk = Mathf.Max(0, atk + amount);
            Changed();
        }

        /// <summary>카운터 횟수 +1. 최대치(3)면 false.</summary>
        public bool AddCounter(int amount = 1)
        {
            int max = GameData.Config.maxCounter;
            if (amount <= 0 || counterCount >= max) return false;
            counterCount = Mathf.Min(max, counterCount + amount);
            Changed();
            return true;
        }

        // ───────────────────────── 골드 ─────────────────────────

        /// <summary>골드 증감. 음수도 받는다 (황금 주사위 -3 등). 0 미만으로는 내려가지 않는다.</summary>
        public void AddGold(int amount)
        {
            if (amount == 0) return;
            gold = Mathf.Max(0, gold + amount);
            Changed();
        }

        /// <summary>구매. 골드가 모자라면 아무것도 하지 않고 false.</summary>
        public bool TrySpendGold(int price)
        {
            if (price < 0 || gold < price) return false;
            gold -= price;
            Changed();
            return true;
        }

        // ───────────────────────── 인벤토리 ─────────────────────────

        /// <summary>슬롯 +1. 최대치(5)면 false.</summary>
        public bool AddSlot(int amount = 1)
        {
            int max = GameData.Config.maxSlot;
            if (amount <= 0 || slotCount >= max) return false;
            slotCount = Mathf.Min(max, slotCount + amount);
            Changed();
            return true;
        }

        /// <summary>주사위 추가. 슬롯이 꽉 찼거나 없는 ID면 false.</summary>
        public bool TryAddDice(string diceId)
        {
            if (IsInventoryFull) return false;
            if (GameData.GetDice(diceId) == null) return false;   // 없는 ID는 GameData가 오류를 남김

            diceIds.Add(diceId);
            Changed();
            return true;
        }

        /// <summary>주사위 버리기 (인벤토리 칸 번호). 최소 개수(1개)는 남아야 한다.</summary>
        public bool TryRemoveDice(int index)
        {
            if (index < 0 || index >= diceIds.Count) return false;
            if (diceIds.Count <= GameData.Config.minDiceInInventory) return false;

            diceIds.RemoveAt(index);
            Changed();
            return true;
        }

        /// <summary>주사위 교체 (인벤토리가 꽉 찼을 때 새 주사위와 바꾸기).</summary>
        public bool TryReplaceDice(int index, string newDiceId)
        {
            if (index < 0 || index >= diceIds.Count) return false;
            if (GameData.GetDice(newDiceId) == null) return false;

            diceIds[index] = newDiceId;
            Changed();
            return true;
        }

        // ───────────────────────── 콤보 ─────────────────────────

        /// <summary>블랙잭 성공. 콤보를 올리고, 이번에 적용할 배율을 돌려준다 (2, 2.25 … 3).</summary>
        public float OnBlackjack()
        {
            combo++;
            Changed();
            return ComboMultiplier;
        }

        /// <summary>블랙잭이 아닌 턴(목표 미만 스탑, 버스트)이 나오면 호출.</summary>
        public void ResetCombo()
        {
            if (combo == 0) return;
            combo = 0;
            Changed();
        }

        // ───────────────────────── 진행 ─────────────────────────

        /// <summary>노드 하나 클리어 (전투 승리 또는 상점 나가기). 점수 +1, 다음 노드로.</summary>
        public void ClearNode()
        {
            clearedNodes++;
            nodeIndex++;
            Changed();
        }

        /// <summary>
        /// 중간 보스 / 최종 보스를 처음 만났을 때 호출 (목표 숫자 단계가 바뀐다).
        /// 단계는 앞으로만 간다. 같거나 이전 단계를 넣으면 무시.
        /// </summary>
        public void EnterPhase(LoopPhase newPhase)
        {
            if (newPhase <= phase) return;
            phase = newPhase;
            Changed();
        }

        /// <summary>보스를 잡고 다음 루프로. 노드 번호와 단계가 처음으로 돌아간다.</summary>
        public void NextLoop()
        {
            loop++;
            nodeIndex = 0;
            phase = LoopPhase.Start;
            Changed();
        }

        /// <summary>등장한 보스 기록 (한 런에서 같은 보스 중복 방지).</summary>
        public void MarkBossUsed(string bossId)
        {
            if (string.IsNullOrEmpty(bossId) || usedBossIds.Contains(bossId)) return;
            usedBossIds.Add(bossId);
            Changed();
        }

        public bool IsBossUsed(string bossId) => usedBossIds.Contains(bossId);

        // ───────────────────────── 내부 ─────────────────────────

        private void Changed() => OnChanged?.Invoke();

        public override string ToString()
        {
            return $"HP {hp}/{maxHp}, ATK {atk}, 카운터 {counterCount}, 슬롯 {diceIds.Count}/{slotCount} " +
                   $"[{string.Join(",", diceIds)}], 골드 {gold}, 루프 {loop} 노드 {nodeIndex} ({phase}), " +
                   $"콤보 {combo}, 점수 {clearedNodes}";
        }
    }
}
