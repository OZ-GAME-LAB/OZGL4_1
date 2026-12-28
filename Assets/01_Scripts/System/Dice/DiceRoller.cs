using System;

namespace DiceHero.GameSystem.Dice
{
    /// <summary>
    /// 주사위 굴리기 규칙. 플레이어와 적이 같은 코드를 쓴다(적도 같은 규칙으로 굴림).
    /// 규칙: 한 번에 주사위 1개를 골라 굴림 / 한 턴에 최대 3번 / 주사위는 턴당 1회 / 스탑 전까지 눈을 누적.
    /// 검증을 모두 통과해야만 난수를 소비하고 상태를 바꾼다(실패 시 부작용 없음).
    /// </summary>
    public static class DiceRoller
    {
        public const int MaxDicePerRoll = 1;    // 굴릴 때마다 주사위를 하나씩 선택
        /// <summary>한 턴에 굴릴 수 있는 횟수의 상한. 적 AI가 지원하는 최대치이기도 하다 (배열 크기 등에 쓴다).</summary>
        public const int MaxRollsLimit = 3;

        private static int s_maxRollsPerTurn = MaxRollsLimit;

        /// <summary>한 턴에 굴릴 수 있는 최대 횟수 (기본 3, 1~3). 플레이어와 적이 같이 쓴다. 테스트 도구에서 바꿀 수 있고, 플레이를 다시 시작하면 3으로 돌아간다.</summary>
        public static int MaxRollsPerTurn
        {
            get => s_maxRollsPerTurn;
            set => s_maxRollsPerTurn = value < 1 ? 1 : (value > MaxRollsLimit ? MaxRollsLimit : value);
        }

        /// <summary>
        /// 테스트 도구용: 값이 있으면 이번 TryRoll에서 나오는 눈을 이 값으로 고정한다.
        /// 플레이어 굴림을 부르는 쪽(BattleFlow)이 호출 직전에 넣고 직후에 비운다. 적 굴림에는 쓰지 않는다.
        /// </summary>
        public static int? ForcedValue;

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_maxRollsPerTurn = MaxRollsLimit; ForcedValue = null; }
        private const int MaxSlotBits = 32;

        public static bool TryRoll(DiceSlot[] slots, int slotCount, ReadOnlySpan<DiceSelection> selection,
                                   ref DiceTurnState state, DiceRng rng,
                                   out DiceRollBatch batch, out DiceRollError error, int targetNumber = 0, int choiceIndex = -1)
        {
            batch = default;

            if (state.Stopped) return Fail(DiceRollError.Stopped, out error);
            if (state.RollCount >= MaxRollsPerTurn) return Fail(DiceRollError.TooManyRolls, out error);
            int n = selection.Length;
            if (n == 0) return Fail(DiceRollError.NoSelection, out error);
            if (n > MaxDicePerRoll) return Fail(DiceRollError.TooManyDice, out error);

            int limit = slots == null ? 0 : Math.Min(slotCount, Math.Min(slots.Length, MaxSlotBits));

            // 1) 검증 (상태 변경 없음)
            uint picked = 0;
            for (int i = 0; i < n; i++)
            {
                DiceSelection sel = selection[i];
                if ((uint)sel.SlotIndex >= (uint)limit) return Fail(DiceRollError.InvalidSlot, out error);

                DiceSlot slot = slots[sel.SlotIndex];
                if (slot == null) return Fail(DiceRollError.InvalidSlot, out error);   // 빈칸

                uint bit = 1u << sel.SlotIndex;
                if ((picked & bit) != 0) return Fail(DiceRollError.DuplicateSlot, out error);
                if ((state.RolledMask & bit) != 0) return Fail(DiceRollError.AlreadyRolledThisTurn, out error);
                if (slot.Sealed) return Fail(DiceRollError.Sealed, out error);
                if (slot.UsageLimitReached) return Fail(DiceRollError.UsageLimitReached, out error);
                if (slot.Definition.Mode == DiceRollMode.Choose && slot.Definition.IndexOfFace(sel.ChosenValue) < 0)
                    return Fail(DiceRollError.InvalidChoice, out error);

                if (slot.Definition.Effect == DiceEffect.Fate &&
                    (targetNumber <= 0 || GetFateFace(state.RawTotal, targetNumber) > int.MaxValue))
                    return Fail(DiceRollError.InvalidTarget, out error);

                if (slot.Definition.Effect == DiceEffect.ClampToTarget && targetNumber <= 0)
                    return Fail(DiceRollError.InvalidTarget, out error);

                if (slot.Definition.Effect == DiceEffect.CopyLastFace && !state.HasLastFace)
                    return Fail(DiceRollError.NoPreviousFace, out error);

                if (RequiresFaceChoice(slot.Definition.Effect))
                {
                    if (choiceIndex == -1) return Fail(DiceRollError.ChoiceRequired, out error);
                    if ((uint)choiceIndex > 1) return Fail(DiceRollError.InvalidChoice, out error);
                }

                picked |= bit;
            }

            // 2) 실행
            int sum = 0, gold = 0;
            for (int i = 0; i < n; i++)
            {
                DiceSelection sel = selection[i];
                DiceSlot slot = slots[sel.SlotIndex];
                DiceDefinition def = slot.Definition;

                bool fate = def.Effect == DiceEffect.Fate;
                bool copy = def.Effect == DiceEffect.CopyLastFace;
                bool swap = def.Effect == DiceEffect.SwapTotals;
                int faceIndex = fate || copy || swap ? 0 : def.Mode == DiceRollMode.Choose ? def.IndexOfFace(sel.ChosenValue) : rng.NextInt(def.FaceCount);
                if (def.Effect == DiceEffect.ChooseFromTwoRolls)
                {
                    int secondIndex = rng.NextInt(def.FaceCount);
                    if (choiceIndex == 1) faceIndex = secondIndex;
                }
                int value = def.Effect switch
                {
                    DiceEffect.Fate => (int)GetFateFace(state.RawTotal, targetNumber),
                    DiceEffect.CopyLastFace => state.LastFace,
                    DiceEffect.SwapTotals => 0,
                    DiceEffect.AdjustFaceDownOne => def.GetFace(faceIndex) - choiceIndex,
                    _ => GetAdjustedFace(def.GetFace(faceIndex), def.Effect, slot.UsesThisBattle, state.RawTotal, targetNumber)
                };
                if (ForcedValue.HasValue && def.Effect != DiceEffect.SwapTotals && def.Effect != DiceEffect.StealTotal)
                {
                    value = ForcedValue.Value;
                    int forcedFace = def.IndexOfFace(value);
                    if (forcedFace >= 0) faceIndex = forcedFace;   // 그 눈이 있으면 화면에도 그 눈이 보이게
                }
                int goldDelta = def.Effect == DiceEffect.GoldOnRoll ? value : 0;

                RecordSpecialRoll(def.Effect, value, targetNumber, ref state);
                slot.UsesThisBattle++;
                state.LastFace = value;
                state.HasLastFace = true;
                if (def.Effect != DiceEffect.StealTotal) sum += value;
                gold += goldDelta;

                var result = new DiceFaceResult(sel.SlotIndex, def.Id, faceIndex, value, goldDelta);
                batch.Set(i, in result);
            }

            state.RawTotal += sum;
            state.RolledMask |= picked;
            state.RolledDiceCount += n;
            state.RollCount++;
            state.GoldDelta += gold;

            batch.Count = n;
            batch.BatchSum = sum;
            batch.GoldDelta = gold;
            batch.RunningRawTotal = state.RawTotal;
            batch.RunningTotal = state.Total;

            error = DiceRollError.None;
            return true;
        }

        public static bool RequiresFaceChoice(DiceEffect effect)
            => effect == DiceEffect.ChooseFromTwoRolls || effect == DiceEffect.AdjustFaceDownOne;

        public static void PeekFaceChoices(DiceDefinition definition, DiceRng rng, out int first, out int second)
        {
            rng.GetState(out ulong state, out ulong increment);
            try
            {
                first = definition.GetFace(rng.NextInt(definition.FaceCount));
                second = definition.Effect == DiceEffect.ChooseFromTwoRolls
                    ? definition.GetFace(rng.NextInt(definition.FaceCount))
                    : first - 1;
            }
            finally
            {
                rng.SetState(state, increment);
            }
        }

        public static DiceRollBatch RollBonus(DiceSlot slot, int index, ref DiceTurnState state, DiceRng rng)
        {
            int faceIndex = rng.NextInt(slot.Definition.FaceCount);
            int value = slot.Definition.GetFace(faceIndex);
            state.RawTotal += value;
            state.LastFace = value;
            state.HasLastFace = true;
            return new DiceRollBatch
            {
                Count = 1,
                R0 = new DiceFaceResult(index, slot.Definition.Id, faceIndex, value, 0),
                IsBonusRoll = true,
                BatchSum = value,
                RunningRawTotal = state.RawTotal,
                RunningTotal = state.Total
            };
        }

        private static void RecordSpecialRoll(DiceEffect effect, int face, int target, ref DiceTurnState state)
        {
            switch (effect)
            {
                case DiceEffect.SwapTotals: state.SwapTotals = !state.SwapTotals; break;
                case DiceEffect.StealTotal: state.StealAmount += face; break;
                case DiceEffect.AttackPowerBoost: state.AttackBoost += face; break;
                case DiceEffect.HealPowerBoost: state.HealBoost += face; break;
                case DiceEffect.BlackjackDamageBoost:
                    if (state.RawTotal != target && (long)state.RawTotal + face == target)
                        state.TyrantBlackjack = true;
                    break;
            }
        }

        public static void ResolveTotalEffects(ref DiceTurnState player, ref DiceTurnState enemy)
        {
            int playerBase = player.RawTotal;
            int enemyBase = enemy.RawTotal;
            if (player.SwapTotals != enemy.SwapTotals)
                (playerBase, enemyBase) = (enemyBase, playerBase);

            player.RawTotal = playerBase + player.StealAmount - enemy.StealAmount;
            enemy.RawTotal = enemyBase + enemy.StealAmount - player.StealAmount;
        }

        /// <summary>이미 완료한 전투 내 사용 횟수로 기본 눈금을 보정한다.</summary>
        public static int GetAdjustedFace(int face, DiceEffect effect, int previousUses, long rawTotal = 0, int targetNumber = 0)
        {
            return effect switch
            {
                DiceEffect.GrowFaces => (int)Math.Min(int.MaxValue, (long)face + Math.Min(3, previousUses)),
                DiceEffect.DecayFaces => (int)Math.Max(1L, (long)face - previousUses),
                DiceEffect.ClampToTarget when targetNumber > 0 && rawTotal <= targetNumber && rawTotal > (long)targetNumber - face
                    => (int)(targetNumber - rawTotal),
                _ => face
            };
        }

        public static int GetRollSelfDamage(DiceEffect effect, int maxHp)
            => effect == DiceEffect.SelfDamageOnRoll && maxHp > 0 ? Math.Max(1, maxHp / 20) : 0;

        public static bool WouldRollBeFatal(DiceEffect effect, int hp, int maxHp)
        {
            int damage = GetRollSelfDamage(effect, maxHp);
            return damage > 0 && damage >= hp;
        }

        public static long GetFateFace(long rawTotal, int targetNumber) => targetNumber - rawTotal;

        /// <summary>지금 굴릴 수 있는 칸의 비트마스크. UI 버튼/자동 스탑 판단용.</summary>
        public static uint GetRollableMask(DiceSlot[] slots, int slotCount, in DiceTurnState state)
        {
            if (state.Stopped || slots == null || state.RollCount >= MaxRollsPerTurn) return 0;
            int limit = Math.Min(slotCount, Math.Min(slots.Length, MaxSlotBits));
            uint mask = 0;
            for (int i = 0; i < limit; i++)
            {
                DiceSlot slot = slots[i];
                if (slot == null || slot.Sealed || slot.UsageLimitReached) continue;
                if (slot.Definition.Effect == DiceEffect.CopyLastFace && !state.HasLastFace) continue;
                uint bit = 1u << i;
                if ((state.RolledMask & bit) != 0) continue;
                mask |= bit;
            }
            return mask;
        }

        /// <summary>굴릴 주사위가 하나도 안 남았거나 굴림 횟수(3회)를 다 썼으면 true → 자동 스탑 처리에 사용.</summary>
        public static bool IsOutOfDice(DiceSlot[] slots, int slotCount, in DiceTurnState state)
            => GetRollableMask(slots, slotCount, in state) == 0;

        /// <summary>골드 증감 적용. 소지 골드는 0 미만으로 내려가지 않는다.</summary>
        public static int ApplyGold(int currentGold, int delta)
        {
            int result = currentGold + delta;
            return result < 0 ? 0 : result;
        }

        private static bool Fail(DiceRollError e, out DiceRollError error) { error = e; return false; }
    }
}
