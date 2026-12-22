using System;
using System.Collections.Generic;
using UnityEngine;

namespace Data.EditorTools
{
    /// <summary>
    /// 구글 시트 연동 정보. Project 창 우클릭 → Create → Data → Sheet Config.
    /// 권장 위치: Assets/03_Data/Settings/DT_SheetConfig.asset
    /// </summary>
    [CreateAssetMenu(fileName = "DT_SheetConfig", menuName = "Data/Sheet Config")]
    public class SheetConfig : ScriptableObject
    {
        [Tooltip("시트 주소의 /d/ 와 /edit 사이 문자열")]
        public string sheetId;

        [Tooltip("임포트할 탭 목록. enabled를 끄면 Import All에서 건너뛴다.")]
        public List<SheetTab> tabs = new List<SheetTab>
        {
            new SheetTab("Config"),
            new SheetTab("Dice"),
            new SheetTab("Monster"),
            new SheetTab("BossDebuff"),
            new SheetTab("Reward"),
            new SheetTab("DropRate"),
            new SheetTab("Shop"),
            new SheetTab("TargetStage"),
            new SheetTab("LoopScaling", false),
            new SheetTab("EnemyDiceRate", false),
            new SheetTab("Story", false),
            new SheetTab("Character", false),
        };

        public string GetCsvUrl(SheetTab tab) =>
            $"https://docs.google.com/spreadsheets/d/{sheetId.Trim()}/export?format=csv&gid={tab.gid.Trim()}";

        public string GetEditUrl() =>
            $"https://docs.google.com/spreadsheets/d/{sheetId.Trim()}/edit";
    }

    [Serializable]
    public class SheetTab
    {
        [Tooltip("시트 탭 이름과 똑같이 (Dice, Monster ...)")]
        public string name;

        [Tooltip("탭을 클릭했을 때 주소 끝 #gid= 뒤의 숫자")]
        public string gid = "";

        public bool enabled = true;

        public SheetTab() { }

        public SheetTab(string name, bool enabled = true)
        {
            this.name = name;
            this.enabled = enabled;
        }
    }
}
