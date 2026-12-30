using Cysharp.Text;
using DiceHero.GameSystem.Items;

namespace DiceHero.UI.Common
{
    /// <summary>
    /// 유물 설명 문구. 카드처럼 칸이 좁은 곳은 Short(두 줄 요약), 말풍선은 Full(이름 + 전체 설명)을 쓴다.
    /// 요약 문구는 효과 종류(ItemKind)마다 여기에 적는다. 수치는 유물 정의에서 가져오므로 시트에서 바꾸면 같이 바뀐다.
    /// 요약이 없는 새 유물은 전체 설명을 그대로 보여 준다.
    /// 작성자: RMS
    /// </summary>
    public static class ItemInfoText
    {
        /// <summary>카드용 두 줄 요약.</summary>
        public static string Short(ItemDefinition item)
        {
            if (item == null) return "";
            string format = ShortFormat(item.Kind);
            return format == null ? item.Desc : ZString.Format(format, item.Value);
        }

        /// <summary>말풍선용: [이름](굵게) + 전체 설명(연하게). 괄호로 된 덧붙임(쿨타임 등)은 다음 줄로 내린다.</summary>
        public static string Full(ItemDefinition item)
        {
            if (item == null) return "";
            string desc = (item.Desc ?? "").Trim().Replace(". (", ".\n(");
            return TooltipText.Build("[" + item.Name + "]", desc);
        }

        // {0} = 효과 수치
        private static string ShortFormat(ItemKind kind)
        {
            switch (kind)
            {
                // 굴림
                case ItemKind.FirstRollDouble: return "매 턴 첫 주사위\n눈 2배";
                case ItemKind.EqualDice:       return "같은 눈 연속 시\n공격 피해 +{0}";
                case ItemKind.StoredRoll:      return "첫 눈을 다음 턴\n공격력으로 사용";
                case ItemKind.TotalStack:      return "총합 50 누적마다\n다음 공격력 +{0}";
                // 버스트
                case ItemKind.BurstGuard:      return "버스트 1회 방지";
                case ItemKind.BurstRevenge:    return "버스트하면 다음\n공격 피해 증가";
                // 행동별 강화
                case ItemKind.AttackBoost:     return "공격할 때\n공격력 +{0}";
                case ItemKind.HealBoost:       return "회복할 때\n회복력 +{0}";
                case ItemKind.CounterBoost:    return "카운터할 때\n공격력 +{0}";
                // 비교 / 순서
                case ItemKind.WeakContempt:    return "적 총합이 낮으면\n공격 피해 +{0}";
                case ItemKind.Unyielding:      return "적 총합이 높으면\n공격 피해 +{0}";
                case ItemKind.FirstMover:      return "선공일 때\n공격력 +{0}";
                case ItemKind.SecondMover:     return "후공일 때\n공격력 +{0}";
                // 상태 비례 / 누적
                case ItemKind.LowHpPower:      return "체력 10% 잃을 때\n마다 공격력 +{0}";
                case ItemKind.DpPower:         return "소지 DP {0}마다\n공격력 +1";
                case ItemKind.PainStack:       return "피해 입은 턴마다\n공격력 +{0}";
                case ItemKind.HitStack:        return "공격 적중마다\n공격력 +{0}";
                case ItemKind.KillPermAtk:     return "적 처치마다\n공격력 영구 +{0}";
                // 회복 / 피해 연동
                case ItemKind.Lifesteal:       return "공격 적중 시\n체력 +{0}";
                case ItemKind.HealShare:       return "회복 시 적 회복량\n{0}% 추가 회복";
                case ItemKind.HealToDamage:    return "회복량의 {0}%\n적에게 피해";
                case ItemKind.PainShare:       return "잃은 체력의 {0}%\n적에게 피해";
                case ItemKind.EnemyTick:       return "매 턴 적에게\n공격력 {0}% 피해";
                case ItemKind.SelfRegen:       return "짝수 턴마다\n공격력 {0}% 회복";
                // 생존
                case ItemKind.SurviveOne:      return "치명적인 피해를\n체력 1로 버팀";
                case ItemKind.Revive:          return "쓰러지면\n체력 {0}%로 부활";
                case ItemKind.Substitute:      return "피해 1회 무시";
                // 전투 시작 / 종료
                case ItemKind.EqualizeHp:      return "다음 적 체력을\n내 체력과 같게";
                case ItemKind.PurgeEffect:     return "다음 일반 적의\n특수 효과 제거";
                case ItemKind.DiceSteal:       return "처치 시 {0}% 확률\n적 주사위 획득";
                case ItemKind.DpGain:          return "DP 획득량 +{0}%";
                default:                       return null;
            }
        }
    }
}
