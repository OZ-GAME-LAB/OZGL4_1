using System;
using System.Collections.Generic;
using System.IO;
using Core;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;
using DiceHero.GameSystem.Reward;
using UnityEngine;

namespace Data.Test
{
    /// <summary>
    /// 메인 시스템 흐름(RewardFlow, BattleFlow) ↔ 데이터(RunState, RewardRoller, SaveManager) 연결 확인용.
    /// 빈 오브젝트에 붙이고 Play. 각 줄이 [OK]로 나오면 통과. 저장은 임시 폴더에만 한다. 확인 후 지워도 된다.
    /// </summary>
    public class FlowTest : MonoBehaviour
    {
        private int _pass, _fail;
        private string _dir;

        private int _offersEvents, _offersCount, _replaceEvents, _claimEvents, _goldDelta;
        private bool _battleEnded, _playerWon;

        private void Start()
        {
            _dir = Path.Combine(Application.temporaryCachePath, "FlowTest");
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
            SaveManager.SetDirectoryForTest(_dir);

            SystemEventBus.Subscribe<RewardOffersGeneratedEvent>(OnOffers);
            SystemEventBus.Subscribe<RewardReplaceRequiredEvent>(OnReplace);
            SystemEventBus.Subscribe<RewardClaimedEvent>(OnClaimed);
            SystemEventBus.Subscribe<GoldChangedEvent>(OnGold);
            SystemEventBus.Subscribe<BattleEndedEvent>(OnBattleEnded);
            try
            {
                TestRewardFlow();
                TestBattleFlow();
            }
            finally
            {
                SystemEventBus.Unsubscribe<RewardOffersGeneratedEvent>(OnOffers);
                SystemEventBus.Unsubscribe<RewardReplaceRequiredEvent>(OnReplace);
                SystemEventBus.Unsubscribe<RewardClaimedEvent>(OnClaimed);
                SystemEventBus.Unsubscribe<GoldChangedEvent>(OnGold);
                SystemEventBus.Unsubscribe<BattleEndedEvent>(OnBattleEnded);
                SaveManager.SetDirectoryForTest(null);
                Run.End();
                if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
            }

            if (_fail == 0) Utils.Log($"[FlowTest] 전체 통과 ({_pass}개)");
            else Utils.LogError($"[FlowTest] 실패 {_fail}개 / 통과 {_pass}개");
        }

        private void OnOffers(in RewardOffersGeneratedEvent e) { _offersEvents++; _offersCount = e.Count; }
        private void OnReplace(in RewardReplaceRequiredEvent e) => _replaceEvents++;
        private void OnClaimed(in RewardClaimedEvent e) => _claimEvents++;
        private void OnGold(in GoldChangedEvent e) => _goldDelta += e.Delta;
        private void OnBattleEnded(in BattleEndedEvent e) { _battleEnded = true; _playerWon = e.PlayerWon; }

        // ① 보상 흐름
        private void TestRewardFlow()
        {
            var run = Run.StartNew();
            var inv = new DiceInventory(run);
            var flow = new RewardFlow();

            // 추첨 + 자동 저장
            Check("Begin → 후보 3개, Offering, 이벤트 1회 (Count 3)",
                flow.Begin(run, inv, DropSource.Boss) && flow.OfferCount == 3 && flow.Phase == RewardPhase.Offering
                && _offersEvents == 1 && _offersCount == 3);
            Check("진행 중에는 다시 Begin 안 됨", !flow.Begin(run, inv, DropSource.Normal));

            Run.End();
            bool loaded = SaveManager.TryLoadRun(out var pending);
            Check("후보를 연 순간 후보까지 저장됨 (불러오면 같은 3개)",
                loaded && pending.Count == 3 && pending[0].ToString() == flow.GetOffer(0).ToString());
            run = Run.Current;
            inv.Bind(run);

            // 고정 후보로 반영 확인
            var offers = new List<RewardOffer>
            {
                new RewardOffer("RWD_ATK_R"),                 // 0: 공격력
                new RewardOffer("RWD_GOLD_R"),                // 1: 골드
                new RewardOffer("RWD_DICE_R", "DICE_GIANT"),  // 2: 주사위
            };

            flow = new RewardFlow { AutoSave = false };
            flow.BeginWithOffers(run, inv, offers);
            _claimEvents = 0;
            int atk = GameData.GetReward("RWD_ATK_R").amount;
            Check($"공격력 보상 → RunState 공격력 +{atk}, Done, Claimed 이벤트",
                flow.TryChoose(0, out _) && run.Atk == atk && flow.Phase == RewardPhase.Done && _claimEvents == 1);

            flow = new RewardFlow { AutoSave = false };
            flow.BeginWithOffers(run, inv, offers);
            _goldDelta = 0;
            int gold = GameData.GetReward("RWD_GOLD_R").amount;
            Check($"골드 보상 → RunState 골드 +{gold}, GoldChangedEvent +{gold}",
                flow.TryChoose(1, out _) && run.Gold == gold && _goldDelta == gold);

            flow = new RewardFlow { AutoSave = false };
            flow.BeginWithOffers(run, inv, offers);
            Check("주사위 보상 (빈칸 있음) → 2번 칸에 DICE_GIANT",
                flow.TryChoose(2, out _) && run.GetDiceId(2) == "DICE_GIANT" && inv.Slots[2].Definition.Id == "DICE_GIANT");

            // 꽉 찼을 때 → 교체
            flow = new RewardFlow { AutoSave = false };
            flow.BeginWithOffers(run, inv, offers);
            _replaceEvents = 0;
            Check("주사위 보상 (꽉 참) → AwaitingReplace, 교체 요청 이벤트",
                flow.TryChoose(2, out _) && flow.Phase == RewardPhase.AwaitingReplace && _replaceEvents == 1);
            Check("교체 취소 → 다시 Offering", flow.TryCancelReplace(out _) && flow.Phase == RewardPhase.Offering);
            flow.TryChoose(2, out _);
            Check("0번 칸 교체 → RunState 0번 = DICE_GIANT, Done",
                flow.TryReplaceSlot(0, out _) && run.GetDiceId(0) == "DICE_GIANT" && flow.Phase == RewardPhase.Done);

            // 최대치 보상은 못 고름
            run.AddCounter(); run.AddCounter();   // 카운터 3
            flow = new RewardFlow { AutoSave = false };
            flow.BeginWithOffers(run, inv, new List<RewardOffer> { new RewardOffer("RWD_COUNTER_R") });
            Check("카운터 최대인데 카운터 보상 → Unavailable, Offering 유지",
                !flow.TryChoose(0, out var err) && err == RewardError.Unavailable && flow.Phase == RewardPhase.Offering);

            // 슬롯 보상 → 인벤토리 자동 확장
            flow = new RewardFlow { AutoSave = false };
            flow.BeginWithOffers(run, inv, new List<RewardOffer> { new RewardOffer("RWD_SLOT_L") });
            Check("슬롯 보상 → RunState 4칸, 인벤토리도 4칸",
                flow.TryChoose(0, out _) && run.SlotCount == 4 && inv.Capacity == 4);

            inv.Dispose();
        }

        // ② 전투 흐름 (플레이어 상태 = RunState)
        private void TestBattleFlow()
        {
            var run = Run.StartNew();
            var inv = new DiceInventory(run);
            var normal = DiceDefinitions.Get("DICE_NORMAL");

            var setup = new BattleSetup
            {
                Player = run,
                Inventory = inv,
                PlayerRng = new DiceRng(7),
                TargetNumber = run.TargetNumber,
                Enemy = new EnemyBattleData
                {
                    EnemyId = 0, MaxHp = 1, Attack = 0, CounterCapacity = 0,
                    Slots = new[] { new DiceSlot(normal), new DiceSlot(normal) }, SlotCount = 2,
                    Rng = new DiceRng(11), Brain = new OneRollBrain(),
                },
            };

            var battle = new BattleFlow { AutoAdvancePresentation = true };
            _battleEnded = false;
            Check("전투 시작 → 인벤토리 잠김", battle.Begin(setup) && inv.IsLocked);

            var sel = new[] { new DiceSelection(0) };
            battle.TryPlayerRoll(new ReadOnlySpan<DiceSelection>(sel), out _);
            battle.TryPlayerStop(out _);
            if (battle.Phase == BattlePhase.ChoosingAction) battle.TryChooseAction(BattleAction.Attack, out _);

            var r = battle.LastResult;
            Check("판정 결과가 RunState에 반영 (HP, 콤보)",
                run.Hp == r.Player.HpAfter && run.Combo == r.ComboCountAfter);
            Check("적 HP 1 → 플레이어 승리, 전투 종료 후 인벤토리 잠금 해제",
                _battleEnded && _playerWon && !inv.IsLocked);

            inv.Dispose();
        }

        /// <summary>테스트용 적: 한 번만 굴리고 공격.</summary>
        private sealed class OneRollBrain : IEnemyBrain
        {
            public int DecideRoll(in EnemyRollContext context, DiceSelection[] buffer)
            {
                if (context.RollCount > 0) return 0;
                for (int i = 0; i < context.SlotCount; i++)
                {
                    if ((context.RollableMask & (1u << i)) == 0) continue;
                    buffer[0] = new DiceSelection(i);
                    return 1;
                }
                return 0;
            }

            public BattleAction DecideAction(in EnemyActionContext context) => BattleAction.Attack;
        }

        private void Check(string label, bool ok)
        {
            if (ok) { _pass++; Utils.Log($"[FlowTest][OK] {label}"); }
            else { _fail++; Utils.LogError($"[FlowTest][FAIL] {label}"); }
        }
    }
}
