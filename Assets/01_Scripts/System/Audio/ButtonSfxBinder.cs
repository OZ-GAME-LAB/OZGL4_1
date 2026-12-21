using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DiceHero.GameSystem.Audio
{
    /// <summary>
    /// 씬이 열릴 때 모든 버튼(꺼져 있는 팝업 안까지)에 호버·클릭음을 자동으로 붙인다. 씬·프리팹은 바뀌지 않는다.
    /// 기본음과 다르게 낼 버튼은 AudioTable의 Button Rules에 경로로 적는다.
    /// 실행 중에 새로 만든 버튼은 ButtonSfxBinder.Attach(오브젝트)를 한 번 부르면 된다.
    /// </summary>
    public sealed class ButtonSfxBinder : MonoBehaviour
    {
        private static readonly StringBuilder PathBuilder = new StringBuilder(128);

        private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
        private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        private void Awake() => AttachAll(SceneManager.GetActiveScene());   // 첫 씬은 sceneLoaded가 오지 않는다

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AttachAll(scene);

        private static void AttachAll(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects()) Attach(root);
        }

        /// <summary>이 오브젝트 아래 모든 버튼에 소리를 붙인다. 이미 붙은 버튼은 건너뛴다.</summary>
        public static void Attach(GameObject root)
        {
            AudioTable table = AudioPlayer.Table;
            if (table == null || root == null) return;

            foreach (Button button in root.GetComponentsInChildren<Button>(true))
            {
                if (button.TryGetComponent(out ButtonSfx _)) continue;
                AudioTable.ButtonRule rule = table.FindRule(PathOf(button.transform));
                button.gameObject.AddComponent<ButtonSfx>()
                      .Init(button, rule != null ? rule.hover : SfxId.Hover, rule != null ? rule.click : SfxId.Click);
            }
        }

        private static string PathOf(Transform t)
        {
            PathBuilder.Clear();
            PathBuilder.Append(t.name);
            for (Transform p = t.parent; p != null; p = p.parent) PathBuilder.Insert(0, '/').Insert(0, p.name);
            return PathBuilder.ToString();
        }
    }

    /// <summary>버튼 하나의 호버·클릭음. ButtonSfxBinder가 실행 중에 붙인다 (직접 붙이지 않는다).</summary>
    [AddComponentMenu("")]
    internal sealed class ButtonSfx : MonoBehaviour, IPointerEnterHandler, ISelectHandler
    {
        private Button _button;
        private SfxId _hover;
        private SfxId _click;

        // 꺼져 있는 오브젝트는 Awake가 늦게 불리므로 직접 초기화한다
        public void Init(Button button, SfxId hover, SfxId click)
        {
            _button = button;
            _hover = hover;
            _click = click;
            _button.onClick.AddListener(OnClick);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_button != null && _button.IsInteractable()) AudioPlayer.PlayHover(_hover);
        }

        // 키보드로 옮겨 다닐 때도 호버음. 클릭이나 코드로 선택된 경우(AxisEventData가 아님)는 내지 않는다
        public void OnSelect(BaseEventData eventData)
        {
            if (eventData is AxisEventData && _button != null && _button.IsInteractable()) AudioPlayer.PlayHover(_hover);
        }

        private void OnClick() => AudioPlayer.PlayClick(_click);
    }
}
