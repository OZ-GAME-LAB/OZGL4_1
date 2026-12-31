using System;
using System.Collections.Generic;
using System.IO;
using Core;
using UnityEngine;

namespace Data
{
    /// <summary>
    /// 저장 / 불러오기 창구. 파일 2개를 따로 관리한다 (기획서: 최고 점수는 런과 별도).
    ///   run.json  — 진행 중인 런 (RunSaveData). 게임 오버 / 새로 하기 때 삭제.
    ///   meta.json — 최고 점수 (MetaSaveData). 삭제하지 않음.
    /// 설정(소리, 화면, 배속, 튜토리얼 자동 넘기기)은 GameSettings가 따로 저장한다.
    ///
    ///   // 진행 (메인 시스템)
    ///   SaveManager.SaveRun(offers);          // 전투 승리 직후: 보상 후보까지 저장
    ///   SaveManager.SaveRun();                // 노드 클리어 후 (상점 나가기 포함)
    ///   SaveManager.OnGameOver();             // 결과 기록 + 최고 점수 갱신 + 런 저장 삭제
    ///
    ///   // 게임 오버 화면 (RunEndedEvent 뒤)
    ///   RunResult r = SaveManager.LastResult; // 걸린 시간 / 이전 최고 / 최종 점수 / NEW! / 최고 콤보 / 얻은 주사위
    ///
    ///   // 타이틀
    ///   if (SaveManager.HasRunSave) …"이어 하기" 표시
    ///   if (SaveManager.TryLoadRun(out var pending)) { pending이 있으면 보상 화면부터 }
    ///   SaveManager.DeleteRun(); Run.StartNew();   // 새로 하기
    ///
    ///   // 기록
    ///   int best = SaveManager.Meta.bestScore;
    ///
    /// 파일은 임시 파일에 먼저 쓰고 교체하며, 직전 파일을 .bak으로 남긴다.
    /// 본 파일이 깨져 있으면 .bak에서 불러온다.
    /// </summary>
    public static class SaveManager
    {
        /// <summary>런 저장 형식 버전. RunState 구조를 바꾸면 올린다 (예전 세이브는 버려짐).</summary>
        public const int RunVersion = 2;   // 2: 엔딩·엔드리스·난수 상태 추가
        public const int MetaVersion = 1;

        private const string RunFileName = "run.json";
        private const string MetaFileName = "meta.json";
        private const string BackupExt = ".bak";
        private const string TempExt = ".tmp";

        private static string _directoryOverride;
        private static MetaSaveData _meta;

        /// <summary>저장 폴더. 기본은 Application.persistentDataPath.</summary>
        public static string Directory => _directoryOverride ?? Application.persistentDataPath;

        public static string RunPath => Path.Combine(Directory, RunFileName);
        public static string MetaPath => Path.Combine(Directory, MetaFileName);

        // ───────────────────────── 런 ─────────────────────────

        /// <summary>이어 할 런 저장이 있는지 (타이틀 "이어 하기" 버튼 표시용).</summary>
        public static bool HasRunSave => File.Exists(RunPath) || File.Exists(RunPath + BackupExt);

        /// <summary>
        /// 지금 런(Run.Current)을 저장한다. 보상 화면이면 후보(pendingRewards)도 같이 넘긴다.
        /// 런이 없거나 이미 죽은 런이면 저장하지 않는다 (게임 오버는 OnGameOver).
        /// </summary>
        public static bool SaveRun(IEnumerable<RewardOffer> pendingRewards = null)
        {
            if (!Run.HasRun)
            {
                Utils.LogWarning("[SaveManager] 진행 중인 런이 없어 저장하지 않습니다.");
                return false;
            }
            if (Run.Current.IsDead)
            {
                Utils.LogWarning("[SaveManager] 게임 오버된 런은 저장하지 않습니다 (OnGameOver 사용).");
                return false;
            }

            Run.Current.FlushPlayTime();   // 지금까지의 플레이 시간을 저장 값에 반영

            var data = new RunSaveData
            {
                version = RunVersion,
                savedAt = DateTime.Now.ToString("o"),
                run = Run.Current,
                pendingRewards = pendingRewards != null ? new List<RewardOffer>(pendingRewards) : new List<RewardOffer>(),
            };
            return WriteAtomic(RunPath, JsonUtility.ToJson(data));
        }

        /// <summary>
        /// 저장된 런을 불러와 Run.Load까지 한다. 본 파일이 안 되면 .bak을 시도.
        /// pendingRewards: 보상 화면에서 저장됐으면 그 후보, 아니면 빈 목록.
        /// 실패(없음 / 깨짐 / 버전 다름 / 지금 데이터와 안 맞음)면 false — 새로 하기로 안내하면 된다.
        /// </summary>
        public static bool TryLoadRun(out List<RewardOffer> pendingRewards)
        {
            pendingRewards = new List<RewardOffer>();

            if (!TryReadRun(RunPath, out var data, out string reason))
            {
                string backup = RunPath + BackupExt;
                if (!TryReadRun(backup, out data, out string backupReason))
                {
                    Utils.LogWarning($"[SaveManager] 런을 불러오지 못했습니다: {reason} / 백업: {backupReason}");
                    return false;
                }
                Utils.LogWarning($"[SaveManager] 런 저장이 손상되어 백업에서 불러왔습니다 ({reason}).");
                TryDelete(RunPath);                               // 깨진 본 파일이 .bak을 덮지 않게 먼저 지움
                WriteAtomic(RunPath, JsonUtility.ToJson(data));   // 본 파일 복구
            }

            if (data.pendingRewards != null)
            {
                bool allValid = data.pendingRewards.TrueForAll(RunState.IsValidOffer);
                if (allValid) pendingRewards = data.pendingRewards;
                else Utils.LogWarning("[SaveManager] 저장된 보상 후보가 지금 데이터와 맞지 않아 버립니다 (다시 뽑으면 됨).");
            }

            Run.Load(data.run);
            Utils.Log($"[SaveManager] 런 불러오기 ({data.savedAt}): {data.run}");
            return true;
        }

        /// <summary>런 저장 삭제 (게임 오버, 새로 하기).</summary>
        public static void DeleteRun()
        {
            TryDelete(RunPath);
            TryDelete(RunPath + BackupExt);
            TryDelete(RunPath + TempExt);
        }

        /// <summary>
        /// 마지막 게임 오버(또는 엔딩 후 마무리)의 기록. 게임 오버 화면이 RunEndedEvent를 받은 뒤 읽는다.
        /// 아직 게임 오버가 없었으면 null.
        /// </summary>
        public static RunResult LastResult { get; private set; }

        /// <summary>
        /// 게임 오버 처리: 결과 기록(LastResult) + 최고 점수 갱신 + 런 저장 삭제. 최고 점수를 새로 세웠으면 true.
        /// Run.Current는 그대로 둔다 (결과 화면에서 점수 표시용). 타이틀로 갈 때 Run.End().
        /// </summary>
        public static bool OnGameOver()
        {
            LastResult = null;
            bool newRecord = false;
            if (Run.HasRun)
            {
                var run = Run.Current;
                run.StopClock();                                     // 결과 화면을 보는 시간은 빼고 멈춤
                LastResult = RunResult.From(run, Meta.bestScore);    // 갱신 전의 최고 점수를 "이전 최고"로
                newRecord = RecordScore(run.Score);
                Utils.Log($"[SaveManager] 게임 오버 기록: {LastResult}");
            }
            DeleteRun();
            return newRecord;
        }

        // ───────────────────────── 메타 ─────────────────────────

        /// <summary>최고 점수 기록. 처음 접근할 때 파일에서 읽는다 (없으면 기본값).</summary>
        public static MetaSaveData Meta => _meta ??= LoadMeta();

        /// <summary>Meta를 파일에 쓴다. 최고 점수는 RecordScore / OnGameOver가 알아서 저장한다.</summary>
        public static bool SaveMeta()
        {
            var meta = Meta;
            meta.version = MetaVersion;
            return WriteAtomic(MetaPath, JsonUtility.ToJson(meta));
        }

        /// <summary>점수가 최고 점수보다 높으면 갱신하고 저장. 갱신했으면 true.</summary>
        public static bool RecordScore(int score)
        {
            if (score <= Meta.bestScore) return false;
            Meta.bestScore = score;
            SaveMeta();
            return true;
        }

        /// <summary>클리어한 최고 루프 기록 (캐릭터 해금용). 더 높을 때만 저장.</summary>
        public static void RecordLoopClear(int loop)
        {
            if (loop <= Meta.bestLoopCleared) return;
            Meta.bestLoopCleared = loop;
            SaveMeta();
        }

        /// <summary>한 번에 준 최대 피해 기록 (캐릭터 해금용). 더 높을 때만 저장.</summary>
        public static void RecordDamage(int damage)
        {
            if (damage <= Meta.bestDamage) return;
            Meta.bestDamage = damage;
            SaveMeta();
        }

        /// <summary>엔딩 도달 기록 (캐릭터 해금용). 처음 한 번만 저장.</summary>
        public static void RecordEnding()
        {
            if (Meta.endingReached) return;
            Meta.endingReached = true;
            SaveMeta();
        }

        private static MetaSaveData LoadMeta()
        {
            foreach (var path in new[] { MetaPath, MetaPath + BackupExt })
            {
                if (!TryReadText(path, out string json)) continue;
                try
                {
                    var meta = JsonUtility.FromJson<MetaSaveData>(json);
                    if (meta != null) return meta;   // 버전이 달라도 칸 단위로 읽히므로 그대로 쓴다
                }
                catch (Exception e)
                {
                    Utils.LogWarning($"[SaveManager] {Path.GetFileName(path)} 읽기 실패: {e.Message}");
                }
            }
            return new MetaSaveData { version = MetaVersion };
        }

        // ───────────────────────── 내부 ─────────────────────────

        private static bool TryReadRun(string path, out RunSaveData data, out string reason)
        {
            data = null;
            if (!TryReadText(path, out string json)) { reason = "파일 없음"; return false; }

            try
            {
                data = JsonUtility.FromJson<RunSaveData>(json);
            }
            catch (Exception e)
            {
                reason = $"JSON 오류 ({e.Message})";
                return false;
            }

            if (data == null || data.run == null) { reason = "내용 없음"; return false; }
            if (data.version != RunVersion) { reason = $"버전 {data.version} (현재 {RunVersion})"; return false; }
            if (!data.run.Validate(out string invalid)) { reason = $"데이터 불일치: {invalid}"; return false; }

            reason = null;
            return true;
        }

        private static bool TryReadText(string path, out string text)
        {
            text = null;
            try
            {
                if (!File.Exists(path)) return false;
                text = File.ReadAllText(path);
                return !string.IsNullOrWhiteSpace(text);
            }
            catch (Exception e)
            {
                Utils.LogWarning($"[SaveManager] {path} 읽기 실패: {e.Message}");
                return false;
            }
        }

        // 임시 파일에 쓰고 → 기존 파일을 .bak으로 복사 → 본 파일을 지우고 임시 파일의 이름을 본 파일로 바꾼다.
        // 이름 바꾸기는 중간 상태가 없어서 본 파일이 반만 써지지 않는다. 어느 단계에서 꺼져도 본 파일이나 .bak 중 하나는 온전하다.
        private static bool WriteAtomic(string path, string text)
        {
            string temp = path + TempExt;
            string backup = path + BackupExt;
            try
            {
                System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(temp, text);
                if (File.Exists(path))
                {
                    File.Copy(path, backup, true);
                    File.Delete(path);
                }
                File.Move(temp, path);
                return true;
            }
            catch (Exception e)
            {
                Utils.LogError($"[SaveManager] {Path.GetFileName(path)} 저장 실패: {e.Message}");
                return false;
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception e)
            {
                Utils.LogWarning($"[SaveManager] {path} 삭제 실패: {e.Message}");
            }
        }

        // ───────────────────────── 테스트 / 초기화 ─────────────────────────

        /// <summary>런 저장 + 메타(최고 점수·해금) 파일을 전부 지우고 메모리 상태도 비운다 (디버그 "세이브 초기화"용).</summary>
        public static void DeleteAll()
        {
            DeleteRun();
            TryDelete(MetaPath);
            TryDelete(MetaPath + BackupExt);
            TryDelete(MetaPath + TempExt);
            _meta = null;
            LastResult = null;   // 진행 중인 메모리 런(Run.Current)은 건드리지 않는다
        }

        /// <summary>테스트용: 저장 폴더를 바꾼다 (null이면 원래대로). 실제 세이브를 건드리지 않기 위해.</summary>
        internal static void SetDirectoryForTest(string directory)
        {
            _directoryOverride = directory;
            _meta = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _directoryOverride = null;
            _meta = null;
            LastResult = null;
        }
    }
}
