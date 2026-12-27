using Unity.Netcode;
using UnityEngine;

namespace Duello
{
    public enum AnimalKind : byte { Deer = 0, Boar = 1, Wolf = 2, Bear = 3 }

    /// Haritada dolasan vahsi hayvan AI (Geyik, Yaban Domuzu, Kurt, Ayi).
    /// Oldurulunce oyuncuya Altin (para) kazandirir; hazirlik fazinda ordu kurmak icin avlanir!
    public class WildAnimal : NetworkBehaviour
    {
        [Header("Gercek Animasyonlu Hayvan Modelleri (0=Stag, 1=Fox, 2=Wolf, 3=Bull)")]
        public GameObject[] AnimalModels;

        public readonly NetworkVariable<byte> KindId = new(0);
        public readonly NetworkVariable<float> Hp = new(60f);
        public readonly NetworkVariable<bool> Dead = new(false);
        public readonly NetworkVariable<byte> MoveState = new(0); // 0=Idle, 1=Walk, 2=Run, 3=Dead

        public AnimalKind Kind => (AnimalKind)KindId.Value;
        public bool IsDead => Dead.Value;

        public int GoldReward => Kind switch
        {
            AnimalKind.Deer => 35,
            AnimalKind.Boar => 45,
            AnimalKind.Wolf => 60,
            _ => 120
        };

        public string DisplayName => Kind switch
        {
            AnimalKind.Deer => "Geyik",
            AnimalKind.Boar => "Kizil Tilki",
            AnimalKind.Wolf => "Boz Kurt",
            _ => "Yaban Bogasi"
        };

        Vector3 _homePos;
        Vector3 _wanderTarget;
        float _wanderTimer;
        float _attackCd;
        float _respawnTimer;
        bool _provoked;             // Oyuncu vurmadikca HICBIR hayvan saldirmaz!
        CombatController _provoker;
        Transform _visual;
        Animator _anim;
        Animation _legacyAnim;
        string _curClip;

        public override void OnNetworkSpawn()
        {
            BuildVisualIfNeeded();
            Dead.OnValueChanged += (_, d) =>
            {
                if (_visual != null) _visual.localRotation = d ? Quaternion.Euler(0, 0, 90f) : Quaternion.identity;
            };
            if (IsServer)
            {
                _homePos = transform.position;
                _wanderTarget = _homePos;
                ResetStats();
            }
        }

        void ResetStats()
        {
            Hp.Value = Kind switch { AnimalKind.Deer => 45f, AnimalKind.Boar => 75f, AnimalKind.Wolf => 65f, _ => 170f };
            Dead.Value = false;
            _provoked = false;
            _provoker = null;
        }

        void BuildVisualIfNeeded()
        {
            var existing = transform.Find("Visual");
            if (existing != null)
            {
                _visual = existing;
                _anim = existing.GetComponentInChildren<Animator>(true);
                if (_anim != null) { _anim.applyRootMotion = false; _anim.cullingMode = AnimatorCullingMode.AlwaysAnimate; }
                // Wolf FBX ham bounds 1cm oldugu icin updateWhenOffscreen=true sart, yoksa kamera kurdu gizler!
                foreach (var smr in existing.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    smr.updateWhenOffscreen = true;
                    smr.localBounds = new Bounds(Vector3.zero, Vector3.one * 4f);
                }
                AddAnimalHitZone();
                return;
            }
            int idx = Mathf.Clamp((int)Kind, 0, 3);
            if (AnimalModels != null && idx < AnimalModels.Length && AnimalModels[idx] != null)
            {
                var inst = Instantiate(AnimalModels[idx], transform);
                inst.name = "Visual";
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                // Gercekci hayvan olcegi (Quaternius GLB'ler 2.5x buyuk geliyor, kucultuyoruz)
                float mScale = Kind switch { AnimalKind.Bear => 0.56f, AnimalKind.Deer => 0.48f, AnimalKind.Wolf => 0.42f, _ => 0.36f };
                inst.transform.localScale = Vector3.one * mScale;
                foreach (var c in inst.GetComponentsInChildren<Collider>(true)) Destroy(c);
                _visual = inst.transform;
                _legacyAnim = inst.GetComponentInChildren<Animation>(true);
                if (_legacyAnim != null) { _legacyAnim.playAutomatically = true; _legacyAnim.cullingType = AnimationCullingType.AlwaysAnimate; }
                AddAnimalHitZone();
                return;
            }
            // Yedek model (eger glb yuklenemediyse)
            var root = new GameObject("Visual").transform;
            root.SetParent(transform, false);
            _visual = root;

            Color bodyCol = Kind switch
            {
                AnimalKind.Deer => new Color(0.55f, 0.36f, 0.20f),
                AnimalKind.Boar => new Color(0.28f, 0.22f, 0.18f),
                AnimalKind.Wolf => new Color(0.42f, 0.43f, 0.45f),
                _ => new Color(0.24f, 0.16f, 0.10f)
            };
            float sc = Kind switch { AnimalKind.Deer => 1.05f, AnimalKind.Boar => 0.82f, AnimalKind.Wolf => 0.85f, _ => 1.55f };
            var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(sh);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", bodyCol);
            else mat.color = bodyCol;
            mat.SetFloat("_Smoothness", 0.15f);

            // Govde
            Part(root, "Body", PrimitiveType.Capsule, new Vector3(0, 0.72f * sc, 0), new Vector3(0.48f * sc, 0.65f * sc, 0.48f * sc), Quaternion.Euler(90, 0, 0), mat);
            // Kafa & Boyun
            Part(root, "Head", PrimitiveType.Sphere, new Vector3(0, (Kind == AnimalKind.Deer ? 1.25f : 0.88f) * sc, 0.72f * sc), new Vector3(0.32f * sc, 0.28f * sc, 0.44f * sc), Quaternion.identity, mat);
            // 4 Bacak
            float legH = (Kind == AnimalKind.Deer ? 0.55f : 0.38f) * sc;
            Part(root, "LegFL", PrimitiveType.Cylinder, new Vector3(-0.16f * sc, legH * 0.5f, 0.35f * sc), new Vector3(0.11f * sc, legH * 0.5f, 0.11f * sc), Quaternion.identity, mat);
            Part(root, "LegFR", PrimitiveType.Cylinder, new Vector3(0.16f * sc, legH * 0.5f, 0.35f * sc), new Vector3(0.11f * sc, legH * 0.5f, 0.11f * sc), Quaternion.identity, mat);
            Part(root, "LegBL", PrimitiveType.Cylinder, new Vector3(-0.16f * sc, legH * 0.5f, -0.35f * sc), new Vector3(0.11f * sc, legH * 0.5f, 0.11f * sc), Quaternion.identity, mat);
            Part(root, "LegBR", PrimitiveType.Cylinder, new Vector3(0.16f * sc, legH * 0.5f, -0.35f * sc), new Vector3(0.11f * sc, legH * 0.5f, 0.11f * sc), Quaternion.identity, mat);

            // Geyik boynuzlari
            if (Kind == AnimalKind.Deer)
            {
                var hornMat = new Material(sh);
                if (hornMat.HasProperty("_BaseColor")) hornMat.SetColor("_BaseColor", new Color(0.75f, 0.68f, 0.55f));
                Part(root, "AntlerL", PrimitiveType.Cylinder, new Vector3(-0.14f, 1.55f, 0.72f), new Vector3(0.04f, 0.24f, 0.04f), Quaternion.Euler(0, 0, 28f), hornMat);
                Part(root, "AntlerR", PrimitiveType.Cylinder, new Vector3(0.14f, 1.55f, 0.72f), new Vector3(0.04f, 0.24f, 0.04f), Quaternion.Euler(0, 0, -28f), hornMat);
            }

            AddAnimalHitZone();
        }

        void AddAnimalHitZone()
        {
            var go = new GameObject("AnimalHZ");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0, 0.8f, 0);
            var col = go.AddComponent<SphereCollider>();
            col.isTrigger = true;
            col.radius = Kind == AnimalKind.Bear ? 1.15f : 0.8f;
            var hz = go.AddComponent<HitZone>();
            hz.Zone = HitZoneType.Torso;
            hz.Animal = this;
        }

        static void Part(Transform parent, string name, PrimitiveType t, Vector3 pos, Vector3 sc, Quaternion rot, Material m)
        {
            var go = GameObject.CreatePrimitive(t);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = sc;
            go.GetComponent<Renderer>().sharedMaterial = m;
        }

        void Update()
        {
            if (!IsSpawned) return;
            UpdateAnimalAnim();
            if (!IsServer) return;
            if (Dead.Value)
            {
                MoveState.Value = 3;
                _respawnTimer -= Time.deltaTime;
                if (_respawnTimer <= 0f)
                {
                    var p = _homePos + new Vector3(Random.Range(-18f, 18f), 0f, Random.Range(-18f, 18f));
                    p.y = GameManager.SampleGround(p);
                    transform.position = p;
                    ResetStats();
                }
                return;
            }

            _attackCd -= Time.deltaTime;

            // Sadece oyuncu hayvana vurduysa (_provoked) karsilik verir (Geyik ise kacar)!
            if (_provoked && _provoker != null && !_provoker.Health.IsDead)
            {
                float pDist = Vector3.Distance(transform.position, _provoker.transform.position);
                if (pDist > 34f) { _provoked = false; _provoker = null; }
                else if (Kind == AnimalKind.Deer)
                {
                    Vector3 away = transform.position - _provoker.transform.position; away.y = 0;
                    if (away.sqrMagnitude > 0.01f) { MoveDir(away.normalized, 6.5f); MoveState.Value = 2; }
                    return;
                }
                else
                {
                    Vector3 toP = _provoker.transform.position - transform.position; toP.y = 0;
                    float spd = Kind == AnimalKind.Wolf ? 6.0f : (Kind == AnimalKind.Boar ? 5.2f : 4.8f);
                    if (pDist > 1.9f) { MoveDir(toP.normalized, spd); MoveState.Value = 2; }
                    else if (_attackCd <= 0f)
                    {
                        MoveState.Value = 0;
                        _attackCd = Kind == AnimalKind.Bear ? 1.6f : 1.15f;
                        float dmg = Kind == AnimalKind.Bear ? 22f : (Kind == AnimalKind.Wolf ? 12f : 10f);
                        bool blocked = _provoker.State == CombatState.Block && _provoker.ShieldActive;
                        if (blocked)
                        {
                            _provoker.Health.DamageShield(dmg);
                            FxRpc((byte)HitResult.ShieldBlocked, _provoker.transform.position + Vector3.up);
                        }
                        else
                        {
                            _provoker.Health.ApplyDamage(dmg, NetworkManager.ServerClientId);
                            FxRpc((byte)HitResult.Damage, _provoker.transform.position + Vector3.up);
                        }
                    }
                    return;
                }
            }

            _wanderTimer -= Time.deltaTime;
            if (_wanderTimer <= 0f || Vector3.Distance(transform.position, _wanderTarget) < 1.5f)
            {
                _wanderTimer = Random.Range(3f, 7f);
                _wanderTarget = _homePos + new Vector3(Random.Range(-24f, 24f), 0f, Random.Range(-24f, 24f));
            }
            Vector3 d = _wanderTarget - transform.position; d.y = 0;
            if (d.magnitude > 1f) { MoveDir(d.normalized, 2.2f); MoveState.Value = 1; }
            else MoveState.Value = 0;
        }

        void UpdateAnimalAnim()
        {
            if (_anim != null && _anim.runtimeAnimatorController != null)
            {
                _anim.SetInteger("State", MoveState.Value);
                return;
            }
            if (_legacyAnim != null && _legacyAnim.GetClipCount() > 0)
            {
                string want = MoveState.Value switch
                {
                    3 => FindAnimName("Death", "Die"),
                    2 => FindAnimName("Gallop", "Run", "Walk"),
                    1 => FindAnimName("Walk", "Run"),
                    _ => FindAnimName("Idle", "Eating", "Walk")
                };
                if (!string.IsNullOrEmpty(want) && (want != _curClip || !_legacyAnim.isPlaying))
                {
                    _curClip = want;
                    var st = _legacyAnim[want];
                    if (st != null) st.wrapMode = MoveState.Value == 3 ? WrapMode.ClampForever : WrapMode.Loop;
                    _legacyAnim.CrossFade(want, 0.2f);
                }
            }
            else if (_visual != null && !Dead.Value)
            {
                // Eger klipler otomatik yuklenmediyse yururken/kosarken canli adim hareketi
                float spd = MoveState.Value == 2 ? 12f : (MoveState.Value == 1 ? 6f : 0f);
                float bob = spd > 0f ? Mathf.Abs(Mathf.Sin(Time.time * spd)) * (MoveState.Value == 2 ? 0.14f : 0.05f) : 0f;
                float pitch = spd > 0f ? Mathf.Sin(Time.time * spd) * (MoveState.Value == 2 ? 7f : 2.5f) : 0f;
                _visual.localPosition = new Vector3(0f, bob, 0f);
                _visual.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }
        }

        string FindAnimName(params string[] keys)
        {
            if (_legacyAnim == null) return null;
            foreach (var k in keys)
                foreach (AnimationState s in _legacyAnim)
                    if (s.name.IndexOf(k, System.StringComparison.OrdinalIgnoreCase) >= 0) return s.name;
            foreach (AnimationState s in _legacyAnim) return s.name;
            return null;
        }

        void MoveDir(Vector3 dir, float speed)
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 6f);
            var p = transform.position + dir * speed * Time.deltaTime;
            p.y = GameManager.SampleGround(p);
            transform.position = p;
        }

        CombatController FindNearestPlayer(out float bestDist)
        {
            CombatController best = null;
            bestDist = float.MaxValue;
            foreach (var cc in FindObjectsByType<CombatController>(FindObjectsSortMode.None))
            {
                if (cc.Health.IsDead) continue;
                float d = Vector3.Distance(transform.position, cc.transform.position);
                if (d < bestDist) { bestDist = d; best = cc; }
            }
            return best;
        }

        public void ServerTakeDamage(float dmg, Vector3 point, ulong attackerClientId)
        {
            if (!IsServer || Dead.Value) return;
            // Vurulunca saldirana karsilik verir (veya geyik kacar)
            _provoked = true;
            if (NetworkManager.Singleton.ConnectedClients.TryGetValue(attackerClientId, out var c) && c.PlayerObject != null)
                _provoker = c.PlayerObject.GetComponent<CombatController>();
            Hp.Value = Mathf.Max(0f, Hp.Value - dmg);
            FxRpc((byte)HitResult.Damage, point);
            if (Hp.Value <= 0f)
            {
                Dead.Value = true;
                _respawnTimer = 28f;
                if (GameManager.Instance != null)
                {
                    byte team = (byte)(attackerClientId == 0 ? 0 : 1);
                    GameManager.Instance.ServerAddGold(team, GoldReward);
                    string hunter = team == 0 ? "Kirmizi Lider" : "Mavi Lider";
                    GameManager.Instance.BroadcastKillRpc(hunter, $"+{GoldReward} Altin", DisplayName, team);
                }
            }
        }

        [Rpc(SendTo.Everyone)]
        void FxRpc(byte res, Vector3 pt) => CombatFx.Play((HitResult)res, pt, HitZoneType.Torso);
    }
}
