using Cysharp.Text;
using Data;

namespace DiceHero.UI.Common
{
    /// <summary>
    /// 주사위 설명 말풍선 문구. 마우스를 올렸을 때만 만들어서 평소에는 비용이 없다.
    ///   황금 주사위             ← Dice 탭 Name
    ///   [-3, 0, 0, 5, 7, 10]    ← Dice 탭 Faces (정해진 눈이 없는 운명·교환·거울은 [특수])
    ///   굴리면 돈이 나온다!...  ← Dice 탭 Desc (비어 있으면 줄 없음)
    ///   *전투당 1회 사용 가능   ← Dice 탭 PerBattleLimit (0이면 줄 없음)
    /// </summary>
    public static class DiceInfoText
    {
        public static string Build(string diceId)
        {
            if (string.IsNullOrEmpty(diceId)) return "";
            DiceData data = GameData.GetDice(diceId);
            if (data == null) return diceId;

            using (var sb = ZString.CreateStringBuilder())
            {
                sb.Append(data.name);

                sb.AppendLine();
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

                // 설명은 시트 Desc에서 (문구는 시트에서 고친다)
                if (!string.IsNullOrWhiteSpace(data.desc))
                {
                    sb.AppendLine();
                    sb.Append(data.desc.Trim());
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