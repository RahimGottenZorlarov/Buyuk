using Unity.Netcode;
using UnityEngine;

namespace Duello
{
    /// Bannerlord tarzi yonlu yakin dovus. Sahip istemci girdiyi isler ve vurusu tespit eder,
    /// sonucu (blok / parry / chamber / hasar) server belirler.
    [RequireComponent(typeof(Health))]
    public class CombatController : NetworkBehaviour
    {
        // state | dir<<8 | seq<<16  (atomik senkron)
        readonly NetworkVariable<int> _packed = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<byte> _weapon = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<sbyte> _aimPitch = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public CombatState State => (CombatState)(_packed.Value & 0xFF);
        public AttackDir Dir => (AttackDir)((_packed.Value >> 8) & 0xFF);
        public WeaponData Weapon => WeaponLibrary.Get(_weapon.Value);
        public int WeaponIndex => _weapon.Value;
        public float AimPitch => _aimPitch.Value;
        public Health Health { get; private set; }
        public PlayerMotor Motor { get; private set; }

        /// Mevcut durumda gecen sure (tum istemcilerde)
        public float StateElapsed => Time.time - _stateStart;
        /// Saldiri icin windup tutma suresi (hasar bonusu)
        public float HoldTime => _holdTime;
        public bool ShieldActive => Weapon.HasShield && Health.ShieldIntact;

        public System.Action<HitResult, Vector3> OnFx;          // gorsel/ses efektleri
        public System.Action OnWeaponChanged;

        float _stateStart;
        float _serverStateStart;
        float _stateDuration;          // stagger gibi zamanli durumlar icin
        float _holdTime;
        bool _releaseQueued;
        bool _swingResolved;
        float _lastArcT;
        bool _kickDone;
        ushort _seq;

        void Awake()
        {
            Health = GetComponent<Health>();
            Motor = GetComponent<PlayerMotor>();
        }

        public override void OnNetworkSpawn()
        {
            _packed.OnValueChanged += (o, n) =>
            {
                if (!IsOwner) _stateStart = Time.time;
                if (IsServer) _serverStateStart = Time.time;
            };
            _weapon.OnValueChanged += (o, n) => OnWeaponChanged?.Invoke();
            Health.Died += () => { if (IsOwner) SetState(CombatState.Dead, Dir); };
            _stateStart = Time.time;
            _serverStateStart = Time.time;
        }

        void SetState(CombatState s, AttackDir d)
        {
            if (!IsOwner) return;
            _seq++;
            _packed.Value = (int)s | ((int)d << 8) | (_seq << 16);
            _stateStart = Time.time;
            if (IsServer) _serverStateStart = Time.time;
        }

        public void SelectWeapon(int i)
        {
            if (!IsOwner) return;
            byte b = (byte)Mathf.Clamp(i, 0, WeaponLibrary.All.Length - 1);
            if (_weapon.Value != b) _weapon.Value = b;
            OnWeaponChanged?.Invoke();
        }

        // ---------------------------------------------------------------- hareket etkisi
        public float MoveSpeedMultiplier
        {
            get
            {
                switch (State)
                {
                    case CombatState.Windup: return 0.85f;
                    case CombatState.Release: return 0.75f;
                    case CombatState.Block: return ShieldActive ? 0.8f : 0.7f;
                    case CombatState.Stagger: return 0.3f;
                    case CombatState.Kick: return 0.35f;
                    case CombatState.Dead: return 0f;
                    default: return 1f;
                }
            }
        }
        public bool CanJump => State == CombatState.Idle || State == CombatState.Block;

        // ---------------------------------------------------------------- sahip dongusu
        void Update()
        {
            if (!IsSpawned || !IsOwner) return;
            PlayerInput.Tick(Time.deltaTime);
            var cam = PlayerCamera.Instance;
            if (cam != null) _aimPitch.Value = (sbyte)Mathf.Clamp(Mathf.RoundToInt(cam.Pitch), -60, 60);

            bool canFight = GameManager.Instance == null || GameManager.Instance.CanFight;
            if (Health.IsDead) { if (State != CombatState.Dead) SetState(CombatState.Dead, Dir); return; }
            if (State == CombatState.Dead) SetState(CombatState.Idle, Dir);

            float t = StateElapsed;
            var w = Weapon;
            var dir = PlayerInput.CurrentDir;

            switch (State)
            {
                case CombatState.Idle:
                    if (!canFight) break;
                    if (PlayerInput.AttackDown) StartWindup(dir);
                    else if (PlayerInput.Kick) SetState(CombatState.Kick, Dir);
                    else if (PlayerInput.BlockHeld) SetState(CombatState.Block, dir);
                    break;

                case CombatState.Block:
                    if (!PlayerInput.BlockHeld || !canFight) { SetState(CombatState.Idle, Dir); break; }
                    if (PlayerInput.AttackDown) { StartWindup(dir); break; }
                    if (PlayerInput.Kick) { SetState(CombatState.Kick, Dir); break; }
                    if (dir != Dir) SetState(CombatState.Block, dir);   // yon degisimi (parry zamanlamasi yeniden baslar)
                    break;

                case CombatState.Windup:
                    if (PlayerInput.Feint) { SetState(PlayerInput.BlockHeld ? CombatState.Block : CombatState.Idle, dir); break; }
                    if (!PlayerInput.AttackHeld) _releaseQueued = true;
                    if (t >= w.WindupTime) _holdTime = t - w.WindupTime;
                    if ((_releaseQueued && t >= w.WindupTime * 0.6f) || t >= w.WindupTime + CombatRules.MaxHoldTime)
                        StartRelease();
                    break;

                case CombatState.Release:
                    SweepAttack(t / w.ReleaseTime);
                    if (t >= w.ReleaseTime) SetState(CombatState.Recover, Dir);
                    break;

                case CombatState.Recover:
                    if (t >= w.RecoverTime) { SetState(CombatState.Idle, Dir); break; }
                    if (t >= w.RecoverTime * 0.45f && canFight)
                    {
                        if (PlayerInput.BlockHeld) SetState(CombatState.Block, dir);
                        else if (PlayerInput.AttackDown) StartWindup(dir);
                    }
                    break;

                case CombatState.Stagger:
                    if (t >= _stateDuration) SetState(PlayerInput.BlockHeld ? CombatState.Block : CombatState.Idle, dir);
                    break;

                case CombatState.Kick:
                    if (!_kickDone && t >= CombatRules.KickTime * 0.45f) { _kickDone = true; TryKick(); }
                    if (t >= CombatRules.KickTime) { _kickDone = false; SetState(CombatState.Idle, Dir); }
                    break;
            }
        }

        void StartWindup(AttackDir d)
        {
            if (Motor != null) Motor.ConsumeStamina(10f);
            _holdTime = 0; _releaseQueued = false;
            SetState(CombatState.Windup, d);
        }

        void StartRelease()
        {
            _swingResolved = false;
            _lastArcT = 0f;
            SetState(CombatState.Release, Dir);
        }

        // ---------------------------------------------------------------- yay geometrisi
        /// Omuz pivotu (dunya)
        public Vector3 ShoulderPivot => transform.TransformPoint(new Vector3(0.18f, Motor != null && Motor.Crouching ? 1.05f : 1.42f, 0.05f));

        /// t: -0.3 (geri cekilmis windup) .. 0 (baslangic) .. 1 (bitis). Yerel eksende silah yonu ve uzama.
        public void ArcAt(AttackDir d, float t, out Vector3 dirWorld, out float extend)
        {
            var w = Weapon;
            float pitch = Mathf.Clamp(AimPitch, -35f, 35f);
            Quaternion q;
            extend = 1f;
            switch (d)
            {
                case AttackDir.Right: // saldiranin sagindan sola
                    q = Quaternion.Euler(pitch + Mathf.Lerp(-10f, 15f, t), Mathf.Lerp(95f, -75f, t), 0); break;
                case AttackDir.Left:  // solundan saga (ters el)
                    q = Quaternion.Euler(pitch + Mathf.Lerp(-5f, 15f, t), Mathf.Lerp(-95f, 70f, t), 0); break;
                case AttackDir.Up:    // tepeden asagi
                    q = Quaternion.Euler(Mathf.Lerp(-85f, 40f, t) + pitch * 0.5f, 8f, 0); break;
                default:
                    if (w.ThrustDamage > 0f)
                    {   // saplama: ileri uzanir
                        q = Quaternion.Euler(pitch + 4f, 2f, 0);
                        extend = Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(t * 1.6f));
                    }
                    else
                    {   // alttan yukari vurus
                        q = Quaternion.Euler(Mathf.Lerp(70f, -15f, t) + pitch * 0.5f, 18f, 0);
                    }
                    break;
            }
            dirWorld = transform.rotation * (q * Vector3.forward);
        }

        void SweepAttack(float tNow)
        {
            if (_swingResolved) return;
            tNow = Mathf.Clamp01(tNow);
            var w = Weapon;
            const int sub = 4;
            for (int i = 1; i <= sub; i++)
            {
                float t = Mathf.Lerp(_lastArcT, tNow, i / (float)sub);
                if (t < 0.08f) continue;
                ArcAt(Dir, t, out var dir, out var ext);
                var origin = ShoulderPivot;
                float len = w.Reach * ext;
                var hits = Physics.SphereCastAll(origin, 0.06f, dir, len, ~0, QueryTriggerInteraction.Collide);
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                foreach (var h in hits)
                {
                    if (h.collider.transform.root == transform.root) continue;
                    var zone = h.collider.GetComponent<HitZone>();
                    if (zone != null && zone.Animal != null && !zone.Animal.IsDead)
                    {
                        _swingResolved = true;
                        float power = ComputePower();
                        Vector3 point = h.point == Vector3.zero ? origin + dir * h.distance : h.point;
                        HitAnimalRpc(zone.Animal.NetworkObject, point, power);
                        if (PlayerCamera.Instance) PlayerCamera.Instance.Shake(0.3f);
                        _lastArcT = tNow;
                        return;
                    }
                    if (zone != null && zone.Soldier != null && !zone.Soldier.IsDead)
                    {
                        byte myTeam = (byte)(OwnerClientId == 0 ? 0 : 1);
                        if (zone.Soldier.Team.Value != myTeam)
                        {
                            _swingResolved = true;
                            float power = ComputePower();
                            Vector3 point = h.point == Vector3.zero ? origin + dir * h.distance : h.point;
                            HitSoldierRpc(zone.Soldier.NetworkObject, (byte)zone.Zone, point, power);
                            if (PlayerCamera.Instance) PlayerCamera.Instance.Shake(0.35f);
                            _lastArcT = tNow;
                            return;
                        }
                    }
                    if (zone != null && zone.Owner != null && zone.Owner != this)
                    {
                        if (h.distance < 0.25f) continue;      // cok yakin = kabza ile vurus, sayma
                        _swingResolved = true;
                        float power = ComputePower();
                        Vector3 point = h.point == Vector3.zero ? origin + dir * h.distance : h.point;
                        HitRpc(zone.Owner.NetworkObject, (byte)zone.Zone, zone.IsShield, point, power);
                        OnFx?.Invoke(HitResult.Damage, point);  // yerel his: anlik kucuk sarsinti
                        if (PlayerCamera.Instance) PlayerCamera.Instance.Shake(0.4f);
                        _lastArcT = tNow;
                        return;
                    }
                    if (!h.collider.isTrigger && !(h.collider is TerrainCollider) && t < 0.75f && h.distance > 0.3f)
                    {
                        // duvar/agac/kaya: silah seker
                        _swingResolved = true;
                        OnFx?.Invoke(HitResult.WorldBounce, h.point);
                        WorldBounceFxRpc(h.point);
                        Stagger(0.35f);
                        _lastArcT = tNow;
                        return;
                    }
                }
            }
            _lastArcT = tNow;
        }

        float ComputePower()
        {
            float hold = Mathf.Lerp(0.85f, 1.15f, Mathf.Clamp01(_holdTime / 0.6f));
            if (_holdTime > 1.8f) hold -= 0.1f;                      // cok uzun tutma yorar
            float fwd = Motor != null ? Mathf.Clamp(Motor.LocalVelocity.z / 5f, -0.3f, 1f) * 0.2f : 0f;
            return Mathf.Clamp(hold + fwd, 0.7f, 1.4f);
        }

        void TryKick()
        {
            var origin = transform.position + Vector3.up * 0.9f;
            var hits = Physics.SphereCastAll(origin, 0.3f, transform.forward, CombatRules.KickRange, ~0, QueryTriggerInteraction.Collide);
            foreach (var h in hits)
            {
                var zone = h.collider.GetComponent<HitZone>();
                if (zone != null && zone.Owner != null && zone.Owner != this)
                {
                    KickRpc(zone.Owner.NetworkObject);
                    return;
                }
            }
        }

        /// Yerel stagger (sahip)
        void Stagger(float duration)
        {
            if (State == CombatState.Dead) return;
            _stateDuration = duration;
            SetState(CombatState.Stagger, Dir);
        }

        // ---------------------------------------------------------------- server cozumleme
        [Rpc(SendTo.Server)]
        void HitRpc(NetworkObjectReference targetRef, byte zoneByte, bool shieldHit, Vector3 point, float power)
        {
            if (!targetRef.TryGet(out var targetObj)) return;
            var def = targetObj.GetComponent<CombatController>();
            if (def == null || def == this || def.Health.IsDead || Health.IsDead) return;
            if (GameManager.Instance != null && !GameManager.Instance.CanFight) return;
            var w = Weapon;
            if (Vector3.Distance(transform.position, def.transform.position) > w.Reach + 1.8f) return;  // basit hile kontrolu

            var atkDir = Dir;
            var zone = (HitZoneType)zoneByte;
            power = Mathf.Clamp(power, 0.7f, 1.4f);
            float now = Time.time;
            var toAttacker = transform.position - def.transform.position; toAttacker.y = 0;
            float facing = Vector3.Angle(def.transform.forward, toAttacker);

            bool thrust = atkDir == AttackDir.Down && w.ThrustDamage > 0f;
            float baseDmg = (thrust ? w.ThrustDamage : w.SwingDamage) * power;

            HitResult result;
            // 1) chamber: savunan ayni anda karsi yonden saldirisini baslatti
            if (def.State == CombatState.Release && def.Dir == CombatRules.RequiredBlock(atkDir)
                && now - def._serverStateStart <= CombatRules.ChamberWindow && facing < 70f)
            {
                result = HitResult.Chambered;
                StaggerRpc(0.9f);
            }
            // 2) kalkan
            else if (def.ShieldActive && (shieldHit || (def.State == CombatState.Block && facing < 80f)))
            {
                def.Health.DamageShield(baseDmg * w.ShieldDamageMult * 0.6f);
                if (!def.Health.ShieldIntact) { result = HitResult.ShieldBroken; def.StaggerRpc(0.8f); }
                else result = HitResult.ShieldBlocked;
                StaggerRpc(0.35f);
            }
            // 3) silahla yonlu blok
            else if (def.State == CombatState.Block && !def.Weapon.HasShield && def.Dir == CombatRules.RequiredBlock(atkDir) && facing < 85f)
            {
                if (now - def._serverStateStart <= CombatRules.ParryWindow) { result = HitResult.Parried; StaggerRpc(1.0f); }
                else { result = HitResult.Blocked; StaggerRpc(0.3f); def.StaggerRpc(0.12f); }
            }
            // 4) hasar
            else
            {
                float armor = CombatRules.Armor(zone);
                if (w.SwingType == DamageType.Blunt && !thrust) armor *= 0.5f;
                if (thrust) armor *= 0.75f;
                float dmg = Mathf.Max(5f, baseDmg * CombatRules.ZoneMultiplier(zone, atkDir) - armor);
                if (facing > 120f) dmg *= 1.15f;                      // arkadan
                def.Health.ApplyDamage(dmg, OwnerClientId);
                result = HitResult.Damage;
                if (!def.Health.IsDead && dmg >= 12f) def.StaggerRpc(Mathf.Lerp(0.25f, 0.5f, dmg / 60f));
                def.PushRpc((def.transform.position - transform.position).normalized * 1.5f);
            }
            FxRpc(result, point, (byte)zone);
        }

        [Rpc(SendTo.Server)]
        void HitAnimalRpc(NetworkObjectReference animalRef, Vector3 point, float power)
        {
            if (!animalRef.TryGet(out var obj)) return;
            var a = obj.GetComponent<WildAnimal>();
            if (a == null || a.IsDead) return;
            float dmg = Weapon.SwingDamage * Mathf.Clamp(power, 0.7f, 1.4f);
            a.ServerTakeDamage(dmg, point, OwnerClientId);
            NotifyDamageRpc(Mathf.RoundToInt(dmg), false);
        }

        [Rpc(SendTo.Server)]
        void HitSoldierRpc(NetworkObjectReference soldierRef, byte zoneByte, Vector3 point, float power)
        {
            if (!soldierRef.TryGet(out var obj)) return;
            var s = obj.GetComponent<ArmySoldier>();
            if (s == null || s.IsDead) return;
            var w = Weapon;
            bool thrust = Dir == AttackDir.Down && w.ThrustDamage > 0f;
            var zone = (HitZoneType)zoneByte;
            float dmg = (thrust ? w.ThrustDamage : w.SwingDamage) * Mathf.Clamp(power, 0.7f, 1.4f) * CombatRules.ZoneMultiplier(zone, Dir);
            string killer = OwnerClientId == 0 ? "Kirmizi Komutan" : "Mavi Komutan";
            s.ServerTakeDamage(dmg, point, killer, w.Name, OwnerClientId);
            NotifyDamageRpc(Mathf.RoundToInt(dmg), zone == HitZoneType.Head);
        }

        [Rpc(SendTo.Owner)]
        void NotifyDamageRpc(int dmg, bool isHead)
        {
            if (GameHUD.Instance != null) GameHUD.Instance.ShowDamagePopup(dmg, isHead);
        }

        [Rpc(SendTo.Server)]
        void KickRpc(NetworkObjectReference targetRef)
        {
            if (!targetRef.TryGet(out var targetObj)) return;
            var def = targetObj.GetComponent<CombatController>();
            if (def == null || def == this || def.Health.IsDead || Health.IsDead) return;
            if (GameManager.Instance != null && !GameManager.Instance.CanFight) return;
            if (Vector3.Distance(transform.position, def.transform.position) > CombatRules.KickRange + 1.2f) return;

            HitResult r;
            if (def.State == CombatState.Block || def.State == CombatState.Windup) { r = HitResult.KickBreak; def.StaggerRpc(1.0f); }
            else { r = HitResult.KickHit; def.StaggerRpc(0.6f); def.Health.ApplyDamage(5f, OwnerClientId); }
            def.PushRpc(transform.forward * 4.5f);
            FxRpc(r, def.transform.position + Vector3.up * 1.1f, (byte)HitZoneType.Torso);
        }

        [Rpc(SendTo.Owner)]
        public void StaggerRpc(float duration) => Stagger(duration);

        [Rpc(SendTo.Owner)]
        void PushRpc(Vector3 v) { if (Motor != null) Motor.Push(v); }

        [Rpc(SendTo.Everyone)]
        void FxRpc(HitResult result, Vector3 point, byte zone)
        {
            OnFx?.Invoke(result, point);
            CombatFx.Play(result, point, (HitZoneType)zone);
        }

        [Rpc(SendTo.NotOwner)]
        void WorldBounceFxRpc(Vector3 point) => CombatFx.Play(HitResult.WorldBounce, point, HitZoneType.Torso);

        /// Server tur basinda cagirir
        [Rpc(SendTo.Owner)]
        public void ResetCombatRpc()
        {
            _holdTime = 0; _releaseQueued = false; _kickDone = false;
            SetState(CombatState.Idle, AttackDir.Right);
        }
    }
}
