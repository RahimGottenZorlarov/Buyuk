using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Duello
{
    public enum MatchPhase : byte { Waiting = 0, Prep = 1, Fighting = 2, RoundEnd = 3, MatchEnd = 4 }

    /// Bannerlord Meydan Savasi & Avlanma Yoneticisi:
    /// 1) Iki taraf birbirinden ~110m uzakta baslar (Hazirlik & Avlanma Fazi).
    /// 2) Oyuncular ormanda Geyik, Yaban Domuzu, Kurt, Ayi avlayip Altin kazanir ve [B] / [5-7] ile ordusuna asker alir.
    /// 3) Kirmizi ve Mavi lider [R] tusuna basinca Savas Borusu calar ve iki ordu birbirine hucum eder!
    public class GameManager : NetworkBehaviour
    {
        public static GameManager Instance { get; private set; }

        public const int RoundsToWin = 3;
        public const int InitialArmyPerTeam = 5;    // Baslangic muhafizlari (avlanip para ile buyutulur!)
        public const int StartGold = 80;
        public const float FightDuration = 300f;
        public const float RoundEndDuration = 5f;

        [Header("Prefablar (DuelloSetup doldurur)")]
        public GameObject SoldierPrefab;
        public GameObject ArcherPrefab;
        public GameObject AnimalPrefab;

        public static readonly Vector3[] ArenaCenters =
        {
            new Vector3(500f, 0f, 500f),   // Buyuk Yesil Vadi
            new Vector3(330f, 0f, 650f),   // Harabe Kale Cevresi
            new Vector3(680f, 0f, 380f),   // Kayalik Tepe
        };
        public static readonly string[] ArenaNames = { "Yesil Vadi", "Harabe Kale", "Kayalik Tepe" };

        public readonly NetworkVariable<MatchPhase> Phase = new(MatchPhase.Waiting);
        public readonly NetworkVariable<float> Timer = new(0f);
        public readonly NetworkVariable<int> Round = new(0);
        public readonly NetworkVariable<int> ScoreHost = new(0);
        public readonly NetworkVariable<int> ScoreGuest = new(0);
        public readonly NetworkVariable<int> LastWinner = new(-1);
        public readonly NetworkVariable<bool> PracticeMode = new(false);
        public readonly NetworkVariable<int> RedAlive = new(0);
        public readonly NetworkVariable<int> BlueAlive = new(0);
        public readonly NetworkVariable<int> RedGold = new(StartGold);
        public readonly NetworkVariable<int> BlueGold = new(StartGold);
        public readonly NetworkVariable<bool> RedReady = new(false);
        public readonly NetworkVariable<bool> BlueReady = new(false);

        readonly List<NetworkObject> _spawnedSoldiers = new();
        readonly List<NetworkObject> _spawnedAnimals = new();

        public bool CanFight => Phase.Value == MatchPhase.Prep || Phase.Value == MatchPhase.Fighting || PracticeMode.Value;
        public bool ArmyCanEngage => Phase.Value == MatchPhase.Fighting;
        public string CurrentArenaName => ArenaNames[Mathf.Abs(Round.Value) % ArenaNames.Length];

        void Awake() => Instance = this;

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                NetworkManager.Singleton.OnClientConnectedCallback += OnClientConnected;
                NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;
                Phase.Value = MatchPhase.Waiting;
                Round.Value = 0;
                ScoreHost.Value = 0;
                ScoreGuest.Value = 0;
                LastWinner.Value = -1;
                SpawnAllToArena(0);
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer && NetworkManager.Singleton != null)
            {
                NetworkManager.Singleton.OnClientConnectedCallback -= OnClientConnected;
                NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnected;
            }
        }

        void OnClientConnected(ulong clientId)
        {
            if (!IsServer) return;
            var count = NetworkManager.Singleton.ConnectedClientsIds.Count;
            if (count == 1) SpawnPlayerAt(clientId, 0, 0);
            else if (count >= 2 && Phase.Value == MatchPhase.Waiting)
            {
                PracticeMode.Value = false;
                StartMatch();
            }
        }

        void OnClientDisconnected(ulong clientId)
        {
            if (!IsServer) return;
            if (NetworkManager.Singleton.ConnectedClientsIds.Count < 2)
            {
                Phase.Value = MatchPhase.Waiting;
                ScoreHost.Value = 0; ScoreGuest.Value = 0; Round.Value = 0;
                ClearArmies();
                SetPlayersFrozen(false);
            }
        }

        public void StartPractice()
        {
            if (!IsServer) return;
            PracticeMode.Value = true;
            BeginPrepPhase(0);
        }

        public void StartMatch()
        {
            if (!IsServer) return;
            ScoreHost.Value = 0; ScoreGuest.Value = 0; Round.Value = 0; LastWinner.Value = -1;
            BeginNextRound();
        }

        void BeginNextRound()
        {
            Round.Value++;
            int arenaIdx = (Round.Value - 1) % ArenaCenters.Length;
            BeginPrepPhase(arenaIdx);
        }

        void BeginPrepPhase(int arenaIdx)
        {
            ResetAllPlayers();
            SpawnAllToArena(arenaIdx);
            SpawnArmies(arenaIdx);
            SpawnWildlife(arenaIdx);
            SetPlayersFrozen(false);
            RedGold.Value = StartGold;
            BlueGold.Value = StartGold;
            RedReady.Value = false;
            BlueReady.Value = false;
            Phase.Value = MatchPhase.Prep;
            Timer.Value = 0f;
        }

        void ClearArmies()
        {
            foreach (var no in _spawnedSoldiers)
                if (no != null && no.IsSpawned) no.Despawn(true);
            _spawnedSoldiers.Clear();
        }

        void ClearWildlife()
        {
            foreach (var no in _spawnedAnimals)
                if (no != null && no.IsSpawned) no.Despawn(true);
            _spawnedAnimals.Clear();
        }

        void SpawnArmies(int arenaIdx)
        {
            if (!IsServer || SoldierPrefab == null) return;
            ClearArmies();
            var center = ArenaCenters[arenaIdx % ArenaCenters.Length];

            // Iki ordu birbirinden ~110m uzakta kamplarinda baslar!
            for (byte team = 0; team < 2; team++)
            {
                float zSign = team == 0 ? -1f : 1f;
                float yaw = team == 0 ? 0f : 180f;
                for (int i = 0; i < InitialArmyPerTeam; i++)
                {
                    SoldierClass cls = i < 3 ? SoldierClass.Swordsman : (i == 3 ? SoldierClass.HeavyAxeman : SoldierClass.Archer);
                    float xOff = (i - 2f) * 2.8f;
                    float zOff = zSign * 58f;
                    var pos = center + new Vector3(xOff, 0f, zOff);
                    pos.y = SampleGround(pos);
                    SpawnOneSoldier(team, cls, pos, yaw);
                }
            }
            UpdateArmyCounts();
        }

        void SpawnOneSoldier(byte team, SoldierClass cls, Vector3 pos, float yaw)
        {
            var prefab = (cls == SoldierClass.Archer && ArcherPrefab != null) ? ArcherPrefab : SoldierPrefab;
            if (prefab == null) return;
            pos.y = SampleGround(pos);
            var go = Instantiate(prefab, pos, Quaternion.Euler(0f, yaw, 0f));
            var sol = go.GetComponent<ArmySoldier>();
            var no = go.GetComponent<NetworkObject>();
            if (sol != null) { sol.Team.Value = team; sol.ClassId.Value = (byte)cls; }
            no.Spawn(true);
            _spawnedSoldiers.Add(no);
        }

        void SpawnWildlife(int arenaIdx)
        {
            if (!IsServer || SoldierPrefab == null) return;
            ClearWildlife();
            var center = ArenaCenters[arenaIdx % ArenaCenters.Length];
            var rng = new System.Random(Round.Value * 100 + 42);

            // Haritanin etrafinda 4 Haydut Kampi (her kampta 2 zirhli haydut = 8 haydut -> yuksek FPS + +60/+100 Altin!)
            for (int camp = 0; camp < 4; camp++)
            {
                float ang = (camp / 4f) * Mathf.PI * 2f + 0.45f;
                float dist = 46f + (camp % 2) * 24f;
                var campPos = center + new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                for (int m = 0; m < 2; m++)
                {
                    float a2 = m * Mathf.PI;
                    var pos = campPos + new Vector3(Mathf.Cos(a2) * 2.2f, 0f, Mathf.Sin(a2) * 2.2f);
                    pos.y = SampleGround(pos);
                    SoldierClass cls = m == 0 ? SoldierClass.HeavyAxeman : SoldierClass.Swordsman;
                    var go = Instantiate(SoldierPrefab, pos, Quaternion.Euler(0f, (float)(rng.NextDouble() * 360f), 0f));
                    var sol = go.GetComponent<ArmySoldier>();
                    var no = go.GetComponent<NetworkObject>();
                    if (sol != null) { sol.Team.Value = 2; sol.ClassId.Value = (byte)cls; }
                    no.Spawn(true);
                    _spawnedAnimals.Add(no);
                }
            }

            // Haritanin oynanabilir alanina HOMOJEN olarak 16 adet Boz Kurt dagit (340..660m -> cikar cikmaz etrafta gorunurler!)
            if (AnimalPrefab != null)
            {
                for (int gz = 0; gz < 4; gz++)
                {
                    for (int gx = 0; gx < 4; gx++)
                    {
                        float wx = Mathf.Lerp(350f, 650f, (gx + 0.5f) / 4f) + (float)(rng.NextDouble() * 34.0 - 17.0);
                        float wz = Mathf.Lerp(350f, 650f, (gz + 0.5f) / 4f) + (float)(rng.NextDouble() * 34.0 - 17.0);
                        // Kale avlusunun icinden disari it
                        if (Vector2.Distance(new Vector2(wx, wz), new Vector2(330, 650)) < 26f) wx += 32f;
                        var pos = new Vector3(wx, SampleGround(new Vector3(wx, 0f, wz)), wz);
                        var go = Instantiate(AnimalPrefab, pos, Quaternion.Euler(0f, (float)(rng.NextDouble() * 360f), 0f));
                        var wa = go.GetComponent<WildAnimal>();
                        var no = go.GetComponent<NetworkObject>();
                        if (wa != null) wa.KindId.Value = (byte)AnimalKind.Wolf;
                        no.Spawn(true);
                        _spawnedAnimals.Add(no);
                    }
                }
            }
        }

        public void ServerAddGold(byte team, int amount)
        {
            if (!IsServer) return;
            if (team == 0) RedGold.Value += amount;
            else BlueGold.Value += amount;
        }

        [Rpc(SendTo.Server)]
        public void BuySoldierRpc(byte team, byte classByte, Vector3 nearPos, float yaw)
        {
            var cls = (SoldierClass)classByte;
            int cost = cls == SoldierClass.Swordsman ? 40 : (cls == SoldierClass.Archer ? 50 : 75);
            int cur = team == 0 ? RedGold.Value : BlueGold.Value;
            if (cur < cost) return;
            if (team == 0) RedGold.Value -= cost; else BlueGold.Value -= cost;

            var spawnPos = nearPos + new Vector3(Random.Range(-3.5f, 3.5f), 0f, Random.Range(-3.5f, 3.5f));
            SpawnOneSoldier(team, cls, spawnPos, yaw);
            UpdateArmyCounts();
            PlayWarhornRpc(spawnPos);
        }

        [Rpc(SendTo.Server)]
        public void LeaderStartWarRpc(byte team)
        {
            if (Phase.Value != MatchPhase.Prep) return;
            if (team == 0) RedReady.Value = true;
            else BlueReady.Value = true;

            bool bothReady = PracticeMode.Value ? RedReady.Value : (RedReady.Value && BlueReady.Value);
            if (bothReady)
            {
                Phase.Value = MatchPhase.Fighting;
                Timer.Value = FightDuration;
                // Tum ordulara otomatik HUCUM emri + Savas Borusu!
                foreach (var no in _spawnedSoldiers)
                {
                    if (no == null || !no.IsSpawned) continue;
                    var s = no.GetComponent<ArmySoldier>();
                    if (s != null) s.CurrentOrder = ArmyOrder.Charge;
                }
                PlayWarhornRpc(ArenaCenters[Mathf.Abs(Round.Value) % ArenaCenters.Length]);
            }
        }

        void UpdateArmyCounts()
        {
            int r = 0, b = 0;
            foreach (var no in _spawnedSoldiers)
            {
                if (no == null || !no.IsSpawned) continue;
                var s = no.GetComponent<ArmySoldier>();
                if (s != null && !s.IsDead) { if (s.Team.Value == 0) r++; else b++; }
            }
            RedAlive.Value = r;
            BlueAlive.Value = b;
        }

        [Rpc(SendTo.Server)]
        public void OrderArmyRpc(byte team, byte orderByte, Vector3 holdPos)
        {
            var ord = (ArmyOrder)orderByte;
            foreach (var no in _spawnedSoldiers)
            {
                if (no == null || !no.IsSpawned) continue;
                var s = no.GetComponent<ArmySoldier>();
                if (s != null && !s.IsDead && s.Team.Value == team)
                {
                    s.CurrentOrder = ord;
                    if (ord == ArmyOrder.Hold) s.HoldPosition = holdPos + new Vector3(Random.Range(-4f, 4f), 0f, Random.Range(-3f, 3f));
                }
            }
            PlayWarhornRpc(holdPos);
        }

        [Rpc(SendTo.Everyone)]
        void PlayWarhornRpc(Vector3 pos) => CombatFx.PlayWarhorn(pos);

        [Rpc(SendTo.Everyone)]
        public void BroadcastKillRpc(string killer, string weapon, string victim, byte killerTeam)
        {
            if (GameHUD.Instance != null) GameHUD.Instance.AddKillFeed(killer, weapon, victim, killerTeam);
        }

        float _countTick;
        void Update()
        {
            if (!IsSpawned || !IsServer) return;
            _countTick -= Time.deltaTime;
            if (_countTick <= 0f) { _countTick = 0.5f; UpdateArmyCounts(); }
            if (Phase.Value == MatchPhase.Waiting || Phase.Value == MatchPhase.Prep) return;

            Timer.Value = Mathf.Max(0f, Timer.Value - Time.deltaTime);
            if (Timer.Value > 0f) return;

            switch (Phase.Value)
            {
                case MatchPhase.Fighting:
                    EndRoundByTimeout();
                    break;
                case MatchPhase.RoundEnd:
                    if (!PracticeMode.Value && (ScoreHost.Value >= RoundsToWin || ScoreGuest.Value >= RoundsToWin))
                    {
                        Phase.Value = MatchPhase.MatchEnd;
                        Timer.Value = 6f;
                    }
                    else BeginNextRound();
                    break;
                case MatchPhase.MatchEnd:
                    if (NetworkManager.Singleton.ConnectedClientsIds.Count >= 2) StartMatch();
                    else Phase.Value = MatchPhase.Waiting;
                    break;
            }
        }

        public void ServerOnPlayerDied(ulong deadClientId, ulong killerClientId)
        {
            if (!IsServer) return;
            if (PracticeMode.Value || Phase.Value == MatchPhase.Prep)
            {
                // Hazirlik veya antrenmanda olursen kampa geri dogarsin
                int slot = deadClientId == NetworkManager.ServerClientId ? 0 : 1;
                if (NetworkManager.Singleton.ConnectedClients.TryGetValue(deadClientId, out var c) && c.PlayerObject != null)
                {
                    c.PlayerObject.GetComponent<Health>()?.ServerReset();
                    c.PlayerObject.GetComponent<CombatController>()?.ResetCombatRpc();
                }
                SpawnPlayerAt(deadClientId, Mathf.Abs(Round.Value) % ArenaCenters.Length, slot);
                return;
            }
            if (Phase.Value != MatchPhase.Fighting) return;

            bool hostDied = deadClientId == NetworkManager.ServerClientId;
            if (hostDied) { ScoreGuest.Value++; LastWinner.Value = 1; }
            else { ScoreHost.Value++; LastWinner.Value = 0; }
            Phase.Value = MatchPhase.RoundEnd;
            Timer.Value = RoundEndDuration;
        }

        void EndRoundByTimeout()
        {
            if (RedAlive.Value > BlueAlive.Value) { ScoreHost.Value++; LastWinner.Value = 0; }
            else if (BlueAlive.Value > RedAlive.Value) { ScoreGuest.Value++; LastWinner.Value = 1; }
            else LastWinner.Value = -1;
            Phase.Value = MatchPhase.RoundEnd;
            Timer.Value = RoundEndDuration;
        }

        void ResetAllPlayers()
        {
            foreach (var kv in NetworkManager.Singleton.ConnectedClients)
            {
                var po = kv.Value.PlayerObject;
                if (po == null) continue;
                po.GetComponent<Health>()?.ServerReset();
                po.GetComponent<CombatController>()?.ResetCombatRpc();
            }
        }

        void SpawnAllToArena(int arenaIdx)
        {
            var ids = new List<ulong>(NetworkManager.Singleton.ConnectedClientsIds);
            for (int i = 0; i < ids.Count; i++) SpawnPlayerAt(ids[i], arenaIdx, i);
        }

        void SpawnPlayerAt(ulong clientId, int arenaIdx, int slot)
        {
            if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(clientId, out var client) || client.PlayerObject == null) return;
            var center = ArenaCenters[arenaIdx % ArenaCenters.Length];
            // Iki taraf birbirinden 110 metre uzakta baslar!
            float dist = 55f;
            Vector3 pos = center + (slot == 0 ? new Vector3(0, 0, -dist) : new Vector3(0, 0, dist));
            pos.y = SampleGround(pos) + 0.15f;
            float yaw = slot == 0 ? 0f : 180f;
            client.PlayerObject.GetComponent<PlayerMotor>()?.TeleportRpc(pos, yaw);
        }

        void SetPlayersFrozen(bool frozen) => SetFrozenRpc(frozen);

        [Rpc(SendTo.Everyone)]
        void SetFrozenRpc(bool frozen)
        {
            foreach (var m in FindObjectsByType<PlayerMotor>(FindObjectsSortMode.None)) m.Frozen = frozen;
        }

        public static float SampleGround(Vector3 p)
        {
            var t = Terrain.activeTerrain;
            return t != null ? t.SampleHeight(p) + t.transform.position.y : 0f;
        }
    }
}
