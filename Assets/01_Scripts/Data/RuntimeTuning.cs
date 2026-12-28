using UnityEngine;

namespace Data
{
    /// <summary>
    /// 실행 중에 바꿀 수 있는 수치 덮어쓰기 (테스트 도구용). Config 에셋은 건드리지 않으므로 에디터에서 값이 남지 않고,
    /// 덮어쓰지 않았다면 Config 값 그대로다. 플레이를 다시 시작하면 처음 값으로 돌아간다.
    /// </summary>
    public static class RuntimeTuning
    {
        private static int? s_maxCounter;
        private static int? s_rewardRerollMax;
        private static Grade? s_forcedRewardGrade;
        private static RewardType? s_forcedRewardType;
        private static int? s_forcedRollValue;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => ResetAll();

        /// <summary>카운터 최대치 (기본: Config.maxCounter).</summary>
        public static int MaxCounter => s_maxCounter ?? GameData.Config.maxCounter;

        /// <summary>루프당 보상 리롤 최대 횟수 (기본: Config.rewardRerollMax).</summary>
        public static int RewardRerollMax => Mathf.Max(0, s_rewardRerollMax ?? GameData.Config.rewardRerollMax);

        /// <summary>루프 시작 때 기본으로 주어지는 보상 리롤 횟수 (Config.rewardRerollBase).</summary>
        public static int RewardRerollBase => Mathf.Max(0, GameData.Config.rewardRerollBase);

        /// <summary>값이 있으면 보상 후보의 등급을 항상 이 등급으로 뽑는다 (그 등급에 후보가 없으면 평소처럼 다른 등급으로 대신).</summary>
        public static Grade? ForcedRewardGrade
        {
            get => s_forcedRewardGrade;
            set => s_forcedRewardGrade = value;
        }

        /// <summary>값이 있으면 보상 후보를 이 종류로만 뽑는다 (그 종류가 없거나 다 뽑았으면 평소처럼 다른 종류로 대신).</summary>
        public static RewardType? ForcedRewardType
        {
            get => s_forcedRewardType;
            set => s_forcedRewardType = value;
        }

        /// <summary>값이 있으면 플레이어가 주사위를 던질 때 나오는 눈을 항상 이 값으로 고정한다 (테스트 도구용, 적에게는 적용 안 됨).</summary>
        public static int? ForcedRollValue
        {
            get => s_forcedRollValue;
            set => s_forcedRollValue = value;
        }

        public static void SetMaxCounter(int value) => s_maxCounter = Mathf.Max(1, value);
        public static void SetRewardRerollMax(int value) => s_rewardRerollMax = Mathf.Max(0, value);

        public static void ResetAll()
        {
            s_maxCounter = null;
            s_rewardRerollMax = null;
            s_forcedRewardGrade = null;
            s_forcedRewardType = null;
            s_forcedRollValue = null;
        }
    }
}
