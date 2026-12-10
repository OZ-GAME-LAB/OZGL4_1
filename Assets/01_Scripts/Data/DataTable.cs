using System.Collections.Generic;
using UnityEngine;

namespace Data
{
    /// <summary>
    /// 시트 탭 하나를 담는 ScriptableObject의 공통 부모.
    /// 에셋 하나에 탭 전체 행이 들어가고, 키(Id)로 조회한다.
    /// </summary>
    public abstract class DataTable<T> : ScriptableObject where T : class, IDataRow
    {
        [SerializeField] private List<T> rows = new List<T>();

        private Dictionary<string, T> _map;

        public IReadOnlyList<T> Rows => rows;

        public T Get(string key)
        {
            BuildMap();
            return key != null && _map.TryGetValue(key, out var row) ? row : null;
        }

        public bool TryGet(string key, out T row)
        {
            BuildMap();
            row = null;
            return key != null && _map.TryGetValue(key, out row);
        }

        /// <summary>에디터 임포터 전용. 게임 코드에서 호출하지 말 것.</summary>
        public void SetRows(List<T> newRows)
        {
            rows = newRows ?? new List<T>();
            _map = null;
        }

        private void OnEnable() => _map = null;

        private void BuildMap()
        {
            if (_map != null) return;
            _map = new Dictionary<string, T>(rows.Count);
            foreach (var row in rows)
            {
                if (row != null && !string.IsNullOrEmpty(row.Key)) _map[row.Key] = row;
            }
        }
    }
}
