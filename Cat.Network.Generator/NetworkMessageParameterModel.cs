using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Cat.Network.Generator;

internal sealed class NetworkMessageParameterModel : IEquatable<NetworkMessageParameterModel> {
	private static readonly SymbolDisplayFormat FullyQualifiedTypeFormat = new(
		SymbolDisplayGlobalNamespaceStyle.Included,
		SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
		SymbolDisplayGenericsOptions.IncludeTypeParameters,
		miscellaneousOptions: SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);

	private static readonly SymbolDisplayFormat FullyQualifiedNonNullableTypeFormat = new(
		SymbolDisplayGlobalNamespaceStyle.Included,
		SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
		SymbolDisplayGenericsOptions.IncludeTypeParameters,
		miscellaneousOptions: SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);

	private NetworkMessageParameterModel(string typeName, string runtimeTypeName, string? enumUnderlyingTypeName, string name, NetworkPropertySerializationKind serializationKind, bool isNullableValueType, ImmutableArray<NetworkStructFieldModel> structFields) {
		TypeName = typeName;
		RuntimeTypeName = runtimeTypeName;
		EnumUnderlyingTypeName = enumUnderlyingTypeName;
		Name = name;
		SerializationKind = serializationKind;
		IsNullableValueType = isNullableValueType;
		StructFields = structFields;
	}

	public string TypeName { get; }

	public string RuntimeTypeName { get; }

	public string? EnumUnderlyingTypeName { get; }

	public string Name { get; }

	public NetworkPropertySerializationKind SerializationKind { get; }

	public bool IsNullableValueType { get; }

	public ImmutableArray<NetworkStructFieldModel> StructFields { get; }

	public static NetworkMessageParameterModel Create(IParameterSymbol parameter) {
		(ITypeSymbol effectiveType, bool isNullableValueType) = GetEffectiveType(parameter.Type);
		(NetworkPropertySerializationKind serializationKind, ImmutableArray<NetworkStructFieldModel> structFields) = GetSerializationMetadata(effectiveType);

		return new NetworkMessageParameterModel(
			parameter.Type.ToDisplayString(FullyQualifiedTypeFormat),
			effectiveType.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(FullyQualifiedNonNullableTypeFormat),
			(effectiveType as INamedTypeSymbol)?.EnumUnderlyingType?.ToDisplayString(FullyQualifiedNonNullableTypeFormat),
			parameter.Name,
			serializationKind,
			isNullableValueType,
			structFields);
	}

	public bool Equals(NetworkMessageParameterModel? other) {
		return other is not null &&
		       TypeName == other.TypeName &&
		       RuntimeTypeName == other.RuntimeTypeName &&
		       EnumUnderlyingTypeName == other.EnumUnderlyingTypeName &&
		       Name == other.Name &&
		       SerializationKind == other.SerializationKind &&
		       IsNullableValueType == other.IsNullableValueType &&
		       StructFields.SequenceEqual(other.StructFields);
	}

	public override bool Equals(object? obj) {
		return obj is NetworkMessageParameterModel other && Equals(other);
	}

	public override int GetHashCode() {
		unchecked {
			int hashCode = TypeName.GetHashCode();
			hashCode = (hashCode * 397) ^ RuntimeTypeName.GetHashCode();
			hashCode = (hashCode * 397) ^ (EnumUnderlyingTypeName?.GetHashCode() ?? 0);
			hashCode = (hashCode * 397) ^ Name.GetHashCode();
			hashCode = (hashCode * 397) ^ (int)SerializationKind;
			hashCode = (hashCode * 397) ^ IsNullableValueType.GetHashCode();
			foreach (NetworkStructFieldModel field in StructFields) hashCode = (hashCode * 397) ^ field.GetHashCode();
			return hashCode;
		}
	}

	private static (ITypeSymbol EffectiveType, bool IsNullableValueType) GetEffectiveType(ITypeSymbol type) {
		if (type is INamedTypeSymbol namedType &&
		    namedType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T &&
		    namedType.TypeArguments.Length == 1) {
			return (namedType.TypeArguments[0], true);
		}

		return (type, false);
	}

	private static (NetworkPropertySerializationKind SerializationKind, ImmutableArray<NetworkStructFieldModel> StructFields) GetSerializationMetadata(ITypeSymbol type) {
		if (type is INamedTypeSymbol { EnumUnderlyingType: { } underlyingType }) {
			type = underlyingType;
		}

		switch (type.SpecialType) {
			case SpecialType.System_Boolean:
				return (NetworkPropertySerializationKind.Boolean, ImmutableArray<NetworkStructFieldModel>.Empty);
			case SpecialType.System_Byte:
				return (NetworkPropertySerializationKind.Byte, ImmutableArray<NetworkStructFieldModel>.Empty);
			case SpecialType.System_SByte:
				return (NetworkPropertySerializationKind.SByte, ImmutableArray<NetworkStructFieldModel>.Empty);
			case SpecialType.System_Int16:
				return (NetworkPropertySerializationKind.Int16, ImmutableArray<NetworkStructFieldModel>.Empty);
			case SpecialType.System_UInt16:
				return (NetworkPropertySerializationKind.UInt16, ImmutableArray<NetworkStructFieldModel>.Empty);
			case SpecialType.System_Int32:
				return (NetworkPropertySerializationKind.Int32, ImmutableArray<NetworkStructFieldModel>.Empty);
			case SpecialType.System_UInt32:
				return (NetworkPropertySerializationKind.UInt32, ImmutableArray<NetworkStructFieldModel>.Empty);
			case SpecialType.System_Int64:
				return (NetworkPropertySerializationKind.Int64, ImmutableArray<NetworkStructFieldModel>.Empty);
			case SpecialType.System_UInt64:
				return (NetworkPropertySerializationKind.UInt64, ImmutableArray<NetworkStructFieldModel>.Empty);
			case SpecialType.System_Single:
				return (NetworkPropertySerializationKind.Single, ImmutableArray<NetworkStructFieldModel>.Empty);
			case SpecialType.System_Double:
				return (NetworkPropertySerializationKind.Double, ImmutableArray<NetworkStructFieldModel>.Empty);
			case SpecialType.System_String:
				return (NetworkPropertySerializationKind.String, ImmutableArray<NetworkStructFieldModel>.Empty);
		}

		if (type.ToDisplayString(FullyQualifiedTypeFormat) == "global::System.Guid") {
			return (NetworkPropertySerializationKind.Guid, ImmutableArray<NetworkStructFieldModel>.Empty);
		}

		for (ITypeSymbol? current = type; current is not null; current = current.BaseType) {
			if (current.ToDisplayString(FullyQualifiedTypeFormat) == "global::Cat.Network.NetworkObject") {
				return (NetworkPropertySerializationKind.NetworkObject, ImmutableArray<NetworkStructFieldModel>.Empty);
			}
		}

		if (type.TypeKind == TypeKind.Struct && type is INamedTypeSymbol structType) {
			ImmutableArray<NetworkStructFieldModel> structFields = structType.GetMembers()
				.OfType<IFieldSymbol>()
				.Where(static field => !field.IsStatic && field.DeclaredAccessibility == Accessibility.Public)
				.OrderBy(static field => field.Name, StringComparer.Ordinal)
				.Select(NetworkStructFieldModel.Create)
				.ToImmutableArray();

			if (structFields.All(static field => field.SerializationKind != NetworkPropertySerializationKind.Unsupported &&
			                                    field.SerializationKind != NetworkPropertySerializationKind.NetworkObject)) {
				return (NetworkPropertySerializationKind.Struct, structFields);
			}
		}

		return (NetworkPropertySerializationKind.Unsupported, ImmutableArray<NetworkStructFieldModel>.Empty);
	}
}
