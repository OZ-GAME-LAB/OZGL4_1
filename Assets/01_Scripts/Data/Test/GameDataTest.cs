using UnityEngine;
using Core;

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

            Utils.Log($"[Test] {dice.id} / {dice.name} / 눈: {string.Join(",", dice.faces)} / " +
                      $"등급: {dice.grade} / 사용: {dice.usableBy}");

            var cfg = GameData.Config;
            Utils.Log($"[Test] 시작 HP: {cfg.startHP}, 콤보: {cfg.comboBase} +{cfg.comboStep} (최대 {cfg.comboMax}), " +
                      $"최대 굴림 수: {cfg.maxRollDice}");

            Utils.Log($"[Test] 일반 몬스터 {GameData.GetMonsters(MonsterTier.Normal).Count}종, " +
                      $"보상용 희귀 주사위 {GameData.GetRewardDicePool(Grade.Rare).Count}개");

            Utils.Log($"[Test] 목표 숫자 1루프: 시작 {GameData.GetTargetNumber(1, LoopPhase.Start)} / " +
                      $"중간보스 {GameData.GetTargetNumber(1, LoopPhase.MidBoss)} / " +
                      $"보스 {GameData.GetTargetNumber(1, LoopPhase.Boss)} / " +
                      $"2루프 시작 {GameData.GetTargetNumber(2, LoopPhase.Start)}");

            var mammon = GameData.GetBossDebuff("BOSS_MAMMON");
            if (mammon != null)
                Utils.Log($"[Test] 마몬 디버프: {mammon.debuffType} {mammon.param}");

            Utils.Log($"[Test] 적 주사위 (배분) 일반: {string.Join(",", GameData.RollEnemyDice(MonsterTier.Normal, false))} / " +
                      $"일반(중간보스 이후): {string.Join(",", GameData.RollEnemyDice(MonsterTier.Normal, true))} / " +
                      $"중간보스: {string.Join(",", GameData.RollEnemyDice(MonsterTier.MidBoss, false))} / " +
                      $"보스: {string.Join(",", GameData.RollEnemyDice(MonsterTier.Boss, false))}");
        }
    }
}
