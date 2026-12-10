using System;
using Core;
using Cysharp.Text;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Events;

namespace DiceHero.GameSystem.Inventory
{
    /// <summary>
    /// 주사위 인벤토리. 기본 3칸(보상으로 최대 5칸), 일반 주사위도 한 칸을 차지하며 중복 소지 가능.
    /// 최소 1개의 주사위는 항상 남는다. Slots/Capacity를 DiceRoller.TryRoll에 그대로 넘길 수 있다.
    /// 변경에 성공하면 SystemEventBus로 InventoryChangedEvent를 발행한다. 메인 스레드 전용.
    /// </summary>
    public sealed class DiceInventory
    {
        public const int StartCapacity = 3;
        public const int MaxCapacity = 5;

        private readonly DiceSlot[] _slots = new DiceSlot[MaxCapacity];   // null = 빈칸, 인덱스 ≥ Capacity = 아직 안 열린 칸
        private int _capacity;
        private int _count;
        private bool _locked;

        public DiceInventory() { ResetCore(); }

        /// <summary>DiceRoller에 넘기는 칸 배열. 외부에서 직접 채우지 말고 Try* 메서드를 사용할 것.</summary>
        public DiceSlot[] Slots => _slots;
        public int Capacity => _capacity;
        public int Count => _count;
        public bool IsFull => _count >= _capacity;
        public bool IsLocked => _locked;
        public bool CanExpand => _capacity < MaxCapacity;

        public bool IsValidSlot(int index) => (uint)index < (uint)_capacity;
        public bool IsEmpty(int index) => IsValidSlot(index) && _slots[index] == null;
        public DiceSlot GetSlot(int index) => IsValidSlot(index) ? _slots[index] : null;

        /// <summary>UI "버리기" 버튼 활성화 판단용.</summary>
        public bool CanDiscard(int index) => !_locked && IsValidSlot(index) && _slots[index] != null && _count > 1;

        // ---------------- 변경 ----------------

        /// <summary>가장 앞의 빈칸에 추가. 빈칸이 없으면 Full → 호출 측이 TryReplace로 이어간다.</summary>
        public bool TryAdd(DiceDefinition definition, out int slotIndex, out InventoryError error)
        {
            slotIndex = -1;
            if (_locked) return Fail(InventoryError.Locked, out error);
            if (definition == null) return Fail(InventoryError.NullDefinition, out error);

            for (int i = 0; i < _capacity; i++)
            {
                if (_slots[i] != null) continue;
                _slots[i] = new DiceSlot(definition);
                _count++;
                slotIndex = i;
                error = InventoryError.None;
                Publish(InventoryChangeKind.Added, i, definition.Id, -1);
                return true;
            }
            return Fail(InventoryError.Full, out error);
        }

        /// <summary>해당 칸의 주사위를 새 주사위로 교체(기존 주사위는 사라진다).</summary>
        public bool TryReplace(int slotIndex, DiceDefinition definition, out InventoryError error)
        {
            if (_locked) return Fail(InventoryError.Locked, out error);
            if (definition == null) return Fail(InventoryError.NullDefinition, out error);
            if (!IsValidSlot(slotIndex)) return Fail(InventoryError.InvalidSlot, out error);

            DiceSlot old = _slots[slotIndex];
            if (old == null) return Fail(InventoryError.SlotEmpty, out error);

            _slots[slotIndex] = new DiceSlot(definition);   // 새 칸 객체: 전투별 상태 초기화
            error = InventoryError.None;
            Publish(InventoryChangeKind.Replaced, slotIndex, definition.Id, old.Definition.Id);
            return true;
        }

        public bool TryDiscard(int slotIndex, out InventoryError error)
        {
            if (_locked) return Fail(InventoryError.Locked, out error);
            if (!IsValidSlot(slotIndex)) return Fail(InventoryError.InvalidSlot, out error);

            DiceSlot old = _slots[slotIndex];
            if (old == null) return Fail(InventoryError.SlotEmpty, out error);
            if (_count <= 1) return Fail(InventoryError.LastDice, out error);

            _slots[slotIndex] = null;
            _count--;
            error = InventoryError.None;
            Publish(InventoryChangeKind.Discarded, slotIndex, -1, old.Definition.Id);
            return true;
        }

        /// <summary>보상: 주사위 슬롯 +1 (최대 5칸).</summary>
        public bool TryExpand(out InventoryError error)
        {
            if (_locked) return Fail(InventoryError.Locked, out error);
            if (_capacity >= MaxCapacity) return Fail(InventoryError.AtMaxCapacity, out error);

            _capacity++;
            error = InventoryError.None;
            Publish(InventoryChangeKind.CapacityExpanded, _capacity - 1, -1, -1);
            return true;
        }

        // ---------------- 전투/런 수명주기 ----------------

        /// <summary>전투 중에는 true. 굴리기 상태(RolledMask)가 칸 번호에 묶여 있어 전투 중 변경을 막는다.</summary>
        public void SetLocked(bool locked) => _locked = locked;

        /// <summary>새 전투 시작 시 호출: 칸별 사용 횟수·봉인 상태 초기화.</summary>
        public void ResetBattleState()
        {
            for (int i = 0; i < _capacity; i++)
                _slots[i]?.ResetBattleState();
        }

        /// <summary>게임 오버/새로 하기: 3칸, 일반 주사위 2개 + 빈칸 1. 잠금도 해제한다.</summary>
        public void ResetToStart()
        {
            ResetCore();
            Publish(InventoryChangeKind.Reset, -1, -1, -1);
        }

        // ---------------- 저장/복원 ----------------

        public InventorySaveData ToSaveData()
        {
            var ids = new int[_capacity];
            for (int i = 0; i < _capacity; i++)
                ids[i] = _slots[i] != null ? _slots[i].Definition.Id : -1;
            return new InventorySaveData { Capacity = _capacity, DiceIds = ids };
        }

        /// <summary>검증을 모두 통과해야만 적용한다(실패 시 기존 인벤토리 유지).</summary>
        public bool TryRestore(in InventorySaveData data, IDiceDefinitionLookup lookup, out InventoryError error)
        {
            if (lookup == null || data.DiceIds == null
                || data.Capacity < StartCapacity || data.Capacity > MaxCapacity
                || data.DiceIds.Length < data.Capacity)
                return FailRestore(out error);

            DiceDefinition[] defs = new DiceDefinition[data.Capacity];
            int count = 0;
            for (int i = 0; i < data.Capacity; i++)
            {
                int id = data.DiceIds[i];
                if (id < 0) continue;                       // 빈칸
                DiceDefinition def = lookup.Get(id);
                if (def == null) return FailRestore(out error);   // 알 수 없는 id
                defs[i] = def;
                count++;
            }
            if (count < 1) return FailRestore(out error);   // 최소 1개 규칙

            Array.Clear(_slots, 0, _slots.Length);
            for (int i = 0; i < data.Capacity; i++)
                if (defs[i] != null) _slots[i] = new DiceSlot(defs[i]);
            _capacity = data.Capacity;
            _count = count;
            _locked = false;

            error = InventoryError.None;
            Publish(InventoryChangeKind.Reset, -1, -1, -1);
            return true;
        }

        // ---------------- 내부 ----------------

        private void ResetCore()
        {
            Array.Clear(_slots, 0, _slots.Length);
            _capacity = StartCapacity;
            _slots[0] = new DiceSlot(DiceDefinition.Normal);
            _slots[1] = new DiceSlot(DiceDefinition.Normal);
            _count = 2;
            _locked = false;
        }

        private static void Publish(InventoryChangeKind kind, int slot, int diceId, int previousId)
            => SystemEventBus.Publish(new InventoryChangedEvent(kind, slot, diceId, previousId));

        private static bool Fail(InventoryError e, out InventoryError error) { error = e; return false; }

        private static bool FailRestore(out InventoryError error)
        {
            error = InventoryError.InvalidSaveData;
            Utils.LogWarning(ZString.Format("[Inventory] 저장 데이터 복원 실패: {0}", error));
            return false;
        }
    }
}
