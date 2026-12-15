using System;
using System.Collections.Generic;

namespace Data
{
    /// <summary>
    /// 루프 안의 노드 하나. 노드 생성 로직(메인 시스템)이 만들어 RunState.SetNodes로 넘긴다.
    /// 세이브에 그대로 들어가므로 ID와 enum만 들고 있다.
    /// </summary>
    [Serializable]
    public class NodeData
    {
        public NodeType type;

        /// <summary>전투 노드의 몬스터 ID (Monster 탭). 상점은 빈칸. 생성 때 정하거나 진입 때 정해도 된다.</summary>
        public string monsterId;

        /// <summary>
        /// 이 노드의 적이 들고 나올 주사위 ID (마이너스 보정까지 끝난 목록). 노드에 들어갈 때 EnemyDiceGenerator가 채운다.
        /// 저장해 두므로 이어 하기 때도 같은 주사위. 상점과 아직 안 들어간 노드는 빈 목록.
        /// </summary>
        public List<string> enemyDiceIds = new List<string>();

        public NodeData() { }

        public NodeData(NodeType type, string monsterId = "")
        {
            this.type = type;
            this.monsterId = monsterId ?? "";
        }

        public bool IsBattle => type != NodeType.Shop;
        public bool HasMonster => !string.IsNullOrEmpty(monsterId);
        public bool HasEnemyDice => enemyDiceIds != null && enemyDiceIds.Count > 0;

        /// <summary>복사본 (주사위 목록도 따로 복사).</summary>
        public NodeData Clone()
        {
            var copy = new NodeData(type, monsterId);
            if (enemyDiceIds != null) copy.enemyDiceIds.AddRange(enemyDiceIds);
            return copy;
        }

        public override string ToString()
        {
            string text = HasMonster ? $"{type}({monsterId})" : type.ToString();
            return HasEnemyDice ? $"{text}[{string.Join(",", enemyDiceIds)}]" : text;
        }
    }

    /// <summary>NodeType을 다른 enum으로 바꾸는 도우미.</summary>
    public static class NodeTypeExtensions
    {
        /// <summary>보상 확률 조회용 (GameData.GetDropRate). 상점은 보상이 없어 예외.</summary>
        public static DropSource ToDropSource(this NodeType type)
        {
            switch (type)
            {
                case NodeType.Battle:  return DropSource.Normal;
                case NodeType.MidBoss: return DropSource.MidBoss;
                case NodeType.Boss:    return DropSource.Boss;
                default: throw new ArgumentException($"{type} 노드에는 전투 보상이 없습니다.");
            }
        }

        /// <summary>몬스터 고르기용 (GameData.GetMonsters). 상점은 몬스터가 없어 예외.</summary>
        public static MonsterTier ToMonsterTier(this NodeType type)
        {
            switch (type)
            {
                case NodeType.Battle:  return MonsterTier.Normal;
                case NodeType.MidBoss: return MonsterTier.MidBoss;
                case NodeType.Boss:    return MonsterTier.Boss;
                default: throw new ArgumentException($"{type} 노드에는 몬스터가 없습니다.");
            }
        }
    }
}
