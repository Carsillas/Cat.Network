using System.Buffers.Binary;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Cat.Network;

internal static class NetworkCollectionSerializer {
	public static ItemCodec<T> GetCodec<T>() {
		return ItemCodecCache<T>.Value;
	}

	public static bool IsNetworkObjectItemType<T>() {
		return ItemCodecCache<T>.Value.IsNetworkObject;
	}

	public static bool HasDirtyState(NetworkObject item) {
		return ((INetworkObject)item).PropertyStates.Any(static state => state != NetworkPropertyState.Unchanged);
	}

	private static ItemCodec<T> BuildCodec<T>() {
		Type declaredType = typeof(T);
		if (Nullable.GetUnderlyingType(declaredType) is { } nullableUnderlyingType) {
			return (ItemCodec<T>)InvokeCodecFactory(nameof(CreateNullableCodec), nullableUnderlyingType);
		}

		if (declaredType.IsEnum) {
			return (ItemCodec<T>)InvokeCodecFactory(nameof(CreateEnumCodec), declaredType, Enum.GetUnderlyingType(declaredType));
		}

		if (declaredType == typeof(bool)) {
			return Scalar<bool>(static (writer, value) => writer.WriteByte(value ? (byte)1 : (byte)0),
				static (ReadOnlySpan<byte> data, ref int offset) => ReadByte(data, ref offset) != 0);
		}
		if (declaredType == typeof(byte)) {
			return Scalar<byte>(static (writer, value) => writer.WriteByte(value), ReadByte);
		}
		if (declaredType == typeof(sbyte)) {
			return Scalar<sbyte>(static (writer, value) => writer.WriteByte(unchecked((byte)value)),
				static (ReadOnlySpan<byte> data, ref int offset) => unchecked((sbyte)ReadByte(data, ref offset)));
		}
		if (declaredType == typeof(short)) {
			return Scalar<short>(static (writer, value) => writer.WriteInt16(value), ReadInt16);
		}
		if (declaredType == typeof(ushort)) {
			return Scalar<ushort>(static (writer, value) => writer.WriteUInt16(value), ReadUInt16);
		}
		if (declaredType == typeof(int)) {
			return Scalar<int>(static (writer, value) => writer.WriteInt32(value), ReadInt32);
		}
		if (declaredType == typeof(uint)) {
			return Scalar<uint>(static (writer, value) => writer.WriteUInt32(value), ReadUInt32);
		}
		if (declaredType == typeof(long)) {
			return Scalar<long>(static (writer, value) => writer.WriteInt64(value), ReadInt64);
		}
		if (declaredType == typeof(ulong)) {
			return Scalar<ulong>(static (writer, value) => writer.WriteUInt64(value), ReadUInt64);
		}
		if (declaredType == typeof(float)) {
			return Scalar<float>(static (writer, value) => writer.WriteSingle(value), ReadSingle);
		}
		if (declaredType == typeof(double)) {
			return Scalar<double>(static (writer, value) => writer.WriteDouble(value), ReadDouble);
		}
		if (declaredType == typeof(string)) {
			return Scalar<string>(static (writer, value) => writer.WriteUtf8(value),
				static (ReadOnlySpan<byte> data, ref int offset) => {
					string value = System.Text.Encoding.UTF8.GetString(data[offset..]);
					offset = data.Length;
					return value;
				});
		}
		if (declaredType == typeof(Guid)) {
			return Scalar<Guid>(static (writer, value) => writer.WriteGuid(value), ReadGuid);
		}

		if (typeof(NetworkObject).IsAssignableFrom(declaredType)) {
			return new ItemCodec<T>(
				isNetworkObject: true,
				serializeFull: static (writer, value, context, options) => {
					if (value is null) {
						writer.WriteByte(0);
						return;
					}

					writer.WriteByte(1);
					NetworkObject networkObject = (NetworkObject)(object)value;
					if (!context.TypeCatalogue.TryFindSerializer(networkObject.GetType(), out INetworkObjectSerializer? serializer)) {
						throw new InvalidOperationException($"Serializer for type '{networkObject.GetType().FullName}' is not registered.");
					}

					writer.WriteGuid(GetNetworkObjectTypeId(networkObject.GetType()));
					serializer.Serialize(
						writer,
						networkObject,
						context,
						new SerializationOptions(MemberSelectionMode.All, options.MemberIdentificationMode));
				},
				serializeUpdate: static (writer, value, context, options) => {
					if (value is not NetworkObject networkObject) {
						throw new InvalidOperationException("Collection item type does not support update operations.");
					}

					if (!context.TypeCatalogue.TryFindSerializer(networkObject.GetType(), out INetworkObjectSerializer? serializer)) {
						throw new InvalidOperationException($"Serializer for type '{networkObject.GetType().FullName}' is not registered.");
					}

					serializer.Serialize(
						writer,
						networkObject,
						context,
						new SerializationOptions(MemberSelectionMode.Dirty, options.MemberIdentificationMode));
				},
				deserializeFull: (ReadOnlySpan<byte> data, ref int offset, SerializationContext context) => {
					if (!TryReadByte(data, ref offset, out byte hasValue)) {
						throw new InvalidOperationException("Collection item object payload is truncated.");
					}

					if (hasValue == 0) {
						return default!;
					}

					if (data.Length - offset < 16) {
						throw new InvalidOperationException("Collection item type id payload is truncated.");
					}

					Guid typeId = new(data.Slice(offset, 16));
					offset += 16;
					if (!context.TypeCatalogue.TryFindType(typeId, out Type? runtimeType)) {
						throw new InvalidOperationException($"Type id '{typeId}' is not registered.");
					}

					if (!declaredType.IsAssignableFrom(runtimeType)) {
						throw new InvalidOperationException($"Type '{runtimeType.FullName}' is not assignable to '{declaredType.FullName}'.");
					}

					if (!context.TypeCatalogue.TryFindSerializer(runtimeType, out INetworkObjectSerializer? serializer)) {
						throw new InvalidOperationException($"Serializer for type '{runtimeType.FullName}' is not registered.");
					}

					if (Activator.CreateInstance(runtimeType) is not NetworkObject target) {
						throw new InvalidOperationException($"Type '{runtimeType.FullName}' could not be constructed.");
					}

					serializer.Deserialize(target, data[offset..], context);
					offset = data.Length;
					return (T)(object)target;
				},
				deserializeUpdate: static (item, data, context) => {
					if (item is not NetworkObject networkObject) {
						throw new InvalidOperationException("Collection item type does not support update operations.");
					}

					if (!context.TypeCatalogue.TryFindSerializer(networkObject.GetType(), out INetworkObjectSerializer? serializer)) {
						throw new InvalidOperationException($"Serializer for type '{networkObject.GetType().FullName}' is not registered.");
					}

					serializer.Deserialize(networkObject, data, context);
				});
		}

		if (declaredType.IsValueType) {
			FieldCodec[] fieldCodecs = declaredType.GetFields(BindingFlags.Instance | BindingFlags.Public)
				.Where(static field => !field.IsStatic)
				.OrderBy(static field => field.Name, StringComparer.Ordinal)
				.Select(CreateFieldCodec)
				.ToArray();

			return new ItemCodec<T>(
				isNetworkObject: false,
				serializeFull: (writer, value, context, options) => {
					object boxed = value!;
					foreach (FieldCodec fieldCodec in fieldCodecs) {
						fieldCodec.SerializeFull(writer, boxed, context, options);
					}
				},
				serializeUpdate: (writer, value, context, options) => {
					object boxed = value!;
					foreach (FieldCodec fieldCodec in fieldCodecs) {
						fieldCodec.SerializeUpdate(writer, boxed, context, options);
					}
				},
				deserializeFull: (ReadOnlySpan<byte> data, ref int offset, SerializationContext context) => {
					object boxed = Activator.CreateInstance(declaredType)!;
					foreach (FieldCodec fieldCodec in fieldCodecs) {
						fieldCodec.Deserialize(boxed, data, ref offset, context);
					}

					return (T)boxed;
				},
				deserializeUpdate: static (_, _, _) => throw new InvalidOperationException("Struct collection items do not support update operations."));
		}

		throw new InvalidOperationException($"Collection item type '{declaredType.FullName}' is not supported.");

		// The type checks above ensure TValue and T are identical for each scalar codec.
		static ItemCodec<T> Scalar<TValue>(Action<BufferWriter, TValue> write, ReadScalar<TValue> read) {
			SerializeItem<TValue> serialize = (writer, value, _, _) => write(writer, value);
			return (ItemCodec<T>)(object)new ItemCodec<TValue>(
				isNetworkObject: false,
				serialize,
				serialize,
				(ReadOnlySpan<byte> data, ref int offset, SerializationContext _) => read(data, ref offset),
				static (_, _, _) => throw new InvalidOperationException($"{typeof(TValue).Name} collection items do not support update operations."));
		}
	}

	private static object InvokeCodecFactory(string methodName, params Type[] typeArguments) {
		MethodInfo factory = typeof(NetworkCollectionSerializer).GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Static)!;
		return factory.MakeGenericMethod(typeArguments).CreateDelegate<Func<object>>()();
	}

	private static object CreateEnumCodec<TEnum, TInteger>() where TEnum : struct, Enum where TInteger : struct {
		// BuildCodec uses Enum.GetUnderlyingType, so the two types have identical representations.
		ItemCodec<TInteger> integerCodec = GetCodec<TInteger>();
		SerializeItem<TEnum> serialize = (writer, value, context, options) =>
			integerCodec.SerializeFull(writer, Unsafe.As<TEnum, TInteger>(ref value), context, options);

		return new ItemCodec<TEnum>(
			isNetworkObject: false,
			serialize,
			serialize,
			(ReadOnlySpan<byte> data, ref int offset, SerializationContext context) => {
				TInteger value = integerCodec.Read(data, ref offset, context);
				return Unsafe.As<TInteger, TEnum>(ref value);
			},
			static (_, _, _) => throw new InvalidOperationException("Enum collection items do not support update operations."));
	}

	private static object CreateNullableCodec<T>() where T : struct {
		ItemCodec<T> underlyingCodec = GetCodec<T>();
		return new ItemCodec<T?>(
			isNetworkObject: false,
			serializeFull: (writer, value, context, options) => {
				writer.WriteByte(value.HasValue ? (byte)1 : (byte)0);
				if (value.HasValue) {
					underlyingCodec.SerializeFull(writer, value.Value, context, options);
				}
			},
			serializeUpdate: (writer, value, context, options) => {
				writer.WriteByte(value.HasValue ? (byte)1 : (byte)0);
				if (value.HasValue) {
					underlyingCodec.SerializeUpdate(writer, value.Value, context, options);
				}
			},
			deserializeFull: (ReadOnlySpan<byte> data, ref int offset, SerializationContext context) => {
				if (!TryReadByte(data, ref offset, out byte hasValue)) {
					throw new InvalidOperationException("Collection item nullable payload is truncated.");
				}

				return hasValue switch {
					0 => null,
					1 => underlyingCodec.Read(data, ref offset, context),
					_ => throw new InvalidOperationException("Collection item nullable flag is invalid.")
				};
			},
			deserializeUpdate: static (_, _, _) => throw new InvalidOperationException("Nullable collection items do not support update operations."));
	}

	private static Guid ReadGuid(ReadOnlySpan<byte> data, ref int offset) {
		if (data.Length - offset < 16) {
			throw new InvalidOperationException("Collection item Guid payload is truncated.");
		}

		Guid value = new(data.Slice(offset, 16));
		offset += 16;
		return value;
	}

	private static Guid GetNetworkObjectTypeId(Type type) {
		NetworkObjectTypeId? typeId = Attribute.GetCustomAttribute(type, typeof(NetworkObjectTypeId), false) as NetworkObjectTypeId;
		if (typeId is null) {
			throw new InvalidOperationException($"Type '{type.FullName}' is missing '{typeof(NetworkObjectTypeId).FullName}'.");
		}

		return typeId.Id;
	}

	private static bool TryReadByte(ReadOnlySpan<byte> data, ref int offset, out byte value) {
		if (data.Length - offset < 1) {
			value = 0;
			return false;
		}

		value = data[offset];
		offset += 1;
		return true;
	}

	private static byte ReadByte(ReadOnlySpan<byte> data, ref int offset) {
		if (!TryReadByte(data, ref offset, out byte value)) {
			throw new InvalidOperationException("Collection item payload is truncated.");
		}

		return value;
	}

	private static short ReadInt16(ReadOnlySpan<byte> data, ref int offset) {
		if (data.Length - offset < 2) {
			throw new InvalidOperationException("Collection item payload is truncated.");
		}

		short value = BinaryPrimitives.ReadInt16LittleEndian(data[offset..]);
		offset += 2;
		return value;
	}

	private static ushort ReadUInt16(ReadOnlySpan<byte> data, ref int offset) {
		if (data.Length - offset < 2) {
			throw new InvalidOperationException("Collection item payload is truncated.");
		}

		ushort value = BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
		offset += 2;
		return value;
	}

	private static int ReadInt32(ReadOnlySpan<byte> data, ref int offset) {
		if (data.Length - offset < 4) {
			throw new InvalidOperationException("Collection item payload is truncated.");
		}

		int value = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
		offset += 4;
		return value;
	}

	private static uint ReadUInt32(ReadOnlySpan<byte> data, ref int offset) {
		if (data.Length - offset < 4) {
			throw new InvalidOperationException("Collection item payload is truncated.");
		}

		uint value = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
		offset += 4;
		return value;
	}

	private static long ReadInt64(ReadOnlySpan<byte> data, ref int offset) {
		if (data.Length - offset < 8) {
			throw new InvalidOperationException("Collection item payload is truncated.");
		}

		long value = BinaryPrimitives.ReadInt64LittleEndian(data[offset..]);
		offset += 8;
		return value;
	}

	private static ulong ReadUInt64(ReadOnlySpan<byte> data, ref int offset) {
		if (data.Length - offset < 8) {
			throw new InvalidOperationException("Collection item payload is truncated.");
		}

		ulong value = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
		offset += 8;
		return value;
	}

	private static float ReadSingle(ReadOnlySpan<byte> data, ref int offset) {
		if (data.Length - offset < 4) {
			throw new InvalidOperationException("Collection item payload is truncated.");
		}

		float value = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
		offset += 4;
		return value;
	}

	private static double ReadDouble(ReadOnlySpan<byte> data, ref int offset) {
		if (data.Length - offset < 8) {
			throw new InvalidOperationException("Collection item payload is truncated.");
		}

		double value = BinaryPrimitives.ReadDoubleLittleEndian(data[offset..]);
		offset += 8;
		return value;
	}

	private static FieldCodec CreateFieldCodec(FieldInfo field) {
		MethodInfo factory = typeof(NetworkCollectionSerializer).GetMethod(nameof(CreateTypedFieldCodec), BindingFlags.NonPublic | BindingFlags.Static)!;
		return factory.MakeGenericMethod(field.FieldType).CreateDelegate<Func<FieldInfo, FieldCodec>>()(field);
	}

	private static FieldCodec CreateTypedFieldCodec<T>(FieldInfo field) {
		ItemCodec<T> codec = GetCodec<T>();
		// Struct fields still cross the reflection boundary, but use the typed codec for their wire format.
		return new FieldCodec(
			(writer, item, context, options) => codec.SerializeFull(writer, (T)field.GetValue(item)!, context, options),
			(writer, item, context, options) => codec.SerializeUpdate(writer, (T)field.GetValue(item)!, context, options),
			(object item, ReadOnlySpan<byte> data, ref int offset, SerializationContext context) =>
				field.SetValue(item, codec.Read(data, ref offset, context)));
	}

	private sealed record FieldCodec(
		SerializeItem<object> SerializeFull,
		SerializeItem<object> SerializeUpdate,
		DeserializeField Deserialize);

	internal sealed class ItemCodec<T> {
		private readonly SerializeItem<T> _serializeFull;
		private readonly SerializeItem<T> _serializeUpdate;
		private readonly DeserializeItem<T> _deserializeFull;
		private readonly DeserializeUpdatedItem<T> _deserializeUpdate;

		public bool IsNetworkObject { get; }

		public ItemCodec(
			bool isNetworkObject,
			SerializeItem<T> serializeFull,
			SerializeItem<T> serializeUpdate,
			DeserializeItem<T> deserializeFull,
			DeserializeUpdatedItem<T> deserializeUpdate) {
			IsNetworkObject = isNetworkObject;
			_serializeFull = serializeFull;
			_serializeUpdate = serializeUpdate;
			_deserializeFull = deserializeFull;
			_deserializeUpdate = deserializeUpdate;
		}

		public void SerializeFull(BufferWriter writer, T item, SerializationContext context, SerializationOptions options) {
			_serializeFull(writer, item, context, options);
		}

		public void SerializeUpdate(BufferWriter writer, T item, SerializationContext context, SerializationOptions options) {
			_serializeUpdate(writer, item, context, options);
		}

		public T DeserializeFull(ReadOnlySpan<byte> data, SerializationContext context) {
			int offset = 0;
			T value = Read(data, ref offset, context);
			if (offset != data.Length) {
				throw new InvalidOperationException("Collection item payload was not fully consumed.");
			}

			return value;
		}

		public T Read(ReadOnlySpan<byte> data, ref int offset, SerializationContext context) {
			return _deserializeFull(data, ref offset, context);
		}

		public void DeserializeUpdate(T item, ReadOnlySpan<byte> data, SerializationContext context) {
			_deserializeUpdate(item, data, context);
		}
	}

	private static class ItemCodecCache<T> {
		public static ItemCodec<T> Value { get; } = BuildCodec<T>();
	}

	private delegate T ReadScalar<T>(ReadOnlySpan<byte> data, ref int offset);

	private delegate void DeserializeField(object item, ReadOnlySpan<byte> data, ref int offset, SerializationContext context);

	internal delegate void SerializeItem<T>(BufferWriter writer, T value, SerializationContext context, SerializationOptions options);

	internal delegate T DeserializeItem<T>(ReadOnlySpan<byte> data, ref int offset, SerializationContext context);

	internal delegate void DeserializeUpdatedItem<T>(T item, ReadOnlySpan<byte> data, SerializationContext context);
}
