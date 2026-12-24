using System.Collections.Generic;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Inventory;
using UnityEngine;

namespace Data
{
    /// <summary>
    /// 시트의 주사위(DiceData) → 굴리기용 주사위(DiceDefinition) 변환기.
    ///
    ///   DiceDefinition def = DiceDefinitions.Get("DICE_GIANT");
    ///
    /// - DiceData: 시트 한 행 그대로 (이름, 등급, 설명 등 UI·보상용 정보 포함, SO 안에 있어 수정하면 에셋이 바뀜)
    /// - DiceDefinition: DiceRoller가 쓰는 불변 정의 (눈, 굴리는 방식, 효과, 전투당 사용 제한만)
    /// 변환 규칙을 여기 한 곳에 모아 둔다. 같은 주사위는 한 번만 만들고 재사용한다.
    /// </summary>
    public static class DiceDefinitions
    {
        /// <summary>DiceInventory 등에 넘길 수 있는 조회 객체 (IDiceDefinitionLookup).</summary>
        public static readonly IDiceDefinitionLookup Lookup = new LookupImpl();

        // 같은 DiceData로 만든 정의만 재사용 (데이터베이스가 바뀌면 다시 만든다)
        private static readonly Dictionary<string, (DiceData source, DiceDefinition def)> Cache =
            new Dictionary<string, (DiceData, DiceDefinition)>();

        /// <summary>ID로 굴리기용 정의를 얻는다. 없는 ID면 null (GameData가 오류를 남김).</summary>
        public static DiceDefinition Get(string diceId)
        {
            if (string.IsNullOrEmpty(diceId)) return null;

            var data = GameData.GetDice(diceId);
            if (data == null) return null;

            if (Cache.TryGetValue(diceId, out var cached) && ReferenceEquals(cached.source, data))
                return cached.def;

            var def = Convert(data);
            Cache[diceId] = (data, def);
            return def;
        }

        /// <summary>변환 규칙. effectType 하나를 굴리는 방식(Mode)과 효과(Effect)로 나눈다.</summary>
        public static DiceDefinition Convert(DiceData data)
        {
            var mode = data.effectType == DiceEffectType.Choose ? DiceRollMode.Choose : DiceRollMode.Random;
            return new DiceDefinition(data.id, data.faces, mode, ToRollEffect(data.effectType), Mathf.Max(0, data.perBattleLimit));
        }

        internal static DiceEffect ToRollEffect(DiceEffectType type) => type switch
        {
            DiceEffectType.Gold => DiceEffect.GoldOnRoll,
            DiceEffectType.Fate => DiceEffect.Fate,
            DiceEffectType.GrowFaces => DiceEffect.GrowFaces,
            DiceEffectType.DecayFaces => DiceEffect.DecayFaces,
            DiceEffectType.CopyLastFace => DiceEffect.CopyLastFace,
            DiceEffectType.ClampToTarget => DiceEffect.ClampToTarget,
            DiceEffectType.SelfDamageOnRoll => DiceEffect.SelfDamageOnRoll,
            DiceEffectType.SwapTotals => DiceEffect.SwapTotals,
            DiceEffectType.StealTotal => DiceEffect.StealTotal,
            DiceEffectType.BonusRollOnSix => DiceEffect.BonusRollOnSix,
            DiceEffectType.BlackjackDamageBoost => DiceEffect.BlackjackDamageBoost,
            DiceEffectType.ChooseFromTwoRolls => DiceEffect.ChooseFromTwoRolls,
            DiceEffectType.AdjustFaceDownOne => DiceEffect.AdjustFaceDownOne,
            DiceEffectType.HealPowerBoost => DiceEffect.HealPowerBoost,
            DiceEffectType.AttackPowerBoost => DiceEffect.AttackPowerBoost,
            _ => DiceEffect.None
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Cache.Clear();

        private sealed class LookupImpl : IDiceDefinitionLookup
        {
            public DiceDefinition Get(string diceId) => DiceDefinitions.Get(diceId);
        }
    }
}
