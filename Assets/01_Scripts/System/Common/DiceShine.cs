using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Common
{
    /// <summary>
    /// 주사위 아이콘 Image에 붙이면 등급 색의 빛줄기가 은은하게 지나간다.
    ///  - 그림이 바뀔 때마다 Image가 정점을 다시 만들고 ModifyMesh가 불리므로, 등급도 저절로 따라 바뀐다.
    ///    그래서 아이콘을 바꾸는 쪽(슬롯, 보상, 상점 등) 코드는 고칠 필요가 없다.
    ///  - 등급과 위치를 정점(uv1)에 넣어서 모든 아이콘이 머티리얼 하나를 같이 쓴다 (등급마다 나누지 않음).
    ///  - 움직임은 셰이더가 시간으로 계산하므로 매 프레임 Canvas를 다시 그리지 않는다.
    ///  - 같은 Image에 주사위가 아닌 그림이 들어오면(공격력 보상 등) 반짝이지 않는다.
    /// 작성자: RMS
    /// </summary>
    [RequireComponent(typeof(Image))]
    [DisallowMultipleComponent]
    public sealed class DiceShine : BaseMeshEffect
    {
        private const float DelayPerPixel = 0.0025f;   // 화면에서 오른쪽·아래에 있을수록 늦게 시작 (나란히 있으면 물결처럼)

        [SerializeField] private DiceShineProfile _profile;

        protected override void OnEnable()
        {
            base.OnEnable();
            if (_profile == null || graphic == null) return;

            // uv1을 셰이더까지 보내려면 Canvas에서 켜져 있어야 한다
            Canvas canvas = graphic.canvas;
            if (canvas != null) canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;
            graphic.material = _profile.Material;
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || _profile == null || vh.currentVertCount == 0) return;

            int grade = _profile.GradeOf(((Image)graphic).sprite);

            UIVertex vertex = default;
            vh.PopulateUIVertex(ref vertex, 0);
            Vector2 min = vertex.position, max = vertex.position;
            for (int i = 1; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref vertex, i);
                min = Vector2.Min(min, vertex.position);
                max = Vector2.Max(max, vertex.position);
            }

            float width = Mathf.Max(0.001f, max.x - min.x);
            float height = Mathf.Max(0.001f, max.y - min.y);
            float delay = StartDelay();

            for (int i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref vertex, i);
                vertex.uv1 = new Vector4((vertex.position.x - min.x) / width, (vertex.position.y - min.y) / height, grade, delay);
                vh.SetUIVertex(vertex, i);
            }
        }

        private float StartDelay()
        {
            Canvas canvas = graphic.canvas;
            if (canvas == null) return 0f;
            Vector3 p = canvas.rootCanvas.transform.InverseTransformPoint(transform.position);
            return (p.x - p.y) * DelayPerPixel;
        }
    }
}
