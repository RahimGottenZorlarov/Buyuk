using UnityEngine;

namespace Duello
{
    /// Yerel oyuncunun kamerasi: 3. sahis (omuz ustu) ve 1. sahis, V ile gecis.
    public class PlayerCamera : MonoBehaviour
    {
        public static PlayerCamera Instance { get; private set; }

        public bool FirstPerson;
        public float Distance = 2.6f;
        public Vector3 ShoulderOffset = new Vector3(0.45f, 0.15f, 0f);
        public float MinPitch = -70f, MaxPitch = 75f;

        PlayerMotor _target;
        CharacterVisual _visual;
        Camera _cam;
        float _pitch, _yaw;
        float _curDist;
        float _shake;
        bool _orbitMenu = true;
        float _orbitAngle;

        void Awake()
        {
            Instance = this;
            _cam = GetComponent<Camera>();
            _curDist = Distance;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 120;
        }

        public void SetTarget(PlayerMotor motor)
        {
            _target = motor;
            _visual = motor ? motor.GetComponent<CharacterVisual>() : null;
            _orbitMenu = motor == null;
            if (motor) ResetLook(motor.Yaw);
        }

        public void ResetLook(float yaw) { _yaw = yaw; _pitch = 5f; }
        public void Shake(float amount) { _shake = Mathf.Max(_shake, amount); }
        public float Yaw => _yaw;
        public float Pitch => _pitch;

        void LateUpdate()
        {
            if (_orbitMenu || _target == null)
            {
                // menude haritanin ustunde yavas sinematik donus
                _orbitAngle += Time.deltaTime * 4f;
                var center = new Vector3(500, 0, 500);
                var p = center + Quaternion.Euler(0, _orbitAngle, 0) * new Vector3(0, 0, -260);
                p.y = SampleHeight(p) + 70f;
                transform.position = p;
                transform.rotation = Quaternion.LookRotation((center + Vector3.up * SampleHeight(center)) - p);
                return;
            }

            if (PlayerInput.ToggleView) FirstPerson = !FirstPerson;

            var look = PlayerInput.Look;
            _yaw += look.x;
            _pitch = Mathf.Clamp(_pitch - look.y, MinPitch, MaxPitch);
            _target.Yaw = _yaw;

            var rot = Quaternion.Euler(_pitch, _yaw, 0);
            // 1. sahista kemik yerine dogrudan CharacterController pozisyonunu kullan -> sifir titreme/bug!
            Vector3 eye = _target.transform.position + Vector3.up * (_target.Crouching ? 1.18f : 1.66f);

            if (FirstPerson)
            {
                transform.position = eye + rot * new Vector3(0f, 0.04f, 0.24f);
                transform.rotation = rot;
                _cam.nearClipPlane = 0.06f;
            }
            else
            {
                var pivot = _target.transform.position + Vector3.up * (_target.Crouching ? 1.2f : 1.6f);
                var desired = pivot + rot * (ShoulderOffset + Vector3.back * Distance);
                var dir = desired - pivot;
                float want = dir.magnitude;
                var hits = Physics.SphereCastAll(pivot, 0.2f, dir.normalized, want, ~0, QueryTriggerInteraction.Ignore);
                foreach (var hit in hits)
                {
                    if (hit.transform.root == _target.transform.root) continue;
                    want = Mathf.Min(want, Mathf.Max(0.45f, hit.distance));
                }
                _curDist = want < _curDist ? want : Mathf.Lerp(_curDist, want, Time.deltaTime * 10f);
                transform.position = pivot + dir.normalized * _curDist;
                transform.rotation = rot;
                _cam.nearClipPlane = 0.1f;
            }
            if (_visual != null) _visual.SetFirstPersonHidden(FirstPerson);

            if (_shake > 0)
            {
                transform.position += Random.insideUnitSphere * _shake * 0.05f;
                _shake = Mathf.MoveTowards(_shake, 0, Time.deltaTime * 4f);
            }
        }

        static float SampleHeight(Vector3 p)
        {
            var t = Terrain.activeTerrain;
            return t ? t.SampleHeight(p) + t.transform.position.y : 0f;
        }
    }
}
