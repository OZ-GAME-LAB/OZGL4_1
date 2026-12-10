using UnityEngine;

namespace Data.Test
{
    /// <summary>데이터 조회 확인용. 빈 오브젝트에 붙이고 Play. 확인 후 지워도 된다.</summary>
    public class GameDataTest : MonoBehaviour
    {
        [SerializeField] private string diceId = "DICE_EVEN";

        private void Start()
        {
            var dice = GameData.GetDice(diceId);
            if (dice == null) return;   // 없으면 GameData가 Console에 오류를 남김

            Debug.Log($"[Test] {dice.id} / {dice.name} / 눈: {string.Join(",", dice.faces)} / " +
                      $"등급: {dice.grade} / 사용: {dice.usableBy}");

            var cfg = GameData.Config;
            Debug.Log($"[Test] 시작 HP: {cfg.startHP}, 콤보: {cfg.comboBase} +{cfg.comboStep} (최대 {cfg.comboMax}), " +
                      $"최대 굴림 수: {cfg.maxRollDice}");

            Debug.Log($"[Test] 일반 몬스터 {GameData.GetMonsters(MonsterTier.Normal).Count}종, " +
                      $"보상용 희귀 주사위 {GameData.GetRewardDicePool(Grade.Rare).Count}개");

            Debug.Log($"[Test] 목표 숫자 1루프: 시작 {GameData.GetTargetNumber(1, LoopPhase.Start)} / " +
                      $"중간보스 {GameData.GetTargetNumber(1, LoopPhase.MidBoss)} / " +
                      $"보스 {GameData.GetTargetNumber(1, LoopPhase.Boss)} / " +
                      $"2루프 시작 {GameData.GetTargetNumber(2, LoopPhase.Start)}");

            var mammon = GameData.GetBossDebuff("BOSS_MAMMON");
            if (mammon != null)
                Debug.Log($"[Test] 마몬 디버프: {mammon.debuffType} {mammon.param}");
        }
    }
}
