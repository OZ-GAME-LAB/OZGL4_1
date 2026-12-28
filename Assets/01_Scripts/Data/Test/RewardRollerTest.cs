using System.Collections.Generic;
using System.Linq;
using Core;
using UnityEngine;

namespace Data.Test
{
    /// <summary>
    /// 보상 추첨 확인용. 빈 오브젝트에 붙이고 Play. 각 줄이 [OK]로 나오면 통과.
    /// 확인 후 지워도 된다.
    /// </summary>
    public class RewardRollerTest : MonoBehaviour
    {
        [SerializeField] private int rollsPerSource = 2000;
        [SerializeField] private float tolerancePercent = 3f;   // 확률 오차 허용 (%p)

        private int _pass, _fail;

        private void Start()
        {
            // ① 노드별 등급 비율
            CheckRates(DropSource.Normal);
            CheckRates(DropSource.MidBoss);
            CheckRates(DropSource.Boss);

            // ② 3개, 중복 없음
            var run = RunState.CreateNew();
            bool allThree = true, noDup = true;
            for (int i = 0; i < 500; i++)
            {
                var offers = RewardRoller.Roll(NodeType.Boss, run);
                if (offers.Count != 3) allThree = false;
                if (offers.Select(o => o.rewardId).Distinct().Count() != offers.Count) noDup = false;
            }
            Check("항상 후보 3개", allThree);
            Check("한 번 뽑을 때 같은 보상 중복 없음", noDup);

            // ③ 소용없는 보상 제외
            var full = RunState.CreateNew();     // HP 가득
            full.AddCounter(); full.AddCounter(); // 카운터 3
            full.AddSlot(); full.AddSlot();       // 슬롯 5
            var types = RollTypes(full, 1000);
            Check("카운터 3회면 카운터 +1 안 나옴", !types.Contains(RewardType.CounterUp));
            Check("슬롯 5칸이면 슬롯 +1 안 나옴", !types.Contains(RewardType.SlotUp));
            Check("HP 가득이면 체력 회복 안 나옴", !types.Contains(RewardType.Heal));

            var hurt = RunState.CreateNew();
            hurt.TakeDamage(50);
            var hurtTypes = RollTypes(hurt, 1000);
            Check("HP가 깎이면 체력 회복 나옴", hurtTypes.Contains(RewardType.Heal));
            Check("최대치 전이면 카운터·슬롯 보상 나옴",
                hurtTypes.Contains(RewardType.CounterUp) && hurtTypes.Contains(RewardType.SlotUp));

            // ④ 주사위 보상에는 실제 주사위가 정해져 있음 (등급 일치, 보상용 주사위)
            bool diceOk = true;
            int diceOffers = 0;
            for (int i = 0; i < 500; i++)
            {
                foreach (var o in RewardRoller.Roll(DropSource.Boss, run))
                {
                    if (o.Reward.type != RewardType.Dice) continue;
                    diceOffers++;
                    var dice = o.Dice;
                    if (dice == null || dice.grade != o.Reward.diceGrade || !dice.inRewardPool || dice.usableBy == UsableBy.Enemy)
                        diceOk = false;
                }
            }
            Check($"주사위 보상 {diceOffers}개 모두 등급에 맞는 보상용 주사위", diceOffers > 0 && diceOk);

            // ⑤ 적용
            var a = RunState.CreateNew();
            a.TakeDamage(30);
            // 수치는 시트에서 바뀌므로 숫자를 고정하지 않는다
            int atk = GameData.GetReward("RWD_ATK_R").amount;
            RewardRoller.Apply(new RewardOffer("RWD_ATK_R"), a);
            Check($"공격력 +{atk} 적용", a.Atk == atk);
            int gold = GameData.GetReward("RWD_GOLD_R").amount;
            RewardRoller.Apply(new RewardOffer("RWD_GOLD_R"), a);
            Check($"골드 +{gold} 적용", a.Gold == gold);
            int healed = Mathf.Min(a.MaxHp, a.Hp + GameData.GetReward("RWD_HEAL_C").GetHealAmount(a.MaxHp));
            RewardRoller.Apply(new RewardOffer("RWD_HEAL_C"), a);
            Check($"체력 회복 (70 → {healed})", a.Hp == healed);
            int maxHp = a.MaxHp + GameData.GetReward("RWD_HP_R").amount;
            RewardRoller.Apply(new RewardOffer("RWD_HP_R"), a);
            Check($"최대 체력 → {maxHp}, 현재 HP는 그대로", a.Hp == healed && a.MaxHp == maxHp);
            RewardRoller.Apply(new RewardOffer("RWD_COUNTER_R"), a);
            RewardRoller.Apply(new RewardOffer("RWD_SLOT_L"), a);
            Check("카운터 +1, 슬롯 +1", a.CounterCount == 2 && a.SlotCount == 4);

            int before = a.DiceCount;
            string diceId = RewardRoller.Apply(new RewardOffer("RWD_DICE_R", "DICE_GIANT"), a);
            Check("주사위 보상은 diceId만 돌려주고 인벤토리는 그대로", diceId == "DICE_GIANT" && a.DiceCount == before);

            Check("상점 노드는 보상 없음", RewardRoller.Roll(NodeType.Shop, a).Count == 0);

            // 예시 출력
            var sample = RewardRoller.Roll(NodeType.Battle, hurt);
            Utils.Log("[RewardTest] 예시 (일반 전투): " +
                      string.Join(" / ", sample.Select(o => $"{o.Reward.grade} {o.Reward.desc}" + (o.IsDice ? $" → {o.Dice.name}" : ""))));

            if (_fail == 0) Utils.Log($"[RewardTest] 전체 통과 ({_pass}개)");
            else Utils.LogError($"[RewardTest] 실패 {_fail}개 / 통과 {_pass}개");
        }

        private void CheckRates(DropSource source)
        {
            var run = RunState.CreateNew();
            run.TakeDamage(1);   // 회복 보상도 후보에 들어가게
            var counts = GradeOrder.LowToHigh.ToDictionary(g => g, _ => 0);
            int total = 0;

            for (int i = 0; i < rollsPerSource; i++)
            {
                foreach (var o in RewardRoller.Roll(source, run))
                {
                    counts[o.Reward.grade]++;
                    total++;
                }
            }

            var rate = GameData.GetDropRate(source);
            bool ok = GradeOrder.LowToHigh.All(g => Mathf.Abs(counts[g] * 100f / total - rate.GetRate(g)) <= tolerancePercent);
            string actual = string.Join(" / ", GradeOrder.LowToHigh.Select(g => $"{counts[g] * 100f / total:F1}"));
            string expected = string.Join(" / ", GradeOrder.LowToHigh.Select(g => rate.GetRate(g)));

            Check($"{source} 등급 비율 {actual} (기대 {expected})", ok);
        }

        private HashSet<RewardType> RollTypes(RunState run, int times)
        {
            var set = new HashSet<RewardType>();
            for (int i = 0; i < times; i++)
            {
                foreach (var o in RewardRoller.Roll(DropSource.Boss, run)) set.Add(o.Reward.type);
                foreach (var o in RewardRoller.Roll(DropSource.Normal, run)) set.Add(o.Reward.type);
            }
            return set;
        }

        private void Check(string label, bool ok)
        {
            if (ok) { _pass++; Utils.Log($"[RewardTest][OK] {label}"); }
            else { _fail++; Utils.LogError($"[RewardTest][FAIL] {label}"); }
        }
    }
}
