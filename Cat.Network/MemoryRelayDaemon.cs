using System.Diagnostics.CodeAnalysis;

namespace Cat.Network;

public sealed class MemoryRelayDaemon : IDaemon {
	private readonly List<PendingConnection> _pendingConnections = [];
	private readonly Queue<AcceptedConnection> _acceptedConnections = [];
	private readonly Dictionary<IRelayTransport, PendingConnection> _pendingConnectionsByTransport = [];
	private Func<NetworkProfile> ProfileFactory { get; }

	public MemoryRelayDaemon(Func<NetworkProfile> profileFactory) {
		ProfileFactory = profileFactory ?? throw new ArgumentNullException(nameof(profileFactory));
	}

	public MemoryRelayTransport Connect() {
		var clientTransport = new MemoryRelayTransport();
		var serverTransport = new MemoryRelayTransport();
		clientTransport.Remote = serverTransport;
		serverTransport.Remote = clientTransport;
		var connection = new PendingConnection(serverTransport);
		serverTransport.MessageReceived += OnPendingConnectionMessageReceived;
		_pendingConnections.Add(connection);
		_pendingConnectionsByTransport.Add(serverTransport, connection);

		return clientTransport;
	}

	public void Tick() {
		for (int i = _pendingConnections.Count - 1; i >= 0; i--) {
			PendingConnection connection = _pendingConnections[i];

			if (!connection.PingSent) {
				connection.Transport.Send(RelayHandshake.Ping);
				connection.PingSent = true;
			}

			connection.Transport.PumpMessages();

			if (connection.Accepted) {
				_pendingConnections.RemoveAt(i);
				connection.Transport.MessageReceived -= OnPendingConnectionMessageReceived;
				_pendingConnectionsByTransport.Remove(connection.Transport);
				_acceptedConnections.Enqueue(new AcceptedConnection(connection.Transport, ProfileFactory()));
			}
		}
	}

	public bool TryAcceptConnection([NotNullWhen(true)] out IRelayTransport? transport, [NotNullWhen(true)] out NetworkProfile? profile) {
		if (_acceptedConnections.TryDequeue(out AcceptedConnection? connection)) {
			transport = connection.Transport;
			profile = connection.Profile;
			return true;
		}

		transport = null;
		profile = null;
		return false;
	}

	private void OnPendingConnectionMessageReceived(IRelayTransport sender, ReadOnlySpan<byte> message) {
		if (!_pendingConnectionsByTransport.TryGetValue(sender, out PendingConnection? connection)) {
			return;
		}

		if (RelayHandshake.IsPong(message)) {
			connection.Accepted = true;
		}
	}

	private sealed class PendingConnection(IRelayTransport transport) {
		public IRelayTransport Transport { get; } = transport;
		public bool PingSent { get; set; }
		public bool Accepted { get; set; }
	}

	private sealed class AcceptedConnection(IRelayTransport transport, NetworkProfile profile) {
		public IRelayTransport Transport { get; } = transport;
		public NetworkProfile Profile { get; } = profile;
	}
}
