using System;
using System.Collections.Generic;
using Data;
using DiceHero.GameSystem.Items;
using UnityEngine;

namespace DiceHero.UI.Common
{
    /// <summary>
    /// 유물 효과 종류(ItemKind) → 아이콘. 칸은 자동으로 만들어지므로 그림만 넣으면 된다.
    /// 그림이 없는 유물은 등급별 기본 아이콘을 쓴다 (전설이 비어 있으면 영웅 그림).
    /// 등급만 다른 같은 유물은 같은 그림을 쓴다.
    /// 작성자: RMS
    /// </summary>
    [CreateAssetMenu(menuName = "DiceHero/UI/Item Icon Library", fileName = "ItemIconLibrary")]
    public sealed class ItemIconLibrary : ScriptableObject
    {
        [Serializable]
        private struct Entry
        {
            [HideInInspector] public string label;   // 인스펙터에서 Element 대신 유물 이름이 보이게 (자동)
            [HideInInspector] public ItemKind kind;
            public Sprite icon;
        }

        [Header("그림이 없는 유물의 기본 아이콘")]
        [SerializeField] private Sprite _epicFallback;
        [SerializeField] private Sprite _legendFallback;

        [Header("유물별 아이콘 (비워 두면 기본 아이콘)")]
        [SerializeField] private Entry[] _entries = Array.Empty<Entry>();

        public Sprite Get(string itemId) => Get(ItemCatalog.Get(itemId));

        public Sprite Get(ItemDefinition item)
        {
            if (item == null) return null;
            for (int i = 0; i < _entries.Length; i++)
                if (_entries[i].kind == item.Kind && _entries[i].icon != null) return _entries[i].icon;
            return item.Grade == Grade.Legend && _legendFallback != null ? _legendFallback : _epicFallback;
        }

#if UNITY_EDITOR
        private void Reset() => FillEntries();
        private void OnValidate() => FillEntries();

        // 유물 종류마다 한 칸씩. 이미 넣어 둔 그림은 종류를 보고 그대로 옮긴다
        private void FillEntries()
        {
            var icons = new Dictionary<ItemKind, Sprite>();
            for (int i = 0; i < _entries.Length; i++) icons[_entries[i].kind] = _entries[i].icon;

            var list = new List<Entry>();
            foreach (ItemKind kind in Enum.GetValues(typeof(ItemKind)))
            {
                if (kind == ItemKind.None) continue;
                ItemDefinition def = ItemCatalog.Get("ITEM_" + kind.ToString().ToUpperInvariant());
                icons.TryGetValue(kind, out Sprite icon);
                list.Add(new Entry { label = def != null ? def.Name : kind.ToString(), kind = kind, icon = icon });
            }
            _entries = list.ToArray();
        }
#endif
    }
}
