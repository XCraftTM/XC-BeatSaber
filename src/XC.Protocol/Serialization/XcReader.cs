#nullable enable
using System;
using System.Text;

namespace XC.Protocol.Serialization
{
    /// <summary>
    /// Bounds-checked little-endian binary reader, counterpart of <see cref="XcWriter"/>.
    /// </summary>
    /// <remarks>
    /// Every read validates the remaining length and throws
    /// <see cref="XcProtocolException"/> instead of reading garbage, because the
    /// server reads data from untrusted clients.
    /// </remarks>
    public sealed class XcReader
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        private readonly byte[] _data;
        private readonly int _end;
        private readonly byte[] _floatScratch = new byte[4];
        private int _position;

        /// <summary>Creates a reader over <paramref name="count"/> bytes starting at <paramref name="offset"/>.</summary>
        public XcReader(byte[] data, int offset, int count)
        {
            if (offset < 0 || count < 0 || offset > data.Length || count > data.Length - offset)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }

            _data = data;
            _position = offset;
            _end = offset + count;
        }

        /// <summary>Creates a reader over the whole array.</summary>
        public XcReader(byte[] data) : this(data, 0, data.Length)
        {
        }

        /// <summary>Bytes that have not been read yet.</summary>
        public int Remaining => _end - _position;

        /// <summary>Reads one byte.</summary>
        public byte ReadByte()
        {
            Require(1);
            return _data[_position++];
        }

        /// <summary>Reads a bool; any value other than 0 or 1 is rejected.</summary>
        public bool ReadBool()
        {
            byte value = ReadByte();
            if (value > 1)
            {
                throw new XcProtocolException("Invalid bool value.");
            }

            return value == 1;
        }

        /// <summary>Reads an unsigned 16-bit integer.</summary>
        public ushort ReadUShort()
        {
            Require(2);
            int value = _data[_position] | (_data[_position + 1] << 8);
            _position += 2;
            return (ushort)value;
        }

        /// <summary>Reads a signed 32-bit integer.</summary>
        public int ReadInt() => unchecked((int)ReadUInt());

        /// <summary>Reads an unsigned 32-bit integer.</summary>
        public uint ReadUInt()
        {
            Require(4);
            uint value = 0;
            for (int i = 0; i < 4; i++)
            {
                value |= (uint)_data[_position++] << (8 * i);
            }

            return value;
        }

        /// <summary>Reads a signed 64-bit integer.</summary>
        public long ReadLong()
        {
            Require(8);
            ulong value = 0;
            for (int i = 0; i < 8; i++)
            {
                value |= (ulong)_data[_position++] << (8 * i);
            }

            return unchecked((long)value);
        }

        /// <summary>Reads a 32-bit float; NaN and infinity are rejected.</summary>
        public float ReadFloat()
        {
            Require(4);
            float value;
            if (BitConverter.IsLittleEndian)
            {
                value = BitConverter.ToSingle(_data, _position);
            }
            else
            {
                _floatScratch[0] = _data[_position + 3];
                _floatScratch[1] = _data[_position + 2];
                _floatScratch[2] = _data[_position + 1];
                _floatScratch[3] = _data[_position];
                value = BitConverter.ToSingle(_floatScratch, 0);
            }

            _position += 4;
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                throw new XcProtocolException("Float is not finite.");
            }

            return value;
        }

        /// <summary>Reads a length-prefixed UTF-8 string with at most <paramref name="maxChars"/> characters.</summary>
        public string ReadString(int maxChars)
        {
            int byteLength = ReadUShort();

            // UTF-8 needs at most 3 bytes per UTF-16 char; anything longer cannot be valid.
            if (byteLength > maxChars * 3)
            {
                throw new XcProtocolException("String byte length exceeds limit.");
            }

            Require(byteLength);
            string text;
            try
            {
                text = Utf8.GetString(_data, _position, byteLength);
            }
            catch (ArgumentException)
            {
                throw new XcProtocolException("String is not valid UTF-8.");
            }

            _position += byteLength;
            if (text.Length > maxChars)
            {
                throw new XcProtocolException($"String longer than {maxChars} characters.");
            }

            return text;
        }

        /// <summary>Reads a byte array written by XcWriter.WriteBytes (at most <paramref name="maxBytes"/>).</summary>
        public byte[] ReadBytes(int maxBytes)
        {
            int length = ReadUShort();
            if (length > maxBytes)
            {
                throw new XcProtocolException($"Byte array has {length} bytes, limit is {maxBytes}.");
            }

            Require(length);
            var result = new byte[length];
            Buffer.BlockCopy(_data, _position, result, 0, length);
            _position += length;
            return result;
        }

        /// <summary>Reads a byte and checks that it is a defined value of enum <typeparamref name="TEnum"/>.</summary>
        public TEnum ReadEnum<TEnum>() where TEnum : struct, Enum
        {
            byte raw = ReadByte();
            object value = Enum.ToObject(typeof(TEnum), raw);
            if (!Enum.IsDefined(typeof(TEnum), value))
            {
                throw new XcProtocolException($"Invalid {typeof(TEnum).Name} value {raw}.");
            }

            return (TEnum)value;
        }

        /// <summary>Reads a list count and validates it against <paramref name="maxCount"/>.</summary>
        public int ReadCount(int maxCount)
        {
            int count = ReadUShort();
            if (count > maxCount)
            {
                throw new XcProtocolException($"List has {count} entries, limit is {maxCount}.");
            }

            return count;
        }

        private void Require(int bytes)
        {
            if (bytes < 0 || bytes > _end - _position)
            {
                throw new XcProtocolException("Unexpected end of packet.");
            }
        }
    }
}
