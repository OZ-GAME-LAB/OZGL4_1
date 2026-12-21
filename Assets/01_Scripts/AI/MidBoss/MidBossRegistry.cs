using System;
using System.Collections.Generic;

namespace AI.MidBoss
{
    /// <summary>중간 보스 ID와 규칙 연결. 전투 생성 경로와 테스트가 같은 등록부를 사용한다.</summary>
    public static class MidBossRegistry
    {
        private static readonly Dictionary<string, IMidBoss> Rules = new Dictionary<string, IMidBoss>(StringComparer.Ordinal)
        {
            { "MON_MID_OGRE", Ogre.Instance },
            { "MON_MID_TROLL", Troll.Instance },
            { "MON_MID_GATEKEEPER", Gatekeeper.Instance }
        };

        public static IMidBoss Get(string monsterId)
        {
            return monsterId != null && Rules.TryGetValue(monsterId, out IMidBoss rule) ? rule : null;
        }
    }
}