using System;
using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using System.Threading;

namespace Monsajem_Incs.Serialization.Runtime
{
    public readonly struct RuntimeDeserializeResult
    {
        public RuntimeDeserializeResult(object value, int position)
        {
            Value = value;
            Position = position;
        }

        public object Value { get; }
        public int Position { get; }
    }

    public delegate void RuntimeWriteBody(RuntimeWriter writer, object instance, Action<Type> trustToType);
    public delegate object RuntimeReadNew(RuntimeReader reader, int referenceId, Action<Type> trustToType);
    public delegate object RuntimeReadValue(RuntimeReader reader, Action<Type> trustToType);

    public sealed class RuntimeCompiledCodec
    {
        internal RuntimeCompiledCodec(
            Func<object, Action<Type>, byte[]> serialize,
            Func<byte[], int, Action<Type>, RuntimeDeserializeResult> deserialize,
            RuntimeWriteBody writeBody,
            RuntimeReadNew readNew,
            RuntimeReadValue readValue)
        {
            Serialize = serialize;
            Deserialize = deserialize;
            WriteBody = writeBody;
            ReadNew = readNew;
            ReadValue = readValue;
        }

        public Func<object, Action<Type>, byte[]> Serialize { get; }
        public Func<byte[], int, Action<Type>, RuntimeDeserializeResult> Deserialize { get; }
        public RuntimeWriteBody WriteBody { get; }
        public RuntimeReadNew ReadNew { get; }
        public RuntimeReadValue ReadValue { get; }
    }

    /// <summary>
    /// Shared runtime services used by generated serializers for polymorphic
    /// fields and values whose concrete type is known only at runtime.
    /// </summary>
    public static class RuntimeSerializationRuntime
    {
        private static readonly ConcurrentDictionary<Type, Lazy<RuntimeCompiledCodec>> Codecs =
            new ConcurrentDictionary<Type, Lazy<RuntimeCompiledCodec>>();

        public static RuntimeCompiledCodec GetCodec(Type type)
        {
            if (type == null)
                throw new ArgumentNullException(nameof(type));

            return Codecs.GetOrAdd(
                type,
                t => new Lazy<RuntimeCompiledCodec>(
                    () => RuntimeSerializerCodeGenerator.Compile(t),
                    LazyThreadSafetyMode.ExecutionAndPublication)).Value;
        }

        public static void WriteDynamic(
            RuntimeWriter writer,
            object value,
            Type expectedType,
            Action<Type> trustToType)
        {
            if (value == null)
            {
                writer.WriteNullReference();
                return;
            }

            if (value is IWhenCanSerialize conditional && !conditional.CanSerialize)
            {
                writer.WriteNullReference();
                return;
            }

            var runtimeType = value.GetType();
            if (!expectedType.IsAssignableFrom(runtimeType))
                throw new InvalidOperationException(
                    "Runtime value type is not assignable to the declared field type.");

            var typeName = runtimeType.AssemblyQualifiedName;
            if (string.IsNullOrEmpty(typeName))
                throw new InvalidOperationException("Runtime type does not have an assembly-qualified name.");

            if (runtimeType.IsValueType)
            {
                writer.WriteDynamicValueHeader();
                writer.WriteString(typeName);
                trustToType?.Invoke(runtimeType);
                GetCodec(runtimeType).WriteBody(writer, value, trustToType);
                return;
            }

            if (writer.BeginDynamicReference(value))
            {
                writer.WriteString(typeName);
                trustToType?.Invoke(runtimeType);
                GetCodec(runtimeType).WriteBody(writer, value, trustToType);
            }
        }

        public static object ReadDynamic(
            RuntimeReader reader,
            Type expectedType,
            Action<Type> trustToType)
        {
            return ReadDynamicAfterToken(
                reader,
                reader.ReadReferenceToken(),
                expectedType,
                trustToType);
        }

        public static object ReadDynamicAfterToken(
            RuntimeReader reader,
            RuntimeReferenceToken token,
            Type expectedType,
            Action<Type> trustToType)
        {
            if (token.Kind == 0)
                return null;

            if (token.Kind == 2)
            {
                var existing = reader.GetReference(token.Id);
                if (!expectedType.IsInstanceOfType(existing))
                    throw new InvalidDataException("Referenced object is not assignable to the declared field type.");
                return existing;
            }

            if (token.Kind != 3 && token.Kind != 4)
                throw new InvalidDataException("Expected a runtime-polymorphic object marker.");

            var typeName = reader.ReadString();
            if (string.IsNullOrWhiteSpace(typeName))
                throw new InvalidDataException("Runtime type name is missing.");

            var runtimeType = Type.GetType(typeName, throwOnError: false);
            if (runtimeType == null)
                throw new TypeLoadException("Runtime type could not be resolved: " + typeName);

            if (!expectedType.IsAssignableFrom(runtimeType))
                throw new InvalidDataException("Serialized runtime type is not assignable to the declared field type.");

            if (token.Kind == 3 && runtimeType.IsValueType)
                throw new InvalidDataException("A value type cannot use a reference-definition marker.");

            if (token.Kind == 4 && !runtimeType.IsValueType)
                throw new InvalidDataException("A reference type cannot use a value-definition marker.");

            trustToType?.Invoke(runtimeType);

            var codec = GetCodec(runtimeType);
            return token.Kind == 3
                ? codec.ReadNew(reader, token.Id, trustToType)
                : codec.ReadValue(reader, trustToType);
        }
    }
}
