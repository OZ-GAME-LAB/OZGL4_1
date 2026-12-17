using Core;
using UnityEngine;

namespace Data.Test
{
    /// <summary>
    /// RunState 확인용. 빈 오브젝트에 붙이고 Play. 각 줄이 [OK]로 나오면 통과.
    /// 확인 후 지워도 된다.
    /// </summary>
    public class RunStateTest : MonoBehaviour
    {
        private int _pass, _fail;

        private void Start()
        {
            var run = Run.StartNew();
            int changed = 0;
            run.OnChanged += () => changed++;

            // 시작값 (Config)
            Check("시작 HP 100/100", run.Hp == 100 && run.MaxHp == 100);
            Check("시작 공격력 0, 카운터 1", run.Atk == 0 && run.CounterCount == 1);
            Check("시작 슬롯 3, 주사위 2개", run.SlotCount == 3 && run.DiceCount == 2);
            Check("1루프 시작 목표 숫자 11", run.TargetNumber == 11);

            // 체력
            run.TakeDamage(30);
            Check("데미지 30 → 70", run.Hp == 70);
            run.Heal(50);
            Check("힐 50 → 최대 100에서 멈춤", run.Hp == 100);
            run.TakeDamage(27);
            run.AddMaxHp(10);
            Check("73/100에서 최대 HP +10 → 73/110 (현재 HP는 그대로)", run.Hp == 73 && run.MaxHp == 110);

            // 골드
            run.AddGold(5);
            run.AddGold(-3);
            run.AddGold(-10);
            Check("골드 5 - 3 - 10 → 0 (음수 안 됨)", run.Gold == 0);
            run.AddGold(20);
            Check("골드 20으로 30짜리 구매 실패", !run.TrySpendGold(30) && run.Gold == 20);
            Check("골드 20으로 15짜리 구매 → 5", run.TrySpendGold(15) && run.Gold == 5);

            // 카운터, 슬롯 최대치
            run.AddCounter(); run.AddCounter();
            Check("카운터 3에서 더 못 늘림", run.CounterCount == 3 && !run.AddCounter());
            run.AddSlot(); run.AddSlot();
            Check("슬롯 5에서 더 못 늘림", run.SlotCount == 5 && !run.AddSlot());

            // 인벤토리
            Check("주사위 추가 DICE_EVEN", run.TryAddDice("DICE_EVEN"));
            run.TryAddDice("DICE_ODD"); run.TryAddDice("DICE_666");
            Check("슬롯 5칸 꽉 차면 추가 실패", run.IsInventoryFull && !run.TryAddDice("DICE_GIANT"));
            Check("주사위 교체 0번 → DICE_GIANT", run.TryReplaceDice(0, "DICE_GIANT") && run.GetDiceId(0) == "DICE_GIANT");
            Check("버리기 1번 → 그 칸만 빈칸 (칸 번호 유지)",
                run.TryRemoveDice(1) && run.IsSlotEmpty(1) && run.GetDiceId(2) == "DICE_EVEN" && run.DiceCount == 4);
            Check("빈칸에 추가 → 1번 칸에 들어감", run.TryAddDice("DICE_ODD", out int added) && added == 1);
            for (int i = 0; i < run.SlotCount; i++) run.TryRemoveDice(i);
            Check("버리기: 최소 1개는 남음", run.DiceCount == 1);

            // 콤보
            Check("블랙잭 1회 → 2배", Mathf.Approximately(run.OnBlackjack(), 2f));
            Check("블랙잭 2회 → 2.25배", Mathf.Approximately(run.OnBlackjack(), 2.25f));
            for (int i = 0; i < 10; i++) run.OnBlackjack();
            Check("콤보가 쌓여도 최대 3배", Mathf.Approximately(run.ComboMultiplier, 3f));
            run.ResetCombo();
            Check("콤보 초기화 → 0", run.Combo == 0);

            // 진행
            run.ClearNode(); run.ClearNode();
            Check("노드 2개 클리어 → 점수 2", run.Score == 2 && run.NodeIndex == 2);
            run.EnterPhase(LoopPhase.MidBoss);
            Check("중간 보스 → 목표 숫자 16", run.TargetNumber == 16);
            run.EnterPhase(LoopPhase.Start);
            Check("단계는 뒤로 안 감", run.Phase == LoopPhase.MidBoss);
            run.EnterPhase(LoopPhase.Boss);
            Check("최종 보스 → 목표 숫자 21", run.TargetNumber == 21);
            run.MarkBossUsed("BOSS_ABADDON");
            run.NextLoop();
            Check("2루프 시작 → 노드 0, 목표 숫자 21", run.Loop == 2 && run.NodeIndex == 0 && run.TargetNumber == 21);
            Check("다음 루프 → HP 83/110에서 110/110으로 회복", run.Hp == 110 && run.MaxHp == 110);
            Check("등장한 보스 기록 유지", run.IsBossUsed("BOSS_ABADDON"));

            // 사망
            run.TakeDamage(9999);
            Check("HP 0 → IsDead", run.IsDead && run.Hp == 0);

            // JSON 저장 / 불러오기 (세이브 대비)
            string json = JsonUtility.ToJson(run);
            var loaded = JsonUtility.FromJson<RunState>(json);
            Check("JSON 저장 후 불러오기", loaded.Loop == 2 && loaded.Score == run.Score && loaded.DiceCount == run.DiceCount);

            Check("값이 바뀔 때 OnChanged 호출", changed > 0);

            Utils.Log($"[RunTest] 최종 상태: {run}");
            Utils.Log($"[RunTest] JSON: {json}");

            TestNodes();
            TestRecords();

            if (_fail == 0) Utils.Log($"[RunTest] 전체 통과 ({_pass}개)");
            else Utils.LogError($"[RunTest] 실패 {_fail}개 / 통과 {_pass}개");

            Run.End();
        }

        // 노드 목록, 진행, 단계 자동 변경 (노드 생성 로직이 만든다고 가정한 임시 맵)
        private void TestNodes()
        {
            var run = RunState.CreateNew();
            run.SetNodes(new[]
            {
                new NodeData(NodeType.Battle, "MON_SLIME"),
                new NodeData(NodeType.Battle, "MON_GOBLIN"),
                new NodeData(NodeType.Shop),
                new NodeData(NodeType.MidBoss, "MON_MID_OGRE"),
                new NodeData(NodeType.Battle),
                new NodeData(NodeType.Boss, "BOSS_ABADDON"),
            });

            Check("[노드] 6개 설정, 첫 노드 전투, 목표 숫자 11",
                run.NodeCount == 6 && run.CurrentNode.type == NodeType.Battle && run.TargetNumber == 11);

            run.ClearNode(); run.ClearNode();
            Check("[노드] 2개 클리어 → 상점, 점수 2", run.CurrentNode.type == NodeType.Shop && run.Score == 2);
            Check("[노드] 중간 보스 전 → 주사위 2개 단계", !run.IsAfterMidBoss);

            run.ClearNode();
            Check("[노드] 중간 보스 도착 → 단계 자동 변경, 목표 숫자 16",
                run.CurrentNode.type == NodeType.MidBoss && run.Phase == LoopPhase.MidBoss && run.TargetNumber == 16);
            Check("[노드] 중간 보스 이후 → 주사위 3개 단계", run.IsAfterMidBoss);

            run.SetNodeMonster(4, "MON_BAT");
            Check("[노드] 진입 전에 몬스터 지정", run.Nodes[4].monsterId == "MON_BAT");

            run.ClearNode(); run.ClearNode();
            Check("[노드] 보스 도착 → 목표 숫자 21", run.CurrentNode.type == NodeType.Boss && run.TargetNumber == 21);

            run.ClearNode();
            Check("[노드] 보스 클리어 → 루프 끝, 점수 6", run.IsLoopFinished && run.CurrentNode == null && run.Score == 6);

            Check("[노드] 보상 확률 변환 (전투→Normal, 보스→Boss)",
                NodeType.Battle.ToDropSource() == DropSource.Normal && NodeType.Boss.ToDropSource() == DropSource.Boss);
            Check("[노드] 몬스터 구분 변환 (중간 보스→MidBoss)", NodeType.MidBoss.ToMonsterTier() == MonsterTier.MidBoss);

            var loaded = JsonUtility.FromJson<RunState>(JsonUtility.ToJson(run));
            Check("[노드] JSON 저장 후 노드 목록 유지",
                loaded.NodeCount == 6 && loaded.Nodes[3].type == NodeType.MidBoss && loaded.Nodes[4].monsterId == "MON_BAT");

            run.NextLoop();
            Check("[노드] 다음 루프 → 노드 목록 비움, 노드 0", run.NodeCount == 0 && run.NodeIndex == 0 && run.Loop == 2);
            Check("[노드] 2루프부터는 처음부터 주사위 3개 단계", run.Phase == LoopPhase.Start && run.IsAfterMidBoss);

            Utils.Log($"[RunTest] 노드 테스트 후 상태: {run}");
        }

        // 게임 오버 화면용 기록: 최고 콤보, 얻은 주사위, 플레이 시간
        private void TestRecords()
        {
            var run = RunState.CreateNew();
            Check("[기록] 새 런 → 최고 콤보 0, 얻은 주사위 없음 (시작 주사위 제외)",
                run.MaxCombo == 0 && run.ObtainedDiceIds.Count == 0 && run.DiceCount == 2);

            // 최고 콤보: 끊겨도 남는다
            run.OnBlackjack(); run.OnBlackjack(); run.OnBlackjack();
            run.ResetCombo();
            run.OnBlackjack();
            Check("[기록] 3콤보 → 끊김 → 1콤보: 지금 1, 최고 3", run.Combo == 1 && run.MaxCombo == 3);
            run.SetComboFromBattle(5);
            run.SetComboFromBattle(0);
            Check("[기록] 전투 판정 콤보 5 → 0: 최고 5", run.Combo == 0 && run.MaxCombo == 5);

            // 얻은 주사위: 얻은 순서, 교체·버리기 후에도 남음
            run.TryAddDice("DICE_EVEN");                      // 3칸 꽉 참
            bool fullFail = !run.TryAddDice("DICE_ODD");      // 실패는 기록 안 함
            run.TryReplaceDice(0, "DICE_GIANT");              // 교체로 얻은 것도 기록
            run.TryRemoveDice(2);                             // 버려도 목록에서 안 빠짐
            Check("[기록] 추가 → 실패 → 교체 → 버리기: [DICE_EVEN, DICE_GIANT]",
                fullFail && string.Join(",", run.ObtainedDiceIds) == "DICE_EVEN,DICE_GIANT");
            run.TryAddDice("DICE_EVEN");
            Check("[기록] 같은 주사위를 또 얻으면 또 기록", run.ObtainedDiceIds.Count == 3 && run.ObtainedDiceIds[2] == "DICE_EVEN");

            // 플레이 시간: 멈춘 상태에서는 그대로, 시계를 켜면 이어서
            run.AddPlayTimeForTest(65);
            Check("[기록] 시계를 안 켠 런 → 65초 그대로, \"01:05\"",
                run.PlaySeconds == 65 && RunResult.FormatTime(run.PlaySeconds) == "01:05");
            run.ResumeClock();
            Check("[기록] 시계 켜면 65초부터 늘어남", run.PlaySeconds >= 65);
            run.StopClock();
            double stopped = run.PlaySeconds;
            Check("[기록] 멈추면 더 늘지 않음", run.PlaySeconds == stopped && stopped >= 65);
            Check("[기록] 1시간 넘으면 \"1:02:03\"", RunResult.FormatTime(3723.9) == "1:02:03");

            // JSON 저장 / 불러오기
            var loaded = JsonUtility.FromJson<RunState>(JsonUtility.ToJson(run));
            Check("[기록] JSON 저장 후 최고 콤보·얻은 주사위·시간 유지",
                loaded.MaxCombo == 5 && loaded.ObtainedDiceIds.Count == 3 && System.Math.Abs(loaded.PlaySeconds - stopped) < 0.001);

            // 기록이 없던 예전 저장 → 0 / 빈 목록, 최고 콤보는 지금 콤보 이상
            string old = JsonUtility.ToJson(run);
            old = System.Text.RegularExpressions.Regex.Replace(old, ",\"(maxCombo|playSeconds|obtainedDiceIds)\":(\\[[^\\]]*\\]|[^,}]+)", "");
            old = old.Replace("\"combo\":0", "\"combo\":2");
            var legacy = JsonUtility.FromJson<RunState>(old);
            Check("[기록] 예전 저장 → 시간 0, 얻은 주사위 없음, 최고 콤보 = 지금 콤보(2), 검사 통과",
                legacy.PlaySeconds == 0 && legacy.ObtainedDiceIds.Count == 0 && legacy.MaxCombo == 2 && legacy.Validate(out _));

            // 결과
            var result = RunResult.From(run, 4);
            Check("[기록] 결과: 점수 0 < 이전 최고 4 → NEW! 아님, 패배 아님(HP 남음)",
                result.PreviousBest == 4 && !result.IsNewRecord && result.Completed && result.MaxCombo == 5);
            run.TakeDamage(9999);
            Check("[기록] HP 0 → 결과는 패배", !RunResult.From(run, 0).Completed);
        }

        private void Check(string label, bool ok)
        {
            if (ok) { _pass++; Utils.Log($"[RunTest][OK] {label}"); }
            else { _fail++; Utils.LogError($"[RunTest][FAIL] {label}"); }
        }
    }
}
