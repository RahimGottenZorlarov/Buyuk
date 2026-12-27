using System;
using Unity.Netcode;
using UnityEngine;

namespace Duello
{
    public class Health : NetworkBehaviour
    {
        public readonly NetworkVariable<float> Hp = new(CombatRules.MaxHealth);
        public readonly NetworkVariable<float> ShieldHp = new(CombatRules.ShieldMaxHp);
        public readonly NetworkVariable<bool> Dead = new(false);

        public bool IsDead => Dead.Value;
        public bool ShieldIntact => ShieldHp.Value > 0f;
        public event Action<float> Damaged;     // tum istemcilerde (hasar miktari)
        public event Action Died;

        public override void OnNetworkSpawn()
        {
            Hp.OnValueChanged += (o, n) => { if (n < o) Damaged?.Invoke(o - n); };
            Dead.OnValueChanged += (o, n) => { if (n && !o) Died?.Invoke(); };
        }

        /// Sadece server
        public void ApplyDamage(float amount, ulong attackerClientId)
        {
            if (!IsServer || Dead.Value) return;
            Hp.Value = Mathf.Max(0f, Hp.Value - amount);
            if (Hp.Value <= 0f)
            {
                Dead.Value = true;
                if (GameManager.Instance != null) GameManager.Instance.ServerOnPlayerDied(OwnerClientId, attackerClientId);
            }
        }

        public void DamageShield(float amount)
        {
            if (!IsServer) return;
            ShieldHp.Value = Mathf.Max(0f, ShieldHp.Value - amount);
        }

        public void ServerReset()
        {
            if (!IsServer) return;
            Hp.Value = CombatRules.MaxHealth;
            ShieldHp.Value = CombatRules.ShieldMaxHp;
            Dead.Value = false;
        }
    }
}
