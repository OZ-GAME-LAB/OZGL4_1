using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DiceHero.GameSystem.Audio.EditorTools
{
    /// <summary>
    /// 사운드 표(AudioTable.asset)를 만들고, 새로 생긴 종류를 칸으로 추가한다.
    /// 이미 있는 칸의 파일·크기는 건드리지 않으므로 여러 번 실행해도 된다.
    /// </summary>
    public static class AudioTableBuilder
    {
        private const string ParentFolder = "Assets/05_Audio";
        private const string Folder = ParentFolder + "/Resources";
        private const string AssetPath = Folder + "/" + AudioTable.ResourceName + ".asset";

        private const string Ui = "Assets/05_Audio/SFXPack/Sounds/UI/";
        private const string Act = "Assets/05_Audio/SFXPack/Sounds/Interaction/";
        private const string RpgUi = "Assets/05_Audio/Leohpaz/RPG_Essentials_Free/10_UI_Menu_SFX/";
        private const string RpgBattle = "Assets/05_Audio/Leohpaz/RPG_Essentials_Free/10_Battle_SFX/";
        private const string RpgBuff = "Assets/05_Audio/Leohpaz/RPG_Essentials_Free/8_Buffs_Heals_SFX/";

        private readonly struct Def
        {
            public readonly SfxId Id;
            public readonly string Label, Path;
            public readonly float Volume, Interval, Pitch, Delay;
            public Def(SfxId id, string label, string path, float volume = 0.8f, float interval = 0.05f, float pitch = 0f, float delay = 0f)
            { Id = id; Label = label; Path = path; Volume = volume; Interval = interval; Pitch = pitch; Delay = delay; }
        }

        // path가 null이면 자리만 만들고 비워 둔다
        private static readonly Def[] SfxDefs =
        {
            new Def(SfxId.Hover, "공통: 마우스 올림", Ui + "Tab Switch.wav", 0.4f),
            new Def(SfxId.Click, "공통: 버튼 클릭", Ui + "Click3.wav"),
            new Def(SfxId.Confirm, "공통: 예·확인", Ui + "Confirm.wav"),
            new Def(SfxId.Cancel, "공통: 아니요·취소", RpgUi + "029_Decline_09.wav"),
            new Def(SfxId.Deny, "공통: 거절 (DP 부족·품절·효과 없음)", Ui + "Deny.wav", 0.8f, 0.15f),
            new Def(SfxId.PopupOpen, "공통: 팝업·설정창 열림", Ui + "Menu Open.wav"),
            new Def(SfxId.PopupClose, "공통: 설정창 닫힘", Ui + "Menu Close.wav"),
            new Def(SfxId.SliderTick, "공통: 음량 슬라이더", Ui + "Click3.wav", 0.8f, 0.12f),
            new Def(SfxId.CardSelect, "공통: 보상 카드 고르기", Ui + "Click2.wav"),

            new Def(SfxId.TitleLogo, "타이틀: 제목 등장", null),
            new Def(SfxId.TitleButton, "타이틀: 버튼이 차례로 등장", Ui + "Tab Switch.wav", 0.5f),
            new Def(SfxId.GameStart, "타이틀: 새 게임·이어 하기", Ui + "Save.wav"),
            new Def(SfxId.IntroType, "인트로: 글자 타자음", Ui + "Click3.wav", 0.2f, 0.04f, 0.1f),

            new Def(SfxId.ShopEnter, "상점: 입장", Act + "DoorOpen.wav"),
            new Def(SfxId.ShopLeave, "상점: 나가기", Act + "DoorClose.wav"),
            new Def(SfxId.ShopBuy, "상점: 구매 성공", Ui + "Purchase.wav"),
            new Def(SfxId.ShopReroll, "상점: 다시 굴리기", Act + "Lever.wav"),

            new Def(SfxId.RewardOpen, "보상: 화면 열림", Act + "Chest Open.wav", delay: 0.5f),
            new Def(SfxId.RewardDice, "보상: 주사위 획득", Act + "Item Pickup.wav"),
            new Def(SfxId.RewardStatUp, "보상: 능력치 증가", Act + "Power Up.wav"),
            new Def(SfxId.RewardHeal, "보상: 회복", RpgBuff + "02_Heal_02.wav"),
            new Def(SfxId.GoldGain, "보상: DP 획득", Act + "Coin 1.wav"),

            new Def(SfxId.DiceSelect, "전투: 주사위 칸 선택", Ui + "Click2.wav"),
            new Def(SfxId.DiceRoll, "전투: 주사위 굴리는 중 (비어 있음, 0.5초 안팎)", null, 0.8f, 0.05f, 0.05f),
            new Def(SfxId.DiceLand, "전투: 주사위 눈 확정 (Delay = 굴리는 시간)", Act + "Hit.wav", delay: 0.5f),
            new Def(SfxId.TotalUpdate, "전투: 내 총합 갱신", null),
            new Def(SfxId.Stop, "전투: STOP", Ui + "Confirm.wav"),
            new Def(SfxId.TotalReveal, "전투: 양쪽 총합 공개", Ui + "Notification.wav"),
            new Def(SfxId.PlayerBlackjack, "전투: 내 BLACK JACK!!", Ui + "Achievement.wav"),
            new Def(SfxId.EnemyBlackjack, "전투: 적 BLACK JACK!!", null),
            new Def(SfxId.Bust, "전투: BUST!!", Ui + "Warning.wav"),
            new Def(SfxId.ActionCardsOpen, "전투: 행동 카드 등장", null),
            new Def(SfxId.ActionSelect, "전투: 행동 카드 선택", Ui + "Click2.wav"),
            new Def(SfxId.ActionReveal, "전투: 행동 공개 + 공격력", null),
            new Def(SfxId.ComboApply, "전투: 콤보 배율 적용", Act + "Power Up.wav"),
            new Def(SfxId.EnemyHit, "전투: 적이 맞음", Act + "SwordSlash.wav"),
            new Def(SfxId.PlayerHit, "전투: 내가 맞음", RpgBattle + "15_Impact_flesh_02.wav"),
            new Def(SfxId.Heal, "전투: 회복", RpgBuff + "02_Heal_02.wav"),
            new Def(SfxId.CounterBlock, "전투: 카운터 막음", RpgBattle + "39_Block_03.wav"),
            new Def(SfxId.CounterMiss, "전투: 카운터 빗나감", RpgBattle + "35_Miss_Evade_02.wav"),

            new Def(SfxId.BattleEnter, "진행: 일반 전투 입장", Ui + "Quest Accepted.wav"),
            new Def(SfxId.BossEnter, "진행: 중간 보스·보스 입장", RpgBattle + "55_Encounter_02.wav"),
            new Def(SfxId.EnemyDie, "진행: 적 처치", RpgBattle + "69_Enemy_death_01.wav"),
            new Def(SfxId.BattleWin, "진행: 전투 승리", null),
            new Def(SfxId.LoopStart, "진행: 다음 루프 시작", Ui + "Level Up.wav"),
            new Def(SfxId.GameOver, "진행: 게임 오버", Ui + "Game Over.wav"),
        };

        private static readonly (BgmId id, string label, bool loop)[] BgmDefs =
        {
            (BgmId.Title, "타이틀", true),
            (BgmId.Intro, "인트로 (비우면 타이틀)", true),
            (BgmId.Battle, "일반 전투", true),
            (BgmId.MidBoss, "중간 보스 (비우면 일반 전투)", true),
            (BgmId.Boss, "최종 보스 (비우면 일반 전투)", true),
            (BgmId.Shop, "상점 (비우면 일반 전투)", true),
            (BgmId.GameOver, "게임 오버", false),
            (BgmId.Ending, "엔딩", true),
        };

        // 표를 처음 만들 때만 넣는다 (이후에는 Inspector에서 고친 내용을 따른다)
        private static readonly (string path, SfxId click)[] RuleDefs =
        {
            ("01_MainUI/NewGame", SfxId.GameStart),
            ("01_MainUI/Continue", SfxId.GameStart),
            ("Settings_Button", SfxId.PopupOpen),
            ("Settings_Popup/Root/Close_Button", SfxId.PopupClose),
            ("Slot_Contents_", SfxId.DiceSelect),
            ("Discard_Confirm/Root/Popup_Frame/Slots", SfxId.DiceSelect),
            ("Discard_Confirm/Root/Back_Button", SfxId.Cancel),
            ("Reward_Popup/Root/Cards", SfxId.CardSelect),
            ("Yes_Btn", SfxId.Confirm),
            ("No_Btn", SfxId.Cancel),
            ("confirm_Btn", SfxId.Confirm),
            ("Cancel_Btn", SfxId.Cancel),
        };

        [MenuItem("Tools/Audio/사운드 표 만들기·갱신", priority = 0)]
        public static void BuildOrUpdate()
        {
            var table = AssetDatabase.LoadAssetAtPath<AudioTable>(AssetPath);
            if (table == null)
            {
                if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder(ParentFolder, "Resources");
                table = ScriptableObject.CreateInstance<AudioTable>();
                foreach ((string path, SfxId click) in RuleDefs)
                    table.buttonRules.Add(new AudioTable.ButtonRule { pathContains = path, click = click });
                AssetDatabase.CreateAsset(table, AssetPath);
            }
            else
            {
                Undo.RecordObject(table, "Update Audio Table");
            }

            int added = 0;
            var missing = new List<string>();
            foreach (Def def in SfxDefs)
            {
                AudioTable.SfxEntry entry = table.Find(def.Id);
                if (entry != null) { entry.label = def.Label; continue; }

                AudioClip clip = def.Path != null ? AssetDatabase.LoadAssetAtPath<AudioClip>(def.Path) : null;
                if (def.Path != null && clip == null) missing.Add(def.Path);
                table.sfx.Add(new AudioTable.SfxEntry
                {
                    id = def.Id, label = def.Label,
                    clips = clip != null ? new[] { clip } : Array.Empty<AudioClip>(),
                    volume = def.Volume, minInterval = def.Interval, pitchRandom = def.Pitch, delay = def.Delay
                });
                added++;
            }
            foreach ((BgmId id, string label, bool loop) in BgmDefs)
            {
                AudioTable.BgmEntry entry = table.Find(id);
                if (entry != null) { entry.label = label; continue; }
                table.bgm.Add(new AudioTable.BgmEntry { id = id, label = label, loop = loop });
                added++;
            }

            // 위 목록에 빠뜨린 종류도 칸은 만들어 둔다
            foreach (SfxId id in Enum.GetValues(typeof(SfxId)))
            {
                if (id == SfxId.None || table.Find(id) != null) continue;
                table.sfx.Add(new AudioTable.SfxEntry { id = id, label = id.ToString() });
                added++;
            }
            foreach (BgmId id in Enum.GetValues(typeof(BgmId)))
            {
                if (id == BgmId.None || table.Find(id) != null) continue;
                table.bgm.Add(new AudioTable.BgmEntry { id = id, label = id.ToString() });
                added++;
            }

            EditorUtility.SetDirty(table);
            AssetDatabase.SaveAssetIfDirty(table);
            Selection.activeObject = table;
            EditorGUIUtility.PingObject(table);

            if (missing.Count > 0) Debug.LogWarning("[Audio] 찾지 못한 파일 (칸은 비워 둠):\n" + string.Join("\n", missing));
            Debug.Log($"[Audio] 사운드 표 준비 완료: 새 칸 {added}개 ({AssetPath})");
        }
    }
}
