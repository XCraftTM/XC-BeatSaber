#nullable enable
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace XC.Protocol.Serialization
{
    /// <summary>
    /// Minimal little-endian binary writer used by every packet.
    /// </summary>
    /// <remarks>
    /// We use our own writer instead of LiteNetLib's NetDataWriter so that
    /// XC.Protocol stays independent of the transport library.
    /// </remarks>
    public sealed class XcWriter
    {
        private const int DefaultCapacityBytes = 256;
        private const int MinCapacityBytes = 16;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        private byte[] _buffer;

        /// <summary>Creates an empty writer.</summary>
        public XcWriter(int initialCapacityBytes = DefaultCapacityBytes)
        {
            _buffer = new byte[Math.Max(MinCapacityBytes, initialCapacityBytes)];
        }

        /// <summary>Number of bytes written so far.</summary>
        public int Length { get; private set; }

        /// <summary>Resets the writer so the buffer can be reused.</summary>
        public void Clear() => Length = 0;

        /// <summary>Copies the written bytes into a new array.</summary>
        public byte[] ToArray()
        {
            var result = new byte[Length];
            Buffer.BlockCopy(_buffer, 0, result, 0, Length);
            return result;
        }

        /// <summary>Writes one byte.</summary>
        public void WriteByte(byte value)
        {
            EnsureCapacity(1);
            _buffer[Length++] = value;
        }

        /// <summary>Writes a bool as one byte (0 or 1).</summary>
        public void WriteBool(bool value) => WriteByte(value ? (byte)1 : (byte)0);

        /// <summary>Writes an unsigned 16-bit integer.</summary>
        public void WriteUShort(ushort value)
        {
            EnsureCapacity(2);
            _buffer[Length++] = (byte)value;
            _buffer[Length++] = (byte)(value >> 8);
        }

        /// <summary>Writes a signed 32-bit integer.</summary>
        public void WriteInt(int value) => WriteUInt(unchecked((uint)value));

        /// <summary>Writes an unsigned 32-bit integer.</summary>
        public void WriteUInt(uint value)
        {
            EnsureCapacity(4);
            for (int i = 0; i < 4; i++)
            {
                _buffer[Length++] = (byte)(value >> (8 * i));
            }
        }

        /// <summary>Writes a signed 64-bit integer.</summary>
        public void WriteLong(long value)
        {
            EnsureCapacity(8);
            ulong bits = unchecked((ulong)value);
            for (int i = 0; i < 8; i++)
            {
                _buffer[Length++] = (byte)(bits >> (8 * i));
            }
        }

        /// <summary>Writes a 32-bit float (IEEE 754) without allocating.</summary>
        public void WriteFloat(float value)
        {
            var bits = new FloatBits { Float = value };
            WriteUInt(bits.UInt);
        }

        /// <summary>
        /// Writes a UTF-8 string with a ushort byte-length prefix.
        /// Throws if the string has more than <paramref name="maxChars"/> characters,
        /// so senders notice limit violations before the receiver drops the packet.
        /// </summary>
        public void WriteString(string? value, int maxChars)
        {
            string text = value ?? string.Empty;
            if (text.Length > maxChars)
            {
                throw new XcProtocolException($"String longer than {maxChars} characters.");
            }

            int byteCount = Utf8.GetByteCount(text);
            if (byteCount > ushort.MaxValue)
            {
                throw new XcProtocolException($"Encoded string exceeds {ushort.MaxValue} bytes.");
            }

            WriteUShort((ushort)byteCount);
            EnsureCapacity(byteCount);
            Utf8.GetBytes(text, 0, text.Length, _buffer, Length);
            Length += byteCount;
        }

        /// <summary>Writes a byte array with a ushort length prefix (at most <paramref name="maxBytes"/>).</summary>
        public void WriteBytes(byte[] value, int maxBytes)
        {
            if (value.Length > maxBytes || value.Length > ushort.MaxValue)
            {
                throw new XcProtocolException($"Byte array has {value.Length} bytes, limit is {maxBytes}.");
            }

            WriteUShort((ushort)value.Length);
            EnsureCapacity(value.Length);
            Buffer.BlockCopy(value, 0, _buffer, Length, value.Length);
            Length += value.Length;
        }

        /// <summary>
        /// Writes a list count. Throws if it exceeds <paramref name="maxCount"/>,
        /// mirroring <see cref="XcReader.ReadCount"/>.
        /// </summary>
        public void WriteCount(int count, int maxCount)
        {
            if (count < 0 || count > maxCount || count > ushort.MaxValue)
            {
                throw new XcProtocolException($"List has {count} entries, limit is {maxCount}.");
            }

            WriteUShort((ushort)count);
        }

        private void EnsureCapacity(int additionalBytes)
        {
            int required = Length + additionalBytes;
            if (required <= _buffer.Length)
            {
                return;
            }

            int doubled = _buffer.Length <= int.MaxValue / 2 ? _buffer.Length * 2 : int.MaxValue;
            int newSize = Math.Max(required, doubled);
            Array.Resize(ref _buffer, newSize);
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct FloatBits
        {
            [FieldOffset(0)]
            public float Float;

            [FieldOffset(0)]
            public uint UInt;
        }
    }
}
