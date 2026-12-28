using System;
using System.Collections.Generic;
using DiceHero.GameSystem.Dice;

namespace AI
{
    // ScriptableObject ������ �������� �ʴ�, ����� �ֻ��� ����.
    public sealed class EnemyDiceDefinition
    {
        private readonly int[] _faces;
        public string id { get; }
        public string name { get; }
        public bool canChooseValue { get; }
        public int perBattleLimit { get; }
        public bool hasFateEffect { get; }
        public DiceEffect faceEffect { get; }
        public int faceCount => _faces.Length;

        public EnemyDiceDefinition(string id, string name, int[] faces, bool canChooseValue = false, int perBattleLimit = 0, bool hasFateEffect = false, DiceEffect faceEffect = DiceEffect.None)
        {
            if (faces == null || faces.Length == 0) throw new ArgumentException("�ֻ��� ������ ��� �ֽ��ϴ�.");
            if (perBattleLimit < 0) throw new ArgumentOutOfRangeException(nameof(perBattleLimit));
            this.id = id ?? string.Empty;
            this.name = string.IsNullOrWhiteSpace(name) ? this.id : name;
            this.canChooseValue = canChooseValue;
            this.perBattleLimit = perBattleLimit;
            this.hasFateEffect = hasFateEffect;
            this.faceEffect = faceEffect;
            _faces = (int[])faces.Clone();
        }

        public int[] CopyFaces() => (int[])_faces.Clone();
    }

    // �� ������ �ʱ�ȭ�� �� �� �� �����Ѵ�. ���� �Ͽ��� �ٽ� ��÷���� �ʴ´�.
    public sealed class EnemyBattleData
    {
        private readonly EnemyDiceDefinition[] _dice;
        public string monsterId { get; }
        public string monsterName { get; }
        public int hp { get; }
        public int attackPower { get; }
        public int healPower { get; }
        public int targetNumber { get; }
        public int maxRollCount { get; }
        public float healHpRatio { get; }
        public IReadOnlyList<EnemyDiceDefinition> dice { get; }
        public string summary { get; }

        public EnemyBattleData(string monsterId, string monsterName, int hp, int attackPower, int targetNumber, int maxRollCount, float healHpRatio, EnemyDiceDefinition[] dice, string summary, int healPower = 0)
        {
            this.monsterId = monsterId;
            this.monsterName = monsterName;
            this.hp = hp;
            this.attackPower = attackPower;
            this.healPower = healPower;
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
