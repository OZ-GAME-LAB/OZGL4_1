using Core;
using Cysharp.Text;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Events;
using System;


namespace DiceHero.GameSystem.Inventory
{
    /// <summary>
    /// 주사위 인벤토리. 기본 3칸(보상으로 최대 5칸), 일반 주사위도 한 칸을 차지하며 중복 소지 가능.
    /// 최소 1개의 주사위는 항상 남는다. Slots/Capacity를 DiceRoller.TryRoll에 그대로 넘길 수 있다.
    /// 변경에 성공하면 SystemEventBus로 InventoryChangedEvent를 발행한다. 메인 스레드 전용.
    /// 저장되는 칸 구성(어느 칸에 어떤 주사위)은 RunState가 들고 있고, 여기는 그걸 게임 중에 다루는 창구다.
    /// - Try* 성공 → RunState에 바로 반영된다 (따로 저장 처리 필요 없음)
    /// - 다른 곳에서 RunState가 바뀌면(보상으로 슬롯 +1, 이어 하기 등) 자동으로 칸을 다시 맞추고 Reset 이벤트를 보낸다
    /// - 칸별 전투 상태(사용 횟수, 봉인)는 저장하지 않는 값이라 DiceSlot에만 있다
    ///
    ///   var inventory = new DiceInventory(Run.Current);
    ///   inventory.Bind(Run.Current);   // 새 런 / 불러오기 후 다시 연결
    ///   inventory.Dispose();           // 다 쓰면 (RunState 이벤트 구독 해제)
    /// </summary>
    public sealed class DiceInventory : IDisposable
    {
        private readonly IDiceDefinitionLookup _lookup;
        private DiceSlot[] _slots;           // null = 빈칸, 인덱스 ≥ Capacity = 아직 안 열린 칸
        private RunState _run;
        private int _knownCapacity;
        private bool _locked;
        private bool _applying;              // 내가 RunState를 바꾸는 중 (OnChanged 재동기화 생략)

        public DiceInventory(RunState run, IDiceDefinitionLookup lookup = null)
        {
            _lookup = lookup ?? DiceDefinitions.Lookup;
            Bind(run);
        }

        /// <summary>연결된 런 상태.</summary>
        public RunState Run => _run;

        /// <summary>DiceRoller에 넘기는 칸 배열. 외부에서 직접 채우지 말고 Try* 메서드를 사용할 것.</summary>
        public DiceSlot[] Slots => _slots;
        public int Capacity => _run.SlotCount;
        public int MaxCapacity => GameData.Config.maxSlot;
        public int Count => _run.DiceCount;
        public bool IsFull => _run.IsInventoryFull;

        public bool IsLocked => _locked;
        public bool CanExpand => Capacity < MaxCapacity;

        public bool IsValidSlot(int index) => (uint)index < (uint)Capacity;
        public bool IsEmpty(int index) => IsValidSlot(index) && _slots[index] == null;
        public DiceSlot GetSlot(int index) => IsValidSlot(index) ? _slots[index] : null;

        /// <summary>UI "버리기" 버튼 활성화 판단용.</summary>
        public bool CanDiscard(int index)
          => !_locked && IsValidSlot(index) && _slots[index] != null && Count > GameData.Config.minDiceInInventory;

        // ---------------- 연결 ----------------

        /// <summary>
        /// 런 상태에 연결한다 (새 런 시작 / 이어 하기 후). 칸을 RunState대로 다시 만들고 잠금도 해제한다.
        /// </summary>
        public void Bind(RunState run)
        {
            if (run == null) throw new ArgumentNullException(nameof(run));
            if (_run != null) _run.OnChanged -= OnRunChanged;

            _run = run;
            _run.OnChanged += OnRunChanged;
            _locked = false;
            _slots = new DiceSlot[Math.Max(GameData.Config.maxSlot, run.SlotCount)];
            _knownCapacity = -1;
            SyncFromRun();
            Publish(InventoryChangeKind.Reset, -1, null, null);
        }

        public void Dispose()
        {
            if (_run != null) _run.OnChanged -= OnRunChanged;
        }

        // ---------------- 변경 ----------------

        /// <summary>가장 앞의 빈칸에 추가. 빈칸이 없으면 Full → 호출 측이 TryReplace로 이어간다.</summary>
        public bool TryAdd(string diceId, out int slotIndex, out InventoryError error)
        {
            slotIndex = -1;
            if (_locked) return Fail(InventoryError.Locked, out error);
            DiceDefinition definition = _lookup.Get(diceId);
            if (definition == null) return Fail(InventoryError.NullDefinition, out error);
            if (_run.IsInventoryFull) return Fail(InventoryError.Full, out error);

            _applying = true;
            bool ok = _run.TryAddDice(diceId, out slotIndex);
            _applying = false;
            if (!ok) return Fail(InventoryError.Full, out error);

            _slots[slotIndex] = new DiceSlot(definition);
            error = InventoryError.None;
            Publish(InventoryChangeKind.Added, slotIndex, definition.Id, null);
            return true;
        }

        /// <summary>해당 칸의 주사위를 새 주사위로 교체(기존 주사위는 사라진다).</summary>
        public bool TryReplace(int slotIndex, string diceId, out InventoryError error)
        {
            if (_locked) return Fail(InventoryError.Locked, out error);
            DiceDefinition definition = _lookup.Get(diceId);
            if (definition == null) return Fail(InventoryError.NullDefinition, out error);
            if (!IsValidSlot(slotIndex)) return Fail(InventoryError.InvalidSlot, out error);

            DiceSlot old = _slots[slotIndex];
            if (old == null) return Fail(InventoryError.SlotEmpty, out error);

            _applying = true;
            bool ok = _run.TryReplaceDice(slotIndex, diceId);
            _applying = false;
            if (!ok) return Fail(InventoryError.SlotEmpty, out error);
            _slots[slotIndex] = new DiceSlot(definition);   // 새 칸 객체: 전투별 상태 초기화
            error = InventoryError.None;
            Publish(InventoryChangeKind.Replaced, slotIndex, definition.Id, old.Definition.Id);
            return true;
        }

        /// <summary>
        /// 두 칸의 주사위 위치를 맞바꾼다 (한쪽이 빈칸이면 옮기기). 칸별 전투 상태(사용 횟수·봉인)는 주사위를 따라간다.
        /// 전투 중에는 칸 번호가 굴림 상태에 묶여 있어 기본으로 막힌다 — 아직 굴리지 않은 턴처럼 안전한 때만 allowWhileLocked로 허용할 것.
        /// </summary>
        public bool TrySwap(int a, int b, out InventoryError error, bool allowWhileLocked = false)
        {
            if (_locked && !allowWhileLocked) return Fail(InventoryError.Locked, out error);
            if (!IsValidSlot(a) || !IsValidSlot(b) || a == b) return Fail(InventoryError.InvalidSlot, out error);
            if (_slots[a] == null && _slots[b] == null) return Fail(InventoryError.SlotEmpty, out error);

            _applying = true;
            bool ok = _run.TrySwapDice(a, b);
            _applying = false;
            if (!ok) return Fail(InventoryError.InvalidSlot, out error);

            (_slots[a], _slots[b]) = (_slots[b], _slots[a]);
            error = InventoryError.None;
            Publish(InventoryChangeKind.Moved, a, _slots[a]?.Definition.Id, _slots[b]?.Definition.Id);
            return true;
        }

        public bool TryDiscard(int slotIndex, out InventoryError error)
        {
            if (_locked) return Fail(InventoryError.Locked, out error);
            if (!IsValidSlot(slotIndex)) return Fail(InventoryError.InvalidSlot, out error);

            DiceSlot old = _slots[slotIndex];
            if (old == null) return Fail(InventoryError.SlotEmpty, out error);
            if (Count <= GameData.Config.minDiceInInventory) return Fail(InventoryError.LastDice, out error);

            _applying = true;
            bool ok = _run.TryRemoveDice(slotIndex);
            _applying = false;
            if (!ok) return Fail(InventoryError.LastDice, out error);

            _slots[slotIndex] = null;
           
            error = InventoryError.None;
            Publish(InventoryChangeKind.Discarded, slotIndex, null, old.Definition.Id);
            return true;
        }

        /// <summary>
        /// 주사위 슬롯 +1 (최대 5칸). 보상으로 늘릴 때는 RewardRoller.Apply가 RunState를 바꾸고
        /// 여기는 자동으로 맞춰지므로, 이 함수는 보상 외의 경우에만 쓰면 된다.
        /// </summary>
        public bool TryExpand(out InventoryError error)
        {
            if (_locked) return Fail(InventoryError.Locked, out error);
            if (!CanExpand) return Fail(InventoryError.AtMaxCapacity, out error);

            _applying = true;
            bool ok = _run.AddSlot();
            _applying = false;
            if (!ok) return Fail(InventoryError.AtMaxCapacity, out error);
            EnsureArraySize();
            _knownCapacity = Capacity;
            error = InventoryError.None;
            Publish(InventoryChangeKind.CapacityExpanded, Capacity - 1, null, null);
            return true;
        }

        // ---------------- 전투 수명주기 ----------------

        /// <summary>전투 중에는 true. 굴리기 상태(RolledMask)가 칸 번호에 묶여 있어 전투 중 변경을 막는다.</summary>
        public void SetLocked(bool locked) => _locked = locked;

        /// <summary>새 전투 시작 시 호출: 칸별 사용 횟수·봉인 상태 초기화.</summary>
        public void ResetBattleState()
        {
            for (int i = 0; i < Capacity; i++)
                _slots[i]?.ResetBattleState();
        }

        // ---------------- 내부 ----------------

        // RunState가 다른 곳에서 바뀌었을 때 (보상 슬롯 +1 등)
        private void OnRunChanged()
        {
            if (_applying) return;
            if (SyncFromRun()) Publish(InventoryChangeKind.Reset, -1, null, null);
        }

        // RunState의 칸 구성과 다른 칸만 다시 만든다 (같은 칸의 전투 상태는 유지). 바뀐 게 있으면 true.
        private bool SyncFromRun()
        {
            EnsureArraySize();
            bool changed = _knownCapacity != Capacity;
            _knownCapacity = Capacity;

            for (int i = 0; i < _slots.Length; i++)
            {
                string want = i < Capacity ? _run.GetDiceId(i) : "";
                string have = _slots[i] != null ? _slots[i].Definition.Id : "";
                if (want == have) continue;

                changed = true;
                if (want.Length == 0) { _slots[i] = null; continue; }

                DiceDefinition def = _lookup.Get(want);
                if (def == null)
                    Utils.LogWarning(ZString.Format("[Inventory] {0}번 칸의 주사위 '{1}'를 찾을 수 없어 빈칸으로 둡니다.", i, want));
                _slots[i] = def != null ? new DiceSlot(def) : null;
            }
            return changed;
        }

        private void EnsureArraySize()
        {
            if (_slots.Length >= Capacity) return;
            Array.Resize(ref _slots, Capacity);
        }

        private static void Publish(InventoryChangeKind kind, int slot, string diceId, string previousId)
          => SystemEventBus.Publish(new InventoryChangedEvent(kind, slot, diceId, previousId));

        private static bool Fail(InventoryError e, out InventoryError error) { error = e; return false; }

      
    }
}
