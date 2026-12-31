using Cysharp.Text;
using Data;
using DiceHero.GameSystem.Dice;

namespace DiceHero.UI.Common
{
    /// <summary>
    /// 주사위 설명 말풍선 문구. 마우스를 올렸을 때만 만들어서 평소에는 비용이 없다.
    ///   황금 주사위             ← Dice 탭 Name (굵게)
    ///   [-3, 0, 0, 5, 7, 10]    ← Dice 탭 Faces, 노란색 (정해진 눈이 없는 운명·교환·거울은 [특수])
    ///   굴리면 돈이 나온다!...  ← Dice 탭 Desc (비어 있으면 줄 없음)
    ///   *전투당 1회 사용 가능   ← Dice 탭 PerBattleLimit (0이면 줄 없음)
    /// 성장·쇠퇴 주사위는 slot을 넘기면 이번 전투에서 바뀐 눈금(다음에 굴릴 때 나올 눈)으로 보여 준다: 바뀌면 주황, 한계면 빨강, 뒤에 ↑↓ (RMS).
    /// 이름의 굵은 글꼴은 말풍선 글꼴(Mona12_Regular)의 Font Weights 700에 연결된 글꼴(Mona12_Bold)이 쓰인다 (RMS).
    /// </summary>
    public static class DiceInfoText
    {
        private const string FaceColor = TooltipText.HighlightColor;   // 주사위 눈 색
        private const string ChangedColor = "#FF8C1A";   // 성장·쇠퇴로 바뀐 눈 (주황)
        private const string LimitColor = "#FF4D4D";     // 더 이상 바뀌지 않는 눈 (빨강)
        private const string DescColor = TooltipText.DescColor;   // 설명 색 (이름보다 한 단계 흐리게)

        /// <param name="slot">플레이어가 가진 칸. 넘기면 바뀐 눈금을 반영하고, 없으면(상점·보상·도감 등) 시트의 기본 눈금.</param>
        public static string Build(string diceId, DiceSlot slot = null)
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
                sb.Append(LineColor(data.faces, slot));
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
                        bool limit = IsAtLimit(faces[i], slot);
                        if (limit)
                        {
                            sb.Append("<color=");
                            sb.Append(LimitColor);
                            sb.Append('>');
                        }
                        sb.Append(CurrentFace(faces[i], slot));
                        if (limit) sb.Append("</color>");
                    }
                    sb.Append(']');
                    sb.Append(Arrow(faces, slot));   // 줄과 같은 색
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

        // 지금 굴리면 나올 눈 (실제 굴림과 같은 계산). slot이 없으면 기본 눈금. extraUses = 몇 번 더 굴린 뒤의 눈인지
        private static int CurrentFace(int face, DiceSlot slot, int extraUses = 0)
            => slot == null ? face : DiceRoller.GetAdjustedFace(face, slot.Definition.Effect, slot.UsesThisBattle + extraUses);

        // 기본 눈금에서 바뀌었고, 한 번 더 굴려도 그대로면 한계다
        private static bool IsAtLimit(int face, DiceSlot slot)
        {
            int now = CurrentFace(face, slot);
            return now != face && CurrentFace(face, slot, 1) == now;
        }

        // 괄호와 쉼표까지의 색: 그대로면 노랑, 하나라도 바뀌었으면 주황, 모두 한계면 빨강
        private static string LineColor(int[] faces, DiceSlot slot)
        {
            if (slot == null || faces == null) return FaceColor;
            bool changed = false, allLimit = true;
            for (int i = 0; i < faces.Length; i++)
            {
                if (CurrentFace(faces[i], slot) != faces[i]) changed = true;
                if (!IsAtLimit(faces[i], slot)) allLimit = false;
            }
            return !changed ? FaceColor : allLimit ? LimitColor : ChangedColor;
        }

        // 기본 눈금보다 커졌으면 ↑, 작아졌으면 ↓, 그대로면 없음 (↑↓는 Mona12_Regular 글꼴에 들어 있다)
        private static string Arrow(int[] faces, DiceSlot slot)
        {
            for (int i = 0; i < faces.Length; i++)
            {
                int now = CurrentFace(faces[i], slot);
                if (now != faces[i]) return now > faces[i] ? "↑" : "↓";
            }
            return "";
        }

        /// <summary>정해진 눈이 없고 굴릴 때 값이 결정되는 주사위인지 (운명 / 거울 / 교환).</summary>
        private static bool HasSpecialFaces(DiceEffectType effect)
            => effect == DiceEffectType.Fate
            || effect == DiceEffectType.CopyLastFace
            || effect == DiceEffectType.SwapTotals;
    }
}