using System.Collections.Generic;
using System.Linq;
using Core;
using UnityEngine;

namespace Data.Test
{
    /// <summary>
    /// 적 주사위 정하기(EnemyDiceGenerator) 확인용. 빈 오브젝트에 붙이고 Play. 각 줄이 [OK]로 나오면 통과.
    /// 런 진행과 이어 하기 쪽은 RunFlowTest에서 확인한다. 확인 후 지워도 된다.
    /// </summary>
    public class EnemyDiceGeneratorTest : MonoBehaviour
    {
        [SerializeField] private int generateTimes = 500;

        private int _pass, _fail;

        private void Start()
        {
            TestRepair();
            TestGenerate();
            TestGetOrCreate();
            TestSaveRoundTrip();

            if (_fail == 0) Utils.Log($"[EnemyDiceTest] 전체 통과 ({_pass}개)");
            else Utils.LogError($"[EnemyDiceTest] 실패 {_fail}개 / 통과 {_pass}개");
        }

        // ① 마이너스 보정
        private void TestRepair()
        {
            var allMinus = new List<string> { "DICE_MINUS", "DICE_MINUS", "DICE_MINUS" };
            Check("전부 마이너스 → 첫 번째만 일반 주사위로",
                EnemyDiceGenerator.RepairAllNegative(allMinus)
                && allMinus.SequenceEqual(new[] { EnemyDiceGenerator.FallbackDiceId, "DICE_MINUS", "DICE_MINUS" }));

            var mixed = new List<string> { "DICE_MINUS", "DICE_GAMBLE" };   // 복불복은 6, 7이 있음
            Check("양수 눈이 하나라도 있으면 그대로",
                !EnemyDiceGenerator.RepairAllNegative(mixed) && mixed.SequenceEqual(new[] { "DICE_MINUS", "DICE_GAMBLE" }));

            var unknown = new List<string> { "DICE_MINUS", "NO_SUCH_DICE" };
            Check("없는 ID가 섞여 있으면 건드리지 않음", !EnemyDiceGenerator.RepairAllNegative(unknown) && unknown[0] == "DICE_MINUS");

            Check("빈 목록 / null → 그대로",
                !EnemyDiceGenerator.RepairAllNegative(new List<string>()) && !EnemyDiceGenerator.RepairAllNegative(null));
        }

        // ② 새로 뽑기: 개수, 적이 쓸 수 있는 주사위, 고정 주사위
        private void TestGenerate()
        {
            MonsterData normal = GameData.GetMonsters(MonsterTier.Normal).FirstOrDefault(m => m.diceIds == null || m.diceIds.Length == 0);
            EnemyDiceRateData rate = GameData.GetEnemyDiceRate(MonsterTier.Normal);
            if (normal == null || rate == null)
            {
                Check("확률로 뽑는 일반 몬스터와 EnemyDiceRate 행이 있음", false);
                return;
            }

            bool countOk = true, usableOk = true, noAllMinus = true;
            for (int n = 0; n < generateTimes; n++)
            {
                bool after = n % 2 == 1;
                List<string> ids = EnemyDiceGenerator.Generate(normal, after);
                if (ids.Count != (after ? rate.diceCountAfterMidBoss : rate.diceCount)) countOk = false;
                foreach (string id in ids)
                {
                    DiceData d = GameData.Dice.Get(id);
                    if (d == null || !d.enabled || d.usableBy == UsableBy.Player) usableOk = false;
                }
                if (ids.All(id => GameData.Dice.Get(id)?.faces.All(f => f < 0) == true)) noAllMinus = false;
            }
            Check($"{normal.name}: 중간 보스 전 {rate.diceCount}개 / 후 {rate.diceCountAfterMidBoss}개 ({generateTimes}회)", countOk);
            Check("뽑힌 주사위는 모두 적이 쓸 수 있는 주사위", usableOk);
            Check("전부 마이너스인 구성이 한 번도 안 나옴 (보정 적용)", noAllMinus);

            // 시트에 고정 주사위를 넣은 몬스터도 마이너스 주사위 보유 제한을 적용한다.
            var fixedMinus = new MonsterData
            {
                id = "TEST_FIXED", name = "테스트", tier = MonsterTier.Normal, hp = 10, enabled = true,
                diceIds = new[] { "DICE_MINUS", "DICE_MINUS" },
            };
            Check("고정 주사위 2개면 마이너스 제외",
                EnemyDiceGenerator.Generate(fixedMinus, false).SequenceEqual(new[] { EnemyDiceGenerator.FallbackDiceId, EnemyDiceGenerator.FallbackDiceId }));

            Check("몬스터 없음 → 빈 목록", EnemyDiceGenerator.Generate(null, false).Count == 0);
        }

        // ③ 노드에 저장: 한 번 정하면 그대로, 상점·보스 진입 전은 빈 목록
        private void TestGetOrCreate()
        {
            MonsterData normal = GameData.GetMonsters(MonsterTier.Normal).First();
            var run = RunState.CreateNew();
            run.SetNodes(new[]
            {
                new NodeData(NodeType.Battle, normal.id),
                new NodeData(NodeType.Shop),
                new NodeData(NodeType.Boss),   // 진입 전이라 몬스터 없음
            });

            var first = EnemyDiceGenerator.GetOrCreate(run).ToList();
            bool same = true;
            for (int i = 0; i < 20; i++)
                if (!EnemyDiceGenerator.GetOrCreate(run).SequenceEqual(first)) same = false;
            Check($"전투 노드: 처음 부를 때 정해서 노드에 저장 [{string.Join(",", first)}]",
                first.Count > 0 && run.CurrentNode.enemyDiceIds.SequenceEqual(first));
            Check("여러 번 불러도 같은 목록 (20회)", same);

            run.ClearNode();
            Check("상점 노드 → 빈 목록, 저장 안 함", EnemyDiceGenerator.GetOrCreate(run).Count == 0 && !run.CurrentNode.HasEnemyDice);

            run.ClearNode();
            Check("몬스터가 아직 없는 보스 노드 → 빈 목록", EnemyDiceGenerator.GetOrCreate(run).Count == 0);

            Check("런 없음 → 빈 목록", EnemyDiceGenerator.GetOrCreate(null).Count == 0);

            // 노드 목록을 다시 넣어도(SetNodes 복사) 주사위가 따라감
            var copy = RunState.CreateNew();
            copy.SetNodes(run.Nodes);
            Check("SetNodes로 복사해도 적 주사위 유지, 원본과 다른 리스트",
                copy.Nodes[0].enemyDiceIds.SequenceEqual(first) && copy.Nodes[0].enemyDiceIds != run.Nodes[0].enemyDiceIds);
        }

        // ④ 저장 형식 (JsonUtility) 왕복 + 없는 주사위 검사 + 예전 저장 파일
        private void TestSaveRoundTrip()
        {
            MonsterData normal = GameData.GetMonsters(MonsterTier.Normal).First();
            var run = RunState.CreateNew();
            run.SetNodes(new[] { new NodeData(NodeType.Battle, normal.id) });
            var dice = EnemyDiceGenerator.GetOrCreate(run).ToList();

            var loaded = JsonUtility.FromJson<RunState>(JsonUtility.ToJson(run));
            Check("JSON으로 저장 → 불러오기 후 같은 적 주사위",
                loaded.CurrentNode.enemyDiceIds.SequenceEqual(dice) && loaded.Validate(out _));

            loaded.SetNodeEnemyDice(0, new[] { "NO_SUCH_DICE" });
            Check("시트에서 없어진 적 주사위가 저장돼 있으면 Validate 실패",
                !loaded.Validate(out string reason) && reason.Contains("NO_SUCH_DICE"));

            // 적 주사위 필드가 생기기 전 저장 파일: 빈 목록으로 읽히고, 들어갈 때 새로 정함
            string oldJson = JsonUtility.ToJson(run).Replace("\"enemyDiceIds\":", "\"oldField\":");
            var old = JsonUtility.FromJson<RunState>(oldJson);
            Check("예전 저장 파일 → 적 주사위 빈 목록, Validate 통과, 부르면 새로 정함",
                old.CurrentNode != null && !old.CurrentNode.HasEnemyDice && old.Validate(out _)
                && EnemyDiceGenerator.GetOrCreate(old).Count > 0);
        }

        private void Check(string label, bool ok)
        {
            if (ok) { _pass++; Utils.Log($"[EnemyDiceTest][OK] {label}"); }
            else { _fail++; Utils.LogError($"[EnemyDiceTest][FAIL] {label}"); }
        }
    }
}
