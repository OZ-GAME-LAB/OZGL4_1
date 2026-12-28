using Core;
using DiceHero.GameSystem.Items;
using UnityEngine;

namespace Data
{
    /// <summary>
    /// 첫 씬(TitleScene)에 하나 두고 DT_GameDatabase를 연결한다.
    /// 다른 스크립트의 Awake보다 먼저 실행되도록 실행 순서를 앞당겼다.
    /// GameManager가 생기면 거기서 GameData.Init을 호출하고 이 컴포넌트는 지워도 된다.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class GameDataLoader : MonoBehaviour
    {
        [SerializeField] private GameDatabase database;

        private void Awake()
        {
            if (database == null)
            {
                Utils.LogError($"[GameDataLoader] {name}: Database가 비어 있습니다. DT_GameDatabase를 연결하세요.");
                return;
            }

            GameData.Init(database);
            ItemCatalog.UseSheet(database.items);   // 유물 수치·문구를 시트 값으로
        }

#if UNITY_EDITOR
        // 이 컴포넌트가 없는 씬에서 바로 Play해도 유물은 시트 값을 쓰게 한다 (빌드는 항상 첫 씬의 Awake를 거친다)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void UseItemSheetInEditor()
        {
            foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:" + nameof(GameDatabase)))
            {
                var db = UnityEditor.AssetDatabase.LoadAssetAtPath<GameDatabase>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if (db == null) continue;
                ItemCatalog.UseSheet(db.items);
                return;
            }
        }
#endif
    }
}
