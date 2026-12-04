using Cat.Network.Test.Entities;

namespace Cat.Network.Test;

public sealed partial class SerializerRuntimeTests {
	[TestCase(MemberIdentificationMode.Index)]
	[TestCase(MemberIdentificationMode.Name)]
	public void ForwardBatchedListUpdates_AppliesEachChildDeltaOnce(MemberIdentificationMode identification) {
		TypeCatalogue catalogue = RegisterCollectionBatchTypes();
		BatchedCollectionEntityState source = new(), intermediary = new(), observer = new(), secondObserver = new();
		source.ListChildren.Add(new ValueCollectionState());
		source.ListChildren.Add(new ValueCollectionState());
		InitializeCollectionBatch(source, catalogue, intermediary, observer, secondObserver);
		ValueCollectionState observedChild = observer.ListChildren[0];

		foreach (int value in new[] { 1, 2 }) {
			// Equal-valued siblings must still be treated as distinct object instances.
			foreach (ValueCollectionState child in source.ListChildren) {
				child.Values.Add(value);
			}
			SendCollectionBatch(source, intermediary, catalogue, identification);
		}

		byte[] forwarded = Serialize(intermediary, catalogue, identification, MemberSelectionMode.Dirty);
		Assert.That(Serialize(intermediary, catalogue, identification, MemberSelectionMode.Dirty), Is.EqualTo(forwarded));
		Deserialize(observer, catalogue, forwarded);
		Deserialize(secondObserver, catalogue, forwarded);

		Assert.Multiple(() => {
			Assert.That(observer.ListChildren[0], Is.SameAs(observedChild));
			foreach (BatchedCollectionEntityState target in new[] { intermediary, observer, secondObserver }) {
				Assert.That(target.ListChildren.Count, Is.EqualTo(2));
				foreach (ValueCollectionState child in target.ListChildren) {
					Assert.That(child.Values, Is.EqualTo(new[] { 1, 2 }));
				}
			}
		});

		ClearCollectionBatchState(intermediary, catalogue);
		source.ListChildren[0].Values.Add(3);
		SendCollectionBatch(source, intermediary, catalogue, identification);
		Deserialize(observer, catalogue, Serialize(intermediary, catalogue, identification, MemberSelectionMode.Dirty));
		Assert.That(observer.ListChildren[0].Values, Is.EqualTo(new[] { 1, 2, 3 }));
	}

	[Test]
	public void ForwardBatchedListUpdates_AppliesEachChildDeltaOnceThroughPeers() {
		TypeCatalogue catalogue = RegisterCollectionBatchTypes();
		MemoryRelayDaemon daemon = new(() => new RelayProfileState());
		TestEntityStorage storage = new();
		RelayServer server = new(daemon, catalogue, storage, default);
		RelayClient owner = new(catalogue, default), observer = new(catalogue, default), secondObserver = new(catalogue, default);
		owner.Connect(daemon.Connect());
		observer.Connect(daemon.Connect());
		secondObserver.Connect(daemon.Connect());
		Pump(server, owner, observer, secondObserver);

		BatchedCollectionEntityState source = new();
		source.ListChildren.Add(new ValueCollectionState());
		source.ListChildren.Add(new ValueCollectionState());
		owner.Spawn(source);
		Pump(server, owner, observer, secondObserver);

		Assert.That(storage.TryGetEntity(source.Id, out NetworkEntity? storedEntity), Is.True);
		Assert.That(observer.TryGetEntity(source.Id, out NetworkEntity? observedEntity), Is.True);
		Assert.That(secondObserver.TryGetEntity(source.Id, out NetworkEntity? secondObservedEntity), Is.True);
		BatchedCollectionEntityState intermediary = (BatchedCollectionEntityState)storedEntity!;
		BatchedCollectionEntityState firstProxy = (BatchedCollectionEntityState)observedEntity!;
		BatchedCollectionEntityState secondProxy = (BatchedCollectionEntityState)secondObservedEntity!;
		ValueCollectionState firstObservedChild = firstProxy.ListChildren[0];
		ValueCollectionState secondObservedChild = secondProxy.ListChildren[0];

		foreach (int value in new[] { 1, 2 }) {
			// Equal-valued siblings must still be treated as distinct object instances.
			foreach (ValueCollectionState child in source.ListChildren) {
				child.Values.Add(value);
			}
			owner.Tick();
		}
		// The server receives both owner packets in one pump before forwarding either.
		server.Tick();
		observer.Tick();
		secondObserver.Tick();

		Assert.Multiple(() => {
			Assert.That(firstProxy.ListChildren[0], Is.SameAs(firstObservedChild));
			Assert.That(secondProxy.ListChildren[0], Is.SameAs(secondObservedChild));
			foreach ((string peer, BatchedCollectionEntityState target) in new[] {
				("owner", source), ("server", intermediary), ("observer", firstProxy), ("second observer", secondProxy)
			}) {
				Assert.That(target.ListChildren.Count, Is.EqualTo(2), peer);
				for (int index = 0; index < target.ListChildren.Count; index++) {
					Assert.That(target.ListChildren[index].Values.ToArray(), Is.EqualTo(new[] { 1, 2 }), $"{peer}, child {index}");
				}
			}

			source.ListChildren[0].Values.Add(3);
			Pump(server, owner, observer, secondObserver);
			Assert.That(firstObservedChild.Values.ToArray(), Is.EqualTo(new[] { 1, 2, 3 }), "observer after the next tick");
			Assert.That(secondObservedChild.Values.ToArray(), Is.EqualTo(new[] { 1, 2, 3 }), "second observer after the next tick");
		});
	}

	[TestCase(MemberIdentificationMode.Index)]
	[TestCase(MemberIdentificationMode.Name)]
	public void ForwardBatchedDictionaryUpdates_AppliesEachChildDeltaOnce(MemberIdentificationMode identification) {
		TypeCatalogue catalogue = RegisterCollectionBatchTypes();
		BatchedCollectionEntityState source = new(), intermediary = new(), observer = new(), secondObserver = new();
		source.DictionaryChildren.Add(1, new ValueCollectionState());
		source.DictionaryChildren.Add(2, new ValueCollectionState());
		InitializeCollectionBatch(source, catalogue, intermediary, observer, secondObserver);
		ValueCollectionState observedChild = observer.DictionaryChildren[1];

		foreach (int value in new[] { 1, 2 }) {
			foreach (ValueCollectionState child in source.DictionaryChildren.Values) {
				child.Values.Add(value);
			}
			SendCollectionBatch(source, intermediary, catalogue, identification);
		}

		byte[] forwarded = Serialize(intermediary, catalogue, identification, MemberSelectionMode.Dirty);
		Assert.That(Serialize(intermediary, catalogue, identification, MemberSelectionMode.Dirty), Is.EqualTo(forwarded));
		Deserialize(observer, catalogue, forwarded);
		Deserialize(secondObserver, catalogue, forwarded);

		Assert.Multiple(() => {
			Assert.That(observer.DictionaryChildren[1], Is.SameAs(observedChild));
			foreach (BatchedCollectionEntityState target in new[] { intermediary, observer, secondObserver }) {
				Assert.That(target.DictionaryChildren.Keys, Is.EquivalentTo(new[] { 1, 2 }));
				foreach (ValueCollectionState child in target.DictionaryChildren.Values) {
					Assert.That(child.Values, Is.EqualTo(new[] { 1, 2 }));
				}
			}
		});

		ClearCollectionBatchState(intermediary, catalogue);
		source.DictionaryChildren[1].Values.Add(3);
		SendCollectionBatch(source, intermediary, catalogue, identification);
		Deserialize(observer, catalogue, Serialize(intermediary, catalogue, identification, MemberSelectionMode.Dirty));
		Assert.That(observer.DictionaryChildren[1].Values, Is.EqualTo(new[] { 1, 2, 3 }));
	}

	[Test]
	public void ForwardBatchedListUpdates_PreservesInsertionAndRemovalBetweenUpdates() {
		TypeCatalogue catalogue = RegisterCollectionBatchTypes();
		BatchedCollectionEntityState source = new(), intermediary = new(), observer = new();
		source.ListChildren.Add(CollectionBatchChild(10));
		source.ListChildren.Add(CollectionBatchChild(20));
		InitializeCollectionBatch(source, catalogue, intermediary, observer);
		List<string> operations = [];
		observer.ListChildren.ItemAdded += (_, index) => operations.Add($"Add:{index}");
		observer.ListChildren.ItemRemoved += (_, index) => operations.Add($"Remove:{index}");

		source.ListChildren[0].Values.Add(1);
		SendCollectionBatch(source, intermediary, catalogue);
		source.ListChildren.Insert(0, CollectionBatchChild(30));
		SendCollectionBatch(source, intermediary, catalogue);
		source.ListChildren[1].Values.Add(2);
		SendCollectionBatch(source, intermediary, catalogue);
		source.ListChildren.RemoveAt(0);
		SendCollectionBatch(source, intermediary, catalogue);
		source.ListChildren[0].Values.Add(3);
		SendCollectionBatch(source, intermediary, catalogue);

		Deserialize(observer, catalogue, Serialize(intermediary, catalogue, memberSelectionMode: MemberSelectionMode.Dirty));

		Assert.Multiple(() => {
			Assert.That(operations, Is.EqualTo(new[] { "Add:0", "Remove:0" }));
			Assert.That(observer.ListChildren.Count, Is.EqualTo(2));
			Assert.That(observer.ListChildren[0].Values, Is.EqualTo(new[] { 10, 1, 2, 3 }));
			Assert.That(observer.ListChildren[1].Values, Is.EqualTo(new[] { 20 }));
		});
	}

	[Test]
	public void ForwardBatchedListUpdates_DoesNotRepeatAnUpdatedChildAtItsShiftedFinalIndex() {
		TypeCatalogue catalogue = RegisterCollectionBatchTypes();
		BatchedCollectionEntityState source = new(), intermediary = new(), observer = new();
		source.ListChildren.Add(new ValueCollectionState());
		InitializeCollectionBatch(source, catalogue, intermediary, observer);
		List<string> observedOperations = [];
		observer.ListChildren[0].Values.ItemAdded += (_, index) => observedOperations.Add($"ChildAdd:{index}");
		observer.ListChildren.ItemAdded += (_, index) => observedOperations.Add($"OuterInsert:{index}");

		foreach (int value in new[] { 1, 2 }) {
			source.ListChildren[0].Values.Add(value);
			SendCollectionBatch(source, intermediary, catalogue);
		}
		intermediary.ListChildren.Insert(0, new ValueCollectionState());

		Deserialize(observer, catalogue, Serialize(intermediary, catalogue, memberSelectionMode: MemberSelectionMode.Dirty));

		Assert.Multiple(() => {
			Assert.That(observedOperations, Is.EqualTo(new[] { "OuterInsert:0", "ChildAdd:0", "ChildAdd:1" }));
			Assert.That(observer.ListChildren.Count, Is.EqualTo(2));
			Assert.That(observer.ListChildren[0].Values, Is.Empty);
			Assert.That(observer.ListChildren[1].Values, Is.EqualTo(new[] { 1, 2 }));
		});
	}

	[TestCase(false)]
	[TestCase(true)]
	public void ForwardBatchedListUpdates_SkipsFullChildAfterIndexShift(bool replace) {
		TypeCatalogue catalogue = RegisterCollectionBatchTypes();
		BatchedCollectionEntityState source = new(), observer = new();
		source.ListChildren.Add(CollectionBatchChild(10));
		InitializeCollectionBatch(source, catalogue, observer);

		ValueCollectionState child = CollectionBatchChild(20);
		if (replace) {
			source.ListChildren[0] = child;
		} else {
			source.ListChildren.Add(child);
		}
		child.Values.Add(21);
		source.ListChildren.Insert(0, CollectionBatchChild(30));
		child.Values.Add(22);

		Deserialize(observer, catalogue, Serialize(source, catalogue, memberSelectionMode: MemberSelectionMode.Dirty));

		int childIndex = replace ? 1 : 2;
		Assert.That(observer.ListChildren[childIndex].Values, Is.EqualTo(new[] { 20, 21, 22 }));
		Assert.That(observer.ListChildren.Select(item => item.Values.ToArray()),
			Is.EqualTo(source.ListChildren.Select(item => item.Values.ToArray())));
	}

	[TestCase(false)]
	[TestCase(true)]
	public void ForwardBatchedListUpdates_DropsUpdatesForRemovedChildren(bool clear) {
		TypeCatalogue catalogue = RegisterCollectionBatchTypes();
		BatchedCollectionEntityState source = new(), intermediary = new(), observer = new();
		source.ListChildren.Add(CollectionBatchChild(10));
		source.ListChildren.Add(CollectionBatchChild(20));
		InitializeCollectionBatch(source, catalogue, intermediary, observer);

		ValueCollectionState removedChild = observer.ListChildren[0];
		ValueCollectionState survivingChild = observer.ListChildren[1];
		int removedChildUpdates = 0;
		removedChild.Values.ItemAdded += (_, _) => removedChildUpdates++;
		source.ListChildren[0].Values.Add(11);
		source.ListChildren[1].Values.Add(21);
		SendCollectionBatch(source, intermediary, catalogue);

		if (clear) {
			source.ListChildren.Clear();
			source.ListChildren.Add(CollectionBatchChild(30));
		} else {
			source.ListChildren.RemoveAt(0);
		}
		SendCollectionBatch(source, intermediary, catalogue);
		Deserialize(observer, catalogue, Serialize(intermediary, catalogue, memberSelectionMode: MemberSelectionMode.Dirty));

		Assert.That(removedChildUpdates, Is.Zero);
		Assert.That(removedChild.Values, Is.EqualTo(new[] { 10 }));
		Assert.That(observer.ListChildren, Has.Count.EqualTo(1));
		if (clear) {
			Assert.That(survivingChild.Values, Is.EqualTo(new[] { 20 }));
			Assert.That(observer.ListChildren[0].Values, Is.EqualTo(new[] { 30 }));
		} else {
			Assert.That(observer.ListChildren[0], Is.SameAs(survivingChild));
			Assert.That(survivingChild.Values, Is.EqualTo(new[] { 20, 21 }));
		}
	}

	[Test]
	public void ForwardBatchedListUpdates_ReinsertsTheSameDirtyChildInFull() {
		TypeCatalogue catalogue = RegisterCollectionBatchTypes();
		BatchedCollectionEntityState source = new(), observer = new();
		ValueCollectionState child = CollectionBatchChild(10);
		source.ListChildren.Add(child);
		source.ListChildren.Add(CollectionBatchChild(20));
		InitializeCollectionBatch(source, catalogue, observer);
		ValueCollectionState originalObserverChild = observer.ListChildren[0];

		child.Values.Add(11);
		source.ListChildren.RemoveAt(0);
		source.ListChildren.Insert(1, child);
		child.Values.Add(12);

		Deserialize(observer, catalogue, Serialize(source, catalogue, memberSelectionMode: MemberSelectionMode.Dirty));

		Assert.That(originalObserverChild.Values, Is.EqualTo(new[] { 10 }));
		Assert.That(observer.ListChildren[0].Values, Is.EqualTo(new[] { 20 }));
		Assert.That(observer.ListChildren[1].Values, Is.EqualTo(new[] { 10, 11, 12 }));
	}

	[Test]
	public void ForwardBatchedListUpdates_NestedListsOfSameTypeRetainOuterFullWriteCoverage() {
		TypeCatalogue catalogue = RegisterTypes(typeof(RecursiveCollectionBatchState));
		RecursiveCollectionBatchState source = new(), observer = new();
		RecursiveCollectionBatchState existingChild = new();
		source.Children.Add(existingChild);
		Deserialize(observer, catalogue, Serialize(source, catalogue));
		ClearCollectionBatchState(source, catalogue);
		RecursiveCollectionBatchState existingObserverChild = observer.Children[0];

		RecursiveCollectionBatchState newSibling = new();
		source.Children.Add(newSibling);
		newSibling.Values.Add(10);

		// When the outer list sends this child's delta, it still holds full-write coverage for newSibling.
		RecursiveCollectionBatchState newGrandchild = new();
		existingChild.Children.Add(newGrandchild);
		newGrandchild.Values.Add(20);

		Deserialize(observer, catalogue, Serialize(source, catalogue, memberSelectionMode: MemberSelectionMode.Dirty));

		Assert.That(observer.Children[0], Is.SameAs(existingObserverChild));
		Assert.That(observer.Children[0].Children, Has.Count.EqualTo(1));
		Assert.That(observer.Children[0].Children[0].Values, Is.EqualTo(new[] { 20 }));
		Assert.That(observer.Children[1].Values, Is.EqualTo(new[] { 10 }));
	}

	[Test]
	public void ForwardBatchedDictionaryUpdates_PreservesKeyMovementAndReuse() {
		TypeCatalogue catalogue = RegisterCollectionBatchTypes();
		BatchedCollectionEntityState source = new(), intermediary = new(), observer = new();
		ValueCollectionState movedChild = CollectionBatchChild(10);
		source.DictionaryChildren.Add(1, movedChild);
		InitializeCollectionBatch(source, catalogue, intermediary, observer);
		ValueCollectionState removedObserverChild = observer.DictionaryChildren[1];
		List<string> operations = [];
		observer.DictionaryChildren.ItemAdded += (_, key) => operations.Add($"Add:{key}");
		observer.DictionaryChildren.ItemRemoved += (_, key) => operations.Add($"Remove:{key}");

		movedChild.Values.Add(1);
		SendCollectionBatch(source, intermediary, catalogue);
		source.DictionaryChildren.Remove(1);
		source.DictionaryChildren.Add(3, movedChild);
		SendCollectionBatch(source, intermediary, catalogue);
		source.DictionaryChildren.Add(1, CollectionBatchChild(10, 1));
		SendCollectionBatch(source, intermediary, catalogue);
		foreach (int value in new[] { 2, 3 }) {
			movedChild.Values.Add(value);
			source.DictionaryChildren[1].Values.Add(value + 2);
			SendCollectionBatch(source, intermediary, catalogue);
		}

		Deserialize(observer, catalogue, Serialize(intermediary, catalogue, memberSelectionMode: MemberSelectionMode.Dirty));

		Assert.Multiple(() => {
			Assert.That(operations, Is.EqualTo(new[] { "Remove:1", "Add:3", "Add:1" }));
			Assert.That(removedObserverChild.Values, Is.EqualTo(new[] { 10 }));
			Assert.That(observer.DictionaryChildren.Keys, Is.EquivalentTo(new[] { 1, 3 }));
			Assert.That(observer.DictionaryChildren[3].Values, Is.EqualTo(new[] { 10, 1, 2, 3 }));
			Assert.That(observer.DictionaryChildren[1].Values, Is.EqualTo(new[] { 10, 1, 4, 5 }));
		});
	}

	[TestCase(false)]
	[TestCase(true)]
	public void ForwardBatchedDictionaryUpdates_DropsUpdatesForRemovedValues(bool clear) {
		TypeCatalogue catalogue = RegisterCollectionBatchTypes();
		BatchedCollectionEntityState source = new(), intermediary = new(), observer = new();
		source.DictionaryChildren.Add(1, CollectionBatchChild(10));
		source.DictionaryChildren.Add(2, CollectionBatchChild(20));
		InitializeCollectionBatch(source, catalogue, intermediary, observer);

		ValueCollectionState removedChild = observer.DictionaryChildren[1];
		ValueCollectionState survivingChild = observer.DictionaryChildren[2];
		List<string> operations = [];
		removedChild.Values.ItemAdded += (_, _) => operations.Add("RemovedChildAdd");
		survivingChild.Values.ItemAdded += (_, _) => operations.Add("SurvivingChildAdd");
		observer.DictionaryChildren.ItemRemoved += (_, key) => operations.Add($"Remove:{key}");
		source.DictionaryChildren[1].Values.Add(11);
		source.DictionaryChildren[2].Values.Add(21);
		SendCollectionBatch(source, intermediary, catalogue);

		if (clear) {
			source.DictionaryChildren.Clear();
			source.DictionaryChildren.Add(1, CollectionBatchChild(30));
		} else {
			source.DictionaryChildren.Remove(1);
		}
		SendCollectionBatch(source, intermediary, catalogue);
		Deserialize(observer, catalogue, Serialize(intermediary, catalogue, memberSelectionMode: MemberSelectionMode.Dirty));

		Assert.That(removedChild.Values, Is.EqualTo(new[] { 10 }));
		Assert.That(observer.DictionaryChildren, Has.Count.EqualTo(1));
		if (clear) {
			Assert.That(operations, Is.EquivalentTo(new[] { "Remove:1", "Remove:2" }));
			Assert.That(observer.DictionaryChildren[1].Values, Is.EqualTo(new[] { 30 }));
		} else {
			Assert.That(operations, Is.EqualTo(new[] { "Remove:1", "SurvivingChildAdd" }));
			Assert.That(observer.DictionaryChildren[2], Is.SameAs(survivingChild));
			Assert.That(survivingChild.Values, Is.EqualTo(new[] { 20, 21 }));
		}
	}

	[Test]
	public void ForwardBatchedDictionaryUpdates_NestedDictionariesOfSameTypeRetainOuterFullWriteCoverage() {
		TypeCatalogue catalogue = RegisterTypes(typeof(RecursiveCollectionBatchState));
		RecursiveCollectionBatchState source = new(), observer = new();
		RecursiveCollectionBatchState existingChild = new();
		source.ChildrenByKey.Add(1, existingChild);
		Deserialize(observer, catalogue, Serialize(source, catalogue));
		ClearCollectionBatchState(source, catalogue);
		RecursiveCollectionBatchState existingObserverChild = observer.ChildrenByKey[1];

		RecursiveCollectionBatchState newSibling = new();
		source.ChildrenByKey.Add(2, newSibling);
		newSibling.Values.Add(10);

		RecursiveCollectionBatchState newGrandchild = new();
		existingChild.ChildrenByKey.Add(1, newGrandchild);
		newGrandchild.Values.Add(20);

		Deserialize(observer, catalogue, Serialize(source, catalogue, memberSelectionMode: MemberSelectionMode.Dirty));

		Assert.That(observer.ChildrenByKey[1], Is.SameAs(existingObserverChild));
		Assert.That(observer.ChildrenByKey[1].ChildrenByKey, Has.Count.EqualTo(1));
		Assert.That(observer.ChildrenByKey[1].ChildrenByKey[1].Values, Is.EqualTo(new[] { 20 }));
		Assert.That(observer.ChildrenByKey[2].Values, Is.EqualTo(new[] { 10 }));
	}

	[TestCase(NetworkCollectionOperationType.Add)]
	[TestCase(NetworkCollectionOperationType.Insert)]
	[TestCase(NetworkCollectionOperationType.Set)]
	public void ForwardBatchedListUpdates_SkipsUpdatesCoveredByBufferedFullItem(NetworkCollectionOperationType operation) {
		TypeCatalogue catalogue = RegisterCollectionBatchTypes();
		BatchedCollectionEntityState source = new(), intermediary = new(), observer = new();
		source.ListChildren.Add(CollectionBatchChild(50));
		InitializeCollectionBatch(source, catalogue, intermediary, observer);
		ValueCollectionState child = CollectionBatchChild(10);
		int updatedIndex = operation == NetworkCollectionOperationType.Add ? 1 : 0;
		switch (operation) {
			case NetworkCollectionOperationType.Add:
				intermediary.ListChildren.Add(child);
				break;
			case NetworkCollectionOperationType.Insert:
				intermediary.ListChildren.Insert(0, child);
				break;
			case NetworkCollectionOperationType.Set:
				intermediary.ListChildren[0] = child;
				break;
		}

		// The source learns the new state before the intermediary has forwarded its pending
		// structural change to the older observer. Full serialization must not clear that batch.
		Deserialize(source, catalogue, Serialize(intermediary, catalogue));
		foreach (int value in new[] { 1, 2 }) {
			source.ListChildren[updatedIndex].Values.Add(value);
			SendCollectionBatch(source, intermediary, catalogue);
		}

		Deserialize(observer, catalogue, Serialize(intermediary, catalogue, memberSelectionMode: MemberSelectionMode.Dirty));

		Assert.Multiple(() => {
			Assert.That(observer.ListChildren[updatedIndex].Values, Is.EqualTo(new[] { 10, 1, 2 }));
			Assert.That(observer.ListChildren.Select(item => item.Values.ToArray()),
				Is.EqualTo(source.ListChildren.Select(item => item.Values.ToArray())));
		});
	}

	[TestCase(NetworkCollectionOperationType.Add)]
	[TestCase(NetworkCollectionOperationType.Set)]
	public void ForwardBatchedDictionaryUpdates_SkipsUpdatesCoveredByBufferedFullItem(NetworkCollectionOperationType operation) {
		TypeCatalogue catalogue = RegisterCollectionBatchTypes();
		BatchedCollectionEntityState source = new(), intermediary = new(), observer = new();
		source.DictionaryChildren.Add(1, CollectionBatchChild(50));
		InitializeCollectionBatch(source, catalogue, intermediary, observer);
		ValueCollectionState child = CollectionBatchChild(10);
		int updatedKey = operation == NetworkCollectionOperationType.Add ? 2 : 1;
		if (operation == NetworkCollectionOperationType.Add) {
			intermediary.DictionaryChildren.Add(updatedKey, child);
		} else {
			intermediary.DictionaryChildren[updatedKey] = child;
		}

		Deserialize(source, catalogue, Serialize(intermediary, catalogue));
		foreach (int value in new[] { 1, 2 }) {
			source.DictionaryChildren[updatedKey].Values.Add(value);
			SendCollectionBatch(source, intermediary, catalogue);
		}

		Deserialize(observer, catalogue, Serialize(intermediary, catalogue, memberSelectionMode: MemberSelectionMode.Dirty));

		Assert.Multiple(() => {
			Assert.That(observer.DictionaryChildren[updatedKey].Values, Is.EqualTo(new[] { 10, 1, 2 }));
			Assert.That(observer.DictionaryChildren.Keys, Is.EquivalentTo(source.DictionaryChildren.Keys));
			foreach ((int key, ValueCollectionState expected) in source.DictionaryChildren) {
				Assert.That(observer.DictionaryChildren[key].Values, Is.EqualTo(expected.Values));
			}
		});
	}

	[TestCase(false)]
	[TestCase(true)]
	public void ForwardBatchedCollectionUpdates_PreservesFullItemReplacement(bool dictionary) {
		TypeCatalogue catalogue = RegisterCollectionBatchTypes();
		BatchedCollectionEntityState source = new(), intermediary = new(), observer = new();
		source.ListChildren.Add(CollectionBatchChild(10));
		source.DictionaryChildren.Add(1, CollectionBatchChild(10));
		InitializeCollectionBatch(source, catalogue, intermediary, observer);
		ValueCollectionState originalObserverChild = dictionary ? observer.DictionaryChildren[1] : observer.ListChildren[0];
		ValueCollectionState sourceChild = dictionary ? source.DictionaryChildren[1] : source.ListChildren[0];

		foreach (int value in new[] { 1, 2 }) {
			sourceChild.Values.Add(value);
			SendCollectionBatch(source, intermediary, catalogue);
		}
		ValueCollectionState replacement = CollectionBatchChild(70);
		if (dictionary) {
			source.DictionaryChildren[1] = replacement;
		} else {
			source.ListChildren[0] = replacement;
		}
		SendCollectionBatch(source, intermediary, catalogue);
		foreach (int value in new[] { 7, 8 }) {
			replacement.Values.Add(value);
			SendCollectionBatch(source, intermediary, catalogue);
		}

		Deserialize(observer, catalogue, Serialize(intermediary, catalogue, memberSelectionMode: MemberSelectionMode.Dirty));
		ValueCollectionState observedChild = dictionary ? observer.DictionaryChildren[1] : observer.ListChildren[0];
		Assert.Multiple(() => {
			Assert.That(observedChild, Is.Not.SameAs(originalObserverChild));
			Assert.That(observedChild.Values, Is.EqualTo(new[] { 70, 7, 8 }));
		});
	}

	[TestCase(false)]
	[TestCase(true)]
	public void ForwardBatchedCollectionUpdates_PreservesFullCollectionBetweenDeltas(bool dictionary) {
		TypeCatalogue catalogue = RegisterCollectionBatchTypes();
		BatchedCollectionEntityState source = new(), intermediary = new(), observer = new();
		source.ListChildren.Add(CollectionBatchChild(10));
		source.DictionaryChildren.Add(1, CollectionBatchChild(10));
		InitializeCollectionBatch(source, catalogue, intermediary, observer);
		ValueCollectionState sourceChild = dictionary ? source.DictionaryChildren[1] : source.ListChildren[0];

		sourceChild.Values.Add(1);
		SendCollectionBatch(source, intermediary, catalogue);
		sourceChild.Values.Clear();
		sourceChild.Values.Add(50);
		SendCollectionBatch(source, intermediary, catalogue, selection: MemberSelectionMode.All);
		foreach (int value in new[] { 51, 52 }) {
			sourceChild.Values.Add(value);
			SendCollectionBatch(source, intermediary, catalogue);
		}

		Deserialize(observer, catalogue, Serialize(intermediary, catalogue, memberSelectionMode: MemberSelectionMode.Dirty));
		ValueCollectionState observedChild = dictionary ? observer.DictionaryChildren[1] : observer.ListChildren[0];
		Assert.Multiple(() => {
			Assert.That(observer.ListChildren.Count, Is.EqualTo(1));
			Assert.That(observer.DictionaryChildren.Count, Is.EqualTo(1));
			Assert.That(observedChild.Values, Is.EqualTo(new[] { 50, 51, 52 }));
		});
	}

	[Test]
	public void RelayServer_BatchedCollectionUpdates_ForwardEachNestedDeltaOnce() {
		TypeCatalogue catalogue = RegisterCollectionBatchTypes();
		MemoryRelayDaemon daemon = new(() => new RelayProfileState());
		TestEntityStorage storage = new();
		RelayServer server = new(daemon, catalogue, storage, default);
		RelayClient owner = new(catalogue, default), observer = new(catalogue, default), secondObserver = new(catalogue, default);
		owner.Connect(daemon.Connect());
		observer.Connect(daemon.Connect());
		secondObserver.Connect(daemon.Connect());
		Pump(server, owner, observer, secondObserver);
		BatchedCollectionEntityState entity = new();
		owner.Spawn(entity);
		Pump(server, owner, observer, secondObserver);
		entity.ListChildren.Add(new ValueCollectionState());
		entity.DictionaryChildren.Add(1, new ValueCollectionState());
		Pump(server, owner, observer, secondObserver);

		Assert.That(storage.TryGetEntity(entity.Id, out NetworkEntity? storedEntity), Is.True);
		Assert.That(observer.TryGetEntity(entity.Id, out NetworkEntity? observedEntity), Is.True);
		Assert.That(secondObserver.TryGetEntity(entity.Id, out NetworkEntity? secondObservedEntity), Is.True);
		BatchedCollectionEntityState firstProxy = (BatchedCollectionEntityState)observedEntity!;
		BatchedCollectionEntityState secondProxy = (BatchedCollectionEntityState)secondObservedEntity!;
		ValueCollectionState firstObservedValue = firstProxy.DictionaryChildren[1];
		ValueCollectionState secondObservedValue = secondProxy.DictionaryChildren[1];

		foreach (int[] expected in new[] { new[] { 1, 2 }, new[] { 1, 2, 3, 4 } }) {
			// Two ordinary owner packets arrive before each server tick.
			foreach (int value in expected[^2..]) {
				entity.ListChildren[0].Values.Add(value);
				entity.DictionaryChildren[1].Values.Add(value);
				owner.Tick();
			}
			server.Tick();
			observer.Tick();
			secondObserver.Tick();

			Assert.Multiple(() => {
				foreach (BatchedCollectionEntityState target in new[] { entity, (BatchedCollectionEntityState)storedEntity!, firstProxy, secondProxy }) {
					Assert.That(target.ListChildren[0].Values, Is.EqualTo(expected));
					Assert.That(target.DictionaryChildren[1].Values, Is.EqualTo(expected));
				}
				Assert.That(firstProxy.DictionaryChildren[1], Is.SameAs(firstObservedValue));
				Assert.That(secondProxy.DictionaryChildren[1], Is.SameAs(secondObservedValue));
			});
		}
	}

	[Test]
	public void RelayServer_DictionaryRekeysTheSameDirtyValueInFull() {
		TypeCatalogue catalogue = RegisterCollectionBatchTypes();
		MemoryRelayDaemon daemon = new(() => new RelayProfileState());
		TestEntityStorage storage = new();
		RelayServer server = new(daemon, catalogue, storage, default);
		RelayClient firstClient = new(catalogue, default), secondClient = new(catalogue, default);
		firstClient.Connect(daemon.Connect());
		secondClient.Connect(daemon.Connect());

		BatchedCollectionEntityState entity = new();
		ValueCollectionState child = CollectionBatchChild(10);
		entity.DictionaryChildren.Add(1, child);
		Assert.That(storage.RegisterEntity(entity), Is.True);
		Pump(server, firstClient, secondClient);

		Assert.That(firstClient.TryGetEntity(entity.Id, out NetworkEntity? firstEntity), Is.True);
		Assert.That(secondClient.TryGetEntity(entity.Id, out NetworkEntity? secondEntity), Is.True);
		BatchedCollectionEntityState proxy = (BatchedCollectionEntityState)(firstEntity!.IsOwner ? secondEntity! : firstEntity);
		Assert.That(proxy.IsOwner, Is.False);
		ValueCollectionState originalObservedValue = proxy.DictionaryChildren[1];

		child.Values.Add(11);
		Assert.That(entity.DictionaryChildren.Remove(1), Is.True);
		entity.DictionaryChildren.Add(2, child);
		child.Values.Add(12);
		server.Tick();
		firstClient.Tick();
		secondClient.Tick();

		Assert.Multiple(() => {
			Assert.That(entity.DictionaryChildren[2], Is.SameAs(child));
			Assert.That(proxy.DictionaryChildren.Keys, Is.EquivalentTo(new[] { 2 }));
			Assert.That(originalObservedValue.Values, Is.EqualTo(new[] { 10 }));
			Assert.That(proxy.DictionaryChildren[2].Values, Is.EqualTo(new[] { 10, 11, 12 }));
		});
	}

	private static TypeCatalogue RegisterCollectionBatchTypes() {
		return RegisterTypes(typeof(BatchedCollectionEntityState), typeof(ValueCollectionState), typeof(RelayProfileState));
	}

	private static ValueCollectionState CollectionBatchChild(params int[] values) {
		ValueCollectionState child = new();
		foreach (int value in values) {
			child.Values.Add(value);
		}
		return child;
	}

	private static void InitializeCollectionBatch(BatchedCollectionEntityState source, TypeCatalogue catalogue, params BatchedCollectionEntityState[] targets) {
		byte[] baseline = Serialize(source, catalogue);
		foreach (BatchedCollectionEntityState target in targets) {
			Deserialize(target, catalogue, baseline);
		}
		ClearCollectionBatchState(source, catalogue);
	}

	private static void SendCollectionBatch(
		BatchedCollectionEntityState source,
		BatchedCollectionEntityState target,
		TypeCatalogue catalogue,
		MemberIdentificationMode identification = MemberIdentificationMode.Index,
		MemberSelectionMode selection = MemberSelectionMode.Dirty) {
		byte[] payload = Serialize(source, catalogue, identification, selection);
		Assert.That(catalogue.TryFindSerializer(target.GetType(), out INetworkObjectSerializer? serializer), Is.True);
		// Retain the intermediary's changes until the entire incoming batch is forwarded.
		serializer!.Deserialize(target, payload, new SerializationContext(catalogue));
		ClearCollectionBatchState(source, catalogue);
	}

	private static void ClearCollectionBatchState(NetworkObject target, TypeCatalogue catalogue) {
		Assert.That(catalogue.TryFindSerializer(target.GetType(), out INetworkObjectSerializer? serializer), Is.True);
		serializer!.ClearDirtyState(target, new SerializationContext(catalogue));
	}
}
