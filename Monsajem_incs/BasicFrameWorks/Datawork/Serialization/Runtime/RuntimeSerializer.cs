using System;
using System.Reflection;

namespace Monsajem_Incs.Serialization.Runtime
{
    /// <summary>
    /// Runtime-compiled serializer kept separate from the legacy Serialization engine.
    /// Each closed root type is compiled once and its generated delegates are cached.
    /// </summary>
    public static class RuntimeSerializer
    {
        public static byte[] Serialize<T>(
            T value,
            Action<Type> TrustToType = null,
            Action<MethodInfo> TrustToMethod = null)
        {
            if (TrustToMethod != null)
                throw new NotSupportedException(
                    "The runtime serializer does not serialize delegates or methods. TrustToMethod is not used.");

            return RuntimeSerializationRuntime.GetCodec(typeof(T))
                .Serialize(value, TrustToType);
        }

        public static T Deserialize<T>(
            byte[] Data,
            Action<Type> TrustToType = null,
            Action<MethodInfo> TrustToMethod = null)
        {
            if (TrustToMethod != null)
                throw new NotSupportedException(
                    "The runtime serializer does not deserialize delegates or methods. TrustToMethod is not used.");

            if (Data == null)
                throw new ArgumentNullException(nameof(Data));

            var result = RuntimeSerializationRuntime.GetCodec(typeof(T))
                .Deserialize(Data, 0, TrustToType);

            if (result.Position != Data.Length)
                throw new System.IO.InvalidDataException("Serialized payload contains trailing bytes.");

            return result.Value == null ? default : (T)result.Value;
        }

        public static T Deserialize<T>(
            byte[] Data,
            ref int From,
            Action<Type> TrustToType = null,
            Action<MethodInfo> TrustToMethod = null)
        {
            if (TrustToMethod != null)
                throw new NotSupportedException(
                    "The runtime serializer does not deserialize delegates or methods. TrustToMethod is not used.");

            if (Data == null)
                throw new ArgumentNullException(nameof(Data));

            var result = RuntimeSerializationRuntime.GetCodec(typeof(T))
                .Deserialize(Data, From, TrustToType);

            From = result.Position;
            return result.Value == null ? default : (T)result.Value;
        }

        /// <summary>
        /// Returns a fixed serialized size for scalar types; -1 means variable size.
        /// Complex value types are field-encoded and are therefore reported as variable.
        /// </summary>
        public static int SizeOf<T>() => GetFixedSize(typeof(T));

        private static int GetFixedSize(Type type)
        {
            if (type == typeof(bool) || type == typeof(byte) || type == typeof(sbyte))
                return 1;
            if (type == typeof(short) || type == typeof(ushort) || type == typeof(char))
                return 2;
            if (type == typeof(int) || type == typeof(uint) || type == typeof(float))
                return 4;
            if (type == typeof(long) || type == typeof(ulong) || type == typeof(double) ||
                type == typeof(DateTime) || type == typeof(TimeSpan))
                return 8;
            if (type == typeof(Guid) || type == typeof(decimal) || type == typeof(DateTimeOffset))
                return 16;
            return -1;
        }
    }

    public static class RuntimeSerializationExtensions
    {
        public static byte[] SerializeRuntime<T>(
            this T value,
            Action<Type> TrustToType = null)
        {
            return RuntimeSerializer.Serialize(value, TrustToType);
        }

        public static T DeserializeRuntime<T>(
            this byte[] data,
            Action<Type> TrustToType = null)
        {
            return RuntimeSerializer.Deserialize<T>(data, TrustToType);
        }

        public static T DeserializeRuntime<T>(
            this byte[] data,
            ref int From,
            Action<Type> TrustToType = null)
        {
            return RuntimeSerializer.Deserialize<T>(data, ref From, TrustToType);
        }
    }
}
