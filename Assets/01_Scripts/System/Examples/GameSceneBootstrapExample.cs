using System;
using System.Collections.Generic;
using Data;
using DiceHero.GameSystem.Inventory;
using DiceHero.GameSystem.Reward;
using DiceHero.GameSystem.Run;
using UnityEngine;

namespace DiceHero.Examples
{
    /// <summary>
    /// 게임 씬 시작 코드 예시: 타이틀이 남긴 RunLaunch를 읽어 새 런 / 이어 하기를 시작한다.
    /// (RunOrchestratorExample의 Init 이후에 호출. 실제로는 씬 매니저/부트스트랩 쪽 코드)
    /// </summary>
    public sealed class GameSceneBootstrapExample : MonoBehaviour
    {
        private RunFlow _run;
        private RewardFlow _reward;
        private DiceInventory _inventory;

        // DiceInventory 생성자는 RunState가 필요하므로, 이어 하기가 아니면 임시 런을 먼저 만든다 (Begin이 새 런으로 다시 연결).
        public void Init()
        {
            if (!Data.Run.HasRun) Data.Run.StartNew();
            _inventory = new DiceInventory(Data.Run.Current);
            _reward = new RewardFlow();
            _run = new RunFlow(_inventory);
        }

        public void StartFromTitle()
        {
            RunLaunchMode mode = RunLaunch.Consume(out ulong seed, out IReadOnlyList<RewardOffer> pending);

            if (mode == RunLaunchMode.Continue)
            {
                bool inReward = pending != null && pending.Count > 0;   // 전투 승리 직후에 껐으면 같은 보상 후보로
                if (_run.TryResume(inReward))
                {
                    if (inReward) _reward.BeginWithOffers(Data.Run.Current, _inventory, pending);
                    return;
                }
            }

            // NewGame, 이어 하기 실패, 또는 에디터에서 게임 씬만 바로 실행한 경우
            _run.Begin(seed != 0 ? seed : (ulong)DateTime.Now.Ticks);
        }
    }
}
