# DUELLO – Gelistirme Plani ve Durum (devralan model icin)

Bannerlord tarzi online 1v1 kilic duellosu. Unity 6000.3.31f1 (URP), C#.
Proje: `Duello/`. Editor: `C:\Program Files\Unity\Hub\Editor\6000.3.31f1\Editor\Unity.exe`.
Hedef build boyutu <= 5 GB. Kullanici RX 580 / Ryzen 2600 / 16 GB -> Lumen yok, URP, makul ayarlar.

## Mimari kararlar
- **Ag:** Netcode for GameObjects 2.14 + `com.unity.services.multiplayer` 2.4.1 (Sessions + Relay, davet kodu).
  Yedek: dogrudan IP (localhost test icin). Hareket owner-authoritative (`OwnerNetworkTransform` -> `OnIsServerAuthoritative() => false`).
  Hasar SERVER'da cozulur: saldiranin owner'i vurusu tespit eder -> `[Rpc(SendTo.Server)]` -> server blok/parry/chamber kontrol eder -> Health (server-write NetworkVariable).
  Stagger/teleport icin `[Rpc(SendTo.Owner)]`.
- **Input:** Eski Input Manager (inputsystem paketi YOK).
- **UI:** Runtime'da kodla uGUI (legacy `Text`, font `LegacyRuntime.ttf`). TMP kullanilmiyor.
- **Dovus (Bannerlord):** Fare hareket yonu -> saldiri/blok yonu (Up, Down=saplama, Left, Right).
  LMB bas-tut = windup (chamber hold, max 2.5 sn), birak = release. Q = feint. RMB = blok (yon farenin yonu). E = tekme.
  Saldiri sagdan -> savunan SOLA blok (`CombatRules.RequiredBlock`). Kalkanli silahlar onden her yonu bloklar, kalkan HP'si var, balta kalkana 2.2x.
  Parry: blok vurustan <=0.22 sn once basladiysa -> saldiran uzun stagger. Chamber: ayni yonden karsi saldiri release'i <=0.18 sn.
  Vurus tespiti animasyondan bagimsiz: omuz pivotundan, yone gore yay (arc) uzerinde SphereCast. Duvara carpan silah seker (WorldBounce).
  Bolge carpani: kafa 1.35 / saplama kafa 1.5, kol 0.7, bacak 0.8. Zirh duz deger.
- **Animasyon:** Mixamo (kullanici indirecek: karakter + "Sword And Shield Pack", FBX for Unity, With Skin) -> `Assets/ThirdParty/Mixamo/`.
  Lokomosyon klipleri (idle/walk/run/strafe/crouch/death/kick/impact) Animator blend tree'de.
  Saldiri/blok pozlari **prosedurel**: Humanoid IK (OnAnimatorIK, IK Pass acik) ile sag el, vurus tespitindeki ayni yay uzerinde hareket eder -> gorsel ile hitbox birebir.
  Hitbox'lar runtime'da humanoid kemiklere trigger collider olarak eklenir (`HitZone`).
- **Assetler:** Poly Haven (CC0) – `Tools/download_assets.ps1` ile `Assets/ThirdParty/PolyHaven/` altina INDIRILDI.
  Poly Haven agaclari cok yuksek poligonlu (pine 565 MB) -> **agaclar prosedurel** uretilecek (govde + pine twig/bark dokulu dal kartlari), terrain tree olarak.
  Silahlar: wooden_handle_saber, ornate_medieval_mace, wooden_axe, antique_katana_01, kalkan: kite_shield.
  Materyaller: editor scripti URP/Lit materyal uretip FBX'lere remap eder (diff/nor_gl dokulari; yaprak icin alpha clip + cull off).
- **Harita:** Editor scripti 1 km x 1 km terrain uretir (gurultu, kenarlarda dag halkasi), katmanlar: leafy_grass, forrest_ground_01, aerial_rocks_02 (egim), brown_mud_leaves_01 (patika).
  3 duello alani (tur basina donusumlu): orman acikligi (stone_fire_pit), harabe kale avlusu (castle_brick_07/medieval_blocks_02 duvarlar), kayalik tepe.
  Gokyuzu: kloofendal_48d_partly_cloudy_puresky HDRI. URP post-process: ACES, bloom, SSAO, vignette.
- **Oyun akisi (GameManager, in-scene NetworkObject):** Waiting -> Loadout (10 sn, 1-4 silah secimi) -> Countdown 3 sn -> Fighting (180 sn) -> RoundEnd -> ilk 3 tur kazanan mac kazanir.
- **Kurulum otomasyonu:** `Assets/Editor/DuelloSetup.cs` -> `Unity.exe -batchmode -projectPath Duello -executeMethod Duello.EditorTools.DuelloSetup.RunAll -quit`
  URP asset, materyaller, terrain, prefablar (Player + NetworkObject), NetworkManager, sahne, build settings.

## Durum
- [x] Unity 6000.3.31f1, VS2022, Git kuruldu. Unity Hub MSIX (CLI calismiyor, editor dogrudan kuruldu).
- [ ] Kullanici: Unity Hub'da giris + Personal lisans (batchmode icin GEREKLI)
- [ ] Kullanici: Mixamo indirmesi
- [ ] Kullanici: Unity Cloud projesi baglama (Relay icin, Project Settings > Services)
- [x] Packages/manifest.json, ProjectVersion.txt
- [x] Poly Haven assetleri indirildi
- [x] Scripts/Combat/CombatTypes.cs (enumlar, WeaponLibrary, CombatRules)
- [x] PlayerMotor, OwnerNetworkTransform, PlayerCamera (FPS/TPS, V tusu), PlayerInput
- [x] CombatController, Health, HitZone, CharacterVisual (IK + gecici zirhli sovalye), CombatFx (parcacik + prosedurel SFX)
- [x] GameManager, NetworkBootstrap (Relay + Dogrudan IP + Antrenman), GameHUD (uGUI)
- [x] Editor/DuelloSetup.cs (URP, materyaller, prosedurel agac, 1km terrain, 3 arena, silah/player prefab, Mixamo baglayici, Windows build)
- [x] Unity batchmode ile `DuelloSetup.RunAll` + `BuildWindows` basariyla tamamlandi (`Builds/Duello.exe`, 259 MB)
