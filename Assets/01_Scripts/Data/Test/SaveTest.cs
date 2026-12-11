using System.IO;
using System.Linq;
using Core;
using UnityEngine;

namespace Data.Test
{
    /// <summary>
    /// 저장 / 불러오기 확인용. 빈 오브젝트에 붙이고 Play. 각 줄이 [OK]로 나오면 통과.
    /// 임시 폴더(temporaryCachePath/SaveTest)에만 쓰므로 실제 세이브는 건드리지 않는다. 확인 후 지워도 된다.
    /// </summary>
    public class SaveTest : MonoBehaviour
    {
        private int _pass, _fail;
        private string _dir;

        private void Start()
        {
            _dir = Path.Combine(Application.temporaryCachePath, "SaveTest");
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
            SaveManager.SetDirectoryForTest(_dir);

            try
            {
                TestMetaDefaults();
                TestRunRoundTrip();
                TestPendingAndShop();
                TestBackup();
                TestRejects();
                TestGameOver();
                TestMeta();
            }
            finally
            {
                SaveManager.SetDirectoryForTest(null);
                Run.End();
                if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
            }

            if (_fail == 0) Utils.Log($"[SaveTest] 전체 통과 ({_pass}개)");
            else Utils.LogError($"[SaveTest] 실패 {_fail}개 / 통과 {_pass}개");
        }

        // ① 처음 상태
        private void TestMetaDefaults()
        {
            var m = SaveManager.Meta;
            Check("메타 파일 없음 → 기본값 (최고 0, 볼륨 1/1, 튜토리얼 X)",
                m.bestScore == 0 && m.bgmVolume == 1f && m.sfxVolume == 1f && !m.tutorialDone);
            Check("런 저장 없음 → HasRunSave false, 불러오기 실패",
                !SaveManager.HasRunSave && !SaveManager.TryLoadRun(out _));
        }

        // ② 런 저장 → 불러오기
        private void TestRunRoundTrip()
        {
            var run = Run.StartNew();
            run.TakeDamage(20);
            run.AddGold(30);
            run.AddAtk(2);
            run.TryAddDice("DICE_GIANT");
            run.TryRemoveDice(0);   // 0번 빈칸 (칸 번호 유지 확인)
            run.SetNodes(new[] { new NodeData(NodeType.Battle, "MON_SLIME"), new NodeData(NodeType.Shop), new NodeData(NodeType.Boss) });
            run.ClearNode();
            run.OnBlackjack();
            string before = run.ToString();

            Check("저장 성공 → HasRunSave", SaveManager.SaveRun() && SaveManager.HasRunSave && File.Exists(SaveManager.RunPath));

            Run.End();
            bool loaded = SaveManager.TryLoadRun(out var pending);
            Check("불러오기 → Run.Current 복원, 보상 후보 없음", loaded && Run.HasRun && pending.Count == 0);
            Check("값 그대로 (HP·골드·공격력·주사위 칸·노드·콤보·점수)", Run.Current.ToString() == before);
            Check("빈칸 위치도 그대로", Run.Current.IsSlotEmpty(0) && Run.Current.GetDiceId(2) == "DICE_GIANT");
        }

        // ③ 보상 후보 / 상점 품목
        private void TestPendingAndShop()
        {
            var run = Run.Current;
            var offers = RewardRoller.Roll(NodeType.Battle, run);
            SaveManager.SaveRun(offers);

            Run.End();
            SaveManager.TryLoadRun(out var pending);
            Check($"보상 후보 {offers.Count}개 그대로",
                pending.Select(o => o.ToString()).SequenceEqual(offers.Select(o => o.ToString())));

            // 상점: 품목 + 품절 상태
            Run.Current.AddGold(500);
            ShopGenerator.GetOrCreate(Run.Current);
            ShopGenerator.TryBuy(Run.Current, 0, out _);
            string shop = string.Join("|", Run.Current.ShopItems);
            SaveManager.SaveRun();

            Run.End();
            SaveManager.TryLoadRun(out pending);
            Check("상점 품목·가격·품절 그대로, 보상 후보는 비워짐",
                string.Join("|", Run.Current.ShopItems) == shop && Run.Current.ShopItems[0].Sold && pending.Count == 0);
        }

        // ④ 깨진 파일 → .bak
        private void TestBackup()
        {
            Run.Current.AddGold(-9999);           // 저장 A: 골드 0
            SaveManager.SaveRun();
            Run.Current.AddGold(77);              // 저장 B: 골드 77 (A는 .bak으로)
            SaveManager.SaveRun();
            Check(".bak 파일 생김", File.Exists(SaveManager.RunPath + ".bak"));

            File.WriteAllText(SaveManager.RunPath, "{ 깨진 파일");
            Run.End();
            bool ok = SaveManager.TryLoadRun(out _);
            Check("본 파일이 깨지면 .bak(직전 저장)에서 불러옴", ok && Run.Current.Gold == 0);

            Run.End();
            Check("본 파일도 복구됨 (다시 불러오기 성공)", SaveManager.TryLoadRun(out _) && Run.Current.Gold == 0);
        }

        // ⑤ 불러오기 거부
        private void TestRejects()
        {
            SaveManager.SaveRun();
            string json = File.ReadAllText(SaveManager.RunPath);

            WriteOnly(json.Replace($"\"version\":{SaveManager.RunVersion}", "\"version\":999"));
            Check("버전이 다르면 불러오지 않음", !SaveManager.TryLoadRun(out _));

            WriteOnly(json.Replace("DICE_GIANT", "DICE_DELETED"));
            Check("없는 주사위 ID가 있으면 불러오지 않음", !SaveManager.TryLoadRun(out _));

            WriteOnly(json);
            Check("원래 파일은 정상 불러오기", SaveManager.TryLoadRun(out _));

            Run.Current.TakeDamage(9999);
            Check("죽은 런은 저장 안 함", !SaveManager.SaveRun());
        }

        // ⑥ 게임 오버
        private void TestGameOver()
        {
            var run = Run.StartNew();
            for (int i = 0; i < 5; i++) run.ClearNode();
            SaveManager.SaveRun();

            Check("게임 오버(점수 5) → 최고 점수 갱신, 런 저장 삭제",
                SaveManager.OnGameOver() && SaveManager.Meta.bestScore == 5 && !SaveManager.HasRunSave);

            run = Run.StartNew();
            for (int i = 0; i < 3; i++) run.ClearNode();
            Check("더 낮은 점수(3) → 갱신 안 함", !SaveManager.OnGameOver() && SaveManager.Meta.bestScore == 5);
        }

        // ⑦ 메타 저장
        private void TestMeta()
        {
            SaveManager.Meta.bgmVolume = 0.3f;
            SaveManager.Meta.sfxVolume = 2f;      // 범위 밖 → 1로
            SaveManager.Meta.tutorialDone = true;
            SaveManager.SaveMeta();

            SaveManager.SetDirectoryForTest(_dir);   // 캐시 비우고 파일에서 다시 읽기
            var m = SaveManager.Meta;
            Check("메타 다시 읽기 → 최고 5, BGM 0.3, 효과음 1(보정), 튜토리얼 완료",
                m.bestScore == 5 && Mathf.Approximately(m.bgmVolume, 0.3f) && m.sfxVolume == 1f && m.tutorialDone);

            // 볼륨 칸이 없던 예전 파일 → 기본값으로 채워짐
            File.WriteAllText(SaveManager.MetaPath, "{\"version\":1,\"bestScore\":7}");
            File.Delete(SaveManager.MetaPath + ".bak");
            SaveManager.SetDirectoryForTest(_dir);
            m = SaveManager.Meta;
            Check("칸이 없는 예전 메타 파일도 읽힘 (최고 7, 볼륨 기본 1)", m.bestScore == 7 && m.bgmVolume == 1f && m.sfxVolume == 1f);
        }

        // 본 파일만 남기고 .bak은 지운다 (거부 테스트가 백업으로 넘어가지 않게)
        private static void WriteOnly(string json)
        {
            File.WriteAllText(SaveManager.RunPath, json);
            File.Delete(SaveManager.RunPath + ".bak");
            Run.End();
        }

        private void Check(string label, bool ok)
        {
            if (ok) { _pass++; Utils.Log($"[SaveTest][OK] {label}"); }
            else { _fail++; Utils.LogError($"[SaveTest][FAIL] {label}"); }
        }
    }
}
