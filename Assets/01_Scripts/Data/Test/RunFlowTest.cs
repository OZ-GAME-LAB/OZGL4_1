using System.Collections.Generic;
using System.IO;
using System.Linq;
using Core;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;
using DiceHero.GameSystem.Run;
using UnityEngine;

namespace Data.Test
{
    /// <summary>
    /// RunFlow(런 진행) ↔ RunState / SaveManager 연결 확인용.
    /// 빈 오브젝트에 붙이고 Play. 각 줄이 [OK]로 나오면 통과. 저장은 임시 폴더에만 한다. 확인 후 지워도 된다.
    /// </summary>
    public class RunFlowTest : MonoBehaviour
    {
        private int _pass, _fail;
        private int _endingEvents, _loopEvents;
        private bool _runEnded, _runCompleted;

        private void Start()
        {
            string dir = Path.Combine(Application.temporaryCachePath, "RunFlowTest");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            SaveManager.SetDirectoryForTest(dir);

            SystemEventBus.Subscribe<EndingReachedEvent>(OnEnding);
            SystemEventBus.Subscribe<LoopStartedEvent>(OnLoop);
            SystemEventBus.Subscribe<RunEndedEvent>(OnRunEnded);
            try
            {
                TestMapAndProgress();
                TestResumeSameResult();
                TestResumeInReward();
                TestResumeInBattle();
                TestEnding();
                TestGameOver();
            }
            finally
            {
                SystemEventBus.Unsubscribe<EndingReachedEvent>(OnEnding);
                SystemEventBus.Unsubscribe<LoopStartedEvent>(OnLoop);
                SystemEventBus.Unsubscribe<RunEndedEvent>(OnRunEnded);
                SaveManager.SetDirectoryForTest(null);
                Run.End();
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }

            if (_fail == 0) Utils.Log($"[RunFlowTest] 전체 통과 ({_pass}개)");
            else Utils.LogError($"[RunFlowTest] 실패 {_fail}개 / 통과 {_pass}개");
        }

        private void OnEnding(in EndingReachedEvent e) => _endingEvents++;
        private void OnLoop(in LoopStartedEvent e) => _loopEvents++;
        private void OnRunEnded(in RunEndedEvent e) { _runEnded = true; _runCompleted = e.Completed; }

        // ① 맵 생성과 진행 규칙
        private void TestMapAndProgress()
        {
            var inv = new DiceInventory(Run.StartNew());
            var flow = new RunFlow(inv);
            flow.Begin(123);
            var run = Run.Current;
            var cfg = GameData.Config;

            int battles = Count(run, NodeType.Battle), mids = Count(run, NodeType.MidBoss), shops = Count(run, NodeType.Shop);
            Check($"맵 생성: 전투 {battles} / 중간 보스 {mids} / 상점 {shops} (Config 범위 안)",
                battles >= cfg.normalBattleMin && battles <= cfg.normalBattleMax
                && mids >= cfg.midBossMin && mids <= cfg.midBossMax
                && shops >= cfg.shopMin && shops <= cfg.shopMax);
            Check("첫 노드 전투, 마지막 노드 보스(진입 전이라 몬스터 없음)",
                run.Nodes[0].type == NodeType.Battle && run.Nodes[run.NodeCount - 1].type == NodeType.Boss
                && !run.Nodes[run.NodeCount - 1].HasMonster);
            Check("일반·중간 보스 노드는 생성 때 몬스터가 정해짐 (구분 일치)",
                run.Nodes.Where(n => n.type == NodeType.Battle || n.type == NodeType.MidBoss)
                   .All(n => GameData.Monsters.Get(n.monsterId)?.tier == n.type.ToMonsterTier()));
            Check("시작하자마자 저장됨, 단계 Map", SaveManager.HasRunSave && flow.Phase == RunPhase.Map);

            flow.TryEnterNextNode(out var enc);
            Check("첫 전투: 목표 11, 적 주사위 2개, 몬스터 = 노드 몬스터",
                enc.TargetNumber == 11 && enc.EnemyDiceCount == 2 && enc.MonsterId == run.Nodes[0].monsterId
                && enc.Monster != null && flow.Phase == RunPhase.InNode);
            Check("첫 전투 진입 → 적 주사위가 노드에 저장됨 (개수 = 적 주사위 수, 시트에 있는 ID)",
                run.CurrentNode.enemyDiceIds.Count == enc.EnemyDiceCount
                && run.CurrentNode.enemyDiceIds.All(id => GameData.Dice.Get(id) != null));
            Check("다시 물어도 같은 목록 (새로 뽑지 않음)",
                EnemyDiceGenerator.GetOrCreate(run).SequenceEqual(run.CurrentNode.enemyDiceIds));
            Check("전투 클리어 → 점수 1, 노드 1",
                flow.TryCompleteNode(NodeOutcome.Cleared) && run.Score == 1 && run.NodeIndex == 1);

            // 중간 보스까지
            bool shopOk = true;
            while (run.CurrentNode.type != NodeType.MidBoss)
            {
                flow.TryEnterNextNode(out enc);
                if (enc.Type == NodeType.Shop) shopOk &= run.HasShopItems && enc.MonsterId == "" && !run.CurrentNode.HasEnemyDice;
                flow.TryCompleteNode(NodeOutcome.Cleared);
            }
            Check("상점 진입 → 품목이 그 자리에서 만들어짐 (적 주사위는 없음)", shopOk);

            flow.TryEnterNextNode(out enc);
            Check("중간 보스: 목표 16, 적 주사위 3개, 보상 MidBoss",
                enc.TargetNumber == 16 && enc.EnemyDiceCount == 3 && enc.RewardSource == DropSource.MidBoss);
            flow.TryCompleteNode(NodeOutcome.Cleared);

            // 보스 직전까지
            bool afterMidOk = true;
            while (run.CurrentNode.type != NodeType.Boss)
            {
                flow.TryEnterNextNode(out enc);
                if (enc.Type == NodeType.Battle) afterMidOk &= enc.EnemyDiceCount == 3 && enc.TargetNumber == 16;
                flow.TryCompleteNode(NodeOutcome.Cleared);
            }
            Check("중간 보스 이후 일반 전투: 적 주사위 3개, 목표 16", afterMidOk);

            flow.TryEnterNextNode(out enc);
            Check("최종 보스: 진입 때 보스 확정 (Boss 구분, 노드·사용 기록에 남음), 목표 21, 디버프",
                enc.Monster?.tier == MonsterTier.Boss && run.CurrentNode.monsterId == enc.MonsterId
                && run.IsBossUsed(enc.MonsterId) && enc.TargetNumber == 21 && enc.BossDebuff != null);
            Check("최종 보스도 진입 때 적 주사위 저장 (보스를 정한 뒤)",
                run.CurrentNode.enemyDiceIds.Count == enc.EnemyDiceCount);

            int scoreBefore = run.Score;
            _loopEvents = 0;
            flow.TryCompleteNode(NodeOutcome.Cleared);
            Check("보스 클리어 → 2루프, 새 맵, LoopStarted 이벤트",
                run.Loop == 2 && run.NodeIndex == 0 && run.NodeCount > 0 && run.Score == scoreBefore + 1 && _loopEvents == 1);

            flow.TryEnterNextNode(out enc);
            Check("2루프 첫 전투: 처음부터 적 주사위 3개, 목표 21", enc.EnemyDiceCount == 3 && enc.TargetNumber == 21);

            inv.Dispose();
        }

        // ② 이어 하기 → 같은 맵·같은 보스 (난수 상태 저장)
        private void TestResumeSameResult()
        {
            var inv = new DiceInventory(Run.StartNew());
            var a = new RunFlow(inv);
            a.Begin(777);
            a.TryEnterNextNode(out _); a.TryCompleteNode(NodeOutcome.Cleared);   // 노드 1에서 저장된 상태
            a.AutoSave = false;                                                   // 이후로는 저장 안 함 → 파일은 이 시점

            string resultA = PlayLoop(a);

            Check("저장 불러오기 성공", SaveManager.TryLoadRun(out var pending) && pending.Count == 0);
            var b = new RunFlow(inv) { AutoSave = false };
            Check("이어 하기 → Map, 노드 1, 점수 1",
                b.TryResume() && b.Phase == RunPhase.Map && Run.Current.NodeIndex == 1 && Run.Current.Score == 1);

            string resultB = PlayLoop(b);
            Check("끈 뒤 이어 해도 같은 보스·같은 다음 루프 맵", resultA == resultB);
            Utils.Log($"[RunFlowTest] A: {resultA}\n B: {resultB}");

            inv.Dispose();
        }

        // ③ 전투 승리 직후(보상 화면)에 껐다 켜기
        private void TestResumeInReward()
        {
            var inv = new DiceInventory(Run.StartNew());
            var a = new RunFlow(inv);
            a.Begin(5);
            a.TryEnterNextNode(out var encA);
            SaveManager.SaveRun(new List<RewardOffer> { new RewardOffer("RWD_ATK_R") });   // RewardFlow가 하는 저장

            SaveManager.TryLoadRun(out var pending);
            var b = new RunFlow(inv);
            Check("보상 후보와 함께 이어 하기 → 그 노드 안(InNode), 같은 몬스터",
                b.TryResume(pending.Count > 0) && b.Phase == RunPhase.InNode
                && b.CurrentEncounter.NodeIndex == 0 && b.CurrentEncounter.MonsterId == encA.MonsterId);
            Check("보상 받은 뒤 클리어 → 노드 1, 점수 1",
                b.TryCompleteNode(NodeOutcome.Cleared) && Run.Current.NodeIndex == 1 && Run.Current.Score == 1);

            inv.Dispose();
        }

        // ③-2 전투 도중에 껐다 켜기 → 같은 적, 같은 적 주사위
        private void TestResumeInBattle()
        {
            var inv = new DiceInventory(Run.StartNew());
            var a = new RunFlow(inv);
            a.Begin(31);
            a.TryEnterNextNode(out var encA);   // 진입 때 저장됨 (전투 결과 반영 전)
            var diceA = Run.Current.CurrentNode.enemyDiceIds.ToList();

            bool loaded = SaveManager.TryLoadRun(out _);
            Check("불러온 저장 파일에 적 주사위가 들어 있음 (다시 뽑은 게 아님)",
                loaded && Run.Current.CurrentNode.enemyDiceIds.SequenceEqual(diceA));
            var b = new RunFlow(inv) { AutoSave = false };
            bool resumed = loaded && b.TryResume() && b.Phase == RunPhase.Map;
            b.TryEnterNextNode(out var encB);
            var diceB = Run.Current.CurrentNode.enemyDiceIds;

            Check($"전투 중 껐다 켜기 → 같은 노드·같은 몬스터·같은 적 주사위 [{string.Join(",", diceA)}]",
                resumed && encB.NodeIndex == encA.NodeIndex && encB.MonsterId == encA.MonsterId
                && diceA.Count > 0 && diceB.SequenceEqual(diceA));

            inv.Dispose();
        }

        // ④ 엔딩 / 엔드리스 (엔딩 루프 1로 줄여서)
        private void TestEnding()
        {
            var cfg = RunConfig.FromGameData();
            cfg.LoopsForEnding = 1;

            var inv = new DiceInventory(Run.StartNew());
            var flow = new RunFlow(inv, cfg);
            flow.Begin(9);
            _endingEvents = 0;
            ClearUntilLoopEnds(flow);
            Check("엔딩 루프 클리어 → Ending, 이벤트 1회, 루프 1 유지",
                flow.Phase == RunPhase.Ending && _endingEvents == 1 && Run.Current.Loop == 1 && Run.Current.EndingShown);

            SaveManager.TryLoadRun(out _);
            var b = new RunFlow(inv, cfg);
            Check("엔딩 선택 화면에서 껐다 켜기 → 다시 Ending", b.TryResume() && b.Phase == RunPhase.Ending);

            Check("엔드리스 선택 → 2루프 Map, 엔드리스 표시",
                b.TryChooseEndless(true) && b.Phase == RunPhase.Map && Run.Current.Loop == 2 && Run.Current.IsEndless);
            _endingEvents = 0;
            ClearUntilLoopEnds(b);
            Check("엔드리스에서는 엔딩이 다시 안 나옴", _endingEvents == 0 && Run.Current.Loop == 3);

            // 마무리 선택
            flow = new RunFlow(inv, cfg);
            flow.Begin(10);
            ClearUntilLoopEnds(flow);
            _runEnded = false;
            Check("엔딩에서 마무리 → Completed, 런 저장 삭제",
                flow.TryChooseEndless(false) && flow.Phase == RunPhase.Completed && _runEnded && _runCompleted
                && !SaveManager.HasRunSave);

            inv.Dispose();
        }

        // ⑤ 게임 오버 → 최고 점수, 저장 삭제
        private void TestGameOver()
        {
            var inv = new DiceInventory(Run.StartNew());
            var flow = new RunFlow(inv);
            flow.Begin(1);
            for (int i = 0; i < 3; i++) { flow.TryEnterNextNode(out _); flow.TryCompleteNode(NodeOutcome.Cleared); }

            // 상점에서는 패배할 수 없다
            while (Run.Current.CurrentNode.type != NodeType.Shop) { flow.TryEnterNextNode(out _); flow.TryCompleteNode(NodeOutcome.Cleared); }
            flow.TryEnterNextNode(out _);
            Check("상점에서 Failed 보고 → 거부, InNode 유지",
                !flow.TryCompleteNode(NodeOutcome.Failed) && flow.Phase == RunPhase.InNode);
            flow.TryCompleteNode(NodeOutcome.Cleared);
            while (!Run.Current.CurrentNode.IsBattle) { flow.TryEnterNextNode(out _); flow.TryCompleteNode(NodeOutcome.Cleared); }

            int best = SaveManager.Meta.bestScore;
            int score = Run.Current.Score;
            flow.TryEnterNextNode(out _);
            _runEnded = false;
            Check("패배 → GameOver, 런 저장 삭제, RunEnded(게임 오버)",
                flow.TryCompleteNode(NodeOutcome.Failed) && flow.Phase == RunPhase.GameOver
                && !SaveManager.HasRunSave && _runEnded && !_runCompleted);
            Check($"최고 점수 = max(이전 {best}, 이번 {score})", SaveManager.Meta.bestScore == Mathf.Max(best, score));

            inv.Dispose();
        }

        // ---------------- 도우미 ----------------

        // 이번 루프 끝까지 진행하고, 마지막 보스 + 다음 루프 맵을 문자열로
        private static string PlayLoop(RunFlow flow)
        {
            string boss = "";
            int loop = Run.Current.Loop;
            while (Run.Current.Loop == loop && flow.Phase == RunPhase.Map)
            {
                flow.TryEnterNextNode(out var enc);
                if (enc.Type == NodeType.Boss) boss = enc.MonsterId;
                flow.TryCompleteNode(NodeOutcome.Cleared);
            }
            return $"boss={boss} next=[{string.Join(",", Run.Current.Nodes)}]";
        }

        private static void ClearUntilLoopEnds(RunFlow flow)
        {
            int loop = Run.Current.Loop;
            while (Run.Current.Loop == loop && flow.Phase == RunPhase.Map)
            {
                flow.TryEnterNextNode(out _);
                flow.TryCompleteNode(NodeOutcome.Cleared);
            }
        }

        private static int Count(RunState run, NodeType type) => run.Nodes.Count(n => n.type == type);

        private void Check(string label, bool ok)
        {
            if (ok) { _pass++; Utils.Log($"[RunFlowTest][OK] {label}"); }
            else { _fail++; Utils.LogError($"[RunFlowTest][FAIL] {label}"); }
        }
    }
}
