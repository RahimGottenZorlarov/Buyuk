using System.Collections.Generic;
using UnityEngine;

namespace Duello
{
    /// Vurus, blok, parry, chamber, kalkan kirilmasi icin parcacik ve prosedurel ses efektleri.
    public static class CombatFx
    {
        static readonly Dictionary<string, AudioClip> Clips = new();
        static GameObject _fxRoot;

        static Transform Root
        {
            get
            {
                if (_fxRoot == null) _fxRoot = new GameObject("CombatFxRoot");
                return _fxRoot.transform;
            }
        }

        public static void Play(HitResult result, Vector3 point, HitZoneType zone)
        {
            switch (result)
            {
                case HitResult.Damage:
                    SpawnBurst(point, new Color(0.55f, 0.03f, 0.03f), 14, 3.2f, 0.07f);
                    PlayClip(point, zone == HitZoneType.Head ? "flesh_crit" : "flesh", 0.9f, Random.Range(0.92f, 1.08f));
                    break;
                case HitResult.Blocked:
                    SpawnBurst(point, new Color(1f, 0.85f, 0.4f), 12, 4.5f, 0.05f);
                    PlayClip(point, "clang", 0.85f, Random.Range(0.95f, 1.1f));
                    break;
                case HitResult.Parried:
                case HitResult.Chambered:
                    SpawnBurst(point, new Color(1f, 0.95f, 0.6f), 24, 6.5f, 0.06f);
                    PlayClip(point, "parry", 1.0f, Random.Range(0.98f, 1.05f));
                    break;
                case HitResult.ShieldBlocked:
                    SpawnBurst(point, new Color(0.55f, 0.4f, 0.25f), 10, 3.5f, 0.06f);
                    PlayClip(point, "wood_hit", 0.9f, Random.Range(0.9f, 1.1f));
                    break;
                case HitResult.ShieldBroken:
                    SpawnBurst(point, new Color(0.45f, 0.3f, 0.18f), 28, 6f, 0.1f);
                    PlayClip(point, "wood_break", 1.0f, 1f);
                    break;
                case HitResult.KickHit:
                case HitResult.KickBreak:
                    SpawnBurst(point, new Color(0.85f, 0.8f, 0.7f), 8, 2.5f, 0.08f);
                    PlayClip(point, "kick", 0.9f, Random.Range(0.9f, 1.05f));
                    break;
                case HitResult.WorldBounce:
                    SpawnBurst(point, new Color(1f, 0.8f, 0.35f), 10, 4f, 0.04f);
                    PlayClip(point, "clang", 0.6f, Random.Range(0.8f, 0.95f));
                    break;
            }
        }

        public static void PlayWhoosh(Vector3 point, float pitch = 1f)
        {
            PlayClip(point, "whoosh", 0.45f, pitch * Random.Range(0.94f, 1.06f));
        }

        public static void PlayBowRelease(Vector3 point)
        {
            PlayClip(point, "bow", 0.55f, Random.Range(0.92f, 1.08f));
        }

        public static void PlayFootstep(Vector3 point, bool sprint)
        {
            PlayClip(point, "step", sprint ? 0.32f : 0.18f, Random.Range(0.85f, 1.15f));
        }

        public static void PlayWarhorn(Vector3 point)
        {
            PlayClip(point, "horn", 0.75f, Random.Range(0.96f, 1.04f));
        }

        static void SpawnBurst(Vector3 pos, Color col, int count, float speed, float size)
        {
            var go = new GameObject("FxBurst");
            go.transform.SetParent(Root);
            go.transform.position = pos;

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 0.4f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.42f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
            main.startColor = col;
            main.gravityModifier = 1.4f;
            main.stopAction = ParticleSystemStopAction.Destroy;

            var em = ps.emission;
            em.rateOverTime = 0;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.08f;

            var rend = go.GetComponent<ParticleSystemRenderer>();
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Sprites/Default");
            var mat = new Material(shader);
            mat.color = col;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            rend.sharedMaterial = mat;

            ps.Play();
            Object.Destroy(go, 1.2f);
        }

        static void PlayClip(Vector3 pos, string key, float vol, float pitch)
        {
            var clip = GetOrBuildClip(key);
            if (clip == null) return;
            var go = new GameObject("Sfx_" + key);
            go.transform.SetParent(Root);
            go.transform.position = pos;
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = vol;
            src.pitch = pitch;
            src.spatialBlend = 0.85f;
            src.minDistance = 2f;
            src.maxDistance = 30f;
            src.Play();
            Object.Destroy(go, clip.length / Mathf.Max(0.5f, pitch) + 0.1f);
        }

        static AudioClip GetOrBuildClip(string key)
        {
            // Once gercek kaydedilmis CC0 ses dosyalarini (Assets/Resources/SFX/) yukle!
            string[] realNames = key switch
            {
                "clang"      => new[] { "clang_real", "metal-small1", "metal-small2", "metal-small3" },
                "parry"      => new[] { "metal-ringing", "clang_real" },
                "whoosh"     => new[] { "swing", "swing2", "swing3" },
                "wood_hit"   => new[] { "wood-small", "door" },
                "wood_break" => new[] { "door", "wood-small" },
                "flesh"      => new[] { "armor-light", "chainmail1" },
                "flesh_crit" => new[] { "chainmail1", "armor-light" },
                "bow"        => new[] { "swing2", "swing3" },
                _            => null
            };
            if (realNames != null)
            {
                string pick = realNames[Random.Range(0, realNames.Length)];
                string cacheKey = "real_" + pick;
                if (!Clips.TryGetValue(cacheKey, out var rc) || rc == null)
                {
                    rc = Resources.Load<AudioClip>("SFX/" + pick);
                    if (rc != null) Clips[cacheKey] = rc;
                }
                if (rc != null) return rc;
            }

            if (Clips.TryGetValue(key, out var c) && c != null) return c;
            const int sr = 22050;
            float dur = key == "horn" ? 1.15f : key == "parry" ? 0.55f : key == "wood_break" ? 0.45f : key == "clang" ? 0.35f : key == "step" ? 0.11f : 0.22f;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            var rng = new System.Random(key.GetHashCode());

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)n;
                float env = Mathf.Exp(-t * (key == "parry" ? 5.5f : key == "clang" ? 9f : 14f));
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float s = 0f;

                switch (key)
                {
                    case "clang":
                        s = (Mathf.Sin(2 * Mathf.PI * 1180 * t) * 0.4f
                           + Mathf.Sin(2 * Mathf.PI * 1890 * t) * 0.35f
                           + Mathf.Sin(2 * Mathf.PI * 2940 * t) * 0.25f
                           + noise * 0.35f * Mathf.Exp(-t * 35f)) * env;
                        break;
                    case "parry":
                        s = (Mathf.Sin(2 * Mathf.PI * 1650 * t) * 0.45f
                           + Mathf.Sin(2 * Mathf.PI * 2480 * t) * 0.35f
                           + Mathf.Sin(2 * Mathf.PI * 3720 * t) * 0.2f
                           + noise * 0.25f * Mathf.Exp(-t * 30f)) * env;
                        break;
                    case "flesh":
                    case "flesh_crit":
                        float f0 = key == "flesh_crit" ? 210f : 150f;
                        s = (Mathf.Sin(2 * Mathf.PI * f0 * Mathf.Exp(-t * 6f) * t) * 0.6f + noise * 0.55f) * Mathf.Exp(-t * 16f);
                        break;
                    case "wood_hit":
                        s = (Mathf.Sin(2 * Mathf.PI * 280 * t) * 0.5f + Mathf.Sin(2 * Mathf.PI * 520 * t) * 0.3f + noise * 0.3f) * Mathf.Exp(-t * 18f);
                        break;
                    case "wood_break":
                        s = (Mathf.Sin(2 * Mathf.PI * 190 * t) * 0.4f + noise * (0.7f + 0.3f * Mathf.Sin(t * 90f))) * Mathf.Exp(-t * 7f);
                        break;
                    case "kick":
                        s = (Mathf.Sin(2 * Mathf.PI * 95 * Mathf.Exp(-t * 4f) * t) * 0.75f + noise * 0.3f) * Mathf.Exp(-t * 14f);
                        break;
                    case "whoosh":
                        float bell = Mathf.Sin(Mathf.PI * u);
                        s = noise * bell * 0.45f * (0.6f + 0.4f * Mathf.Sin(2 * Mathf.PI * 220 * t));
                        break;
                    case "bow":
                        s = (Mathf.Sin(2 * Mathf.PI * (340f - 180f * u) * t) * 0.45f + noise * 0.35f) * Mathf.Exp(-t * 16f);
                        break;
                    case "step":
                        s = (Mathf.Sin(2 * Mathf.PI * 85f * t) * 0.35f + noise * 0.45f) * Mathf.Exp(-t * 28f);
                        break;
                    case "horn":
                        float hEnv = Mathf.Sin(Mathf.Clamp01(u * 6f) * Mathf.PI * 0.5f) * Mathf.Exp(-Mathf.Max(0f, t - 0.5f) * 3.2f);
                        float f = 146.8f * (1f + 0.02f * Mathf.Sin(2 * Mathf.PI * 5f * t));
                        s = (Mathf.Sin(2 * Mathf.PI * f * t) * 0.5f
                           + Mathf.Sin(2 * Mathf.PI * f * 2f * t) * 0.3f
                           + Mathf.Sin(2 * Mathf.PI * f * 3f * t) * 0.18f) * hEnv;
                        break;
                }
                data[i] = Mathf.Clamp(s, -1f, 1f);
            }

            c = AudioClip.Create("Sfx_" + key, n, 1, sr, false);
            c.SetData(data, 0);
            Clips[key] = c;
            return c;
        }
    }
}
