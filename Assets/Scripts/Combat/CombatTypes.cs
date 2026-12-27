using UnityEngine;

namespace Duello
{
    public enum AttackDir : byte { Up = 0, Down = 1, Left = 2, Right = 3 }   // Down = thrust/saplama
    public enum CombatState : byte { Idle, Windup, Release, Recover, Block, Stagger, Kick, Dead }
    public enum HitZoneType : byte { Head, Torso, Arm, Leg }
    public enum WeaponClass : byte { OneHanded, TwoHanded }
    public enum DamageType : byte { Cut, Pierce, Blunt }
    public enum HitResult : byte { Damage, Blocked, Parried, Chambered, ShieldBlocked, ShieldBroken, KickHit, KickBreak, WorldBounce }

    [System.Serializable]
    public class WeaponData
    {
        public string Name;
        public string ModelId;          // Poly Haven model id
        public WeaponClass Class;
        public bool HasShield;
        public float SwingDamage;
        public float ThrustDamage;      // 0 => saplama yok, asagi yon = alttan vurus
        public DamageType SwingType;
        public float Reach;             // omuzdan uca metre
        public float Speed;             // 1 = normal
        public float ShieldDamageMult;
        public float Length;            // gorsel boy (m)
        public Vector3 GripEuler;       // modelin ele oturma acisi
        public float GripOffset;        // tutma noktasi kaydirma (m)

        public float WindupTime  => 0.42f / Speed;
        public float ReleaseTime => 0.30f / Speed;
        public float RecoverTime => 0.38f / Speed;
    }

    public static class WeaponLibrary
    {
        public static readonly WeaponData[] All =
        {
            new WeaponData { Name = "Kilic & Kalkan", ModelId = "wooden_handle_saber", Class = WeaponClass.OneHanded, HasShield = true,
                SwingDamage = 38, ThrustDamage = 32, SwingType = DamageType.Cut, Reach = 1.55f, Speed = 1.0f, ShieldDamageMult = 1f, Length = 0.95f,
                GripEuler = new Vector3(0f, 0f, 180f) },
            new WeaponData { Name = "Topuz & Kalkan", ModelId = "ornate_medieval_mace", Class = WeaponClass.OneHanded, HasShield = true,
                SwingDamage = 44, ThrustDamage = 0, SwingType = DamageType.Blunt, Reach = 1.40f, Speed = 0.9f, ShieldDamageMult = 1.3f, Length = 0.75f },
            new WeaponData { Name = "Balta & Kalkan", ModelId = "wooden_axe", Class = WeaponClass.OneHanded, HasShield = true,
                SwingDamage = 48, ThrustDamage = 0, SwingType = DamageType.Cut, Reach = 1.42f, Speed = 0.88f, ShieldDamageMult = 2.2f, Length = 0.85f,
                GripEuler = new Vector3(0f, 0f, 90f) },
            new WeaponData { Name = "Cift Elli Katana", ModelId = "antique_katana_01", Class = WeaponClass.TwoHanded, HasShield = false,
                SwingDamage = 52, ThrustDamage = 44, SwingType = DamageType.Cut, Reach = 1.75f, Speed = 1.08f, ShieldDamageMult = 1f, Length = 1.05f,
                GripEuler = new Vector3(0f, 0f, 180f) },
        };

        public static WeaponData Get(int i) => All[Mathf.Clamp(i, 0, All.Length - 1)];
    }

    public static class CombatRules
    {
        public const float MaxHealth = 100f;
        public const float ShieldMaxHp = 160f;
        public const float ParryWindow = 0.22f;
        public const float ChamberWindow = 0.18f;
        public const float MaxHoldTime = 2.5f;      // daha uzun tutarsan saldiri sonuyor (yorulma)
        public const float KickRange = 1.3f;
        public const float KickTime = 0.55f;

        // saldiran sagdan vurursa savunan SOLA blok yapar
        public static AttackDir RequiredBlock(AttackDir attack)
        {
            switch (attack)
            {
                case AttackDir.Left: return AttackDir.Right;
                case AttackDir.Right: return AttackDir.Left;
                default: return attack;
            }
        }

        public static float ZoneMultiplier(HitZoneType z, AttackDir d)
        {
            switch (z)
            {
                case HitZoneType.Head: return d == AttackDir.Down ? 1.5f : 1.35f;
                case HitZoneType.Torso: return 1f;
                case HitZoneType.Arm: return 0.7f;
                default: return 0.8f;
            }
        }

        public static float Armor(HitZoneType z)
        {
            switch (z)
            {
                case HitZoneType.Head: return 4f;
                case HitZoneType.Torso: return 8f;
                case HitZoneType.Arm: return 3f;
                default: return 5f;
            }
        }
    }
}
