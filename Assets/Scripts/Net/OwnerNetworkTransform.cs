using Unity.Netcode.Components;
using UnityEngine;

namespace Duello
{
    /// Hareketi sahibi (owner) yazar; server sadece dagitir. 1v1 arkadas oyunu icin yeterli ve gecikmesiz hissettirir.
    [DisallowMultipleComponent]
    public class OwnerNetworkTransform : NetworkTransform
    {
        protected override bool OnIsServerAuthoritative() => false;
    }
}
