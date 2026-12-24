using Cysharp.Text;
using Data;

namespace DiceHero.UI.Common
{
    /// <summary>
    /// 주사위 설명 말풍선 문구. 마우스를 올렸을 때만 만들어서 평소에는 비용이 없다.
    ///   황금 주사위            ← Dice 탭 Name
    ///   [-3, 0, 0, 5, 7, 10]   ← Dice 탭 Faces
    ///   나온 눈만큼 골드 획득  ← Dice 탭 Desc (특수 효과 주사위만: EffectType이 None이 아닐 때)
    ///   전투당 1회 사용 가능   ← Dice 탭 PerBattleLimit (0이면 줄 없음)
    /// 일반 주사위는 Desc가 눈 구성과 겹쳐서 넣지 않는다 (RMS).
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

                if (data.effectType != DiceEffectType.Fate && data.effectType != DiceEffectType.CopyLastFace && data.effectType != DiceEffectType.SwapTotals)
                {
                    sb.AppendLine();
                    sb.Append('[');   // 눈금: [1, 2, 3, 4, 5, 6]
                    int[] faces = data.faces;
                    for (int i = 0; i < faces.Length; i++)
                    {
                        if (i > 0) sb.Append(", ");
                        sb.Append(faces[i]);
                    }
                    sb.Append(']');
                }

                // 특수 효과 설명은 시트 Desc에서 (문구는 시트에서 고친다)
                if (data.effectType != DiceEffectType.None && !string.IsNullOrWhiteSpace(data.desc))
                {
                    sb.AppendLine();
                    sb.Append(data.desc.Trim());
                }

                if (data.perBattleLimit > 0)
                {
                    sb.AppendLine();
                    sb.Append("전투당 ");
                    sb.Append(data.perBattleLimit);
                    sb.Append("회 사용 가능");
                }
                return sb.ToString();
            }
        }
    }
}
