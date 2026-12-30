using Cysharp.Text;

namespace DiceHero.UI.Common
{
    /// <summary>
    /// 말풍선 문구의 공통 모양: 이름은 굵게, 설명은 조금 띄우고 연한 색. 색을 바꾸려면 여기만 고치면 된다.
    /// 이름의 굵은 글꼴은 말풍선 글꼴(Mona12_Regular)의 Font Weights 700에 연결된 글꼴(Mona12_Bold)이 쓰인다.
    /// 작성자: RMS
    /// </summary>
    public static class TooltipText
    {
        public const string DescColor = "#CFC6DA";        // 설명
        public const string HighlightColor = "#FFD23F";   // 강조 (주사위 눈, 쿨타임)

        /// <summary>이름과 설명 사이에 넣는 줄바꿈 (보통 줄보다 6px 넓다).</summary>
        public const string Gap = "<line-height=20>\n</line-height>";

        /// <summary>이름 + 설명. 둘 중 하나가 비어 있으면 있는 것만 보여 준다.</summary>
        public static string Build(string title, string desc)
        {
            bool hasTitle = !string.IsNullOrWhiteSpace(title), hasDesc = !string.IsNullOrWhiteSpace(desc);
            if (hasTitle && hasDesc) return ZString.Concat(Bold(title), Gap, Desc(desc));
            return hasTitle ? Bold(title) : hasDesc ? Desc(desc) : "";
        }

        public static string Desc(string text) => Colored(text, DescColor);
        public static string Highlight(string text) => Colored(text, HighlightColor);

        private static string Bold(string text) => ZString.Concat("<b>", text.Trim(), "</b>");
        private static string Colored(string text, string color) => ZString.Concat("<color=", color, ">", text.Trim(), "</color>");
    }
}
