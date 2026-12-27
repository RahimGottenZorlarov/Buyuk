# Duello — Orta Çağ Online 1v1 & Ordu Savaşı

Bannerlord tarzı yönlü yakın dövüş, 1. ve 3. şahıs kamera geçişi, 10v10 AI ordular, avlanma/haydut ekonomisi ve online 1v1 destekli Unity 6 (URP) oyunu.

## Gereksinimler (Geliştirme İçin)
- **Unity 6 LTS:** `6000.3.31f1` (Unity Hub üzerinden)
- **Visual Studio 2022** (*Game development with Unity* iş yükü ile)

## Projeyi Kurma ve Çalıştırma
1. Repoyu klonla:
   ```bash
   git clone https://github.com/RahimGottenZorlarov/Buyuk.git
   ```
2. **Unity Hub**'ı aç → **Add → Add project from disk** → `Duello` klasörünü seç.
3. Proje açıldığında üst menüden:
   - Sahneyi/haritayı baştan üretmek istersen: **Duello → 1. Tam Kurulum (Harita + Prefab + Sahne)**
   - Windows `.exe` build almak için: **Duello → 3. Windows Build Al (`Builds/Duello.exe`)**
4. Doğrudan `Assets/Scenes/DuelloArena.unity` sahnesini açıp **Play** ile test edebilirsin.

## Kontroller
| Tuş | İşlev |
|---|---|
| `W A S D` / `Shift` / `Space` / `C` | Hareket / Koşma / Zıplama / Eğilme |
| `Fare Yönü + Sol Tık` | 4 yönlü saldırı (basılı tut → bırak) |
| `Fare Yönü + Sağ Tık` | Yönlü blok / kalkan / Parry |
| `Q` / `E` | Feint (iptal) / Tekme (blok kırıcı) |
| `1 – 4` | Silah seçimi (Kılıç, Topuz, Balta, Katana) |
| `5 / 6 / 7` | Altınla asker satın alma (Şövalye 40G / Okçu 50G / Baltacı 75G) |
| `R` | Lider savaşı başlatma onayı (iki lider de basınca savaş başlar) |
| `F1 / F2 / F3` | Ordu emirleri: Beni Takip Et / Hücum / Pozisyonu Koru |
| `V` | 1. Şahıs (POV) ↔ 3. Şahıs (TPS) kamera geçişi |
| `ESC` | Ayarlar (Fare hassasiyeti, Ses, Grafik) & Menü |

## Online Oynama
- **Radmin VPN / LAN / Doğrudan IP:** Host *IP HOST AÇ* der, arkadaşın IP'yi girip *IP KATIL* der.
- **Port Açmadan Davet Kodu (Unity Relay):** Unity'de *Edit → Project Settings → Services* üzerinden ücretsiz Unity Cloud projesi bağlayıp yeni build al.
