using System;
using System.Collections.Generic;

namespace AI
{
    // ScriptableObject 원본을 보관하지 않는, 복사된 주사위 정의.
    public sealed class EnemyDiceDefinition
    {
        private readonly int[] _faces;
        public string id { get; }
        public string name { get; }
        public bool canChooseValue { get; }
        public int perBattleLimit { get; }
        public int faceCount => _faces.Length;

        public EnemyDiceDefinition(string id, string name, int[] faces, bool canChooseValue = false, int perBattleLimit = 0)
        {
            if (faces == null || faces.Length == 0) throw new ArgumentException("주사위 눈금이 비어 있습니다.");
            if (perBattleLimit < 0) throw new ArgumentOutOfRangeException(nameof(perBattleLimit));
            this.id = id ?? string.Empty;
            this.name = string.IsNullOrWhiteSpace(name) ? this.id : name;
            this.canChooseValue = canChooseValue;
            this.perBattleLimit = perBattleLimit;
            _faces = (int[])faces.Clone();
        }

        public int[] CopyFaces() => (int[])_faces.Clone();
    }

    // 한 전투를 초기화할 때 한 번 생성한다. 다음 턴에서 다시 추첨하지 않는다.
    public sealed class EnemyBattleData
    {
        private readonly EnemyDiceDefinition[] _dice;
        public string monsterId { get; }
        public string monsterName { get; }
        public int hp { get; }
        public int attackPower { get; }
        public int targetNumber { get; }
        public int maxRollCount { get; }
        public float healHpRatio { get; }
        public IReadOnlyList<EnemyDiceDefinition> dice { get; }
        public string summary { get; }

        public EnemyBattleData(string monsterId, string monsterName, int hp, int attackPower, int targetNumber, int maxRollCount, float healHpRatio, EnemyDiceDefinition[] dice, string summary)
        {
            this.monsterId = monsterId;
            this.monsterName = monsterName;
            this.hp = hp;
            this.attackPower = attackPower;
            this.targetNumber = targetNumber;
            this.maxRollCount = maxRollCount;
            this.healHpRatio = healHpRatio;
            _dice = (EnemyDiceDefinition[])dice.Clone();
            this.dice = Array.AsReadOnly(_dice);
            this.summary = summary;
        }

        public EnemyDiceDefinition[] CopyDice() => (EnemyDiceDefinition[])_dice.Clone();
    }
}
