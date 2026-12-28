using System.Collections.Generic;
using System.Linq;
using Core;

namespace Data
{
    /// <summary>
    /// 전투 보상 3택 1의 후보 추첨과 적용 (기획서 7-1, 7-2).
    ///
    ///   var offers = RewardRoller.Roll(node.type, Run.Current);     // 전투 승리 → 후보 3개
    ///   string diceId = RewardRoller.Apply(offers[i], Run.Current);   // 고른 보상 적용
    ///   if (diceId != null) 인벤토리.추가(diceId);                     // 주사위 보상은 인벤토리가 처리
    ///
    /// 선택 화면과 흐름은 메인 시스템 / UI 담당. 여기는 "무엇이 나오는지"와 "RunState 반영"만 한다.
    /// </summary>
    public static class RewardRoller
    {
        public const int DefaultCount = 3;

        // 뽑은 등급에 후보가 없을 때 대신 찾아볼 순서 (낮은 등급 먼저, 그래도 없으면 높은 등급)
        private static readonly Dictionary<Grade, Grade[]> FallbackOrder = new Dictionary<Grade, Grade[]>
        {
            { Grade.Legend, new[] { Grade.Legend, Grade.Epic, Grade.Rare, Grade.Common } },
            { Grade.Epic,   new[] { Grade.Epic, Grade.Rare, Grade.Common, Grade.Legend } },
            { Grade.Rare,   new[] { Grade.Rare, Grade.Common, Grade.Epic, Grade.Legend } },
            { Grade.Common, new[] { Grade.Common, Grade.Rare, Grade.Epic, Grade.Legend } },
        };

        // ───────────────────────── 추첨 ─────────────────────────

        /// <summary>노드 종류에 맞는 확률로 보상 후보를 뽑는다. 상점 노드는 빈 목록.</summary>
        public static List<RewardOffer> Roll(NodeType nodeType, RunState run, int count = DefaultCount)
        {
            if (nodeType == NodeType.Shop) return new List<RewardOffer>();
            return Roll(nodeType.ToDropSource(), run, count);
        }

        /// <summary>
        /// 보상 후보를 count개 뽑는다. 한 칸마다: DropRate 확률로 등급 → 그 등급에서 Weight로 하나.
        /// 같은 보상은 두 번 나오지 않고, 지금 받아도 소용없는 보상(최대치 도달, HP 가득)은 빠진다.
        /// 후보가 모자라면 count보다 적게 돌려줄 수 있다.
        /// </summary>
        public static List<RewardOffer> Roll(DropSource source, RunState run, int count = DefaultCount)
        {
            var offers = new List<RewardOffer>();
            var rate = GameData.GetDropRate(source);
            if (rate == null) return offers;

            var picked = new HashSet<string>();
            for (int i = 0; i < count; i++)
            {
                Grade rolled = RuntimeTuning.ForcedRewardGrade ?? rate.Pick(UnityEngine.Random.value);   // 고정 등급은 테스트 도구용

                RewardOffer offer = null;
                RewardType? forcedType = RuntimeTuning.ForcedRewardType;   // 고정 종류도 테스트 도구용
                foreach (var grade in FallbackOrder[rolled])
                {
                    offer = PickOffer(grade, run, picked, shopOnly: false, forcedType);
                    if (offer != null) break;
                }
                if (offer == null && forcedType.HasValue)
                {
                    // 고정한 종류가 없거나 다 나왔으면 종류 제한 없이 다시 뽑는다
                    foreach (var grade in FallbackOrder[rolled])
                    {
                        offer = PickOffer(grade, run, picked, shopOnly: false);
                        if (offer != null) break;
                    }
                }

                if (offer == null)
                {
                    Utils.LogWarning($"[RewardRoller] 더 뽑을 보상이 없어 {offers.Count}개만 냅니다.");
                    break;
                }

                picked.Add(offer.rewardId);
                offers.Add(offer);
            }
            return offers;
        }

        /// <summary>
        /// 한 등급 안에서 보상 하나를 뽑아 후보로 만든다 (주사위 보상이면 주사위까지 정함).
        /// 없으면 null. 상점 품목 추첨에서도 같이 쓴다 (shopOnly = true).
        /// </summary>
        public static RewardOffer PickOffer(Grade grade, RunState run, ICollection<string> excludeIds, bool shopOnly, RewardType? onlyType = null)
        {
            var candidates = GameData.GetRewards(grade, shopOnly)
                .Where(r => (excludeIds == null || !excludeIds.Contains(r.id)) && IsUseful(r, run)
                            && (!onlyType.HasValue || r.type == onlyType.Value))
                .ToList();

            // 주사위를 줄 수 없는 주사위 보상(그 등급 주사위가 없음)을 만나면 빼고 다시 뽑는다
            while (candidates.Count > 0)
            {
                var reward = PickWeighted(candidates);
                var offer = MakeOffer(reward, run);
                if (offer != null) return offer;
                candidates.Remove(reward);
            }
            return null;
        }

        /// <summary>
        /// 지금 받아서 효과가 있는 보상인지.
        /// 카운터 3회 / 슬롯 5칸에 도달했거나 HP가 가득이면 해당 보상은 후보에서 뺀다.
        /// </summary>
        public static bool IsUseful(RewardData reward, RunState run)
        {
            if (run == null) return true;
            var cfg = GameData.Config;
            switch (reward.type)
            {
                case RewardType.CounterUp: return run.CounterCount < RuntimeTuning.MaxCounter;
                case RewardType.RerollUp:  return run.RewardRerollCapacity < RuntimeTuning.RewardRerollMax;
                case RewardType.SlotUp:    return run.SlotCount < cfg.maxSlot;
                case RewardType.ItemSlotUp: return run.ItemSlotsOpen < RunState.ItemSlotMax;
                case RewardType.Heal:      return run.Hp < run.MaxHp;
                default:                   return true;
            }
        }

        // ───────────────────────── 적용 ─────────────────────────

        /// <summary>
        /// 고른 보상을 RunState에 반영한다 (공격력, 최대 HP, 회복, 골드, 카운터, 슬롯).
        /// 주사위 보상은 여기서 넣지 않고 diceId를 돌려준다 → 인벤토리(메인 시스템)가 추가 / 교체를 처리.
        /// 주사위 보상이 아니면 null.
        /// </summary>
        public static string Apply(RewardOffer offer, RunState run)
        {
            var reward = offer?.Reward;
            if (reward == null || run == null) return null;

            switch (reward.type)
            {
                case RewardType.Dice:      return offer.diceId;
                case RewardType.AtkUp:     run.AddAtk(reward.amount); break;
                case RewardType.HealUp:    run.AddHealPower(reward.amount); break;
                case RewardType.MaxHpUp:   run.AddMaxHp(reward.amount); break;
                case RewardType.Heal:      run.Heal(reward.GetHealAmount(run.MaxHp)); break;
                case RewardType.Gold:      run.AddGold(DiceHero.GameSystem.Items.ItemInventory.ScaleGoldGain(run, reward.amount)); break;
                case RewardType.CounterUp: run.AddCounter(reward.amount); break;
                case RewardType.SlotUp:    run.AddSlot(reward.amount); break;
                case RewardType.RerollUp:  run.AddRewardRerollBonus(reward.amount); break;
                case RewardType.ItemSlotUp: DiceHero.GameSystem.Items.ItemInventory.TryOpenSlot(run, reward.amount); break;
                case RewardType.Item:      break;   // 유물은 칸 선택이 필요할 수 있어서 RewardFlow / ShopFlow가 ItemInventory로 직접 넣는다
                default:
                    Utils.LogError($"[RewardRoller] 처리하지 않는 보상 종류: {reward.type} ({reward.id})");
                    break;
            }
            return null;
        }

        // ───────────────────────── 내부 ─────────────────────────

        private static RewardOffer MakeOffer(RewardData reward, RunState run)
        {
            if (reward.type == RewardType.Item) return MakeItemOffer(reward, run);
            if (reward.type != RewardType.Dice) return new RewardOffer(reward.id);

            var pool = GameData.GetRewardDicePool(reward.diceGrade);
            if (pool.Count == 0) return null;
            return new RewardOffer(reward.id, pool[UnityEngine.Random.Range(0, pool.Count)].id);
        }

        // 그 등급(영웅 / 전설) 유물 중 이미 갖고 있는 것은 빼고 하나. 남은 게 없으면 null (이 보상은 후보에서 빠진다)
        private static RewardOffer MakeItemOffer(RewardData reward, RunState run)
        {
            var pool = new List<DiceHero.GameSystem.Items.ItemDefinition>();
            foreach (var def in DiceHero.GameSystem.Items.ItemCatalog.All)
            {
                if (def.Grade != reward.diceGrade) continue;
                if (DiceHero.GameSystem.Items.ItemInventory.Owns(run, def.Id)) continue;
                pool.Add(def);
            }
            if (pool.Count == 0) return null;
            return new RewardOffer(reward.id, "", pool[UnityEngine.Random.Range(0, pool.Count)].Id);
        }

        /// <summary>Weight 비율로 하나 뽑기. Weight가 모두 0 이하면 균등.</summary>
        private static RewardData PickWeighted(List<RewardData> list)
        {
            int total = list.Sum(r => r.weight > 0 ? r.weight : 0);
            if (total <= 0) return list[UnityEngine.Random.Range(0, list.Count)];

            int roll = UnityEngine.Random.Range(0, total);
            foreach (var r in list)
            {
                if (r.weight <= 0) continue;
                if (roll < r.weight) return r;
                roll -= r.weight;
            }
            return list[list.Count - 1];
        }
    }
}
