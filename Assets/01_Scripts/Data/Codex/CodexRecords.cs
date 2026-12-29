using System.Collections.Generic;

namespace Data
{
    /// <summary>
    /// 도감 기록: 한 번이라도 가져 본 주사위·유물. meta.json에 남아 게임 오버 / 새로 하기에도 지워지지 않는다.
    /// 기록은 CodexRecorder가 하고, 화면(CodexPopupView)은 HasDice / HasItem만 본다.
    /// </summary>
    public static class CodexRecords
    {
        public static bool HasDice(string id) => SaveManager.Meta.codexDice.Contains(id);
        public static bool HasItem(string id) => SaveManager.Meta.codexItems.Contains(id);

        /// <summary>런이 지금 가진 주사위·유물을 모두 기록한다. 새로 얻은 게 있을 때만 파일에 쓴다.</summary>
        public static void RecordOwned(RunState run)
        {
            if (run == null) return;
            MetaSaveData meta = SaveManager.Meta;

            bool added = false;
            for (int i = 0; i < run.SlotCount; i++) added |= Add(meta.codexDice, run.GetDiceId(i));
            for (int i = 0; i < run.ItemSlotsOpen; i++) added |= Add(meta.codexItems, run.GetItemId(i));
            if (added) SaveManager.SaveMeta();
        }

        private static bool Add(List<string> list, string id)
        {
            if (string.IsNullOrEmpty(id) || list.Contains(id)) return false;
            list.Add(id);
            return true;
        }
    }
}
