using UnityEditor;
using UnityEngine;

namespace AI
{
    [CustomEditor(typeof(EnemyAITest))]
    public class EnemyAITestEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            EditorGUILayout.Space(10);

            if (GUILayout.Button("Run AI Test", GUILayout.Height(30)))
            {
                EnemyAITest tester = (EnemyAITest)target;
                tester.RunTest();
            }
        }
    }
}