#if UNITY_EDITOR || DEVELOPMENT_BUILD
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;

namespace DiceHero.GameSystem.Battle
{
    /// <summary>테스트 도구용 전투 조작 (에디터 / 개발 빌드 전용).</summary>
    public sealed partial class BattleFlow
    {
        /// <summary>지금 전투의 목표 숫자. 전투 중이 아니면 0.</summary>
        public int DebugTargetNumber => _setup != null ? _setup.TargetNumber : 0;

        /// <summary>
        /// 목표 숫자(블랙잭 숫자)를 바꾼다. 이번 전투부터 판정 / 버스트 / 적 AI가 모두 새 값을 쓴다.
        /// BattleStartedEvent를 받는 도중(전투 시작 직전)에도 부를 수 있다.
        /// </summary>
        public bool DebugSetTargetNumber(int target)
        {
            if (_setup == null || target < 1) return false;
            _setup.TargetNumber = target;
            SystemEventBus.Publish(new TargetNumberChangedEvent(target));
            return true;
        }

        /// <summary>적을 즉시 처치한 것으로 하고 승리로 끝낸다 (보상 → 다음 노드 흐름은 평소와 같다).</summary>
        public bool DebugKillEnemy()
        {
            if (!IsActive || _setup == null) return false;

            _enemyHp = 0;
            PublishHp();
            _presentationAck = false;

            _bossDebuffs.End();
            _setup.Inventory.SetLocked(false);
            _setup = null;
            SetPhase(BattlePhase.Ended);
            SystemEventBus.Publish(new BattleEndedEvent(true));
            return true;
        }
    }
}
#endif
