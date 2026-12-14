using System.Buffers.Binary;
using System.Text;

namespace TF.Net.State;

/// <summary>
/// The light digest's byte encoding (docs/proposals.md §11.2): values of the gameplay fields, in schema order,
/// little-endian. bool = 1 byte; int32/uint32 = 4; int64/uint64 = 8; float/double = IEEE bits with −0.0 written
/// as +0.0 and every NaN as the canonical quiet NaN; vector2 = two floats; string = UTF-8 with a uint32 length,
/// bytes = uint32 length + bytes, null string/bytes/list = length 0xFFFFFFFF; list = uint32 count + elements;
/// nested struct = 1 presence byte (0 = null) + its gameplay fields. The digest is xxHash64 (seed 0) of the bytes.
/// The peer implementation writes the live values; TF.Net only fixes the encoding.
/// </summary>
public sealed class DigestWriter
{
    public const uint NullLength = 0xFFFFFFFF;

    private readonly List<byte> bytes = [];

    public ReadOnlySpan<byte> Written => bytes.ToArray();

    public ulong Digest() => XxHash64.Hash(bytes.ToArray());

    public void Bool(bool value) => bytes.Add(value ? (byte)1 : (byte)0);

    public void Int32(int value) => Put(stackalloc byte[4], s => BinaryPrimitives.WriteInt32LittleEndian(s, value));

    public void UInt32(uint value) => Put(stackalloc byte[4], s => BinaryPrimitives.WriteUInt32LittleEndian(s, value));

    public void Int64(long value) => Put(stackalloc byte[8], s => BinaryPrimitives.WriteInt64LittleEndian(s, value));

    public void UInt64(ulong value) => Put(stackalloc byte[8], s => BinaryPrimitives.WriteUInt64LittleEndian(s, value));

    public void Float(float value) => UInt32(float.IsNaN(value) ? 0x7FC00000u : BitConverter.SingleToUInt32Bits(value == 0 ? 0f : value));

    public void Double(double value) => UInt64(double.IsNaN(value) ? 0x7FF8000000000000UL : BitConverter.DoubleToUInt64Bits(value == 0 ? 0d : value));

    public void Vector2(float x, float y)
    {
        Float(x);
        Float(y);
    }

    public void String(string? value)
    {
        if (value == null)
        {
            UInt32(NullLength);
            return;
        }

        Bytes(Encoding.UTF8.GetBytes(value));
    }

    public void Bytes(ReadOnlySpan<byte> value)
    {
        UInt32((uint)value.Length);
        foreach (var b in value) bytes.Add(b);
    }

    public void NullBytes() => UInt32(NullLength);

    /// <summary>Count before the elements; <see cref="NullList"/> for a null list.</summary>
    public void ListCount(int count) => UInt32((uint)count);

    public void NullList() => UInt32(NullLength);

    /// <summary>Presence byte before a nested struct's fields.</summary>
    public void Present(bool present) => bytes.Add(present ? (byte)1 : (byte)0);

    private delegate void SpanWriter(Span<byte> span);

    private void Put(Span<byte> scratch, SpanWriter write)
    {
        write(scratch);
        foreach (var b in scratch) bytes.Add(b);
    }
}
