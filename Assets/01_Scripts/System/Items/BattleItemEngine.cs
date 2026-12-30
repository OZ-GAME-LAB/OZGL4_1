using Core;
using Cysharp.Text;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Events;

namespace DiceHero.GameSystem.Items
{
    /// <summary>
    /// 전투 1회 동안 아이템 효과를 계산한다 (BattleFlow가 소유, 메인 스레드 전용).
    /// 판정 로직(BattleResolver)은 그대로 두고, 아래 지점에서만 끼어든다.
    ///   Begin → BeginTurn → OnPlayerRolled(굴림마다) → OnReveal(총합 공개 직전)
    ///   → StatBonus/DamageBonus(PlayerInput 생성 시) → OnResolved(판정 직후, 결과 보정) → OnBattleWon → End
    /// 전투 중 장착 목록은 Begin 시점 기준으로 고정한다.
    /// </summary>
    public sealed class BattleItemEngine
    {
        private const int TotalStackStep = 50;

        private struct Equipped
        {
            public ItemDefinition Def;
            public int Slot;
        }

        private readonly Equipped[] _eq = new Equipped[RunState.ItemSlotMax];
        private int _eqCount;
        private RunState _run;
        private BattleSetup _setup;

        // 전투 동안 유지
        private int _burstBonus;        // 버스트 복수: 다음 공격 피해 증가량
        private int _storedRoll;        // 눈의 저장고: 다음 행동 공격력
        private int _totalSum;
        private int _totalNext;
        private int _totalPending;      // 누적의 기운: 다음 행동 공격력
        private int _stackTaken;
        private int _stackHits;

        // 턴마다 초기화
        private bool _firstRollDone;
        private int _firstFace;
        private bool _hasLast;
        private int _lastFace;
        private int _equalPairs;

        public bool HasAny => _eqCount > 0;

        // ───────────────────────── 시작 / 끝 ─────────────────────────

        public void Begin(BattleSetup setup)
        {
            _setup = setup;
            _run = setup.Player;
            _eqCount = 0;
            for (int i = 0; i < RunState.ItemSlotMax; i++)
            {
                ItemDefinition d = ItemCatalog.Get(_run.GetItemId(i));
                if (d == null) continue;
                _eq[_eqCount].Def = d;
                _eq[_eqCount].Slot = i;
                _eqCount++;
            }

            _burstBonus = 0; _storedRoll = 0;
            _totalSum = 0; _totalNext = TotalStackStep; _totalPending = 0;
            _stackTaken = 0; _stackHits = 0;
            ResetTurn();

            EnemyBattleData enemy = setup.Enemy;
            for (int i = 0; i < _eqCount; i++)
            {
                if (!Ready(i)) continue;
                switch (_eq[i].Def.Kind)
                {
                    case ItemKind.EqualizeHp:
                        enemy.MaxHp = _run.Hp > 1 ? _run.Hp : 1;
                        Trigger(i, enemy.MaxHp);
                        break;

                    case ItemKind.PurgeEffect:
                        // 일반 몬스터만. 효과가 없는 몬스터에게는 쓰지 않아 쿨타임을 아낀다.
                        // (일반 몬스터의 효과는 EffectKind가 NormalMonster이므로 종류로 거르지 않는다)
                        if (setup.EnemyTier == MonsterTier.Normal && enemy.Effect != null)
                        {
                            enemy.Effect = null;
                            Trigger(i, 0);
                        }
                        break;
                }
            }
        }

        public void BeginTurn() => ResetTurn();

        public void End()
        {
            _setup = null;
            _run = null;
            _eqCount = 0;
        }

        private void ResetTurn()
        {
            _firstRollDone = false; _firstFace = 0;
            _hasLast = false; _lastFace = 0; _equalPairs = 0;
        }

        // ───────────────────────── 굴림 ─────────────────────────

        /// <summary>플레이어가 굴린 직후, 이벤트 발행 전에 호출. 첫 굴림 2배는 batch와 누적 총합을 같이 고친다.</summary>
        public void OnPlayerRolled(ref DiceTurnState turn, ref DiceRollBatch batch)
        {
            if (_eqCount == 0) return;

            for (int i = 0; i < batch.Count; i++)
            {
                int face = batch.Get(i).Value;
                if (_hasLast && face == _lastFace) _equalPairs++;
                _lastFace = face; _hasLast = true;
            }

            if (_firstRollDone) return;
            _firstRollDone = true;
            _firstFace = batch.Count > 0 ? batch.Get(0).Value : 0;

            int idx = IndexOf(ItemKind.FirstRollDouble);
            if (idx < 0) return;
            int extra = batch.BatchSum;
            if (extra == 0) return;
            turn.RawTotal += extra;
            batch.BatchSum += extra;
            batch.RunningRawTotal += extra;
            batch.RunningTotal = batch.RunningRawTotal < 0 ? 0 : batch.RunningRawTotal;
            Trigger(idx, extra);
        }

        /// <summary>총합 공개 직전. 버스트 방어가 준비돼 있으면 총합을 (목표-1)로 낮춘다.</summary>
        public void OnReveal(ref DiceTurnState turn, int target, bool forcedBurst)
        {
            if (_eqCount == 0 || forcedBurst || turn.Total <= target) return;
            for (int i = 0; i < _eqCount; i++)
            {
                if (_eq[i].Def.Kind != ItemKind.BurstGuard || !Ready(i)) continue;
                turn.RawTotal = target - 1;
                Trigger(i, 0);
                return;
            }
        }

        // ───────────────────────── 판정 입력 보정 ─────────────────────────

        /// <summary>공격력(SideInput.Attack)에 더할 값. 모든 행동에 적용되는 항목은 action과 무관하게 더해진다.</summary>
        public int StatBonus(BattleAction action, int pTotal, int eTotal)
        {
            if (_eqCount == 0) return 0;
            int b = 0;
            int hp = _run.Hp, max = _run.MaxHp > 0 ? _run.MaxHp : 1;
            for (int i = 0; i < _eqCount; i++)
            {
                int v = _eq[i].Def.Value;
                switch (_eq[i].Def.Kind)
                {
                    case ItemKind.AttackBoost:  if (action == BattleAction.Attack) b += v; break;
                    case ItemKind.HealBoost:    if (action == BattleAction.Heal) b += v; break;
                    case ItemKind.LowHpPower:   b += ((max - hp) * 100 / max / 10) * v; break;
                    case ItemKind.DpPower:      if (v > 0) b += _run.Gold / v; break;
                    case ItemKind.FirstMover:   if (pTotal <= eTotal) b += v; break;
                    case ItemKind.SecondMover:  if (pTotal > eTotal) b += v; break;
                    case ItemKind.PainStack:    b += _stackTaken * v; break;
                    case ItemKind.HitStack:     b += _stackHits * v; break;
                    case ItemKind.TotalStack:   b += _totalPending; break;
                    case ItemKind.StoredRoll:   b += _storedRoll; break;
                }
            }
            return b;
        }

        /// <summary>공격 피해 보정 / 카운터 반사 피해 보정 (SideInput.AttackBonus).</summary>
        public int DamageBonus(BattleAction action, int pTotal, int eTotal)
        {
            if (_eqCount == 0) return 0;
            if (action == BattleAction.Counter)
            {
                int c = 0;
                for (int i = 0; i < _eqCount; i++)
                    if (_eq[i].Def.Kind == ItemKind.CounterBoost) c += _eq[i].Def.Value;
                return c;
            }
            if (action != BattleAction.Attack) return 0;
            int b = _burstBonus;
            for (int i = 0; i < _eqCount; i++)
            {
                int v = _eq[i].Def.Value;
                switch (_eq[i].Def.Kind)
                {
                    case ItemKind.EqualDice:    b += _equalPairs * v; break;
                    case ItemKind.WeakContempt: if (eTotal < pTotal) b += v; break;
                    case ItemKind.Unyielding:   if (eTotal > pTotal) b += v; break;
                }
            }
            return b;
        }

        // ───────────────────────── 판정 직후 ─────────────────────────

        /// <summary>BattleResolver 결과를 아이템 효과로 보정한다. r.State도 다시 계산한다.</summary>
        public void OnResolved(ref TurnResult r, in TurnInput input, int turnIndex)
        {
            if (_eqCount == 0) return;

            SideResult p = r.Player;
            SideResult e = r.Enemy;
            BattleAction pa = p.Action;
            int pHpBefore = input.Player.Hp;
            int atk = _run.Atk;

            // 1) 피해 무시 (대타)
            if (p.HpAfter < pHpBefore)
            {
                int i = IndexOf(ItemKind.Substitute);
                if (i >= 0 && Ready(i))
                {
                    p.HpAfter = pHpBefore;
                    Trigger(i, 0);
                }
            }
            int lost = pHpBefore - p.HpAfter;
            if (lost < 0) lost = 0;

            // 2) 내 회복 계열
            if (p.HpAfter > 0)
            {
                for (int i = 0; i < _eqCount; i++)
                {
                    int v = _eq[i].Def.Value;
                    switch (_eq[i].Def.Kind)
                    {
                        case ItemKind.Lifesteal:
                            if (pa == BattleAction.Attack && p.Acted && p.DamageDealt > 0 && !p.WasBlocked && !p.EffectReversed)
                                Heal(ref p, v);
                            break;
                        case ItemKind.HealShare:
                            // 적이 회복을 골랐다면 (실제로 찬 양이 아니라 회복 행동의 위력 기준)
                            if (pa == BattleAction.Heal && p.Acted && e.Action == BattleAction.Heal && e.Acted && e.Power > 0)
                                Heal(ref p, Min1(e.Power * v / 100));
                            break;
                    }
                }
            }

            // 3) 적에게 가는 추가 피해
            if (e.HpAfter > 0)
            {
                for (int i = 0; i < _eqCount; i++)
                {
                    int v = _eq[i].Def.Value;
                    switch (_eq[i].Def.Kind)
                    {
                        case ItemKind.HealToDamage:
                            // 내 회복 행동의 위력 기준 (체력이 가득 차서 못 찼어도 적용)
                            if (pa == BattleAction.Heal && p.Acted && p.Power > 0 && !p.EffectReversed)
                                Damage(ref e, Min1(p.Power * v / 100));
                            break;
                        case ItemKind.PainShare:
                            if (lost > 0) Damage(ref e, Min1(lost * v / 100));
                            break;
                        case ItemKind.EnemyTick:
                            Damage(ref e, Min1(atk * v / 100));
                            break;
                    }
                }
            }

            // 4) 격턴 재생
            if (p.HpAfter > 0 && (turnIndex & 1) == 0)
            {
                int healPower = _run.HealPower;   // 회복력 기준 (공격력 아님)
                for (int i = 0; i < _eqCount; i++)
                {
                    if (_eq[i].Def.Kind != ItemKind.SelfRegen) continue;
                    Heal(ref p, Min1(healPower * _eq[i].Def.Value / 100));
                }
            }

            // 5) 사망 방지 (적이 살아 있을 때만): 버티기 → 부활
            if (p.HpAfter <= 0 && e.HpAfter > 0)
            {
                int i = IndexOf(ItemKind.SurviveOne);
                if (i >= 0 && Ready(i))
                {
                    p.HpAfter = 1;
                    Trigger(i, 1);
                }
                else
                {
                    i = IndexOf(ItemKind.Revive);
                    if (i >= 0 && Ready(i))
                    {
                        // 죽기 전 최대 체력의 N%로 최대 체력을 줄이고, 그 체력을 가득 채워 부활한다 (최대 체력 감소는 런 동안 유지)
                        int newMax = p.MaxHp * _eq[i].Def.Value / 100;
                        if (newMax < 1) newMax = 1;
                        if (newMax > p.MaxHp) newMax = p.MaxHp;
                        _run.SetMaxHpFromBattle(newMax);
                        p.MaxHp = newMax;
                        p.HpAfter = newMax;
                        Trigger(i, newMax);
                    }
                }
            }

            // 6) 다음 턴을 위한 기록 (이번 턴에 쓴 보너스는 먼저 소비)
            if (p.Acted)
            {
                _storedRoll = 0;
                _totalPending = 0;
                if (pa == BattleAction.Attack) _burstBonus = 0;
            }

            bool burst = p.Outcome == RollOutcome.Burst;
            for (int i = 0; i < _eqCount; i++)
            {
                int v = _eq[i].Def.Value;
                switch (_eq[i].Def.Kind)
                {
                    case ItemKind.BurstRevenge:
                        if (burst && p.Total > 0) { _burstBonus = Min1(p.Total * v / 100); Trigger(i, _burstBonus); }
                        break;
                    case ItemKind.StoredRoll:
                        // 전투(노드)의 첫 턴에 처음 던진 눈만 저장한다. 이후 턴은 새로 저장하지 않는다.
                        if (turnIndex == 1) _storedRoll = burst ? 0 : _firstFace;
                        break;
                    case ItemKind.TotalStack:
                        _totalSum += p.Total;
                        while (_totalSum >= _totalNext)
                        {
                            _totalNext += TotalStackStep;
                            _totalPending += v;
                            Trigger(i, _totalPending);
                        }
                        break;
                    case ItemKind.PainStack:
                        if (lost > 0) _stackTaken++;
                        break;
                    case ItemKind.HitStack:
                        if (pa == BattleAction.Attack && p.Acted && p.DamageDealt > 0 && !p.WasBlocked) _stackHits++;
                        break;
                }
            }

            r.Player = p;
            r.Enemy = e;
            r.State = e.HpAfter <= 0 ? BattleState.PlayerWon
                    : p.HpAfter <= 0 ? BattleState.PlayerLost
                    : BattleState.Ongoing;
        }

        /// <summary>승리 확정 후, 인벤토리 잠금이 풀린 뒤에 호출. 영구 공격력과 주사위 약탈.</summary>
        public void OnBattleWon()
        {
            if (_eqCount == 0 || _setup == null) return;
            for (int i = 0; i < _eqCount; i++)
            {
                int v = _eq[i].Def.Value;
                switch (_eq[i].Def.Kind)
                {
                    case ItemKind.KillPermAtk:
                        if (!Ready(i)) break;   // 쿨타임 중에는 증가하지 않는다
                        _run.AddAtk(v);
                        Trigger(i, v);
                        break;

                    case ItemKind.DiceSteal:
                        TrySteal(i, v);
                        break;
                }
            }
        }

        private void TrySteal(int i, int percent)
        {
            DiceSlot[] slots = _setup.Enemy.Slots;
            if (slots == null || slots.Length == 0) return;
            if (_setup.PlayerRng.NextUInt() % 100u >= (uint)percent) return;

            int count = 0;
            for (int s = 0; s < slots.Length && s < _setup.Enemy.SlotCount; s++) if (slots[s] != null) count++;
            if (count == 0) return;

            int pick = (int)(_setup.PlayerRng.NextUInt() % (uint)count);
            for (int s = 0; s < slots.Length && s < _setup.Enemy.SlotCount; s++)
            {
                if (slots[s] == null || pick-- > 0) continue;
                string id = slots[s].Definition.Id;
                if (_setup.Inventory.TryAdd(id, out _, out var err))
                    Trigger(i, 1);
                else
                    Utils.Log(ZString.Format("[Item] 주사위 약탈 성공했지만 획득 실패: {0}", err));
                return;
            }
        }

        // ───────────────────────── 보조 ─────────────────────────

        private int IndexOf(ItemKind kind)
        {
            for (int i = 0; i < _eqCount; i++) if (_eq[i].Def.Kind == kind) return i;
            return -1;
        }

        private bool Ready(int i) => _run.GetItemCooldown(_eq[i].Slot) <= 0;

        private void Trigger(int i, int amount)
        {
            ItemDefinition d = _eq[i].Def;
            // 쿨타임이 있는 아이템은 발동할 때마다 쿨타임을 시작한다 (시작 시점 효과 포함)
            if (d.Cooldown > 0) _run.SetItemCooldown(_eq[i].Slot, d.Cooldown);
            SystemEventBus.Publish(new ItemTriggeredEvent(_eq[i].Slot, d.Id, amount));
        }

        private static int Min1(int v) => v < 1 ? 1 : v;

        // 아이템으로 회복 / 피해를 준 양은 ItemHeal / ItemDamage에 쌓아 연출이 숫자로 보여 준다
        private static void Heal(ref SideResult s, int amount)
        {
            int room = s.MaxHp - s.HpAfter;
            int healed = amount < room ? amount : room;
            if (healed <= 0) return;
            s.HpAfter += healed;
            s.ItemHeal += healed;
        }

        private static void Damage(ref SideResult s, int amount)
        {
            int dealt = amount < s.HpAfter ? amount : s.HpAfter;
            if (dealt <= 0) return;
            s.HpAfter -= dealt;
            s.ItemDamage += dealt;
        }
    }
}
