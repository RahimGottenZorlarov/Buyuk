using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Duello
{
    /// Karakter gorunumu, gercek Mixamo saldiri/blok/tekme/olum animasyonlari,
    /// basparmak eksenine gore otomatik hizalanan kilic tutusu ve HitZone'lar.
    public class CharacterVisual : NetworkBehaviour
    {
        [Header("Referanslar (DuelloSetup doldurur)")]
        public GameObject[] WeaponPrefabs;
        public GameObject ShieldPrefab;
        public Transform VisualRoot;

        Animator _anim;
        CombatController _combat;
        PlayerMotor _motor;
        Health _health;

        Transform _headBone;
        Transform _hipsBone;
        Transform _weaponSocket;
        Transform _shieldSocket;
        GameObject _currentWeaponGo;
        GameObject _currentShieldGo;
        Renderer[] _headRenderers;
        bool _fpHidden;
        CombatState _prevState;

        public Vector3 HeadPosition => transform.position + Vector3.up * (_motor != null && _motor.Crouching ? 1.18f : 1.66f);

        void Awake()
        {
            _combat = GetComponent<CombatController>();
            _motor = GetComponent<PlayerMotor>();
            _health = GetComponent<Health>();
        }

        public override void OnNetworkSpawn()
        {
            SetupRig();
            EquipWeapon(_combat != null ? _combat.WeaponIndex : 0);
            if (_combat != null) _combat.OnWeaponChanged += () => EquipWeapon(_combat.WeaponIndex);
            if (_health != null) _health.ShieldHp.OnValueChanged += (_, __) => UpdateShieldVisibility();
            if (IsOwner && PlayerCamera.Instance != null) PlayerCamera.Instance.SetTarget(_motor);
        }

        public override void OnNetworkDespawn()
        {
            if (IsOwner && PlayerCamera.Instance != null) PlayerCamera.Instance.SetTarget(null);
        }

        void SetupRig()
        {
            if (VisualRoot == null)
            {
                var found = transform.Find("Visual");
                VisualRoot = found != null ? found : transform;
            }

            _anim = VisualRoot.GetComponentInChildren<Animator>();
            if (_anim != null)
            {
                _anim.applyRootMotion = false;
                _anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            VisualRoot.localPosition = Vector3.zero;
            VisualRoot.localRotation = Quaternion.identity;
            foreach (var smr in VisualRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = true;

            // Sag el ve sol onkol kemiklerine kilic & kalkan soketlerini matematiksel olarak dogru eksende bagla
            Transform rightHand = (_anim != null && _anim.isHuman) ? _anim.GetBoneTransform(HumanBodyBones.RightHand) : null;
            Transform leftArm = (_anim != null && _anim.isHuman)
                ? (_anim.GetBoneTransform(HumanBodyBones.LeftLowerArm) ?? _anim.GetBoneTransform(HumanBodyBones.LeftHand))
                : null;

            var ws = new GameObject("WeaponSocket").transform;
            if (rightHand != null)
            {
                ws.SetParent(rightHand, false);
                var thumb = _anim.GetBoneTransform(HumanBodyBones.RightThumbProximal);
                var middle = _anim.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
                if (thumb != null && middle != null)
                {
                    // Avuc ici kavrama noktasi + basparmak yonune dogru kilic namlusu!
                    Vector3 fDir = (middle.position - rightHand.position).normalized;
                    Vector3 tDir = (thumb.position - rightHand.position).normalized;
                    Vector3 bladeDir = Vector3.ProjectOnPlane(tDir, fDir).normalized;
                    if (bladeDir.sqrMagnitude < 0.01f) bladeDir = tDir;
                    ws.position = Vector3.Lerp(rightHand.position, middle.position, 0.55f);
                    ws.rotation = Quaternion.LookRotation(bladeDir, fDir);
                }
                else
                {
                    ws.localPosition = new Vector3(0.0f, 0.08f, 0.02f);
                    ws.localRotation = Quaternion.Euler(0f, 90f, 0f);
                }
            }
            else ws.SetParent(transform, false);
            _weaponSocket = ws;

            var ss = new GameObject("ShieldSocket").transform;
            if (leftArm != null)
            {
                ss.SetParent(leftArm, false);
                var lHand = _anim.GetBoneTransform(HumanBodyBones.LeftHand);
                if (lHand != null)
                {
                    Vector3 armDir = (lHand.position - leftArm.position).normalized;
                    ss.position = Vector3.Lerp(leftArm.position, lHand.position, 0.65f);
                    // Kalkan onkolun disina yapissin
                    ss.rotation = Quaternion.LookRotation(Vector3.Cross(armDir, Vector3.up).normalized, armDir);
                }
                else
                {
                    ss.localPosition = new Vector3(0f, 0.14f, 0.04f);
                    ss.localRotation = Quaternion.identity;
                }
            }
            else ss.SetParent(transform, false);
            _shieldSocket = ss;

            // HitZone'lar
            if (_anim != null && _anim.isHuman)
            {
                _headBone = _anim.GetBoneTransform(HumanBodyBones.Head);
                _hipsBone = _anim.GetBoneTransform(HumanBodyBones.Hips);
                AddBoneHitZone(HumanBodyBones.Head, HitZoneType.Head, 0.15f, 0.24f);
                AddBoneHitZone(HumanBodyBones.Chest, HitZoneType.Torso, 0.24f, 0.48f);
                AddBoneHitZone(HumanBodyBones.Hips, HitZoneType.Torso, 0.22f, 0.32f);
                AddBoneHitZone(HumanBodyBones.LeftUpperArm, HitZoneType.Arm, 0.10f, 0.34f);
                AddBoneHitZone(HumanBodyBones.RightUpperArm, HitZoneType.Arm, 0.10f, 0.34f);
                AddBoneHitZone(HumanBodyBones.LeftUpperLeg, HitZoneType.Leg, 0.12f, 0.45f);
                AddBoneHitZone(HumanBodyBones.RightUpperLeg, HitZoneType.Leg, 0.12f, 0.45f);
            }

            var allRends = VisualRoot.GetComponentsInChildren<Renderer>(true);
            var headRends = new List<Renderer>();
            if (_headBone != null) headRends.AddRange(_headBone.GetComponentsInChildren<Renderer>(true));
            if (headRends.Count >= allRends.Length) headRends.Clear();
            _headRenderers = headRends.ToArray();
        }

        static void TintTeamShield(GameObject shieldGo, byte team)
        {
            if (shieldGo == null) return;
            Color tint = team == 0 ? new Color(0.92f, 0.24f, 0.20f) : new Color(0.22f, 0.46f, 0.96f);
            foreach (var r in shieldGo.GetComponentsInChildren<Renderer>(true))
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

        void AddBoneHitZone(HumanBodyBones bone, HitZoneType type, float radius, float height)
        {
            var t = _anim.GetBoneTransform(bone);
            if (t == null) return;
            var go = new GameObject("HZ_" + type);
            go.transform.SetParent(t, false);
            var col = go.AddComponent<CapsuleCollider>();
            col.isTrigger = true;
            col.radius = radius;
            col.height = height;
            var hz = go.AddComponent<HitZone>();
            hz.Zone = type;
            hz.Owner = _combat;
        }

        public void EquipWeapon(int index)
        {
            if (_currentWeaponGo != null) Destroy(_currentWeaponGo);
            if (_currentShieldGo != null) Destroy(_currentShieldGo);

            var data = WeaponLibrary.Get(index);
            if (WeaponPrefabs != null && index >= 0 && index < WeaponPrefabs.Length && WeaponPrefabs[index] != null)
            {
                _currentWeaponGo = Instantiate(WeaponPrefabs[index], _weaponSocket);
                _currentWeaponGo.transform.localPosition = Vector3.zero;
                _currentWeaponGo.transform.localRotation = Quaternion.Euler(data.GripEuler);
                StripColliders(_currentWeaponGo);
            }

            if (data.HasShield && ShieldPrefab != null)
            {
                _currentShieldGo = Instantiate(ShieldPrefab, _shieldSocket);
                _currentShieldGo.transform.localPosition = Vector3.zero;
                _currentShieldGo.transform.localRotation = Quaternion.identity;
                StripColliders(_currentShieldGo);
                TintTeamShield(_currentShieldGo, (byte)(OwnerClientId == 0 ? 0 : 1));

                var shCol = _currentShieldGo.AddComponent<BoxCollider>();
                shCol.isTrigger = true;
                shCol.size = new Vector3(0.55f, 0.85f, 0.14f);
                var hz = _currentShieldGo.AddComponent<HitZone>();
                hz.IsShield = true;
                hz.Zone = HitZoneType.Arm;
                hz.Owner = _combat;
            }
            UpdateShieldVisibility();
        }

        void UpdateShieldVisibility()
        {
            if (_currentShieldGo != null && _combat != null)
                _currentShieldGo.SetActive(_combat.ShieldActive);
        }

        public void SetFirstPersonHidden(bool hidden)
        {
            if (_fpHidden == hidden) return;
            _fpHidden = hidden;
            if (_headRenderers == null) return;
            foreach (var r in _headRenderers)
                if (r != null) r.enabled = !hidden;
        }

        void Update()
        {
            if (!IsSpawned || _combat == null) return;

            var st = _combat.State;
            if (st != _prevState)
            {
                if (st == CombatState.Release)
                {
                    CombatFx.PlayWhoosh(transform.position + Vector3.up * 1.4f, _combat.Weapon.Speed);
                    TriggerAnim("Attack", (int)_combat.Dir);
                }
                else if (st == CombatState.Kick) TriggerAnim("Kick", 0);
                else if (st == CombatState.Stagger) TriggerAnim("Hit", 0);
                _prevState = st;
            }

            UpdateAnimatorParams();
        }

        void TriggerAnim(string trigger, int dirVal)
        {
            if (_anim == null || _anim.runtimeAnimatorController == null) return;
            if (trigger == "Attack") _anim.SetInteger("AttackDir", dirVal);
            _anim.SetTrigger(trigger);
        }

        void UpdateAnimatorParams()
        {
            if (_anim == null || _anim.runtimeAnimatorController == null) return;
            var lv = _motor != null ? _motor.LocalVelocity : Vector3.zero;
            // WalkSpeed=4.6 (~0.62), RunSpeed=7.4 (1.0) -> yurume ve kosma artik net ayri!
            float maxSpd = _motor != null ? _motor.RunSpeed : 7.4f;
            _anim.SetFloat("MoveX", Mathf.Clamp(lv.x / maxSpd, -1f, 1f), 0.1f, Time.deltaTime);
            _anim.SetFloat("MoveZ", Mathf.Clamp(lv.z / maxSpd, -1f, 1f), 0.1f, Time.deltaTime);
            _anim.SetBool("Crouch", _motor != null && _motor.Crouching);
            _anim.SetBool("Dead", _combat.State == CombatState.Dead);
            _anim.SetBool("Block", _combat.State == CombatState.Block);
        }

        void LateUpdate()
        {
            // Mixamo animasyonlarinin ileri kaymasini (root drift) her karede sifirla -> sifir bug!
            if (_hipsBone != null && _combat != null && _combat.State != CombatState.Dead)
            {
                var lp = _hipsBone.localPosition;
                _hipsBone.localPosition = new Vector3(0f, lp.y, 0f);
            }
            if (VisualRoot != null && _combat != null && _combat.State != CombatState.Dead)
            {
                VisualRoot.localPosition = Vector3.zero;
                VisualRoot.localRotation = Quaternion.identity;
            }
        }

        static void StripColliders(GameObject go)
        {
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
        }
    }
}
