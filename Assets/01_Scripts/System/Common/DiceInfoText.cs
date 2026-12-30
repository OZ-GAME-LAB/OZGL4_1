using Cysharp.Text;
using Data;

namespace DiceHero.UI.Common
{
    /// <summary>
    /// 주사위 설명 말풍선 문구. 마우스를 올렸을 때만 만들어서 평소에는 비용이 없다.
    ///   황금 주사위             ← Dice 탭 Name (굵게)
    ///   [-3, 0, 0, 5, 7, 10]    ← Dice 탭 Faces, 노란색 (정해진 눈이 없는 운명·교환·거울은 [특수])
    ///   굴리면 돈이 나온다!...  ← Dice 탭 Desc (비어 있으면 줄 없음)
    ///   *전투당 1회 사용 가능   ← Dice 탭 PerBattleLimit (0이면 줄 없음)
    /// 이름의 굵은 글꼴은 말풍선 글꼴(Mona12_Regular)의 Font Weights 700에 연결된 글꼴(Mona12_Bold)이 쓰인다 (RMS).
    /// </summary>
    public static class DiceInfoText
    {
        private const string FaceColor = TooltipText.HighlightColor;   // 주사위 눈 색
        private const string DescColor = TooltipText.DescColor;   // 설명 색 (이름보다 한 단계 흐리게)

        public static string Build(string diceId)
        {
            if (string.IsNullOrEmpty(diceId)) return "";
            DiceData data = GameData.GetDice(diceId);
            if (data == null) return diceId;

            using (var sb = ZString.CreateStringBuilder())
            {
                sb.Append("<b>");
                sb.Append(data.name);
                sb.Append("</b>");

                sb.AppendLine();
                sb.Append("<color=");
                sb.Append(FaceColor);
                sb.Append('>');
                if (HasSpecialFaces(data.effectType))
                {
                    sb.Append("[특수]");
                }
                else
                {
                    sb.Append('[');   // 눈금: [1, 2, 3, 4, 5, 6]
                    int[] faces = data.faces;
                    for (int i = 0; i < faces.Length; i++)
                    {
                        if (i > 0) sb.Append(", ");
                        sb.Append(faces[i]);
                    }
                    sb.Append(']');
                }
                sb.Append("</color>");

                // 설명은 시트 Desc에서 (문구는 시트에서 고친다)
                if (!string.IsNullOrWhiteSpace(data.desc))
                {
                    sb.Append(TooltipText.Gap);   // 이름·눈과 설명 사이를 조금 띄운다
                    sb.Append("<color=");
                    sb.Append(DescColor);
                    sb.Append('>');
                    sb.Append(data.desc.Trim());
                    sb.Append("</color>");
                }

                if (data.perBattleLimit > 0)
                {
                    sb.AppendLine();
                    sb.Append("*전투당 ");
                    sb.Append(data.perBattleLimit);
                    sb.Append("회 사용 가능");
                }
                return sb.ToString();
            }
        }

        /// <summary>정해진 눈이 없고 굴릴 때 값이 결정되는 주사위인지 (운명 / 거울 / 교환).</summary>
        private static bool HasSpecialFaces(DiceEffectType effect)
            => effect == DiceEffectType.Fate
            || effect == DiceEffectType.CopyLastFace
            || effect == DiceEffectType.SwapTotals;
    }
}