using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Duello
{
    /// Orta cag tarzi uGUI arayuzu: metalik cerceveli gradyanli Can / Stamina / Kalkan barlari,
    /// Bannerlord 4 yonlu chevron ok gostergesi, aktif silah vurgulu slotlar, ana menu & ESC menusu.
    public class GameHUD : MonoBehaviour
    {
        public static GameHUD Instance { get; private set; }

        Font _font;
        GameObject _menuPanel;
        GameObject _hudPanel;
        GameObject _pausePanel;
        GameObject _loadoutPanel;

        InputField _codeInput;
        InputField _ipInput;
        Text _menuStatus;

        Text _scoreText;
        Text _phaseText;
        Text _bannerText;
        Text _hpText;
        Text _staminaText;
        Image _hpFill;
        Image _staminaFill;
        Image _shieldFill;
        GameObject _shieldBarGo;
        Text _weaponText;
        Text _feedbackText;
        Text _codeHudText;
        Text _dmgPopupText;
        Text _killFeedText;
        Image _bloodOverlay;
        Text _sensLabel;
        Text _volLabel;
        Text _qualLabel;

        Image _dirUp, _dirDown, _dirLeft, _dirRight;
        Image[] _slotImages;

        bool _paused;
        float _feedbackTimer;
        float _dmgPopupTimer;
        int _qualityLevel = 1; // 0=Dusuk, 1=Orta, 2=Yuksek
        readonly System.Collections.Generic.List<string> _killLines = new();
        CombatController _localCombat;

        void Awake() => Instance = this;

        public void ShowDamagePopup(int dmg, bool isHead)
        {
            if (_dmgPopupText == null) return;
            _dmgPopupText.text = isHead ? $"-{dmg} KAFA!" : $"-{dmg}";
            _dmgPopupText.color = isHead ? new Color(1f, 0.85f, 0.18f) : new Color(1f, 0.35f, 0.25f);
            _dmgPopupTimer = 0.85f;
        }

        public void AddKillFeed(string killer, string weapon, string victim, byte killerTeam)
        {
            string tag = killerTeam == 0 ? "[K]" : "[M]";
            _killLines.Add($"{tag} {killer} [{weapon}] -> {victim}");
            if (_killLines.Count > 5) _killLines.RemoveAt(0);
            if (_killFeedText != null) _killFeedText.text = string.Join("\n", _killLines);
        }

        void Start()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            EnsureEventSystem();
            BuildUI();
            SetMenuVisible(true);
        }

        void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<StandaloneInputModule>();
            }
        }

        void Update()
        {
            bool connected = NetworkBootstrap.Instance != null && NetworkBootstrap.Instance.IsConnected;

            if (!connected)
            {
                if (!_menuPanel.activeSelf) SetMenuVisible(true);
                if (NetworkBootstrap.Instance != null)
                    _menuStatus.text = NetworkBootstrap.Instance.StatusText;
                _localCombat = null;
                return;
            }

            if (_menuPanel.activeSelf) SetMenuVisible(false);

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                _paused = !_paused;
                _pausePanel.SetActive(_paused);
                ApplyCursor();
            }

            if (_localCombat == null)
            {
                foreach (var cc in FindObjectsByType<CombatController>(FindObjectsSortMode.None))
                {
                    if (cc.IsOwner)
                    {
                        _localCombat = cc;
                        _localCombat.OnFx += OnLocalCombatFx;
                        break;
                    }
                }
            }

            var gm = GameManager.Instance;
            bool canPickWeapon = gm == null || gm.Phase.Value == MatchPhase.Prep || gm.Phase.Value == MatchPhase.Waiting || gm.PracticeMode.Value;
            _loadoutPanel.SetActive(canPickWeapon && !_paused);

            if (canPickWeapon && !_paused && _localCombat != null)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) _localCombat.SelectWeapon(0);
                if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) _localCombat.SelectWeapon(1);
                if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) _localCombat.SelectWeapon(2);
                if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Keypad4)) _localCombat.SelectWeapon(3);
            }

            // Ordu Pazari (5/6/7 ile aninda asker al) + [R] Lider Savasi Baslat + F1/F2/F3 Emirler
            if (!_paused && _localCombat != null && gm != null && gm.IsSpawned)
            {
                byte myTeam = (byte)(_localCombat.OwnerClientId == 0 ? 0 : 1);
                if (Input.GetKeyDown(KeyCode.Alpha5) || Input.GetKeyDown(KeyCode.Keypad5))
                {
                    gm.BuySoldierRpc(myTeam, (byte)SoldierClass.Swordsman, _localCombat.transform.position, _localCombat.transform.eulerAngles.y);
                    ShowFeedback("SOVALYE ALINDI (-40 Altin)", new Color(1f, 0.88f, 0.45f));
                }
                else if (Input.GetKeyDown(KeyCode.Alpha6) || Input.GetKeyDown(KeyCode.Keypad6))
                {
                    gm.BuySoldierRpc(myTeam, (byte)SoldierClass.Archer, _localCombat.transform.position, _localCombat.transform.eulerAngles.y);
                    ShowFeedback("OKCU ALINDI (-50 Altin)", new Color(1f, 0.88f, 0.45f));
                }
                else if (Input.GetKeyDown(KeyCode.Alpha7) || Input.GetKeyDown(KeyCode.Keypad7))
                {
                    gm.BuySoldierRpc(myTeam, (byte)SoldierClass.HeavyAxeman, _localCombat.transform.position, _localCombat.transform.eulerAngles.y);
                    ShowFeedback("AGIR BALTACI ALINDI (-75 Altin)", new Color(1f, 0.88f, 0.45f));
                }

                if (Input.GetKeyDown(KeyCode.R) && gm.Phase.Value == MatchPhase.Prep)
                {
                    gm.LeaderStartWarRpc(myTeam);
                    ShowFeedback("SAVASI BASLATMA ONAYI VERILDI!", new Color(1f, 0.45f, 0.25f));
                }

                if (Input.GetKeyDown(KeyCode.F1))
                {
                    gm.OrderArmyRpc(myTeam, (byte)ArmyOrder.Follow, _localCombat.transform.position);
                    ShowFeedback("ORDU EMRI: BENI TAKIP ET!", new Color(0.95f, 0.88f, 0.52f));
                }
                else if (Input.GetKeyDown(KeyCode.F2))
                {
                    gm.OrderArmyRpc(myTeam, (byte)ArmyOrder.Charge, _localCombat.transform.position);
                    ShowFeedback("ORDU EMRI: HUCUM!", new Color(1f, 0.42f, 0.25f));
                }
                else if (Input.GetKeyDown(KeyCode.F3))
                {
                    gm.OrderArmyRpc(myTeam, (byte)ArmyOrder.Hold, _localCombat.transform.position);
                    ShowFeedback("ORDU EMRI: POZISYONU KORU!", new Color(0.45f, 0.80f, 1f));
                }
            }

            UpdateHudValues(gm);
        }

        void OnLocalCombatFx(HitResult res, Vector3 _)
        {
            switch (res)
            {
                case HitResult.Parried: ShowFeedback("PARRY!", new Color(1f, 0.9f, 0.25f)); break;
                case HitResult.Chambered: ShowFeedback("CHAMBER!", new Color(1f, 0.65f, 0.15f)); break;
                case HitResult.Blocked: ShowFeedback("BLOK", new Color(0.8f, 0.85f, 1f)); break;
                case HitResult.ShieldBlocked: ShowFeedback("KALKAN BLOK", new Color(0.75f, 0.85f, 1f)); break;
                case HitResult.ShieldBroken: ShowFeedback("KALKAN KIRILDI!", new Color(1f, 0.35f, 0.2f)); break;
                case HitResult.KickBreak: ShowFeedback("BLOK KIRILDI!", new Color(1f, 0.7f, 0.25f)); break;
                case HitResult.WorldBounce: ShowFeedback("DUVARA CARPTI", new Color(0.85f, 0.75f, 0.6f)); break;
            }
        }

        void ShowFeedback(string msg, Color col)
        {
            _feedbackText.text = msg;
            _feedbackText.color = col;
            _feedbackTimer = 1.1f;
        }

        void UpdateHudValues(GameManager gm)
        {
            if (_feedbackTimer > 0f)
            {
                _feedbackTimer -= Time.deltaTime;
                if (_feedbackTimer <= 0f) _feedbackText.text = "";
            }
            if (_dmgPopupTimer > 0f)
            {
                _dmgPopupTimer -= Time.deltaTime;
                if (_dmgPopupTimer <= 0f && _dmgPopupText != null) _dmgPopupText.text = "";
            }

            // Can dusukse ekran kenarlarinda kan nabzi
            if (_bloodOverlay != null && _localCombat != null && _localCombat.Health != null)
            {
                float hp = _localCombat.Health.Hp.Value;
                float low = Mathf.Clamp01((45f - hp) / 45f);
                float pulse = 0.7f + 0.3f * Mathf.Sin(Time.time * 5f);
                _bloodOverlay.color = new Color(0.55f, 0.02f, 0.02f, low * 0.42f * pulse);
            }

            string code = NetworkBootstrap.Instance ? NetworkBootstrap.Instance.JoinCode : "";
            _codeHudText.text = string.IsNullOrEmpty(code) ? "" : "Davet Kodu: " + code + "  (ESC ile kopyala)";

            if (_localCombat != null && _localCombat.Health != null)
            {
                float hp = _localCombat.Health.Hp.Value;
                _hpFill.fillAmount = Mathf.Clamp01(hp / CombatRules.MaxHealth);
                _hpText.text = $"{Mathf.CeilToInt(hp)} / {Mathf.RoundToInt(CombatRules.MaxHealth)}";

                float st = _localCombat.Motor != null ? _localCombat.Motor.Stamina : 100f;
                _staminaFill.fillAmount = Mathf.Clamp01(st / PlayerMotor.MaxStamina);
                _staminaText.text = $"{Mathf.CeilToInt(st)}";

                bool hasShield = _localCombat.Weapon.HasShield;
                _shieldBarGo.SetActive(hasShield);
                if (hasShield)
                    _shieldFill.fillAmount = Mathf.Clamp01(_localCombat.Health.ShieldHp.Value / CombatRules.ShieldMaxHp);

                string camMode = PlayerCamera.Instance && PlayerCamera.Instance.FirstPerson ? "1. Sahis (POV)" : "3. Sahis";
                _weaponText.text = $"{_localCombat.Weapon.Name}   |   {camMode} [V]";

                if (_slotImages != null)
                {
                    int cur = _localCombat.WeaponIndex;
                    for (int i = 0; i < _slotImages.Length; i++)
                        _slotImages[i].color = i == cur ? new Color(1f, 0.85f, 0.45f, 1f) : new Color(0.65f, 0.62f, 0.58f, 0.82f);
                }
            }

            var dir = PlayerInput.CurrentDir;
            Color activeCol = (_localCombat != null && _localCombat.State == CombatState.Block)
                ? new Color(0.35f, 0.78f, 1f, 0.95f)
                : (_localCombat != null && (_localCombat.State == CombatState.Windup || _localCombat.State == CombatState.Release))
                    ? new Color(1f, 0.28f, 0.18f, 0.95f)
                    : new Color(0.98f, 0.86f, 0.52f, 0.92f);
            Color dimCol = new Color(1f, 1f, 1f, 0.16f);

            _dirUp.color = dir == AttackDir.Up ? activeCol : dimCol;
            _dirDown.color = dir == AttackDir.Down ? activeCol : dimCol;
            _dirLeft.color = dir == AttackDir.Left ? activeCol : dimCol;
            _dirRight.color = dir == AttackDir.Right ? activeCol : dimCol;

            if (gm != null && gm.IsSpawned)
            {
                byte myTeam = _localCombat != null && _localCombat.OwnerClientId != 0 ? (byte)1 : (byte)0;
                int myGold = myTeam == 0 ? gm.RedGold.Value : gm.BlueGold.Value;
                _scoreText.text = $"KIRMIZI {gm.ScoreHost.Value} ({gm.RedAlive.Value} Asker)  |  ALTIN: {myGold}  |  ({gm.BlueAlive.Value} Asker) {gm.ScoreGuest.Value} MAVI";

                int sec = Mathf.CeilToInt(gm.Timer.Value);
                switch (gm.Phase.Value)
                {
                    case MatchPhase.Waiting:
                        _phaseText.text = "Rakip bekleniyor...";
                        _bannerText.text = string.IsNullOrEmpty(code)
                            ? "RAKIP BEKLENIYOR\nArkadasin IP ile baglansin"
                            : $"RAKIP BEKLENIYOR\nDavet Kodu: {code}";
                        break;
                    case MatchPhase.Prep:
                        string rStat = gm.RedReady.Value ? "HAZIR" : "Hazirlaniyor";
                        string bStat = gm.PracticeMode.Value ? "Bot Hazir" : (gm.BlueReady.Value ? "HAZIR" : "Hazirlaniyor");
                        _phaseText.text = $"AVLANMA & HAZIRLIK  |  Kirmizi: {rStat} - Mavi: {bStat}  |  [R] Savasi Baslat  |  [5] Sovalye(40) [6] Okcu(50) [7] Baltaci(75)";
                        _bannerText.text = "";
                        break;
                    case MatchPhase.Fighting:
                        _phaseText.text = $"SAVAS BASLADI!  {gm.CurrentArenaName}  |  {sec / 60:00}:{sec % 60:00}  |  F1 Takip  F2 Hucum  F3 Koru";
                        _bannerText.text = "";
                        break;
                    case MatchPhase.RoundEnd:
                        _phaseText.text = "Tur Bitti";
                        _bannerText.text = gm.LastWinner.Value == 0 ? "KIRMIZI ORDU KAZANDI!"
                            : gm.LastWinner.Value == 1 ? "MAVI ORDU KAZANDI!" : "BERABERE!";
                        break;
                    case MatchPhase.MatchEnd:
                        _phaseText.text = "Mac Bitti";
                        _bannerText.text = gm.ScoreHost.Value > gm.ScoreGuest.Value
                            ? "KIRMIZI IMPARATORLUK KAZANDI!" : "MAVI IMPARATORLUK KAZANDI!";
                        break;
                }
            }
        }

        void SetMenuVisible(bool show)
        {
            _menuPanel.SetActive(show);
            _hudPanel.SetActive(!show);
            _pausePanel.SetActive(false);
            _paused = false;
            ApplyCursor();
        }

        void ApplyCursor()
        {
            bool unlock = _menuPanel.activeSelf || _paused;
            Cursor.lockState = unlock ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = unlock;
            PlayerInput.Blocked = unlock;
        }

        // ---------------------------------------------------------------- UI insasi
        void BuildUI()
        {
            var canvasGo = new GameObject("DuelloCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            canvasGo.AddComponent<GraphicRaycaster>();

            BuildMainMenu(canvasGo.transform);
            BuildInGameHud(canvasGo.transform);
            BuildPauseMenu(canvasGo.transform);
        }

        void BuildMainMenu(Transform root)
        {
            _menuPanel = MakePanel(root, "MainMenu", new Color(0.04f, 0.04f, 0.05f, 0.65f));
            var card = MakeFramedBox(_menuPanel.transform, "Card", new Vector2(540, 620), Vector2.zero, UiArt.CardBg, Color.white);

            MakeLabel(card, "DUELLO", 48, new Vector2(0, 248), new Vector2(460, 64), new Color(0.95f, 0.82f, 0.48f), TextAnchor.MiddleCenter, true);
            MakeLabel(card, "Orta Cag Online 1v1 Kilic Duellosu", 18, new Vector2(0, 200), new Vector2(460, 30), new Color(0.84f, 0.80f, 0.74f), TextAnchor.MiddleCenter);

            MakeButton(card, "ODA KUR (Davet Kodu)", new Vector2(0, 132), new Vector2(420, 48), new Color(0.56f, 0.18f, 0.14f),
                () => NetworkBootstrap.Instance.HostWithCode());

            _codeInput = MakeInput(card, "Davet Kodu (orn. ABC123)", new Vector2(-80, 72), new Vector2(250, 42));
            MakeButton(card, "KODA KATIL", new Vector2(135, 72), new Vector2(150, 42), new Color(0.20f, 0.38f, 0.54f),
                () => NetworkBootstrap.Instance.JoinWithCode(_codeInput.text));

            MakeLabel(card, "— Veya Dogrudan IP / Localhost —", 15, new Vector2(0, 16), new Vector2(420, 26), new Color(0.72f, 0.68f, 0.62f), TextAnchor.MiddleCenter);

            MakeButton(card, "IP HOST AC (Port 7777)", new Vector2(0, -30), new Vector2(420, 42), new Color(0.24f, 0.34f, 0.22f),
                () => NetworkBootstrap.Instance.HostDirectIp(7777, false));

            _ipInput = MakeInput(card, "127.0.0.1", new Vector2(-80, -84), new Vector2(250, 40));
            _ipInput.text = "127.0.0.1";
            MakeButton(card, "IP KATIL", new Vector2(135, -84), new Vector2(150, 40), new Color(0.24f, 0.34f, 0.44f),
                () => NetworkBootstrap.Instance.JoinDirectIp(_ipInput.text, 7777));

            MakeButton(card, "TEK KISILIK ANTRENMAN", new Vector2(0, -150), new Vector2(420, 46), new Color(0.42f, 0.32f, 0.16f),
                () => NetworkBootstrap.Instance.HostDirectIp(7777, true));

            _menuStatus = MakeLabel(card, "Hazir", 15, new Vector2(0, -216), new Vector2(460, 64), new Color(0.95f, 0.86f, 0.55f), TextAnchor.MiddleCenter);
            MakeButton(card, "CIKIS", new Vector2(0, -272), new Vector2(180, 36), new Color(0.32f, 0.13f, 0.13f), Application.Quit);
        }

        void BuildInGameHud(Transform root)
        {
            _hudPanel = MakePanel(root, "InGameHud", Color.clear);

            // Dusuk can kirmizi ekran kenar efekti (raycast engellemez)
            var bloodGo = new GameObject("BloodOverlay");
            bloodGo.transform.SetParent(_hudPanel.transform, false);
            var br = bloodGo.AddComponent<RectTransform>(); br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one; br.offsetMin = Vector2.zero; br.offsetMax = Vector2.zero;
            _bloodOverlay = bloodGo.AddComponent<Image>();
            _bloodOverlay.color = Color.clear;
            _bloodOverlay.raycastTarget = false;

            // Sag ust: Bannerlord Kill-Feed
            _killFeedText = MakeLabel(_hudPanel.transform, "", 15, new Vector2(680, 440), new Vector2(520, 140), new Color(0.96f, 0.92f, 0.82f), TextAnchor.UpperRight, true);
            // Orta sag: Hasar sayisi popup
            _dmgPopupText = MakeLabel(_hudPanel.transform, "", 28, new Vector2(95, 22), new Vector2(200, 44), Color.yellow, TextAnchor.MiddleLeft, true);

            var topBar = MakeFramedBox(_hudPanel.transform, "TopBar", new Vector2(960, 68), new Vector2(0, 488), UiArt.BarFrame, new Color(1, 1, 1, 0.88f));
            _scoreText = MakeLabel(topBar, "", 21, new Vector2(0, 12), new Vector2(920, 32), new Color(0.98f, 0.94f, 0.86f), TextAnchor.MiddleCenter, true);
            _phaseText = MakeLabel(topBar, "", 14, new Vector2(0, -16), new Vector2(920, 24), new Color(0.95f, 0.84f, 0.48f), TextAnchor.MiddleCenter);

            _codeHudText = MakeLabel(_hudPanel.transform, "", 16, new Vector2(-680, 495), new Vector2(480, 32), new Color(0.95f, 0.88f, 0.55f), TextAnchor.MiddleLeft, true);

            _bannerText = MakeLabel(_hudPanel.transform, "", 46, new Vector2(0, 150), new Vector2(900, 130), new Color(1f, 0.90f, 0.55f), TextAnchor.MiddleCenter, true);
            _feedbackText = MakeLabel(_hudPanel.transform, "", 30, new Vector2(0, -88), new Vector2(500, 46), Color.yellow, TextAnchor.MiddleCenter, true);

            MakeRectImage(_hudPanel.transform, "Dot", Vector2.zero, new Vector2(4, 4), new Color(1, 1, 1, 0.7f));
            _dirUp = MakeChevron(_hudPanel.transform, "DirUp", new Vector2(0, 28), 0f);
            _dirDown = MakeChevron(_hudPanel.transform, "DirDown", new Vector2(0, -28), 180f);
            _dirLeft = MakeChevron(_hudPanel.transform, "DirLeft", new Vector2(-28, 0), 90f);
            _dirRight = MakeChevron(_hudPanel.transform, "DirRight", new Vector2(28, 0), -90f);

            // Alt orta: Hunt tarzi 3 bolmeli dovme demir + cam tup Can & Stamina barlari (seffaf arka plan)
            var barRoot = new GameObject("HuntBars");
            barRoot.transform.SetParent(_hudPanel.transform, false);
            var brt = barRoot.AddComponent<RectTransform>();
            brt.anchoredPosition = new Vector2(0, -458);
            brt.sizeDelta = new Vector2(600, 96);

            // Ustteki 0 - 50 - 100 metal sekmeleri
            string[] ticks = { "0", "33", "66", "100" };
            float[] tickX = { -258f, -86f, 86f, 258f };
            for (int i = 0; i < ticks.Length; i++)
            {
                var tab = MakeFramedBox(barRoot.transform, "Tick_" + i, new Vector2(36, 19), new Vector2(tickX[i], 28), UiArt.HuntTickTab, Color.white);
                MakeLabel(tab, ticks[i], 11, Vector2.zero, new Vector2(34, 18), new Color(0.84f, 0.72f, 0.44f), TextAnchor.MiddleCenter, true);
            }

            // Can tup cercevesi + kirmizi cam dolgu
            var hpFrameGo = new GameObject("HuntHpFrame");
            hpFrameGo.transform.SetParent(barRoot.transform, false);
            var hpRt = hpFrameGo.AddComponent<RectTransform>(); hpRt.anchoredPosition = new Vector2(0, 6); hpRt.sizeDelta = new Vector2(560, 32);
            var hpFrameImg = hpFrameGo.AddComponent<Image>(); hpFrameImg.sprite = UiArt.HuntHpFrame; hpFrameImg.color = Color.white;

            var hpFillGo = new GameObject("HuntHpFill");
            hpFillGo.transform.SetParent(hpFrameGo.transform, false);
            var hpFillRt = hpFillGo.AddComponent<RectTransform>();
            hpFillRt.anchorMin = Vector2.zero; hpFillRt.anchorMax = Vector2.one;
            hpFillRt.offsetMin = new Vector2(23, 6); hpFillRt.offsetMax = new Vector2(-23, -6);
            _hpFill = hpFillGo.AddComponent<Image>();
            _hpFill.sprite = UiArt.HuntHpFill;
            _hpFill.type = Image.Type.Filled;
            _hpFill.fillMethod = Image.FillMethod.Horizontal;
            _hpFill.fillAmount = 1f;
            _hpText = MakeLabel(hpFrameGo.transform, "", 12, Vector2.zero, new Vector2(120, 20), new Color(1, 1, 1, 0.85f), TextAnchor.MiddleCenter, true);

            // Stamina (altin cam tup) — hemen altinda
            var stFrameGo = new GameObject("HuntStFrame");
            stFrameGo.transform.SetParent(barRoot.transform, false);
            var stRt = stFrameGo.AddComponent<RectTransform>(); stRt.anchoredPosition = new Vector2(0, -18); stRt.sizeDelta = new Vector2(460, 18);
            var stFrameImg = stFrameGo.AddComponent<Image>(); stFrameImg.sprite = UiArt.HuntStaminaFrame; stFrameImg.color = Color.white;

            var stFillGo = new GameObject("HuntStFill");
            stFillGo.transform.SetParent(stFrameGo.transform, false);
            var stFillRt = stFillGo.AddComponent<RectTransform>();
            stFillRt.anchorMin = Vector2.zero; stFillRt.anchorMax = Vector2.one;
            stFillRt.offsetMin = new Vector2(17, 4); stFillRt.offsetMax = new Vector2(-17, -4);
            _staminaFill = stFillGo.AddComponent<Image>();
            _staminaFill.sprite = UiArt.HuntStaminaFill;
            _staminaFill.type = Image.Type.Filled;
            _staminaFill.fillMethod = Image.FillMethod.Horizontal;
            _staminaFill.fillAmount = 1f;
            _staminaText = MakeLabel(stFrameGo.transform, "", 10, Vector2.zero, new Vector2(80, 14), Color.clear, TextAnchor.MiddleCenter);

            // Kalkan bari (ince celik mavi, sadece kalkan varsa gorunur)
            var shRow = new GameObject("ShieldRow");
            shRow.transform.SetParent(barRoot.transform, false);
            var shRt = shRow.AddComponent<RectTransform>(); shRt.anchoredPosition = new Vector2(0, -34); shRt.sizeDelta = new Vector2(360, 10);
            var shBg = shRow.AddComponent<Image>(); shBg.color = new Color(0.08f, 0.08f, 0.1f, 0.78f);
            var shFillGo = new GameObject("ShFill");
            shFillGo.transform.SetParent(shRow.transform, false);
            var shFRt = shFillGo.AddComponent<RectTransform>(); shFRt.anchorMin = Vector2.zero; shFRt.anchorMax = Vector2.one; shFRt.offsetMin = new Vector2(2, 2); shFRt.offsetMax = new Vector2(-2, -2);
            _shieldFill = shFillGo.AddComponent<Image>();
            _shieldFill.sprite = UiArt.HuntStaminaFill;
            _shieldFill.color = new Color(0.32f, 0.68f, 0.98f);
            _shieldFill.type = Image.Type.Filled;
            _shieldFill.fillMethod = Image.FillMethod.Horizontal;
            _shieldFill.fillAmount = 1f;
            _shieldBarGo = shRow;

            // Sol alt: Aktif silah & kamera bilgisi
            _weaponText = MakeLabel(_hudPanel.transform, "", 15, new Vector2(-720, -496), new Vector2(440, 26), new Color(0.94f, 0.88f, 0.74f), TextAnchor.MiddleLeft, true);

            MakeLabel(_hudPanel.transform,
                "Sol Tik: Saldiri (Fare Yonu)  |  Sag Tik: Blok / Parry\nQ: Feint  |  E: Tekme  |  V: 1./3. Sahis  |  Shift: Kosu  |  ESC: Menu",
                14, new Vector2(615, -488), new Vector2(610, 48), new Color(0.92f, 0.90f, 0.84f, 0.82f), TextAnchor.LowerRight, true);

            _loadoutPanel = new GameObject("Loadout");
            _loadoutPanel.transform.SetParent(_hudPanel.transform, false);
            var lrt = _loadoutPanel.AddComponent<RectTransform>();
            lrt.anchoredPosition = new Vector2(0, -372);
            lrt.sizeDelta = new Vector2(760, 52);

            _slotImages = new Image[WeaponLibrary.All.Length];
            for (int i = 0; i < WeaponLibrary.All.Length; i++)
            {
                int idx = i;
                float x = -270f + i * 180f;
                var slot = MakeFramedBox(_loadoutPanel.transform, "Slot_" + i, new Vector2(170, 46), new Vector2(x, 0), UiArt.SlotBg, Color.white);
                _slotImages[i] = slot.GetComponent<Image>();
                var btn = slot.gameObject.AddComponent<Button>();
                btn.targetGraphic = _slotImages[i];
                btn.onClick.AddListener(() => { if (_localCombat != null) _localCombat.SelectWeapon(idx); });
                MakeLabel(slot, $"[{i + 1}] {WeaponLibrary.All[i].Name}", 14, Vector2.zero, new Vector2(162, 40), new Color(0.96f, 0.92f, 0.84f), TextAnchor.MiddleCenter, true);
            }
        }

        void BuildPauseMenu(Transform root)
        {
            _pausePanel = MakePanel(root, "PauseMenu", new Color(0, 0, 0, 0.65f));
            var box = MakeFramedBox(_pausePanel.transform, "Box", new Vector2(440, 440), Vector2.zero, UiArt.CardBg, Color.white);
            MakeLabel(box, "DURAKLATILDI & AYARLAR", 24, new Vector2(0, 180), new Vector2(400, 40), new Color(0.95f, 0.84f, 0.52f), TextAnchor.MiddleCenter, true);

            // Fare Hassasiyeti
            _sensLabel = MakeLabel(box, $"Fare Hassasiyeti: {PlayerInput.Sensitivity:0.0}x", 16, new Vector2(-40, 118), new Vector2(240, 30), Color.white, TextAnchor.MiddleLeft);
            MakeButton(box, "-", new Vector2(115, 118), new Vector2(40, 32), new Color(0.28f, 0.26f, 0.24f), () =>
            {
                PlayerInput.Sensitivity = Mathf.Clamp(PlayerInput.Sensitivity - 0.25f, 0.5f, 5f);
                _sensLabel.text = $"Fare Hassasiyeti: {PlayerInput.Sensitivity:0.0}x";
            });
            MakeButton(box, "+", new Vector2(165, 118), new Vector2(40, 32), new Color(0.28f, 0.26f, 0.24f), () =>
            {
                PlayerInput.Sensitivity = Mathf.Clamp(PlayerInput.Sensitivity + 0.25f, 0.5f, 5f);
                _sensLabel.text = $"Fare Hassasiyeti: {PlayerInput.Sensitivity:0.0}x";
            });

            // Ses Seviyesi
            _volLabel = MakeLabel(box, $"Ses Seviyesi: {Mathf.RoundToInt(AudioListener.volume * 100)}%", 16, new Vector2(-40, 72), new Vector2(240, 30), Color.white, TextAnchor.MiddleLeft);
            MakeButton(box, "-", new Vector2(115, 72), new Vector2(40, 32), new Color(0.28f, 0.26f, 0.24f), () =>
            {
                AudioListener.volume = Mathf.Clamp01(AudioListener.volume - 0.15f);
                _volLabel.text = $"Ses Seviyesi: {Mathf.RoundToInt(AudioListener.volume * 100)}%";
            });
            MakeButton(box, "+", new Vector2(165, 72), new Vector2(40, 32), new Color(0.28f, 0.26f, 0.24f), () =>
            {
                AudioListener.volume = Mathf.Clamp01(AudioListener.volume + 0.15f);
                _volLabel.text = $"Ses Seviyesi: {Mathf.RoundToInt(AudioListener.volume * 100)}%";
            });

            // Grafik Kalitesi (FPS ayari)
            _qualLabel = MakeLabel(box, "Grafik Kalitesi: ORTA", 16, new Vector2(-40, 26), new Vector2(240, 30), Color.white, TextAnchor.MiddleLeft);
            MakeButton(box, "DEGISTIR", new Vector2(140, 26), new Vector2(100, 32), new Color(0.30f, 0.34f, 0.28f), CycleGraphicsQuality);

            MakeButton(box, "DEVAM ET", new Vector2(0, -48), new Vector2(300, 42), new Color(0.22f, 0.45f, 0.28f), () =>
            {
                _paused = false; _pausePanel.SetActive(false); ApplyCursor();
            });
            MakeButton(box, "DAVET KODUNU KOPYALA", new Vector2(0, -100), new Vector2(300, 40), new Color(0.25f, 0.35f, 0.5f), () =>
            {
                if (NetworkBootstrap.Instance != null && !string.IsNullOrEmpty(NetworkBootstrap.Instance.JoinCode))
                    GUIUtility.systemCopyBuffer = NetworkBootstrap.Instance.JoinCode;
            });
            MakeButton(box, "ANA MENUYE DON", new Vector2(0, -152), new Vector2(300, 40), new Color(0.5f, 0.18f, 0.18f), () =>
            {
                NetworkBootstrap.Instance.Disconnect();
            });
            _pausePanel.SetActive(false);
        }

        void CycleGraphicsQuality()
        {
            _qualityLevel = (_qualityLevel + 1) % 3;
            string[] names = { "DUSUK (Yuksek FPS)", "ORTA", "YUKSEK" };
            _qualLabel.text = "Grafik: " + names[_qualityLevel];
            var t = Terrain.activeTerrain;
            if (t != null)
            {
                t.treeDistance = _qualityLevel == 0 ? 150f : (_qualityLevel == 1 ? 260f : 380f);
                t.treeMaximumFullLODCount = _qualityLevel == 0 ? 15 : (_qualityLevel == 1 ? 35 : 70);
                t.heightmapPixelError = _qualityLevel == 0 ? 22f : (_qualityLevel == 1 ? 12f : 6f);
            }
            var cam = Camera.main;
            if (cam != null) cam.farClipPlane = _qualityLevel == 0 ? 320f : (_qualityLevel == 1 ? 480f : 650f);
        }

        // ---------------------------------------------------------------- UI yardimcilari
        GameObject MakePanel(Transform parent, string name, Color col)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            if (col.a > 0f) { var img = go.AddComponent<Image>(); img.color = col; }
            return go;
        }

        Transform MakeFramedBox(Transform parent, string name, Vector2 size, Vector2 pos, Sprite sprite, Color tint)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.sizeDelta = size; rt.anchoredPosition = pos;
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            img.color = tint;
            return go.transform;
        }

        Image MakeRectImage(Transform parent, string name, Vector2 pos, Vector2 size, Color col)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            var img = go.AddComponent<Image>(); img.color = col;
            return img;
        }

        Image MakeChevron(Transform parent, string name, Vector2 pos, float angleZ)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(26, 17);
            rt.localRotation = Quaternion.Euler(0, 0, angleZ);
            var img = go.AddComponent<Image>();
            img.sprite = UiArt.ArrowUp;
            img.color = Color.white;
            return img;
        }

        Text MakeLabel(Transform parent, string text, int size, Vector2 pos, Vector2 box, Color col, TextAnchor align, bool shadow = false)
        {
            var go = new GameObject("Lbl");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchoredPosition = pos; rt.sizeDelta = box;
            var t = go.AddComponent<Text>();
            t.font = _font; t.fontSize = size; t.text = text; t.color = col; t.alignment = align;
            if (shadow)
            {
                var sh = go.AddComponent<Shadow>();
                sh.effectColor = new Color(0, 0, 0, 0.85f);
                sh.effectDistance = new Vector2(1.5f, -1.5f);
            }
            return t;
        }

        void MakeButton(Transform parent, string label, Vector2 pos, Vector2 size, Color col, UnityEngine.Events.UnityAction onClick)
        {
            var box = MakeFramedBox(parent, "Btn_" + label, size, pos, UiArt.SlotBg, col);
            var img = box.GetComponent<Image>();
            var btn = box.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(onClick);
            MakeLabel(box, label, 16, Vector2.zero, size, new Color(0.98f, 0.95f, 0.88f), TextAnchor.MiddleCenter, true);
        }

        InputField MakeInput(Transform parent, string placeholder, Vector2 pos, Vector2 size)
        {
            var box = MakeFramedBox(parent, "Input", size, pos, UiArt.SlotBg, new Color(0.18f, 0.17f, 0.19f));
            var inp = box.gameObject.AddComponent<InputField>();
            var txt = MakeLabel(box, "", 16, Vector2.zero, size - new Vector2(16, 4), Color.white, TextAnchor.MiddleLeft);
            var ph = MakeLabel(box, placeholder, 15, Vector2.zero, size - new Vector2(16, 4), new Color(0.6f, 0.58f, 0.55f), TextAnchor.MiddleLeft);
            inp.textComponent = txt;
            inp.placeholder = ph;
            return inp;
        }
    }
}
