using System;
using System.Collections.Generic;

namespace Data
{
    /// <summary>
    /// 게임 오버 화면에 띄울 이번 판 기록 (UI 스타일 가이드 "게임 오버 화면").
    /// SaveManager.OnGameOver가 런 저장을 지우기 직전에 만들어 SaveManager.LastResult에 둔다.
    ///
    ///   // RunEndedEvent를 받은 뒤
    ///   var r = SaveManager.LastResult;
    ///   timeLabel.text  = r.PlayTimeText;            // "12:34" (1시간 넘으면 "1:02:03")
    ///   bestLabel.text  = r.PreviousBest.ToString(); // 이전 최고 점수
    ///   scoreLabel.text = r.Score.ToString();        // 최종 점수
    ///   newBadge.SetActive(r.IsNewRecord);           // NEW!
    ///   comboLabel.text = r.MaxCombo.ToString();     // 최고 누적 콤보
    ///   foreach (var id in r.ObtainedDiceIds) …      // 얻은 주사위 (GameData.GetDice(id)로 이름·아이콘)
    /// </summary>
    public sealed class RunResult
    {
        /// <summary>최종 점수 (클리어한 노드 수, 상점 포함).</summary>
        public int Score { get; }

        /// <summary>이번 판 전의 최고 점수 (기록을 깨도 이전 값).</summary>
        public int PreviousBest { get; }

        /// <summary>최종 점수가 이전 최고 점수를 넘었는지 (NEW! 표시).</summary>
        public bool IsNewRecord => Score > PreviousBest;

        /// <summary>걸린 시간 (초, 실제 시간).</summary>
        public double PlaySeconds { get; }

        /// <summary>이번 판 최고 누적 콤보.</summary>
        public int MaxCombo { get; }

        /// <summary>이번 판에 얻은 주사위 전체 (얻은 순서, 버린 것 포함, 시작 주사위 제외).</summary>
        public IReadOnlyList<string> ObtainedDiceIds { get; }

        /// <summary>true = 엔딩 후 마무리, false = HP 0으로 패배.</summary>
        public bool Completed { get; }

        public RunResult(int score, int previousBest, double playSeconds, int maxCombo,
                         IEnumerable<string> obtainedDiceIds, bool completed)
        {
            Score = score;
            PreviousBest = previousBest;
            PlaySeconds = Math.Max(0, playSeconds);
            MaxCombo = maxCombo;
            ObtainedDiceIds = new List<string>(obtainedDiceIds ?? Array.Empty<string>()).AsReadOnly();
            Completed = completed;
        }

        /// <summary>런의 지금 값으로 만든다 (최고 점수를 갱신하기 전에 previousBest를 읽어 둘 것).</summary>
        public static RunResult From(RunState run, int previousBest)
        {
            if (run == null) throw new ArgumentNullException(nameof(run));
            return new RunResult(run.Score, previousBest, run.PlaySeconds, run.MaxCombo, run.ObtainedDiceIds, !run.IsDead);
        }

        /// <summary>"mm:ss", 1시간 이상이면 "h:mm:ss".</summary>
        public string PlayTimeText => FormatTime(PlaySeconds);

        public static string FormatTime(double seconds)
        {
            var t = TimeSpan.FromSeconds(Math.Floor(Math.Max(0, seconds)));
            return t.TotalHours >= 1
                ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}"
                : $"{t.Minutes:00}:{t.Seconds:00}";
        }

        public override string ToString() =>
            $"점수 {Score} (이전 최고 {PreviousBest}{(IsNewRecord ? ", NEW!" : "")}), 시간 {PlayTimeText}, 최고 콤보 {MaxCombo}, " +
            $"얻은 주사위 [{string.Join(",", ObtainedDiceIds)}], {(Completed ? "엔딩" : "패배")}";
    }
}
