using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace Duello
{
    /// Online baglanti yoneticisi:
    /// 1) Unity Services Multiplayer (Relay + Davet Kodu) — port acmadan online 1v1
    /// 2) Dogrudan IP / Localhost (UnityTransport) — Unity Cloud baglamadan da aninda test ve LAN/VPN oyunu
    public class NetworkBootstrap : MonoBehaviour
    {
        public static NetworkBootstrap Instance { get; private set; }

        public string JoinCode { get; private set; } = "";
        public string StatusText { get; private set; } = "Hazir";
        public bool IsBusy { get; private set; }
        public bool IsConnected => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

        ISession _session;
        bool _ugsReady;

        void Awake()
        {
            Instance = this;
        }

        async Task<bool> EnsureUgsAsync()
        {
            if (_ugsReady) return true;
            try
            {
                StatusText = "Unity servislerine baglaniliyor...";
                await UnityServices.InitializeAsync();
                if (!AuthenticationService.Instance.IsSignedIn)
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();
                _ugsReady = true;
                return true;
            }
            catch (Exception e)
            {
                StatusText = "Relay hazir degil (Project Settings > Services bagla) veya Dogrudan IP kullan.\n" + e.Message;
                Debug.LogWarning("[Duello] UGS init failed: " + e.Message);
                return false;
            }
        }

        public async void HostWithCode()
        {
            if (IsBusy) return;
            IsBusy = true;
            JoinCode = "";
            try
            {
                if (!await EnsureUgsAsync()) return;
                StatusText = "Oda olusturuluyor...";
                var opts = new SessionOptions { MaxPlayers = 2 }.WithRelayNetwork();
                _session = await MultiplayerService.Instance.CreateSessionAsync(opts);
                JoinCode = _session.Code ?? "";
                StatusText = "Oda hazir! Davet Kodu: " + JoinCode;
                if (!NetworkManager.Singleton.IsListening)
                    NetworkManager.Singleton.StartHost();
            }
            catch (Exception e)
            {
                StatusText = "Oda kurulamadi: " + e.Message;
                Debug.LogWarning("[Duello] HostWithCode error: " + e);
            }
            finally { IsBusy = false; }
        }

        public async void JoinWithCode(string code)
        {
            if (IsBusy || string.IsNullOrWhiteSpace(code)) return;
            IsBusy = true;
            code = code.Trim().ToUpperInvariant();
            try
            {
                if (!await EnsureUgsAsync()) return;
                StatusText = "Odaya baglaniliyor: " + code;
                _session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
                JoinCode = code;
                StatusText = "Baglandi!";
                if (!NetworkManager.Singleton.IsListening)
                    NetworkManager.Singleton.StartClient();
            }
            catch (Exception e)
            {
                StatusText = "Katilamadi: " + e.Message;
                Debug.LogWarning("[Duello] JoinWithCode error: " + e);
            }
            finally { IsBusy = false; }
        }

        public void HostDirectIp(ushort port = 7777, bool practice = false)
        {
            if (IsBusy) return;
            var nm = NetworkManager.Singleton;
            var utp = nm.GetComponent<UnityTransport>();
            if (utp != null) utp.SetConnectionData("0.0.0.0", port);
            JoinCode = "";
            if (nm.StartHost())
            {
                StatusText = practice ? "Antrenman modu basladi" : $"Dogrudan IP Host acildi (Port {port})";
                if (practice && GameManager.Instance != null)
                    GameManager.Instance.StartPractice();
            }
            else
            {
                StatusText = "Host baslatilamadi (port mesgul olabilir).";
            }
        }

        public void JoinDirectIp(string ip, ushort port = 7777)
        {
            if (IsBusy) return;
            if (string.IsNullOrWhiteSpace(ip)) ip = "127.0.0.1";
            var nm = NetworkManager.Singleton;
            var utp = nm.GetComponent<UnityTransport>();
            if (utp != null) utp.SetConnectionData(ip.Trim(), port);
            JoinCode = "";
            StatusText = $"Baglaniliyor: {ip}:{port}...";
            nm.StartClient();
        }

        public async void Disconnect()
        {
            if (_session != null)
            {
                try { await _session.LeaveAsync(); } catch { }
                _session = null;
            }
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                NetworkManager.Singleton.Shutdown();
            JoinCode = "";
            StatusText = "Baglanti kesildi.";
        }

        void OnApplicationQuit()
        {
            if (_session != null) { try { _session.LeaveAsync(); } catch { } }
        }
    }
}
