# Runtime-compiled Serializer

This is a new serializer implementation. It does not replace or modify the legacy
Monsajem_Incs.Serialization.Serialization engine.

## How it works

1. The first request for a closed root type discovers its serializable fields.
2. A C# source unit is generated for the complete reachable type plan.
3. Roslyn compiles that source into an in-memory assembly.
4. Generated typed methods perform the field traversal. Field accessors are created
   once and cached; the generated hot path does not use FieldInfo.GetValue for
   each field.
5. The compiled codec is cached per Type. Later calls reuse the compiled delegates.

Static fields and nested known types are handled by generated methods. Runtime
polymorphic values use a shared dispatch path and compile a codec for their concrete
runtime type when necessary.

## API

    using Monsajem_Incs.Serialization.Runtime;

    var bytes = RuntimeSerializer.Serialize(value);
    var copy = RuntimeSerializer.Deserialize<MyType>(bytes);

    // Read one value from a larger buffer:
    var offset = 0;
    var first = RuntimeSerializer.Deserialize<int>(buffer, ref offset);

The SerializeRuntime and DeserializeRuntime extension methods are also available
to avoid colliding with the legacy Serialize / Deserialize extensions.

## Supported shapes in this initial version

- Primitive numeric types, Boolean, Char, Decimal, Guid, DateTime, TimeSpan and DateTimeOffset.
- Enums and Nullable value types.
- Publicly visible classes and structs, including inherited instance fields.
- Publicly visible one-dimensional zero-based arrays.
- List<T>.
- ISerializable<T>, IPreSerialize, IAfterDeserialize and IWhenCanSerialize.
- Null references, shared references, self references and cyclic object graphs.
- Runtime polymorphism through object, interfaces, abstract classes and base-class fields.

The initial version intentionally rejects delegates, pointers, byref-like types,
multidimensional arrays, open generic types, nested generic types, and types that
are not publicly visible. Unsupported shapes fail during codec generation rather
than silently producing incomplete data.

Dictionary comparer state and arbitrary collection internals are not part of this
initial format. Add explicit collection codecs when those semantics are required.

## Wire format and security

The wire format is new and is not compatible with bytes created by the legacy
serializer. Scalar values use explicit little-endian encodings rather than raw CLR
memory copies. Strings are length-prefixed UTF-8. Reference tokens distinguish
null, new objects, back-references, and runtime-polymorphic definitions.

Deserialization validates buffer boundaries, reference identifiers, collection
lengths, and runtime assignability. Runtime type names are only resolved for
polymorphic values. Pass TrustToType as an allow-list callback when bytes can
come from outside the current process. The callback is invoked before a runtime
codec is created or an instance of a resolved polymorphic type is reconstructed.

The serializer uses uninitialized-object construction for ordinary classes, matching
the field-oriented behavior of the legacy engine. Constructors are not executed.
Do not deserialize untrusted data without a narrow type allow-list and application
level validation.

Roslyn compilation and generated assemblies require runtime code generation. This
implementation is not intended for NativeAOT or environments that prohibit dynamic
code. Generated assemblies are loaded into the default AssemblyLoadContext and are
kept alive for the lifetime of the process.
