using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Duello.EditorTools
{
    public static class DuelloSetup
    {
        const string GenRoot = "Assets/Generated";
        const string MatDir = GenRoot + "/Materials";
        const string PrefabDir = GenRoot + "/Prefabs";
        const string MeshDir = GenRoot + "/Meshes";
        const string TerrainDir = GenRoot + "/Terrain";
        const string UrpDir = GenRoot + "/URP";
        const string ScenePath = "Assets/Scenes/DuelloArena.unity";
        const string PhRoot = "Assets/ThirdParty/PolyHaven";
        const string MixamoRoot = "Assets/ThirdParty/Mixamo";

        [MenuItem("Duello/1. Tam Kurulum (Harita + Prefab + Sahne)")]
        public static void RunAll()
        {
            Debug.Log("[DuelloSetup] Tam kurulum basliyor...");
            EnsureDirs();
            ConfigureUrp();
            ConfigurePolyHavenTextures();
            var mats = CreateSharedMaterials();
            RemapPolyHavenModels();
            var treePrefabs = CreateRealTreePrefabs();
            var weaponPrefabs = CreateWeaponPrefabs();
            var shieldPrefab = CreateNormalizedModelPrefab("kite_shield", 0.92f, Vector3.zero, "Shield_Kite", true);
            var playerPrefab = CreatePlayerPrefab(weaponPrefabs, shieldPrefab);
            var soldierPrefab = CreateSoldierPrefab(weaponPrefabs[0], weaponPrefabs.Length > 2 ? weaponPrefabs[2] : weaponPrefabs[0], shieldPrefab);
            var archerPrefab = CreateArcherPrefab();
            var animalPrefab = CreateAnimalPrefab();
            BuildScene(mats, treePrefabs, playerPrefab, soldierPrefab, archerPrefab, animalPrefab);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[DuelloSetup] Tam kurulum TAMAMLANDI!");
        }

        [MenuItem("Duello/2. Mixamo Karakteri Bagla")]
        public static void HookMixamoOnly()
        {
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Player.prefab");
            if (playerPrefab == null) { Debug.LogError("[DuelloSetup] Once '1. Tam Kurulum' calistirin."); return; }
            AttachMixamoToPlayer(playerPrefab);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        [MenuItem("Duello/3. Windows Build Al (Builds/Duello.exe)")]
        public static void BuildWindows()
        {
            Directory.CreateDirectory("Builds");
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/Duello.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            var rep = BuildPipeline.BuildPlayer(opts);
            Debug.Log($"[DuelloSetup] Build sonucu: {rep.summary.result} | Boyut: {rep.summary.totalSize / (1024 * 1024)} MB | Sure: {rep.summary.totalTime}");
            if (rep.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new Exception("Build basarisiz: " + rep.summary.result);
        }

        static void EnsureDirs()
        {
            foreach (var d in new[] { "Assets/Scenes", GenRoot, MatDir, PrefabDir, MeshDir, TerrainDir, UrpDir, MixamoRoot })
                Directory.CreateDirectory(d);
            AssetDatabase.Refresh();
        }

        // ---------------------------------------------------------------- 1. URP + SSAO (Ambient Occlusion)
        static void ConfigureUrp()
        {
            string pipePath = UrpDir + "/DuelloURP.asset";
            string renPath = UrpDir + "/DuelloRenderer.asset";
            var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(renPath);
            var pipe = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipePath);
            if (pipe == null || rendererData == null)
            {
                rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, renPath);
                pipe = UniversalRenderPipelineAsset.Create(rendererData);
                AssetDatabase.CreateAsset(pipe, pipePath);
            }
            pipe.supportsHDR = true;
            pipe.msaaSampleCount = 0;         // RX 580'de yuksek FPS icin MSAA kapali
            pipe.shadowDistance = 52f;        // Keskin yakin golge + cok daha yuksek FPS
            pipe.shadowCascadeCount = 2;
            pipe.renderScale = 1f;
            EditorUtility.SetDirty(pipe);

            // SSAO RX 580'de FPS dusuruyor -> varsa kapat
            DisableSsaoFeature(rendererData);

            GraphicsSettings.defaultRenderPipeline = pipe;
            QualitySettings.renderPipeline = pipe;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.companyName = "DuelloStudio";
            PlayerSettings.productName = "Duello";
            PlayerSettings.runInBackground = true;
        }

        static void DisableSsaoFeature(UniversalRendererData rendererData)
        {
            foreach (var f in rendererData.rendererFeatures)
                if (f != null && f.GetType().Name.Contains("AmbientOcclusion"))
                {
                    f.SetActive(false);
                    EditorUtility.SetDirty(f);
                }
            EditorUtility.SetDirty(rendererData);
        }

        static void EnsureSsaoFeature(UniversalRendererData rendererData)
        {
            var ssaoType = typeof(UniversalRendererData).Assembly.GetType("UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion");
            if (ssaoType == null) { Debug.LogWarning("[DuelloSetup] SSAO tipi bulunamadi."); return; }

            var existing = rendererData.rendererFeatures.FirstOrDefault(f => f != null && f.GetType() == ssaoType);
            ScriptableRendererFeature feat = existing;
            if (feat == null)
            {
                feat = ScriptableObject.CreateInstance(ssaoType) as ScriptableRendererFeature;
                if (feat == null) return;
                feat.name = "DuelloSSAO";
                AssetDatabase.AddObjectToAsset(feat, rendererData);
                var so = new SerializedObject(rendererData);
                var listProp = so.FindProperty("m_RendererFeatures");
                listProp.InsertArrayElementAtIndex(listProp.arraySize);
                listProp.GetArrayElementAtIndex(listProp.arraySize - 1).objectReferenceValue = feat;
                var mapProp = so.FindProperty("m_RendererFeatureMap");
                if (mapProp != null)
                {
                    mapProp.InsertArrayElementAtIndex(mapProp.arraySize);
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feat, out _, out long localId);
                    mapProp.GetArrayElementAtIndex(mapProp.arraySize - 1).longValue = localId;
                }
                so.ApplyModifiedProperties();
            }

            // SSAO ayarlari (Downsample acik -> dusuk GPU maliyeti, guzel derinlik)
            var fso = new SerializedObject(feat);
            var settings = fso.FindProperty("m_Settings");
            if (settings != null)
            {
                SetPropFloat(settings, "Intensity", 0.85f);
                SetPropFloat(settings, "Radius", 0.38f);
                SetPropBool(settings, "Downsample", true);
                SetPropFloat(settings, "DirectLightingStrength", 0.25f);
            }
            fso.ApplyModifiedProperties();
            EditorUtility.SetDirty(feat);
            EditorUtility.SetDirty(rendererData);
            Debug.Log("[DuelloSetup] Screen Space Ambient Occlusion (SSAO) aktif edildi.");
        }

        static void SetPropFloat(SerializedProperty parent, string name, float val)
        {
            var p = parent.FindPropertyRelative(name);
            if (p != null) p.floatValue = val;
        }
        static void SetPropBool(SerializedProperty parent, string name, bool val)
        {
            var p = parent.FindPropertyRelative(name);
            if (p != null) p.boolValue = val;
        }

        // ---------------------------------------------------------------- 2. Dokular & Materyaller
        static void ConfigurePolyHavenTextures()
        {
            var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { PhRoot });
            foreach (var g in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(g);
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) continue;
                bool dirty = false;
                string low = path.ToLowerInvariant();
                if (low.Contains("nor_gl") && imp.textureType != TextureImporterType.NormalMap)
                {
                    imp.textureType = TextureImporterType.NormalMap;
                    dirty = true;
                }
                if ((low.Contains("twig") || low.Contains("leaf") || low.Contains("leaves") || low.Contains("frond") || low.Contains("needle")) && !imp.alphaIsTransparency)
                {
                    imp.alphaIsTransparency = true;
                    dirty = true;
                }
                if (low.EndsWith("sky.hdr") && imp.maxTextureSize < 2048)
                {
                    imp.maxTextureSize = 2048;
                    imp.wrapMode = TextureWrapMode.Clamp;
                    dirty = true;
                }
                else if (!low.EndsWith("sky.hdr") && imp.maxTextureSize > 1024 && low.Contains("/models/"))
                {
                    imp.maxTextureSize = 1024;
                    dirty = true;
                }
                if (dirty) imp.SaveAndReimport();
            }
        }

        static Dictionary<string, Material> CreateSharedMaterials()
        {
            var dict = new Dictionary<string, Material>();
            string[] ids = { "castle_brick_07", "medieval_blocks_02", "mossy_stone_wall", "medieval_wood", "cobblestone_floor_01", "rock_face", "reed_roof_04" };
            foreach (var id in ids)
            {
                string mPath = $"{MatDir}/{id}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(mPath);
                if (mat == null)
                {
                    mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    string dir = $"{PhRoot}/Textures/{id}";
                    AssignPbrTextures(mat,
                        AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{id}_Diffuse.jpg"),
                        AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{id}_nor_gl.jpg"),
                        AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{id}_AO.jpg"),
                        0.18f, 0f);
                    if (id == "cobblestone_floor_01") mat.SetTextureScale("_BaseMap", new Vector2(10, 10));
                    else if (id.Contains("castle") || id.Contains("medieval_blocks")) mat.SetTextureScale("_BaseMap", new Vector2(2, 2));
                    AssetDatabase.CreateAsset(mat, mPath);
                }
                dict[id] = mat;
            }
            // Sancak materyalleri
            dict["banner_red"] = CreateColorMat("BannerRed", new Color(0.55f, 0.08f, 0.08f), 0.1f, 0f);
            dict["banner_blue"] = CreateColorMat("BannerBlue", new Color(0.10f, 0.22f, 0.48f), 0.1f, 0f);
            dict["iron_dark"] = CreateColorMat("IronDark", new Color(0.22f, 0.23f, 0.25f), 0.55f, 0.8f);
            return dict;
        }

        static Material CreateColorMat(string name, Color col, float smoothness, float metallic)
        {
            string p = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                m.SetColor("_BaseColor", col);
                m.SetFloat("_Smoothness", smoothness);
                m.SetFloat("_Metallic", metallic);
                AssetDatabase.CreateAsset(m, p);
            }
            return m;
        }

        static void AssignPbrTextures(Material mat, Texture2D diff, Texture2D norm, Texture2D ao, float smoothness, float metallic)
        {
            if (diff != null) mat.SetTexture("_BaseMap", diff);
            if (norm != null) { mat.SetTexture("_BumpMap", norm); mat.EnableKeyword("_NORMALMAP"); }
            if (ao != null) mat.SetTexture("_OcclusionMap", ao);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            mat.enableInstancing = true;
        }

        static void RemapPolyHavenModels()
        {
            string modelsDir = PhRoot + "/Models";
            if (!Directory.Exists(modelsDir)) return;
            var urpLit = Shader.Find("Universal Render Pipeline/Lit");

            foreach (var sub in Directory.GetDirectories(modelsDir))
            {
                string id = Path.GetFileName(sub);
                string fbxPath = $"{modelsDir}/{id}/{id}.fbx".Replace("\\", "/");
                var imp = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                if (imp == null) continue;

                string texDir = $"{modelsDir}/{id}/textures";
                bool isMetal = id.Contains("saber") || id.Contains("katana") || id.Contains("mace") || id.Contains("dagger") || id.Contains("shield") || id.Contains("axe");
                bool isFoliageModel = id.Contains("fern") || id.Contains("grass") || id.Contains("shrub") || id.Contains("sapling") || id.Contains("tree");

                var objs = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
                bool remapped = false;
                foreach (var o in objs)
                {
                    if (o is not Material m) continue;
                    string mLow = m.name.ToLowerInvariant();
                    bool matIsLeaf = isFoliageModel && (mLow.Contains("leaf") || mLow.Contains("leaves") || mLow.Contains("twig") || mLow.Contains("needle") || mLow.Contains("frond") || mLow.Contains("branch") || mLow.Contains("foliage") || !mLow.Contains("bark") && !mLow.Contains("trunk"));

                    // Materyal adina en uygun dokuyu bul (orn. bark vs leaves)
                    string hint = mLow.Contains("bark") || mLow.Contains("trunk") ? "bark"
                                : mLow.Contains("leaf") || mLow.Contains("leaves") ? "leaf"
                                : mLow.Contains("twig") || mLow.Contains("branch") ? "twig" : "";

                    Texture2D diff = (!string.IsNullOrEmpty(hint) ? FindTex(texDir, hint, "diff") : null) ?? FindTex(texDir, "diff");
                    Texture2D norm = (!string.IsNullOrEmpty(hint) ? FindTex(texDir, hint, "nor_gl") : null) ?? FindTex(texDir, "nor_gl");
                    Texture2D ao = (!string.IsNullOrEmpty(hint) ? FindTex(texDir, hint, "ao") : null) ?? FindTex(texDir, "ao");

                    string safeName = string.Join("_", m.name.Split(Path.GetInvalidFileNameChars()));
                    string mPath = $"{MatDir}/PH_{id}_{safeName}.mat";
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(mPath);
                    if (mat == null)
                    {
                        mat = new Material(urpLit);
                        AssignPbrTextures(mat, diff, norm, ao, isMetal ? 0.65f : 0.22f, isMetal ? 0.55f : 0f);
                        if (matIsLeaf)
                        {
                            mat.SetFloat("_AlphaClip", 1f);
                            mat.SetFloat("_Cutoff", 0.35f);
                            mat.SetFloat("_Cull", 0f);
                            mat.EnableKeyword("_ALPHATEST_ON");
                        }
                        AssetDatabase.CreateAsset(mat, mPath);
                    }
                    imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), mat);
                    remapped = true;
                }
                if (remapped) imp.SaveAndReimport();
            }
        }

        static Texture2D FindTex(string folder, params string[] keywords)
        {
            if (!Directory.Exists(folder)) return null;
            foreach (var f in Directory.GetFiles(folder))
            {
                if (f.EndsWith(".meta")) continue;
                string name = Path.GetFileName(f).ToLowerInvariant();
                if (keywords.All(k => name.Contains(k)))
                {
                    var t = AssetDatabase.LoadAssetAtPath<Texture2D>(f.Replace("\\", "/"));
                    if (t != null) return t;
                }
            }
            return null;
        }

        // ---------------------------------------------------------------- 3. Uzun Buyuk Cam & Orman Agaclari (golgeli + yuksek FPS!)
        static GameObject[] CreateRealTreePrefabs()
        {
            var list = new List<GameObject>();
            var t1 = BuildScaledTreePrefab("fir_sapling", 18.5f, "Tree_TallPine");      // Uzun dev cam!
            if (t1 != null) list.Add(t1);
            var t2 = BuildScaledTreePrefab("fir_sapling", 13.5f, "Tree_MedPine");
            if (t2 != null) list.Add(t2);
            var t3 = BuildScaledTreePrefab("island_tree_02", 15.5f, "Tree_BigBroad");   // Genis golgeli agac
            if (t3 != null) list.Add(t3);
            return list.ToArray();
        }

        static GameObject BuildScaledTreePrefab(string modelId, float targetHeight, string outName)
        {
            string outPath = $"{PrefabDir}/{outName}.prefab";
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{PhRoot}/Models/{modelId}/{modelId}.fbx");
            if (fbx == null) return null;

            var root = new GameObject(outName);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, root.transform);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;

            var b = ComputeWorldBounds(inst);
            if (b.size.y > 0.05f)
            {
                float sc = targetHeight / b.size.y;
                inst.transform.localScale = Vector3.one * sc;
                inst.transform.localPosition = new Vector3(-b.center.x * sc, -b.min.y * sc - 0.15f, -b.center.z * sc);
            }
            foreach (var c in inst.GetComponentsInChildren<Collider>()) UnityEngine.Object.DestroyImmediate(c);
            var col = root.AddComponent<CapsuleCollider>();
            col.radius = 0.65f; col.height = targetHeight * 0.8f; col.center = new Vector3(0, targetHeight * 0.4f, 0);

            // Unity Terrain Tree sistemi + agresif mesafe culling (RX 580'de yuksek FPS!)
            var lod = root.AddComponent<LODGroup>();
            var rends = root.GetComponentsInChildren<Renderer>();
            foreach (var r in rends) r.shadowCastingMode = ShadowCastingMode.On;
            lod.SetLODs(new[] { new LOD(0.06f, rends) });   // uzaktaki kucuk agaclar cizilmez (cull)
            lod.RecalculateBounds();

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, outPath);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        // ---------------------------------------------------------------- 4. Silahlar & Player Prefab
        static GameObject[] CreateWeaponPrefabs()
        {
            var list = new GameObject[WeaponLibrary.All.Length];
            for (int i = 0; i < WeaponLibrary.All.Length; i++)
            {
                var w = WeaponLibrary.All[i];
                list[i] = CreateNormalizedModelPrefab(w.ModelId, w.Length, new Vector3(0, 0, w.Length * 0.38f), "Weapon_" + w.ModelId, false);
            }
            return list;
        }

        static GameObject CreateNormalizedModelPrefab(string modelId, float targetLength, Vector3 localOffset, string outName, bool isShield)
        {
            string outPath = $"{PrefabDir}/{outName}.prefab";
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{PhRoot}/Models/{modelId}/{modelId}.fbx");
            if (fbx == null) return null;

            var root = new GameObject(outName);
            var pivot = new GameObject("Pivot");
            pivot.transform.SetParent(root.transform, false);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, pivot.transform);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;

            var b = ComputeWorldBounds(inst);
            var sz = b.size;
            float maxDim = Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z));
            if (maxDim > 1e-5f)
            {
                // Merkezle
                inst.transform.localPosition = -b.center;
                float scale = targetLength / maxDim;
                pivot.transform.localScale = Vector3.one * scale;
                if (!isShield)
                {
                    // En uzun ekseni Z ileri eksenine dondur
                    if (sz.y >= sz.x && sz.y >= sz.z) pivot.transform.localRotation = Quaternion.Euler(90, 0, 0);
                    else if (sz.x >= sz.y && sz.x >= sz.z) pivot.transform.localRotation = Quaternion.Euler(0, 90, 0);
                }
                pivot.transform.localPosition = localOffset;
            }
            foreach (var c in inst.GetComponentsInChildren<Collider>()) UnityEngine.Object.DestroyImmediate(c);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, outPath);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        static Bounds ComputeWorldBounds(GameObject go)
        {
            var rends = go.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0) return new Bounds(Vector3.zero, Vector3.one);
            var b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
            return b;
        }

        static GameObject CreatePlayerPrefab(GameObject[] weapons, GameObject shield)
        {
            string path = PrefabDir + "/Player.prefab";
            var go = new GameObject("Player");
            go.AddComponent<NetworkObject>();
            go.AddComponent<OwnerNetworkTransform>();
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.35f; cc.center = new Vector3(0, 0.9f, 0); cc.stepOffset = 0.45f;
            go.AddComponent<PlayerMotor>();
            go.AddComponent<Health>();
            go.AddComponent<CombatController>();
            var vis = go.AddComponent<CharacterVisual>();
            vis.WeaponPrefabs = weapons;
            vis.ShieldPrefab = shield;

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
            AttachMixamoToPlayer(prefab);
            return prefab;
        }

        static void AttachMixamoToPlayer(GameObject playerPrefab)
        {
            if (!Directory.Exists(MixamoRoot)) return;
            var fbxs = Directory.GetFiles(MixamoRoot, "*.fbx", SearchOption.AllDirectories);
            if (fbxs.Length == 0) return;

            string charPath = (fbxs.FirstOrDefault(f => Path.GetFileName(f).ToLowerInvariant().Contains("paladin"))
                ?? fbxs.OrderByDescending(f => new FileInfo(f).Length).First()).Replace("\\", "/");
            var charImp = AssetImporter.GetAtPath(charPath) as ModelImporter;
            Avatar paladinAvatar = null;

            if (charImp != null)
            {
                bool dirty = false;
                if (charImp.animationType != ModelImporterAnimationType.Human)
                {
                    charImp.animationType = ModelImporterAnimationType.Human;
                    charImp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    dirty = true;
                }
                string texOut = GenRoot + "/MixamoTextures";
                Directory.CreateDirectory(texOut);
                charImp.ExtractTextures(texOut);
                if (dirty) charImp.SaveAndReimport();
                else AssetDatabase.ImportAsset(charPath, ImportAssetOptions.ForceUpdate);

                AssetDatabase.Refresh();
                // Mixamo'dan cikan Normal Map dokularini NormalMap tipine cevir (yoksa zirh simsiyah/yamali gorunur!)
                foreach (var f in Directory.GetFiles(texOut))
                {
                    if (f.EndsWith(".meta")) continue;
                    string fl = f.ToLowerInvariant();
                    if (fl.Contains("normal") || fl.Contains("_nm") || fl.Contains("bump"))
                    {
                        var ti = AssetImporter.GetAtPath(f.Replace("\\", "/")) as TextureImporter;
                        if (ti != null && ti.textureType != TextureImporterType.NormalMap)
                        {
                            ti.textureType = TextureImporterType.NormalMap;
                            ti.SaveAndReimport();
                        }
                    }
                }

                var urpLit = Shader.Find("Universal Render Pipeline/Lit");
                bool remapped = false;
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(charPath))
                {
                    if (o is Avatar av) paladinAvatar = av;
                    if (o is Material m)
                    {
                        string mp = $"{MatDir}/Mixamo_{m.name}.mat";
                        var um = new Material(urpLit);
                        var mainTex = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                        if (mainTex == null) mainTex = FindTex(texOut, "diffuse") ?? FindTex(texOut, "albedo") ?? FindTex(texOut, "color");
                        var bumpTex = m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null;
                        if (bumpTex == null) bumpTex = FindTex(texOut, "normal") ?? FindTex(texOut, "_nm");
                        AssignPbrTextures(um, mainTex as Texture2D, bumpTex as Texture2D, null, 0.52f, 0.45f);
                        if (mainTex == null) um.SetColor("_BaseColor", m.color);
                        var existing = AssetDatabase.LoadAssetAtPath<Material>(mp);
                        if (existing != null) AssetDatabase.DeleteAsset(mp);
                        AssetDatabase.CreateAsset(um, mp);
                        charImp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), um);
                        remapped = true;
                    }
                }
                if (remapped) charImp.SaveAndReimport();
                paladinAvatar = AssetDatabase.LoadAllAssetsAtPath(charPath).OfType<Avatar>().FirstOrDefault();
            }

            var acPath = GenRoot + "/PlayerAnimator.controller";
            var ac = AnimatorController.CreateAnimatorControllerAtPath(acPath);
            ac.AddParameter("MoveX", AnimatorControllerParameterType.Float);
            ac.AddParameter("MoveZ", AnimatorControllerParameterType.Float);
            ac.AddParameter("Crouch", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Dead", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Block", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("AttackDir", AnimatorControllerParameterType.Int);
            ac.AddParameter("Kick", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("ShootBow", AnimatorControllerParameterType.Trigger);
            var layer = ac.layers[0];
            layer.iKPass = false;
            ac.layers = new[] { layer };

            var tree = new BlendTree { name = "Locomotion", blendType = BlendTreeType.FreeformDirectional2D, blendParameter = "MoveX", blendParameterY = "MoveZ" };
            AssetDatabase.AddObjectToAsset(tree, ac);
            var locoState = layer.stateMachine.AddState("Locomotion");
            locoState.motion = tree;
            layer.stateMachine.defaultState = locoState;

            AnimationClip FindClip(bool loop, params string[] exactOrContains)
            {
                // Once tam eslesme ara, sonra iceren ara
                for (int pass = 0; pass < 2; pass++)
                {
                    foreach (var key in exactOrContains)
                    {
                        foreach (var f in fbxs)
                        {
                            string p = f.Replace("\\", "/");
                            if (p == charPath) continue;
                            string low = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
                            bool match = pass == 0 ? (low == key) : low.Contains(key);
                            if (!match) continue;
                            var imp = AssetImporter.GetAtPath(p) as ModelImporter;
                            if (imp != null)
                            {
                                bool needReimport = false;
                                if (imp.animationType != ModelImporterAnimationType.Human)
                                {
                                    imp.animationType = ModelImporterAnimationType.Human;
                                    needReimport = true;
                                }
                                if (paladinAvatar != null && (imp.avatarSetup != ModelImporterAvatarSetup.CopyFromOther || imp.sourceAvatar != paladinAvatar))
                                {
                                    imp.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                                    imp.sourceAvatar = paladinAvatar;
                                    needReimport = true;
                                }
                                var clips = imp.clipAnimations;
                                if (clips == null || clips.Length == 0) clips = imp.defaultClipAnimations;
                                for (int i = 0; i < clips.Length; i++)
                                {
                                    if (loop && !clips[i].loopTime) { clips[i].loopTime = true; needReimport = true; }
                                    if (!clips[i].lockRootPositionXZ) { clips[i].lockRootPositionXZ = true; clips[i].keepOriginalPositionXZ = true; needReimport = true; }
                                    if (!clips[i].lockRootHeightY) { clips[i].lockRootHeightY = true; clips[i].keepOriginalPositionY = true; needReimport = true; }
                                    if (!clips[i].lockRootRotation) { clips[i].lockRootRotation = true; clips[i].keepOriginalOrientation = true; needReimport = true; }
                                }
                                imp.clipAnimations = clips;
                                if (needReimport) imp.SaveAndReimport();
                            }
                            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(p))
                                if (o is AnimationClip c && !c.name.StartsWith("__preview__")) return c;
                        }
                    }
                }
                return null;
            }

            var idle = FindClip(true, "sword and shield idle", "idle");
            var walk = FindClip(true, "sword and shield walk", "walk");
            var walkBack = FindClip(true, "sword and shield walk (2)", "sword and shield walk");
            var run = FindClip(true, "sword and shield run", "run");
            var strafeL = FindClip(true, "sword and shield strafe", "strafe");
            var strafeR = FindClip(true, "sword and shield strafe (2)", "strafe");
            var crouchIdle = FindClip(true, "sword and shield crouch idle", "crouch idle");
            var blockIdle = FindClip(true, "sword and shield block idle", "sword and shield block");
            var slashRight = FindClip(false, "sword and shield slash", "slash");
            var slashLeft = FindClip(false, "sword and shield slash (2)", "sword and shield slash");
            var slashUp = FindClip(false, "sword and shield slash (3)", "sword and shield attack (2)", "sword and shield slash");
            var slashDown = FindClip(false, "sword and shield attack", "sword and shield slash (4)");
            var kickClip = FindClip(false, "sword and shield kick", "kick");
            var impactClip = FindClip(false, "sword and shield impact", "impact");
            var bowShootClip = FindClip(false, "sword and shield casting", "draw sword 1", "sword and shield power up");
            var death = FindClip(false, "sword and shield death", "death");

            if (idle != null) tree.AddChild(idle, Vector2.zero);
            if (walk != null) tree.AddChild(walk, new Vector2(0, 0.58f));
            if (run != null) tree.AddChild(run, new Vector2(0, 1.0f));
            if (walkBack != null) tree.AddChild(walkBack, new Vector2(0, -0.6f));
            if (strafeL != null) tree.AddChild(strafeL, new Vector2(-0.85f, 0));
            if (strafeR != null) tree.AddChild(strafeR, new Vector2(0.85f, 0));

            // Gercek Mixamo 4 yonlu kilic savurma animasyonlari!
            void AddAttackState(string sName, AnimationClip clip, int dirVal)
            {
                if (clip == null) return;
                var st = layer.stateMachine.AddState(sName);
                st.motion = clip;
                st.speed = 1.35f;
                var tr = layer.stateMachine.AddAnyStateTransition(st);
                tr.AddCondition(AnimatorConditionMode.If, 0, "Attack");
                tr.AddCondition(AnimatorConditionMode.Equals, dirVal, "AttackDir");
                tr.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
                tr.hasExitTime = false; tr.duration = 0.08f; tr.canTransitionToSelf = false;
                var back = st.AddTransition(locoState);
                back.hasExitTime = true; back.exitTime = 0.82f; back.duration = 0.14f;
            }
            AddAttackState("Attack_Up", slashUp, 0);
            AddAttackState("Attack_Down", slashDown, 1);
            AddAttackState("Attack_Left", slashLeft, 2);
            AddAttackState("Attack_Right", slashRight, 3);

            if (blockIdle != null)
            {
                var bs = layer.stateMachine.AddState("Block");
                bs.motion = blockIdle;
                var tb1 = locoState.AddTransition(bs); tb1.AddCondition(AnimatorConditionMode.If, 0, "Block"); tb1.hasExitTime = false; tb1.duration = 0.1f;
                var tb2 = bs.AddTransition(locoState); tb2.AddCondition(AnimatorConditionMode.IfNot, 0, "Block"); tb2.hasExitTime = false; tb2.duration = 0.12f;
            }
            if (kickClip != null)
            {
                var ks = layer.stateMachine.AddState("Kick"); ks.motion = kickClip; ks.speed = 1.3f;
                var tk = layer.stateMachine.AddAnyStateTransition(ks); tk.AddCondition(AnimatorConditionMode.If, 0, "Kick"); tk.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead"); tk.hasExitTime = false; tk.duration = 0.08f;
                var kb = ks.AddTransition(locoState); kb.hasExitTime = true; kb.exitTime = 0.85f; kb.duration = 0.12f;
            }
            if (impactClip != null)
            {
                var hs = layer.stateMachine.AddState("Impact"); hs.motion = impactClip;
                var th = layer.stateMachine.AddAnyStateTransition(hs); th.AddCondition(AnimatorConditionMode.If, 0, "Hit"); th.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead"); th.hasExitTime = false; th.duration = 0.06f;
                var hb = hs.AddTransition(locoState); hb.hasExitTime = true; hb.exitTime = 0.8f; hb.duration = 0.14f;
            }
            if (bowShootClip != null)
            {
                var bs = layer.stateMachine.AddState("BowShoot"); bs.motion = bowShootClip; bs.speed = 1.4f;
                var tb = layer.stateMachine.AddAnyStateTransition(bs); tb.AddCondition(AnimatorConditionMode.If, 0, "ShootBow"); tb.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead"); tb.hasExitTime = false; tb.duration = 0.08f;
                var bb = bs.AddTransition(locoState); bb.hasExitTime = true; bb.exitTime = 0.85f; bb.duration = 0.14f;
            }
            if (crouchIdle != null)
            {
                var cs = layer.stateMachine.AddState("Crouch");
                cs.motion = crouchIdle;
                var t1 = locoState.AddTransition(cs); t1.AddCondition(AnimatorConditionMode.If, 0, "Crouch"); t1.hasExitTime = false; t1.duration = 0.15f;
                var t2 = cs.AddTransition(locoState); t2.AddCondition(AnimatorConditionMode.IfNot, 0, "Crouch"); t2.hasExitTime = false; t2.duration = 0.15f;
            }
            if (death != null)
            {
                var ds = layer.stateMachine.AddState("Death");
                ds.motion = death;
                var td = layer.stateMachine.AddAnyStateTransition(ds); td.AddCondition(AnimatorConditionMode.If, 0, "Dead"); td.hasExitTime = false; td.canTransitionToSelf = false; td.duration = 0.15f;
                var tr = ds.AddTransition(locoState); tr.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead"); tr.hasExitTime = false; tr.duration = 0.2f;
            }

            var charAsset = AssetDatabase.LoadAssetAtPath<GameObject>(charPath);
            if (charAsset == null) return;
            using (var scope = new PrefabUtility.EditPrefabContentsScope(AssetDatabase.GetAssetPath(playerPrefab)))
            {
                var root = scope.prefabContentsRoot;
                var old = root.transform.Find("Visual");
                if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(charAsset, root.transform);
                inst.name = "Visual";
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                var anim = inst.GetComponentInChildren<Animator>();
                if (anim != null)
                {
                    anim.runtimeAnimatorController = ac;
                    anim.avatar = paladinAvatar;
                    anim.applyRootMotion = false;
                    anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }
                foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    smr.updateWhenOffscreen = true;
                var vis = root.GetComponent<CharacterVisual>();
                if (vis != null) vis.VisualRoot = inst.transform;
            }
            Debug.Log("[DuelloSetup] Mixamo Paladin & Avatar eslestirildi: " + charPath);
        }

        static GameObject CreateSoldierPrefab(GameObject swordPrefab, GameObject axePrefab, GameObject shieldPrefab)
        {
            string path = PrefabDir + "/ArmySoldier.prefab";
            var go = new GameObject("ArmySoldier");
            go.AddComponent<NetworkObject>();
            go.AddComponent<Unity.Netcode.Components.NetworkTransform>();
            var sol = go.AddComponent<ArmySoldier>();
            sol.WeaponPrefab = swordPrefab;
            sol.AxePrefab = axePrefab;
            sol.BowPrefab = CreateNormalizedGlbPrefab("Assets/ThirdParty/Weapons/Bow_Wooden.glb", 1.25f, "Weapon_Bow");
            sol.ShieldPrefab = shieldPrefab;

            // Paladin modelini ve ayni AnimatorController'i ekle
            var charAsset = AssetDatabase.LoadAssetAtPath<GameObject>(MixamoRoot + "/Paladin J Nordstrom.fbx");
            var ac = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(GenRoot + "/PlayerAnimator.controller");
            var paladinAvatar = AssetDatabase.LoadAllAssetsAtPath(MixamoRoot + "/Paladin J Nordstrom.fbx").OfType<Avatar>().FirstOrDefault();
            if (charAsset != null)
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(charAsset, go.transform);
                inst.name = "Visual";
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                var anim = inst.GetComponentInChildren<Animator>();
                if (anim != null)
                {
                    anim.runtimeAnimatorController = ac;
                    anim.avatar = paladinAvatar;
                    anim.applyRootMotion = false;
                    anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }
                foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    smr.updateWhenOffscreen = true;
            }

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
            return prefab;
        }

        static GameObject CreateNormalizedGlbPrefab(string assetPath, float targetHeight, string outName)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (src == null) return null;
            string outPath = $"{PrefabDir}/{outName}.prefab";
            var root = new GameObject(outName);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(src, root.transform);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            var b = ComputeWorldBounds(inst);
            float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (maxDim > 1e-4f)
            {
                float sc = targetHeight / maxDim;
                inst.transform.localScale = Vector3.one * sc;
                inst.transform.localPosition = -b.center * sc;
            }
            foreach (var c in inst.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, outPath);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        static GameObject CreateArcherPrefab()
        {
            string erikaPath = MixamoRoot + "/Erika Archer With Bow Arrow.fbx";
            if (!File.Exists(erikaPath)) return null;

            var charImp = AssetImporter.GetAtPath(erikaPath) as ModelImporter;
            Avatar erikaAvatar = null;
            if (charImp != null)
            {
                bool dirty = false;
                if (charImp.animationType != ModelImporterAnimationType.Human)
                {
                    charImp.animationType = ModelImporterAnimationType.Human;
                    charImp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    dirty = true;
                }
                string texOut = GenRoot + "/ErikaTextures";
                Directory.CreateDirectory(texOut);
                charImp.ExtractTextures(texOut);
                if (dirty) charImp.SaveAndReimport();
                else AssetDatabase.ImportAsset(erikaPath, ImportAssetOptions.ForceUpdate);

                AssetDatabase.Refresh();
                foreach (var f in Directory.GetFiles(texOut))
                {
                    if (f.EndsWith(".meta")) continue;
                    string fl = f.ToLowerInvariant();
                    if (fl.Contains("normal") || fl.Contains("_nm") || fl.Contains("bump"))
                    {
                        var ti = AssetImporter.GetAtPath(f.Replace("\\", "/")) as TextureImporter;
                        if (ti != null && ti.textureType != TextureImporterType.NormalMap)
                        {
                            ti.textureType = TextureImporterType.NormalMap;
                            ti.SaveAndReimport();
                        }
                    }
                }
                var urpLit = Shader.Find("Universal Render Pipeline/Lit");
                Texture2D LoadET(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{texOut}/{file}");

                Material MakeErikaMat(string matName, string diffFile, string normFile, bool alphaClip = false)
                {
                    string mp = $"{MatDir}/{matName}.mat";
                    if (AssetDatabase.LoadAssetAtPath<Material>(mp) != null) AssetDatabase.DeleteAsset(mp);
                    var um = new Material(urpLit);
                    var diff = LoadET(diffFile);
                    var norm = !string.IsNullOrEmpty(normFile) ? LoadET(normFile) : null;
                    AssignPbrTextures(um, diff, norm, null, 0.28f, 0.05f);
                    if (alphaClip) { um.SetFloat("_AlphaClip", 1f); um.SetFloat("_Cutoff", 0.4f); um.EnableKeyword("_ALPHATEST_ON"); }
                    AssetDatabase.CreateAsset(um, mp);
                    return um;
                }

                var mCloth = MakeErikaMat("Erika_Akai_MAT1", "Erika_Archer_Clothes_diffuse.png", "Erika_Archer_Clothes_normal.png");
                var mBody  = MakeErikaMat("Erika_Body_MAT1", "FemaleFitA_Body_diffuse.png", "FemaleFitA_StdNM.png");
                var mBow   = MakeErikaMat("Erika_Bow_MAT", "Bow_DIFF.jpg", "Bow_NM.jpg");
                var mArrow = MakeErikaMat("Erika_Arrow_MAT", "Arrow_DIFF.png", "Arrow_NM.jpg");
                var mLash  = MakeErikaMat("Erika_EyeSpec_MAT1", "FemaleFitA_eyelash_diffuse.png", null, true);

                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(erikaPath))
                    if (o is Avatar av) erikaAvatar = av;
                erikaAvatar = AssetDatabase.LoadAllAssetsAtPath(erikaPath).OfType<Avatar>().FirstOrDefault();
            }

            // Gercek Longbow Aiming Pack AnimatorController
            string acPath = GenRoot + "/ArcherAnimator.controller";
            var ac = AnimatorController.CreateAnimatorControllerAtPath(acPath);
            ac.AddParameter("MoveX", AnimatorControllerParameterType.Float);
            ac.AddParameter("MoveZ", AnimatorControllerParameterType.Float);
            ac.AddParameter("Block", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Dead", AnimatorControllerParameterType.Bool);
            ac.AddParameter("ShootBow", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("AttackDir", AnimatorControllerParameterType.Int);
            ac.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            var layer = ac.layers[0];

            string bowDir = MixamoRoot + "/Longbow Aiming Pack";
            var allFbxs = Directory.Exists(bowDir) ? Directory.GetFiles(bowDir, "*.fbx", SearchOption.AllDirectories) : Array.Empty<string>();
            var animFbxs = Directory.GetFiles(MixamoRoot, "*.fbx", SearchOption.AllDirectories);

            AnimationClip LoadBowClip(bool loop, params string[] keys)
            {
                foreach (var src in new[] { allFbxs, animFbxs })
                    foreach (var key in keys)
                        foreach (var f in src)
                        {
                            string p = f.Replace("\\", "/");
                            if (p == erikaPath) continue;
                            string low = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
                            if (!low.Contains(key)) continue;
                            var imp = AssetImporter.GetAtPath(p) as ModelImporter;
                            if (imp != null)
                            {
                                bool nr = false;
                                if (imp.animationType != ModelImporterAnimationType.Human) { imp.animationType = ModelImporterAnimationType.Human; nr = true; }
                                if (erikaAvatar != null && (imp.avatarSetup != ModelImporterAvatarSetup.CopyFromOther || imp.sourceAvatar != erikaAvatar))
                                { imp.avatarSetup = ModelImporterAvatarSetup.CopyFromOther; imp.sourceAvatar = erikaAvatar; nr = true; }
                                var clips = imp.clipAnimations;
                                if (clips == null || clips.Length == 0) clips = imp.defaultClipAnimations;
                                for (int i = 0; i < clips.Length; i++)
                                {
                                    if (loop && !clips[i].loopTime) { clips[i].loopTime = true; nr = true; }
                                    if (!clips[i].lockRootPositionXZ) { clips[i].lockRootPositionXZ = true; clips[i].keepOriginalPositionXZ = true; nr = true; }
                                    if (!clips[i].lockRootHeightY) { clips[i].lockRootHeightY = true; clips[i].keepOriginalPositionY = true; nr = true; }
                                    if (!clips[i].lockRootRotation) { clips[i].lockRootRotation = true; clips[i].keepOriginalOrientation = true; nr = true; }
                                }
                                imp.clipAnimations = clips;
                                if (nr) imp.SaveAndReimport();
                            }
                            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(p))
                                if (o is AnimationClip c && !c.name.StartsWith("__preview__")) return c;
                        }
                return null;
            }

            var idle = LoadBowClip(true, "standing aim overdraw", "standing idle 01");
            var walkF = LoadBowClip(true, "standing aim walk forward");
            var walkB = LoadBowClip(true, "standing aim walk back");
            var walkL = LoadBowClip(true, "standing aim walk left");
            var walkR = LoadBowClip(true, "standing aim walk right");
            var shoot = LoadBowClip(false, "standing aim recoil", "standing draw arrow");
            var death = LoadBowClip(false, "sword and shield death", "death");

            var tree = new BlendTree { name = "ArcherLoco", blendType = BlendTreeType.FreeformDirectional2D, blendParameter = "MoveX", blendParameterY = "MoveZ" };
            AssetDatabase.AddObjectToAsset(tree, ac);
            var loco = layer.stateMachine.AddState("Locomotion");
            loco.motion = tree;
            layer.stateMachine.defaultState = loco;
            if (idle != null) tree.AddChild(idle, Vector2.zero);
            if (walkF != null) tree.AddChild(walkF, new Vector2(0, 1));
            if (walkB != null) tree.AddChild(walkB, new Vector2(0, -1));
            if (walkL != null) tree.AddChild(walkL, new Vector2(-1, 0));
            if (walkR != null) tree.AddChild(walkR, new Vector2(1, 0));

            if (shoot != null)
            {
                var shState = layer.stateMachine.AddState("BowShoot"); shState.motion = shoot; shState.speed = 1.15f;
                var tr = layer.stateMachine.AddAnyStateTransition(shState); tr.AddCondition(AnimatorConditionMode.If, 0, "ShootBow"); tr.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead"); tr.hasExitTime = false; tr.duration = 0.08f;
                var bk = shState.AddTransition(loco); bk.hasExitTime = true; bk.exitTime = 0.88f; bk.duration = 0.14f;
            }
            if (death != null)
            {
                var ds = layer.stateMachine.AddState("Death"); ds.motion = death;
                var td = layer.stateMachine.AddAnyStateTransition(ds); td.AddCondition(AnimatorConditionMode.If, 0, "Dead"); td.hasExitTime = false; td.canTransitionToSelf = false; td.duration = 0.15f;
            }

            string path = PrefabDir + "/ArcherSoldier.prefab";
            var go = new GameObject("ArcherSoldier");
            go.AddComponent<NetworkObject>();
            go.AddComponent<Unity.Netcode.Components.NetworkTransform>();
            go.AddComponent<ArmySoldier>();

            var erikaAsset = AssetDatabase.LoadAssetAtPath<GameObject>(erikaPath);
            if (erikaAsset != null)
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(erikaAsset, go.transform);
                inst.name = "Visual";
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                var anim = inst.GetComponentInChildren<Animator>();
                if (anim != null)
                {
                    anim.runtimeAnimatorController = ac;
                    anim.avatar = erikaAvatar;
                    anim.applyRootMotion = false;
                    anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }
                foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    smr.updateWhenOffscreen = true;

                // Erika Archer'in bembeyaz kalmamasi icin dokulu URP materyallerini dogrudan renderer'lara ata!
                var erikaMats = new Dictionary<string, Material>();
                foreach (var mp in Directory.GetFiles(MatDir, "Erika_*.mat"))
                {
                    var loaded = AssetDatabase.LoadAssetAtPath<Material>(mp.Replace("\\", "/"));
                    if (loaded != null) erikaMats[loaded.name.ToLowerInvariant()] = loaded;
                }
                foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        string rName = (r.name + "_" + (mats[i] != null ? mats[i].name : "")).ToLowerInvariant();
                        Material pick = null;
                        if (rName.Contains("bow") && erikaMats.TryGetValue("erika_bow_mat", out var mb)) pick = mb;
                        else if (rName.Contains("arrow") && erikaMats.TryGetValue("erika_arrow_mat", out var ma)) pick = ma;
                        else if ((rName.Contains("body") || rName.Contains("head") || rName.Contains("face")) && erikaMats.TryGetValue("erika_body_mat1", out var mbody)) pick = mbody;
                        else if ((rName.Contains("eye") || rName.Contains("lash")) && erikaMats.TryGetValue("erika_eyespec_mat1", out var me)) pick = me;
                        else if (erikaMats.TryGetValue("erika_akai_mat1", out var mcloth)) pick = mcloth;
                        if (pick != null) mats[i] = pick;
                    }
                    r.sharedMaterials = mats;
                }
            }
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
            Debug.Log("[DuelloSetup] Erika Archer + Longbow Aiming Pack baglandi!");
            return prefab;
        }

        static GameObject CreateAnimalPrefab()
        {
            string wolfFbx = "Assets/ThirdParty/Animals/Wolf/fbx/Wolf_with_Animations.fbx";
            string wolfTexDir = "Assets/ThirdParty/Animals/Wolf/fbx/textures";
            string path = PrefabDir + "/WildAnimal.prefab";

            var go = new GameObject("WildAnimal");
            go.AddComponent<NetworkObject>();
            go.AddComponent<Unity.Netcode.Components.NetworkTransform>();
            var wa = go.AddComponent<WildAnimal>();

            if (File.Exists(wolfFbx))
            {
                var imp = AssetImporter.GetAtPath(wolfFbx) as ModelImporter;
                if (imp != null)
                {
                    bool nr = false;
                    if (imp.animationType != ModelImporterAnimationType.Generic) { imp.animationType = ModelImporterAnimationType.Generic; nr = true; }
                    var clips = imp.clipAnimations;
                    if (clips == null || clips.Length == 0) clips = imp.defaultClipAnimations;
                    for (int i = 0; i < clips.Length; i++)
                    {
                        if (!clips[i].loopTime) { clips[i].loopTime = true; nr = true; }
                    }
                    imp.clipAnimations = clips;
                    if (nr) imp.SaveAndReimport();
                }

                // URP/Lit Kurt materyalleri (Body, Fur, Eyes)
                var urpLit = Shader.Find("Universal Render Pipeline/Lit");
                Material MakeWolfMat(string mName, string texFile, float smooth)
                {
                    string mp = $"{MatDir}/{mName}.mat";
                    if (AssetDatabase.LoadAssetAtPath<Material>(mp) != null) AssetDatabase.DeleteAsset(mp);
                    var m = new Material(urpLit);
                    var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{wolfTexDir}/{texFile}");
                    AssignPbrTextures(m, tex, null, null, smooth, 0f);
                    AssetDatabase.CreateAsset(m, mp);
                    return m;
                }
                var mBody = MakeWolfMat("Wolf_Body", "Wolf_Body.jpg", 0.22f);
                var mFur  = MakeWolfMat("Wolf_Fur",  "Wolf_Fur.jpg",  0.18f);
                var mEyes = MakeWolfMat("Wolf_Eyes", "Wolf_Eyes_1.jpg", 0.75f);

                // WolfAnimator.controller (Idle=0, Walk=1, Run=2)
                string acPath = GenRoot + "/WolfAnimator.controller";
                var ac = AnimatorController.CreateAnimatorControllerAtPath(acPath);
                ac.AddParameter("State", AnimatorControllerParameterType.Int);
                var layer = ac.layers[0];

                var allClips = AssetDatabase.LoadAllAssetsAtPath(wolfFbx).OfType<AnimationClip>()
                    .Where(c => !c.name.StartsWith("__preview__")).ToList();
                AnimationClip PickWolfClip(params string[] keys)
                {
                    foreach (var k in keys)
                    {
                        var found = allClips.FirstOrDefault(c => c.name.ToLowerInvariant().Contains(k));
                        if (found != null) return found;
                    }
                    return allClips.FirstOrDefault();
                }

                var idleC = PickWolfClip("idle", "sit", "walk");
                var walkC = PickWolfClip("walk", "creep", "run");
                var runC  = PickWolfClip("run", "gallop", "walk");

                var sIdle = layer.stateMachine.AddState("Idle"); sIdle.motion = idleC;
                var sWalk = layer.stateMachine.AddState("Walk"); sWalk.motion = walkC;
                var sRun  = layer.stateMachine.AddState("Run");  sRun.motion  = runC;
                layer.stateMachine.defaultState = sIdle;

                void Link(AnimatorState from, AnimatorState to, int stateVal)
                {
                    var tr = from.AddTransition(to);
                    tr.AddCondition(AnimatorConditionMode.Equals, stateVal, "State");
                    tr.hasExitTime = false; tr.duration = 0.18f;
                }
                Link(sIdle, sWalk, 1); Link(sIdle, sRun, 2);
                Link(sWalk, sIdle, 0); Link(sWalk, sRun, 2);
                Link(sRun, sIdle, 0);  Link(sRun, sWalk, 1);

                var src = AssetDatabase.LoadAssetAtPath<GameObject>(wolfFbx);
                if (src != null)
                {
                    var vis = new GameObject("Visual");
                    vis.transform.SetParent(go.transform, false);
                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(src, vis.transform);
                    inst.transform.localPosition = Vector3.zero;
                    inst.transform.localRotation = Quaternion.identity;
                    inst.transform.localScale = Vector3.one;

                    // Blender sahnesinden kalan siyah zemin/cerceve (statik MeshRenderer) objelerini SIL, sadece gercek SkinnedMeshRenderer kurt kalsin!
                    foreach (var mr in inst.GetComponentsInChildren<MeshRenderer>(true).ToArray())
                        UnityEngine.Object.DestroyImmediate(mr.gameObject);
                    foreach (var c in inst.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);

                    // Gercekci kurt boyutuna normalize et (ham boyut ~0.01 -> ~115x = ~0.95m omuz yuksekligi!)
                    inst.transform.localScale = Vector3.one * 105f;
                    inst.transform.localPosition = Vector3.zero;

                    // Materyalleri dogrudan ata (beyaz kalmasin!)
                    foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                    {
                        var mats = r.sharedMaterials;
                        for (int i = 0; i < mats.Length; i++)
                        {
                            string rn = (r.name + "_" + (mats[i] != null ? mats[i].name : "")).ToLowerInvariant();
                            if (rn.Contains("eye")) mats[i] = mEyes;
                            else if (rn.Contains("fur") || rn.Contains("hair")) mats[i] = mFur;
                            else mats[i] = mBody;
                        }
                        r.sharedMaterials = mats;
                    }

                    var anim = inst.GetComponentInChildren<Animator>() ?? inst.AddComponent<Animator>();
                    anim.runtimeAnimatorController = ac;
                    anim.applyRootMotion = false;
                    anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        smr.updateWhenOffscreen = true;
                        smr.localBounds = new Bounds(Vector3.zero, Vector3.one * 4f);
                    }

                    Debug.Log($"[DuelloSetup] Gercekci Kurt baglandi! Klipler ({allClips.Count}): " + string.Join(", ", allClips.Select(c => c.name)));
                }
            }

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
            return prefab;
        }

        // ---------------------------------------------------------------- 5. Harita & Sahne
        static void BuildScene(Dictionary<string, Material> mats, GameObject[] treePrefabs, GameObject playerPrefab, GameObject soldierPrefab, GameObject archerPrefab, GameObject animalPrefab)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var terrain = BuildTerrain(treePrefabs);

            BuildForestClearing(terrain, GameManager.ArenaCenters[0], mats);
            BuildRuinedCastle(terrain, GameManager.ArenaCenters[1], mats);
            BuildRockyRidge(terrain, GameManager.ArenaCenters[2], mats);

            SetupLightingAndSky();

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.farClipPlane = 480f;             // Sis 350m'de kapatir, 1200m gereksiz yuk
            cam.useOcclusionCulling = true;      // Gormedigin yerleri cizme!
            cam.allowHDR = true;
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<PlayerCamera>();

            var nmGo = new GameObject("NetworkManager");
            var nm = nmGo.AddComponent<NetworkManager>();
            var utp = nmGo.AddComponent<UnityTransport>();
            nm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = utp,
                PlayerPrefab = playerPrefab,
                TickRate = 60
            };
            if (soldierPrefab != null)
                nm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = soldierPrefab });
            if (archerPrefab != null)
                nm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = archerPrefab });
            if (animalPrefab != null)
                nm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = animalPrefab });

            var gmGo = new GameObject("GameManager");
            gmGo.AddComponent<NetworkObject>();
            var gm = gmGo.AddComponent<GameManager>();
            gm.SoldierPrefab = soldierPrefab;
            gm.ArcherPrefab = archerPrefab;
            gm.AnimalPrefab = animalPrefab;

            var sysGo = new GameObject("DuelloSystems");
            sysGo.AddComponent<NetworkBootstrap>();
            sysGo.AddComponent<GameHUD>();
            // Ruzgar sesi kullanici istegiyle kaldirildi

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            // Gercek Unity Occlusion Culling bake et (duvar/kaya arkasi objeler cizilmez)
            StaticOcclusionCulling.smallestOccluder = 3f;
            StaticOcclusionCulling.smallestHole = 0.25f;
            StaticOcclusionCulling.backfaceThreshold = 100f;
            StaticOcclusionCulling.Compute();
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("[DuelloSetup] Occlusion Culling bake edildi.");
        }

        static Terrain BuildTerrain(GameObject[] treePrefabs)
        {
            string tdPath = TerrainDir + "/DuelloTerrain.asset";
            var td = new TerrainData
            {
                heightmapResolution = 513,
                alphamapResolution = 512,
                size = new Vector3(1000f, 115f, 1000f)
            };

            int res = td.heightmapResolution;
            var heights = new float[res, res];
            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    float wx = x / (float)(res - 1) * 1000f;
                    float wz = z / (float)(res - 1) * 1000f;
                    float h = 0.14f
                        + Mathf.PerlinNoise(wx * 0.0025f + 11f, wz * 0.0025f + 23f) * 0.16f
                        + Mathf.PerlinNoise(wx * 0.008f + 5f, wz * 0.008f + 7f) * 0.05f
                        + Mathf.PerlinNoise(wx * 0.025f, wz * 0.025f) * 0.012f;

                    float edgeDist = Vector2.Distance(new Vector2(wx, wz), new Vector2(500, 500));
                    if (edgeDist > 365f)
                    {
                        float et = Mathf.Clamp01((edgeDist - 365f) / 135f);
                        h += et * et * (0.48f + Mathf.PerlinNoise(wx * 0.014f, wz * 0.014f) * 0.28f);
                    }

                    float[] targetH = { 0.22f, 0.25f, 0.34f };
                    for (int a = 0; a < GameManager.ArenaCenters.Length; a++)
                    {
                        var c = GameManager.ArenaCenters[a];
                        float d = Vector2.Distance(new Vector2(wx, wz), new Vector2(c.x, c.z));
                        if (d < 52f)
                        {
                            float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((d - 26f) / 26f));
                            h = Mathf.Lerp(targetH[a], h, blend);
                        }
                    }
                    heights[z, x] = Mathf.Clamp01(h);
                }
            }
            td.SetHeights(0, 0, heights);

            td.terrainLayers = new[]
            {
                MakeTerrainLayer("leafy_grass", 9f),          // Canli yemyesil cim (ana zemin!)
                MakeTerrainLayer("forrest_ground_01", 11f),
                MakeTerrainLayer("aerial_rocks_02", 16f),
                MakeTerrainLayer("brown_mud_leaves_01", 10f),
            };

            int aRes = td.alphamapResolution;
            var splat = new float[aRes, aRes, 4];
            for (int z = 0; z < aRes; z++)
            {
                for (int x = 0; x < aRes; x++)
                {
                    float nx = x / (float)(aRes - 1);
                    float nz = z / (float)(aRes - 1);
                    float wx = nx * 1000f;
                    float wz = nz * 1000f;
                    float steep = td.GetSteepness(nx, nz);

                    // Her yer canli cim! Sadece cok dik kayaliklarda kaya cikar
                    float rock = Mathf.Clamp01((steep - 28f) / 14f);
                    float subtleForest = Mathf.PerlinNoise(wx * 0.018f + 31f, wz * 0.018f + 17f) * 0.16f;
                    float grass = Mathf.Max(0.01f, 1f - rock - subtleForest);

                    splat[z, x, 0] = grass;
                    splat[z, x, 1] = subtleForest * (1f - rock);
                    splat[z, x, 2] = rock;
                    splat[z, x, 3] = 0f;

                    float sum = splat[z, x, 0] + splat[z, x, 1] + splat[z, x, 2] + splat[z, x, 3];
                    for (int k = 0; k < 4; k++) splat[z, x, k] /= sum;
                }
            }
            td.SetAlphamaps(0, 0, splat);

            // Optimize uzun cam ve orman agaclari (260 adet -> yuksek FPS + golge!)
            if (treePrefabs != null && treePrefabs.Length > 0)
            {
                td.treePrototypes = treePrefabs.Select(p => new TreePrototype { prefab = p }).ToArray();
                var trees = new List<TreeInstance>();
                var rng = new System.Random(1337);
                for (int i = 0; i < 900 && trees.Count < 260; i++)
                {
                    float wx = 120f + (float)rng.NextDouble() * 760f;
                    float wz = 120f + (float)rng.NextDouble() * 760f;
                    bool blocked = false;
                    foreach (var c in GameManager.ArenaCenters)
                        if (Vector2.Distance(new Vector2(wx, wz), new Vector2(c.x, c.z)) < 26f) { blocked = true; break; }
                    if (blocked) continue;
                    if (Vector2.Distance(new Vector2(wx, wz), new Vector2(500, 445)) < 16f) continue;
                    if (Vector2.Distance(new Vector2(wx, wz), new Vector2(500, 555)) < 16f) continue;

                    float nx = wx / 1000f, nz = wz / 1000f;
                    if (td.GetSteepness(nx, nz) > 32f) continue;

                    float sc = 0.85f + (float)rng.NextDouble() * 0.65f;
                    trees.Add(new TreeInstance
                    {
                        prototypeIndex = rng.Next(treePrefabs.Length),
                        position = new Vector3(nx, td.GetInterpolatedHeight(nx, nz) / td.size.y, nz),
                        widthScale = sc,
                        heightScale = sc * (0.95f + (float)rng.NextDouble() * 0.30f),
                        rotation = (float)(rng.NextDouble() * Mathf.PI * 2),
                        color = Color.white,
                        lightmapColor = Color.white
                    });
                }
                td.SetTreeInstances(trees.ToArray(), false);
            }

            // GERCEK 3D CIMEN (Terrain Detail Grass — ruzgarda sallanan yemyesil otlar!)
            Add3DTerrainGrass(td);

            AssetDatabase.CreateAsset(td, tdPath);
            var go = Terrain.CreateTerrainGameObject(td);
            go.name = "DuelloTerrain";
            var tc = go.GetComponent<TerrainCollider>();
            if (tc != null) { tc.terrainData = null; tc.terrainData = td; }
            var t = go.GetComponent<Terrain>();
            // URP Terrain'de parlama/ayna yansimasini %100 kapat (mat dogal cim/toprak)
            string tMatPath = MatDir + "/DuelloTerrainMat.mat";
            var tMat = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
            tMat.SetFloat("_SpecularHighlights", 0f);
            tMat.SetFloat("_EnvironmentReflections", 0f);
            tMat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            tMat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            if (AssetDatabase.LoadAssetAtPath<Material>(tMatPath) != null) AssetDatabase.DeleteAsset(tMatPath);
            AssetDatabase.CreateAsset(tMat, tMatPath);
            t.materialTemplate = tMat;
            t.heightmapPixelError = 16f;
            t.treeDistance = 220f;
            t.treeBillboardDistance = 55f;
            t.treeMaximumFullLODCount = 16;   // RX 580'de yuksek FPS icin max 16 yakin 3D agac!
            t.treeCrossFadeLength = 15f;
            t.detailObjectDistance = 58f;     // 58m yaricapta gür 3D cim!
            t.detailObjectDensity = 0.7f;
            return t;
        }

        static void Add3DTerrainGrass(TerrainData td)
        {
            // Canli cok yaprakli 3D cim tutami dokusu uret (seffaf PNG)
            string grassTexPath = TerrainDir + "/GrassTuft.png";
            if (!File.Exists(grassTexPath))
            {
                const int w = 128, h = 128;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                var clear = new Color(0.18f, 0.42f, 0.12f, 0f);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++) tex.SetPixel(x, y, clear);

                var rng = new System.Random(55);
                for (int b = 0; b < 26; b++)
                {
                    float bx = 10f + (float)rng.NextDouble() * 108f;
                    float bh = 55f + (float)rng.NextDouble() * 68f;
                    float bend = ((float)rng.NextDouble() - 0.5f) * 32f;
                    float baseW = 3.5f + (float)rng.NextDouble() * 3.0f;
                    for (int y = 0; y < (int)bh; y++)
                    {
                        float t = y / bh;
                        float cx = bx + bend * t * t;
                        float hw = baseW * (1f - t * 0.88f);
                        var col = Color.Lerp(new Color(0.14f, 0.34f, 0.08f, 1f), new Color(0.38f, 0.62f, 0.16f, 1f), t);
                        for (int dx = -(int)hw; dx <= (int)hw; dx++)
                        {
                            int px = Mathf.Clamp(Mathf.RoundToInt(cx + dx), 0, w - 1);
                            tex.SetPixel(px, y, col);
                        }
                    }
                }
                tex.Apply();
                File.WriteAllBytes(grassTexPath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(grassTexPath);
                var ti = AssetImporter.GetAtPath(grassTexPath) as TextureImporter;
                if (ti != null) { ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp; ti.SaveAndReimport(); }
            }

            var grassTex = AssetDatabase.LoadAssetAtPath<Texture2D>(grassTexPath);
            if (grassTex == null) return;

            td.SetDetailResolution(256, 16);
            td.detailPrototypes = new[]
            {
                new DetailPrototype
                {
                    prototypeTexture = grassTex,
                    renderMode = DetailRenderMode.GrassBillboard,
                    usePrototypeMesh = false,
                    minWidth = 0.7f, maxWidth = 1.3f,
                    minHeight = 0.45f, maxHeight = 0.95f,
                    healthyColor = new Color(0.36f, 0.58f, 0.18f),
                    dryColor = new Color(0.48f, 0.52f, 0.22f),
                    noiseSpread = 0.25f
                }
            };

            int dRes = td.detailResolution;
            var map = new int[dRes, dRes];
            for (int z = 0; z < dRes; z++)
            {
                for (int x = 0; x < dRes; x++)
                {
                    float nx = x / (float)(dRes - 1);
                    float nz = z / (float)(dRes - 1);
                    float wx = nx * 1000f, wz = nz * 1000f;
                    // Kale avlusunun tas zemini haric her yer gur 3D cim!
                    if (Vector2.Distance(new Vector2(wx, wz), new Vector2(330, 650)) < 22f) continue;
                    if (td.GetSteepness(nx, nz) > 28f) continue;
                    float n = Mathf.PerlinNoise(wx * 0.04f, wz * 0.04f);
                    map[z, x] = n > 0.22f ? Mathf.RoundToInt(Mathf.Lerp(2f, 6f, n)) : 1;
                }
            }
            td.SetDetailLayer(0, 0, 0, map);
        }

        static Texture2D GetOrCreateMatteMaskMap()
        {
            // URP Terrain Lit, maskMap yoksa JPG diffuse'in alpha=1 degerini Smoothness=1 (AYNA!) sanir.
            // R=0 (metallic), G=255 (AO), B=0, A=5 (smoothness=0.02 -> %100 MAT zemin!)
            string p = TerrainDir + "/TerrainMatteMask.png";
            if (!File.Exists(p))
            {
                var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                var c = new Color32(0, 255, 0, 5);
                var cols = new Color32[16];
                for (int i = 0; i < 16; i++) cols[i] = c;
                tex.SetPixels32(cols);
                tex.Apply();
                File.WriteAllBytes(p, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(p);
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti != null) { ti.sRGBTexture = false; ti.SaveAndReimport(); }
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }

        static TerrainLayer MakeTerrainLayer(string id, float tileSize)
        {
            string path = $"{TerrainDir}/TL_{id}.terrainlayer";
            var tl = new TerrainLayer
            {
                diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PhRoot}/Textures/{id}/{id}_Diffuse.jpg"),
                normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PhRoot}/Textures/{id}/{id}_nor_gl.jpg"),
                maskMapTexture = GetOrCreateMatteMaskMap(),
                tileSize = new Vector2(tileSize, tileSize),
                smoothness = 0.02f,
                metallic = 0f
            };
            AssetDatabase.CreateAsset(tl, path);
            return tl;
        }

        // ---------------------------------------------------------------- 3 Zengin Duello Alani
        static void BuildForestClearing(Terrain t, Vector3 c, Dictionary<string, Material> mats)
        {
            var root = new GameObject("Arena_OrmanAcikligi").transform;
            var firePos = c + new Vector3(13, 0, 9);
            PlacePh(t, root, "stone_fire_pit", firePos, 0, 1.4f, true);
            AddTorchLight(root, new Vector3(firePos.x, t.SampleHeight(firePos) + 0.8f, firePos.z), 16f, 4.5f);

            PlacePh(t, root, "wooden_lantern_01", c + new Vector3(-13, 0, -9), 30, 1.25f, true);
            PlacePh(t, root, "wooden_lantern_01", c + new Vector3(13, 0, -10), 210, 1.25f, true);
            PlacePh(t, root, "wine_barrel_01", c + new Vector3(-15, 0, 5), 0, 1.15f, true);
            PlacePh(t, root, "Barrel_01", c + new Vector3(-16.2f, 0, 4.2f), 40, 1.1f, true);
            PlacePh(t, root, "wooden_crate_01", c + new Vector3(-14, 0, 7.2f), 22, 1.15f, true);
            PlacePh(t, root, "dead_tree_trunk", c + new Vector3(18, 0, -10), 40, 1.4f, true);
            PlacePh(t, root, "dead_tree_trunk_02", c + new Vector3(-19, 0, -4), 125, 1.3f, true);
            PlacePh(t, root, "tree_stump_01", c + new Vector3(-16, 0, -12), 15, 1.3f, true);
            PlacePh(t, root, "tree_stump_02", c + new Vector3(17, 0, 13), 85, 1.3f, true);

            // Arena sinirinda sancaklar
            BuildBanner(root, t, c + new Vector3(-12, 0, -14), mats["medieval_wood"], mats["banner_red"]);
            BuildBanner(root, t, c + new Vector3(12, 0, 14), mats["medieval_wood"], mats["banner_blue"]);

            var rng = new System.Random(101);
            // Ortadaki kaya sayisi azaltildi: kenarlarda dogal serpilmis 10 kaya + 18 cali/ot
            string[] rocks = { "boulder_01", "rock_moss_set_01", "rock_moss_set_02" };
            for (int i = 0; i < 10; i++)
            {
                float a = (i / 10f) * Mathf.PI * 2f + (float)(rng.NextDouble() * 0.3);
                float r = 24f + (float)rng.NextDouble() * 14f;
                PlacePh(t, root, rocks[rng.Next(rocks.Length)], c + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r), (float)rng.NextDouble() * 360f, 1.0f + (float)rng.NextDouble() * 0.7f, true);
            }
            string[] flora = { "fern_02", "shrub_02", "shrub_04", "grass_medium_01", "grass_medium_02" };
            for (int i = 0; i < 20; i++)
            {
                float a = (float)(rng.NextDouble() * Mathf.PI * 2);
                float r = 20f + (float)rng.NextDouble() * 18f;
                PlacePh(t, root, flora[rng.Next(flora.Length)], c + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r), (float)rng.NextDouble() * 360f, 1.0f + (float)rng.NextDouble() * 0.7f, false);
            }
        }

        static void BuildRuinedCastle(Terrain t, Vector3 c, Dictionary<string, Material> mats)
        {
            var root = new GameObject("Arena_HarabeKale").transform;
            float y = t.SampleHeight(c);
            var wallMat = mats["castle_brick_07"];
            var blockMat = mats["medieval_blocks_02"];
            var mossyMat = mats["mossy_stone_wall"];
            var floorMat = mats["cobblestone_floor_01"];
            var woodMat = mats["medieval_wood"];
            var roofMat = mats["reed_roof_04"];

            // Tas avlu zemini
            MakeStaticBox(root, "Courtyard", new Vector3(c.x, y - 0.1f, c.z), new Vector3(40f, 0.28f, 40f), floorMat);

            // Moduler mazgalli sur duvarlari (doku esnemesi yok!)
            BuildCastleWallSegment(root, new Vector3(c.x + 20f, y, c.z), 36f, 6.2f, true, wallMat, blockMat, woodMat);
            BuildCastleWallSegment(root, new Vector3(c.x - 20f, y, c.z), 36f, 6.2f, true, wallMat, blockMat, woodMat);

            // Kuzey & Guney duvarlari (ortada 7m kemerli kapi boslugu)
            BuildCastleWallSegment(root, new Vector3(c.x - 11.5f, y, c.z + 20f), 16f, 6.2f, false, wallMat, blockMat, woodMat);
            BuildCastleWallSegment(root, new Vector3(c.x + 11.5f, y, c.z + 20f), 16f, 6.2f, false, wallMat, blockMat, woodMat);
            BuildCastleWallSegment(root, new Vector3(c.x - 11.5f, y, c.z - 20f), 16f, 6.2f, false, wallMat, blockMat, woodMat);
            BuildCastleWallSegment(root, new Vector3(c.x + 11.5f, y, c.z - 20f), 16f, 6.2f, false, wallMat, blockMat, woodMat);

            // Kapi kemeri ust lentolari
            MakeStaticBox(root, "GateArchN", new Vector3(c.x, y + 5.6f, c.z + 20f), new Vector3(7.6f, 1.8f, 2.4f), blockMat);
            MakeStaticBox(root, "GateArchS", new Vector3(c.x, y + 5.6f, c.z - 20f), new Vector3(7.6f, 1.8f, 2.4f), blockMat);

            // 4 kose burc kulesi (mazgalli + ahsap catili)
            foreach (var dx in new[] { -20f, 20f })
                foreach (var dz in new[] { -20f, 20f })
                {
                    var tp = new Vector3(c.x + dx, y, c.z + dz);
                    MakeStaticBox(root, "TowerBody", tp + new Vector3(0, 5.2f, 0), new Vector3(5.6f, 10.4f, 5.6f), blockMat);
                    // Kule ust pervazi
                    MakeStaticBox(root, "TowerLip", tp + new Vector3(0, 10.5f, 0), new Vector3(6.4f, 0.6f, 6.4f), mossyMat);
                    // Kule mazgallari
                    for (int m = -1; m <= 1; m += 2)
                    {
                        MakeStaticBox(root, "Merlon", tp + new Vector3(m * 2.2f, 11.4f, 2.7f), new Vector3(1.2f, 1.2f, 0.7f), blockMat);
                        MakeStaticBox(root, "Merlon", tp + new Vector3(m * 2.2f, 11.4f, -2.7f), new Vector3(1.2f, 1.2f, 0.7f), blockMat);
                        MakeStaticBox(root, "Merlon", tp + new Vector3(2.7f, 11.4f, m * 2.2f), new Vector3(0.7f, 1.2f, 1.2f), blockMat);
                        MakeStaticBox(root, "Merlon", tp + new Vector3(-2.7f, 11.4f, m * 2.2f), new Vector3(0.7f, 1.2f, 1.2f), blockMat);
                    }
                    // Ahsap cati piramidi (katmanli)
                    MakeStaticBox(root, "Roof1", tp + new Vector3(0, 11.8f, 0), new Vector3(5.2f, 1.1f, 5.2f), roofMat);
                    MakeStaticBox(root, "Roof2", tp + new Vector3(0, 12.9f, 0), new Vector3(3.4f, 1.1f, 3.4f), roofMat);
                    MakeStaticBox(root, "Roof3", tp + new Vector3(0, 13.9f, 0), new Vector3(1.6f, 1.0f, 1.6f), roofMat);
                }

            // Avlu ici ahsap sundurma (silahlik)
            MakeStaticBox(root, "ShedRoof", new Vector3(c.x - 16.5f, y + 3.4f, c.z), new Vector3(4.2f, 0.35f, 10f), roofMat);
            MakeStaticBox(root, "ShedPost1", new Vector3(c.x - 14.8f, y + 1.7f, c.z - 4.4f), new Vector3(0.35f, 3.4f, 0.35f), woodMat);
            MakeStaticBox(root, "ShedPost2", new Vector3(c.x - 14.8f, y + 1.7f, c.z + 4.4f), new Vector3(0.35f, 3.4f, 0.35f), woodMat);

            // Sancaklar & Mesaleler
            BuildBanner(root, t, c + new Vector3(-5, 0, -17), woodMat, mats["banner_red"]);
            BuildBanner(root, t, c + new Vector3(5, 0, -17), woodMat, mats["banner_red"]);
            BuildBanner(root, t, c + new Vector3(-5, 0, 17), woodMat, mats["banner_blue"]);
            BuildBanner(root, t, c + new Vector3(5, 0, 17), woodMat, mats["banner_blue"]);

            AddTorchLight(root, new Vector3(c.x - 15f, y + 3.0f, c.z - 15f), 14f, 3.5f);
            AddTorchLight(root, new Vector3(c.x + 15f, y + 3.0f, c.z + 15f), 14f, 3.5f);
            AddTorchLight(root, new Vector3(c.x - 15f, y + 3.0f, c.z + 15f), 14f, 3.5f);
            AddTorchLight(root, new Vector3(c.x + 15f, y + 3.0f, c.z - 15f), 14f, 3.5f);

            // Kale suslemeleri
            PlacePh(t, root, "large_castle_door", c + new Vector3(0, 0, 20.3f), 0, 1.55f, false);
            PlacePh(t, root, "Barrel_01", c + new Vector3(-16, 0, -14), 0, 1.2f, true);
            PlacePh(t, root, "wine_barrel_01", c + new Vector3(-14.5f, 0, -15), 25, 1.15f, true);
            PlacePh(t, root, "wooden_crate_01", c + new Vector3(16, 0, -14), 15, 1.2f, true);
            PlacePh(t, root, "wooden_crate_01", c + new Vector3(16, 0, -12), 70, 1.1f, true);
            PlacePh(t, root, "wooden_bucket_01", c + new Vector3(15, 0, 14), 45, 1.2f, false);
            PlacePh(t, root, "stone_fire_pit", c + new Vector3(14, 0, 0), 0, 1.3f, true);
            PlacePh(t, root, "boulder_01", c + new Vector3(-17, 0, 14), 30, 1.1f, true);
        }

        static void BuildCastleWallSegment(Transform parent, Vector3 center, float length, float height, bool alongZ, Material wallMat, Material capMat, Material woodMat)
        {
            int segs = Mathf.Max(2, Mathf.RoundToInt(length / 6f));
            float segLen = length / segs;
            for (int i = 0; i < segs; i++)
            {
                float off = -length * 0.5f + segLen * (i + 0.5f);
                var p = center + (alongZ ? new Vector3(0, height * 0.5f, off) : new Vector3(off, height * 0.5f, 0));
                var sc = alongZ ? new Vector3(1.8f, height, segLen) : new Vector3(segLen, height, 1.8f);
                MakeStaticBox(parent, "WallSeg", p, sc, wallMat);

                // Mazgal disleri
                for (int m = 0; m < 2; m++)
                {
                    float mOff = off + (m == 0 ? -segLen * 0.25f : segLen * 0.25f);
                    var mp = center + (alongZ ? new Vector3(0, height + 0.55f, mOff) : new Vector3(mOff, height + 0.55f, 0));
                    var msc = alongZ ? new Vector3(1.9f, 1.1f, 1.3f) : new Vector3(1.3f, 1.1f, 1.9f);
                    MakeStaticBox(parent, "Merlon", mp, msc, capMat);
                }
            }
            // Ic ahsap sur yuruyus yolu
            var walkPos = center + (alongZ ? new Vector3(center.x > 330 ? -1.6f : 1.6f, height - 1.5f, 0) : new Vector3(0, height - 1.5f, center.z > 650 ? -1.6f : 1.6f));
            var walkSc = alongZ ? new Vector3(1.6f, 0.3f, length) : new Vector3(length, 0.3f, 1.6f);
            MakeStaticBox(parent, "Walkway", walkPos, walkSc, woodMat);
        }

        static void BuildBanner(Transform parent, Terrain t, Vector3 pos, Material woodMat, Material clothMat)
        {
            float y = t.SampleHeight(pos);
            MakeStaticBox(parent, "BannerPole", new Vector3(pos.x, y + 2.3f, pos.z), new Vector3(0.12f, 4.6f, 0.12f), woodMat);
            MakeStaticBox(parent, "BannerBar", new Vector3(pos.x, y + 4.3f, pos.z), new Vector3(1.1f, 0.08f, 0.08f), woodMat);
            MakeStaticBox(parent, "BannerCloth", new Vector3(pos.x, y + 3.25f, pos.z), new Vector3(0.95f, 2.0f, 0.04f), clothMat);
        }

        static void AddTorchLight(Transform parent, Vector3 pos, float range, float intensity)
        {
            var go = new GameObject("TorchLight");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.62f, 0.24f);
            l.range = range;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
        }

        static void BuildRockyRidge(Terrain t, Vector3 c, Dictionary<string, Material> mats)
        {
            var root = new GameObject("Arena_KayalikTepe").transform;
            var rng = new System.Random(303);
            string[] bigRocks = { "boulder_01", "rock_face_01", "rock_07", "rock_09", "rock_moss_set_01", "rock_moss_set_02" };
            for (int i = 0; i < 42; i++)
            {
                float a = (i / 42f) * Mathf.PI * 2f + (float)(rng.NextDouble() * 0.15);
                float r = 18.5f + (float)rng.NextDouble() * 11f;
                string id = bigRocks[rng.Next(bigRocks.Length)];
                PlacePh(t, root, id, c + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r), (float)rng.NextDouble() * 360f, 1.8f + (float)rng.NextDouble() * 2.2f, true);
            }
            string[] flora = { "fern_02", "shrub_02", "shrub_04", "grass_medium_01", "dead_tree_trunk", "dry_branches_medium_01" };
            for (int i = 0; i < 45; i++)
            {
                float a = (float)(rng.NextDouble() * Mathf.PI * 2f);
                float r = 15f + (float)rng.NextDouble() * 14f;
                string id = flora[rng.Next(flora.Length)];
                PlacePh(t, root, id, c + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r), (float)rng.NextDouble() * 360f, 1.0f + (float)rng.NextDouble() * 0.8f, false);
            }
            var fp = c + new Vector3(11, 0, -9);
            PlacePh(t, root, "stone_fire_pit", fp, 0, 1.4f, true);
            AddTorchLight(root, new Vector3(fp.x, t.SampleHeight(fp) + 0.8f, fp.z), 16f, 4.5f);
            BuildBanner(root, t, c + new Vector3(-11, 0, -10), mats["medieval_wood"], mats["banner_red"]);
            BuildBanner(root, t, c + new Vector3(11, 0, 10), mats["medieval_wood"], mats["banner_blue"]);
        }

        static void PlacePh(Terrain t, Transform parent, string id, Vector3 worldPos, float yaw, float scale, bool addCollider)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{PhRoot}/Models/{id}/{id}.fbx");
            if (fbx == null) return;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, parent);
            worldPos.y = t.SampleHeight(worldPos) - 0.05f;
            inst.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0, yaw, 0));
            inst.transform.localScale = Vector3.one * scale;
            bool isSmallFoliage = id.Contains("grass") || id.Contains("fern") || id.Contains("moss") || id.Contains("shrub");
            foreach (var r in inst.GetComponentsInChildren<Renderer>())
            {
                if (isSmallFoliage) r.shadowCastingMode = ShadowCastingMode.Off;
                GameObjectUtility.SetStaticEditorFlags(r.gameObject,
                    addCollider ? (StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic)
                                : (StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic));
            }
            if (addCollider)
            {
                // Kayalar, variller, sandiklar, kutukler: icinden ASLA gecilemesin diye tum MeshFilter'lara convex MeshCollider ekle!
                foreach (var c in inst.GetComponentsInChildren<Collider>()) UnityEngine.Object.DestroyImmediate(c);
                bool added = false;
                foreach (var mf in inst.GetComponentsInChildren<MeshFilter>())
                {
                    if (mf.sharedMesh == null) continue;
                    var mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.convex = true;
                    added = true;
                }
                if (!added) inst.AddComponent<BoxCollider>();
            }
        }

        static void MakeStaticBox(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.isStatic = true;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
        }

        static void SetupLightingAndSky()
        {
            var hdr = AssetDatabase.LoadAssetAtPath<Texture2D>(PhRoot + "/Sky/sky.hdr");
            if (hdr != null)
            {
                var skyMat = new Material(Shader.Find("Skybox/Panoramic"));
                skyMat.SetTexture("_MainTex", hdr);
                skyMat.SetFloat("_Exposure", 0.60f);     // Patlak olmayan dogal gokyuzu
                AssetDatabase.CreateAsset(skyMat, MatDir + "/DuelloSky.mat");
                RenderSettings.skybox = skyMat;
            }
            // HDRI Skybox ambient'i asiri parlaklik yapiyordu -> Trilight dengeli ortam isigina gec!
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.32f, 0.36f, 0.44f);
            RenderSettings.ambientEquatorColor = new Color(0.26f, 0.25f, 0.22f);
            RenderSettings.ambientGroundColor = new Color(0.12f, 0.11f, 0.09f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.50f, 0.56f, 0.62f);
            RenderSettings.fogDensity = 0.0018f;

            var sunGo = new GameObject("Sun");
            var light = sunGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.92f, 0.80f);
            light.intensity = 0.92f;                     // Dengeli, goz yormayan gunisigi!
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.85f;
            sunGo.transform.rotation = Quaternion.Euler(34f, -38f, 0f);
            RenderSettings.sun = light;

            var volGo = new GameObject("GlobalPostProcess");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 100f;                         // DefaultVolumeProfile'i kesin ezsin!
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.overrideState = true; tone.mode.value = TonemappingMode.ACES;
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.overrideState = true; bloom.threshold.value = 1.4f;
            bloom.intensity.overrideState = true; bloom.intensity.value = 0.04f;
            var vig = profile.Add<Vignette>(true);
            vig.intensity.overrideState = true; vig.intensity.value = 0.22f;
            var colorAdj = profile.Add<ColorAdjustments>(true);
            colorAdj.postExposure.overrideState = true; colorAdj.postExposure.value = -0.35f;
            colorAdj.contrast.overrideState = true; colorAdj.contrast.value = 6f;
            colorAdj.saturation.overrideState = true; colorAdj.saturation.value = 4f;
            AssetDatabase.CreateAsset(profile, UrpDir + "/DuelloPostProfile.asset");
            vol.sharedProfile = profile;
        }

        static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-5f, ab.sqrMagnitude));
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
