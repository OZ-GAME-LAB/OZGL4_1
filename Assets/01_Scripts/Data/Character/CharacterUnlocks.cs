using System.Collections.Generic;
using Core;

namespace Data
{
    /// <summary>
    /// 캐릭터 해금 기록 (meta.json에 저장, 런과 무관하게 남음).
    /// - unlocked   : 열린 캐릭터 ID
    /// - unrevealed : 열렸지만 아직 "해금 연출"을 보여 주지 않은 캐릭터 ID (다음에 캐릭터 선택 패널을 열 때 연출)
    /// 해금하는 곳: 점수·루프·피해·엔딩 조건은 Refresh(타이틀 패널이 열릴 때 자동), Manual은 Unlock(id)를 원하는 곳에서 호출.
    /// </summary>
    public static class CharacterUnlocks
    {
        public static bool IsUnlocked(CharacterDefinition character)
        {
            if (character == null) return false;
            return character.UnlockKind == CharacterUnlockKind.Default || Contains(Unlocked, character.Id);
        }

        /// <summary>해금한다. 새로 열렸으면 true (연출 대기열에도 들어간다).</summary>
        public static bool Unlock(string id)
        {
            if (string.IsNullOrEmpty(id) || Contains(Unlocked, id)) return false;
            Unlocked.Add(id);
            if (!Contains(Unrevealed, id)) Unrevealed.Add(id);
            SaveManager.SaveMeta();
            Utils.Log("[CharacterUnlocks] 해금: " + id);
            return true;
        }

        /// <summary>기록으로 열리는 조건(점수·루프·피해·엔딩)을 확인해 새로 열린 수를 돌려준다.</summary>
        public static int Refresh(CharacterCatalog catalog)
        {
            if (catalog == null) return 0;

            int opened = 0;
            for (int i = 0; i < catalog.Count; i++)
            {
                CharacterDefinition d = catalog[i];
                if (d == null || !IsConditionMet(d) || Contains(Unlocked, d.Id)) continue;

                Unlocked.Add(d.Id);
                if (!Contains(Unrevealed, d.Id)) Unrevealed.Add(d.Id);
                opened++;
            }

            if (opened > 0) SaveManager.SaveMeta();
            return opened;
        }

        // 기록은 UnlockRecorder(루프·피해·엔딩)와 SaveManager.OnGameOver(점수)가 남긴다
        private static bool IsConditionMet(CharacterDefinition d)
        {
            MetaSaveData meta = SaveManager.Meta;
            switch (d.UnlockKind)
            {
                case CharacterUnlockKind.BestScore: return meta.bestScore >= d.UnlockScore;
                case CharacterUnlockKind.LoopClear: return meta.bestLoopCleared >= d.UnlockScore;
                case CharacterUnlockKind.MaxDamage: return meta.bestDamage >= d.UnlockScore;
                case CharacterUnlockKind.Ending: return meta.endingReached;
                default: return false;   // Default는 늘 열려 있고, Manual은 Unlock(id)로만 연다
            }
        }

        /// <summary>연출을 아직 안 본 해금 ID를 buffer에 채운다.</summary>
        public static void GetUnrevealed(List<string> buffer)
        {
            buffer.Clear();
            buffer.AddRange(Unrevealed);
        }

        /// <summary>연출을 봤다고 기록한다 (ids에 든 것만 뺀다).</summary>
        public static void MarkRevealed(IReadOnlyList<string> ids)
        {
            bool changed = false;
            for (int i = 0; i < ids.Count; i++)
                changed |= Unrevealed.Remove(ids[i]);
            if (changed) SaveManager.SaveMeta();
        }

        /// <summary>마지막으로 고른 캐릭터 ID (다음에 패널을 열 때 그 캐릭터가 가운데에 선다).</summary>
        public static string LastSelectedId
        {
            get => SaveManager.Meta.lastCharacterId ?? "";
            set
            {
                if (SaveManager.Meta.lastCharacterId == value) return;
                SaveManager.Meta.lastCharacterId = value ?? "";
                SaveManager.SaveMeta();
            }
        }

        private static List<string> Unlocked => SaveManager.Meta.unlockedCharacters ??= new List<string>();
        private static List<string> Unrevealed => SaveManager.Meta.unrevealedCharacters ??= new List<string>();

        private static bool Contains(List<string> list, string id)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i] == id) return true;
            return false;
        }
    }
}
