using System.Collections.Generic;
using System.IO;
using System.Linq;
using Data;
using DiceHero.UI.Battle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DiceHero.UI.Codex.Editor
{
    /// <summary>
    /// 몬스터 프리팹을 한 장짜리 도감 그림으로 찍는다 (Tools > UI > 도감 몬스터 그림 만들기).
    /// 열린 씬과 몬스터 프리팹은 건드리지 않는다. 다시 누르면 같은 파일을 새로 만든다.
    /// </summary>
    public static class MonsterIconBaker
    {
        private const string IconFolder = "Assets/04_Art/UI/Codex/Monster";
        private const string LibraryPath = "Assets/04_Art/UI/SO/MonsterIconLibrary.asset";
        private const int IconSize = 192;    // 정보창의 64칸 × 화면 배율 3
        private const int Margin = 4;
        private const int MaxZoom = 7;       // 도트 한 칸의 최대 배율. 원본이 작은 몬스터(슬라임)만 혼자 커지지 않게
        private const int ProbeSize = 1024;  // 실제 크기를 재려고 먼저 찍는 크기

        [MenuItem("Tools/UI/도감 몬스터 그림 만들기")]
        private static void Bake()
        {
            var monsters = Find<MonsterTable>();
            var characters = Find<MonsterCharacterLibrary>();
            if (monsters == null || characters == null)
            {
                Debug.LogError("[Codex] Monster 표나 MonsterCharacterLibrary를 찾지 못했습니다.");
                return;
            }

            Directory.CreateDirectory(IconFolder);
            var material = new Material(Shader.Find("Sprites/Default"));   // 조명이 없어도 원래 색으로 나오게
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;

            var saved = new List<string>();
            try
            {
                foreach (MonsterData monster in monsters.Rows.Where(m => m.enabled))
                {
                    MonsterCharacterLibrary.Entry entry = characters.Find(monster.id);
                    if (entry == null || entry.monsterId != monster.id)
                    {
                        Debug.LogWarning("[Codex] 프리팹이 없는 몬스터: " + monster.id);
                        continue;
                    }

                    byte[] png = Render(entry, material);
                    if (png == null)
                    {
                        Debug.LogWarning("[Codex] 그림이 비어 있어 건너뜁니다: " + monster.id);
                        continue;
                    }
                    File.WriteAllBytes(PathOf(monster.id), png);
                    saved.Add(monster.id);
                }
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async;
                Object.DestroyImmediate(material);
            }

            AssetDatabase.Refresh();
            foreach (string id in saved) SetImport(PathOf(id));
            SaveLibrary(saved);
            Debug.Log($"[Codex] 몬스터 그림 {saved.Count}장을 만들었습니다: {IconFolder}");
        }

        private static string PathOf(string id) => IconFolder + "/" + id + ".png";

        private static T Find<T>() where T : Object
        {
            string guid = AssetDatabase.FindAssets("t:" + typeof(T).Name).FirstOrDefault();
            return guid == null ? null : AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));
        }

        // ───────────────────────── 찍기 ─────────────────────────

        private static byte[] Render(MonsterCharacterLibrary.Entry entry, Material material)
        {
            Scene scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var holder = new GameObject("Holder");
                SceneManager.MoveGameObjectToScene(holder, scene);
                Object.Instantiate(entry.prefab, holder.transform).transform.localPosition = Vector3.zero;
                if (entry.flipX) holder.transform.localScale = new Vector3(-1f, 1f, 1f);

                List<SpriteRenderer> parts = Prepare(holder, material);
                if (parts.Count == 0) return null;

                Bounds bounds = parts[0].bounds;
                foreach (SpriteRenderer part in parts) bounds.Encapsulate(part.bounds);

                var cameraObject = new GameObject("Camera");
                SceneManager.MoveGameObjectToScene(cameraObject, scene);
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.scene = scene;
                camera.cameraType = CameraType.Preview;
                camera.orthographic = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.allowHDR = false;
                camera.allowMSAA = false;
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 200f;
                camera.enabled = false;

                // 도트 한 칸이 그림에서 정수 배가 되게 한다. 먼저 2배로 찍어 투명한 여백을 뺀 실제 크기를 잰다
                float dotsPerUnit = DotsPerUnit(parts);
                Color32[] probe = Shoot(camera, bounds.center, ProbeSize, dotsPerUnit * 2f);
                if (!Trim(probe, ProbeSize, out RectInt used)) return null;

                float dots = Mathf.Max(used.width, used.height) / 2f;
                int zoom = Mathf.Clamp(Mathf.FloorToInt((IconSize - Margin * 2) / dots), 1, MaxZoom);
                Vector2 offset = (used.center - Vector2.one * (ProbeSize / 2f)) / (dotsPerUnit * 2f);

                Color32[] pixels = Shoot(camera, bounds.center + (Vector3)offset, IconSize, dotsPerUnit * zoom);
                var texture = new Texture2D(IconSize, IconSize, TextureFormat.RGBA32, false);
                texture.SetPixels32(pixels);
                byte[] png = texture.EncodeToPNG();
                Object.DestroyImmediate(texture);
                return png;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        // 바닥 그림자는 실루엣에 섞이므로 뺀다
        private static List<SpriteRenderer> Prepare(GameObject holder, Material material)
        {
            var parts = new List<SpriteRenderer>();
            foreach (SpriteRenderer part in holder.GetComponentsInChildren<SpriteRenderer>())
            {
                if (part.name == "Shadow") part.enabled = false;
                if (!part.enabled || part.sprite == null) continue;
                part.sharedMaterial = material;
                parts.Add(part);
            }
            return parts;
        }

        // 1유닛에 도트가 몇 칸인지. 조각마다 조금씩 달라 가장 많은 값을 쓴다
        private static float DotsPerUnit(List<SpriteRenderer> parts)
            => parts.Select(p => Mathf.Round(p.sprite.pixelsPerUnit / Mathf.Max(0.01f, Mathf.Abs(p.transform.lossyScale.y)) * 100f) / 100f)
                    .GroupBy(v => v).OrderByDescending(g => g.Count()).First().Key;

        // 검은 배경과 흰 배경으로 두 번 찍어 투명도를 구한다 (렌더 설정에 따라 알파가 남지 않을 수 있어서)
        private static Color32[] Shoot(Camera camera, Vector3 center, int size, float pixelsPerUnit)
        {
            camera.transform.position = new Vector3(center.x, center.y, center.z - 100f);
            camera.orthographicSize = size / pixelsPerUnit / 2f;

            Color32[] onBlack = Capture(camera, size, Color.black);
            Color32[] onWhite = Capture(camera, size, Color.white);
            for (int i = 0; i < onBlack.Length; i++)
            {
                Color32 b = onBlack[i], w = onWhite[i];
                int alpha = Mathf.Clamp(255 - Mathf.Max(w.r - b.r, w.g - b.g, w.b - b.b), 0, 255);
                onBlack[i] = alpha == 0 ? new Color32(0, 0, 0, 0)
                                        : new Color32(Unmultiply(b.r, alpha), Unmultiply(b.g, alpha), Unmultiply(b.b, alpha), (byte)alpha);
            }
            return onBlack;
        }

        private static byte Unmultiply(byte value, int alpha) => (byte)Mathf.Min(255, value * 255 / alpha);

        private static Color32[] Capture(Camera camera, int size, Color background)
        {
            RenderTexture target = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture before = RenderTexture.active;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            try
            {
                camera.backgroundColor = background;
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                return texture.GetPixels32();
            }
            finally
            {
                RenderTexture.active = before;
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(texture);
            }
        }

        private static bool Trim(Color32[] pixels, int size, out RectInt used)
        {
            int minX = size, minY = size, maxX = -1, maxY = -1;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a < 16) continue;
                int x = i % size, y = i / size;
                minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
                minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
            }
            used = maxX < 0 ? default : new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1);
            return maxX >= 0;
        }

        // ───────────────────────── 저장 ─────────────────────────

        private static void SetImport(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
        }

        private static void SaveLibrary(List<string> ids)
        {
            var library = AssetDatabase.LoadAssetAtPath<MonsterIconLibrary>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<MonsterIconLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }

            library.SetEntries(ids.Select(id => new MonsterIconLibrary.Entry
            {
                monsterId = id,
                icon = AssetDatabase.LoadAssetAtPath<Sprite>(PathOf(id))
            }).ToArray());
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssetIfDirty(library);
            EditorGUIUtility.PingObject(library);
        }
    }
}
