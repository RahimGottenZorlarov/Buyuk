using UnityEngine;

namespace Duello
{
    /// Eski Input Manager uzerinden oyuncu girdisi + Bannerlord tarzi fare yonu tespiti.
    public static class PlayerInput
    {
        public static float Sensitivity = 2.0f;
        public static bool InvertY = false;
        public static bool Blocked;          // menu acikken girdiyi kes

        static Vector2 _accum;               // son fare hareketlerinin toplami (yon icin)
        static AttackDir _lastDir = AttackDir.Right;

        public static Vector2 Move => Blocked ? Vector2.zero : new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
        public static Vector2 Look => Blocked ? Vector2.zero : new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y") * (InvertY ? -1 : 1)) * Sensitivity;

        public static bool Sprint => !Blocked && Input.GetKey(KeyCode.LeftShift);
        public static bool CrouchToggle => !Blocked && Input.GetKeyDown(KeyCode.C);
        public static bool Jump => !Blocked && Input.GetKeyDown(KeyCode.Space);
        public static bool AttackDown => !Blocked && Input.GetMouseButtonDown(0);
        public static bool AttackHeld => !Blocked && Input.GetMouseButton(0);
        public static bool BlockHeld => !Blocked && Input.GetMouseButton(1);
        public static bool Feint => !Blocked && Input.GetKeyDown(KeyCode.Q);
        public static bool Kick => !Blocked && Input.GetKeyDown(KeyCode.E);
        public static bool ToggleView => !Blocked && Input.GetKeyDown(KeyCode.V);

        /// Her karede cagrilir: fare hareketini zamanla sonumlenen bir vektorde biriktirir.
        public static void Tick(float dt)
        {
            if (Blocked) return;
            var d = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
            _accum = Vector2.Lerp(_accum, Vector2.zero, 1f - Mathf.Exp(-dt * 8f)) + d;
            if (_accum.sqrMagnitude > 0.6f)
            {
                if (Mathf.Abs(_accum.x) > Mathf.Abs(_accum.y) * 0.9f)
                    _lastDir = _accum.x > 0 ? AttackDir.Right : AttackDir.Left;
                else
                    _lastDir = _accum.y > 0 ? AttackDir.Up : AttackDir.Down;
            }
        }

        /// Son fare yonu (ekranda gosterilir, saldiri/blok bu yonde yapilir)
        public static AttackDir CurrentDir => _lastDir;
    }
}
