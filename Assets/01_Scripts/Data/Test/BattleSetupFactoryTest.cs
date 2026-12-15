using System.Linq;
using System.Reflection;
using Core;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;
using DiceHero.GameSystem.Run;
using UnityEngine;

namespace Data.Test
{
    /// <summary>
    /// BattleSetupFactory(노드 정보 → 전투 설정) 확인용.
    /// 빈 오브젝트에 붙이고 Play. 각 줄이 [OK]로 나오면 통과. 저장 파일은 건드리지 않는다. 확인 후 지워도 된다.
    /// (상점 / 없는 주사위 / 없는 몬스터 ID 검사에서 나오는 오류 로그 4줄은 정상)
    /// </summary>
    public class BattleSetupFactoryTest : MonoBehaviour
    {
        private int _pass, _fail;
        private bool _battleEnded;

        private void Start()
        {
            var run = Run.StartNew();
            var inv = new DiceInventory(run);
            SystemEventBus.Subscribe<BattleEndedEvent>(OnBattleEnded);
            try
            {
                TestNormal(run, inv);
                TestBossDebuff(inv);
                TestReplaceable(inv);
                TestInvalid(inv);
                TestLoopScaling(inv);
                TestFullBattle(run, inv);
            }
            finally
            {
                SystemEventBus.Unsubscribe<BattleEndedEvent>(OnBattleEnded);
                inv.Dispose();
                Run.End();
            }

            if (_fail == 0) Utils.Log($"[BattleSetupFactoryTest] 전체 통과 ({_pass}개)");
            else Utils.LogError($"[BattleSetupFactoryTest] 실패 {_fail}개 / 통과 {_pass}개");
        }

        private void OnBattleEnded(in BattleEndedEvent e) => _battleEnded = true;

        private static NodeEncounter Battle(NodeType type, string monsterId, int target, bool afterMidBoss, int loop = 1)
            => new NodeEncounter(type, loop, 0, target, 0, afterMidBoss, monsterId, type.ToDropSource());

        private void TestNormal(RunState run, DiceInventory inv)
        {
            var factory = new BattleSetupFactory(inv);
            var slime = GameData.GetMonster("MON_SLIME");
            var setup = factory.Create(Battle(NodeType.Battle, "MON_SLIME", 11, false));

            Check("일반 몬스터: HP·공격력은 Monster 탭, 목표 숫자는 노드 값",
                setup != null && setup.Enemy.MaxHp == slime.hp && setup.Enemy.Attack == slime.atk && setup.TargetNumber == 11);
            Check("플레이어·인벤토리·난수·AI가 모두 채워짐",
                setup != null && setup.Player == run && setup.Inventory == inv && setup.PlayerRng != null
                && setup.Enemy.Rng != null && setup.Enemy.Brain != null);
            Check("콤보 배율이 Config와 같음 (2배 → 2.25배, 최대 3배)",
                setup != null && setup.Rules.PlayerBlackjackPercent(1) == Percent(GameData.Config.comboBase)
                && setup.Rules.PlayerBlackjackPercent(2) == Percent(GameData.Config.comboBase + GameData.Config.comboStep)
                && setup.Rules.PlayerBlackjackPercent(99) == Percent(GameData.Config.comboMax));
            Check("일반 몬스터는 디버프 없음", setup != null && !setup.PlayerCounterBanned && setup.PlayerAttackPenalty == 0);
        }

        private void TestBossDebuff(DiceInventory inv)
        {
            var factory = new BattleSetupFactory(inv);

            var abaddon = factory.Create(Battle(NodeType.Boss, "BOSS_ABADDON", 21, true));
            Check("아바돈 → 카운터 금지", abaddon != null && abaddon.PlayerCounterBanned);

            var mammon = factory.Create(Battle(NodeType.Boss, "BOSS_MAMMON", 21, true));
            Check("마몬 → 공격력 감소 (BossDebuff 탭 Param)",
                mammon != null && mammon.PlayerAttackPenalty == Mathf.RoundToInt(GameData.GetBossDebuff("BOSS_MAMMON").param)
                && !mammon.PlayerCounterBanned);
        }

        private void TestReplaceable(DiceInventory inv)
        {
            var brain = new TempEnemyBrain();
            var factory = new BattleSetupFactory(inv)
            {
                PickEnemyDice = _ => new[] { "DICE_GIANT", "DICE_NORMAL", "DICE_666" },
                CreateBrain = _ => brain,
            };
            var setup = factory.Create(Battle(NodeType.Battle, "MON_SLIME", 11, false));
            Check("주사위 뽑기를 교체하면 그 주사위를 씀",
                setup != null && setup.Enemy.SlotCount == 3
                && setup.Enemy.Slots.Select(s => s.Definition.Id).SequenceEqual(new[] { "DICE_GIANT", "DICE_NORMAL", "DICE_666" }));
            Check("AI를 교체하면 그 AI를 씀", setup != null && setup.Enemy.Brain == brain);
        }

        private void TestInvalid(DiceInventory inv)
        {
            var factory = new BattleSetupFactory(inv);
            Check("상점 노드 → null",
                factory.Create(new NodeEncounter(NodeType.Shop, 1, 0, 0, 0, false, "", DropSource.Normal)) == null);

            factory.PickEnemyDice = _ => new[] { "DICE_XXX" };
            Check("없는 주사위 ID → null", factory.Create(Battle(NodeType.Battle, "MON_SLIME", 11, false)) == null);
        }

        // 시트 값과 상관없이 확인하려고 데이터 사본에 테스트용 값을 넣는다. 끝나면 원래 데이터로 되돌린다.
        private void TestLoopScaling(DiceInventory inv)
        {
            var slime = GameData.GetMonster("MON_SLIME");
            int hp = slime.hp, atk = slime.atk;

            var field = typeof(GameData).GetField("_db", BindingFlags.NonPublic | BindingFlags.Static);
            var original = (GameDatabase)field.GetValue(null);
            var copy = Instantiate(original);
            copy.config = Instantiate(original.config);
            GameData.Init(copy);
            try
            {
                var factory = new BattleSetupFactory(inv);
                copy.config.loopHpStep = 0.5f;
                copy.config.loopAtkStepNormal = 2;
                copy.config.loopAtkStepMidBoss = 4;
                copy.config.loopAtkStepBoss = 6;

                var e = Slime(factory, 1);
                Check("1루프 → 기본 스탯", e != null && e.MaxHp == hp && e.Attack == atk);
                e = Slime(factory, 2);
                Check("2루프 → HP 1.5배, 공격력 +2", e != null && e.MaxHp == Half(hp * 3) && e.Attack == atk + 2);
                e = Slime(factory, 10);
                Check("10루프(엔드리스) → HP 5.5배, 공격력 +18", e != null && e.MaxHp == Half(hp * 11) && e.Attack == atk + 18);

                var ogre = GameData.GetMonster("MON_MID_OGRE");
                var boss = GameData.GetMonster("BOSS_ABADDON");
                var ogre3 = factory.Create(Battle(NodeType.MidBoss, "MON_MID_OGRE", 21, true, 3))?.Enemy;
                var boss3 = factory.Create(Battle(NodeType.Boss, "BOSS_ABADDON", 21, true, 3))?.Enemy;
                Check("3루프 공격력: 중간 보스 +8, 최종 보스 +12 (등급별로 다름)",
                    ogre3 != null && boss3 != null && ogre3.Attack == ogre.atk + 8 && boss3.Attack == boss.atk + 12);

                // EnemyStats(데이터 쪽 계산)와 전투 설정 값이 같은지: 일반 / 중간 보스 / 보스 × 1~3루프
                bool same = true;
                foreach (var (type, id) in new[] { (NodeType.Battle, "MON_SLIME"), (NodeType.MidBoss, "MON_MID_OGRE"), (NodeType.Boss, "BOSS_ABADDON") })
                    for (int loop = 1; loop <= 3; loop++)
                    {
                        var en = factory.Create(Battle(type, id, 21, true, loop))?.Enemy;
                        var m = GameData.GetMonster(id);
                        if (en == null || en.MaxHp != EnemyStats.Hp(m, loop) || en.Attack != EnemyStats.Atk(m, loop)) same = false;
                    }
                Check("EnemyStats 값 = 전투 설정 값 (일반·중간 보스·보스, 1~3루프)", same);
                Check("몬스터 ID로 불러도 같은 값",
                    EnemyStats.Hp("MON_MID_OGRE", 3) == EnemyStats.Hp(ogre, 3) && EnemyStats.Atk("MON_MID_OGRE", 3) == EnemyStats.Atk(ogre, 3)
                    && EnemyStats.Atk(" MON_MID_OGRE ", 3) == ogre.atk + 8);

                copy.config.loopHpStep = 0f;
                copy.config.loopAtkStepNormal = 0;
                e = Slime(factory, 10);
                Check("둘 다 0이면 10루프도 기본 스탯", e != null && e.MaxHp == hp && e.Attack == atk);
                Check("원본 몬스터 데이터는 그대로", slime.hp == hp && slime.atk == atk);

                copy.config.loopHpStep = 0.5f;
                copy.config.loopAtkStepNormal = 2;
                Check("루프 0 이하 → 1루프로 봄",
                    EnemyStats.Hp(slime, 0) == hp && EnemyStats.Atk(slime, -3) == atk);
                Check("몬스터 없음 / 없는 ID → 0 (없는 ID는 오류 로그 1줄)",
                    EnemyStats.Hp((MonsterData)null, 2) == 0 && EnemyStats.Atk("", 2) == 0 && EnemyStats.Hp("MON_XXX", 2) == 0);
            }
            finally
            {
                GameData.Init(original);
                Destroy(copy.config);
                Destroy(copy);
            }

            static int Half(int value) => (value + 1) / 2;   // 0.5는 올림
            static EnemyBattleData Slime(BattleSetupFactory f, int loop)
                => f.Create(Battle(NodeType.Battle, "MON_SLIME", 11, true, loop))?.Enemy;
        }

        // 만든 설정으로 실제 전투를 끝까지 진행
        private void TestFullBattle(RunState run, DiceInventory inv)
        {
            run.AddAtk(50);   // 몇 턴 안에 끝나게
            var factory = new BattleSetupFactory(inv, seed: 7);
            var battle = new BattleFlow { AutoAdvancePresentation = true };

            _battleEnded = false;
            Check("전투 시작", battle.Begin(factory.Create(Battle(NodeType.Battle, "MON_SLIME", 11, false))));

            for (int turn = 0; turn < 100 && battle.IsActive; turn++)
            {
                battle.TryPlayerRoll(0, 0, out _);
                battle.TryPlayerStop(out _);
                battle.TryChooseAction(BattleAction.Attack, out _);
            }
            Check($"전투가 끝까지 진행됨 ({battle.TurnIndex}턴)", _battleEnded && battle.Phase == BattlePhase.Ended);
            if (battle.IsActive) battle.Abort();
        }

        private static int Percent(float multiplier) => Mathf.RoundToInt(multiplier * 100f);

        private void Check(string label, bool ok)
        {
            if (ok) { _pass++; Utils.Log($"[BattleSetupFactoryTest][OK] {label}"); }
            else { _fail++; Utils.LogError($"[BattleSetupFactoryTest][FAIL] {label}"); }
        }
    }
}
