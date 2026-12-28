using System;
using Data;

namespace DiceHero.UI.Common
{
    /// <summary>
    /// 주사위 눈 구성 한 줄 ("1, 3, 5, 7, 9, 11" / 이어지는 눈이 6개를 넘으면 "1~20").
    /// 캐릭터 선택 창과 상점 목록이 같이 쓴다. 전체 설명은 말풍선(DiceInfoText)이 맡는다.
    /// 정해진 눈이 없는 주사위(운명·거울·교환)는 시트 Desc에서 효과가 적힌 둘째 줄을 쓴다 (한 줄뿐이면 그 줄).
    /// </summary>
    public static class DiceFacesText
    {
        public static string Build(DiceData dice)
        {
            if (dice == null) return "";

            int[] faces = dice.faces;
            if (dice.effectType is DiceEffectType.Fate or DiceEffectType.CopyLastFace or DiceEffectType.SwapTotals
                || faces == null || faces.Length == 0)
            {
                string[] lines = (dice.desc ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                return lines.Length == 0 ? "" : lines[Math.Min(1, lines.Length - 1)].Trim();
            }

            bool sequential = faces.Length > 6;
            for (int i = 1; i < faces.Length && sequential; i++) sequential = faces[i] == faces[i - 1] + 1;
            return sequential ? $"{faces[0]}~{faces[faces.Length - 1]}" : string.Join(", ", faces);
        }
    }
}
