using Unity.Netcode;
using UnityEngine;

namespace Duello
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : NetworkBehaviour
    {
        public float WalkSpeed = 4.6f;
        public float RunSpeed = 7.4f;
        public float CrouchSpeed = 2.6f;
        public float JumpHeight = 1.15f;
        public float Gravity = -20f;
        public float Acceleration = 22f;

        public float Stamina { get; private set; } = 100f;
        public const float MaxStamina = 100f;
        float _staminaRegenDelay;

        public bool Frozen;                  // geri sayimda
        public Vector3 LocalVelocity { get; private set; }   // animasyon icin (yerel eksende)
        public bool Crouching => _crouch.Value;
        public bool Grounded { get; private set; } = true;

        public bool ConsumeStamina(float amount)
        {
            if (Stamina < amount * 0.5f) return false;
            Stamina = Mathf.Max(0f, Stamina - amount);
            _staminaRegenDelay = 0.65f;
            return true;
        }

        readonly NetworkVariable<bool> _crouch = new(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        CharacterController _cc;
        CombatController _combat;
        Health _health;
        Vector3 _vel;
        float _vy;
        float _stepTimer;
        Vector3 _lastPos;

        public float Yaw { get; set; }

        void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _combat = GetComponent<CombatController>();
            _health = GetComponent<Health>();
        }

        public override void OnNetworkSpawn()
        {
            Yaw = transform.eulerAngles.y;
            _lastPos = transform.position;
            if (!IsOwner) _cc.enabled = false;   // uzak oyuncuda CC fizigi gereksiz
        }

        void Update()
        {
            if (!IsSpawned) return;
            if (IsOwner) OwnerUpdate();
            // uzak oyuncunun animasyon hizi pozisyon farkindan hesaplanir
            var dt = Mathf.Max(Time.deltaTime, 1e-4f);
            var worldVel = (transform.position - _lastPos) / dt;
            _lastPos = transform.position;
            if (!IsOwner)
                LocalVelocity = Vector3.Lerp(LocalVelocity, transform.InverseTransformDirection(worldVel), dt * 10f);
        }

        void OwnerUpdate()
        {
            bool dead = _health != null && _health.IsDead;
            if (PlayerInput.CrouchToggle && !dead) _crouch.Value = !_crouch.Value;

            transform.rotation = Quaternion.Euler(0, Yaw, 0);

            var input = (Frozen || dead) ? Vector2.zero : Vector2.ClampMagnitude(PlayerInput.Move, 1f);
            bool wantsSprint = PlayerInput.Sprint && input.y > 0.1f && !_crouch.Value && Stamina > 4f;
            if (wantsSprint)
            {
                Stamina = Mathf.Max(0f, Stamina - 18f * Time.deltaTime);
                _staminaRegenDelay = 0.55f;
            }
            else if (_staminaRegenDelay > 0f)
            {
                _staminaRegenDelay -= Time.deltaTime;
            }
            else
            {
                Stamina = Mathf.Min(MaxStamina, Stamina + 26f * Time.deltaTime);
            }

            float speed = _crouch.Value ? CrouchSpeed : (wantsSprint ? RunSpeed : WalkSpeed);
            if (input.y < -0.1f) speed *= 0.78f;                  // geri geri daha yavas
            if (_combat != null) speed *= _combat.MoveSpeedMultiplier;

            var target = transform.TransformDirection(new Vector3(input.x, 0, input.y)) * speed;
            float accel = Grounded ? Acceleration : Acceleration * 0.25f;
            _vel = Vector3.MoveTowards(_vel, target, accel * Time.deltaTime * 2.2f);

            Grounded = _cc.isGrounded;
            if (Grounded && _vy < 0) _vy = -2f;
            if (Grounded && PlayerInput.Jump && !Frozen && !dead && !_crouch.Value && (_combat == null || _combat.CanJump) && ConsumeStamina(14f))
                _vy = Mathf.Sqrt(JumpHeight * -2f * Gravity);
            _vy += Gravity * Time.deltaTime;

            _cc.height = Mathf.Lerp(_cc.height, _crouch.Value ? 1.25f : 1.8f, Time.deltaTime * 10f);
            _cc.center = new Vector3(0, _cc.height / 2f, 0);

            _cc.Move((_vel + Vector3.up * _vy) * Time.deltaTime);
            LocalVelocity = transform.InverseTransformDirection(_vel);

            // Ritmik ayak sesleri
            float horizSpd = new Vector2(_vel.x, _vel.z).magnitude;
            if (Grounded && horizSpd > 1.2f)
            {
                _stepTimer -= Time.deltaTime;
                if (_stepTimer <= 0f)
                {
                    CombatFx.PlayFootstep(transform.position, wantsSprint);
                    _stepTimer = wantsSprint ? 0.30f : 0.44f;
                }
            }
            else _stepTimer = 0.08f;
        }

        /// Server istegi ile isinlanma (tur basi)
        [Rpc(SendTo.Owner)]
        public void TeleportRpc(Vector3 pos, float yaw)
        {
            _cc.enabled = false;
            Yaw = yaw;
            _vel = Vector3.zero; _vy = 0;
            _crouch.Value = false;
            var nt = GetComponent<OwnerNetworkTransform>();
            if (nt != null && nt.CanCommitToTransform) nt.Teleport(pos, Quaternion.Euler(0, yaw, 0), transform.localScale);
            else transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            _cc.enabled = true;
            var cam = PlayerCamera.Instance;
            if (cam != null) cam.ResetLook(yaw);
        }

        /// Tekme / sert vurus geri itmesi
        public void Push(Vector3 worldVel)
        {
            if (IsOwner) _vel += new Vector3(worldVel.x, 0, worldVel.z);
        }
    }
}
