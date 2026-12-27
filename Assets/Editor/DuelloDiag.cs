using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Duello.EditorTools
{
    public static class DuelloDiag
    {
        const string OutDir = @"C:\Users\pmkon\.gemini\antigravity\brain\9daca785-bd94-4bd4-bfd6-a840860a025f\scratch\diag";

        public static void CaptureAll()
        {
            Directory.CreateDirectory(OutDir);
            EditorSceneManager.OpenScene("Assets/Scenes/DuelloArena.unity", OpenSceneMode.Single);

            var terrain = Object.FindFirstObjectByType<Terrain>();
            float H(float x, float z) => terrain != null ? terrain.SampleHeight(new Vector3(x, 0, z)) + terrain.transform.position.y : 0f;

            // Gecici bir Player + Erika Archer yerlestir (gorunumu + dokulari + silahi gormek icin)
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Generated/Prefabs/Player.prefab");
            var archerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Generated/Prefabs/ArcherSoldier.prefab");
            var wolfPrefab   = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Generated/Prefabs/WildAnimal.prefab");
            GameObject pInst = null, aInst = null, wInst = null;
            if (playerPrefab != null)
            {
                pInst = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
                float py = H(500, 492);
                pInst.transform.SetPositionAndRotation(new Vector3(500, py, 492), Quaternion.identity);
            }
            if (archerPrefab != null)
            {
                aInst = (GameObject)PrefabUtility.InstantiatePrefab(archerPrefab);
                float ay = H(501.6f, 492);
                aInst.transform.SetPositionAndRotation(new Vector3(501.6f, ay, 492), Quaternion.identity);
            }
            if (wolfPrefab != null)
            {
                wInst = (GameObject)PrefabUtility.InstantiatePrefab(wolfPrefab);
                float wy = H(500.8f, 493.2f);
                wInst.transform.SetPositionAndRotation(new Vector3(500.8f, wy, 493.2f), Quaternion.Euler(0, 125f, 0));
            }

            var camGo = new GameObject("DiagCam");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 60f;
            cam.farClipPlane = 1200f;
            cam.allowHDR = true;
            var ucd = camGo.AddComponent<UniversalAdditionalCameraData>();
            ucd.renderPostProcessing = true;

            // 1. Genel gorunum (Orman Acikligi ustu)
            Snap(cam, new Vector3(500, H(500, 500) + 35f, 440), new Vector3(500, H(500, 500) + 2f, 500), "01_overview.png");
            // 2. Oyuncu TPS arkadan
            float y0 = H(500, 492);
            Snap(cam, new Vector3(500.5f, y0 + 1.9f, 489.2f), new Vector3(500, y0 + 1.3f, 492), "02_player_tps.png");
            // 3. Oyuncu + Okcu onden yakin
            Snap(cam, new Vector3(500.8f, y0 + 1.35f, 495.2f), new Vector3(500.8f, y0 + 1.05f, 492), "03_player_front.png");
            // 4. Harabe Kale Avlusu
            float yc = H(330, 650);
            Snap(cam, new Vector3(330, yc + 12f, 622), new Vector3(330, yc + 2f, 650), "04_castle.png");
            // 5. Kayalik Tepe
            float yr = H(680, 380);
            Snap(cam, new Vector3(680, yr + 9f, 355), new Vector3(680, yr + 2f, 380), "05_ridge.png");

            Object.DestroyImmediate(camGo);
            if (pInst != null) Object.DestroyImmediate(pInst);
            if (aInst != null) Object.DestroyImmediate(aInst);
            if (wInst != null) Object.DestroyImmediate(wInst);
            Debug.Log("[DuelloDiag] 5 goruntu kaydedildi: " + OutDir);
        }

        static void Snap(Camera cam, Vector3 pos, Vector3 lookAt, string file)
        {
            cam.transform.position = pos;
            cam.transform.LookAt(lookAt);
            const int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            cam.targetTexture = null;
            RenderTexture.active = null;
            Object.DestroyImmediate(rt);
            File.WriteAllBytes(Path.Combine(OutDir, file), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
    }
}
