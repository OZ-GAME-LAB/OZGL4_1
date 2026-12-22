#if UNITY_EDITOR
using System.Text;
using Core;
using Data;
using DiceHero.GameSystem.DebugTools;
using DiceHero.GameSystem.Flow;
using DiceHero.GameSystem.Run;
using UnityEditor;
using UnityEngine;

namespace AI.TestEditors
{
    /// <summary>현재 게임 흐름으로 엔드리스에 진입하고 생성된 맵을 확인하는 에디터 전용 메뉴.</summary>
    public static class EndlessMapTestMenu
    {
        [MenuItem("Tools/AI 테스트/4루프 엔드리스로 이동")]
        private static void EnterLoopFour()
        {
            GameFlowCoordinator coordinator = FindCoordinator();
            if (coordinator == null) return;
            if (Data.Run.Current.Loop >= 4)
            {
                Utils.LogWarning("[엔드리스 테스트] 이미 4루프 이상입니다. 새 맵은 F1의 다음 루프까지로 생성하세요.");
                PrintMap();
                return;
            }
            if (GameData.Config.endingLoop != 3)
            {
                Utils.LogWarning("[엔드리스 테스트] 이번 테스트는 Config의 EndingLoop가 3인 설정을 사용합니다.");
                return;
            }
            using (var cheats = new DebugCheats(coordinator))
            {
                if (coordinator.RunFlow.Phase != RunPhase.Ending)
                {
                    CheatResult result = cheats.SkipToEnding();
                    if (!result.Ok)
                    {
                        Utils.LogWarning($"[엔드리스 테스트] {result.Message}");
                        return;
                    }
                }
                if (!coordinator.ChooseEndless(true))
                {
                    Utils.LogWarning("[엔드리스 테스트] 엔드리스 전환 실패. 엔딩 선택 대기 상태인지 확인하세요.");
                    return;
                }
            }
            PrintMap();
        }

        [MenuItem("Tools/AI 테스트/현재 루프 맵 확인")]
        private static void PrintMap()
        {
            if (FindCoordinator() == null) return;
            RunState run = Data.Run.Current;
            int normal = 0, mid = 0, shop = 0, boss = 0;
            var order = new StringBuilder();
            for (int i = 0; i < run.NodeCount; i++)
            {
                NodeType type = run.Nodes[i].type;
                string name;
                switch (type)
                {
                    case NodeType.MidBoss: mid++; name = "중간보스"; break;
                    case NodeType.Shop: shop++; name = "상점"; break;
                    case NodeType.Boss: boss++; name = "최종보스"; break;
                    default: normal++; name = "일반"; break;
                }
                if (i > 0) order.Append(" → ");
                order.Append(i + 1).Append(':').Append(name);
            }
            bool lastBoss = run.NodeCount > 0 && run.Nodes[run.NodeCount - 1].type == NodeType.Boss;
            Utils.Log($"<color=#67D5FF>[맵 확인] {run.Loop}루프 · 엔드리스 {run.IsEndless} · 총 {run.NodeCount}개 · 일반 {normal} / 중간보스 {mid} / 상점 {shop} / 최종보스 {boss} · 마지막 보스 {lastBoss}</color>");
            Utils.Log($"<color=#8DE5A1>[노드 배치] {order}</color>");
            if (run.Loop >= 4 && (run.NodeCount != 10 || mid < 1 || mid > 3 || shop < 1 || shop > 2 || boss != 1 || !lastBoss))
                Utils.LogWarning("[맵 확인] 4루프 이후 맵이 요청한 범위와 다릅니다. 적용한 RunConfig와 RunMapGenerator를 확인하세요.");
        }

        private static GameFlowCoordinator FindCoordinator()
        {
            if (!Application.isPlaying)
            {
                Utils.LogWarning("[엔드리스 테스트] 03_RJH 씬을 플레이한 뒤 실행하세요.");
                return null;
            }
            GameFlowCoordinator coordinator = Object.FindFirstObjectByType<GameFlowCoordinator>();
            if (coordinator == null || coordinator.RunFlow == null || !Data.Run.HasRun)
            {
                Utils.LogWarning("[엔드리스 테스트] 실행 중인 GameFlow와 런이 필요합니다.");
                return null;
            }
            return coordinator;
        }
    }
}
#endif