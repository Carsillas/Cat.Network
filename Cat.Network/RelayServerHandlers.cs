namespace Cat.Network;

/// <summary>Callbacks supplied when constructing a relay server.</summary>
public readonly struct RelayServerHandlers {
	public Action<NetworkProfile, NetworkObject>? MessageReceived { get; init; }
	public Action<Exception>? EventHandlerException { get; init; }
}
