using System;
using System.Collections.Generic;
using Core;

namespace Data
{
    /// <summary>
    /// 노드 적이 들고 나올 주사위 정하기. 상점 품목(ShopGenerator.GetOrCreate)과 같은 방식이다.
    ///
    ///   EnemyDiceGenerator.GetOrCreate(run);   // RunFlow가 노드에 들어갈 때 부르고, 바로 저장한다
    ///
    /// - 노드에 이미 목록이 있으면 그대로 돌려준다 → 전투 중에 껐다 켜도 같은 주사위
    /// - 없으면 GameData.GetEnemyDice로 뽑고(Monster 탭 고정 주사위 또는 EnemyDiceRate 탭 확률),
    ///   확률로 뽑은 결과가 전부 마이너스면 첫 번째를 일반 주사위로 바꾼 뒤 노드에 넣는다
    /// </summary>
    public static class EnemyDiceGenerator
    {
        /// <summary>전부 마이너스일 때 대신 넣는 주사위.</summary>
        public const string FallbackDiceId = "DICE_NORMAL";

        /// <summary>
        /// 지금 노드의 적 주사위. 저장된 목록이 있으면 그대로, 없으면 뽑아서 노드에 넣고 돌려준다.
        /// 상점 노드, 몬스터가 아직 없는 노드(진입 전 보스)는 빈 목록.
        /// </summary>
        public static IReadOnlyList<string> GetOrCreate(RunState run)
        {
            NodeData node = run?.CurrentNode;
            if (node == null || !node.IsBattle) return Array.Empty<string>();

            if (!node.HasEnemyDice)
            {
                MonsterData monster = node.HasMonster ? GameData.Monsters.Get(node.monsterId) : null;
                if (monster == null) return Array.Empty<string>();
                run.SetNodeEnemyDice(run.NodeIndex, Generate(monster, run.IsAfterMidBoss));
            }
            return node.enemyDiceIds;
        }

        /// <summary>
        /// 주사위를 새로 뽑는다 (RunState에 넣지 않음). 확률로 뽑았을 때만 마이너스 보정을 한다.
        /// 시트에 고정 주사위(DiceIds)를 넣었다면 기획 의도이므로 그대로 둔다.
        /// </summary>
        public static List<string> Generate(MonsterData monster, bool afterMidBoss)
        {
            if (monster == null) return new List<string>();

            List<string> ids = GameData.GetEnemyDice(monster, afterMidBoss);
            bool fixedDice = monster.diceIds != null && monster.diceIds.Length > 0;
            if (!fixedDice) RepairAllNegative(ids);
            return ids;
        }

        /// <summary>
        /// 모든 주사위의 모든 눈이 마이너스면(0 미만) 첫 번째를 일반 주사위로 바꾼다. 바꿨으면 true.
        /// 적이 아무리 굴려도 점수를 못 내는 전투를 막는다 (지훈님 EnemyGameDataAdapter와 같은 규칙).
        /// </summary>
        public static bool RepairAllNegative(List<string> ids)
        {
            if (ids == null || ids.Count == 0) return false;

            foreach (string id in ids)
            {
                DiceData dice = GameData.Dice.Get(id);
                if (dice?.faces == null) return false;   // 없는 ID는 여기서 판단하지 않는다 (전투 설정에서 오류)
                foreach (int face in dice.faces)
                    if (face >= 0) return false;
            }

            if (GameData.Dice.Get(FallbackDiceId) == null)
            {
                Utils.LogWarning($"[EnemyDiceGenerator] 적 주사위가 전부 마이너스인데 {FallbackDiceId}가 Dice 탭에 없어 바꾸지 못했습니다.");
                return false;
            }

            ids[0] = FallbackDiceId;
            return true;
        }
    }
}
