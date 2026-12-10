using System;

namespace Data
{
    /// <summary>
    /// 보상 후보 하나 (3택 1의 한 칸). RewardRoller가 만든다.
    /// 세이브에 넣을 수 있도록 ID만 들고 있다.
    /// </summary>
    [Serializable]
    public class RewardOffer
    {
        /// <summary>Reward 탭의 ID (RWD_ATK_R 등).</summary>
        public string rewardId;

        /// <summary>주사위 보상일 때 실제로 줄 주사위 ID. 주사위 보상이 아니면 빈칸.</summary>
        public string diceId;

        public RewardOffer() { }

        public RewardOffer(string rewardId, string diceId = "")
        {
            this.rewardId = rewardId;
            this.diceId = diceId ?? "";
        }

        /// <summary>보상 정보 (이름, 종류, 수치, 등급). UI 표시용.</summary>
        public RewardData Reward => GameData.GetReward(rewardId);

        /// <summary>주사위 보상이면 그 주사위 정보, 아니면 null. UI 표시용.</summary>
        public DiceData Dice => IsDice ? GameData.GetDice(diceId) : null;

        public bool IsDice => !string.IsNullOrEmpty(diceId);

        public override string ToString() => IsDice ? $"{rewardId}({diceId})" : rewardId;
    }
}
