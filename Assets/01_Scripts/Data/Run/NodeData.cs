using System;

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

        public NodeData() { }

        public NodeData(NodeType type, string monsterId = "")
        {
            this.type = type;
            this.monsterId = monsterId ?? "";
        }

        public bool IsBattle => type != NodeType.Shop;
        public bool HasMonster => !string.IsNullOrEmpty(monsterId);

        public override string ToString() => HasMonster ? $"{type}({monsterId})" : type.ToString();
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
