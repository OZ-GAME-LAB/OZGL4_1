#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using Cysharp.Text;
using Cysharp.Threading.Tasks;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Flow;
using DiceHero.GameSystem.Inventory;
using DiceHero.GameSystem.Run;

namespace DiceHero.GameSystem.DebugTools
{
    /// <summary>치트 실행 결과. 화면(패널)은 Message를 그대로 보여 주면 된다.</summary>
    public readonly struct CheatResult
    {
        public readonly bool Ok;
        public readonly string Message;
        private CheatResult(bool ok, string message) { Ok = ok; Message = message; }
        public static CheatResult Success(string message) => new CheatResult(true, message);
        public static CheatResult Fail(string message) => new CheatResult(false, message);
    }

    /// <summary>
    /// 테스트 도구의 기능 모음 (화면 코드 없음). 게임 씬의 GameFlowCoordinator에 붙어 각 Flow를 조작한다.
    /// 에디터 / 개발 빌드 전용 → 정식 빌드에는 포함되지 않는다.
    /// 기능을 늘릴 때는 여기에 메서드를 추가하고 DebugCheatPanel.Register로 버튼을 연결하면 된다.
    /// </summary>
    public sealed class DebugCheats : IDisposable
    {
        private readonly GameFlowCoordinator _c;

        /// <summary>0이 아니면 이후 모든 전투의 목표 숫자를 이 값으로 고정한다 (씬을 넘어도 유지).</summary>
        public static int TargetOverride { get; set; }

        /// <summary>None이 아니면 이후 모든 전투의 적에게 이 특성을 추가로 건다 (씬을 넘어도 유지).</summary>
        public static EnemyTrait TraitOverride { get; set; }

        public DebugCheats(GameFlowCoordinator coordinator)
        {
            _c = coordinator;
            SystemEventBus.Subscribe<BattleStartedEvent>(OnBattleStarted);
        }

        public void Dispose() => SystemEventBus.Unsubscribe<BattleStartedEvent>(OnBattleStarted);

        public bool IsReady => _c != null && _c.RunFlow != null && Data.Run.HasRun;

        // ───────────────────────── 진행 건너뛰기 ─────────────────────────

        /// <summary>1·2·3. 다음 해당 종류의 노드가 "다음 노드"가 될 때까지 앞 노드를 전투 없이 클리어한다.</summary>
        public CheatResult SkipToNext(NodeType type)
        {
            if (!PrepareForSkip(out string why)) return CheatResult.Fail(why);

            RunState run = Data.Run.Current;
            int from = run.NodeIndex + (_c.RunFlow.Phase == RunPhase.InNode ? 1 : 0);   // 전투 중이면 지금 노드는 제외하고 찾는다
            int target = -1;
            for (int i = from; i < run.NodeCount; i++)
                if (run.Nodes[i].type == type) { target = i; break; }
            if (target < 0) return CheatResult.Fail(ZString.Format("이번 루프에 남은 {0} 노드가 없어요.", Label(type)));

            if (!_c.RunFlow.DebugSkipToNode(target)) return CheatResult.Fail("건너뛰지 못했어요.");
            Announce();
            return CheatResult.Success(ZString.Format("{0} 노드(노드 {1}) 앞까지 건너뜀. '넘어가기'를 누르면 들어가요.", Label(type), target + 1));
        }

        /// <summary>4. 이번 루프를 끝까지 건너뛰어 다음 루프로 (마지막 루프면 엔딩).</summary>
        public CheatResult SkipToNextLoop()
        {
            if (!PrepareForSkip(out string why)) return CheatResult.Fail(why);
            if (!_c.RunFlow.DebugSkipLoop()) return CheatResult.Fail("건너뛰지 못했어요.");
            Announce();
            return CheatResult.Success(_c.RunFlow.Phase == RunPhase.Ending ? "엔딩 화면으로 이동" : ZString.Format("루프 {0} 시작", Data.Run.Current.Loop));
        }

        /// <summary>7. 엔딩이 나오는 지점까지 루프를 연달아 건너뛴다.</summary>
        public CheatResult SkipToEnding()
        {
            if (!PrepareForSkip(out string why)) return CheatResult.Fail(why);
            if (!_c.RunFlow.DebugSkipToEnding()) return CheatResult.Fail("이미 엔딩을 본 런이라 엔딩까지 건너뛸 수 없어요.");
            return CheatResult.Success("엔딩 화면으로 이동");
        }

        // ───────────────────────── 전투 ─────────────────────────

        /// <summary>5. 적 즉시 처치 (승리 처리 → 보상으로).</summary>
        public CheatResult KillEnemy()
        {
            if (!IsReady) return CheatResult.Fail("게임 씬에서만 쓸 수 있어요.");
            return _c.BattleFlow.DebugKillEnemy() ? CheatResult.Success("적을 처치했어요.") : CheatResult.Fail("전투 중이 아니에요.");
        }

        /// <summary>6. 목표 숫자(블랙잭 숫자) 변경. keep이 true면 이후 전투에도 계속 적용.</summary>
        public CheatResult SetTargetNumber(int target, bool keep)
        {
            if (target < 1) return CheatResult.Fail("목표 숫자는 1 이상이어야 해요.");
            TargetOverride = keep ? target : 0;

            if (IsReady && _c.BattleFlow.DebugSetTargetNumber(target))
                return CheatResult.Success(ZString.Format("목표 숫자 {0}{1}", target, keep ? " (이후 전투도 고정)" : ""));
            return keep ? CheatResult.Success(ZString.Format("다음 전투부터 목표 숫자 {0}로 고정", target))
                        : CheatResult.Fail("전투 중이 아니에요. '이후 전투도 고정'을 켜면 다음 전투부터 적용돼요.");
        }

        /// <summary>적 특성 테스트. 지금 전투에 바로 걸고, keep이면 이후 전투에도 건다. None이면 해제.</summary>
        public CheatResult SetEnemyTrait(EnemyTrait trait, bool keep)
        {
            TraitOverride = keep ? trait : EnemyTrait.None;

            if (IsReady && _c.BattleFlow.DebugSetEnemyTrait(trait))
                return CheatResult.Success(ZString.Format("적 특성: {0}{1}", trait, keep ? " (이후 전투도 고정)" : ""));
            return keep ? CheatResult.Success(ZString.Format("다음 전투부터 적 특성 {0}", trait))
                        : CheatResult.Fail("전투 중이 아니에요. '이후 전투도 고정'을 켜면 다음 전투부터 적용돼요.");
        }

        /// <summary>8. 블랙잭 콤보 횟수 설정. 다음 블랙잭의 배율은 (콤보+1) 기준으로 계산된다.</summary>
        public CheatResult SetCombo(int count)
        {
            if (!IsReady) return CheatResult.Fail("게임 씬에서만 쓸 수 있어요.");
            if (count < 0) count = 0;

            RunState run = Data.Run.Current;
            run.SetComboFromBattle(count);
            float multiplier = count > 0 ? BattleRuleSet.Default.PlayerBlackjackPercent(count) / 100f : 1f;
            SystemEventBus.Publish(new ComboChangedEvent(count, multiplier));
            return CheatResult.Success(ZString.Format("콤보 {0} (다음 블랙잭 {1:0.00}배)",
                count, BattleRuleSet.Default.PlayerBlackjackPercent(count + 1) / 100f));
        }

        // ───────────────────────── 수치 ─────────────────────────

        /// <summary>9. 주사위 DB에서 원하는 주사위를 추가. 가득 찼으면 replaceSlot(0부터)이 0 이상일 때 그 칸과 교체.</summary>
        public CheatResult AddDice(string diceId, int replaceSlot = -1)
        {
            if (!IsReady) return CheatResult.Fail("게임 씬에서만 쓸 수 있어요.");
            if (GameData.Dice.Get(diceId) == null) return CheatResult.Fail(ZString.Format("없는 주사위 ID: {0}", diceId));

            DiceInventory inv = _c.Inventory;
            if (inv.TryAdd(diceId, out int slot, out InventoryError error))
                return CheatResult.Success(ZString.Format("{0} 추가 (칸 {1})", diceId, slot + 1));

            if (error == InventoryError.Full && replaceSlot >= 0)
            {
                if (inv.TryReplace(replaceSlot, diceId, out error))
                    return CheatResult.Success(ZString.Format("칸 {0}을(를) {1}(으)로 교체", replaceSlot + 1, diceId));
            }
            return CheatResult.Fail(InventoryMessage(error));
        }

        /// <summary>10. 골드 증가 (음수면 감소).</summary>
        public CheatResult AddGold(int amount)
        {
            if (!IsReady) return CheatResult.Fail("게임 씬에서만 쓸 수 있어요.");
            RunState run = Data.Run.Current;
            int before = run.Gold;
            run.AddGold(amount);
            SystemEventBus.Publish(new GoldChangedEvent(run.Gold, run.Gold - before));
            return CheatResult.Success(ZString.Format("골드 {0} → {1}", before, run.Gold));
        }

        /// <summary>11. 공격력 증가.</summary>
        public CheatResult AddAttack(int amount)
        {
            if (!IsReady) return CheatResult.Fail("게임 씬에서만 쓸 수 있어요.");
            RunState run = Data.Run.Current;
            int before = run.Atk;
            run.AddAtk(amount);
            PublishStats(run);
            return CheatResult.Success(ZString.Format("공격력 {0} → {1}", before, run.Atk));
        }

        /// <summary>회복력 증가 (힐 행동과 회복 계열 효과의 기준 수치).</summary>
        public CheatResult AddHealPower(int amount)
        {
            if (!IsReady) return CheatResult.Fail("게임 씬에서만 쓸 수 있어요.");
            if (amount <= 0) return CheatResult.Fail("1 이상 입력해 주세요.");
            RunState run = Data.Run.Current;
            int before = run.HealPower;
            run.AddHealPower(amount);
            PublishStats(run);
            return CheatResult.Success(ZString.Format("회복력 {0} → {1}", before, run.HealPower));
        }

        /// <summary>12. 체력 증가: 최대 체력과 현재 체력을 함께 올린다.</summary>
        public CheatResult AddHealth(int amount)
        {
            if (!IsReady) return CheatResult.Fail("게임 씬에서만 쓸 수 있어요.");
            if (amount <= 0) return CheatResult.Fail("1 이상 입력해 주세요.");

            RunState run = Data.Run.Current;
            run.AddMaxHp(amount);
            run.Heal(amount);
            PublishStats(run);
            return CheatResult.Success(ZString.Format("체력 {0} / {1}", run.Hp, run.MaxHp));
        }

        /// <summary>체력 전부 회복 (보조 기능).</summary>
        public CheatResult FullHeal()
        {
            if (!IsReady) return CheatResult.Fail("게임 씬에서만 쓸 수 있어요.");
            RunState run = Data.Run.Current;
            run.Heal(run.MaxHp);
            PublishStats(run);
            return CheatResult.Success("체력을 모두 회복했어요.");
        }

        /// <summary>13. 주사위 슬롯 +1 (최대치까지, 전투 중에는 불가).</summary>
        public CheatResult AddSlot()
        {
            if (!IsReady) return CheatResult.Fail("게임 씬에서만 쓸 수 있어요.");
            return _c.Inventory.TryExpand(out InventoryError error)
                ? CheatResult.Success(ZString.Format("슬롯 {0}칸", _c.Inventory.Capacity))
                : CheatResult.Fail(InventoryMessage(error));
        }

        // ───────────────────────── 소환 ─────────────────────────

        /// <summary>14·15. 몬스터 ID로 다음 노드를 그 몬스터로 바꾸고 바로 전투에 들어간다 (보스 / 중간 보스 / 일반 모두 가능).</summary>
        public CheatResult Summon(string monsterId)
        {
            if (!IsReady) return CheatResult.Fail("게임 씬에서만 쓸 수 있어요.");

            MonsterData monster = GameData.Monsters.Get(monsterId);
            if (monster == null) return CheatResult.Fail(ZString.Format("없는 몬스터 ID: {0}", monsterId));

            if (!PrepareForSkip(out string why)) return CheatResult.Fail(why);

            NodeType type = monster.tier == MonsterTier.Boss ? NodeType.Boss
                          : monster.tier == MonsterTier.MidBoss ? NodeType.MidBoss : NodeType.Battle;

            if (!_c.RunFlow.DebugReplaceNextNode(type, monsterId)) return CheatResult.Fail("노드를 바꾸지 못했어요.");
            if (!_c.RunFlow.TryEnterNextNode(out _)) return CheatResult.Fail("노드에 들어가지 못했어요.");
            return CheatResult.Success(ZString.Format("{0} ({1}) 소환", monster.name, monsterId));
        }

        // ───────────────────────── 내부 ─────────────────────────

        // 건너뛰기 / 소환 전에 진행 중인 것을 정리한다. 전투는 중단하고, 보상 / 상점 화면은 먼저 끝내야 한다.
        private bool PrepareForSkip(out string why)
        {
            why = null;
            if (!IsReady) { why = "게임 씬에서만 쓸 수 있어요."; return false; }

            RunPhase phase = _c.RunFlow.Phase;
            if (phase != RunPhase.Map && phase != RunPhase.InNode)
            {
                why = "지금은 쓸 수 없어요 (엔딩 / 게임 오버 상태).";
                return false;
            }
            if (_c.RewardFlow.IsActive) { why = "보상 화면을 먼저 끝내 주세요."; return false; }
            if (_c.Shop != null && _c.Shop.Flow != null) { why = "상점을 먼저 나가 주세요."; return false; }

            if (_c.BattleFlow.IsActive) _c.BattleFlow.Abort();
            return true;
        }

        // '넘어가기' 버튼을 다시 띄운다 (맵 상태일 때만)
        private void Announce()
        {
            if (_c.RunFlow.Phase == RunPhase.Map) _c.AnnounceNextNode();   // 대기 플래그 + 이벤트 (UI 버튼/자동 진행 모두 동작)
        }

        /// <summary>'넘어가기' UI 버튼과 무관하게 바로 다음 노드로 들어간다 (버튼이 없는 씬에서도 테스트 가능).</summary>
        public CheatResult EnterNextNode()
        {
            if (!IsReady) return CheatResult.Fail("런이 시작되지 않았어요.");
            if (_c.RunFlow.Phase != RunPhase.Map) return CheatResult.Fail("지금은 다음 노드로 들어갈 수 없는 상태예요.");
            return _c.GoNextNode() ? CheatResult.Success("다음 노드로 입장") : CheatResult.Fail("입장하지 못했어요.");
        }

        private static void PublishStats(RunState p)
        {
            SystemEventBus.Publish(new PlayerStatsChangedEvent(p.Hp, p.MaxHp, p.Atk, p.CounterCount));
            SystemEventBus.Publish(new HpChangedEvent(true, p.Hp, p.MaxHp));
        }

        // 목표 숫자 고정: 전투 시작 직전(첫 턴이 시작되기 전)에 값을 덮어쓴다.
        // HUD가 시작 이벤트의 원래 값으로 라벨을 그릴 수 있어 한 프레임 뒤에 새 값을 한 번 더 알린다.
        private void OnBattleStarted(in BattleStartedEvent e)
        {
            if (TraitOverride != EnemyTrait.None && _c != null && _c.BattleFlow != null)
                _c.BattleFlow.DebugSetEnemyTrait(_c.BattleFlow.DebugEnemyTrait | TraitOverride);

            int target = TargetOverride;
            if (target <= 0 || target == e.TargetNumber || _c == null || _c.BattleFlow == null) return;
            if (_c.BattleFlow.DebugSetTargetNumber(target)) RepublishTargetAsync(target).Forget();
        }

        private static async UniTaskVoid RepublishTargetAsync(int target)
        {
            await UniTask.NextFrame();
            SystemEventBus.Publish(new TargetNumberChangedEvent(target));
        }

        private static string Label(NodeType type)
        {
            switch (type)
            {
                case NodeType.Shop: return "상점";
                case NodeType.MidBoss: return "중간 보스";
                case NodeType.Boss: return "최종 보스";
                default: return "일반 전투";
            }
        }

        private static string InventoryMessage(InventoryError error)
        {
            switch (error)
            {
                case InventoryError.Locked: return "전투 중에는 인벤토리를 바꿀 수 없어요.";
                case InventoryError.Full: return "빈 칸이 없어요. 슬롯을 늘리거나 교체할 칸을 지정하세요.";
                case InventoryError.AtMaxCapacity: return "이미 최대 슬롯이에요.";
                default: return ZString.Format("실패: {0}", error);
            }
        }
    }
}
#endif
