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
            Check("73/100에서 최대 HP +10 → 83/110", run.Hp == 83 && run.MaxHp == 110);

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
            Check("주사위 교체 0번 → DICE_GIANT", run.TryReplaceDice(0, "DICE_GIANT") && run.DiceIds[0] == "DICE_GIANT");
            while (run.TryRemoveDice(0)) { }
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
            if (_fail == 0) Utils.Log($"[RunTest] 전체 통과 ({_pass}개)");
            else Utils.LogError($"[RunTest] 실패 {_fail}개 / 통과 {_pass}개");

            Run.End();
        }

        private void Check(string label, bool ok)
        {
            if (ok) { _pass++; Utils.Log($"[RunTest][OK] {label}"); }
            else { _fail++; Utils.LogError($"[RunTest][FAIL] {label}"); }
        }
    }
}
