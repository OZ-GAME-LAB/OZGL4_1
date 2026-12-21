using System;
using System.Collections.Generic;
using Core;
using Data;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;
using UnityEngine;

namespace AI.BossDebuff
{
    public sealed class BossDebuffController
    {
        private readonly struct Registration
        {
            public readonly DebuffType Type;

            public readonly Func<
                BossDebuffData,
                DiceRng,
                IBossDebuff> Create;

            public Registration(
                DebuffType type,
                Func<BossDebuffData, DiceRng, IBossDebuff> create)
            {
                Type = type;
                Create = create;
            }
        }

        private static readonly Dictionary<string, Registration> Registry =
            new Dictionary<string, Registration>(StringComparer.Ordinal)
            {
                {
                    "BOSS_MAMMON",
                    new Registration(
                        DebuffType.AtkDown,
                        (data, rng) => new MammonDebuff(
                            Mathf.RoundToInt(data.param)))
                },
                {
                    "BOSS_ABADDON",
                    new Registration(
                        DebuffType.BanCounter,
                        (data, rng) => new AbaddonDebuff())
                },
                {
                    "BOSS_LILITH",
                    new Registration(
                        DebuffType.SealRandomDice,
                        (data, rng) => new LilithDebuff(
                            Math.Max(0, Mathf.RoundToInt(data.param)),
                            rng))
                },
                {
                    "BOSS_SATAN",
                    new Registration(
                        DebuffType.ForceBustOnMultipleOf6,
                        (data, rng) => new SatanDebuff(
                            Mathf.RoundToInt(data.param)))
                },
                {
                    "BOSS_BELPHEGOR",
                    new Registration(
                        DebuffType.HideFaces,
                        (data, rng) => new BelphegorDebuff(
                            Mathf.RoundToInt(data.param)))
                },
                {
                    "BOSS_LUCIFER",
                    new Registration(
                        DebuffType.ForceRollUntilBlackjack,
                        (data, rng) => new LuciferDebuff(
                            Mathf.RoundToInt(data.param)))
                }
            };

        // 보스 ID와 상관없이 "디버프 종류"만으로 만들어지는 특성 (일반 적·중간 보스에도 붙일 수 있다)
        private static readonly Dictionary<DebuffType, Func<BossDebuffData, DiceRng, IBossDebuff>> TypeRegistry =
            new Dictionary<DebuffType, Func<BossDebuffData, DiceRng, IBossDebuff>>
            {
                { DebuffType.CounterWeakness, (data, rng) => new EnemyTraitDebuff(EnemyTrait.CounterWeakness) },
                { DebuffType.InvertHealAttack, (data, rng) => new EnemyTraitDebuff(EnemyTrait.InvertHealAttack) }
            };

        // 보스 ID 등록이 우선이고, 없으면 종류별 등록을 쓴다.
        private static bool TryResolve(BossDebuffData data, out Registration entry)
        {
            entry = default;
            if (data == null)
                return false;

            if (!string.IsNullOrEmpty(data.bossId) &&
                Registry.TryGetValue(data.bossId, out entry))
            {
                return entry.Type == data.debuffType;
            }

            if (TypeRegistry.TryGetValue(data.debuffType, out var create))
            {
                entry = new Registration(data.debuffType, create);
                return true;
            }

            return false;
        }

        private IBossDebuff _active;

        public bool ForcePlayerBurst =>
            _active is IBossBurstRule rule &&
            rule.ForcePlayerBurst;

        public bool HidePlayerFaces =>
            _active is IBossVisibilityRule rule &&
            rule.HidePlayerFaces;

        public void BeginTurn(int turn)
        {
            if (_active is IBossTurnEffect effect)
                effect.BeginTurn(turn);
        }

        public void OnPlayerRolled(
            in DiceRollBatch batch,
            int target)
        {
            if (_active is IBossRollEffect effect)
                effect.OnPlayerRolled(in batch, target);
        }

        public bool CanStop(
            in DiceHero.GameSystem.Dice.DiceTurnState turn,
            bool hasRollableDice,
            int target)
        {
            return !(_active is IBossStopRule rule) ||
                   rule.CanStop(
                       in turn,
                       hasRollableDice,
                       target);
        }

        public static bool IsImplemented(BossDebuffData data)
        {
            return data != null &&
                   data.enabled &&
                   TryResolve(data, out _);
        }

        public static string GetStatus(BossDebuffData data)
        {
            if (data == null)
                return "디버프 없음";

            if (!data.enabled)
                return "디버프 비활성";

            if (TryResolve(data, out _))
                return "구현됨";

            return !string.IsNullOrEmpty(data.bossId) &&
                   Registry.ContainsKey(data.bossId)
                ? "설정 오류 · 디버프 종류 불일치"
                : "미구현 · 효과 적용 안 됨";
        }

        public void Begin(BattleSetup setup)
        {
            if (setup == null)
                throw new ArgumentNullException(nameof(setup));

            End();

            BossDebuffData data = setup.BossDebuff;

            if (data == null || !data.enabled)
                return;

            if (!TryResolve(data, out Registration entry))
            {
                Utils.LogWarning(
                    $"[보스 디버프] {data.bossId} · {GetStatus(data)}");

                return;
            }

            try
            {
                _active = entry.Create(data, setup.DebuffRng);
                _active.Begin(setup);
            }
            catch
            {
                End();
                throw;
            }
        }

        public void End()
        {
            _active?.End();
            _active = null;
        }
    }
}