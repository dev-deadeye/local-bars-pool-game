using Unity.Collections;
using Unity.Netcode;

namespace LocalBarsPool.Game
{
    /// <summary>
    /// Сетевой объект партии: его создаёт хост, по нему ходят все сообщения матча. Состояние матча — журнал действий
    /// у OnlineMatch; здесь только доставка: заявки гостя хосту, журнал от хоста гостю, прицел и чат.
    /// </summary>
    public sealed class OnlineTable : NetworkBehaviour
    {
        /// <summary>Когда истекает время хода, по серверным часам NGO (с); 0 — таймера нет или он на паузе.</summary>
        public readonly NetworkVariable<double> Deadline = new NetworkVariable<double>();

        public override void OnNetworkSpawn() => OnlineMatch.Current?.TableSpawned(this);

        public override void OnNetworkDespawn() => OnlineMatch.Current?.TableDespawned(this);

        /// <summary>Гость представляется: имя и сколько действий журнала у него уже есть (переподключение).</summary>
        [Rpc(SendTo.Server)]
        public void HelloRpc(FixedString64Bytes name, int known, RpcParams rpc = default) =>
            OnlineMatch.Current?.OnHello(rpc.Receive.SenderClientId, name.ToString(), known);

        /// <summary>Заявка гостя на действие (MatchAction в байтах); хост проверяет и вносит в журнал.</summary>
        [Rpc(SendTo.Server)]
        public void SubmitRpc(byte[] action, RpcParams rpc = default) =>
            OnlineMatch.Current?.OnSubmit(rpc.Receive.SenderClientId, action);

        /// <summary>Действие журнала под номером index от хоста.</summary>
        [Rpc(SendTo.SpecifiedInParams)]
        public void ActionRpc(int index, byte[] action, RpcParams rpc) => OnlineMatch.Current?.OnAction(index, action);

        /// <summary>Прицел того, чей ход, — сопернику, чтобы он видел кий; теряться может.</summary>
        [Rpc(SendTo.NotMe, Delivery = RpcDelivery.Unreliable)]
        public void AimRpc(AimPacket aim) => OnlineMatch.Current?.OnAim(aim);

        [Rpc(SendTo.NotMe)]
        public void ChatRpc(FixedString512Bytes text, RpcParams rpc = default) =>
            OnlineMatch.Current?.OnChat(rpc.Receive.SenderClientId, text.ToString());
    }

    /// <summary>Что делает игрок, чей ход: целится кием или водит битком в руке.</summary>
    public struct AimPacket : INetworkSerializeByMemcpy
    {
        public const byte Aiming = 1, Placing = 2;

        public int Sequence;
        public byte Kind;
        public sbyte CueBall;
        public float Heading, Elevation, Side, Height, Pull;
        /// <summary>Placing — где сейчас биток.</summary>
        public float X, Y;
    }
}
