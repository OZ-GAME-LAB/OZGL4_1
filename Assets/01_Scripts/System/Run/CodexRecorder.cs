using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using UnityEngine;

namespace DiceHero.GameSystem.Run
{
    /// <summary>
    /// 주사위·유물 칸이 바뀔 때마다 가진 것을 도감에 기록한다 (씬에 배치할 필요 없음).
    /// 시작 주사위와 이어 하기는 ID 없이 Reset으로만 오므로, 이벤트의 ID 대신 런이 가진 것 전체를 본다.
    /// </summary>
    public static class CodexRecorder
    {
        // EventBus는 SubsystemRegistration에서 비워지므로 그 뒤에 구독한다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            SystemEventBus.Subscribe<InventoryChangedEvent>(OnDiceChanged);
            SystemEventBus.Subscribe<ItemInventoryChangedEvent>(OnItemsChanged);
        }

        private static void OnDiceChanged(in InventoryChangedEvent e) => Record();
        private static void OnItemsChanged(in ItemInventoryChangedEvent e) => Record();

        private static void Record()
        {
            if (Data.Run.HasRun) CodexRecords.RecordOwned(Data.Run.Current);
        }
    }
}
