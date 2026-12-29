using System.Collections.Generic;
using Cysharp.Text;
using Data;

namespace DiceHero.GameSystem.Items
{
    /// <summary>아이템 효과 종류. 전부 패시브(버튼 없음)다.</summary>
    public enum ItemKind : byte
    {
        None = 0,
        // 굴림
        FirstRollDouble,   // 턴의 첫 굴림 눈 2배
        EqualDice,         // 연속으로 던진 두 주사위 눈이 같으면 공격 피해 +N (같은 쌍마다)
        StoredRoll,        // 전투 첫 턴의 첫 굴림 눈을 저장 → 다음 행동의 공격력으로 사용
        TotalStack,        // 주사위 총합 누적 50마다 다음 행동 공격력 +N
        // 버스트
        BurstGuard,        // 버스트 1회 방지 (쿨타임)
        BurstRevenge,      // 버스트 시 총합의 N% → 다음 공격 피해 증가
        // 행동별 강화
        AttackBoost,       // 공격할 때 공격력 +N
        HealBoost,         // 회복할 때 공격력 +N
        CounterBoost,      // 카운터할 때 공격력 +N
        // 비교/순서
        WeakContempt,      // 적 총합이 내 총합보다 낮으면 공격 피해 +N
        Unyielding,        // 적 총합이 내 총합보다 높으면 공격 피해 +N
        FirstMover,        // 선공일 때 공격력 +N
        SecondMover,       // 후공일 때 공격력 +N
        // 상태 비례/누적
        LowHpPower,        // 잃은 체력 10%마다 공격력 +N
        DpPower,           // 소지 DP N마다 공격력 +1
        PainStack,         // 피해를 입은 턴마다 공격력 +N (전투 종료 시 초기화)
        HitStack,          // 공격이 적중할 때마다 공격력 +N (전투 종료 시 초기화)
        KillPermAtk,       // 적 처치 시 공격력 영구 +N (쿨타임)
        // 회복/피해 연동
        Lifesteal,         // 공격 적중 시 체력 +N
        HealShare,         // 내가 회복을 고르면, 적 회복량의 N%만큼 같이 회복
        HealToDamage,      // 내 회복량의 N%만큼 적에게 피해
        PainShare,         // 내가 잃은 체력의 N%만큼 적에게 피해
        EnemyTick,         // 매 턴 적에게 공격력의 N% 피해 (최소 1)
        SelfRegen,         // 격턴(짝수 턴)마다 회복력의 N% 회복 (최소 1)
        // 생존
        SurviveOne,        // 치명타를 체력 1로 버팀 (쿨타임)
        Revive,            // 사망 시 최대 체력을 N%로 줄이고 그 체력을 가득 채워 부활 (쿨타임)
        Substitute,        // 피해 1회 무시 (쿨타임)
        // 전투 시작/종료
        EqualizeHp,        // 다음 적 체력을 내 현재 체력과 같게 (쿨타임)
        PurgeEffect,       // 다음 적의 특수 효과 제거 (일반 몬스터만, 쿨타임)
        DiceSteal,         // 적 처치 시 N% 확률로 적 주사위 1개 획득
        DpGain             // DP(골드) 획득량 +N%
    }

    /// <summary>아이템 한 종류의 불변 정의. 수치는 ItemCatalog 등록 줄에서 고친다.</summary>
    public sealed class ItemDefinition
    {
        public readonly string Id;
        public readonly ItemKind Kind;
        public readonly string Name;
        public readonly string Desc;
        public readonly int Value;       // 효과 수치 N (종류마다 의미가 다름, 위 enum 주석 참고)
        public readonly int Cooldown;    // 발동 후 쉬는 노드 수. 0 = 쿨타임 없음
        public readonly Grade Grade;     // 영웅(Epic) / 전설(Legend). 같은 효과(Kind)의 전설은 영웅보다 수치가 좋다

        public ItemDefinition(string id, ItemKind kind, string name, string desc, int value, int cooldown, Grade grade = Grade.Epic)
        { Id = id; Kind = kind; Name = name; Desc = desc; Value = value; Cooldown = cooldown; Grade = grade; }

        /// <summary>같은 유물인가. 등급이 달라도 효과 종류(Kind)가 같으면 같은 유물이다 (중첩 불가).</summary>
        public bool IsSameRelic(ItemDefinition other) => other != null && other.Kind == Kind;
    }

    /// <summary>
    /// 아이템 목록. 수치/문구는 구글 시트 Item 탭에서 고친다 (게임 시작 때 GameDataLoader가 UseSheet로 넣는다).
    /// 아래 Add 줄은 시트를 못 읽었거나 시트에 없는 ID일 때 쓰는 예비 값이다.
    /// Get("ITEM_BURSTGUARD") 처럼 ID(= "ITEM_" + 종류 이름 대문자)로 찾는다.
    /// </summary>
    public static class ItemCatalog
    {
        private static readonly List<ItemDefinition> _all = new List<ItemDefinition>(32);
        private static readonly Dictionary<string, ItemDefinition> _byId = new Dictionary<string, ItemDefinition>(32);

        static ItemCatalog()
        {
            Add(ItemKind.FirstRollDouble, "행운의 첫 던지기", "매 턴 처음 던진 주사위의 눈이 2배가 된다.", 0, 0, Grade.Epic);
            Add(ItemKind.EqualDice, "쌍둥이 눈", "연속으로 던진 두 주사위의 눈이 같으면 공격 피해 +{0}.", 5, 0, Grade.Epic);
            Add(ItemKind.StoredRoll, "눈의 저장고", "전투의 첫 턴에 처음 던진 눈을 저장해 다음 행동의 공격력으로 쓴다. (첫 턴이 버스트면 저장 안 됨)", 0, 0, Grade.Epic);
            Add(ItemKind.TotalStack, "누적의 기운", "주사위 총합이 누적 50을 채울 때마다 다음 행동의 공격력 +{0}.", 2, 0, Grade.Epic);

            Add(ItemKind.BurstGuard, "버스트 방어", "버스트를 1회 막는다. (쿨타임 {1}노드)", 0, 5, Grade.Legend);
            Add(ItemKind.BurstRevenge, "분노의 파편", "버스트하면 날아간 총합의 {0}%만큼 다음 공격 피해가 늘어난다.", 10, 0, Grade.Epic);

            Add(ItemKind.AttackBoost, "공격 강화", "공격할 때 공격력 +{0}.", 2, 0, Grade.Epic);
            Add(ItemKind.HealBoost, "회복 강화", "회복할 때 회복력 +{0}.", 2, 0, Grade.Epic);
            Add(ItemKind.CounterBoost, "카운터 강화", "카운터할 때 공격력 +{0}.", 2, 0, Grade.Epic);

            Add(ItemKind.WeakContempt, "약자멸시", "적의 총합이 나보다 낮으면 공격 피해 +{0}.", 3, 0, Grade.Epic);
            Add(ItemKind.Unyielding, "불굴", "적의 총합이 나보다 높으면 공격 피해 +{0}.", 3, 0, Grade.Epic);
            Add(ItemKind.FirstMover, "선제의 기세", "선공일 때 공격력 +{0}.", 3, 0, Grade.Epic);
            Add(ItemKind.SecondMover, "후발의 기세", "후공일 때 공격력 +{0}.", 3, 0, Grade.Epic);

            Add(ItemKind.LowHpPower, "배수의 진", "잃은 체력 10%마다 공격력 +{0}.", 1, 0, Grade.Epic);
            Add(ItemKind.DpPower, "도파민 중독", "소지한 DP {0}마다 공격력 +1.", 100, 0, Grade.Epic);
            Add(ItemKind.PainStack, "고통의 축적", "피해를 입은 턴마다 공격력 +{0}. (전투가 끝나면 초기화)", 1, 0, Grade.Epic);
            Add(ItemKind.HitStack, "타격의 리듬", "공격이 적중할 때마다 공격력 +{0}. (전투가 끝나면 초기화)", 1, 0, Grade.Epic);
            Add(ItemKind.KillPermAtk, "처치의 증표", "적을 처치하면 공격력이 영구히 +{0}. (쿨타임 {1}노드)", 1, 5, Grade.Legend);

            Add(ItemKind.Lifesteal, "흡혈", "공격이 적중하면 체력 +{0}.", 5, 0, Grade.Epic);
            Add(ItemKind.HealShare, "회복 공유", "내가 회복을 고르면 적 회복량의 {0}%만큼 함께 회복한다.", 10, 0, Grade.Epic);
            Add(ItemKind.HealToDamage, "역류", "내 회복량의 {0}%만큼 적에게 피해를 준다.", 50, 0, Grade.Epic);
            Add(ItemKind.PainShare, "통각 공유", "내가 잃은 체력의 {0}%만큼 적도 잃는다. (최소 1)", 10, 0, Grade.Epic);
            Add(ItemKind.EnemyTick, "독안개", "매 턴 적에게 공격력의 {0}%만큼 피해를 준다. (최소 1)", 10, 0, Grade.Epic);
            Add(ItemKind.SelfRegen, "격턴 재생", "짝수 턴마다 회복력의 {0}%만큼 체력을 회복한다. (최소 1)", 10, 0, Grade.Epic);

            Add(ItemKind.SurviveOne, "끈질긴 생명", "치명적인 피해를 받아도 체력 1로 버틴다. (쿨타임 {1}노드)", 0, 5, Grade.Legend);
            Add(ItemKind.Revive, "부활", "쓰러지면 최대 체력이 {0}%로 줄어든 채, 체력을 가득 채워 부활한다. (쿨타임 {1}노드)", 35, 5, Grade.Legend);
            Add(ItemKind.Substitute, "대타 출동", "받는 피해를 1회 무시한다. (쿨타임 {1}노드)", 0, 5, Grade.Epic);

            Add(ItemKind.EqualizeHp, "체력 동기화", "다음 적의 체력을 내 현재 체력과 같게 만든다. (쿨타임 {1}노드)", 0, 5, Grade.Legend);
            Add(ItemKind.PurgeEffect, "특성 제거", "다음 일반 적의 특수 효과를 제거한다. (중간/최종 보스 제외, 쿨타임 {1}노드)", 0, 3, Grade.Epic);
            Add(ItemKind.DiceSteal, "주사위 약탈", "적을 처치하면 {0}% 확률로 적의 주사위 1개를 빼앗는다. (빈 칸이 없으면 실패)", 2, 0, Grade.Legend);
            Add(ItemKind.DpGain, "도파민 수집가", "DP 획득량 +{0}%.", 20, 0, Grade.Legend);
        }

        private static void Add(ItemKind kind, string name, string descFormat, int value, int cooldown, Grade grade)
        {
            string id = "ITEM_" + kind.ToString().ToUpperInvariant();
            var def = new ItemDefinition(id, kind, name, ZString.Format(descFormat, value, cooldown), value, cooldown, grade);
            _all.Add(def);
            _byId[id] = def;
        }

        /// <summary>
        /// 시트(Item 탭) 값으로 목록을 바꾼다. 표가 없거나 비어 있으면 코드 값을 그대로 쓴다.
        /// Enabled를 끈 아이템은 All에서만 빠지고 Get으로는 찾아진다 (이미 가진 세이브가 깨지지 않게).
        /// </summary>
        public static void UseSheet(ItemTable table)
        {
            if (table == null || table.Rows.Count == 0) return;

            _all.Clear();
            foreach (ItemData row in table.Rows)
            {
                var def = new ItemDefinition(row.id, row.kind, row.name,
                    ZString.Format(row.desc, row.value, row.cooldown), row.value, row.cooldown, row.grade);
                _byId[row.id] = def;
                if (row.enabled) _all.Add(def);
            }
        }

        /// <summary>새로 얻을 수 있는 아이템 전체 (시트에서 Enabled를 끈 것은 빠진다).</summary>
        public static IReadOnlyList<ItemDefinition> All => _all;

        public static ItemDefinition Get(string id)
            => !string.IsNullOrEmpty(id) && _byId.TryGetValue(id, out ItemDefinition d) ? d : null;
    }
}
