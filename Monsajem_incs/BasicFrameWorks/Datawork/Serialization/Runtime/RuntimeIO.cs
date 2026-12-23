using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;

namespace Monsajem_Incs.Serialization.Runtime
{
    public sealed class RuntimeWriter
    {
        private readonly ArrayBufferWriter<byte> _buffer = new ArrayBufferWriter<byte>();
        private readonly Dictionary<object, int> _references =
            new Dictionary<object, int>(ObjectReferenceComparer.Instance);
        private int _nextReferenceId;

        public void WriteByte(byte value)
        {
            var span = _buffer.GetSpan(1);
            span[0] = value;
            _buffer.Advance(1);
        }

        public void WriteBoolean(bool value) => WriteByte(value ? (byte)1 : (byte)0);

        public void WriteInt16(short value)
        {
            var span = _buffer.GetSpan(2);
            BinaryPrimitives.WriteInt16LittleEndian(span, value);
            _buffer.Advance(2);
        }

        public void WriteUInt16(ushort value)
        {
            var span = _buffer.GetSpan(2);
            BinaryPrimitives.WriteUInt16LittleEndian(span, value);
            _buffer.Advance(2);
        }

        public void WriteInt32(int value)
        {
            var span = _buffer.GetSpan(4);
            BinaryPrimitives.WriteInt32LittleEndian(span, value);
            _buffer.Advance(4);
        }

        public void WriteUInt32(uint value)
        {
            var span = _buffer.GetSpan(4);
            BinaryPrimitives.WriteUInt32LittleEndian(span, value);
            _buffer.Advance(4);
        }

        public void WriteInt64(long value)
        {
            var span = _buffer.GetSpan(8);
            BinaryPrimitives.WriteInt64LittleEndian(span, value);
            _buffer.Advance(8);
        }

        public void WriteUInt64(ulong value)
        {
            var span = _buffer.GetSpan(8);
            BinaryPrimitives.WriteUInt64LittleEndian(span, value);
            _buffer.Advance(8);
        }

        public void WriteSingle(float value) => WriteInt32(BitConverter.SingleToInt32Bits(value));
        public void WriteDouble(double value) => WriteInt64(BitConverter.DoubleToInt64Bits(value));

        public void WriteDecimal(decimal value)
        {
            Span<int> bits = stackalloc int[4];
            decimal.GetBits(value, bits);
            WriteInt32(bits[0]);
            WriteInt32(bits[1]);
            WriteInt32(bits[2]);
            WriteInt32(bits[3]);
        }

        public void WriteGuid(Guid value)
        {
            Span<byte> bytes = stackalloc byte[16];
            value.TryWriteBytes(bytes);
            WriteRawBytes(bytes);
        }

        public void WriteDateTime(DateTime value) => WriteInt64(value.ToBinary());
        public void WriteTimeSpan(TimeSpan value) => WriteInt64(value.Ticks);

        public void WriteDateTimeOffset(DateTimeOffset value)
        {
            WriteInt64(value.Ticks);
            WriteInt64(value.Offset.Ticks);
        }

        public void WriteString(string value)
        {
            if (value == null)
            {
                WriteInt32(-1);
                return;
            }

            var bytes = Encoding.UTF8.GetBytes(value);
            WriteInt32(bytes.Length);
            WriteRawBytes(bytes);
        }

        public void WriteLength(int length) => WriteInt32(length);

        public void WriteRawBytes(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length == 0)
                return;

            bytes.CopyTo(_buffer.GetSpan(bytes.Length));
            _buffer.Advance(bytes.Length);
        }

        public void WriteNullReference() => WriteByte(0);

        /// <summary>
        /// Writes a known-type reference token. Returns true only for the first
        /// occurrence, in which case the caller must write the object's body.
        /// </summary>
        public bool BeginReference(object value)
        {
            if (value == null)
            {
                WriteByte(0);
                return false;
            }

            if (_references.TryGetValue(value, out var existingId))
            {
                WriteByte(2);
                WriteInt32(existingId);
                return false;
            }

            var id = _nextReferenceId++;
            _references.Add(value, id);
            WriteByte(1);
            WriteInt32(id);
            return true;
        }

        /// <summary>
        /// Writes a runtime-polymorphic reference token.
        /// Marker 3 identifies a new object whose runtime type name follows.
        /// </summary>
        public bool BeginDynamicReference(object value)
        {
            if (value == null)
            {
                WriteByte(0);
                return false;
            }

            if (_references.TryGetValue(value, out var existingId))
            {
                WriteByte(2);
                WriteInt32(existingId);
                return false;
            }

            var id = _nextReferenceId++;
            _references.Add(value, id);
            WriteByte(3);
            WriteInt32(id);
            return true;
        }

        public void WriteDynamicValueHeader() => WriteByte(4);

        public byte[] ToArray() => _buffer.WrittenSpan.ToArray();

        private sealed class ObjectReferenceComparer : IEqualityComparer<object>
        {
            public static readonly ObjectReferenceComparer Instance = new ObjectReferenceComparer();

            public new bool Equals(object left, object right) => ReferenceEquals(left, right);

            public int GetHashCode(object value) => RuntimeHelpers.GetHashCode(value);
        }
    }

    public readonly struct RuntimeReferenceToken
    {
        public RuntimeReferenceToken(byte kind, int id)
        {
            Kind = kind;
            Id = id;
        }

        public byte Kind { get; }
        public int Id { get; }
    }

    public sealed class RuntimeReader
    {
        private const int MaxCollectionLength = 100_000_000;
        private readonly byte[] _data;
        private readonly Dictionary<int, object> _references = new Dictionary<int, object>();

        public RuntimeReader(byte[] data, int offset = 0)
        {
            _data = data ?? throw new ArgumentNullException(nameof(data));
            if ((uint)offset > (uint)data.Length)
                throw new ArgumentOutOfRangeException(nameof(offset));

            Position = offset;
        }

        public int Position { get; private set; }
        public int Remaining => _data.Length - Position;

        private ReadOnlySpan<byte> Take(int length)
        {
            if (length < 0 || length > Remaining)
                throw new InvalidDataException("Serialized input ended unexpectedly.");

            var result = new ReadOnlySpan<byte>(_data, Position, length);
            Position += length;
            return result;
        }

        public byte ReadByte() => Take(1)[0];

        public bool ReadBoolean()
        {
            var value = ReadByte();
            if (value > 1)
                throw new InvalidDataException("Invalid Boolean value.");
            return value != 0;
        }

        public short ReadInt16() => BinaryPrimitives.ReadInt16LittleEndian(Take(2));
        public ushort ReadUInt16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
        public int ReadInt32() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));
        public uint ReadUInt32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
        public long ReadInt64() => BinaryPrimitives.ReadInt64LittleEndian(Take(8));
        public ulong ReadUInt64() => BinaryPrimitives.ReadUInt64LittleEndian(Take(8));
        public float ReadSingle() => BitConverter.Int32BitsToSingle(ReadInt32());
        public double ReadDouble() => BitConverter.Int64BitsToDouble(ReadInt64());

        public decimal ReadDecimal()
        {
            var lo = ReadInt32();
            var mid = ReadInt32();
            var hi = ReadInt32();
            var flags = ReadInt32();

            var negative = (flags & int.MinValue) != 0;
            var scale = (byte)((flags >> 16) & 0x7F);
            return new decimal(lo, mid, hi, negative, scale);
        }

        public Guid ReadGuid() => new Guid(Take(16));
        public DateTime ReadDateTime() => DateTime.FromBinary(ReadInt64());
        public TimeSpan ReadTimeSpan() => TimeSpan.FromTicks(ReadInt64());

        public DateTimeOffset ReadDateTimeOffset()
        {
            var ticks = ReadInt64();
            var offsetTicks = ReadInt64();
            return new DateTimeOffset(ticks, TimeSpan.FromTicks(offsetTicks));
        }

        public string ReadString()
        {
            var length = ReadInt32();
            if (length == -1)
                return null;
            if (length < 0 || length > MaxCollectionLength || length > Remaining)
                throw new InvalidDataException("Invalid UTF-8 string length.");

            return Encoding.UTF8.GetString(Take(length));
        }

        public int ReadLength()
        {
            var length = ReadInt32();
            if (length < 0 || length > MaxCollectionLength)
                throw new InvalidDataException("Invalid collection length.");
            return length;
        }

        public byte[] ReadRawBytes(int length) => Take(length).ToArray();

        public void ReadRawBytes(Span<byte> destination) => Take(destination.Length).CopyTo(destination);

        public RuntimeReferenceToken ReadReferenceToken()
        {
            var kind = ReadByte();
            switch (kind)
            {
                case 0:
                case 4:
                    return new RuntimeReferenceToken(kind, -1);
                case 1:
                case 2:
                case 3:
                    return new RuntimeReferenceToken(kind, ReadInt32());
                default:
                    throw new InvalidDataException("Unknown object-reference marker.");
            }
        }

        public void RegisterReference(int id, object value)
        {
            if (id < 0 || value == null)
                throw new InvalidDataException("Invalid object-reference registration.");

            if (_references.ContainsKey(id))
                throw new InvalidDataException("Duplicate object-reference identifier.");

            _references.Add(id, value);
        }

        public object GetReference(int id)
        {
            if (!_references.TryGetValue(id, out var value))
                throw new InvalidDataException("Reference points to an unknown object.");

            return value;
        }

        public void EnsureFullyConsumed()
        {
            if (Remaining != 0)
                throw new InvalidDataException("Serialized payload contains trailing bytes.");
        }
    }
}
