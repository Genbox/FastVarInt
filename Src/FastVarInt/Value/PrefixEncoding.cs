// SPDX-License-Identifier: Apache-2.0
// Copyright 2020 Google LLC.
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//     https://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.
//
// See THIRD-PARTY-NOTICES.txt.
//
// Encode is adapted from libtextclassifier utils/base/prefixvarint.h (adbbad2e0138453af45cc08cb3d04317ae2b8ba1).
// Modified by Ian Qvist: C# port writing to a span; the length calculation and the decoder are original.

using System.Runtime.CompilerServices;
using Genbox.FastVarInt.Abstracts;
using Genbox.FastVarInt.Helpers;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Genbox.FastVarInt.Value;

/// <summary>
/// PrefixVarInt unsigned integer encoding. The first byte stores both a unary byte-length prefix and the low value bits, followed by little-endian payload bytes.
/// Reference: libtextclassifier PrefixVarint, https://chromium.googlesource.com/chromiumos/third_party/libtextclassifier/+/adbbad2e0138453af45cc08cb3d04317ae2b8ba1/utils/base/prefixvarint.h
/// </summary>
public sealed class PrefixEncoding : IIntegerEncoding
{
    private PrefixEncoding() {}

    /// <summary>Gets the shared encoding instance.</summary>
    public static PrefixEncoding Instance { get; } = new PrefixEncoding();

    /// <inheritdoc />
    public ulong MaxValue => ulong.MaxValue;

    /// <inheritdoc />
    public int MaxEncodedLength => 9;

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetEncodedLength(ulong value)
    {
        if (value < 1UL << 7)
            return 1;

        int bitLength = 64 - (int)ulong.LeadingZeroCount(value);
        return Math.Min(9, (bitLength + 6) / 7);
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Encode(ulong value, Span<byte> destination)
    {
        unchecked
        {
            if (value < 1UL << 7)
            {
                destination[0] = (byte)value;
                return 1;
            }

            if (value < 1UL << 14)
            {
                destination[0] = (byte)(0x80 | (value & 0x3f));
                destination[1] = (byte)(value >> 6);
                return 2;
            }

            if (value < 1UL << 21)
            {
                destination[0] = (byte)(0xc0 | (value & 0x1f));
                destination[1] = (byte)(value >> 5);
                destination[2] = (byte)(value >> 13);
                return 3;
            }

            if (value < 1UL << 28)
            {
                WriteUInt32LittleEndian(destination, (uint)(0xe0 | (value & 0x0f) | ((value >> 4) << 8)));
                return 4;
            }

            if (value < 1UL << 35)
            {
                destination[0] = (byte)(0xf0 | (value & 0x07));
                destination[1] = (byte)(value >> 3);
                destination[2] = (byte)(value >> 11);
                destination[3] = (byte)(value >> 19);
                destination[4] = (byte)(value >> 27);
                return 5;
            }

            if (value < 1UL << 42)
            {
                destination[0] = (byte)(0xf8 | (value & 0x03));
                destination[1] = (byte)(value >> 2);
                destination[2] = (byte)(value >> 10);
                destination[3] = (byte)(value >> 18);
                destination[4] = (byte)(value >> 26);
                destination[5] = (byte)(value >> 34);
                return 6;
            }

            if (value < 1UL << 49)
            {
                destination[0] = (byte)(0xfc | (value & 0x01));
                destination[1] = (byte)(value >> 1);
                destination[2] = (byte)(value >> 9);
                destination[3] = (byte)(value >> 17);
                destination[4] = (byte)(value >> 25);
                destination[5] = (byte)(value >> 33);
                destination[6] = (byte)(value >> 41);
                return 7;
            }

            if (value < 1UL << 56)
            {
                WriteUInt64LittleEndian(destination, 0xfe | (value << 8));
                return 8;
            }

            destination[0] = 0xff;
            WriteUInt64LittleEndian(destination.Slice(1), value);
            return 9;
        }
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryDecode(ReadOnlySpan<byte> source, out ulong value, out int bytesRead)
    {
        value = 0;
        bytesRead = 0;

        if (source.IsEmpty)
            return false;

        byte first = source[0];

        if (first < 0x80)
        {
            value = first;
            bytesRead = 1;
            return true;
        }

        int length = GetLengthFromFirstByte(first);
        if (source.Length < length)
            return false;

        value = length switch
        {
            2 => (first & 0x3fUL) | ((ulong)source[1] << 6),
            3 => (first & 0x1fUL) | ((ulong)source[1] << 5) | ((ulong)source[2] << 13),
            4 => (first & 0x0fUL) | ((ulong)source[1] << 4) | ((ulong)source[2] << 12) | ((ulong)source[3] << 20),
            5 => (first & 0x07UL) | ((ulong)source[1] << 3) | ((ulong)source[2] << 11) | ((ulong)source[3] << 19) | ((ulong)source[4] << 27),
            6 => (first & 0x03UL) | ((ulong)source[1] << 2) | ((ulong)source[2] << 10) | ((ulong)source[3] << 18) | ((ulong)source[4] << 26) | ((ulong)source[5] << 34),
            7 => (first & 0x01UL) | ((ulong)source[1] << 1) | ((ulong)source[2] << 9) | ((ulong)source[3] << 17) | ((ulong)source[4] << 25) | ((ulong)source[5] << 33) | ((ulong)source[6] << 41),
            8 => EncodingHelper.ReadUInt64LE(source.Slice(1), 7),
            _ => ReadUInt64LittleEndian(source.Slice(1))
        };

        bytesRead = length;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetLengthFromFirstByte(byte first) => first switch
    {
        < 0xc0 => 2,
        < 0xe0 => 3,
        < 0xf0 => 4,
        < 0xf8 => 5,
        < 0xfc => 6,
        < 0xfe => 7,
        _ => first == 0xfe ? 8 : 9
    };
}