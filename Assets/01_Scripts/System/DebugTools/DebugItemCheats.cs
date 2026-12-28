#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Cysharp.Text;
using DiceHero.GameSystem.Items;

namespace DiceHero.GameSystem.DebugTools
{
    /// <summary>테스트 도구의 아이템 지급/초기화. 5칸이 가득 차면 마지막 칸을 교체한다. 에디터 / 개발 빌드 전용.</summary>
    public static class DebugItemCheats
    {
        public static CheatResult Give(string itemId)
        {
            if (!Data.Run.HasRun) return CheatResult.Fail("진행 중인 런이 없어요.");
            ItemDefinition def = ItemCatalog.Get(itemId);
            if (def == null) return CheatResult.Fail("없는 아이템이에요.");

            var run = Data.Run.Current;
            if (ItemInventory.TryAcquire(run, itemId, out int slot, out ItemAcquireResult result))
                return CheatResult.Success(result == ItemAcquireResult.Replaced
                    ? ZString.Format("같은 유물이 있어 {0}번 칸을 '{1}'(으)로 교체", slot + 1, def.Name)
                    : ZString.Format("{0}번 칸에 '{1}' 지급", slot + 1, def.Name));
            if (result == ItemAcquireResult.AlreadyOwned)
                return CheatResult.Fail(ZString.Format("이미 같은 '{0}'을(를) 갖고 있어요.", def.Name));

            int last = ItemInventory.OpenSlots(run) - 1;   // 열린 칸이 가득 차면 마지막 열린 칸을 교체
            if (ItemInventory.TryReplace(run, last, itemId, out ItemError err))
                return CheatResult.Success(ZString.Format("가득 차서 {0}번 칸을 '{1}'(으)로 교체", last + 1, def.Name));
            return CheatResult.Fail(ZString.Format("지급 실패: {0}", err));
        }

        public static CheatResult OpenSlot()
        {
            if (!Data.Run.HasRun) return CheatResult.Fail("진행 중인 런이 없어요.");
            var run = Data.Run.Current;
            if (!ItemInventory.TryOpenSlot(run)) return CheatResult.Fail("이미 5칸이 모두 열려 있어요.");
            return CheatResult.Success(ZString.Format("유물 칸 열림 ({0}/{1})", ItemInventory.OpenSlots(run), ItemInventory.Capacity));
        }

        public static CheatResult Clear()
        {
            if (!Data.Run.HasRun) return CheatResult.Fail("진행 중인 런이 없어요.");
            ItemInventory.Clear(Data.Run.Current);
            return CheatResult.Success("아이템 비움");
        }

        public static CheatResult ResetCooldowns()
        {
            if (!Data.Run.HasRun) return CheatResult.Fail("진행 중인 런이 없어요.");
            var run = Data.Run.Current;
            for (int i = 0; i < ItemInventory.Capacity; i++) run.SetItemCooldown(i, 0);
            return CheatResult.Success("쿨타임 초기화");
        }

        public static string Summary()
        {
            if (!Data.Run.HasRun) return "런 없음";
            var run = Data.Run.Current;
            using (var sb = ZString.CreateStringBuilder())
            {
                int open = ItemInventory.OpenSlots(run);
                for (int i = 0; i < ItemInventory.Capacity; i++)
                {
                    string d = i < open ? ItemInventory.Describe(run, i) : "(잠김)";
                    sb.Append(i + 1); sb.Append(": "); sb.Append(d.Length == 0 ? "-" : d);
                    if (i < ItemInventory.Capacity - 1) sb.Append("\n");
                }
                return sb.ToString();
            }
        }
    }
}
#endif
