using Unity.Netcode;
using UnityEngine;

namespace Duello
{
    /// Okcularin attigi gercek yercekimli fiziksel ok.
    /// Kalkanla bloklanabilir, kafaya ekstra hasar verir, duvara/yere saplanir.
    public class ProjectileArrow : MonoBehaviour
    {
        Vector3 _vel;
        byte _team;
        bool _isServerSim;
        bool _stuck;
        float _life = 10f;
        string _shooterName;

        public static void SpawnVisualAndSim(Vector3 origin, Vector3 velocity, byte team, bool isServerSim, string shooterName)
        {
            var go = new GameObject("Arrow");
            go.transform.position = origin;
            go.transform.rotation = Quaternion.LookRotation(velocity.normalized);

            // Basit ama sik ahşap ok govdesi + metal uc + beyaz tuy
            var shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(shaft.GetComponent<Collider>());
            shaft.transform.SetParent(go.transform, false);
            shaft.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            shaft.transform.localScale = new Vector3(0.022f, 0.42f, 0.022f);
            var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var woodMat = new Material(sh);
            if (woodMat.HasProperty("_BaseColor")) woodMat.SetColor("_BaseColor", new Color(0.38f, 0.24f, 0.12f));
            shaft.GetComponent<Renderer>().sharedMaterial = woodMat;

            var fletch = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(fletch.GetComponent<Collider>());
            fletch.transform.SetParent(go.transform, false);
            fletch.transform.localPosition = new Vector3(0f, 0f, -0.35f);
            fletch.transform.localScale = new Vector3(0.07f, 0.01f, 0.14f);
            var fMat = new Material(sh);
            if (fMat.HasProperty("_BaseColor")) fMat.SetColor("_BaseColor", team == 0 ? new Color(0.85f, 0.2f, 0.2f) : new Color(0.2f, 0.45f, 0.9f));
            fletch.GetComponent<Renderer>().sharedMaterial = fMat;

            var p = go.AddComponent<ProjectileArrow>();
            p._vel = velocity;
            p._team = team;
            p._isServerSim = isServerSim;
            p._shooterName = shooterName;
            CombatFx.PlayBowRelease(origin);
        }

        void Update()
        {
            _life -= Time.deltaTime;
            if (_life <= 0f) { Destroy(gameObject); return; }
            if (_stuck) return;

            float dt = Time.deltaTime;
            _vel += Vector3.down * 12.5f * dt;
            Vector3 step = _vel * dt;
            float dist = step.magnitude;
            if (dist < 1e-4f) return;

            transform.rotation = Quaternion.LookRotation(_vel.normalized);

            var hits = Physics.RaycastAll(transform.position, step.normalized, dist + 0.15f, ~0, QueryTriggerInteraction.Collide);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                var hz = h.collider.GetComponent<HitZone>();
                if (hz != null)
                {
                    // Asker vurusu
                    if (hz.Soldier != null && !hz.Soldier.IsDead && hz.Soldier.Team.Value != _team)
                    {
                        if (_isServerSim)
                        {
                            float dmg = Random.Range(22f, 32f) * (hz.Zone == HitZoneType.Head ? 1.5f : 1f);
                            hz.Soldier.ServerTakeDamage(dmg, h.point, _shooterName, "Yay");
                        }
                        StickAt(h.point, h.collider.transform);
                        return;
                    }
                    // Oyuncu vurusu
                    if (hz.Owner != null && !hz.Owner.Health.IsDead)
                    {
                        byte pTeam = (byte)(hz.Owner.OwnerClientId == 0 ? 0 : 1);
                        if (pTeam != _team)
                        {
                            if (_isServerSim)
                            {
                                bool blocked = hz.Owner.State == CombatState.Block && hz.Owner.ShieldActive;
                                if (blocked)
                                {
                                    hz.Owner.Health.DamageShield(18f);
                                    CombatFx.Play(HitResult.ShieldBlocked, h.point, HitZoneType.Arm);
                                }
                                else
                                {
                                    float dmg = Random.Range(18f, 28f) * (hz.Zone == HitZoneType.Head ? 1.45f : 1f);
                                    hz.Owner.Health.ApplyDamage(dmg, NetworkManager.ServerClientId);
                                    CombatFx.Play(HitResult.Damage, h.point, hz.Zone);
                                }
                            }
                            StickAt(h.point, h.collider.transform);
                            return;
                        }
                    }
                    continue;
                }

                if (!h.collider.isTrigger)
                {
                    StickAt(h.point, null);
                    return;
                }
            }

            transform.position += step;
        }

        void StickAt(Vector3 point, Transform parent)
        {
            _stuck = true;
            _life = 6f;
            transform.position = point;
            if (parent != null) transform.SetParent(parent, true);
        }
    }
}
