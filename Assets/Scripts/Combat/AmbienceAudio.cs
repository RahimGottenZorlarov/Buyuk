using UnityEngine;

namespace Duello
{
    /// Arka planda hafif dogal ruzgar / orman atmosfer sesi (prosedurel, sifir dosya boyutu).
    public class AmbienceAudio : MonoBehaviour
    {
        void Start()
        {
            const int sr = 22050;
            int n = sr * 6;
            var data = new float[n];
            var rng = new System.Random(777);
            float lp1 = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float raw = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Yumusak alcak geciren filtre -> dogal ruzgar ugultusu
                lp1 += (raw - lp1) * 0.035f;
                lp2 += (lp1 - lp2) * 0.035f;
                float gust = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * t / 6f);
                data[i] = Mathf.Clamp(lp2 * 2.4f * gust, -0.5f, 0.5f);
            }
            var clip = AudioClip.Create("WindAmbience", n, 1, sr, false);
            clip.SetData(data, 0);

            var src = gameObject.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = true;
            src.volume = 0.22f;
            src.spatialBlend = 0f;
            src.Play();
        }
    }
}
