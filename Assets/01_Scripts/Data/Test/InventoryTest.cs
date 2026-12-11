using System;
using Core;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;
using UnityEngine;

namespace Data.Test
{
    /// <summary>
    /// 주사위 변환기 + DiceInventory ↔ RunState 연결 확인용. 빈 오브젝트에 붙이고 Play. 각 줄이 [OK]로 나오면 통과.
    /// 확인 후 지워도 된다.
    /// </summary>
    public class InventoryTest : MonoBehaviour
    {
        private int _pass, _fail;
        private int _events;
        private InventoryChangedEvent _lastEvent;

        private void Start()
        {
            SystemEventBus.Subscribe<InventoryChangedEvent>(OnInventoryChanged);
            try
            {
                TestConverter();
                TestInventory();
                TestRoll();
            }
            finally
            {
                SystemEventBus.Unsubscribe<InventoryChangedEvent>(OnInventoryChanged);
            }

            if (_fail == 0) Utils.Log($"[InventoryTest] 전체 통과 ({_pass}개)");
            else Utils.LogError($"[InventoryTest] 실패 {_fail}개 / 통과 {_pass}개");
        }

        private void OnInventoryChanged(in InventoryChangedEvent e)
        {
            _events++;
            _lastEvent = e;
        }

        // ① 변환기
        private void TestConverter()
        {
            var normal = DiceDefinitions.Get("DICE_NORMAL");
            Check("DICE_NORMAL → 1~6, Random, 효과 없음",
                normal != null && normal.Id == "DICE_NORMAL" && normal.FaceCount == 6 && normal.GetFace(0) == 1 &&
                normal.Mode == DiceRollMode.Random && normal.Effect == DiceEffect.None);
            Check("같은 ID는 같은 객체 재사용", ReferenceEquals(normal, DiceDefinitions.Get("DICE_NORMAL")));
            Check("없는 ID / 빈 ID → null", DiceDefinitions.Get("") == null && DiceDefinitions.Lookup.Get(null) == null);

            // 시트의 모든 주사위가 변환되는지 + 효과 매핑
            bool allOk = true;
            foreach (var d in GameData.Dice.Rows)
            {
                var def = DiceDefinitions.Get(d.id);
                if (def == null || def.FaceCount != d.faces.Length || def.MaxUsesPerBattle != Mathf.Max(0, d.perBattleLimit)) { allOk = false; continue; }
                if ((d.effectType == DiceEffectType.Choose) != (def.Mode == DiceRollMode.Choose)) allOk = false;
                if ((d.effectType == DiceEffectType.Gold) != (def.Effect == DiceEffect.GoldOnRoll)) allOk = false;
            }
            Check($"Dice 탭 {GameData.Dice.Rows.Count}종 모두 변환, Choose/Gold 매핑 일치", allOk);
        }

        // ② 인벤토리 ↔ RunState
        private void TestInventory()
        {
            var run = RunState.CreateNew();
            var inv = new DiceInventory(run);

            Check("시작: 3칸, 주사위 2개, 2번 칸 빈칸",
                inv.Capacity == 3 && inv.Count == 2 && inv.IsEmpty(2) && inv.Slots[0].Definition.Id == "DICE_NORMAL");

            _events = 0;
            Check("추가 → 2번 칸, RunState에도 반영",
                inv.TryAdd("DICE_GIANT", out int slot, out _) && slot == 2 && run.GetDiceId(2) == "DICE_GIANT");
            Check("추가 이벤트 (Added, 2번, DICE_GIANT)",
                _events == 1 && _lastEvent.Kind == InventoryChangeKind.Added && _lastEvent.SlotIndex == 2 && _lastEvent.DiceId == "DICE_GIANT");

            Check("꽉 차면 Full", !inv.TryAdd("DICE_EVEN", out _, out var e1) && e1 == InventoryError.Full);
            Check("없는 ID → NullDefinition", !inv.TryAdd("DICE_XXX", out _, out var e2) && e2 == InventoryError.NullDefinition);

            Check("교체 0번 → DICE_EVEN (RunState 반영, 이전 ID 이벤트)",
                inv.TryReplace(0, "DICE_EVEN", out _) && run.GetDiceId(0) == "DICE_EVEN" && _lastEvent.PreviousDiceId == "DICE_NORMAL");

            Check("버리기 1번 → 빈칸, RunState도 빈칸",
                inv.TryDiscard(1, out _) && inv.IsEmpty(1) && run.IsSlotEmpty(1) && inv.Count == 2);
            Check("빈칸 교체 → SlotEmpty", !inv.TryReplace(1, "DICE_ODD", out var e3) && e3 == InventoryError.SlotEmpty);

            inv.TryDiscard(0, out _);
            Check("마지막 1개는 못 버림 → LastDice",
                !inv.TryDiscard(2, out var e4) && e4 == InventoryError.LastDice && inv.Count == 1 && !inv.CanDiscard(2));

            inv.SetLocked(true);
            Check("전투 중 잠금 → Locked, 변화 없음",
                !inv.TryAdd("DICE_ODD", out _, out var e5) && e5 == InventoryError.Locked && inv.Count == 1);
            inv.SetLocked(false);

            // 보상으로 슬롯 +1 (RunState만 바뀜) → 인벤토리 자동 맞춤
            _events = 0;
            RewardRoller.Apply(new RewardOffer("RWD_SLOT_L"), run);
            Check("보상 슬롯 +1 → 인벤토리 4칸, Reset 이벤트",
                inv.Capacity == 4 && inv.IsEmpty(3) && _events == 1 && _lastEvent.Kind == InventoryChangeKind.Reset);

            // 전투 상태 유지: 칸 구성이 안 바뀐 칸은 같은 DiceSlot 객체
            var keep = inv.Slots[2];
            keep.UsesThisBattle = 1;
            run.AddGold(10);   // 인벤토리와 무관한 변경
            Check("인벤토리와 무관한 변경엔 칸 유지 (전투 상태 보존)", ReferenceEquals(keep, inv.Slots[2]) && inv.Slots[2].UsesThisBattle == 1);
            inv.ResetBattleState();
            Check("ResetBattleState → 사용 횟수 0", inv.Slots[2].UsesThisBattle == 0);

            Check("TryExpand → 5칸", inv.TryExpand(out _) && inv.Capacity == 5 && run.SlotCount == 5);
            Check("최대치 → AtMaxCapacity", !inv.TryExpand(out var e6) && e6 == InventoryError.AtMaxCapacity);

            // 저장 → 불러오기 → 다시 연결
            var loaded = JsonUtility.FromJson<RunState>(JsonUtility.ToJson(run));
            inv.Bind(loaded);
            bool same = inv.Capacity == run.SlotCount && inv.Count == run.DiceCount;
            for (int i = 0; i < inv.Capacity; i++)
                if ((inv.Slots[i]?.Definition.Id ?? "") != run.GetDiceId(i)) same = false;
            Check("JSON 저장 → 불러온 런에 Bind → 칸 구성 그대로", same);

            run.TryAddDice("DICE_ODD");   // 예전 런을 바꿔도
            Check("Bind 후엔 예전 런 변경에 반응 안 함", inv.Run == loaded && inv.Count == loaded.DiceCount && inv.Count != run.DiceCount);

            inv.Dispose();
        }

        // ③ DiceRoller에 그대로 넘기기
        private void TestRoll()
        {
            var run = RunState.CreateNew();
            var inv = new DiceInventory(run);
            var turn = new DiceTurnState();
            var sel = new[] { new DiceSelection(0), new DiceSelection(1) };

            bool ok = DiceRoller.TryRoll(inv.Slots, inv.Capacity, new ReadOnlySpan<DiceSelection>(sel),
                                         ref turn, new DiceRng(42), out DiceRollBatch batch, out _);
            Check("인벤토리 칸으로 굴리기 (2개, 눈 1~6, DefinitionId = DICE_NORMAL)",
                ok && batch.Count == 2 && batch.BatchSum >= 2 && batch.BatchSum <= 12 && batch.R0.DefinitionId == "DICE_NORMAL");

            var empty = new[] { new DiceSelection(2) };
            Check("빈칸 굴리기 → InvalidSlot",
                !DiceRoller.TryRoll(inv.Slots, inv.Capacity, new ReadOnlySpan<DiceSelection>(empty),
                                    ref turn, new DiceRng(1), out _, out var err) && err == DiceRollError.InvalidSlot);
            inv.Dispose();
        }

        private void Check(string label, bool ok)
        {
            if (ok) { _pass++; Utils.Log($"[InventoryTest][OK] {label}"); }
            else { _fail++; Utils.LogError($"[InventoryTest][FAIL] {label}"); }
        }
    }
}
