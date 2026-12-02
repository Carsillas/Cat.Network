namespace Cat.Network.Test.Entities;

[NetworkObject]
public partial class BatchedCollectionEntityState : NetworkEntity {
	[NetworkCollection]
	public partial NetworkList<ValueCollectionState> ListChildren { get; }

	[NetworkCollection]
	public partial NetworkDictionary<int, ValueCollectionState> DictionaryChildren { get; }
}

[NetworkObject]
public partial class RecursiveCollectionBatchState : NetworkObject {
	[NetworkCollection]
	public partial NetworkList<RecursiveCollectionBatchState> Children { get; }

	[NetworkCollection]
	public partial NetworkDictionary<int, RecursiveCollectionBatchState> ChildrenByKey { get; }

	[NetworkCollection]
	public partial NetworkList<int> Values { get; }
}
