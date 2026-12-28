using System;
using System.Collections.Generic;
using System.Globalization;

namespace Data.EditorTools
{
    /// <summary>
    /// 시트 규칙에 맞춰 나눈 CSV.
    /// 1행 = 영어 컬럼명, 2행 = 한글 설명(건너뜀), 3행부터 데이터. 빈 줄은 건너뛴다.
    /// </summary>
    public class CsvTable
    {
        private const int HeaderRowIndex = 0;
        private const int FirstDataRowIndex = 2;

        private readonly Dictionary<string, int> _columns =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public string Name { get; }
        public IReadOnlyList<string> Headers { get; }
        public List<CsvRow> Rows { get; } = new List<CsvRow>();

        public CsvTable(string name, List<string[]> raw)
        {
            Name = name;
            if (raw.Count == 0) throw new Exception($"[{name}] CSV가 비어 있습니다.");

            var headers = raw[HeaderRowIndex];
            for (int c = 0; c < headers.Length; c++)
            {
                string h = headers[c].Trim();
                headers[c] = h;
                if (h.Length > 0 && !_columns.ContainsKey(h)) _columns.Add(h, c);
            }
            Headers = headers;

            for (int r = FirstDataRowIndex; r < raw.Count; r++)
            {
                if (IsBlank(raw[r])) continue;
                Rows.Add(new CsvRow(this, r + 1, raw[r]));   // r + 1 = 시트에서 보이는 행 번호
            }
        }

        public bool HasColumn(string column) => _columns.ContainsKey(column);

        public bool TryGetColumn(string column, out int index) => _columns.TryGetValue(column, out index);

        private static bool IsBlank(string[] cells)
        {
            foreach (var cell in cells)
            {
                if (!string.IsNullOrWhiteSpace(cell)) return false;
            }
            return true;
        }
    }

    /// <summary>CSV 한 행. 컬럼 이름으로 값을 꺼내고, 형식이 틀리면 행 번호와 함께 오류를 낸다.</summary>
    public class CsvRow
    {
        private readonly CsvTable _table;
        private readonly string[] _cells;

        public int RowNumber { get; }
        public string TableName => _table.Name;

        public CsvRow(CsvTable table, int rowNumber, string[] cells)
        {
            _table = table;
            RowNumber = rowNumber;
            _cells = cells;
        }

        public string Raw(string column)
        {
            if (!_table.TryGetColumn(column, out int index))
                throw new CsvDataException(this, column, "시트에 이 컬럼이 없습니다", "");
            return index < _cells.Length ? _cells[index].Trim() : "";
        }

        /// <summary>시트에 이 컬럼이 있는지 (나중에 추가된 컬럼을 확인할 때).</summary>
        public bool HasColumn(string column) => _table.HasColumn(column);

        public bool IsEmpty(string column) => Raw(column).Length == 0;

        public string Str(string column, bool required = false)
        {
            string v = Raw(column);
            if (required && v.Length == 0) throw new CsvDataException(this, column, "값이 비어 있습니다", v);
            return v;
        }

        public int Int(string column, int? fallback = null)
        {
            string v = Raw(column);
            if (v.Length == 0 && fallback.HasValue) return fallback.Value;
            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result)) return result;
            throw new CsvDataException(this, column, "정수가 아닙니다", v);
        }

        public float Float(string column, float? fallback = null)
        {
            string v = Raw(column);
            if (v.Length == 0 && fallback.HasValue) return fallback.Value;
            if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float result)) return result;
            throw new CsvDataException(this, column, "숫자가 아닙니다", v);
        }

        public bool Bool(string column, bool? fallback = null)
        {
            string v = Raw(column);
            if (v.Length == 0 && fallback.HasValue) return fallback.Value;
            switch (v.ToUpperInvariant())
            {
                case "TRUE":
                case "1":
                    return true;
                case "FALSE":
                case "0":
                    return false;
                default:
                    throw new CsvDataException(this, column, "TRUE 또는 FALSE가 아닙니다", v);
            }
        }

        public TEnum Enum<TEnum>(string column) where TEnum : struct, Enum
        {
            string v = Raw(column);
            // TryParse는 숫자 문자열("3")도 통과시키므로 IsDefined로 한 번 더 확인
            if (System.Enum.TryParse(v, true, out TEnum result) && System.Enum.IsDefined(typeof(TEnum), result))
                return result;
            string allowed = string.Join(", ", System.Enum.GetNames(typeof(TEnum)));
            throw new CsvDataException(this, column, $"허용되지 않는 값입니다 (가능한 값: {allowed})", v);
        }

        /// <summary>"2,4,6" 또는 "1~20" 또는 섞어서 "0,5~7".</summary>
        public int[] IntList(string column, bool required = false)
        {
            string v = Raw(column);
            var list = new List<int>();
            if (v.Length == 0)
            {
                if (required) throw new CsvDataException(this, column, "값이 비어 있습니다", v);
                return list.ToArray();
            }

            foreach (string token in v.Split(','))
            {
                string t = token.Trim();
                if (t.Length == 0) continue;

                // 범위의 '~'는 음수 부호와 겹치지 않으므로 그대로 나눈다 ("-3~3"도 가능)
                int tilde = t.IndexOf('~');
                if (tilde > 0)
                {
                    int from = ParseInt(column, t.Substring(0, tilde), v);
                    int to = ParseInt(column, t.Substring(tilde + 1), v);
                    if (from > to) throw new CsvDataException(this, column, $"범위 '{t}'의 앞 숫자가 더 큽니다", v);
                    for (int n = from; n <= to; n++) list.Add(n);
                }
                else
                {
                    list.Add(ParseInt(column, t, v));
                }
            }

            if (required && list.Count == 0) throw new CsvDataException(this, column, "값이 비어 있습니다", v);
            return list.ToArray();
        }

        /// <summary>"DICE_NORMAL,DICE_ODD" → ["DICE_NORMAL", "DICE_ODD"]. 빈 칸은 빈 배열.</summary>
        public string[] StrList(string column)
        {
            string v = Raw(column);
            var list = new List<string>();
            foreach (string token in v.Split(','))
            {
                string t = token.Trim();
                if (t.Length > 0) list.Add(t);
            }
            return list.ToArray();
        }

        private int ParseInt(string column, string text, string whole)
        {
            if (int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) return n;
            throw new CsvDataException(this, column, $"'{text.Trim()}'는 정수가 아닙니다", whole);
        }
    }

    public class CsvDataException : Exception
    {
        public CsvDataException(CsvRow row, string column, string message, string value)
            : base($"[{row.TableName}] {row.RowNumber}행 '{column}': {message} (값: '{value}')")
        {
        }
    }
}
