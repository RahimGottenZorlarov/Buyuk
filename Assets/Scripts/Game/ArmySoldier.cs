using Unity.Netcode;
using UnityEngine;

namespace Duello
{
    public enum ArmyOrder : byte { Charge = 0, Follow = 1, Hold = 2 }
    public enum SoldierClass : byte { Swordsman = 0, Archer = 1, HeavyAxeman = 2 }

    /// Bannerlord tarzi AI ordu askeri (Server-authoritative):
    /// 3 sinif: Kilic-Kalkan Sovalye, Okcu (ucan fiziksel ok), Agir Baltaci (yuksek HP & hasar).
    public class ArmySoldier : NetworkBehaviour
    {
        public GameObject WeaponPrefab;
        public GameObject AxePrefab;
        public GameObject BowPrefab;
        public GameObject ShieldPrefab;

        public readonly NetworkVariable<byte> Team = new(0);         // 0 = Kirmizi, 1 = Mavi, 2 = Haydut (Bandit)
        public readonly NetworkVariable<byte> ClassId = new(0);      // 0 = Sovalye, 1 = Okcu, 2 = Baltaci
        public readonly NetworkVariable<float> Hp = new(90f);
        public readonly NetworkVariable<bool> Dead = new(false);
        public readonly NetworkVariable<byte> AnimState = new(0);    // 0=Idle, 1=Run, 2=Block, 3=Dead

        public bool IsDead => Dead.Value;
        public bool IsBandit => Team.Value == 2;
        public SoldierClass Class => (SoldierClass)ClassId.Value;
        public ArmyOrder CurrentOrder { get; set; } = ArmyOrder.Charge;
        public Vector3 HoldPosition { get; set; }

        public string DisplayName
        {
            get
            {
                if (IsBandit) return Class == SoldierClass.HeavyAxeman ? "Haydut Reisi" : "Haydut";
                string t = Team.Value == 0 ? "Kirmizi" : "Mavi";
                switch (Class)
                {
                    case SoldierClass.Archer: return t + " Okcu";
                    case SoldierClass.HeavyAxeman: return t + " Baltaci";
                    default: return t + " Sovalye";
                }
            }
        }

        Animator _anim;
        Transform _hipsBone;
        float _attackCooldown;
        float _blockTimer;
        float _strafeSign = 1f;
        float _retargetTimer;
        float _banditRespawnTimer;
        bool _banditProvoked;
        Transform _target;
        bool _visualReady;

        public override void OnNetworkSpawn()
        {
            SetupVisual();
            Team.OnValueChanged += (_, __) => ApplyTeamCape();
            Dead.OnValueChanged += (_, n) =>
            {
                if (_anim != null) _anim.SetBool("Dead", n);
                SetHitZonesEnabled(!n);
            };
            if (IsServer)
            {
                HoldPosition = transform.position;
                _strafeSign = Random.value > 0.5f ? 1f : -1f;
                _attackCooldown = Random.Range(0.5f, 1.4f);
                Hp.Value = Class == SoldierClass.HeavyAxeman ? 130f : (Class == SoldierClass.Archer ? 65f : 90f);
            }
        }

        void SetupVisual()
        {
            if (_visualReady) return;
            _visualReady = true;

            _anim = GetComponentInChildren<Animator>();
            if (_anim != null)
            {
                _anim.applyRootMotion = false;
                // Ekran disindaki NPC'leri bosuna anime etme -> dev CPU/FPS kazanci!
                _anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                _hipsBone = _anim.GetBoneTransform(HumanBodyBones.Hips);
            }
            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = false;

            if (_anim != null && _anim.isHuman)
            {
                var rHand = _anim.GetBoneTransform(HumanBodyBones.RightHand);
                GameObject wep = Class == SoldierClass.HeavyAxeman && AxePrefab != null ? AxePrefab
                    : (Class == SoldierClass.Archer ? null : WeaponPrefab);
                if (rHand != null && wep != null)
                {
                    var ws = new GameObject("WeaponSocket").transform;
                    ws.SetParent(rHand, false);
                    var thumb = _anim.GetBoneTransform(HumanBodyBones.RightThumbProximal);
                    var middle = _anim.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
                    if (thumb != null && middle != null)
                    {
                        Vector3 fDir = (middle.position - rHand.position).normalized;
                        Vector3 tDir = (thumb.position - rHand.position).normalized;
                        Vector3 bDir = Vector3.ProjectOnPlane(tDir, fDir).normalized;
                        ws.position = Vector3.Lerp(rHand.position, middle.position, 0.55f);
                        ws.rotation = Quaternion.LookRotation(bDir.sqrMagnitude > 0.01f ? bDir : tDir, fDir);
                    }
                    var w = Instantiate(wep, ws);
                    w.transform.localPosition = Vector3.zero;
                    // Kilic keskin yuzu 180 derece disari, balta kesici agzi one bakar
                    w.transform.localRotation = Class == SoldierClass.HeavyAxeman ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.Euler(0f, 0f, 180f);
                    if (Class == SoldierClass.HeavyAxeman) w.transform.localScale *= 1.25f;
                    foreach (var c in w.GetComponentsInChildren<Collider>(true)) Destroy(c);
                }

                // Erika Archer kendi yayina sahipse ekstra yay takma; digerleri takim rengi KALKAN tasir
                var lHand = _anim.GetBoneTransform(HumanBodyBones.LeftHand);
                var lArm = _anim.GetBoneTransform(HumanBodyBones.LeftLowerArm) ?? lHand;
                if (Class != SoldierClass.Archer && lArm != null && ShieldPrefab != null)
                {
                    var ss = new GameObject("ShieldSocket").transform;
                    ss.SetParent(lArm, false);
                    if (lHand != null)
                    {
                        Vector3 armDir = (lHand.position - lArm.position).normalized;
                        ss.position = Vector3.Lerp(lArm.position, lHand.position, 0.65f);
                        ss.rotation = Quaternion.LookRotation(Vector3.Cross(armDir, Vector3.up).normalized, armDir);
                    }
                    var s = Instantiate(ShieldPrefab, ss);
                    s.name = "TeamShield";
                    s.transform.localPosition = Vector3.zero;
                    s.transform.localRotation = Quaternion.identity;
                    if (Class == SoldierClass.HeavyAxeman) s.transform.localScale *= 0.8f;
                    foreach (var c in s.GetComponentsInChildren<Collider>(true)) Destroy(c);
                }

                AddZone(HumanBodyBones.Head, HitZoneType.Head, 0.17f, 0.28f);
                AddZone(HumanBodyBones.Chest, HitZoneType.Torso, 0.28f, 0.55f);
                AddZone(HumanBodyBones.Hips, HitZoneType.Torso, 0.25f, 0.35f);
                AddZone(HumanBodyBones.LeftUpperLeg, HitZoneType.Leg, 0.14f, 0.48f);
                AddZone(HumanBodyBones.RightUpperLeg, HitZoneType.Leg, 0.14f, 0.48f);
            }
            ApplyTeamCape();
        }

        void AddZone(HumanBodyBones bone, HitZoneType z, float r, float h)
        {
            var t = _anim.GetBoneTransform(bone);
            if (t == null) return;
            var go = new GameObject("SHZ_" + z);
            go.transform.SetParent(t, false);
            var col = go.AddComponent<CapsuleCollider>();
            col.isTrigger = true; col.radius = r; col.height = h;
            var hz = go.AddComponent<HitZone>();
            hz.Zone = z; hz.Soldier = this;
        }

        void ApplyTeamCape()
        {
            // Kirmizi = Host, Mavi = Misafir, Siyah/Koyu Demir = Haydut kalkani!
            Color tint = Team.Value == 0 ? new Color(0.92f, 0.22f, 0.18f)
                       : Team.Value == 1 ? new Color(0.20f, 0.46f, 0.96f)
                       : new Color(0.18f, 0.17f, 0.16f);
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "TeamShield") continue;
                foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.materials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        if (mats[i].HasProperty("_BaseColor")) mats[i].SetColor("_BaseColor", tint);
                        else mats[i].color = tint;
                    }
                    r.materials = mats;
                }
            }
        }

        void SetHitZonesEnabled(bool on)
        {
            foreach (var hz in GetComponentsInChildren<HitZone>(true))
                hz.gameObject.SetActive(on);
        }

        void Update()
        {
            if (!IsSpawned) return;
            if (IsServer)
            {
                if (Dead.Value)
                {
                    if (IsBandit)
                    {
                        _banditRespawnTimer -= Time.deltaTime;
                        if (_banditRespawnTimer <= 0f)
                        {
                            transform.position = HoldPosition;
                            Hp.Value = Class == SoldierClass.HeavyAxeman ? 120f : 75f;
                            Dead.Value = false;
                            _banditProvoked = false;
                            _target = null;
                            AnimState.Value = 0;
                            SetHitZonesEnabled(true);
                        }
                    }
                }
                else ServerThink();
            }
            UpdateClientAnim();
        }

        void ServerThink()
        {
            // Haydutlar: vurulmadikca saldirmaz, kampinda bekler!
            if (IsBandit)
            {
                if (!_banditProvoked || _target == null || !IsTargetAlive(_target))
                {
                    AnimState.Value = 0;
                    _banditProvoked = false;
                    return;
                }
                if (Vector3.Distance(transform.position, HoldPosition) > 32f)
                {
                    _banditProvoked = false; _target = null; AnimState.Value = 0; return;
                }
            }
            else if (GameManager.Instance != null && !GameManager.Instance.ArmyCanEngage)
            {
                // Liderler savasi baslatana kadar ordular kamplarinda bekler!
                AnimState.Value = 0;
                return;
            }

            _attackCooldown -= Time.deltaTime;
            _blockTimer -= Time.deltaTime;
            _retargetTimer -= Time.deltaTime;

            if (_retargetTimer <= 0f || _target == null || !IsTargetAlive(_target))
            {
                _target = FindNearestEnemy();
                _retargetTimer = Random.Range(0.45f, 0.85f);
            }

            // Okcu mantigi: 8-34m arasi menzilden fiziksel ok atar
            if (Class == SoldierClass.Archer && _target != null)
            {
                float dTarget = Vector3.Distance(transform.position, _target.position);
                Vector3 toT = _target.position - transform.position; toT.y = 0;
                if (toT.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toT.normalized), Time.deltaTime * 7f);

                if (dTarget >= 7.5f && dTarget <= 36f && CurrentOrder != ArmyOrder.Follow)
                {
                    AnimState.Value = 0;
                    if (_attackCooldown <= 0f)
                    {
                        _attackCooldown = Random.Range(2.4f, 3.6f);
                        FireArrowAt(_target.position + Vector3.up * 1.35f);
                    }
                    return;
                }
            }

            Vector3 desiredPos = transform.position;
            bool engaging = false;

            if (CurrentOrder == ArmyOrder.Follow)
            {
                var cmd = FindCommander();
                float distEnemy = _target != null ? Vector3.Distance(transform.position, _target.position) : 999f;
                if (distEnemy < 6.5f) { engaging = true; desiredPos = _target.position; }
                else if (cmd != null) desiredPos = cmd.position - cmd.forward * 3.8f + cmd.right * (_strafeSign * 2.5f);
            }
            else if (CurrentOrder == ArmyOrder.Hold)
            {
                float distEnemy = _target != null ? Vector3.Distance(transform.position, _target.position) : 999f;
                if (distEnemy < 3.2f) { engaging = true; desiredPos = _target.position; }
                else desiredPos = HoldPosition;
            }
            else if (_target != null)
            {
                engaging = true;
                desiredPos = _target.position;
            }

            Vector3 toGoal = desiredPos - transform.position;
            toGoal.y = 0f;
            float dist = toGoal.magnitude;

            if (dist > 0.1f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toGoal.normalized), Time.deltaTime * 8f);

            if (engaging && dist <= 2.25f)
            {
                if (_attackCooldown <= 0f)
                {
                    _attackCooldown = Class == SoldierClass.HeavyAxeman ? Random.Range(1.35f, 1.95f) : Random.Range(1.05f, 1.65f);
                    _blockTimer = Class == SoldierClass.Swordsman ? Random.Range(0.35f, 0.7f) : 0f;
                    PerformMeleeAttack();
                }
                else
                {
                    AnimState.Value = (byte)(_blockTimer > 0f ? 2 : 0);
                    MoveGrounded(transform.right * _strafeSign * 1.1f * Time.deltaTime);
                }
            }
            else if (dist > 1.35f)
            {
                float spd = Class == SoldierClass.HeavyAxeman ? 5.1f : 5.7f;
                Vector3 sep = ComputeSeparation();
                Vector3 move = (toGoal.normalized + sep * 0.65f).normalized * spd * Time.deltaTime;
                MoveGrounded(move);
                AnimState.Value = 1;
            }
            else
            {
                AnimState.Value = (byte)(CurrentOrder == ArmyOrder.Hold && Class == SoldierClass.Swordsman ? 2 : 0);
            }
        }

        void FireArrowAt(Vector3 targetPos)
        {
            Vector3 origin = transform.position + Vector3.up * 1.5f + transform.forward * 0.45f;
            Vector3 diff = targetPos - origin;
            float dist = diff.magnitude;
            float speed = 28f;
            float flightT = dist / speed;
            // Yercekimi telafisi + hafif dogal sacilma
            Vector3 aim = diff + Vector3.up * (0.5f * 12.5f * flightT * flightT) + Random.insideUnitSphere * 0.45f;
            Vector3 vel = aim.normalized * speed;
            SpawnArrowRpc(origin, vel, Team.Value, DisplayName);
        }

        [Rpc(SendTo.Everyone)]
        void SpawnArrowRpc(Vector3 origin, Vector3 vel, byte team, string shooter)
        {
            if (_anim != null) _anim.SetTrigger("ShootBow");
            ProjectileArrow.SpawnVisualAndSim(origin, vel, team, IsServer, shooter);
        }

        void MoveGrounded(Vector3 delta)
        {
            var p = transform.position + delta;
            p.y = GameManager.SampleGround(p);
            transform.position = p;
        }

        Vector3 ComputeSeparation()
        {
            Vector3 push = Vector3.zero;
            foreach (var other in FindObjectsByType<ArmySoldier>(FindObjectsSortMode.None))
            {
                if (other == this || other.IsDead) continue;
                var d = transform.position - other.transform.position; d.y = 0;
                float m = d.magnitude;
                if (m > 0.01f && m < 1.35f) push += d.normalized * (1.35f - m);
            }
            return push;
        }

        void PerformMeleeAttack()
        {
            int dir = Random.Range(0, 4);
            PlayAttackRpc((byte)dir);
            if (_target == null || Vector3.Distance(transform.position, _target.position) > 2.6f) return;

            var hitPoint = _target.position + Vector3.up * 1.25f;
            float dmg = Class == SoldierClass.HeavyAxeman ? Random.Range(30f, 44f) : Random.Range(18f, 28f);
            string wepName = Class == SoldierClass.HeavyAxeman ? "Balta" : "Kilic";

            var enemySoldier = _target.GetComponent<ArmySoldier>();
            if (enemySoldier != null)
            {
                enemySoldier.ServerTakeDamage(dmg, hitPoint, DisplayName, wepName);
                return;
            }

            var enemyPlayer = _target.GetComponent<CombatController>();
            if (enemyPlayer != null && !enemyPlayer.Health.IsDead)
            {
                bool blocked = enemyPlayer.State == CombatState.Block;
                if (blocked && enemyPlayer.ShieldActive)
                {
                    enemyPlayer.Health.DamageShield(Class == SoldierClass.HeavyAxeman ? 36f : 14f);
                    CombatFxRpc((byte)HitResult.ShieldBlocked, hitPoint);
                }
                else if (blocked)
                {
                    CombatFxRpc((byte)HitResult.Blocked, hitPoint);
                }
                else
                {
                    enemyPlayer.Health.ApplyDamage(dmg * 0.7f, NetworkManager.ServerClientId);
                    CombatFxRpc((byte)HitResult.Damage, hitPoint);
                }
            }
        }

        public void ServerTakeDamage(float dmg, Vector3 hitPoint, string killerName = "Oyuncu", string weaponName = "Kilic", ulong attackerClientId = 9999)
        {
            if (!IsServer || Dead.Value) return;
            if (IsBandit && attackerClientId != 9999)
            {
                _banditProvoked = true;
                if (NetworkManager.Singleton.ConnectedClients.TryGetValue(attackerClientId, out var c) && c.PlayerObject != null)
                    _target = c.PlayerObject.transform;
            }
            if (Class == SoldierClass.Swordsman && AnimState.Value == 2 && Random.value < 0.35f)
            {
                CombatFxRpc((byte)HitResult.ShieldBlocked, hitPoint);
                return;
            }
            Hp.Value = Mathf.Max(0f, Hp.Value - dmg);
            CombatFxRpc((byte)HitResult.Damage, hitPoint);
            if (Hp.Value <= 0f)
            {
                Dead.Value = true;
                AnimState.Value = 3;
                if (IsBandit)
                {
                    _banditRespawnTimer = 30f;
                    int reward = Class == SoldierClass.HeavyAxeman ? 100 : 60;
                    byte kTeam = (byte)(attackerClientId == 0 ? 0 : 1);
                    if (GameManager.Instance != null)
                    {
                        GameManager.Instance.ServerAddGold(kTeam, reward);
                        GameManager.Instance.BroadcastKillRpc(killerName, $"+{reward} Altin", DisplayName, kTeam);
                    }
                }
                else if (GameManager.Instance != null)
                {
                    GameManager.Instance.BroadcastKillRpc(killerName, weaponName, DisplayName, (byte)(Team.Value == 0 ? 1 : 0));
                }
            }
            else PlayHitRpc();
        }

        [Rpc(SendTo.Everyone)]
        void PlayAttackRpc(byte dir)
        {
            if (_anim != null) { _anim.SetInteger("AttackDir", dir); _anim.SetTrigger("Attack"); }
            CombatFx.PlayWhoosh(transform.position + Vector3.up * 1.4f, 1f);
        }

        [Rpc(SendTo.Everyone)]
        void PlayHitRpc() { if (_anim != null) _anim.SetTrigger("Hit"); }

        [Rpc(SendTo.Everyone)]
        void CombatFxRpc(byte res, Vector3 pt) => CombatFx.Play((HitResult)res, pt, HitZoneType.Torso);

        void UpdateClientAnim()
        {
            if (_anim == null || _anim.runtimeAnimatorController == null) return;
            bool run = AnimState.Value == 1;
            _anim.SetFloat("MoveX", 0f, 0.1f, Time.deltaTime);
            _anim.SetFloat("MoveZ", run ? 0.95f : 0f, 0.1f, Time.deltaTime);
            _anim.SetBool("Block", AnimState.Value == 2);
            _anim.SetBool("Dead", Dead.Value);
        }

        void LateUpdate()
        {
            if (_hipsBone != null && !Dead.Value)
            {
                var lp = _hipsBone.localPosition;
                _hipsBone.localPosition = new Vector3(0f, lp.y, 0f);
            }
        }

        Transform FindCommander()
        {
            foreach (var cc in FindObjectsByType<CombatController>(FindObjectsSortMode.None))
            {
                byte pTeam = (byte)(cc.OwnerClientId == 0 ? 0 : 1);
                if (pTeam == Team.Value && !cc.Health.IsDead) return cc.transform;
            }
            return null;
        }

        Transform FindNearestEnemy()
        {
            Transform best = null;
            float bestD = float.MaxValue;
            foreach (var s in FindObjectsByType<ArmySoldier>(FindObjectsSortMode.None))
            {
                if (s.IsDead || s.Team.Value == Team.Value || s.IsBandit) continue;
                float d = (s.transform.position - transform.position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = s.transform; }
            }
            foreach (var cc in FindObjectsByType<CombatController>(FindObjectsSortMode.None))
            {
                byte pTeam = (byte)(cc.OwnerClientId == 0 ? 0 : 1);
                if (pTeam == Team.Value || cc.Health.IsDead) continue;
                float d = (cc.transform.position - transform.position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = cc.transform; }
            }
            return best;
        }

        bool IsTargetAlive(Transform t)
        {
            var s = t.GetComponent<ArmySoldier>();
            if (s != null) return !s.IsDead;
            var c = t.GetComponent<CombatController>();
            return c != null && !c.Health.IsDead;
        }
    }
}
