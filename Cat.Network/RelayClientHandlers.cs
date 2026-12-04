namespace Cat.Network;

/// <summary>Callbacks supplied when constructing a relay client.</summary>
public readonly struct RelayClientHandlers {
	public Action<NetworkEntity>? EntityObserved { get; init; }
	public Action<NetworkEntity>? EntityUnobserved { get; init; }
	public Action<NetworkEntity>? EntityOwnershipGained { get; init; }
	public Action<NetworkEntity>? EntityOwnershipLost { get; init; }
	public Action<NetworkProfile>? ProfileJoined { get; init; }
	public Action<NetworkProfile>? ProfileLeft { get; init; }
	public Action<Exception>? EventHandlerException { get; init; }
}
