using AI.MonsterEffect.MidBoss;
using System;
using System.Collections.Generic;

namespace AI.MonsterEffect
{
    /// <summary>중간 보스 ID와 규칙 연결. 전투 생성 경로와 테스트가 같은 등록부를 사용한다.</summary>
    public static class MonsterEffectRegistry
    {
        private static readonly Dictionary<string, IMonsterEffect> Rules = new Dictionary<string, IMonsterEffect>(StringComparer.Ordinal)
        {
            { "MON_MID_VANGUARD", DemonVanguard.Instance },
            { "MON_MID_REGENERATOR", DemonRegenerator.Instance },
            { "MON_MID_GATEKEEPER", Gatekeeper.Instance },
            { "MON_MID_SHAMAN", DemonShaman.Instance },
            { "MON_MID_PURSUER", DemonPursuer.Instance },
            { "MON_MID_RAIDER", DemonRaider.Instance },
            // 일반 몬스터도 같은 규칙 등록부와 전투 계산 경로를 사용한다.
            { "MON_SLIME", AI.MonsterEffect.Normal.Slime.Instance },
            { "MON_GOBLIN", AI.MonsterEffect.Normal.Goblin.Instance },
            { "MON_SKELETON", AI.MonsterEffect.Normal.Skeleton.Instance },
            { "MON_ZOMBIE", AI.MonsterEffect.Normal.Zombie.Instance },
            { "MON_OGRE", AI.MonsterEffect.Normal.Ogre.Instance }
        };

        public static IMonsterEffect Get(string monsterId)
        {
            return monsterId != null && Rules.TryGetValue(monsterId, out IMonsterEffect rule) ? rule : null;
        }
    }
}