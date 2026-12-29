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
        [SerializeField] private int healPower;
        [SerializeField] private int counterCount;      // 전투당 카운터 사용 가능 횟수

        [Header("인벤토리")]
        // 칸 하나 = 주사위 ID 하나. "" = 빈칸. 길이 = 열린 칸 수(슬롯 수).
        // 버린 자리는 빈칸으로 남는다 (DiceInventory와 같은 칸 번호를 쓰기 위해).
        [SerializeField] private List<string> diceSlots = new List<string>();
        [SerializeField] private int gold;

        [Header("진행")]
        [SerializeField] private int loop;              // 1부터
        [SerializeField] private int nodeIndex;         // 루프 안에서 0부터
        [SerializeField] private LoopPhase phase;
        [SerializeField] private int combo;             // 연속 블랙잭 횟수 (전투가 끝나도 유지)
        [SerializeField] private int clearedNodes;      // 점수 = 클리어한 노드 수 (상점 포함)
        [SerializeField] private List<string> usedBossIds = new List<string>();
        [SerializeField] private List<NodeData> nodes = new List<NodeData>();   // 이번 루프의 노드 (생성 로직이 채움)
        [SerializeField] private bool endingShown;      // 엔딩을 이미 봤는지 (EndingLoop 클리어 시 한 번)
        [SerializeField] private bool endless;          // 엔딩 후 엔드리스를 골랐는지
        // 맵·보스·몬스터 추첨용 난수 상태 (이어 하기 후에도 같은 결과). ulong이라 문자열로 저장.
        [SerializeField] private string rngState = "";
        [SerializeField] private string rngInc = "";

        [Header("보상 리롤")]
        [SerializeField] private int rewardRerollBonus;     // 보상 '리롤 +1'로 얻은 누적 (런 동안 유지)
        [SerializeField] private int rewardRerollLeft;      // 이번 루프에 남은 보상 리롤 횟수 (다음 루프 시작 때 채워진다)

        [Header("아이템 (패시브 5칸)")]
        [SerializeField] private List<string> itemIds = new List<string>();      // 칸마다 아이템 ID, "" = 빈칸 (길이는 필요할 때 5로 맞춘다)
        [SerializeField] private List<int> itemCooldowns = new List<int>();      // 칸마다 남은 쿨타임(노드 수)
        [SerializeField] private int itemSlotsOpen = ItemSlotStart;               // 열려 있는 유물 칸 수 (보상으로 늘어남, 최대 ItemSlotMax)

        [Header("상점")]
        [SerializeField] private List<ShopItem> shopItems = new List<ShopItem>();   // 지금 상점의 품목 (나가면 비움)
        [SerializeField] private int shopRerollCount;                               // 지금 상점에서 다시 굴린 횟수 (비용 계산용, 나가면 0)

        [Header("기록 (게임 오버 화면)")]
        [SerializeField] private int maxCombo;                                      // 이번 판 최고 누적 콤보
        [SerializeField] private List<string> obtainedDiceIds = new List<string>(); // 얻은 주사위 (얻은 순서, 버린 것 포함, 시작 주사위 제외)
        [SerializeField] private double playSeconds;                                // 저장 시점까지의 플레이 시간 (초)

        // 플레이 시간 측정 시작 시각 (Time.realtimeSinceStartupAsDouble). 저장하지 않는다. 음수 = 멈춤.
        [NonSerialized] private double _clockStartedAt = -1;

        /// <summary>값이 하나라도 바뀌면 호출. UI는 이걸 듣고 다시 그리면 된다.</summary>
        public event Action OnChanged;

        // ───────────────────────── 읽기 ─────────────────────────

        public int Hp => hp;
        public int MaxHp => maxHp;
        public int Atk => atk;
        public int HealPower => healPower;
        public int CounterCount => counterCount;
        /// <summary>열린 칸 수 (3 → 최대 5).</summary>
        public int SlotCount => diceSlots.Count;

        /// <summary>칸별 주사위 ID. 빈칸은 "". 게임 중 조작은 DiceInventory를 쓸 것.</summary>
        public IReadOnlyList<string> DiceSlots => diceSlots;

        /// <summary>들고 있는 주사위 개수 (빈칸 제외).</summary>
        public int DiceCount
        {
            get
            {
                int n = 0;
                foreach (var id in diceSlots) if (!string.IsNullOrEmpty(id)) n++;
                return n;
            }
        }

        /// <summary>index번 칸의 주사위 ID. 빈칸이거나 범위 밖이면 "".</summary>
        public string GetDiceId(int index) => index >= 0 && index < diceSlots.Count ? diceSlots[index] ?? "" : "";

        public bool IsSlotEmpty(int index) => index >= 0 && index < diceSlots.Count && string.IsNullOrEmpty(diceSlots[index]);
        public int Gold => gold;

        public const int ItemSlotMax = 5;      // 유물 칸 최대 (보상으로 여기까지 열 수 있다)
        public const int ItemSlotStart = 3;    // 처음부터 열려 있는 유물 칸

        /// <summary>루프마다 채워지는 보상 리롤 횟수 = 기본 + 보상으로 얻은 누적 (최대치까지).</summary>
        public int RewardRerollCapacity => Mathf.Min(RuntimeTuning.RewardRerollMax, RuntimeTuning.RewardRerollBase + rewardRerollBonus);

        /// <summary>이번 루프에 남은 보상 리롤 횟수.</summary>
        public int RewardRerollLeft => Mathf.Min(rewardRerollLeft, RewardRerollCapacity);

        public int Loop => loop;
        public int NodeIndex => nodeIndex;
        public LoopPhase Phase => phase;
        public int Combo => combo;
        public int Score => clearedNodes;

        /// <summary>이번 판 최고 누적 콤보 (콤보가 끊겨도 남는다).</summary>
        public int MaxCombo => Mathf.Max(maxCombo, combo);   // combo와 비교: 기록이 없던 예전 저장 대비

        /// <summary>이번 판에 얻은 주사위 (보상·상점, 얻은 순서, 나중에 버리거나 바꾼 것 포함, 시작 주사위 제외).</summary>
        public IReadOnlyList<string> ObtainedDiceIds => obtainedDiceIds ??= new List<string>();

        /// <summary>플레이 시간 (초). 껐다 켠 동안은 세지 않는다.</summary>
        public double PlaySeconds => playSeconds + (_clockStartedAt >= 0 ? Now - _clockStartedAt : 0);
        public IReadOnlyList<string> UsedBossIds => usedBossIds;

        /// <summary>이번 루프의 노드 목록 (맵 화면 표시용). 바꿀 때는 SetNodes / SetNodeMonster.</summary>
        public IReadOnlyList<NodeData> Nodes => nodes;
        public int NodeCount => nodes.Count;

        /// <summary>지금 있는 노드. 노드 목록이 없거나 루프를 다 돌았으면 null.</summary>
        public NodeData CurrentNode => nodeIndex >= 0 && nodeIndex < nodes.Count ? nodes[nodeIndex] : null;

        /// <summary>지금 상점의 품목 (상점 화면 표시용). 만들기 / 구매는 ShopGenerator.</summary>
        public IReadOnlyList<ShopItem> ShopItems => shopItems;
        public bool HasShopItems => shopItems.Count > 0;

        /// <summary>지금 상점에서 다시 굴린 횟수. 다음 비용은 ShopGenerator.RerollCost.</summary>
        public int ShopRerollCount => shopRerollCount;

        /// <summary>이번 루프의 노드를 모두 클리어했는지 (마지막 보스까지).</summary>
        public bool IsLoopFinished => nodes.Count > 0 && nodeIndex >= nodes.Count;

        /// <summary>
        /// 중간 보스를 한 번이라도 만난 뒤인지 (적 주사위 2개 → 3개). GameData.GetEnemyDice의 afterMidBoss에 넘기면 된다.
        /// 1루프: 중간 보스 조우부터 true. 2루프 이후: 처음부터 계속 true.
        /// </summary>
        public bool IsAfterMidBoss => phase >= LoopPhase.MidBoss || loop >= 2;

        /// <summary>엔딩을 이미 봤는지.</summary>
        public bool EndingShown => endingShown;

        /// <summary>엔딩 후 엔드리스를 골랐는지.</summary>
        public bool IsEndless => endless;

        public bool IsDead => hp <= 0;
        public bool IsInventoryFull => FirstEmptySlot() < 0;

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

        /// <summary>Config 값으로 새 런을 만든다. character가 있으면 체력 / 공격력 / 시작 Dopa는 그 캐릭터 값을 쓴다.</summary>
        public static RunState CreateNew(CharacterStartStats? character = null)
        {
            var cfg = GameData.Config;
            int startHp = character.HasValue ? Mathf.Max(1, character.Value.Hp) : cfg.startHP;
            int startAtk = character.HasValue ? character.Value.Atk : cfg.startATK;
            int startGold = character.HasValue ? character.Value.Dp : cfg.startGold;

            var run = new RunState
            {
                maxHp = startHp,
                hp = startHp,
                atk = startAtk,
                healPower = Mathf.Max(0, cfg.startHeal),
                counterCount = cfg.startCounter,
                gold = Mathf.Max(0, startGold),
                rewardRerollLeft = Mathf.Min(RuntimeTuning.RewardRerollMax, RuntimeTuning.RewardRerollBase),
                loop = 1,
                nodeIndex = 0,
                phase = LoopPhase.Start,
                combo = 0,
                clearedNodes = 0,
            };

            // 시작 주사위: 캐릭터가 정해 둔 게 있으면 그것, 없으면 Config 기본값
            string[] startDice = character.HasValue && character.Value.StartDice != null && character.Value.StartDice.Length > 0
                ? character.Value.StartDice
                : cfg.startDice;

            for (int i = 0; i < cfg.startSlot; i++) run.diceSlots.Add("");
            for (int i = 0; i < startDice.Length && i < run.diceSlots.Count; i++)
                run.diceSlots[i] = startDice[i];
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

        /// <summary>
        /// 전투 판정 결과의 HP를 그대로 반영 (BattleFlow 전용: BattleResolver가 피해·회복을 이미 계산함).
        /// 0 ~ 최대 HP로 보정한다. 그 외에는 TakeDamage / Heal을 쓸 것.
        /// </summary>
        public void SetHpFromBattle(int value)
        {
            value = Mathf.Clamp(value, 0, maxHp);
            if (value == hp) return;
            hp = value;
            Changed();
        }

        /// <summary>최대 HP 증가 (보상). 현재 HP는 그대로다 (회복은 Heal 보상이 따로 맡는다).</summary>
        /// <summary>부활 아이템 전용: 최대 체력을 줄인다 (1 이상). 현재 체력은 새 최대치를 넘지 않게 맞춘다.</summary>
        public void SetMaxHpFromBattle(int value)
        {
            value = Mathf.Max(1, value);
            if (value == maxHp) return;
            maxHp = value;
            hp = Mathf.Min(hp, maxHp);
            Changed();
        }

        public void AddMaxHp(int amount)
        {
            if (amount <= 0) return;
            maxHp += amount;
            Changed();
        }

        // ───────────────────────── 스탯 ─────────────────────────

        public void AddAtk(int amount)
        {
            if (amount == 0) return;
            atk = Mathf.Max(0, atk + amount);
            Changed();
        }

        /// <summary>이번 런 동안 힐 행동에 더해지는 회복력을 높인다.</summary>
        public void AddHealPower(int amount)
        {
            if (amount <= 0 || healPower == int.MaxValue) return;
            healPower = (int)Math.Min(int.MaxValue, (long)healPower + amount);
            Changed();
        }

        /// <summary>카운터 횟수 +1. 최대치(3)면 false.</summary>
        public bool AddCounter(int amount = 1)
        {
            int max = RuntimeTuning.MaxCounter;
            if (amount <= 0 || counterCount >= max) return false;
            counterCount = Mathf.Min(max, counterCount + amount);
            Changed();
            return true;
        }

        // ───────────────────────── 보상 리롤 ─────────────────────────

        /// <summary>
        /// 보상 '리롤 +1'을 받았다: 다음 루프부터 채워지는 횟수가 늘고, 이번 루프 남은 횟수도 늘어난다 (다음 노드부터 쓸 수 있다).
        /// 이미 최대치면 false.
        /// </summary>
        public bool AddRewardRerollBonus(int amount = 1)
        {
            if (amount <= 0 || RewardRerollCapacity >= RuntimeTuning.RewardRerollMax) return false;
            rewardRerollBonus += amount;
            rewardRerollLeft = Mathf.Min(RewardRerollCapacity, RewardRerollLeft + amount);
            Changed();
            return true;
        }

        /// <summary>보상 리롤 1회 사용. 남은 횟수가 없으면 false.</summary>
        public bool TryUseRewardReroll()
        {
            int left = RewardRerollLeft;
            if (left <= 0) return false;
            rewardRerollLeft = left - 1;
            Changed();
            return true;
        }

        /// <summary>사용한 보상 리롤 1회를 되돌린다 (리롤했는데 새 후보를 못 뽑았을 때).</summary>
        public void RefundRewardReroll()
        {
            rewardRerollLeft = Mathf.Min(RewardRerollCapacity, RewardRerollLeft + 1);
            Changed();
        }

        /// <summary>남은 보상 리롤을 이 루프 최대치까지 채운다 (테스트 도구용).</summary>
        public void RefillRewardReroll()
        {
            rewardRerollLeft = RewardRerollCapacity;
            Changed();
        }

        // ───────────────────────── 골드 ─────────────────────────

        /// <summary>골드 증감. 음수도 받는다 (황금 주사위 -3 등). 0 미만으로는 내려가지 않는다.</summary>
        public void AddGold(int amount)
        {
            if (amount == 0) return;
            gold = Mathf.Max(0, gold + amount);
            Changed();
        }

        // ───────────────────────── 아이템 (규칙 검사는 ItemInventory가 한다) ─────────────────────────

        private void EnsureItemSlots()
        {
            itemIds ??= new List<string>();
            itemCooldowns ??= new List<int>();
            while (itemIds.Count < ItemSlotMax) itemIds.Add("");
            while (itemCooldowns.Count < ItemSlotMax) itemCooldowns.Add(0);
        }

        /// <summary>지금 열려 있는 유물 칸 수 (3~5). 예전 저장에서 4·5번 칸이 차 있으면 그 칸까지 열린 것으로 본다.</summary>
        public int ItemSlotsOpen
        {
            get
            {
                EnsureItemSlots();
                int open = Mathf.Clamp(itemSlotsOpen, ItemSlotStart, ItemSlotMax);
                for (int i = ItemSlotMax - 1; i >= open; i--)
                    if (!string.IsNullOrEmpty(itemIds[i])) { open = i + 1; break; }
                return open;
            }
        }

        /// <summary>유물 칸을 amount개 더 연다. 이미 최대(5)면 false.</summary>
        public bool TryOpenItemSlot(int amount = 1)
        {
            int open = ItemSlotsOpen;
            if (amount <= 0 || open >= ItemSlotMax) return false;
            itemSlotsOpen = Mathf.Min(ItemSlotMax, open + amount);
            Changed();
            return true;
        }

        public string GetItemId(int slot)
        {
            if ((uint)slot >= ItemSlotMax) return "";
            EnsureItemSlots();
            return itemIds[slot] ?? "";
        }

        public int GetItemCooldown(int slot)
        {
            if ((uint)slot >= ItemSlotMax) return 0;
            EnsureItemSlots();
            return itemCooldowns[slot];
        }

        public int ItemCount
        {
            get
            {
                EnsureItemSlots();
                int n = 0;
                for (int i = 0; i < ItemSlotMax; i++) if (!string.IsNullOrEmpty(itemIds[i])) n++;
                return n;
            }
        }

        /// <summary>가장 앞 빈칸에 넣는다. 빈칸이 없으면 false.</summary>
        public bool TryAddItem(string itemId, out int slot)
        {
            slot = -1;
            if (string.IsNullOrEmpty(itemId)) return false;
            EnsureItemSlots();
            int open = ItemSlotsOpen;
            for (int i = 0; i < open; i++)
            {
                if (!string.IsNullOrEmpty(itemIds[i])) continue;
                itemIds[i] = itemId;
                itemCooldowns[i] = 0;
                slot = i;
                Changed();
                return true;
            }
            return false;
        }

        public bool TryReplaceItem(int slot, string itemId)
        {
            if ((uint)slot >= ItemSlotMax || slot >= ItemSlotsOpen || string.IsNullOrEmpty(itemId)) return false;
            EnsureItemSlots();
            itemIds[slot] = itemId;
            itemCooldowns[slot] = 0;
            Changed();
            return true;
        }

        public bool TryRemoveItem(int slot)
        {
            if ((uint)slot >= ItemSlotMax) return false;
            EnsureItemSlots();
            if (string.IsNullOrEmpty(itemIds[slot])) return false;
            itemIds[slot] = "";
            itemCooldowns[slot] = 0;
            Changed();
            return true;
        }

        public void ClearItems()
        {
            EnsureItemSlots();
            for (int i = 0; i < ItemSlotMax; i++) { itemIds[i] = ""; itemCooldowns[i] = 0; }
            Changed();
        }

        public void SetItemCooldown(int slot, int nodes)
        {
            if ((uint)slot >= ItemSlotMax) return;
            EnsureItemSlots();
            itemCooldowns[slot] = Mathf.Max(0, nodes);
            Changed();
        }

        /// <summary>노드 하나를 클리어할 때마다 모든 쿨타임을 1씩 줄인다 (ClearNode가 부른다).</summary>
        private void TickItemCooldowns()
        {
            EnsureItemSlots();
            for (int i = 0; i < ItemSlotMax; i++)
                if (itemCooldowns[i] > 0) itemCooldowns[i]--;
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

        /// <summary>슬롯 +1 (빈칸이 하나 늘어남). 최대치(5)면 false.</summary>
        public bool AddSlot(int amount = 1)
        {
            int max = GameData.Config.maxSlot;
            if (amount <= 0 || diceSlots.Count >= max) return false;
            for (int i = 0; i < amount && diceSlots.Count < max; i++) diceSlots.Add("");
            Changed();
            return true;
        }

        /// <summary>주사위 추가 (가장 앞의 빈칸). 빈칸이 없거나 없는 ID면 false.</summary>
        public bool TryAddDice(string diceId) => TryAddDice(diceId, out _);

        /// <summary>주사위 추가. 들어간 칸 번호를 slotIndex로 돌려준다 (실패면 -1).</summary>
        public bool TryAddDice(string diceId, out int slotIndex)
        {
            slotIndex = FirstEmptySlot();
            if (slotIndex < 0) return false;
            if (GameData.GetDice(diceId) == null) { slotIndex = -1; return false; }   // 없는 ID는 GameData가 오류를 남김

            diceSlots[slotIndex] = diceId;
            RecordObtained(diceId);
            Changed();
            return true;
        }

        /// <summary>주사위 버리기 (칸 번호). 그 칸은 빈칸이 된다. 최소 개수(1개)는 남아야 한다.</summary>
        public bool TryRemoveDice(int index)
        {
            if (index < 0 || index >= diceSlots.Count || IsSlotEmpty(index)) return false;
            if (DiceCount <= GameData.Config.minDiceInInventory) return false;

            diceSlots[index] = "";
            Changed();
            return true;
        }

        /// <summary>주사위 교체 (인벤토리가 꽉 찼을 때 새 주사위와 바꾸기). 빈칸은 교체할 수 없다 (TryAddDice 사용).</summary>
        public bool TryReplaceDice(int index, string newDiceId)
        {
            if (index < 0 || index >= diceSlots.Count || IsSlotEmpty(index)) return false;
            if (GameData.GetDice(newDiceId) == null) return false;

            diceSlots[index] = newDiceId;
            RecordObtained(newDiceId);
            Changed();
            return true;
        }

        /// <summary>두 칸의 주사위 위치를 맞바꾼다 (한쪽이 빈칸이면 옮기기). 둘 다 빈칸이거나 같은 칸이면 false.</summary>
        public bool TrySwapDice(int a, int b)
        {
            if (a == b || a < 0 || b < 0 || a >= diceSlots.Count || b >= diceSlots.Count) return false;
            if (IsSlotEmpty(a) && IsSlotEmpty(b)) return false;

            (diceSlots[a], diceSlots[b]) = (diceSlots[b], diceSlots[a]);
            Changed();
            return true;
        }

        private int FirstEmptySlot()
        {
            for (int i = 0; i < diceSlots.Count; i++)
                if (string.IsNullOrEmpty(diceSlots[i])) return i;
            return -1;
        }

        // ───────────────────────── 콤보 ─────────────────────────

        /// <summary>블랙잭 성공. 콤보를 올리고, 이번에 적용할 배율을 돌려준다 (2, 2.25 … 3).</summary>
        public float OnBlackjack()
        {
            combo++;
            RecordMaxCombo();
            Changed();
            return ComboMultiplier;
        }

        /// <summary>
        /// 전투 판정 결과의 콤보 수를 그대로 반영 (BattleFlow 전용: BattleResolver가 콤보를 계산함).
        /// </summary>
        public void SetComboFromBattle(int value)
        {
            value = Mathf.Max(0, value);
            if (value == combo) return;
            combo = value;
            RecordMaxCombo();
            Changed();
        }

        /// <summary>블랙잭이 아닌 턴(목표 미만 스탑, 버스트)이 나오면 호출.</summary>
        public void ResetCombo()
        {
            if (combo == 0) return;
            combo = 0;
            Changed();
        }

        // ───────────────────────── 진행 ─────────────────────────

        /// <summary>
        /// 이번 루프의 노드 목록 설정. 노드 생성 로직이 루프 시작 때 한 번 호출한다.
        /// 목록은 복사해서 들고 있으므로 넘긴 쪽 리스트를 나중에 바꿔도 영향 없음.
        /// 노드 번호는 0으로 돌아가고, 첫 노드가 보스류면 단계도 맞춰진다.
        /// </summary>
        public void SetNodes(IEnumerable<NodeData> newNodes)
        {
            nodes.Clear();
            if (newNodes != null)
            {
                foreach (var n in newNodes)
                {
                    if (n != null) nodes.Add(n.Clone());
                }
            }
            nodeIndex = 0;
            SyncPhaseWithCurrentNode();
            Changed();
        }

        /// <summary>노드에 몬스터 지정 (진입할 때 몬스터를 정하는 경우).</summary>
        public void SetNodeMonster(int index, string monsterId)
        {
            if (index < 0 || index >= nodes.Count) return;
            nodes[index].monsterId = monsterId ?? "";
            Changed();
        }

        /// <summary>노드에 적 주사위 목록 지정. 보통은 EnemyDiceGenerator.GetOrCreate가 부른다. 복사해서 들고 있다.</summary>
        public void SetNodeEnemyDice(int index, IEnumerable<string> diceIds)
        {
            if (index < 0 || index >= nodes.Count) return;
            var list = nodes[index].enemyDiceIds ??= new List<string>();
            list.Clear();
            if (diceIds != null)
            {
                foreach (var id in diceIds)
                {
                    if (!string.IsNullOrEmpty(id)) list.Add(id);
                }
            }
            Changed();
        }

        /// <summary>
        /// 노드 하나 클리어 (전투 승리 또는 상점 나가기). 점수 +1, 다음 노드로.
        /// 다음 노드가 중간 보스 / 보스면 단계가 자동으로 바뀐다 (목표 숫자 16 / 21).
        /// </summary>
        public void ClearNode()
        {
            clearedNodes++;
            nodeIndex++;
            TickItemCooldowns();
            shopItems.Clear();
            shopRerollCount = 0;
            SyncPhaseWithCurrentNode();
            Changed();
        }

        /// <summary>
        /// 목표 숫자 단계를 직접 올린다. 노드 목록을 쓰면 ClearNode / SetNodes가 자동으로 처리하므로
        /// 보통은 부를 필요 없다. 단계는 앞으로만 간다. 같거나 이전 단계를 넣으면 무시.
        /// </summary>
        public void EnterPhase(LoopPhase newPhase)
        {
            if (newPhase <= phase) return;
            phase = newPhase;
            Changed();
        }

        /// <summary>
        /// 보스를 잡고 다음 루프로. HP가 최대 체력의 일부(Config.loopHealRatio, 기본 30%)만큼 회복되고,
        /// 노드 번호와 단계가 처음으로 돌아가고, 노드 목록이 비워진다.
        /// 이어서 노드 생성 로직이 SetNodes로 새 루프의 노드를 넣는다.
        /// </summary>
        public void NextLoop()
        {
            loop++;
            int heal = Mathf.CeilToInt(maxHp * Mathf.Clamp01(GameData.Config.loopHealRatio));
            hp = Mathf.Min(maxHp, hp + heal);
            nodeIndex = 0;
            phase = LoopPhase.Start;
            nodes.Clear();
            shopItems.Clear();
            shopRerollCount = 0;
            rewardRerollLeft = RewardRerollCapacity;   // 루프마다 보상 리롤 횟수 초기화 (기본 + 보상으로 얻은 만큼)
            Changed();
        }

        // ───────────────────────── 상점 ─────────────────────────

        /// <summary>상점 품목 설정. 보통은 ShopGenerator.GetOrCreate가 부른다. 복사해서 들고 있다.</summary>
        public void SetShopItems(IEnumerable<ShopItem> items)
        {
            shopItems.Clear();
            if (items != null)
            {
                foreach (var item in items)
                {
                    if (item != null) shopItems.Add(item.Clone());
                }
            }
            Changed();
        }

        /// <summary>품목 품절 처리. 구매는 ShopGenerator.TryBuy를 쓸 것 (골드 차감과 효과 반영을 같이 함).</summary>
        internal void MarkShopItemSold(int index)
        {
            if (index < 0 || index >= shopItems.Count) return;
            shopItems[index].MarkSold();
            Changed();
        }

        /// <summary>다시 굴린 횟수 +1. 다시 굴리기는 ShopGenerator.TryReroll을 쓸 것 (비용 차감과 새 진열을 같이 함).</summary>
        internal void CountShopReroll()
        {
            shopRerollCount++;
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

        /// <summary>등장 기록 초기화 (모든 보스를 한 번씩 만난 뒤 엔드리스에서 다시 처음부터).</summary>
        public void ClearUsedBosses()
        {
            if (usedBossIds.Count == 0) return;
            usedBossIds.Clear();
            Changed();
        }

        // ───────────────────────── 엔딩 ─────────────────────────

        /// <summary>엔딩 도달 기록 (EndingLoop 클리어 시 RunFlow가 호출).</summary>
        public void MarkEndingShown()
        {
            if (endingShown) return;
            endingShown = true;
            Changed();
        }

        /// <summary>엔딩 후 엔드리스 선택 (RunFlow가 호출).</summary>
        public void StartEndless()
        {
            if (endless) return;
            endless = true;
            Changed();
        }

        // ───────────────────────── 난수 상태 ─────────────────────────

        /// <summary>
        /// 맵·보스·몬스터 추첨용 난수 상태 기록 (RunFlow가 저장 직전에 호출). UI와 상관없어 OnChanged는 부르지 않는다.
        /// </summary>
        public void SetRngState(ulong state, ulong inc)
        {
            rngState = state.ToString();
            rngInc = inc.ToString();
        }

        /// <summary>저장된 난수 상태. 없거나 읽을 수 없으면 false (새 시드로 시작하면 된다).</summary>
        public bool TryGetRngState(out ulong state, out ulong inc)
        {
            inc = 0;
            return ulong.TryParse(rngState, out state) & ulong.TryParse(rngInc, out inc);
        }

        // ───────────────────────── 기록 (게임 오버 화면) ─────────────────────────

        /// <summary>플레이 시간 측정 시작 (Run.StartNew / Run.Load가 부른다).</summary>
        public void ResumeClock()
        {
            if (_clockStartedAt < 0) _clockStartedAt = Now;
        }

        /// <summary>지금까지 흐른 시간을 playSeconds에 더하고 계속 잰다 (저장 직전에 SaveManager가 부른다).</summary>
        public void FlushPlayTime()
        {
            if (_clockStartedAt < 0) return;
            double now = Now;
            playSeconds += Math.Max(0, now - _clockStartedAt);
            _clockStartedAt = now;
        }

        /// <summary>시간을 더하고 멈춘다 (게임 오버 / 엔딩 후 마무리). 결과 화면을 보는 동안은 세지 않는다.</summary>
        public void StopClock()
        {
            FlushPlayTime();
            _clockStartedAt = -1;
        }

        /// <summary>테스트용: 플레이 시간을 더한다.</summary>
        internal void AddPlayTimeForTest(double seconds) => playSeconds += seconds;

        private static double Now => Time.realtimeSinceStartupAsDouble;   // 실제 시간 (배속 / 일시 정지 영향 없음)

        private void RecordObtained(string diceId) => (obtainedDiceIds ??= new List<string>()).Add(diceId);

        private void RecordMaxCombo()
        {
            if (combo > maxCombo) maxCombo = combo;
        }

        // ───────────────────────── 검사 ─────────────────────────

        /// <summary>
        /// 불러온 저장 데이터가 지금 데이터와 맞는지 검사 (SaveManager가 이어 하기 전에 부른다).
        /// 시트를 고친 뒤 없어진 ID, 범위를 벗어난 값이 있으면 false와 이유.
        /// </summary>
        public bool Validate(out string reason)
        {
            var cfg = GameData.Config;

            if (maxHp <= 0 || hp <= 0 || hp > maxHp) return Invalid($"HP {hp}/{maxHp}", out reason);
            if (atk < 0) return Invalid($"공격력 {atk}", out reason);
            if (counterCount < 0 || counterCount > Mathf.Max(cfg.maxCounter, RuntimeTuning.MaxCounter)) return Invalid($"카운터 {counterCount}", out reason);
            if (gold < 0) return Invalid($"골드 {gold}", out reason);
            if (rewardRerollBonus < 0 || rewardRerollLeft < 0) return Invalid($"보상 리롤 {rewardRerollLeft} / 누적 {rewardRerollBonus}", out reason);
            if (loop < 1 || combo < 0 || clearedNodes < 0) return Invalid($"루프 {loop} / 콤보 {combo} / 점수 {clearedNodes}", out reason);
            if (maxCombo < 0 || playSeconds < 0 || double.IsNaN(playSeconds) || double.IsInfinity(playSeconds))
                return Invalid($"기록 (최고 콤보 {maxCombo} / 플레이 시간 {playSeconds})", out reason);
            // 얻은 주사위 목록은 표시용이라 시트에서 지워진 ID가 있어도 불러오기를 막지 않는다 (화면에서 건너뜀)

            if (diceSlots == null || diceSlots.Count < 1 || diceSlots.Count > cfg.maxSlot)
                return Invalid($"슬롯 수 {diceSlots?.Count}", out reason);
            foreach (var id in diceSlots)
                if (!string.IsNullOrEmpty(id) && GameData.Dice.Get(id) == null) return Invalid($"없는 주사위 '{id}'", out reason);
            if (DiceCount < cfg.minDiceInInventory) return Invalid($"주사위 {DiceCount}개", out reason);

            // 노드 목록이 있을 때만 번호 범위 검사 (목록 없이 진행하는 경우도 허용)
            if (nodes == null || nodeIndex < 0 || (nodes.Count > 0 && nodeIndex > nodes.Count))
                return Invalid($"노드 번호 {nodeIndex}/{nodes?.Count}", out reason);
            foreach (var n in nodes)
            {
                if (n == null) continue;
                if (n.HasMonster && GameData.Monsters.Get(n.monsterId) == null)
                    return Invalid($"없는 몬스터 '{n.monsterId}'", out reason);
                if (n.enemyDiceIds != null)
                    foreach (var id in n.enemyDiceIds)
                        if (GameData.Dice.Get(id) == null) return Invalid($"없는 적 주사위 '{id}'", out reason);
            }

            if (shopItems != null)
            {
                foreach (var item in shopItems)
                    if (!IsValidOffer(item?.Offer)) return Invalid($"상점 품목 '{item?.Offer}'", out reason);
            }
            if (shopRerollCount < 0) return Invalid($"상점 다시 굴린 횟수 {shopRerollCount}", out reason);

            reason = null;
            return true;
        }

        /// <summary>보상 / 상점 후보가 지금 데이터에 있는지 (보상 ID, 주사위면 주사위 ID).</summary>
        public static bool IsValidOffer(RewardOffer offer)
        {
            if (offer == null || GameData.Rewards.Get(offer.rewardId) == null) return false;
            return !offer.IsDice || GameData.Dice.Get(offer.diceId) != null;
        }

        private static bool Invalid(string what, out string reason)
        {
            reason = what;
            return false;
        }

        // ───────────────────────── 내부 ─────────────────────────

        private void Changed() => OnChanged?.Invoke();

        // 지금 노드가 중간 보스 / 보스면 그 단계까지 올린다 ("조우부터" 목표 숫자 변경, 기획서 4-3)
        private void SyncPhaseWithCurrentNode()
        {
            var node = CurrentNode;
            if (node == null) return;

            LoopPhase target = node.type == NodeType.Boss ? LoopPhase.Boss
                             : node.type == NodeType.MidBoss ? LoopPhase.MidBoss
                             : phase;
            if (target > phase) phase = target;
        }

        public override string ToString()
        {
            return $"HP {hp}/{maxHp}, ATK {atk}, 카운터 {counterCount}, 슬롯 {DiceCount}/{SlotCount} " +
                   $"[{string.Join(",", diceSlots.ConvertAll(id => string.IsNullOrEmpty(id) ? "_" : id))}], 골드 {gold}, 루프 {loop} 노드 {nodeIndex}/{nodes.Count} ({phase}), " +
                   $"콤보 {combo}(최고 {MaxCombo}), 점수 {clearedNodes}, 얻은 주사위 {ObtainedDiceIds.Count}개" +
                   (endingShown ? (endless ? ", 엔드리스" : ", 엔딩") : "") +
                   (shopItems.Count > 0 ? $", 상점 [{string.Join(", ", shopItems)}]" : "") +
                   (shopRerollCount > 0 ? $" (다시 굴림 {shopRerollCount}회)" : "");
        }
    }
}
