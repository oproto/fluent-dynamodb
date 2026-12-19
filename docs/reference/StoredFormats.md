# Stored Formats for Date and Time Values

This page lists the text and the DynamoDB attribute type that Oproto.FluentDynamoDb stores for date and time values, and what it returns when it reads them. Read it when another system (a JavaScript, Python or Go service, a data pipeline, a query in the DynamoDB console) writes or reads the same table, or when you need to know what a `DateTime` property does with its `Kind`.

Every statement on this page is pinned by a test (see [Tests That Pin This Page](#tests-that-pin-this-page)). The examples use the clock time `2025-03-04 09:30:00.123` on a machine in `America/Chicago` (UTC-6 on that date), where a `Local` value of that clock is the instant `15:30:00.123Z`. A machine in UTC hides most of the effects on this page, because `Local` and `Utc` are then the same instant.

## Summary

| .NET value | DynamoDB type | Stored text or number | Notes |
|---|---|---|---|
| `DateTime`, no `Format` | `S` | `yyyy-MM-ddTHH:mm:ss.fffffff` followed by `Z` (kind `Utc`), `±hh:mm` (kind `Local`) or nothing (kind `Unspecified`) | After the conversion of the declared kind. Seven fraction digits always. |
| `DateTime` with `Format` | `S` | the format, with the invariant culture | The text has a zone only if the format writes one ([Formats That Write or Convert a Zone](#formats-that-write-or-convert-a-zone)). |
| `DateTimeOffset` | `S` | `yyyy-MM-ddTHH:mm:ss.fffffff±hh:mm`, the offset of the value | `+00:00` for offset zero, not `Z`. A declared `DateTimeKind` has no effect. |
| `DateOnly` | `S` | `yyyy-MM-dd` | |
| `TimeOnly` | `S` | `HH:mm:ss.fffffff` | |
| `TimeSpan` | `N` | the tick count (100 ns units) | `TimeSpan.FromHours(2)` is `72000000000`. |
| `DateTime` with `[TimeToLive]` | `N` | Unix seconds (UTC) | A value before 1970-01-01, `default(DateTime)` included, is rejected: the mapper throws `DynamoDbMappingException` and the `Put` fails. There is no upper bound: a date after 2038-01-19 is stored as its Unix seconds. |
| `[Encrypted]` `DateTime`, no `Format` | `B` | the encryption of the UTF-8 text `ToString("O")` of the value as it is | No conversion. |
| `[Encrypted]` `DateTime` with `Format` | `B` | the encryption of the UTF-8 text of the `Format`, exactly the text of the `DateTime` with `Format` row, after the conversion of the declared kind in a `Put`; an update applies the `Format` to the value as it is, so pass a value that has the declared kind | The same rule holds for `DateTimeOffset`, `DateOnly`, `TimeOnly`, the number types and an enum with `D`, `G` or `F`. The read parses the `Format` first and falls back to the `ToString("O")` text. See [A `Format` on an Encrypted Property](../core-features/encryption-guide.md#a-format-on-an-encrypted-property). |
| `DateTime` in a `[Computed]` key | part of an `S` key | `yyyy-MM-ddTHH:mm:ss.fffZ`: the clock of the value as it is, three fraction digits, a literal `Z`, no conversion | [Date and Time in a Key](#date-and-time-in-a-key). |
| `DateTime` as a bare key (partition, sort or GSI key property) | the key attribute, `S` | the first row of this table | Not key text. A `Prefix` on it is [DYNDB129](../diagnostics/DYNDB/DYNDB129.md). |

## A `DateTime` Attribute

### What is written

A `DateTime` carries a `Kind` (`Utc`, `Local` or `Unspecified`). The text that is stored depends on the declared kind of the property (`DateTimeKind` on `[DynamoDbAttribute]`) and on the `Kind` of the value:

1. With no declared kind and no `Format` the value is written as `ToString("O")` and keeps its own kind: `Z` for `Utc`, the offset of the machine for `Local`, nothing for `Unspecified`.
2. A declared kind converts the value first: `Utc` calls `ToUniversalTime()`, `Local` calls `ToLocalTime()`, and a declared `Unspecified` converts nothing. Then the `Format`, or `"O"`, is applied with the invariant culture.
3. `ToUniversalTime()` treats an `Unspecified` value as a local clock, and `ToLocalTime()` treats it as UTC. A property declared `Utc` therefore stores `15:30Z` for an `Unspecified` 09:30 in Chicago, and `09:30Z` on a machine in UTC.

The result for the clock `09:30:00.123`, with no `Format` (Chicago):

| Declared kind | `Utc` value | `Local` value | `Unspecified` value |
|---|---|---|---|
| none | `2025-03-04T09:30:00.1230000Z` | `2025-03-04T09:30:00.1230000-06:00` | `2025-03-04T09:30:00.1230000` |
| `Utc` | `2025-03-04T09:30:00.1230000Z` | `2025-03-04T15:30:00.1230000Z` | `2025-03-04T15:30:00.1230000Z` |
| `Local` | `2025-03-04T03:30:00.1230000-06:00` | `2025-03-04T09:30:00.1230000-06:00` | `2025-03-04T03:30:00.1230000-06:00` |
| `Unspecified` | `2025-03-04T09:30:00.1230000Z` | `2025-03-04T09:30:00.1230000-06:00` | `2025-03-04T09:30:00.1230000` |

A declared `Unspecified` is the same as no declaration on the write side. The two differ on the read side ([What a Read Returns](#what-a-read-returns)). Pass a value that has the declared kind, so that the text does not depend on the time zone of the machine.

The text of a write does not depend on the current culture. The unit and generator characterization tests run every row under `en-US` and `de-DE`.

### The effect of a `Format`

A `Format` runs after the conversion of the declared kind (for an `[Encrypted]` `DateTime`, a `Put` converts and an update does not: the update applies the `Format` to the value as it is). A format without a zone designator drops the zone: with a declared `Utc` and `Format = "yyyy-MM-dd"` the stored date is the UTC date, so a `Local` value of 22:30 on 3 March in Chicago is stored as `2025-03-04`.

```csharp
public class AuditEntry
{
    // A Utc declaration converts the value first; K writes Z. A Local value of 09:30 in Chicago is stored as 2025-03-04T15:30:00Z.
    [DynamoDbAttribute("created_at", DateTimeKind = DateTimeKind.Utc, Format = "yyyy-MM-ddTHH:mm:ssK")]
    public DateTime CreatedAt { get; set; }
}
```

### Formats That Write or Convert a Zone

Some formats write a zone designator by themselves, and one standard format converts the value. The converted value is formatted, so a declared kind that matches the value kind makes the table below the case that applies. Stored text for each pattern, with a value of the declared kind (Chicago):

| Pattern | Declared `Utc`, `Utc` value | Declared `Local`, `Local` value (instant `15:30Z`) | Declared `Unspecified`, `Unspecified` value |
|---|---|---|---|
| `o` | `2025-03-04T09:30:00.1230000Z` | `2025-03-04T09:30:00.1230000-06:00` | `2025-03-04T09:30:00.1230000` |
| `yyyy-MM-ddTHH:mm:ssK` | `2025-03-04T09:30:00Z` | `2025-03-04T09:30:00-06:00` | `2025-03-04T09:30:00` |
| `yyyy-MM-ddTHH:mm:sszzz` | `2025-03-04T09:30:00+00:00` | `2025-03-04T09:30:00-06:00` | `2025-03-04T09:30:00-06:00` (the offset of the machine: `+00:00` under UTC, `+09:00` in Tokyo) |
| `u` | `2025-03-04 09:30:00Z` | `2025-03-04 09:30:00Z` | `2025-03-04 09:30:00Z` |
| `r`, `R` | `Tue, 04 Mar 2025 09:30:00 GMT` | `Tue, 04 Mar 2025 09:30:00 GMT` | `Tue, 04 Mar 2025 09:30:00 GMT` |
| `U` | `Tuesday, 04 March 2025 09:30:00` | `Tuesday, 04 March 2025 15:30:00` (the UTC clock, no zone) | `Tuesday, 04 March 2025 15:30:00` (converted by the zone of the machine, `00:30` in Tokyo) |
| `yyyy-MM-ddTHH:mm:ssZ` (a bare `Z`) | `2025-03-04T09:30:00Z` | `2025-03-04T09:30:00Z` | `2025-03-04T09:30:00Z` |
| `yyyy-MM-dd'T'HH:mm:ss'Z'` | `2025-03-04T09:30:00Z` | `2025-03-04T09:30:00Z` | `2025-03-04T09:30:00Z` |
| `yyyy-MM-dd'T'HH:mm:ss 'GMT'` | `2025-03-04T09:30:00 GMT` | `2025-03-04T09:30:00 GMT` | `2025-03-04T09:30:00 GMT` |
| `yyyy-MM-dd` | `2025-03-04` | `2025-03-04` | `2025-03-04` |

What follows from the table:

- `u`, `r`, `R`, a bare `Z` and a quoted `'Z'` or `'GMT'` write the designator as a literal and convert nothing. For a `Local` or `Unspecified` clock the designator is false: `2025-03-04 09:30:00Z` for a `Local` 09:30 in Chicago tells another client that the instant is 09:30 UTC, and it is 15:30 UTC.
- `U` converts the value to UTC first (an `Unspecified` value as a local clock) and then writes no zone.
- `zzz` for an `Unspecified` value writes the offset of the machine, which is an offset the value does not have.
- A bare `Z` is not a .NET format specifier, so it is copied as a literal, the same as `'Z'`. The two are read back differently for a declared `Local` property: a bare `Z` is read as a UTC designator, a quoted `'Z'` as a literal.
- With a declared `Utc` the writer converts first, so every pattern in the table that writes a zone writes a true one, except that `U` and a date-only pattern write none.
- The standard specifiers behave the same way without the library: `u` writes a literal `Z`, `r` and `R` a literal `GMT`, and `U` converts to UTC (`W3` rows of the tests).

### Lists, Dictionaries and Other Shapes

- A `List<DateTime>` (and the other list types) and a `Dictionary<string, DateTime>` write every element or value like a scalar property with the same declaration: a declared `Utc` list stores `2025-03-04T15:30:00.1230000Z` for a `Local` or an `Unspecified` 09:30 in Chicago, and a list with no declared kind stores each element as `ToString("O")` of the value as it is. A whole list or dictionary assigned in an update expression is stored the same way, the dictionary as an `M`.
- A nullable `DateTime?` is written like a `DateTime` when it has a value.
- A nested `[DynamoDbMap]` type uses the declarations of its own properties: a `Local` value in a property of the nested type that declares `Utc` is stored as `15:30:00.1230000Z`, and in a property with no declaration as `09:30:00.1230000-06:00`.
- A `[TimeToLive]` property stores Unix seconds: `ToUniversalTime()`, then the number. An `Unspecified` value is taken as local: `1741080600` for a `Utc` 09:30, and `1741102200` (15:30Z) for a `Local` or `Unspecified` 09:30 in Chicago.
- An `[Encrypted]` `DateTime` without a `Format` encrypts `ToString("O")` of the value as it is, so a `Local` value of a property declared `Utc` is encrypted with its offset: `2025-03-04T09:30:00.1230000-06:00`. With a `Format` a `Put` writes it as a `DateTime` that is not encrypted is written: the declared kind converts the value first (`2025-03-04T15:30Z` for a `Utc` property and the format `yyyy-MM-ddTHH:mm'Z'`), then the `Format` is applied. An update expression does not convert the value of an `[Encrypted]` `DateTime`: it applies the `Format` to the value as it is. The encrypted text of a `Format` is read with an exact parse and the declared kind, and an older `"O"` text is read through the fallback; `Format = "o"` reads only the strict `"O"` text.
- Dynamic fields (`DynamicFieldCollection.SetDateTime`) write `ToString("O")` of the value as it is. `SetMap<T>` writes the typed nested entity with the declarations of `T`.
- `default(DateTime)` and `DateTime.MinValue` are `Unspecified`. With a declared `Utc` they are shifted by the offset that the zone data has for the year 1, so the stored instant is not a real one (under `UTC` it is `0001-01-01T00:00:00.0000000Z`).

## Date and Time in a Key

### A component of a `[Computed]` key

A `DateTime` component of a `[Computed]` key is written as the clock of the value as it is, with three fraction digits and a literal `Z`: `yyyy-MM-ddTHH:mm:ss.fffZ`. The kind of the value does not matter and nothing is converted, so a `Utc`, a `Local` and an `Unspecified` value of the clock 09:30 give one key text. A `Local` value therefore claims `Z` for a clock that is six hours earlier than the real UTC clock in Chicago, and an `Unspecified` value has no instant that the text could be wrong about.

| Form | `Utc`, `Local` and `Unspecified` value (clock 09:30:00.123) |
|---|---|
| `Separator` form, or a `Format` without a specifier | `2025-03-04T09:30:00.123Z#m` |
| `Format` with `{Day:yyyy-MM-dd}` | `G#2025-03-04#M#m` |
| `Format` with `{Day:O}` | `G#2025-03-04T09:30:00.1230000Z#M#m` for a `Utc` value, `G#2025-03-04T09:30:00.1230000-06:00#M#m` for a `Local` value and `G#2025-03-04T09:30:00.1230000#M#m` for an `Unspecified` value |

The same text is written by the mapper (`Put`), by `Keys.Pk` and `Keys.Sk`, by the typed `Get`, `Delete` and `Update` overloads, and by the computed keys of a GSI. A source property that is also a column with a declared kind is converted in its column and not in the key text of the same item: a `Local` 09:30 declared `Utc` is stored as `15:30:00.1230000Z` in the column and as `09:30:00.123Z` in the key. An update that assigns the source properties of a non-key `[Computed]` attribute writes the same key text.

A placeholder with a format specifier (`{Day:u}`) writes `value.ToString(specifier, InvariantCulture)` of the value as it is, so the patterns of [Formats That Write or Convert a Zone](#formats-that-write-or-convert-a-zone) have the same effect in a key. The library adds no conversion of its own to a key component, but a specifier such as `U` converts, as it does anywhere in .NET. The mapper and `Keys.Sk` write the same text for every pattern. Pass a `Utc` value for a key component: the text claims `Z`.

The text is read by `Keys.Extract*Components` and by an `[Extracted]` property with `ParseExact("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", AssumeUniversal | AdjustToUniversal)`. The result has the kind `Utc`. Any other text (an offset, no zone, no milliseconds) throws `FormatException`.

`DateTimeOffset`, `DateOnly`, `TimeOnly` and `TimeSpan` components have their own key text (the UTC instant in the same shape, `yyyy-MM-dd`, `HH:mm:ss.fffffff`, and the tick count); see [Key Text of a Computed Key Component](../core-features/EntityDefinition.md#key-text-of-a-computed-key-component), which `CanonicalKeyTextConsistencyTests` pins.

### A `DateTime` that is the key

A bare `DateTime` partition, sort or GSI key is an attribute value and is written with the rules of [A `DateTime` Attribute](#a-datetime-attribute): the declared kind converts. The typed `Get`, `Delete` and `Update` overloads that take a `DateTime` write the key the same way, and a lambda key condition converts too: with a declared `Utc`, a `Local` 09:30 in Chicago is `2025-03-04T15:30:00.1230000Z` in the mapper, in `Get(value, ...)` and in `Query(x => x.Pk == value)`.

### The key-text helpers

`GetPartitionKey()` and `GetSortKey()` of a keys-only record and the static `GetPartitionKey(item)` of an entity and of a record build a .NET `string` from a key value that was **read** from an item. They are not stored by the library. They write `yyyy-MM-ddTHH:mm:ss.fffZ` of the clock that was read, with no conversion, and cut the stored seven fraction digits to three. The text is a true UTC timestamp only for a key declared `Utc`. For a key declared `Local` (`2025-03-04T03:30:00.123Z` for a stored `03:30:00.1230000-06:00`) and for a key with no declared kind (`09:30:00.123Z` for a stored `09:30:00.1230000-06:00`), the `Z` is false.

## What a Condition or Update Value Writes

A value that a lambda expression compares with a `DateTime` property or assigns to it is written like a `Put` writes the property: the declared kind converts first, then the `Format` is applied. This holds for `Where` on `Put`, `Update`, `Delete` and a transaction `ConditionCheck`, for `WithFilter`, for key conditions on the table and on a GSI, for `Set` and `IfNotExists`, for `Between`, for a nullable value, and for an update that assigns into a `[DynamoDbMap]` property (the path uses the `[DynamoDbAttribute]` name of the nested property, and the nested declaration applies). An update of an `[Encrypted]` `DateTime` is the exception: the value is not converted and the `Format` is applied to it as it is. A `Local` 09:30 in Chicago compared with a property declared `Utc` is `2025-03-04T15:30:00.1230000Z`; with `Format = "yyyy-MM-dd"` the UTC date is used, so a `Local` 22:30 on 3 March in Chicago is `2025-03-04`.

The values that have no property are written as they are, with no declared kind and no `Format` of the schema:

- A format string (`WithFilter("ts = {0}", value)`) writes `ToString("o")` of the value, or the text of `{0:format}`. A `Local` value keeps its offset.
- A PartiQL parameter (`ExecutePartiQL("... {0}", value)`) is written like a format-string value: `ToString("o")` of the value as it is, with `Z` for a `Utc` value, an offset for a `Local` value and no zone for an `Unspecified` value (`C2_FormatStringValue_HasNoPropertyAndIsWrittenAsItIs`, the `partiql {0}` column, in every zone; `InvariantValueTextTests` for the cultures).
- One element of a list in an update (`Append`, `SetAt`) is written as `ToString("o")` of the value as it is, with no declared kind: a `Local` 09:30 in Chicago is `2025-03-04T09:30:00.1230000-06:00` in a list declared `Utc`. A whole list assigned with `Set` is converted.

Convert such a value yourself with `ToUniversalTime()` when the stored column holds UTC text. A `[TimeToLive]` property is different: a lambda condition, filter or update value on it is the Unix seconds in an `N`, as a `Put` writes it, and not ISO text ([#391](https://github.com/oproto/fluent-dynamodb/issues/391); in 1.1.1 a lambda wrote ISO text in an `S`). The tests of this page do not pin that path; `ExpressionTranslatorTimeToLiveTests` and `TtlConditionAndUpdateE2eTests` do.

## What a Read Returns

A stored text that ends in `Z` or carries an offset denotes an instant, and a text without a zone denotes a clock time. The declared kind of the property decides the kind of the result:

| Declared kind | Text ends in `Z` | Text has an offset | Text has no zone |
|---|---|---|---|
| `Utc` | that instant, `Utc` | converted to UTC, `Utc` | the clock is taken as UTC, `Utc` |
| `Local` | converted to the local time of the machine, `Local` | converted to the local time of the machine, `Local` | the clock is taken as local, `Local` |
| `Unspecified` | the UTC clock, `Unspecified` | converted to the UTC clock, `Unspecified` | the clock, `Unspecified` |
| none | the clock of the text, `Unspecified` | the clock of the text, `Unspecified` (the offset is not applied) | the clock, `Unspecified` |

Only a declared `Local` depends on the time zone of the machine, by design. With no declared kind, `2025-03-04T09:30:00Z`, `2025-03-04T09:30:00+01:00` and `2025-03-04T09:30:00` all read as 09:30, so the instant of a text with an offset is lost. Declare a kind (`Utc` is recommended) to get the instant back.

A list element is the exception when the property declares no kind (with or without `Format = "o"`): it keeps the kind of its text. `Z` gives `Utc`, an offset gives the UTC instant with kind `Utc` (`2025-03-04T09:30:00+01:00` reads as `08:30:00Z`), and no zone gives `Unspecified`. The values of a dictionary (declared `Utc`, `Local`, `Unspecified` or no kind, without a `Format`), and the elements of a list that declares a kind (`Utc`, `Local` or `Unspecified`, without a `Format`), read like the scalar property of the same declaration.

- A property with `Format = "o"` (or `"O"`) is read like a property without a `Format`: any ISO 8601 round-trip text is accepted, with any number of fraction digits. `2025-03-04T09:30:00.123Z` (JavaScript `toISOString()`) and `2025-03-04T09:30:00Z` read as 09:30 with the kind that the declaration gives (`Utc` for a declared `Utc`). Every other `Format` is parsed exactly, and a text that does not match it throws `DynamoDbMappingException`.
- The elements of a list and the values of a dictionary with a declared `Utc`, `Local` or `Unspecified` kind and no `Format` are read like a scalar property with the same declaration, by the entity mapper and the projection mapper. A dictionary with no declared kind (with or without `Format = "o"`) is read like the scalar with no declared kind, and the stream mapper reads a list like the entity mapper (`StreamMapper_ReadsAListLikeTheEntityMapper`) and a `Utc` dictionary value with an offset text as the UTC instant. A list or dictionary with a custom `Format` (declared `Utc`) reads the text of that format. `DateTimeCollectionKindTests` pins each of these: `ElementAndMapValue_AreReadLikeTheScalarWithTheSameDeclaration` for the comparison with the scalar, `UndeclaredListElement_KeepsTheKindOfTheTextInEveryZone` and `UndeclaredListWithRoundTripFormat_ReadsLikeTheListWithoutAFormat` for the undeclared list, and `ListWithFormat_ReadsTheFormattedText` for the custom `Format`.
- A stream image (`[GenerateStreamConversion]`) is read with the same rules as an item: every row of the entity read has the same result in the stream read.
- A key text is read only in the form `yyyy-MM-ddTHH:mm:ss.fffZ` ([A component of a `[Computed]` key](#a-component-of-a-computed-key)).
- `DynamicFieldCollection.GetDateTime` parses with `RoundtripKind`: `Z` gives `Utc`, an offset gives `Local` converted to the time of the machine, no zone gives `Unspecified`.
- Nothing validates the `Kind` or the zone of a stored text on read.

## Sort Order

DynamoDB compares `S` values by their UTF-8 bytes. Text with the same number of fraction digits and the same zone designator sorts by instant. Text with different designators does not: `2025-03-04T20:30:00.0000000-06:00` sorts before `2025-03-04T22:00:00.0000000Z` although it is six hours later (the DynamoDB Local test returns the items in this order). The same instant is different strings as `Z` text and as offset text. A column that is queried with `>`, `<` or `Between` should hold one form. A declared `Utc` writes `Z` text, so a column that is written only through such a property holds one form.

## Writing From Another Client

Write text that the property reads correctly:

- For a property with **no `Format`**: any ISO 8601 text with `Z` or an offset is read as the right instant when the property declares `Utc` (offsets are converted to UTC). With no declared kind a scalar property reads the clock of the text and drops the offset (a list element keeps the instant, see [What a Read Returns](#what-a-read-returns)), so declare a kind.
- For a property with **`Format = "o"`**: any ISO 8601 round-trip text is read. The library writes seven fraction digits (`2025-03-04T09:30:00.1230000Z`), so other readers of the same column see that form.
- For a property with **any other `Format`**: write exactly that format.
- For a **key**: for a `DateTime` component, write the UTC clock as `yyyy-MM-ddTHH:mm:ss.fffZ` with three fraction digits.
- Text with no zone is read as the clock of the declared kind. An undeclared property labels it `Unspecified`.

## Reading What the Library Wrote

- `Utc` declared: `Z` text, a valid RFC 3339 timestamp.
- `Local` declared: the offset of the writing machine at that instant, a valid RFC 3339 timestamp and a correct instant. The offset is the offset of the machine, not of the user.
- `Unspecified`, or a format without a zone: no zone. The text is ISO 8601 local time and not RFC 3339, so the reader must know by convention that it is a wall clock or a UTC date.
- A key text that came from a `Local` or `Unspecified` value claims `Z` and is wrong by the offset of the zone.
- A format of `u`, `r`, `R` or a literal `Z` or `GMT` on a property that is declared `Local` or `Unspecified` writes a UTC designator for a local clock, in a property and in a key specifier. A reader that trusts the `Z` is wrong by the offset. Data written this way looks like true data: a scan cannot find it, and only the format in the code shows it.
- A text that was written under another declaration or version stays in the table as it was written. Changing the declared kind of a property changes what is written from then on and how every stored text is read, but it does not rewrite the stored items.

## Tests That Pin This Page

The expected text of each row comes from a probe that ran the code of `develop` in three time zones, and the unit and generator tests run each row in `UTC`, `America/Chicago` and `Asia/Tokyo` and under `en-US` and `de-DE`. The DynamoDB Local tests use the culture of the process that runs them. The process time zone is set through the `TZ` environment variable, which works on Linux and macOS, so the zone tests are skipped on Windows.

| Section | Tests |
|---|---|
| A `DateTime` attribute, formats that write a zone, shapes | `Oproto.FluentDynamoDb.UnitTests/DateTimeStoredFormat/AttributeValueWriteTests.cs` |
| What a read returns, dynamic fields | `AttributeValueReadTests.cs`, `DateTimeFormatReadTests` and `DateTimeCollectionKindTests` in `Oproto.FluentDynamoDb.SourceGenerator.UnitTests/Generators` (the `Format = "o"` read, the read of collections in the entity, projection and stream mappers), and `GsiAndStreamStoredFormatTests.cs` in `Oproto.FluentDynamoDb.SourceGenerator.UnitTests/Generators/DateTimeStoredFormat` for the stream image |
| Date and time in a key, bare keys | `KeyTextTests.cs`, and `GsiAndStreamStoredFormatTests.cs` for GSI keys and the key-text helpers |
| An `[Encrypted]` property with a `Format` | `EncryptedFormatTextTests` in `Oproto.FluentDynamoDb.SourceGenerator.UnitTests/Generators` (the Put text, the read of the text of the `Format`, the fallback, the rejected texts, the stream mapper), `EncryptedFormatUpdateTextTests` (the update text) and `EncryptedFormatUpdateRoundTripTests` on DynamoDB Local |
| Condition and update values, other builders | `ConditionAndUpdateValueTests.cs`, `OtherBuilderPathTests.cs` |
| DynamoDB Local: batch, transaction, PartiQL, sort order | `Oproto.FluentDynamoDb.IntegrationTests/RealWorld/DateTimeStoredFormatPathsE2eTests.cs` |

## See Also

- [DateTime Kind Guide](../core-features/datetime-kind-guide.md): the declared kind and the reader of each kind
- [Format Strings Guide](../core-features/format-strings-guide.md)
- [Blind Index Specification](BlindIndexSpecification.md): the stored-format rules and test vectors of a blind index, for clients in other languages
- [Attribute Reference](AttributeReference.md#dynamodbattribute)
