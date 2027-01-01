---
title: "Blind Index Specification"
category: "reference"
order: 10
keywords: ["blind index", "hmac", "hkdf", "searchable encryption", "interoperability", "test vectors", "normalization"]
related: ["AttributeReference.md", "ErrorHandling.md"]
---

[Documentation](../README.md) > [Reference](README.md) > Blind Index Specification

# Blind Index Specification

This page defines the text that a blind index stores, independently of .NET. A client in any language that follows it writes and searches the same bytes as Oproto.FluentDynamoDb. The key words MUST and MUST NOT are used as in RFC 2119.

A blind index is a second attribute that holds a keyed hash (HMAC-SHA-256) of a plaintext, so that two items with the same plaintext can be found by equality without storing or sending the plaintext. The text is computed from the plaintext, a tenant id, the DynamoDB attribute name of the index attribute, a normalization rule and a truncation length, with a key that is not the key that encrypts the field.

The stored text of date and time values, which is the other stored-format reference for clients that are not .NET, is on the [Stored Formats](StoredFormats.md) page.

The conformance vectors are in [`test-vectors.json`](../../Oproto.FluentDynamoDb.UnitTests/BlindIndex/test-vectors.json). The .NET tests load that file and compare every field byte for byte. The vectors were computed by a Python reference implementation, recomputed by an independent Node.js implementation that shares no code with it, and checked with the `openssl` command line. The .NET tests recompute them a third time with the BCL types `HMACSHA256` and `HKDF`, without any of the library's blind index code. The reference programs are not part of this repository.

## Inputs

For one index attribute of one item a writer needs:

| Input | Rule |
|---|---|
| Key | The secret of a key version, never the key that encrypts the field. How the HMAC key is obtained from it is the key profile below. |
| `keyVersion` | An integer from 1 to 2147483647. It selects the key. It is **not** part of the stored text. |
| `contextId` | The tenant or context id: a Unicode string or none. See "Canonical context id". At most 512 octets in UTF-8. |
| `label` | The DynamoDB attribute name of the index attribute, for example `ssn_idx`. It keeps two indexes from sharing digests: the same value under another label gives another digest (V07). At most 255 octets in UTF-8. Renaming the attribute changes every digest. |
| `normalizer` | One of the five rules below. Fixed per index. |
| `bits` | An integer from 8 to 256: the truncation length. Fixed per index. It is not stored in the item. |
| `value` | The plaintext, a Unicode string. |

The tenant id, the label, the normalizer, `bits` and `keyVersion` are the contract between every writer and every searcher of an index. The stored text names none of them.

### Canonical context id

`effectiveContextId` is **none** when `contextId` is null, is empty, or consists only of code points of the White_Space set that `Trim` removes (see Normalization). Otherwise it is `contextId` unchanged: an id that holds other characters is not trimmed or changed. Every later use (the key, the message, the length limit) uses `effectiveContextId`. So `null`, `""` and `" "` can never select different keys (V01, V19, V23 and the key derivation vectors KD1 and KD2 are equal), and a tenant whose id is only white space is the same as no tenant.

### A value that has no index

A `value` that is null, or that is empty after normalization, has **no index** (V18, V20). The writer MUST NOT write the attribute, MUST remove it when the item is updated, and MUST NOT compute a key or a MAC for it. A DynamoDB key attribute cannot be empty, so no text is defined for an empty value.

## Normalization

`normalized = normalizer(value)`. The rules work on Unicode code points and never depend on a locale or a platform setting.

| Name | Definition |
|---|---|
| `None` | `normalized = value`. |
| `Trim` | Remove code points of the Unicode White_Space property from the start and from the end, repeatedly. The set is exactly: U+0009 to U+000D, U+0020, U+0085, U+00A0, U+1680, U+2000 to U+200A, U+2028, U+2029, U+202F, U+205F and U+3000 (25 code points). Nothing else is removed. Do not use a platform "is white space" or "trim" function: they differ, for example Python `str.strip` also strips U+001C to U+001F. |
| `AsciiLowercase` | Replace each of the 26 code points U+0041 to U+005A with the code point 32 higher. Every other code point is unchanged: no Unicode case mapping, no locale. `Ä` stays `Ä` (V14). |
| `Email` | `AsciiLowercase(Trim(value))`. Nothing else: no plus-address handling, no dot removal. |
| `DigitsOnly` | Keep only U+0030 to U+0039, in order. Other decimal digits, for example U+0661, are dropped. |

No Unicode normalization form (NFC, NFD, NFKC) is applied: `"Jos\u00E9"` and `"Jose\u0301"` give different digests with `None` (V12, V13).

## The message

The message is the concatenation of four fields. Each field is a 4-octet big-endian unsigned length followed by that many octets:

```text
M = field(DOMAIN) || field(UTF8(effectiveContextId or "")) || field(UTF8(label)) || field(UTF8(normalized))
field(x) = uint32_be(len(x)) || x
DOMAIN   = the 36 ASCII octets of "oproto.fluentdynamodb.blind-index.v1"
```

- `UTF8` is strict. A lone surrogate, or any other value that is not a sequence of Unicode scalar values, is an **error**: the writer MUST fail and MUST NOT substitute U+FFFD (E01, E06). A strict encoder is not the default of every platform: .NET's `Encoding.UTF8.GetBytes` substitutes silently, and the library uses a throwing encoder.
- `len(normalized)` MUST be at most 2048 octets (V21 is exactly 2048, E03 is 2049). With the other limits the whole message is at most 2867 octets.
- The message holds only the domain constant, the canonical context id, the label and the normalized value. The key version is not in it.
- The domain constant is the algorithm version. A later algorithm that is not HMAC-SHA-256 over this message uses another constant and another attribute.

Example (V01: no tenant, `ssn_idx`, `None`, `"123-45-6789"`), the four fields:

```text
00000024 6f70726f746f2e666c75656e7464796e616d6f64622e626c696e642d696e6465782e7631   DOMAIN (36 octets)
00000000                                                                           effectiveContextId (none: 0 octets)
00000007 73736e5f696478                                                           "ssn_idx"
0000000b 3132332d34352d36373839                                                   "123-45-6789"
```

## The key and the MAC

`tag = HMAC-SHA-256(effectiveKey, M)` is 32 octets (RFC 2104). `effectiveKey` comes from one of two key profiles. The profile is part of the contract between all writers and searchers of an index. The stored text does not name it.

### Profile L: a master key, a derived key per tenant

```text
masterKey    = the secret of keyVersion, at least 32 octets
salt         = 32 octets of 0x00
info         = field(DOMAIN_KEY) || field(UTF8(effectiveContextId or ""))
DOMAIN_KEY   = the 40 ASCII octets of "oproto.fluentdynamodb.blind-index.key.v1"
effectiveKey = HKDF-SHA-256(IKM = masterKey, salt, info, L = 32)      (RFC 5869: Extract, then Expand)
```

- The key is derived **always**, also when there is no tenant (`info` then holds a zero-length context field). The master key is never used as an HMAC key. A tenant has its own key, and the leak of one derived key exposes that tenant only.
- Each key version has its own master key. The version is not an input of `info`: version 2 of V16 gives another digest because it uses another master key.
- The derivation is the same for every index attribute. The label separates attributes through the message, not through the key.
- An implementation MAY cache derived keys, bounded in size, and MUST NOT let a cache change any result.

The master keys of the vectors are `MK1 = 000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f` for key version 1 and `MK2 = 202122232425262728292a2b2c2d2e2f303132333435363738393a3b3c3d3e3f` for key version 2.

### Profile K: a key that stays in a key service

A key service that cannot export its key computes `HMAC-SHA-256(key, M)` for the same message. For AWS KMS the call is `GenerateMac` with `MacAlgorithm = HMAC_SHA_256` on a key with key spec `HMAC_256` and key usage `GENERATE_VERIFY_MAC`. KMS accepts a message of at most 4096 octets, and the limits above keep `M` at most 2867 octets.

```text
keyId = mapping(keyVersion, effectiveContextId)       configuration of the deployment
tag   = GenerateMac(KeyId = keyId, MacAlgorithm = HMAC_SHA_256, Message = M)
```

- There is no derivation in this profile: a different key per tenant exists only if the mapping returns a different key for each tenant. A mapping that returns one key for every tenant separates tenants in the message only.
- **The mapping returns the key id or the key ARN of a fixed key, never an alias.** An alias (`alias/name`, or an ARN whose resource part starts with `alias/`) can be pointed at another key without any change to the mapping, and every stored value of that key version would become unsearchable with nothing in the item to show why. A writer MUST reject an alias. The .NET hasher checks only those two shapes and leaves every other malformed key reference to KMS.
- For one key version the mapping `(keyVersion, tenant) -> key` MUST NOT change to a key with different key material. A rotation creates a new key version and a new index attribute. Pointing a key version at another key id is acceptable only for a key with identical key material.
- The mapping is deployment configuration. It is not in the stored text and is not derivable from this page. The operator gives every writer the table `(keyVersion, tenant) -> key id or key ARN` (or the rule that produces it), permission for `kms:GenerateMac` on those keys, and this page for the message. A writer that cannot call KMS cannot write the index and the item stays unindexed.
- KMS documents that its HMAC conforms to RFC 2104. A key that KMS holds cannot be exported, so a test cannot compare the KMS output with a local HMAC of the same key material: that equality rests on the KMS documentation and is not verified by a test of this repository. The vectors DK1 to DK3 apply the message of this page with a raw key used as it is, `000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f` (the same octets as MK1), so a port can test the message and the HMAC of this profile without the service. The .NET tests run them through a substitute KMS client whose key holds those octets.
- An index uses one profile. A KMS key cannot be loaded into a local hasher, so an index written with profile K cannot be searched with profile L, and the reverse. Switching changes every digest and is done with a new index attribute.

A MAC that is not exactly 32 octets MUST NOT be used.

## Truncation and the stored text

Let `b = bits` and `n = ceil(b / 8)`.

```text
v      = integer value of the first n octets of tag, big-endian
v      = v >> (8*n - b)                    // keep the top b bits
digits = ceil(b / 4)
stored = lowercase hexadecimal of v, zero padded on the left to `digits` digits
```

The stored text is the whole attribute value, an `S`: no version prefix, no separator and no length or algorithm marker. It is lowercase only (an uppercase text is not a value of this algorithm) and has exactly `ceil(bits / 4)` digits. For `b = 256` it is the 64 digits of the tag. For `b = 64` it is the first 16 digits (V04), for `b = 20` the first five (V05). For `b = 13` it is the top 13 bits as a four-digit number: the tag of V06 starts `a366`, `0xa366 >> 3` is `0x146c`, so the text is `146c` and not the first four digits of the tag.

Because the text does not say which key, normalizer, label or `bits` made it:

- A reader never parses a stored text. A search computes the text of the searched value and compares it with the attribute for equality, as an opaque string. A text made with another key version, `bits`, normalizer or label is simply a text that does not match.
- One attribute holds one key version for as long as items exist. A new key version gets a new attribute.

## Limits, order of the checks and errors

Two implementations agree on "error" versus "no index" only if they check in the same order. An implementation MUST validate in this order and stop at the first failure:

1. `bits` is from 8 to 256.
2. The label, the context id and the value are valid Unicode (no lone surrogate), the label is at most 255 octets and the context id at most 512 octets in UTF-8.
3. The normalizer runs and the normalized value is at most 2048 octets.
4. A null value, or one that is empty after normalization, has no index. Nothing else happens: no key is obtained and no MAC is computed.
5. The key is obtained, the message is built and the MAC is computed. A key version that the hasher does not know, a key shorter than 32 octets and a MAC that is not 32 octets are errors.

The order matters in two places that the vectors pin. E02 is an error although `DigitsOnly` would drop the lone surrogate, because the value is validated first. An invalid label or context id is an error even when the value is null.

In .NET, `BlindIndexAlgorithm` throws `ArgumentOutOfRangeException` for `bits` outside 8 to 256 (E07, E08), and `BlindIndexException` for invalid Unicode and for a value over a limit (E01 to E06). `BlindIndexException` names the index and the reason. It never holds a value, a tenant id, a key or a tag, and it has no inner exception and no `Data` entries. A cancellation is a bare `OperationCanceledException`.

## Test vectors

`test-vectors.json` has the sets `vectors`, `kdfVectors`, `directKeyVectors`, `errorVectors` and `primitiveVectors`, with `masterKeys`, `directKeyHex` and the HKDF constants. Each vector has the effective key, the message and the full tag, so a port can find the first wrong step. A text field is a JSON string, null, `{"repeat": "a", "count": 2049}`, or `{"utf16BeHex": "d800"}` (UTF-16 code units, because a lone surrogate cannot be written as UTF-8).

**Conformance set** = V01 to V23, KD1 to KD6, DK1 to DK3 and E01 to E08. `primitiveVectors` (P01) test the framing of an empty value field only: a writer never computes it, because an empty value has no index. The file also holds `futureNormalizerVectors`, which need a normalizer that does not exist (`Nfkc`). They are not part of the conformance set and a port ignores them.

Inputs are shown with `\uXXXX` escapes for anything that is not printable ASCII. "Context id (none)" means null or an empty string. A key version selects the master key and is not in the text.

### Stored-value vectors (profile L)

| Id | Key ver | Context id | Index label | Normalizer | Input text | Bits | Stored value | What it shows |
|---|---:|---|---|---|---|---:|---|---|
| V01 | 1 | (none) | `ssn_idx` | None | `"123-45-6789"` | 256 | `a3663c16c499ac0c3e314feaf55331c80b86c4e1638e39115d960a89d73c6860` | baseline, no tenant, no truncation |
| V02 | 1 | `"tenant-a"` | `ssn_idx` | None | `"123-45-6789"` | 256 | `e4089afcd5da012e4ba971db689d4310f6174141b566bfe6302d37b69941824d` | same value, tenant-a: a different key and message, a different digest |
| V03 | 1 | `"tenant-b"` | `ssn_idx` | None | `"123-45-6789"` | 256 | `c793ac002cad6bece2b67dfab1f1690d6e6466edbaa76654e88710eb5133a7bb` | same value, tenant-b: a different digest |
| V04 | 1 | (none) | `ssn_idx` | None | `"123-45-6789"` | 64 | `a3663c16c499ac0c` | truncated to 64 bits (first 8 octets of the V01 tag) |
| V05 | 1 | (none) | `ssn_idx` | None | `"123-45-6789"` | 20 | `a3663` | 20 bits: not a multiple of 8, five hex digits |
| V06 | 1 | (none) | `ssn_idx` | None | `"123-45-6789"` | 13 | `146c` | 13 bits: four hex digits, top 13 bits as an integer |
| V07 | 1 | (none) | `other_idx` | None | `"123-45-6789"` | 256 | `d6aae0dc3fa525c3700a112545444562c7e51ffa1b356dc6a7a0a885c71f16ea` | same value, other index label: a different digest |
| V08 | 1 | (none) | `ssn_idx` | DigitsOnly | `"123-45-6789"` | 256 | `4dfd469eff1a42f1fc3b0dc9fdfe6a541537f6249720dc75d23f75002d5f21dd` | DigitsOnly gives '123456789' |
| V09 | 1 | (none) | `ssn_idx` | None | `"123456789"` | 256 | `4dfd469eff1a42f1fc3b0dc9fdfe6a541537f6249720dc75d23f75002d5f21dd` | equals V08 (same normalized text) |
| V10 | 1 | (none) | `email_idx` | Email | `"  Alice@Example.COM "` | 256 | `bba61299360642416e2ad4ef87edf6c4282698c74b9c7a696a37d72403fc81bc` | Email = Trim then AsciiLowercase |
| V11 | 1 | (none) | `email_idx` | None | `"alice@example.com"` | 256 | `bba61299360642416e2ad4ef87edf6c4282698c74b9c7a696a37d72403fc81bc` | equals V10 (same normalized text) |
| V12 | 1 | (none) | `name_idx` | None | `"Jos\u00E9"` | 256 | `be27fe3f71a2d01238df135d9f04e538d566240b1ffb34c31055129adf77697c` | NFC text (U+00E9) |
| V13 | 1 | (none) | `name_idx` | None | `"Jose\u0301"` | 256 | `bad9d64a287ef0573c158908a4d64be3ea1df2370886408b907002b4c7eb5ea5` | NFD text (e + U+0301): a different digest than V12 (no Unicode normalization form is applied) |
| V14 | 1 | (none) | `email_idx` | Email | `"\u00C4\u00D6@Example.COM"` | 256 | `36e5dcdc6a2d1b5e723b0cbdb3cc85cd75ff4c1caca8c7600a350d6330141170` | AsciiLowercase leaves U+00C4 and U+00D6 unchanged: '\u00C4\u00D6@example.com' |
| V15 | 1 | (none) | `name_idx` | Trim | `"\u00A0\u3000 x \u2003\u000A"` | 256 | `ef4212cd224f64f8d339504ea07495bcaaac3a63647917904db49f37e22526b0` | Trim removes NBSP, IDEOGRAPHIC SPACE, EM SPACE, LF at both ends: 'x' |
| V16 | 2 | (none) | `ssn_idx` | None | `"123-45-6789"` | 256 | `66fa3c62d10ad383217235aa4e3406ee104b4676f41e9fb14a9db1e767864729` | key version 2 uses master key MK2: a different tag (the version selects the key and is not in the text) |
| V17 | 1 | `"t\u00E9nant"` | `ssn_idx` | None | `"123-45-6789"` | 256 | `8f3666447d314ace8b29ca893d8e7c9d972973ce5b047d9791c9c976794322e2` | non-ASCII context id: UTF-8 bytes in the key derivation and in the message |
| V18 | 1 | (none) | `ssn_idx` | None | `""` | 256 | **no index** | empty value: NO index. The writer writes no attribute and removes an existing one. No HMAC is computed. |
| V19 | 1 | (null) | `ssn_idx` | None | `"123-45-6789"` | 256 | `a3663c16c499ac0c3e314feaf55331c80b86c4e1638e39115d960a89d73c6860` | context id null: identical to V01 (null and empty both mean none) |
| V20 | 1 | (none) | `ssn_idx` | DigitsOnly | `"n/a"` | 256 | **no index** | empty after normalization: NO index |
| V21 | 1 | (none) | `name_idx` | None | `'a' x 2048` | 256 | `969010149a6828880b7091a8070d6b9d29a0194677ca3ef95d98f8fee5d0f5b5` | boundary: a normalized value of exactly 2048 octets is accepted |
| V22 | 1 | (none) | `ssn_idx` | Trim | `"  123-45-6789\u0009"` | 256 | `a3663c16c499ac0c3e314feaf55331c80b86c4e1638e39115d960a89d73c6860` | Trim only: '123-45-6789'. Equals V01 |
| V23 | 1 | `" \u0009\u00A0\u3000"` | `ssn_idx` | None | `"123-45-6789"` | 256 | `a3663c16c499ac0c3e314feaf55331c80b86c4e1638e39115d960a89d73c6860` | context id of White_Space code points only: identical to V01 (a whitespace-only id means none) |

### Key derivation vectors (profile L)

`masterKey` of the key version, `salt` = 32 zero octets, `info = field(DOMAIN_KEY) || field(UTF8(effectiveContextId or ""))`, L = 32. `test-vectors.json` also holds `infoHex`.

| Id | Master key version | Context id | Effective key (hex) |
|---|---:|---|---|
| KD1 | 1 | (null) | `af3bbbda97a38db435b3fc2d440aafa5d284d84fded444f124e161c7d0c7eb00` |
| KD2 | 1 | (empty string) | `af3bbbda97a38db435b3fc2d440aafa5d284d84fded444f124e161c7d0c7eb00` |
| KD3 | 1 | `"tenant-a"` | `faaf59f3295f595e9742f44d6f139c6be24bd90e66116c96693a3e993bc1ac01` |
| KD4 | 1 | `"tenant-b"` | `5f6a430b78f81b151e3efe4c224740bcd145b1673cd7e8a11127833844262082` |
| KD5 | 1 | `"t\u00E9nant"` | `a8e16896c224d3d31513adbcf10f49a268cfd768c2fc9120b400daa547324f58` |
| KD6 | 2 | `"tenant-a"` | `4307c5852b3f978e4addba70a671ddd9a129a4731d651c6faed8bce48a3f0b2d` |

### Direct-key vectors (profile K stand-in)

The same message as the profile L vectors of the same inputs, with the raw key in place of the derived key.

| Id | Context id | Index label | Normalizer | Input text | Stored value | What it shows |
|---|---|---|---|---|---|---|
| DK1 | (none) | `ssn_idx` | None | `"123-45-6789"` | `cef44a5b51f6397e12966819a630291c030c8c17044aef47e117ce363a2587d1` | direct key, no tenant |
| DK2 | `"tenant-a"` | `ssn_idx` | None | `"123-45-6789"` | `f59af2b7a8658973e0c563af9407036e81ac4433c632d2b1077c4f10b1421aea` | direct key, tenant-a: the tenant is only in the message |
| DK3 | (none) | `email_idx` | Email | `"  Alice@Example.COM "` | `df357d2892062eebdb1055f6e0be0e0f4b72d0d4ddfa658c8884aec39f6423e9` | direct key, Email |

### Error vectors

A conforming implementation fails for each of these. The inputs are in `test-vectors.json`.

| Id | Input that fails | Result |
|---|---|---|
| E01 | a lone high surrogate in the value is an error, not U+FFFD | error |
| E02 | a lone surrogate is an error even when the normalizer would drop it (the input is validated first) | error |
| E03 | a normalized value of 2049 octets is an error | error |
| E04 | a context id of 513 octets is an error | error |
| E05 | a label of 256 octets is an error | error |
| E06 | a lone low surrogate in the context id is an error | error |
| E07 | bits 7 is a configuration error | error |
| E08 | bits 257 is a configuration error | error |

### Intermediate values

So that a port can find the first wrong step:

| Vector | Normalized text (UTF-8, hex) | Effective key (hex) | Message (hex) | Tag, 32 octets (hex) |
|---|---|---|---|---|
| V01 | `3132332d34352d36373839` | `af3bbbda97a38db435b3fc2d440aafa5d284d84fded444f124e161c7d0c7eb00` | `000000246f70726f746f2e666c75656e7464796e616d6f64622e626c696e642d696e6465782e7631000000000000000773736e5f6964780000000b3132332d34352d36373839` | `a3663c16c499ac0c3e314feaf55331c80b86c4e1638e39115d960a89d73c6860` |
| V02 | `3132332d34352d36373839` | `faaf59f3295f595e9742f44d6f139c6be24bd90e66116c96693a3e993bc1ac01` | `000000246f70726f746f2e666c75656e7464796e616d6f64622e626c696e642d696e6465782e76310000000874656e616e742d610000000773736e5f6964780000000b3132332d34352d36373839` | `e4089afcd5da012e4ba971db689d4310f6174141b566bfe6302d37b69941824d` |
| V10 | `616c696365406578616d706c652e636f6d` | `af3bbbda97a38db435b3fc2d440aafa5d284d84fded444f124e161c7d0c7eb00` | `000000246f70726f746f2e666c75656e7464796e616d6f64622e626c696e642d696e6465782e76310000000000000009656d61696c5f69647800000011616c696365406578616d706c652e636f6d` | `bba61299360642416e2ad4ef87edf6c4282698c74b9c7a696a37d72403fc81bc` |
| V12 | `4a6f73c3a9` | `af3bbbda97a38db435b3fc2d440aafa5d284d84fded444f124e161c7d0c7eb00` | `000000246f70726f746f2e666c75656e7464796e616d6f64622e626c696e642d696e6465782e763100000000000000086e616d655f696478000000054a6f73c3a9` | `be27fe3f71a2d01238df135d9f04e538d566240b1ffb34c31055129adf77697c` |

### The primitive vector P01

The HMAC of a message whose value field is empty: key `af3bbbda97a38db435b3fc2d440aafa5d284d84fded444f124e161c7d0c7eb00`, message `000000246f70726f746f2e666c75656e7464796e616d6f64622e626c696e642d696e6465782e7631000000000000000773736e5f69647800000000`, tag `8538b1a61065a63e3014ef09b2d626a94a372076ada45d4ded970e12ec9f2ade`.

## Computing a stored text in .NET

`BlindIndexAlgorithm` and `LocalBlindIndexHasher` (profile L, BCL only) compute the text of the vectors. `ComputeStoredValueAsync` returns `null` for a value that has no index and does not call the hasher.

```csharp
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.Encryption;

// MK1 of the test vectors: the octets 0x00 to 0x1f. A real master key is random data.
var masterKey = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
var hasher = new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = masterKey });

// V01: no tenant, label ssn_idx, no normalization, no truncation
string? v01 = await BlindIndexAlgorithm.ComputeStoredValueAsync(
    hasher, null, "ssn_idx", BlindIndexNormalization.None, 256, 1, "123-45-6789");
// a3663c16c499ac0c3e314feaf55331c80b86c4e1638e39115d960a89d73c6860

// V02: the same value for tenant-a
string? v02 = await BlindIndexAlgorithm.ComputeStoredValueAsync(
    hasher, "tenant-a", "ssn_idx", BlindIndexNormalization.None, 256, 1, "123-45-6789");
// e4089afcd5da012e4ba971db689d4310f6174141b566bfe6302d37b69941824d

// V08: DigitsOnly, and V04: the first 64 bits
string? v08 = await BlindIndexAlgorithm.ComputeStoredValueAsync(
    hasher, null, "ssn_idx", BlindIndexNormalization.DigitsOnly, 256, 1, "123-45-6789");
string? v04 = await BlindIndexAlgorithm.ComputeStoredValueAsync(
    hasher, null, "ssn_idx", BlindIndexNormalization.None, 64, 1, "123-45-6789");
// 4dfd469eff1a42f1fc3b0dc9fdfe6a541537f6249720dc75d23f75002d5f21dd and a3663c16c499ac0c

// V18: an empty value has no index
string? v18 = await BlindIndexAlgorithm.ComputeStoredValueAsync(
    hasher, null, "ssn_idx", BlindIndexNormalization.None, 256, 1, "");
// null

// The hasher is registered in the options, as the default provider or under a name
var options = new FluentDynamoDbOptions()
    .WithBlindIndex(hasher)
    .WithBlindIndex("local", hasher);
```

The generated mapper makes this call for each index of an entity on a write (see "Writing a blind index in .NET"). The steps are public too: `BlindIndexAlgorithm.Normalize`, `BuildMessage` and `FormatStoredValue`. `LocalBlindIndexHasher` takes the master keys as a dictionary by key version, or a function and the list of key versions for keys that come from a key store (the function is called on each use, not by the constructor). Its constructor rejects a master key shorter than 32 octets and a key version below 1. With `requireContextId: true` an operation without a tenant id (null, empty or white space only) fails with `BlindIndexException`.

### With AWS KMS (profile K)

`KmsBlindIndexHasher` (package `Oproto.FluentDynamoDb.Encryption.Kms`) computes the MAC with `GenerateMac`. Its `IKmsBlindIndexKeyResolver` maps (key version, tenant) to the key. `KmsKeyPerVersionResolver` (one key per key version) is the default, `KmsKeyPerTenantResolver` gives a tenant its own key. `KmsKeyPerVersionResolver` and the fallback map of `KmsKeyPerTenantResolver` reject an alias at construction; the hasher rejects an alias that the callback of `KmsKeyPerTenantResolver` or any other resolver returns, on first use, before it calls KMS. See the [package README](https://github.com/oproto/fluent-dynamodb/blob/main/Oproto.FluentDynamoDb.Encryption.Kms/README.md).

```csharp
using Amazon.KeyManagementService;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Encryption.Kms;
using Oproto.FluentDynamoDb.Providers.Encryption;

// A key id or key ARN of an HMAC_256 key: not an alias
var kms = new AmazonKeyManagementServiceClient();
var keyArn = "arn:aws:kms:us-east-1:123456789012:key/1234abcd-12ab-34cd-56ef-1234567890ab";
var kmsHasher = new KmsBlindIndexHasher(
    kms,
    new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = keyArn }),
    keyVersions: new[] { 1 });

// Registered as a named provider
var kmsOptions = new FluentDynamoDbOptions().WithBlindIndex("kms", kmsHasher);
```

## Writing a blind index in .NET

Writing is implemented, through `Put` (and the put of a transaction or a batch) and through `Update(...).Set(...)` of the source. Searching by equality is implemented for `ToListAsync()` of an entity Query or Scan, and for the projection terminals of a projection that lists the source property (see "Searching a blind index in .NET", which lists what is searchable and what is rejected). The maintenance helper is not part of this release of the feature.

An entity declares the index with `[BlindIndex]` on a string property next to its `[Encrypted]` source, and the options register the hasher (the default provider, or the named provider that `Provider` names). The generated mapper then writes the index.

```csharp
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;

[DynamoDbTable("employees")]
public partial class Employee
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;

    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }

    // Written from Ssn on every write through the mapper. The caller never assigns it, and it reads back null.
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

IFieldEncryptor fieldEncryptor = null!;   // for example the AwsEncryptionSdkFieldEncryptor
var masterKey = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
var options = new FluentDynamoDbOptions()
    .WithEncryption(fieldEncryptor)
    .WithBlindIndex(new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = masterKey }));
var employees = new EmployeesTable(client, "employees", options);

DynamoDbOperationContext.EncryptionContextId = "tenant-a";   // the tenant of the hash
await employees.Employees.Put(new Employee { Pk = "e1", Ssn = "123-45-6789" }).PutAsync();
// stored: ssn (B) = the ciphertext, ssn_idx (S) = the lowercase hex text of the hash for tenant-a
// an update of the source keeps the index in the same request
await employees.Employees.Update("e1").Set(x => new EmployeeUpdateModel { Ssn = "987-65-4321" }).UpdateAsync();      // SET ssn = <ciphertext>, ssn_idx = <hash>
await employees.Employees.Update("e1").Set(x => new EmployeeUpdateModel { Ssn = null }).UpdateAsync();               // SET ssn = <NULL> REMOVE ssn_idx
await employees.Employees.Update("e1").Set(x => new EmployeeUpdateModel { Ssn = x.Ssn.Remove() }).UpdateAsync();     // REMOVE ssn, ssn_idx
await employees.Employees.Update("e1").Set(x => new EmployeeUpdateModel { Ssn = x.Ssn.NoUpdate() }).UpdateAsync();   // touches neither
```

### What the mapper writes

- **Which writes.** `Put(entity).PutAsync()`, the `PutAsync(entity)` of the table accessor, `Put(entity).ToDynamoDbResponseAsync()`, a put in a transaction (`DynamoDbTransactions.Write.Add(...)`) and a put in a batch (`DynamoDbBatch.Write.Add(...)`). Each related entity writes its own index when it is put. A parent put does not write its children.
- **When.** The hash is computed after the source is encrypted, once for each index in declaration order, and one request carries both attributes. A missing encryptor fails first, with its own error. A transaction or a batch serializes its entities when it executes, so the ambient `DynamoDbOperationContext.EncryptionContextId` of that moment is the tenant.
- **Which key.** Each index uses the hasher of its `Provider` (the default hasher when it is omitted), its `KeyVersion`, `Normalization` and `Bits`, and its attribute name as the label. A source with several indexes (a rotation window) writes all of them, each with its own hasher.
- **No index.** A `null` source writes no index attribute and does not call the hasher. A source that is empty after normalization writes none for that index, does not call its hasher, and needs no registered hasher or key version for it. Other indexes of the same source are written. A GSI on the index attribute therefore leaves the item out.
- **Reading.** The index property is never read from the item: it is `null` after every read, also when the item holds the attribute. A value that the caller assigns to it is ignored on write. A dynamic field with the name of the index attribute is not written.
- **Not in the update model.** The generated `UpdateModel` and `UpdateExpressions` have no member for the index property: the index is kept through its source (see "Updating a blind index").
- **Sensitive.** The index property and its attribute are treated like a `[Sensitive]` property: `IsSensitive` in the metadata and the generated list of sensitive fields, so the generated mapper's logging redacts them.
- **Metadata.** `PropertyMetadata.BlindIndex` holds the declaration on the index property and `PropertyMetadata.BoundBlindIndexes` lists the indexes on the source. The generated entity, and a projection that lists the source, implement `IBlindIndexSource.GetBlindIndexSourceText`, which returns the un-normalized source text.

### Updating a blind index
`Update(...).Set(x => new EmployeeUpdateModel { ... })` keeps every index of the source in the same `UpdateItem` request, also when the update is added to `DynamoDbTransactions.Write`. The translator decides at translation time whether an index attribute is set or removed, because the normalizers are synchronous. The hash itself is computed when the update runs, with the provider, key version, normalizer and `Bits` of the index and the ambient `DynamoDbOperationContext.EncryptionContextId` of that moment, after the source is encrypted. The builder keeps the text that the caller assigned, so the same builder or transaction can run again under another tenant. The example under "Writing a blind index in .NET" shows the four assignments.
| Assignment to the source | Expression (shown with attribute names) | Hasher call |
|---|---|---|
| a value | `SET ssn = <ciphertext>, ssn_idx = <hash>` | one per index |
| `null` | `SET ssn = <NULL> REMOVE ssn_idx` | none |
| a value that is empty after normalization (for example `"n/a"` with `DigitsOnly`) | `SET ssn = <ciphertext> REMOVE ssn_idx` | none for that index |
| `x.Ssn.Remove()` | `REMOVE ssn, ssn_idx` | none |
| `x.Ssn.NoUpdate()` | no clause for either attribute | none |
- **Several indexes.** Every rule applies to each index of the source, in declaration order (a rotation window sets or removes `ssn_idx` and `ssn_idx2` together). An index whose normalizer empties the value is removed while another index of the same source is set.
- **The stored text.** After the update the index attribute holds the text of the vector for the same input, the key version, the provider and the tenant of the update, and the source is stored encrypted and decrypts.
- **No hasher needed without a value.** `null`, `Remove()`, `NoUpdate()` and a value that normalizes to nothing call no hasher and need no registered hasher or key version.
- **Rejected forms.** On the source, `IfNotExists(...)`, arithmetic (`x.Ssn + "a"`) and a collection helper throw `UnsupportedExpressionException` when the lambda is translated. The message names the property and the index properties, never a value. Assigning the index property itself is rejected too (even with `Remove()` or `NoUpdate()`): the index is maintained only through its source.
- **Dynamic fields.** For an entity that has a blind index and `[EnableDynamicFields]`, a typed dynamic-field update that names the attribute of an index or of its source (`DynamicFields = collection` with such a key or removed field, `ChangesOnly()`, `SetDynamicField`, `RemoveDynamicField`) throws `UnsupportedExpressionException`. Other dynamic field names work as before.
- **Nothing stays in the builder.** A lambda that is rejected, or that fails to translate, leaves no value, name or pending hash in the builder, also when an earlier assignment of the same lambda was accepted. Entities without a blind index behave as before.
- **Conditions.** `Where(lambda)` on `Put`, `Update`, `Delete` and `ConditionCheck` throws `UnsupportedExpressionException` when it compares the source or the index property of an entity that has a blind index. `AttributeExists()` and `AttributeNotExists()`, and a comparison of the source with `null`, work as before.
- **Before the update runs.** `ToUpdateItemRequest()` returns the request as the translator built it: the parameter of an index still holds the text that the caller assigned, and the source parameter is not encrypted yet. The hash and the encryption happen when the update (or the transaction) executes.
- **Errors.** A missing hasher or key version, an invalid value and a failure of the hasher are raised before the request is sent, as for a put. An invalid value (a lone surrogate) is raised when the lambda is translated.
### Writes that do not maintain the index

These send what the caller built and do not add, change or remove an index attribute:

- `Put().WithItem(dictionary)`, `WithItem(item, mapper)`, and the generated `Put(Dictionary<string, AttributeValue>)`.
- `Put().WithRequest(PutItemRequest)`, `Update().WithRequest(UpdateItemRequest)`, and the prebuilt-request forms of the tables.
- `DynamoDbBatch.WriteAsync(client, request)` and `DynamoDbTransactions.WriteAsync(client, request)`.
- PartiQL statements and `DynamicTable`.
- An `Update` with a string expression (`Set("SET #ssn = {0}", value)` or `Set("SET ...").WithValue(...)`): the library does not know which attribute a placeholder belongs to, so the caller writes the index attribute in the same expression.

A writer that does not go through the mapper writes the index text itself, in the same request as the source, with `BlindIndexAlgorithm.ComputeStoredValueAsync` (section "Computing a stored text in .NET").

### Errors

- No hasher registered for the provider of an index, or a key version that the hasher does not offer: `InvalidOperationException` that names the index attribute and the provider, never a value, a key or a tenant. It is raised when the index has a value to hash. A source that is `null`, or empty after normalization, has no index and needs no registered hasher and no key version.
- An invalid value (a lone surrogate, a text that is too long), a tenant id that is too long or missing under `requireContextId`, and a failure of the hasher: `BlindIndexException`, whose message names the index and the reason (the cause type for a failure of the hasher), with no inner exception and no `Data`. A cancellation is a bare `OperationCanceledException`.
- No request is sent when a hash fails. The typed `PutAsync()` and `UpdateAsync()` wrap the exception in a `DynamoDbMappingException` like every other failure of those terminals, except a cancellation, which they rethrow as it is.

### Failures of the DynamoDB call

For `Put`, `Update` (also `ToDynamoDbResponseAsync()` and an update in a transaction), `Delete`, a batch write and a transaction write of an entity that has a blind index, the library handles a failed call as follows. An entity without a blind index keeps the exception object and the log line it had.

- The log line holds the operation, the table, the index attributes, the exception type and, for a service exception, its error code and status. It never holds the exception object or its message.
- The declared index attributes are removed in place from `ConditionalCheckFailedException.Item` and from the `Item` of every `TransactionCanceledException.CancellationReasons` entry. The SDK exception, its type and the rest of the old item stay as they were, and the same object is thrown.
- When the message, `ToString()`, `Data`, an inner exception or an aggregate member of the exception holds the text of an index that the operation sent, or an item value (a string, a string set, or a list or map of them) that remains after the removal holds it, the exception is replaced by a `BlindIndexException` that names the operation, the index attribute, the exception type and, for a service exception, the error code and status. The text of a raw item or a prebuilt `PutItemRequest` under a declared index attribute name counts as sent.
- A cancellation (`OperationCanceledException` or `TaskCanceledException`) is never replaced and never wrapped: the caller gets the original exception object, also from the typed `PutAsync()`, `UpdateAsync()` and `DeleteAsync()`. It is logged once, like any other failure of the call and in every one of these paths, with the log line above and without the exception object and its message. The exception passes through unchanged because an HTTP timeout is a `TaskCanceledException` whose inner exception is a `TimeoutException`, and callers use that shape to tell a timeout from their own cancellation, so replacing it would break them; the library logs it safely without the search value or the stored text, but an exception that a caller's token source or a custom transport creates with request content in its message is outside what the library can sanitize.

What is not covered: a text under another attribute name than a declared index attribute that the operation did not send (a dynamic field of an old item, for example), a changed form of the text, the logging of the AWS SDK, and the writers of the previous list that hold no entity. A stored text of fewer than 16 hex digits (`Bits` below 64) is not recognized by its content, because it would match unrelated text, but its attribute is still removed from the item maps. A response that the caller asked for (`ReturnValues`) holds the stored item with its index text like any item that is read.

## Searching a blind index in .NET
A search by equality is implemented for `ToListAsync()` of an entity `Query` and `Scan` and for the projection terminals of a projection that lists the source property. The search names the source property (`x.Ssn == value`) or the index property (`x.SsnIndex == value`); in both cases `value` is the plain text, never a hash.
```csharp
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;
[DynamoDbTable("employees")]
[Scannable]
public partial class Employee
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [DynamoDbAttribute("dept")] public string? Dept { get; set; }
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}
var employees = new EmployeesTable(client, "employees", new FluentDynamoDbOptions());
// a key condition of the GSI on the index attribute, by the source or by the index property
var byKey = await employees.SsnIndex.Query<Employee>(x => x.Ssn == "123-45-6789").ToListAsync();
var byIndexProperty = await employees.SsnIndex.Query<Employee>(x => x.SsnIndex == "123 45 6789").ToListAsync();
// a filter of a query, or of a scan (the entity needs [Scannable]); it reads everything that the key condition or the scan covers
var byFilter = await employees.Employees.Query(x => x.Pk == "e1").WithFilter(x => x.Ssn == "123-45-6789").ToListAsync();
var byScan = await employees.Employees.Scan().WithFilter(x => x.Ssn == "123-45-6789" && x.Dept == "sales").ToListAsync();
```
A projection that lists the source property answers the same search, and requests only the attributes that it lists:
```csharp
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;
[DynamoDbTable("people")]
public partial class Person
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn))]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}
// lists the source property, so a search through it can be re-checked
[DynamoDbProjection(typeof(Person))]
public partial class PersonSummary
{
    public string Pk { get; set; } = string.Empty;
    public string? Ssn { get; set; }
}
var people = new PeopleTable(client, "people", new FluentDynamoDbOptions());
var summaries = await people.Persons.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == "123-45-6789").ToListAsync<Person, PersonSummary>();
```
- **What is sent.** The translator replaces the comparison by an equality on the index attribute (`#attr = :p`). When `ToListAsync()` runs it reads the ambient `DynamoDbOperationContext.EncryptionContextId` of that moment, computes the stored text of the normalized value with the provider, key version, normalizer and `Bits` of the index, and sends one request. One search is one hash and one request, whatever the number of declared indexes. The encrypted attribute is never in the request.
- **A key condition or a filter.** A search is a key condition when the index property is a key of the index that the query names (`UsingIndex`, or the typed index accessor of a GSI declared with `[GsiPartitionKey]` on the index property). On the base table the index attribute is not a key, so use `WithFilter`. Several searches joined by `&&`, in one lambda or in several `WithFilter` calls, are all sent and all checked.
- **The re-check.** Every item that DynamoDB returns is read and decrypted, and the library keeps it only when the source text, normalized with the normalizer of that index, equals the normalized search text. The check is made at every `Bits` value, including 256, and calls no hasher. It removes the false positives of a truncated hash and an item whose index is stale because a writer that does not maintain the index changed the source. An item whose source is `null`, or empty after normalization, is removed.
- **A truncated index on a table that tenants share.** The check compares the value only and does not know the tenant. With `Bits` below 256 and a search that can reach the items of several tenants (a GSI keyed on the index attribute alone, or a scan), DynamoDB can return an item of another tenant whose truncated tag collides. That item is hydrated under the ambient `EncryptionContextId` of the search: an encryptor that binds the ciphertext to the tenant (`AwsEncryptionSdkFieldEncryptor` does) throws, so the whole search fails with `DynamoDbMappingException`; an encryptor that does not bind it decrypts the item, and the item is returned when its value is equal to the search value. Scope such a search to the tenant: put the tenant in the key condition, or use a `WithFilter` on a plain tenant attribute that the index projects. At the default `Bits = 256` the case does not occur. The generator reports every valid `[BlindIndex]` with `Bits` below 256 as the build warning [BIDX012](../diagnostics/BIDX/BIDX012.md), because it cannot know whether the table is shared.
- **Pages.** `Take`, `StartAt` and `Paginate` work as without a search. DynamoDB applies the limit before the filter and the library checks afterwards, so a page can be shorter than the number of items that DynamoDB returned, or empty, while more pages remain. The library never sends a second request to fill a page. `Response.LastEvaluatedKey` and `Response.ScannedCount` are DynamoDB's own, `Response.ResultCount` is the count that DynamoDB returned (before the check), and `DynamoDbOperationContext.Current.RawItems` holds only the items that passed the check. The code that awaits the terminal reads `Current` right after the `await` ([Operation Context](../core-features/BasicOperations.md#operation-context)); a search awaited inside an async method of your own, or several searches started from one flow, do not leave it for the caller.
- **A builder that runs again.** The builder keeps the search text and a placeholder. Each call of `ToListAsync()` hashes again with the tenant of that moment and checks its own items, so the same builder can run under another `EncryptionContextId`.
- **Two indexes on one source.** While a source has two or more bound indexes (a rotation window), `x.Ssn == value` throws `UnsupportedExpressionException` that names every index property and no value. Search by an index property (`x.SsnIndexV2 == value`): it uses the key version, provider, normalizer and `Bits` of that index.
- **The same attribute without a value.** `x.Ssn == null`, `x.Ssn != null`, `AttributeExists()` and `AttributeNotExists()` test the encrypted attribute itself, and the same checks on the index property test the index attribute. Neither hashes anything.
- **Expression shapes that throw `UnsupportedExpressionException`.** `!=`, `<`, `>`, `<=`, `>=`, `CompareTo`, `Between`, `StartsWith`, `Contains`, `Size()`, a member of the property (`x.Ssn.Length`), a comparison with another property, and an equality under `||` or `!` (also at `Bits = 256`). The message names the property and the rule and never holds a value. Two lookups of different values are two searches. `Where(lambda)` on `Put`, `Update`, `Delete` and `ConditionCheck` keeps throwing for a blind-indexed property.
- **A value that has no index text.** A search value that is empty after normalization (`"n/a"` with `DigitsOnly`), or is not valid Unicode, throws `BlindIndexException` when the lambda is translated, with the index attribute name and no value. Nothing is sent.
- **Before a terminal runs.** `ToQueryRequest()` and `ToScanRequest()` throw `InvalidOperationException` while a search is pending, because the hash does not exist yet. The message names the method.
- **What is searchable and what is not.** A terminal or option that cannot check every returned item against the decrypted value throws `InvalidOperationException` that names the terminal and the reason, before any request is sent, with no value, inner exception or `Data`. It never returns the unchecked items. Each row is pinned by a test: the terminals and options of the Query and Scan builders by one row each of `BlindIndexTerminalMatrixTests` (and the FluentResults rows by `BlindIndexSearchResultMatrixTests`), the index, the batch and transaction reads and PartiQL by their own tests. A test fails when a public terminal or option of the builders is not classified in the table.
| Terminal or option | With a blind index search |
|---|---|
| `ToListAsync()` of an entity (Query and Scan) | works: one request, every item re-checked |
| `ToListAsync()` of a Query typed on a projection (`Query<Summary>(x => x.Ssn == value)`), `ToListAsync<TEntity, TResult>()`, `ToDiscriminatedListAsync<TEntity, TResult>()` | works when the projection lists the source property of every searched index; otherwise rejected, naming the projection and the property |
| `Take`, `StartAt`, `Paginate` | work as without a search; a page can be short (see "Pages") |
| `UsingIndex(...)` or a typed index accessor | works when the index projects the source property (`ProjectionType.All`, or `Include` with the source in `ProjectedProperties`); otherwise rejected, naming the index |
| `ToCompositeEntityListAsync()`, `ToCompositeEntityAsync()` | rejected: the filter removes the child items that the entity is assembled from |
| `Count()` | rejected: a count returns no items to check |
| `WithProjection(string)`, or a prebuilt request with a projection | rejected: the library does not read a projection expression to find out whether it holds the source |
| `ToDynamoDbResponseAsync()` of a Query or a Scan | rejected: it returns the unchecked response of the server |
| `ToQueryRequest()`, `ToScanRequest()` | rejected: the hash exists only while a terminal runs |
| `ToListAsyncResult()`, `ToCompositeEntityListAsyncResult()`, `ToCompositeEntityAsyncResult()` (FluentResults) | the row of the terminal they call, as a failed `Result` (an `UnexpectedError` that holds the same message) |
| Batch get and transaction get | no search is possible: they read by key. The entity is read as usual, with its source decrypted and its index property `null` |
| PartiQL (`ExecutePartiQL`, batch PartiQL) | the statement is raw text, so nothing is hashed or checked: `ssn_idx = {0}` with a value of your own sends that value, and every returned item is read |
- **Projections.** A projection must list the source property to be searched (`public string? Ssn { get; set; }`). It is listed in the static `ProjectedAttributeNames`, which the terminal reads before it sends anything; a projection that lists the index property is the build error [BIDX011](../diagnostics/BIDX/BIDX011.md). A builder typed on the entity searches by the source or by the index property and names the projection in the terminal (`ToListAsync<Employee, EmployeeSummary>()`). A builder typed on the projection searches by the source (`Query<EmployeeSummary>(x => x.Ssn == value)`, for a GSI of the index too), because a projection has no index property to name; when the source has more than one bound index the lambda throws `UnsupportedExpressionException`, and the search is built on the entity type instead. The surviving items only are in `DynamoDbOperationContext.Current.RawItems`, readable by the code that awaits the terminal.
- **The index that serves a search.** The re-check reads the source property of every returned item, so the index that the query names must project it. The build rejects an index keyed by a blind index property that does not ([BIDX010](../diagnostics/BIDX/BIDX010.md)). The same rule is checked when the terminal runs, for any index that the query names, so metadata that the build did not check cannot return items that were never verified.
- **A short page.** `Take(n)` limits what DynamoDB evaluates, the re-check can drop items afterwards, and the library sends no second request to fill the page. The caller continues with `StartAt(query.Response.LastEvaluatedKey)` until the key is `null`.
- **FluentResults.** The `*AsyncResult` terminals call the terminals above and return what they return, or a failed `Result`. A failed `Result` holds no search value, stored text or item: the error is built from the sanitized exception (see "Failures of the DynamoDB call"). A cancellation is rethrown and never becomes a `Result`.
- **Providers.** A search by the property of an index uses the hasher of that index's `Provider` only (a KMS hasher for the default provider, for example, and nothing else), and one search is one call of that hasher. The re-check calls no hasher.
- **Failures.** A missing hasher or key version, a failing hasher and a cancellation behave as for a write (see "Errors"); the typed terminal wraps the sanitized `BlindIndexException` in a `DynamoDbMappingException`. A failure of the DynamoDB call of an entity that has a blind index goes through the same boundary as a write (see "Failures of the DynamoDB call"): the log line has no message, an exception that holds the sent text is replaced by a `BlindIndexException`, and any other SDK exception stays the exception object that the SDK threw. A cancellation of a `Query` or `Scan` is never replaced, as for a write: the caller gets the exception object that the SDK threw (the timeout shape of a `TaskCanceledException` with a `TimeoutException` inside stays), the library logs it once without the search value, the stored text or the exception object, and an exception that a caller's token source or a custom transport creates with request content in its message is outside what the library can sanitize.
- **Not translated.** A format-string or manual expression (`Where("ssn_idx = {0}", hash)`) does not know its attribute, is not hashed and is not checked.
## About

**Oproto.FluentDynamoDb** is developed and maintained by [Oproto Inc](https://oproto.com), a company building modern SaaS solutions for small business finance and accounting.

### Links
- 🏢 **Company**: [oproto.com](https://oproto.com)
- 👨‍💻 **Developer Portal**: [oproto.io](https://oproto.io)
- 📚 **Documentation**: [fluentdynamodb.dev](https://fluentdynamodb.dev)

### Maintainer
- **Dan Guisinger** - [danguisinger.com](https://danguisinger.com)
