#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Data;
using UnityEngine;

namespace DiceHero.GameSystem.DebugTools
{
    /// <summary>
    /// 테스트 도구의 캐릭터 해금 기능 (타이틀 씬에서도 쓴다, 코디네이터 불필요).
    /// 해금 기록은 meta.json(SaveManager.Meta)에 저장되므로 바로 파일에도 반영된다.
    /// 에디터 / 개발 빌드 전용.
    /// </summary>
    public static class DebugCharacterCheats
    {
        /// <summary>메모리에 올라와 있는 캐릭터 목록을 찾는다 (캐릭터 선택 패널이 있는 씬이 열려 있으면 찾아진다). 없으면 null.</summary>
        public static CharacterCatalog FindCatalog()
        {
            CharacterCatalog[] all = Resources.FindObjectsOfTypeAll<CharacterCatalog>();
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].Count > 0) return all[i];
            return null;
        }

        /// <summary>캐릭터 한 명 해금. 해금 연출 대기열에도 들어가므로 다음에 캐릭터 선택 패널을 열면 연출이 나온다.</summary>
        public static CheatResult Unlock(CharacterDefinition d)
        {
            if (d == null) return CheatResult.Fail("캐릭터가 없어요.");
            if (CharacterUnlocks.IsUnlocked(d)) return CheatResult.Fail(d.DisplayName + "은(는) 이미 해금돼 있어요.");
            CharacterUnlocks.Unlock(d.Id);
            return CheatResult.Success(d.DisplayName + " 해금 (캐릭터 선택 패널을 다시 열면 보여요)");
        }

        public static CheatResult UnlockAll(CharacterCatalog catalog)
        {
            if (catalog == null) return CheatResult.Fail("캐릭터 목록을 찾지 못했어요.");
            int opened = 0;
            for (int i = 0; i < catalog.Count; i++)
            {
                CharacterDefinition d = catalog[i];
                if (d != null && !CharacterUnlocks.IsUnlocked(d) && CharacterUnlocks.Unlock(d.Id)) opened++;
            }
            return opened > 0 ? CheatResult.Success(opened + "명 해금") : CheatResult.Fail("해금할 캐릭터가 없어요.");
        }

        /// <summary>
        /// 해금 목록만 초기화 (기본 캐릭터만 남는다). 점수·루프·피해·엔딩 기록은 그대로라서,
        /// 조건을 이미 채웠다면 다음에 캐릭터 선택 패널을 열 때 다시 해금되며 연출이 나온다.
        /// </summary>
        public static CheatResult ResetUnlocks()
        {
            MetaSaveData meta = SaveManager.Meta;
            ClearUnlocks(meta);
            SaveManager.SaveMeta();
            return CheatResult.Success("해금 초기화 (조건 기록은 유지)");
        }

        /// <summary>해금 목록 + 해금 조건 기록(최고 점수 / 루프 / 피해 / 엔딩)까지 초기화. 최고 점수도 0이 된다.</summary>
        public static CheatResult ResetUnlocksAndRecords()
        {
            MetaSaveData meta = SaveManager.Meta;
            ClearUnlocks(meta);
            meta.bestScore = 0;
            meta.bestLoopCleared = 0;
            meta.bestDamage = 0;
            meta.endingReached = false;
            SaveManager.SaveMeta();
            return CheatResult.Success("해금 + 조건 기록 초기화");
        }

        private static void ClearUnlocks(MetaSaveData meta)
        {
            (meta.unlockedCharacters ??= new System.Collections.Generic.List<string>()).Clear();
            (meta.unrevealedCharacters ??= new System.Collections.Generic.List<string>()).Clear();
            meta.lastCharacterId = "";
        }
    }
}
#endif
