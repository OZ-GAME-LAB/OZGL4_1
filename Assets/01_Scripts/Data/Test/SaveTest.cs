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
                TestRunInterrupted();
                TestMetaInterrupted();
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
            Check("메타 파일 없음 → 최고 점수 0", m.bestScore == 0);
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
            run.OnBlackjack(); run.OnBlackjack(); run.ResetCombo();
            run.TryAddDice("DICE_GIANT");
            run.AddPlayTimeForTest(100);
            SaveManager.SaveRun();

            // 이어 하기를 거쳐도 기록이 남는지
            Run.End();
            SaveManager.TryLoadRun(out _);
            run = Run.Current;
            Check("이어 하기 후 기록 유지 (최고 콤보 2, 얻은 주사위, 시간 100초 이상)",
                run.MaxCombo == 2 && run.ObtainedDiceIds.Count == 1 && run.PlaySeconds >= 100);

            Check("게임 오버(점수 5) → 최고 점수 갱신, 런 저장 삭제",
                SaveManager.OnGameOver() && SaveManager.Meta.bestScore == 5 && !SaveManager.HasRunSave);
            var r = SaveManager.LastResult;
            Check("결과: 점수 5, 이전 최고 0, NEW!", r != null && r.Score == 5 && r.PreviousBest == 0 && r.IsNewRecord);
            Check("결과: 최고 콤보 2, 얻은 주사위 [DICE_GIANT], 시간 100초 이상",
                r.MaxCombo == 2 && string.Join(",", r.ObtainedDiceIds) == "DICE_GIANT" && r.PlaySeconds >= 100);
            Check("게임 오버 후 시간이 멈춤", run.PlaySeconds == r.PlaySeconds);

            run = Run.StartNew();
            for (int i = 0; i < 3; i++) run.ClearNode();
            run.TakeDamage(9999);
            Check("더 낮은 점수(3) → 갱신 안 함", !SaveManager.OnGameOver() && SaveManager.Meta.bestScore == 5);
            r = SaveManager.LastResult;
            Check("결과: 점수 3, 이전 최고 5, NEW! 아님, 패배, 새 런이라 기록 비어 있음",
                r.Score == 3 && r.PreviousBest == 5 && !r.IsNewRecord && !r.Completed && r.MaxCombo == 0 && r.ObtainedDiceIds.Count == 0);
        }

        // ⑦ 메타 저장 (바로 앞 TestGameOver에서 최고 점수 5를 저장했다)
        private void TestMeta()
        {
            SaveManager.SetDirectoryForTest(_dir);   // 캐시 비우고 파일에서 다시 읽기
            Check("메타 다시 읽기 → 최고 점수 5", SaveManager.Meta.bestScore == 5);

            // 설정까지 여기에 저장하던 예전 파일 → 없어진 칸은 무시
            File.WriteAllText(SaveManager.MetaPath,
                "{\"version\":1,\"bestScore\":7,\"tutorialDone\":true,\"bgmVolume\":0.3,\"resolutionWidth\":1920,\"tutorialAutoSkip\":true}");
            File.Delete(SaveManager.MetaPath + ".bak");
            SaveManager.SetDirectoryForTest(_dir);
            Check("설정이 들어 있던 예전 메타 파일 → 최고 점수 7 그대로", SaveManager.Meta.bestScore == 7);
        }

        // ⑧ 런 저장 도중 강제 종료. SaveManager.WriteAtomic의 각 단계에서 꺼졌을 때 남는 파일을 똑같이 만들어 확인한다.
        private void TestRunInterrupted()
        {
            string path = SaveManager.RunPath, bak = path + ".bak", tmp = path + ".tmp";

            SaveManager.DeleteRun();
            Run.StartNew().AddGold(10);
            SaveManager.SaveRun();
            string older = File.ReadAllText(path);    // 골드 10
            Run.Current.AddGold(10);
            SaveManager.SaveRun();
            string prev = File.ReadAllText(path);     // 골드 20 = 직전 저장
            Run.Current.AddGold(10);
            SaveManager.SaveRun();
            string next = File.ReadAllText(path);     // 골드 30 = 저장하다 꺼진 내용

            // 첫 저장 (아직 본 파일도 .bak도 없음)
            SetFiles(path, null, null, Half(next));
            Check("첫 저장 중 종료 → 저장 없음으로 처리 (이어 하기 안 뜸)", !SaveManager.HasRunSave && LoadGold() == -1);

            SetFiles(path, prev, older, Half(next));
            Check("임시 파일을 쓰다가 종료 → 직전 저장", LoadGold() == 20);

            SetFiles(path, prev, Half(prev), next);
            Check(".bak을 만들다가 종료 → 직전 저장", LoadGold() == 20);

            SetFiles(path, null, prev, next);
            Check("본 파일을 바꾸기 직전 종료 → 이어 하기 표시되고 직전 저장", SaveManager.HasRunSave && LoadGold() == 20);

            SetFiles(path, next, prev, null);
            Check("저장이 끝난 직후 종료 → 새 저장", LoadGold() == 30);

            // 꺼진 뒤 남은 임시 파일이 다음 저장을 막지 않는지
            SetFiles(path, prev, older, Half(next));
            LoadGold();
            Run.Current.AddGold(5);
            Check("종료 후 이어서 저장 → 정상, 임시 파일 안 남음",
                SaveManager.SaveRun() && !File.Exists(tmp) && File.Exists(bak) && LoadGold() == 25);
        }

        // ⑨ 메타 저장 도중 강제 종료 → 최고 점수가 사라지지 않는지
        private void TestMetaInterrupted()
        {
            string path = SaveManager.MetaPath;
            const string prev = "{\"version\":1,\"bestScore\":7}", next = "{\"version\":1,\"bestScore\":9}";

            SetFiles(path, prev, null, Half(next));
            Check("메타: 임시 파일을 쓰다가 종료 → 최고 점수 7 유지", LoadBest() == 7);

            SetFiles(path, null, prev, next);
            Check("메타: 본 파일을 바꾸기 직전 종료 → 최고 점수 7 유지", LoadBest() == 7);
        }

        private static string Half(string text) => text.Substring(0, text.Length / 2);

        // null이면 그 파일은 없는 상태
        private static void SetFiles(string path, string main, string bak, string tmp)
        {
            Put(path, main);
            Put(path + ".bak", bak);
            Put(path + ".tmp", tmp);

            static void Put(string p, string text)
            {
                if (text == null) File.Delete(p);
                else File.WriteAllText(p, text);
            }
        }

        // 게임을 다시 켠 것처럼 불러온다. 실패하면 -1
        private static int LoadGold()
        {
            Run.End();
            return SaveManager.TryLoadRun(out _) ? Run.Current.Gold : -1;
        }

        private int LoadBest()
        {
            SaveManager.SetDirectoryForTest(_dir);   // 캐시 비우기
            return SaveManager.Meta.bestScore;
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
