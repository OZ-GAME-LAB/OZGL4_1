#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Cysharp.Text;
using Data;
using DiceHero.GameSystem.Dice;
using UnityEngine;

namespace DiceHero.GameSystem.DebugTools
{
    /// <summary>
    /// 테스트 도구의 수치 조절 (코디네이터 불필요, 타이틀 씬에서도 가능).
    /// Config 에셋은 바꾸지 않고 실행 중 덮어쓰기(RuntimeTuning / DiceRoller)만 한다 → 플레이를 다시 시작하면 원래 값.
    /// 에디터 / 개발 빌드 전용.
    /// </summary>
    public static class DebugTuningCheats
    {
        public static CheatResult SetMaxCounter(int value)
        {
            if (value < 1) return CheatResult.Fail("카운터 제한은 1 이상이어야 해요.");
            RuntimeTuning.SetMaxCounter(value);
            return CheatResult.Success(ZString.Format("카운터 제한 {0}", RuntimeTuning.MaxCounter));
        }

        public static CheatResult SetRewardRerollMax(int value)
        {
            if (value < 0) return CheatResult.Fail("리롤 최대는 0 이상이어야 해요.");
            RuntimeTuning.SetRewardRerollMax(value);
            return CheatResult.Success(ZString.Format("보상 리롤 최대 {0} (루프 시작 때 적용, 지금 횟수는 '채우기')", RuntimeTuning.RewardRerollMax));
        }

        /// <summary>턴당 굴림 횟수. 적 AI가 지원하는 1~3까지.</summary>
        public static CheatResult SetRollsPerTurn(int value)
        {
            if (value < 1 || value > DiceRoller.MaxRollsLimit)
                return CheatResult.Fail(ZString.Format("턴당 굴림 횟수는 1~{0}만 돼요 (적 AI 지원 범위).", DiceRoller.MaxRollsLimit));
            DiceRoller.MaxRollsPerTurn = value;
            return CheatResult.Success(ZString.Format("턴당 굴림 {0}회 (다음 턴부터 적용)", DiceRoller.MaxRollsPerTurn));
        }

        public static CheatResult RefillReroll()
        {
            if (!Data.Run.HasRun) return CheatResult.Fail("진행 중인 런이 없어요.");
            Data.Run.Current.RefillRewardReroll();
            return CheatResult.Success(ZString.Format("보상 리롤 {0}회로 채움", Data.Run.Current.RewardRerollLeft));
        }

        /// <summary>보상 후보의 등급을 고정한다. null이면 해제 (그 등급에 후보가 없으면 평소처럼 다른 등급으로 대신).</summary>
        public static CheatResult ForceRewardGrade(Grade? grade)
        {
            RuntimeTuning.ForcedRewardGrade = grade;
            return CheatResult.Success(grade.HasValue ? ZString.Format("보상 등급 고정: {0} (다음 후보부터)", grade.Value) : "보상 등급 고정 해제");
        }

        public static string Summary()
        {
            Grade? g = RuntimeTuning.ForcedRewardGrade;
            return ZString.Format("카운터 제한 {0} · 리롤 최대 {1} · 턴당 굴림 {2} · 보상 등급 {3}",
                RuntimeTuning.MaxCounter, RuntimeTuning.RewardRerollMax, DiceRoller.MaxRollsPerTurn,
                g.HasValue ? g.Value.ToString() : "랜덤");
        }
    }
}
#endif
