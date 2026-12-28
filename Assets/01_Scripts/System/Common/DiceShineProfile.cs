using UnityEngine;

namespace DiceHero.UI.Common
{
    /// <summary>
    /// 주사위 반짝임 설정. 어떤 아이콘이 어느 등급인지와, 같이 쓸 머티리얼(DiceShine 셰이더)을 담는다.
    /// 색과 속도는 머티리얼에서 바꾼다.
    /// 작성자: RMS
    /// </summary>
    [CreateAssetMenu(menuName = "DiceHero/UI/Dice Shine Profile", fileName = "DiceShineProfile")]
    public sealed class DiceShineProfile : ScriptableObject
    {
        [SerializeField] private Material _material;
        [SerializeField] private Sprite _common;
        [SerializeField] private Sprite _rare;
        [SerializeField] private Sprite _epic;
        [SerializeField] private Sprite _legend;

        public Material Material => _material;

        /// <summary>1 = 일반, 2 = 희귀, 3 = 전설, 4 = 영웅, 0 = 주사위 아이콘이 아님 (반짝이지 않는다).</summary>
        public int GradeOf(Sprite sprite)
        {
            if (sprite == null) return 0;
            if (sprite == _common) return 1;
            if (sprite == _rare) return 2;
            if (sprite == _legend) return 3;
            return sprite == _epic ? 4 : 0;
        }
    }
}
