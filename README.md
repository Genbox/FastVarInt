# FastVarInt

[![NuGet](https://img.shields.io/nuget/v/Genbox.FastVarInt.svg?style=flat-square&label=nuget)](https://www.nuget.org/packages/Genbox.FastVarInt/)
[![License](https://img.shields.io/github/license/Genbox/FastVarInt)](https://github.com/Genbox/FastVarInt/blob/main/LICENSE.txt)

Binary integer encodings and block compression for .NET, with allocation-free span APIs.

## Encodings

### Integer encodings

These encode one value at a time.

| Encoding              | 32-bit |       64-bit       |
|-----------------------|:------:|:------------------:|
| Bijou32               |   ✓   |                    |
| Bijou64               |        |         ✓         |
| CBOR                  |        |         ✓         |
| CompactSize (Bitcoin) |        |         ✓         |
| Dlugosz               |        |         ✓         |
| Git pack              |        |         ✓         |
| LEB128                |   ✓   |         ✓         |
| Prefix                |        |         ✓         |
| QUIC                  |        | ✓ (up to 62 bits) |
| SQLite                |        |         ✓         |
| SQLite4               |        |         ✓         |
| VARU64                |        |         ✓         |
| VLQ                   |        |         ✓         |
| vu128                 |   ✓   |         ✓         |

### Block encodings

These encode arrays.

| Encoding                    | 32-bit | 64-bit |
|-----------------------------|:------:|:------:|
| BP32                        |   ✓   |        |
| BP128                       |   ✓   |        |
| FastPFOR                    |   ✓   |        |
| Stream VByte                |   ✓   |        |
| Simple8b                    |   ✓   |        |
| Parquet DELTA_BINARY_PACKED |   ✓   |        |

### Transforms

These only change the values, to make them smaller before encoding.

| Transform                   | 32-bit | 64-bit |
|-----------------------------|:------:|:------:|
| ZigZag (signed to unsigned) |   ✓   |   ✓   |
| Delta (differences)         |   ✓   |   ✓   |

The 32-bit and 64-bit columns show the integer sizes each one is made for. Encodings with only 64-bit also take smaller values.

## Integer encoding

```csharp
using Genbox.FastVarInt.Value;

Span<byte> buffer = stackalloc byte[Leb128Encoding.Instance.MaxEncodedLength];
int length = Leb128Encoding.Instance.Encode(150UL, buffer);
// buffer[..length] contains 96 01.

if (Leb128Encoding.Instance.TryDecode(buffer[..length], out ulong value, out int bytesRead))
    Console.WriteLine($"{value} ({bytesRead} bytes)");
```

## Block encoding

```csharp
using Genbox.FastVarInt.Abstracts;
using Genbox.FastVarInt.Block;

uint[] values = new uint[256];
IIntegerBlockEncoding encoding = Bp128BlockEncoding.Instance;
byte[] buffer = new byte[encoding.GetMaxEncodedLength(values.Length)];
int length = encoding.Encode(values, buffer);

uint[] decoded = new uint[values.Length];
bool success = encoding.TryDecode(buffer.AsSpan(0, length), decoded, out int valuesWritten, out int bytesRead);
```

Sorted values take much less space as differences:

```csharp
Delta.Encode(values, values);      // In place. Then encode the differences.
Delta.Decode(decoded, decoded);    // After decoding them.
```

## Benchmarks

The times are averages per value, not per call. Blocks take less time per value because one call handles the whole array, often several values at a time with SIMD.

One value at a time, with 4096 random 32-bit values:

| Encoding    | Decode (ns/value) | Encode (ns/value) | Size (bytes/value) |
|-------------|------------------:|------------------:|-------------------:|
| CBOR        |              1.30 |              1.53 |               5.00 |
| QUIC        |              1.36 |              2.08 |               6.98 |
| vu128       |              1.50 |              1.73 |               4.94 |
| SQLite4     |              1.53 |              1.95 |               5.00 |
| CompactSize |              1.67 |              1.66 |               5.00 |
| VARU64      |              1.68 |              1.68 |               5.00 |
| Bijou64     |              1.77 |              2.07 |               5.00 |
| Dlugosz     |              1.84 |              1.89 |               4.97 |
| Bijou32     |              1.93 |              2.42 |               5.00 |
| Prefix      |              2.13 |              2.23 |               4.94 |
| VLQ         |              2.24 |              2.09 |               4.94 |
| LEB128      |              2.38 |              2.23 |               4.94 |
| SQLite      |              2.43 |              2.16 |               4.94 |
| Git pack    |              3.49 |              2.96 |               4.94 |

Blocks, with an array of 4096 random 16-bit values:

| Encoding                    | Decode (ns/value) | Encode (ns/value) | Size (bytes/value) |
|-----------------------------|------------------:|------------------:|-------------------:|
| BP128                       |              0.49 |              0.48 |               2.01 |
| Stream VByte                |              0.69 |              1.09 |               2.25 |
| BP32                        |              0.78 |              0.67 |               2.03 |
| FastPFOR                    |              0.81 |              1.29 |               2.02 |
| Simple8b                    |              1.19 |              3.68 |               2.62 |
| Parquet DELTA_BINARY_PACKED |              1.75 |              1.99 |               2.18 |

See the [development guide](https://github.com/Genbox/FastVarInt/blob/main/Docs/Development.md) for building and testing.

## License

[MIT](https://github.com/Genbox/FastVarInt/blob/main/LICENSE.txt), except for the PrefixVarint encoder and the FastPFOR width selection, which are adapted from Google and Daniel Lemire's code under Apache-2.0. See [third-party notices](https://github.com/Genbox/FastVarInt/blob/main/THIRD-PARTY-NOTICES.txt).
