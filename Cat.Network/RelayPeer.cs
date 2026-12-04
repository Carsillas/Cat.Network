namespace Cat.Network;

public abstract partial class RelayPeer {
	protected TypeCatalogue TypeCatalogue { get; }
	protected BufferWriter MessageWriter { get; } = new();

	private protected RelayPeer(TypeCatalogue typeCatalogue) {
		ArgumentNullException.ThrowIfNull(typeCatalogue);
		TypeCatalogue = typeCatalogue.Clone();
	}

	internal abstract bool Owns(NetworkEntity entity);

	private protected static void ReportHandlerException(Action<Exception>? handler, Exception exception) {
		try {
			handler?.Invoke(exception);
		} catch (Exception) {
			// A consumer's exception handler must not interrupt relay processing.
		}
	}

	protected void ProcessMessage(IRelayTransport sender, ReadOnlySpan<byte> message) {
		if (RelayHandshake.IsPing(message)) {
			sender.Send(RelayHandshake.Pong);
			return;
		}

		if (RelayHandshake.IsPong(message)) {
			return;
		}

		if (!message.TryConsumePacketChannel(out NetworkMessageChannel channel)) {
			return;
		}

		switch (channel) {
			case NetworkMessageChannel.Application:
				OnApplicationMessage(sender, message);
				break;
			case NetworkMessageChannel.EntityMessage:
				ProcessEntityMessage(sender, message);
				break;
			case NetworkMessageChannel.ProfileMessage:
				ProcessProfileMessage(sender, message);
				break;
			case NetworkMessageChannel.ServerMessage:
				ProcessServerMessage(sender, message);
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(channel), channel, null);
		}
	}

	protected virtual void OnApplicationMessage(IRelayTransport sender, ReadOnlySpan<byte> message) {
	}

	private protected virtual void ProcessServerMessage(IRelayTransport sender, ReadOnlySpan<byte> message) {
	}

	protected static bool HasDirtyState(NetworkObject target) {
		return ((INetworkObject)target).PropertyStates.Any(static state => state != NetworkPropertyState.Unchanged);
	}

	protected void ClearDirtyState(NetworkObject target) {
		if (!TypeCatalogue.TryFindSerializer(target.GetType(), out INetworkObjectSerializer? serializer)) {
			return;
		}

		serializer.ClearDirtyState(target, new SerializationContext(TypeCatalogue));
	}
}
