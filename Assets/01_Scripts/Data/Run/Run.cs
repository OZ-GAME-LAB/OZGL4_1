using System;
using Core;
using UnityEngine;

namespace Data
{
    /// <summary>
    /// 지금 진행 중인 런(RunState)에 접근하는 창구. GameData처럼 어디서든 바로 쓴다.
    ///
    ///   Run.StartNew();               // 타이틀 "새로 하기"
    ///   Run.Current.TakeDamage(13);   // 전투
    ///   Run.Current.OnChanged += Refresh;   // UI
    ///
    /// 나중에 GameManager가 생기면 거기서 StartNew / End를 호출하면 된다.
    /// </summary>
    public static class Run
    {
        private static RunState _current;

        /// <summary>새 런이 시작되거나 이어 하기로 불러왔을 때. UI가 새 RunState에 다시 구독할 때 쓴다.</summary>
        public static event Action<RunState> OnRunStarted;

        /// <summary>진행 중인 런이 있는지.</summary>
        public static bool HasRun => _current != null;

        /// <summary>진행 중인 런. 없으면 예외 (StartNew를 먼저 호출할 것).</summary>
        public static RunState Current
        {
            get
            {
                if (_current == null)
                    throw new InvalidOperationException("[Run] 진행 중인 런이 없습니다. Run.StartNew()를 먼저 호출하세요.");
                return _current;
            }
        }

        /// <summary>Config 값으로 새 런 시작 (타이틀 "새로 하기", 게임 오버 후 재시작).</summary>
        public static RunState StartNew(CharacterStartStats? character = null)
        {
            _current = RunState.CreateNew(character);
            _current.ResumeClock();   // 플레이 시간 측정 시작 (게임 오버 화면용)
            Utils.Log($"[Run] 새 런 시작: {_current}");
            OnRunStarted?.Invoke(_current);
            return _current;
        }

        /// <summary>저장해 둔 런으로 시작 (이어 하기). 세이브 기능에서 사용할 예정.</summary>
        public static void Load(RunState saved)
        {
            _current = saved ?? throw new ArgumentNullException(nameof(saved));
            _current.ResumeClock();   // 저장된 시간에 이어서 잰다
            OnRunStarted?.Invoke(_current);
        }

        /// <summary>런 종료 (게임 오버, 타이틀로 나가기).</summary>
        public static void End()
        {
            _current = null;
        }

        // Enter Play Mode 옵션으로 도메인 리로드를 꺼도 이전 플레이의 런이 남지 않게
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _current = null;
            OnRunStarted = null;
        }
    }
}
