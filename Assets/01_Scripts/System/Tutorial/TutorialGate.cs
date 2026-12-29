using System;
using Cysharp.Threading.Tasks;
using DiceHero.GameSystem.Battle;
using UnityEngine;

namespace DiceHero.GameSystem.Tutorial
{
    [Flags]
    public enum TutorialAllow : byte
    {
        None = 0,
        Roll = 1,
        Stop = 2,
        Attack = 4,
        Heal = 8,
        Counter = 16,
    }

    /// <summary>연출 진행자가 "여기서 잠깐 멈출 수 있음"을 알리는 자리.</summary>
    public enum TutorialHoldPoint : byte { AfterReveal, AfterResolve }

    /// <summary>
    /// 튜토리얼 중 플레이어 입력 허용 범위 + 연출 정지점. 튜토리얼이 아닐 때는 아무것도 막지 않는다.
    /// BattleInputController가 입력을 흘려보내기 전에 묻고, BattlePresentationDirector가 연출 끝에서 Hold를 부른다.
    /// </summary>
    public static class TutorialGate
    {
        public static bool Active { get; private set; }
        public static TutorialAllow Allowed { get; private set; }

        /// <summary>컨트롤러가 등록. 정지점에 도달하면 호출되고, 반환된 UniTask가 끝날 때까지 연출이 멈춘다.</summary>
        public static Func<TutorialHoldPoint, UniTask> HoldHandler;

        public static void Begin() { Active = true; Allowed = TutorialAllow.None; }

        public static void End() { Active = false; Allowed = TutorialAllow.None; HoldHandler = null; }

        public static void Allow(TutorialAllow allowed) => Allowed = allowed;

        public static bool CanRoll => !Active || (Allowed & TutorialAllow.Roll) != 0;
        public static bool CanStop => !Active || (Allowed & TutorialAllow.Stop) != 0;

        public static bool CanAct(BattleAction action)
        {
            if (!Active) return true;
            switch (action)
            {
                case BattleAction.Attack: return (Allowed & TutorialAllow.Attack) != 0;
                case BattleAction.Heal: return (Allowed & TutorialAllow.Heal) != 0;
                case BattleAction.Counter: return (Allowed & TutorialAllow.Counter) != 0;
                default: return false;
            }
        }

        public static UniTask Hold(TutorialHoldPoint point)
            => Active && HoldHandler != null ? HoldHandler(point) : UniTask.CompletedTask;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => End();
    }
}
