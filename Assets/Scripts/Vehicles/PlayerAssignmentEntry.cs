using System;
using Unity.Netcode;

namespace DriverTimes2.Vehicles
{
    /// <summary>
    /// Network-serializable assignment entry. NGO NetworkList requires a value
    /// type that implements INetworkSerializable and IEquatable.
    /// </summary>
    public struct PlayerAssignmentEntry : INetworkSerializable, IEquatable<PlayerAssignmentEntry>
    {
        public ulong ClientId;
        public CarTeam Team;
        public SharedCarRole Role;

        public PlayerAssignmentEntry(ulong clientId, CarTeam team, SharedCarRole role)
        {
            ClientId = clientId;
            Team = team;
            Role = role;
        }

        public bool IsAssigned => Team != CarTeam.None && Role != SharedCarRole.None;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref ClientId);
            serializer.SerializeValue(ref Team);
            serializer.SerializeValue(ref Role);
        }

        public bool Equals(PlayerAssignmentEntry other)
        {
            return ClientId == other.ClientId && Team == other.Team && Role == other.Role;
        }

        public override bool Equals(object obj)
        {
            return obj is PlayerAssignmentEntry other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = ClientId.GetHashCode();
                hash = (hash * 397) ^ (int)Team;
                hash = (hash * 397) ^ (int)Role;
                return hash;
            }
        }

        public override string ToString()
        {
            return $"Client {ClientId}: {Team} {Role}";
        }
    }
}
