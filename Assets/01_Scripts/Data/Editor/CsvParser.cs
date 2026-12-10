using System.Collections.Generic;
using System.Text;

namespace Data.EditorTools
{
    /// <summary>
    /// 구글 시트에서 내보낸 CSV를 읽는다 (RFC 4180).
    /// - 따옴표로 감싼 칸 안의 쉼표·줄바꿈 처리: "1,2,3,4,5,6"
    /// - 따옴표 두 개("")는 따옴표 하나로
    /// - UTF-8 BOM, CRLF/LF 모두 처리
    /// </summary>
    public static class CsvParser
    {
        public static CsvTable Parse(string tableName, string text)
        {
            return new CsvTable(tableName, ParseRaw(text));
        }

        public static List<string[]> ParseRaw(string text)
        {
            var result = new List<string[]>();
            if (string.IsNullOrEmpty(text)) return result;

            var row = new List<string>();
            var field = new StringBuilder();
            bool inQuotes = false;
            int i = text[0] == '﻿' ? 1 : 0;

            for (; i < text.Length; i++)
            {
                char c = text[i];

                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"')
                        {
                            field.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        field.Append(c);
                    }
                    continue;
                }

                switch (c)
                {
                    case '"':
                        inQuotes = true;
                        break;
                    case ',':
                        row.Add(field.ToString());
                        field.Clear();
                        break;
                    case '\r':
                        break;
                    case '\n':
                        row.Add(field.ToString());
                        field.Clear();
                        result.Add(row.ToArray());
                        row.Clear();
                        break;
                    default:
                        field.Append(c);
                        break;
                }
            }

            // 마지막 줄에 줄바꿈이 없는 경우
            if (field.Length > 0 || row.Count > 0)
            {
                row.Add(field.ToString());
                result.Add(row.ToArray());
            }

            return result;
        }
    }
}
