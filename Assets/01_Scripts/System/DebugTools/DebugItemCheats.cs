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
            if (ItemInventory.TryAdd(run, itemId, out int slot, out _))
                return CheatResult.Success(ZString.Format("{0}번 칸에 '{1}' 지급", slot + 1, def.Name));

            int last = ItemInventory.Capacity - 1;
            if (ItemInventory.TryReplace(run, last, itemId, out ItemError err))
                return CheatResult.Success(ZString.Format("가득 차서 {0}번 칸을 '{1}'(으)로 교체", last + 1, def.Name));
            return CheatResult.Fail(ZString.Format("지급 실패: {0}", err));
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
                for (int i = 0; i < ItemInventory.Capacity; i++)
                {
                    string d = ItemInventory.Describe(run, i);
                    sb.Append(i + 1); sb.Append(": "); sb.Append(d.Length == 0 ? "-" : d);
                    if (i < ItemInventory.Capacity - 1) sb.Append("\n");
                }
                return sb.ToString();
            }
        }
    }
}
#endif
