using Cysharp.Text;
using Data;

namespace DiceHero.UI.Common
{
    /// <summary>주사위 설명 말풍선 문구. 마우스를 올렸을 때만 만들어서 평소에는 비용이 없다.</summary>
    public static class DiceInfoText
    {
        public static string Build(string diceId)
        {
            if (string.IsNullOrEmpty(diceId)) return "";
            DiceData data = GameData.GetDice(diceId);
            if (data == null) return diceId;

            using (var sb = ZString.CreateStringBuilder())
            {
                sb.AppendLine(data.name);

                sb.Append('[');   // 눈금: [1, 2, 3, 4, 5, 6]
                int[] faces = data.faces;
                for (int i = 0; i < faces.Length; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(faces[i]);
                }
                sb.Append(']');
                sb.AppendLine();

                if (data.effectType == DiceEffectType.Choose) sb.AppendLine("굴릴 때 눈을 직접 고릅니다.");
                sb.Append("모든 주사위는 턴당 1회만 쓸 수 있습니다.");
                if (data.perBattleLimit > 0) { sb.AppendLine(); sb.Append("전투당 "); sb.Append(data.perBattleLimit); sb.Append("회 사용 가능"); }
                return sb.ToString();
            }
        }
    }
}