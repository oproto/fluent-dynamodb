# DateTime Kind Guide

## Overview

The `DateTimeKind` parameter in `DynamoDbAttribute` controls how DateTime values are handled during serialization and deserialization. This ensures consistent timezone handling across all DynamoDB operations and prevents common timezone-related bugs.

## Understanding DateTimeKind

.NET's `DateTime` type includes a `Kind` property that indicates whether the time is:

- **Unspecified**: No timezone information (default)
- **Utc**: Coordinated Universal Time
- **Local**: Local time based on the system's timezone

Without explicit handling, DateTime values can lose their timezone information when stored in DynamoDB, leading to incorrect time calculations and display issues.

## When to Use Each DateTimeKind

### DateTimeKind.Utc (Recommended)

**Use for:**
- Timestamps and audit trails
- Event times that need to be consistent across timezones
- API responses and requests
- Any time-sensitive data shared across regions
- Scheduled tasks and cron jobs

**Benefits:**
- Consistent across all servers and regions
- No ambiguity during daylight saving time transitions
- Standard practice for distributed systems
- Easy to convert to any local timezone for display

**Example:**
```csharp
public class AuditLog
{
    [DynamoDbAttribute("created_at", DateTimeKind = DateTimeKind.Utc, Format = "o")]
    public DateTime CreatedAt { get; set; }
    
    [DynamoDbAttribute("modified_at", DateTimeKind = DateTimeKind.Utc, Format = "o")]
    public DateTime ModifiedAt { get; set; }
}

// Usage
var log = new AuditLog
{
    CreatedAt = DateTime.UtcNow,  // Always use UtcNow for UTC timestamps
    ModifiedAt = DateTime.UtcNow
};
```

### DateTimeKind.Local

**Use for:**
- User-facing display times that should reflect local timezone
- Scheduled events tied to a specific timezone
- Business hours or operating schedules

**Cautions:**
- Local time depends on the server's timezone configuration
- Can cause issues in distributed systems with servers in different timezones
- Ambiguous during daylight saving time transitions
- Not recommended for most scenarios

**Example:**
```csharp
public class BusinessHours
{
    [DynamoDbAttribute("opening_time", DateTimeKind = DateTimeKind.Local)]
    public DateTime OpeningTime { get; set; }
    
    [DynamoDbAttribute("closing_time", DateTimeKind = DateTimeKind.Local)]
    public DateTime ClosingTime { get; set; }
}

// Usage - be aware of server timezone
var hours = new BusinessHours
{
    OpeningTime = new DateTime(2024, 3, 15, 9, 0, 0, DateTimeKind.Local),
    ClosingTime = new DateTime(2024, 3, 15, 17, 0, 0, DateTimeKind.Local)
};
```

### DateTimeKind.Unspecified (Default)

**Use for:**
- Date-only values where time is not relevant
- Times where timezone is managed separately
- Legacy code migration where timezone handling is done manually
- Relative times (e.g., "2 hours from now")

**Cautions:**
- No automatic timezone conversion
- Requires manual timezone management
- Can lead to confusion about what timezone the value represents

**Example:**
```csharp
public class Event
{
    // Date only - timezone not relevant
    [DynamoDbAttribute("event_date", DateTimeKind = DateTimeKind.Unspecified, Format = "yyyy-MM-dd")]
    public DateTime EventDate { get; set; }
    
    // Duration - relative time, stored as a number of ticks (N), not as text
    [DynamoDbAttribute("duration")]
    public TimeSpan Duration { get; set; }
}

// Usage
var evt = new Event
{
    EventDate = new DateTime(2024, 3, 15),  // Date only
    Duration = TimeSpan.FromHours(2)
};
```

A `TimeSpan` is not affected by `DateTimeKind` or `Format`. It is stored as its tick count, so `TimeSpan.FromHours(2)` is stored as `72000000000` and sorts in time order. See [`char` and `TimeSpan` Properties](EntityDefinition.md#char-and-timespan-properties).

## How DateTime Kind Works

### Serialization (ToDynamoDb)

When storing a DateTime with a specified Kind:

```csharp
[DynamoDbAttribute("timestamp", DateTimeKind = DateTimeKind.Utc, Format = "o")]
public DateTime Timestamp { get; set; }
```

**Generated code:**
```csharp skip
// If DateTimeKind is Utc
var timestampValue = entity.Timestamp.ToUniversalTime();
var timestampFormatted = timestampValue.ToString("o", CultureInfo.InvariantCulture);
item["timestamp"] = new AttributeValue { S = timestampFormatted };

// If DateTimeKind is Local
var timestampValue = entity.Timestamp.ToLocalTime();
var timestampFormatted = timestampValue.ToString("o", CultureInfo.InvariantCulture);
item["timestamp"] = new AttributeValue { S = timestampFormatted };

// If DateTimeKind is Unspecified (or not specified)
var timestampFormatted = entity.Timestamp.ToString("o", CultureInfo.InvariantCulture);
item["timestamp"] = new AttributeValue { S = timestampFormatted };
```

[Stored Formats](../reference/StoredFormats.md) lists the text that every combination of declared kind, `Format` and value kind stores, the formats that write a zone designator (`u`, `r`, `R`, a literal `Z` or `GMT`: a `Local` or `Unspecified` clock then carries a UTC designator that is false) and the text of a `DateTime` in a key.

### Conditions, Filters, Key Conditions and Update Values

A value (a `DateTime` or a `DateTime?`) that a lambda expression compares with a `DateTime` property or assigns to it is written like a Put writes the property: the declared kind converts it first (`Utc` uses `ToUniversalTime()`, `Local` uses `ToLocalTime()`, a declared `Unspecified` converts nothing), then the `Format` is applied. This holds for `Where` and `WithFilter`, for key conditions on the table and on a GSI or LSI sort key, for `Set` and `IfNotExists` in an update, and for `Between`. A property without a declared kind is not converted. An `[Encrypted]` `DateTime` property is the exception for `Set` and `IfNotExists` in an update: the value is not converted, and the `Format` is applied to it as it is.

```csharp
[DynamoDbTable("audit_events")]
public partial class AuditEvent
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("occurred_at", DateTimeKind = DateTimeKind.Utc)]
    public DateTime OccurredAt { get; set; }
}

// The local clock time is converted to UTC, as a Put converts it, so the filter finds what the Put wrote
var since = new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Local);
var recent = await table.AuditEvents.Query(x => x.Pk == "tenant-1")
    .WithFilter(x => x.OccurredAt >= since)
    .ToListAsync();

await table.AuditEvents.Update("tenant-1", "event-1")
    .Set(x => new AuditEventUpdateModel { OccurredAt = since })
    .UpdateAsync();
```

A declared `Utc` converts an `Unspecified` value as a local clock time, because `ToUniversalTime()` does that. Pass a value that has the declared kind, so that the text does not depend on the machine's time zone.

The values of a format string (`WithFilter("occurred_at >= {0}", value)`), of PartiQL parameters and of `WithValue` have no property, so they are written as they are. Convert such a value yourself with `ToUniversalTime()`. A whole `List<DateTime>` or `Dictionary<string, DateTime>` is converted like a Put converts it, in a condition (`Where(x => x.Slots == slots)`) and in a whole-value `Set` (see [Lists and Dictionaries of `DateTime`](#lists-and-dictionaries-of-datetime)): each element or value takes the declared kind, then the `Format`. An empty collection is written by a Put and by a whole-value `Set` as an empty list (`L: []`) or an empty map (`M: {}`). Items written before the empty form was introduced have no attribute (written by `Put`) or `NULL` (written by a whole-value `Set`), so `x.Slots == empty` matches all three forms, and `x.Slots != empty` needs an attribute that holds elements. A `[JsonBlob]` list or dictionary is stored as one JSON string and is not converted in a condition, on a builder typed on the entity or on a projection of it. One element of a list in a condition or an update (`x.Slots[0] == value`, `Append`, `SetAt`) and one value of a dictionary are not converted: they are written as `ToString("o")` of the value as it is, so pass a value that has the declared kind.

### Deserialization (FromDynamoDb)
When retrieving a DateTime, the reader parses the stored text and then labels the result with the declared kind. A stored string that ends in `Z` or carries an offset denotes an instant, and a string without a zone denotes a clock time. The reader parses so that the declared kind is the right label for the result, on every machine:
```csharp skip
// If DateTimeKind is Utc: the stored instant is converted to UTC, a clock time is taken as UTC
if (DateTime.TryParse(item["timestamp"].S, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var parsed))
{
    entity.Timestamp = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
}
// If DateTimeKind is Local: the stored instant is converted to local time, a clock time is taken as local
if (DateTime.TryParse(item["timestamp"].S, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var parsed))
{
    entity.Timestamp = DateTime.SpecifyKind(parsed, DateTimeKind.Local);
}
// If DateTimeKind is Unspecified: the stored instant becomes its UTC clock time, a clock time is kept, the kind is dropped
if (DateTime.TryParse(item["timestamp"].S, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var parsed))
{
    entity.Timestamp = DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified);
}
// If no DateTimeKind is declared: the text is parsed as a DateTimeOffset (a text without a zone is taken as UTC)
// and the date and time of the text is returned with DateTimeKind.Unspecified
if (DateTimeOffset.TryParse(item["timestamp"].S, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
{
    entity.Timestamp = parsed.DateTime;
}
```
Without a `Format` the reader uses `DateTime.Parse` with `CultureInfo.InvariantCulture` instead of `TryParseExact`. A property that declares a kind returns the same instant, or for a clock time the same clock, with that kind on every machine, whatever the machine's time zone and whether the stored text ends in `Z` or carries an offset such as `+00:00`.

#### What a stored text becomes

A text that ends in `Z` or carries an offset is an instant. A text without a zone is a clock time. This is what each declaration returns for each of them. Only `Local` depends on the machine's time zone, by design.

| Declared kind | Text ends in `Z` | Text has an offset | Text has no zone |
|---|---|---|---|
| `Utc` | that instant, `Utc` | converted to UTC, `Utc` | the clock is taken as UTC, `Utc` |
| `Local` | converted to the local time of the machine, `Local` | converted to the local time of the machine, `Local` | the clock is taken as local, `Local` |
| `Unspecified` | the UTC clock, `Unspecified` | converted to the UTC clock, `Unspecified` | the clock, `Unspecified` |
| none | the clock of the text, `Unspecified` | the clock of the text, `Unspecified` (the offset is not applied) | the clock, `Unspecified` |

With no declared kind the value is the date and time that the text holds, with `DateTimeKind.Unspecified`, on every machine. `2025-03-04T09:30:00Z`, `2025-03-04T09:30:00+01:00` and `2025-03-04T09:30:00` all read as 09:30. The reader does not convert to the local time of the machine, so the same item reads the same on a server in UTC, in Chicago and in Tokyo. The offset is not applied, so the instant of a text with an offset is lost: declare a kind (`Utc` is recommended) to get the instant back. This holds with and without a `Format`, for a `Format` that has a zone (`o`, `zzz`, `K`) too, and for an `[Encrypted]` property.

#### `Format = "o"` and ISO 8601 text from other writers

A property with `Format = "o"` (or `"O"`) is read like a property without a `Format`: the reader accepts any ISO 8601 round-trip text, with any number of fraction digits, with `Z`, with an offset or with no zone. The text that JavaScript (`2025-03-04T09:30:00.123Z`), Python (six digits, `+00:00`) and Go (up to nine digits) write reads, and so does `2025-03-04T09:30:00Z`. The text that the property writes is the same as before: `ToString("o", CultureInfo.InvariantCulture)`, seven fraction digits. Every other `Format` is parsed exactly, so a text that does not match it throws `DynamoDbMappingException`. The reader of `Format = "o"` also accepts the other date texts that `DateTime.Parse` accepts in the invariant culture, such as `03/04/2025`.

An `[Encrypted]` `DateTime` property is read the same way, with one difference in the parse. Without a `Format`, a Put and an update expression both encrypt `ToString("O", CultureInfo.InvariantCulture)` of the value, which keeps the fractional seconds and, for a `Utc` value, the `Z`. The reader parses the plaintext with `DateTime.ParseExact(text, "O", CultureInfo.InvariantCulture, styles)` and labels the result with the declared kind, so text that has no zone (a value of kind `Unspecified`) and text that ends in `Z` or carries an offset (a `Utc` or `Local` value) both read back as the declared kind. With no declared kind the value is the date and time of the text with `Unspecified`, as for an unencrypted property. With a `Format` a `Put` converts the value to the declared kind first and then applies the `Format`, exactly as on a property that is not encrypted (an update expression applies the `Format` to the value as it is, so pass a value that has the declared kind), and the reader parses the text of the `Format` with the same styles and falls back to the `"O"` text ([A `Format` on an Encrypted Property](encryption-guide.md#a-format-on-an-encrypted-property)). `Format = "o"` on an encrypted property reads the strict `"O"` text only: unlike a property that is not encrypted it does not accept other date texts such as `03/04/2025`.

The current culture plays no part in an encrypted `DateTime`. Versions before this change encrypted `DateTime.ToString()` of the current culture, for example `12/28/2024 2:30:45 PM` under en-US and `28.12.2024 14:30:45` under de-DE. That text has no fractional seconds and no kind, and it is not the `"O"` text. The reader does not accept it any more: it throws a `DynamoDbMappingException` whose inner exception is a `FormatException`, whatever the culture of the writer was. This also applies to an encrypted `DateTimeOffset` and `TimeOnly` that a Put wrote, and to an encrypted `DateOnly` except one written under a culture whose short date is `yyyy-MM-dd` (see [The Text of an Encrypted Value](encryption-guide.md#the-text-of-an-encrypted-value) for the list and the migration steps). An item that an update expression wrote already holds the `"O"` text (or the text of the `Format`, for a property that declares one) and keeps reading. A property that declares a `Format` also reads an old text that matches its `Format` ([A `Format` on an Encrypted Property](encryption-guide.md#a-format-on-an-encrypted-property)).

### Lists and Dictionaries of `DateTime`

The declared `DateTimeKind` and `Format` of the property apply to every element of a `List<DateTime>` (and of the other list types, such as `IReadOnlyList<DateTime>` and `IEnumerable<DateTime>`) and to every value of a `Dictionary<string, DateTime>`. An element or a value is written and read like a scalar `DateTime` property with the same declaration. The projection mapper and the stream mapper of an entity with `[GenerateStreamConversion]` read them the same way.

```csharp
public class Schedule
{
    // Every element is converted to UTC and stored as "o" text; every element is read back with Kind Utc
    [DynamoDbAttribute("slots", DateTimeKind = DateTimeKind.Utc)]
    public List<DateTime> Slots { get; set; } = new();

    // Every value is stored as yyyy-MM-dd
    [DynamoDbAttribute("holidays", DateTimeKind = DateTimeKind.Unspecified, Format = "yyyy-MM-dd")]
    public Dictionary<string, DateTime> Holidays { get; set; } = new();
}
```

A list element with no declared kind and no `Format`, or with `Format = "o"`, is written as it is (`ToString("O")` or `ToString("o")`) and read with the kind of its text: a text that ends in `Z` or carries an offset is the UTC instant with `DateTimeKind.Utc`, a text without a zone is a clock time with `DateTimeKind.Unspecified`. The result does not depend on the time zone of the machine. A dictionary value with no declared kind is read like a scalar property with no declared kind. A `Format` on a collection of another element type (for example `List<int>`) is still not applied.

`HashSet<DateTime>` and a nullable element (`List<DateTime?>`) are not supported by the generator and are reported at build time ([DYNDB106](../diagnostics/DYNDB/DYNDB106.md), [DYNDB134](../diagnostics/DYNDB/DYNDB134.md)).

An unencrypted `DateTimeOffset` is stored as `ToString("O")` and read with `DateTimeOffset.Parse(text, CultureInfo.InvariantCulture)`, so the current culture and its calendar do not matter. The stored text did not change.

## Enforcement Modes (`DateTimeEnforcement`)
`DateTimeEnforcement` is a setting that says how strictly the generated code treats the `Kind` of a `DateTime`. It has three values: `Lenient` (the default), `Declared` and `Strict`.
> **Status in this version.** `Lenient` is today's behavior and reports nothing. `Declared` reports at build time and changes nothing else: the generated code, the stored text and the run-time behavior are the same in `Lenient` and `Declared`. `Strict` fails the build for the findings of `Declared` that it escalates and, for the attribute values that an entity writes, checks the `Kind` of every `DateTime` before it is written (see [Strict](#strict)). `Strict` also checks the `Kind` of the values of lambda conditions, filters, key conditions and updates (see [Strict in conditions and updates](#strict-in-conditions-and-updates)) and of the `DateTime` components of a computed key (see [Strict for key components](#strict-for-key-components)). It does not check an assignment into a nested map in an update: [What `Strict` does not check](#what-strict-does-not-check) lists every path.
The setting is written as a named argument:
```csharp
// The default of every DateTime of the entity
[DynamoDbTable("Appointments", DateTimeEnforcement = DateTimeEnforcement.Declared)]
public partial class Appointment
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AppointmentId { get; set; } = string.Empty;
    // Uses the default of the entity
    [DynamoDbAttribute("starts_at", DateTimeKind = DateTimeKind.Utc)]
    public DateTime StartsAt { get; set; }
    // Overrides it for this property
    [DynamoDbAttribute("booked_at", DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = DateTimeEnforcement.Strict)]
    public DateTime BookedAt { get; set; }
}
```
The mode of a property is the first match of the argument on the property, the argument on its entity, and `Lenient`. Writing the argument is what sets it, so a property that writes `Lenient` overrides an entity that sets `Strict`. A nested `[DynamoDbEntity]` type uses its own setting and does not take the one of the entity that contains it. A `DateTime` key component declares its kind and its mode on `[Extracted]`; for a key component the declared kind is an assertion and never converts the value.
The argument is valid on a `DateTime`, a `DateTime?`, a list of `DateTime` and a `Dictionary<string, DateTime>`. On `DateTimeOffset`, `DateOnly`, `TimeOnly` or any other type it is the build error DYNDB157, whatever its value. See the [attribute reference](../reference/AttributeReference.md#datetimeenforcement) for every place the setting can be written.
### What `Declared` Reports
`Declared` adds build warnings and nothing else. Every warning is reported where the fix is written, and each one has its own page.
| Finding | Warning |
|---------|---------|
| A mapped `DateTime`, `DateTime?`, `[Encrypted]` `DateTime`, list or dictionary of `DateTime`, bare key or index key, a mapped source property of a `[Computed]` key, or an `[Extracted]` `DateTime` has no declared `DateTimeKind` | [DYNDB148](../diagnostics/DYNDB/DYNDB148.md) |
| A key component declares `Local` or `Unspecified`, but its placeholder has no format specifier, so the key text ends in a literal `Z` | [DYNDB150](../diagnostics/DYNDB/DYNDB150.md) |
| A `Format` or a key specifier writes a zone the declared kind does not have: `u`, `r`, `R` or a literal `Z`, `GMT` or `UTC` on `Local` or `Unspecified`; `z`, `zz`, `zzz` or `U` on `Unspecified` | [DYNDB152](../diagnostics/DYNDB/DYNDB152.md) |
| A `Local` property or key component has a pattern that writes no zone, or converts to UTC and writes no zone (this one is also reported in `Strict`) | [DYNDB154](../diagnostics/DYNDB/DYNDB154.md) |
| `DateTimeKind` is written on a property whose type is not a `DateTime` or a collection of `DateTime` (this one is also reported in `Strict`) | [DYNDB155](../diagnostics/DYNDB/DYNDB155.md) |
`Lenient` reports none of them, so an existing build does not get a new message by upgrading. A `[TimeToLive]` property is never reported: its write ignores the declared kind. A declared `Unspecified` is a declaration, so it satisfies DYNDB148.
```csharp
[DynamoDbTable("Appointments", DateTimeEnforcement = DateTimeEnforcement.Declared)]
public partial class Appointment
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AppointmentId { get; set; } = string.Empty;
    // Declared: no warning
    [DynamoDbAttribute("starts_at", DateTimeKind = DateTimeKind.Utc)]
    public DateTime StartsAt { get; set; }
    // A date with no zone, declared as a wall clock: no warning
    [DynamoDbAttribute("day", DateTimeKind = DateTimeKind.Unspecified, Format = "yyyy-MM-dd")]
    public DateTime Day { get; set; }
    // A local clock stored with its offset: no warning
    [DynamoDbAttribute("local_at", DateTimeKind = DateTimeKind.Local, Format = "o")]
    public DateTime LocalAt { get; set; }
}
```
**What the build cannot see.** The pattern check detects the standard formats `o`, `O`, `u`, `r`, `R` and `U`, the specifiers `K`, `z`, `zz` and `zzz`, and a literal whole word `Z`, `GMT` or `UTC` in any case. A literal that spells another zone name, such as `'CET'`, `'PST'` or `'ZZ'`, is not detected, and a `Local` or `Unspecified` property with such a pattern is accepted although its text names a zone that the clock does not have. The check compares what the code declares, not what the value is: it is a guard rail and not a proof. Data that was written before the pattern was fixed stays in the table, and a false `Z` looks like a true one, so no scan finds it. The key-text helpers of a bare `DateTime` key (`GetPartitionKey` and `GetSortKey`) build a label from a value that was read, and no setting changes them.
### Adopting Declared
Upgrading changes nothing: the default is `Lenient`. The steps for a team that wants the warnings:
1. **Set `Declared`** on an entity, a nested type or a property. Each DYNDB148 names a `DateTime` without a declared kind. DYNDB152 and DYNDB154 name a `Format` or key specifier that writes a false zone or loses it.
2. **Decide the kind from what the code really passes**, not from what is stored. Adding `DateTimeKind = Utc` is a data-behavior change for that property: from then on a `Local` or `Unspecified` value is converted on write (`Unspecified` is taken as local time), and the read labels the result `Utc` and takes a stored clock without a zone as UTC. "No data migration needed" holds for the read label. It does not hold for the write of a value that is not UTC.
3. **Audit the stored columns** that you declare `Utc`: stored text with an offset (`-06:00`) or without a zone was written with another kind. Rewriting mixed text to `Z` makes range queries correct. A key component is different: the declared kind of a key component is an assertion and never converts a value, so declaring it does not change a key that is stored.
4. **Run the tests in a zone that is not UTC** (for example `TZ=America/Chicago`). A machine in UTC hides the conversions, because `Local` and `Utc` are then the same instant.
A date that only holds a day (`{Day:yyyy-MM-dd}` in a key, or a property with `Format = "yyyy-MM-dd"`) is better as a `DateOnly`, which has no `Kind` and is outside the setting.
### Strict
`Strict` is `Declared` with two additions. At build time the findings that say a value cannot be checked or can be written falsely are errors. At run time the `Kind` of every `DateTime` that an entity writes, of every `DateTime` that a lambda condition, filter or update compares with a property or assigns to it, and of every `DateTime` that goes into the text of a computed key, must be the `DateTimeKind` that its property or key component declares, or the call throws before any request exists. `Strict` compares the label (`DateTime.Kind`) and not the instant. A value that passes is written with exactly the text that `Lenient` writes for it.
```csharp
[DynamoDbTable("Orders", DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
    [DynamoDbAttribute("created_at", DateTimeKind = DateTimeKind.Utc)]
    public DateTime CreatedAt { get; set; }
    // Strict needs a declaration: without DateTimeKind this property is the build error DYNDB149
    [DynamoDbAttribute("shipped_at", DateTimeKind = DateTimeKind.Utc)]
    public DateTime? ShippedAt { get; set; }
    [DynamoDbAttribute("events", DateTimeKind = DateTimeKind.Utc)]
    public List<DateTime> Events { get; set; } = new();
}
```
```csharp
// Passes: the value has the declared kind
await table.Orders.PutAsync(new Order { OrderId = "1", CreatedAt = DateTime.UtcNow });
// Throws DynamoDbMappingException before any request: a Local value for a property declared Utc
await table.Orders.PutAsync(new Order { OrderId = "2", CreatedAt = DateTime.Now });
// Convert explicitly: the exception says how
await table.Orders.PutAsync(new Order { OrderId = "3", CreatedAt = DateTime.Now.ToUniversalTime() });
```
#### What `Strict` reports at build time
| Finding | `Declared` | `Strict` |
|---------|------------|----------|
| A mapped `DateTime`, `DateTime?`, `[Encrypted]` `DateTime`, bare or index key property, mapped source property of a `[Computed]` key, list or dictionary of `DateTime` has no declared `DateTimeKind` | warning [DYNDB148](../diagnostics/DYNDB/DYNDB148.md) | error [DYNDB149](../diagnostics/DYNDB/DYNDB149.md) |
| An `[Extracted]` `DateTime` key component has no declared `DateTimeKind` | warning [DYNDB148](../diagnostics/DYNDB/DYNDB148.md) | error [DYNDB149](../diagnostics/DYNDB/DYNDB149.md) |
| A key component declares `Local` or `Unspecified`, but its placeholder has no format specifier, so the key text ends in a literal `Z` | warning [DYNDB150](../diagnostics/DYNDB/DYNDB150.md) | error [DYNDB151](../diagnostics/DYNDB/DYNDB151.md) |
| A `Format` or key specifier writes a zone the declared kind does not have | warning [DYNDB152](../diagnostics/DYNDB/DYNDB152.md) | error [DYNDB153](../diagnostics/DYNDB/DYNDB153.md) |
| A `Local` pattern writes no zone, or `DateTimeKind` is on a type with no kind | warning [DYNDB154](../diagnostics/DYNDB/DYNDB154.md), [DYNDB155](../diagnostics/DYNDB/DYNDB155.md) | the same warnings |
| A `[DynamoDbMap]` property of a `Strict` entity holds a nested type whose mode is weaker and that contains a `DateTime` | nothing | warning [DYNDB158](../diagnostics/DYNDB/DYNDB158.md) |
A `[TimeToLive]` property needs no declaration. The error of a key component is reported once for each declaration site: DYNDB149 on the `[Extracted]` attribute that lacks the kind, and DYNDB151 on the `[Computed]` attribute of each key that uses the component (each key has its own fix). A mapped property that is the source of a computed key is reported by the first row of the table, once, whatever number of keys use it. An error cannot be silenced with `#pragma`: to see the findings as warnings, use `Declared`.
#### What `Strict` checks at run time
The check is an exact match of `DateTime.Kind` with the declared kind: `DateTime.Now` and `DateTime.Today` are `Local`, `default(DateTime)` and `new DateTime(2025, 3, 4)` are `Unspecified`, and a value deserialized from JSON without a zone is `Unspecified`. For a property declared `Utc`, each of them throws.
| Declared kind | `Utc` value | `Local` value | `Unspecified` value |
|---------------|-------------|---------------|---------------------|
| `Utc` | passes | throws | throws |
| `Local` | throws | passes | throws |
| `Unspecified` | throws | throws | passes |
The check runs before the conversion of the declared kind, before the `Format` and before the `AttributeValue` is built, in this order: the kind of the value is validated, then the declared kind converts it (`Utc` uses `ToUniversalTime()`, `Local` uses `ToLocalTime()`), then the `Format` is applied. For a value that passes the conversion changes nothing, so the stored text is the text of `Lenient`.
Where the check runs, and what the exception is:
| Write | Check | Exception |
|-------|-------|-----------|
| A `DateTime` or `DateTime?` property, in `Put`, in a batch write and in a transaction write (they all use the mapper). A `null` is not written and not checked | the value | `DynamoDbMappingException`, naming the entity and the property |
| An `[Encrypted]` `DateTime` | the value, before it is encrypted. The plaintext of a value that passes is the one of `Lenient` | `DynamoDbMappingException`; the encryptor is not called |
| Each element of a `List<DateTime>` (and the other list types) | the element | `DynamoDbMappingException` that names the index (`element 2`) |
| Each value of a `Dictionary<string, DateTime>` | the value | `DynamoDbMappingException` that names the key (`the value for key 'k'`). The key is left out for a `[Sensitive]` property, because a key can be personal data |
| A `[TimeToLive]` `DateTime` | `Unspecified` is rejected, because the write would take it as local time. `Utc` and `Local` pass: both are an instant, and the conversion is exact | `DynamoDbMappingException` |
| A property of a nested `[DynamoDbEntity]` type | the nested type resolves its own mode (see below) | `DynamoDbMappingException`, naming the nested type |
| The typed key parameters of `Get`, `Update` and `Delete` for a bare `DateTime` key | the argument | `ArgumentException` with the name of the parameter |
| A `DateTime` component of a computed key: `Keys.Pk`, `Keys.Sk`, the key builders of an index, and the typed `Get`, `Update` and `Delete` overloads that call them | the argument | `ArgumentException` with the name of the parameter |
| A `DateTime` component of a computed key that `Put`, a batch write or a transaction write builds from the entity | the property value, before the key text is built | `DynamoDbMappingException`, naming the entity and the component |
A `null` collection is not written and not checked, and an empty one has no element to check. The exception of an element or a value reaches the caller as it is, also for a `[Sensitive]` property. A `[Sensitive]` or `[Encrypted]` property that holds a nested type is different: the key of a map inside the nested type can be personal data and the nested type cannot know that its parent is hidden, so the failure of the nested write is reported as the sanitized conversion failure of the parent, without the property, the key and the kinds of the nested check. `PutAsync` and the request builders keep wrapping what the serializer throws (an entity with an `[Encrypted]` property serializes when the request runs), so the exception of the check is then the inner exception of the one that the builder throws. With the result API, the exception is a `MappingError` that names the entity and the property.
The message holds the entity, the property, the declared kind, the actual kind and how to convert. It never holds the value: the property can be `[Sensitive]` or `[Encrypted]`, and no log call or exception property of the check holds it either.
```
Property 'CreatedAt' of Order is declared DateTimeKind.Utc but the value has Kind Local. Convert it first, with value.ToUniversalTime(), or with DateTime.SpecifyKind(value, DateTimeKind.Utc) only if it already holds a UTC clock time.
```
`DateTime.SpecifyKind(local, DateTimeKind.Utc)` passes the check and stores a wrong instant: `Strict` checks the label and not the truth. Use `SpecifyKind` only for a value that already holds a clock time of that kind.
A nested type resolves its own mode and a `Strict` parent does not reach into it, because a nested type can be shared by several entities. Set `DateTimeEnforcement = DateTimeEnforcement.Strict` on the `[DynamoDbEntity]` of the nested type. A nested type that has a `Strict` `DateTime` is checked wherever it is written, also inside an entity that says nothing about `Strict`.
#### Strict in conditions and updates
A lambda expression is translated when `Where`, `WithFilter`, `Query(...)` or `Set(...)` is called, and the value in it is only known then. The translators read the mode and the declared kind from the generated metadata of the property (`PropertyMetadata.DateTimeEnforcement` and `DateTimeKind`, which the generator emits for a `Strict` `DateTime` property and for nothing else, so the metadata of every other entity is unchanged) and compare the `Kind` of the raw value before anything is converted. A value that fails throws `ExpressionTranslationException` from that call, so no request is built and nothing is sent. A value that passes is written with the text that `Lenient` writes.
```csharp
var cutoff = DateTime.UtcNow.AddDays(-7);
// Passes: the value has the declared kind (Utc)
var recent = await table.Orders.Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.CreatedAt >= cutoff)
    .ToListAsync();
// Throws ExpressionTranslationException when WithFilter is called: DateTime.Now is Local
var rejected = table.Orders.Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.CreatedAt >= DateTime.Now.AddDays(-7));
// Throws when Set is called: the second assignment holds a Local value, and nothing from the first is kept in the builder
var update = table.Orders.Update(customerId, orderId)
    .Set(x => new OrderUpdateModel { Status = "shipped", CreatedAt = DateTime.Now });
```
The check covers these values:
| Where the value is | Checked |
|--------------------|---------|
| `==`, `!=`, `<`, `<=`, `>`, `>=` against a `DateTime` or `DateTime?` property, in either operand order, in `WithFilter`, in the key condition of `Query`, and in the `Where` of `Put`, `Update` and `Delete`. A nullable value (`x.ShippedAt >= maybe`) is checked when it has a value; a `null` is not checked. A conditional value (`x.CreatedAt >= (useCutoff ? cutoff : floor)`): the test is evaluated, the chosen branch is evaluated once, its `Kind` is checked, and that same value is then written as `Lenient` writes it. A branch must be a constant, a variable or a method call (a cast of one is fine); any other shape (`new DateTime(...)`, `a ?? b`, `a + span`) throws `UnsupportedExpressionException`, so compute it into a local variable first | the value |
| Both bounds of `Between` | each bound |
| A whole `List<DateTime>` or `Dictionary<string, DateTime>` compared with a property (`x.Events == events`) | each element or value |
| A `Set` of a `DateTime` or `DateTime?` property, `IfNotExists`, and the recompute of a computed attribute from the assigned source properties | the value |
| `Append`, `Prepend`, `AppendRange`, `PrependRange` and `SetAt` on a list property | the value, or each element of a range |
| A whole `List<DateTime>` or `Dictionary<string, DateTime>` assigned with `Set` | each element or value, before the conversion of the declared kind and the `Format` |
| A `[TimeToLive]` property | `Unspecified` is rejected, `Utc` and `Local` pass (the lambda writes the Unix seconds of the instant) |
| An `[Encrypted]` property in an update | the value, before it is encrypted |
| A property of a nested `[DynamoDbEntity]` type in a condition (`x.Address.MovedAt == value`) | the value, when the nested type is itself `Strict` |
| A builder typed on a projection | the generator emits the mode in the metadata of the projection, taken from the source property |
The check runs before the conversion, so a `Local` value is rejected where the conversion would have turned it into a `Utc` value that passes: the order is the validation of the kind of the value, then the conversion of the declared kind, then the `Format`, then the `AttributeValue`. A property that has a `Format` (`Format = "yyyy-MM-dd"`) is checked like any other, because the check sees the value and not the text.
The message names the entity (the type that the lambda is written on), the property, the declared kind, the actual kind and how to convert, in the words of the write check. An element names its index (`element 2`) and a value of a dictionary its key (`the value for key 'when'`); the key is left out for a `[Sensitive]` property, and for a map inside a `[Sensitive]` property (`x.PrivateAddress.Visits == visits`), because a key can be personal data. The message never holds the value, and the exception carries no expression (`OriginalExpression` is `null`), because the lambda can hold the value as a literal. A sequence that can be enumerated once (`IEnumerable<DateTime>` from an iterator) is read once.
A `DateTime` that is written into a nested map by an update, and a condition on one element of a list, are not checked: see the next section.
#### Strict for key components
A `DateTime` can be a component of a computed key (`[Computed]`). An `[Extracted]` property cannot also carry `[DynamoDbAttribute]`, so a key component declares its kind and its mode on `[Extracted]`, with the same two named arguments:
```csharp
[DynamoDbTable("Slots", DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class Slot
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("Day", "Marker", Separator = "#")]
    public string Pk { get; set; } = string.Empty;
    // The component declares Utc: the key text is its clock and a literal Z
    [Extracted("Pk", 0, DateTimeKind = DateTimeKind.Utc)]
    public DateTime Day { get; set; }
    [Extracted("Pk", 1)]
    public string Marker { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("S#{Stamp:yyyy-MM-ddTHH:mm:ssK}")]
    public string Sk { get; set; } = string.Empty;
    // With a specifier that writes the offset, the component can declare Local
    [Extracted("Sk", 0, DateTimeKind = DateTimeKind.Local)]
    public DateTime Stamp { get; set; }
}

public static class SlotExamples
{
    public static async Task Run(SlotsTable table)
    {
        // Passes: the component has the declared kind. The key text is the text of Lenient
        var pk = Slot.Keys.Pk(DateTime.UtcNow, "m");
        // Throws ArgumentException (parameter "day") before anything is built: DateTime.Now is Local
        var rejected = Slot.Keys.Pk(DateTime.Now, "m");
        // The typed overloads call the key builders. Passes: Day is UTC and Stamp is a local time, as declared
        var slot = await table.Slots.GetAsync(DateTime.UtcNow, "m", DateTime.Now);
        // Throws ArgumentException (parameter "stamp") and sends nothing: Stamp is declared Local and this value is UTC
        var failure = await table.Slots.GetAsync(DateTime.UtcNow, "m", DateTime.UtcNow);
    }
}
```
**The declared kind of a key component is an assertion and never a conversion.** The key text of a `DateTime` component is the clock of the value, as it is, so `Strict` can only check the value that arrives. Converting would re-key the values that are stored now (`ToUniversalTime()` treats an `Unspecified` value as local time). A component that is a mapped property keeps its `[DynamoDbAttribute(DateTimeKind = ...)]` as the declaration: the column converts as before and the key text does not.
**A key text without a specifier can only say `Utc`.** A placeholder with no format specifier (the `Separator` form, or `{0}` and `{Day}`) writes `yyyy-MM-ddTHH:mm:ss.fffZ`, a literal `Z` after the clock. A `Local` or `Unspecified` component would store a local clock that claims to be UTC, so `Strict` does not build it ([DYNDB151](../diagnostics/DYNDB/DYNDB151.md)). Declare `Utc` and pass UTC values, or give the placeholder a specifier that says what the text means (`{Stamp:yyyy-MM-ddTHH:mm:ssK}` writes the offset of a `Local` value). With a specifier the declared kind may be any kind, and the pattern is classified like the `Format` of a property: a pattern that writes a zone the declared kind does not have is [DYNDB153](../diagnostics/DYNDB/DYNDB153.md), and a `Local` pattern that writes no zone is the warning [DYNDB154](../diagnostics/DYNDB/DYNDB154.md).
The `Kind` check does not change the key text: a value that passes gives exactly the text that `Lenient` gives, in every process time zone and culture. A `default(DateTime)` is rejected by the check that the key builders always had ("DateTime key parameter cannot be default value"), before the check of the kind. **Reading is not changed.** No mode validates a stored text on read, and the read of a key component does not apply the declared kind. A component without a specifier reads back as `Utc`, so an entity that was read can be written again. A component with a specifier reads back with the kind that its text carries: `{Stamp:yyyy-MM-ddTHH:mm:ssK}` gives `Local` for an offset, but a specifier that writes no zone (`{Day:yyyy-MM-dd}`) gives `Unspecified`, and writing that entity again fails the check of a component declared `Utc` until the code sets the kind (`DateTime.SpecifyKind(entity.Day, DateTimeKind.Utc)`, only for a clock that is UTC).
**Adopting this changes keys.** See [step 6 of Adopting Strict](#adopting-strict): the same moment can have another key text under `Strict`, and an item that was stored under the old text is not found by the new one.
#### What `Strict` does not check
These paths write a `DateTime` that a `Strict` entity does not check in this version. The values that they write are the values that `Lenient` writes.
- **An update that assigns into a nested map** (`Set(x => new Model { Address = new AddressUpdateModel { MovedAt = value } })`). The translator has no metadata for a path inside a nested type (the decision is to leave the nested update path unprotected). The value is converted with the declared kind of the nested property, as in `Lenient`. Use `Put` for such a value, or pass a value that has the declared kind.
- **A condition on one element of a list** (`x.Events[0] == value`). A path through an index has no metadata, and one element is written as `ToString("o")` of the value as it is, as in `Lenient`.
- **The `Format` pattern of a `List<DateTime>` or `Dictionary<string, DateTime>`.** The `Format` is applied to every element or value, but the build does not classify its pattern: DYNDB152, DYNDB153 and DYNDB154 report a scalar `DateTime` property and a key component only. A collection declared `Local` or `Unspecified` with a pattern such as `u` or a literal `Z` writes a false UTC claim and builds, in every mode. Declare `Utc` for such a collection, or use a pattern that writes no zone.
- **The key-text helpers of a bare `DateTime` key** (`GetPartitionKey` and `GetSortKey`). They build a label from a value that was read, and no mode changes them.
- **Reads.** No mode validates a stored text when it is read.
These paths have no property to check, in any version: a hand-made `Dictionary<string, AttributeValue>` item, a pre-built SDK request, a format string (`Where("ts = {0}", value)`), PartiQL parameters, `WithValue`, dynamic fields, the content of a `[JsonBlob]`, and the types `DateTimeOffset`, `DateOnly` and `TimeOnly`, which have no kind to check or carry their offset. A `Format` or key specifier that spells a zone name other than `Z`, `GMT` and `UTC` (for example `'CET'`) is not detected at build time.
#### Adopting Strict
Start with [Adopting Declared](#adopting-declared). Then:
1. **Switch an entity to `Strict`** when the `Declared` warnings are gone. Every DYNDB148 is now DYNDB149 and must be fixed; a pattern that writes a false zone (DYNDB153) must be changed.
2. **Fix the call sites that pass the wrong kind.** The first failures are `DateTime.Now`, `DateTime.Today`, `default`, and values parsed from text without a zone. Convert explicitly, with `ToUniversalTime()`, or create the value with `DateTimeKind.Utc`.
3. **Write the tests with explicit kinds**, and run them in a zone that is not UTC. The check compares the kind only, so a test does not depend on the zone, but the conversion of a value that passes does.
4. **Give a nested type its own mode**, so that DYNDB158 goes away.
5. **Fix the lambdas too.** `Where`, `WithFilter`, `Query(...)` and `Set(...)` throw for a `DateTime.Now` or `DateTime.Today` that was accepted before, so check every query and update of the entity. A value that is converted in the lambda (`DateTime.UtcNow.AddDays(-1)`) keeps its kind.
6. **Audit the key components before you switch an entity that has them.** Today a `Local` or `Unspecified` value gives the key text `clock + Z`. Under `Strict` the caller must pass a `Utc` value, which has another clock, so the key text of the same logical moment changes, and an item that was written under the old text is not found by the new one. First find out whether the keys were built from UTC values (then nothing moves) or from local clocks. For local clocks, re-key: `Put` the item under the new key text and `Delete` the old item, in a transaction, as [Data Migration](../reference/DataMigration.md) section 2 describes for the key text of 1.2. If the old values were `Unspecified`, the instant cannot be rebuilt and the old key stays a label. The build cannot tell what the stored keys came from, so this audit is manual.
7. **Use a `DateOnly` for a date in a key.** A key such as `{Day:yyyy-MM-dd}` or one built from a `DateTime` that only holds a day is better as a `DateOnly`: it has no `Kind`, and the setting does not apply to it.
8. **Do not rely on `Strict` for an assignment into a nested map** (see the list above): pass values that have the declared kind there too.
Rollback: change the mode back. Stored data does not depend on the mode: `Strict` writes the text that `Lenient` writes for the same value.
## Best Practices

### 1. Always Use UTC for Timestamps

```csharp
public class Order
{
    [DynamoDbAttribute("created_at", DateTimeKind = DateTimeKind.Utc, Format = "o")]
    public DateTime CreatedAt { get; set; }
    
    [DynamoDbAttribute("shipped_at", DateTimeKind = DateTimeKind.Utc, Format = "o")]
    public DateTime? ShippedAt { get; set; }
}

// Always use UtcNow
var order = new Order
{
    CreatedAt = DateTime.UtcNow,
    ShippedAt = null
};
```

### 2. Convert to Local Time for Display Only

```csharp
// Store in UTC
[DynamoDbAttribute("created_at", DateTimeKind = DateTimeKind.Utc)]
public DateTime CreatedAt { get; set; }

// Convert to local for display
public string CreatedAtLocal => CreatedAt.ToLocalTime().ToString("g");
```

### 3. Use Date-Only Format with Unspecified Kind

```csharp
public class Appointment
{
    // Date only - no timezone needed
    [DynamoDbAttribute("appointment_date", DateTimeKind = DateTimeKind.Unspecified, Format = "yyyy-MM-dd")]
    public DateTime AppointmentDate { get; set; }
}
```

### 4. Document Timezone Assumptions

```csharp
public class Schedule
{
    /// <summary>
    /// Start time in UTC. Convert to local timezone for display.
    /// </summary>
    [DynamoDbAttribute("start_time", DateTimeKind = DateTimeKind.Utc, Format = "o")]
    public DateTime StartTime { get; set; }
}
```

## Common Scenarios

### Scenario 1: User Registration Timestamp

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("user_id")]
    public string UserId { get; set; } = string.Empty;
    
    // Store registration time in UTC
    [DynamoDbAttribute("registered_at", DateTimeKind = DateTimeKind.Utc, Format = "o")]
    public DateTime RegisteredAt { get; set; }
    
    // Store last login in UTC
    [DynamoDbAttribute("last_login", DateTimeKind = DateTimeKind.Utc, Format = "o")]
    public DateTime? LastLogin { get; set; }
}

// Usage
var user = new User
{
    UserId = Guid.NewGuid().ToString(),
    RegisteredAt = DateTime.UtcNow,
    LastLogin = null
};

await table.Users.Put(user).PutAsync();
```

### Scenario 2: Scheduled Event with Timezone

```csharp
public class ScheduledEvent
{
    [PartitionKey]
    [DynamoDbAttribute("event_id")]
    public string EventId { get; set; }
    
    // Store in UTC for consistency
    [DynamoDbAttribute("scheduled_time", DateTimeKind = DateTimeKind.Utc, Format = "o")]
    public DateTime ScheduledTime { get; set; }
    
    // Store timezone separately for display
    [DynamoDbAttribute("timezone")]
    public string TimeZone { get; set; }
}

// Usage
var evt = new ScheduledEvent
{
    EventId = Guid.NewGuid().ToString(),
    ScheduledTime = DateTime.UtcNow.AddDays(7),
    TimeZone = "America/New_York"
};

// Display in user's timezone
var userTimeZone = TimeZoneInfo.FindSystemTimeZoneById(evt.TimeZone);
var localTime = TimeZoneInfo.ConvertTimeFromUtc(evt.ScheduledTime, userTimeZone);
```

### Scenario 3: Date-Only Field

```csharp
public class Invoice
{
    [PartitionKey]
    [DynamoDbAttribute("invoice_id")]
    public string InvoiceId { get; set; }
    
    // Date only - no time component needed
    [DynamoDbAttribute("invoice_date", DateTimeKind = DateTimeKind.Unspecified, Format = "yyyy-MM-dd")]
    public DateTime InvoiceDate { get; set; }
    
    // Due date - also date only
    [DynamoDbAttribute("due_date", DateTimeKind = DateTimeKind.Unspecified, Format = "yyyy-MM-dd")]
    public DateTime DueDate { get; set; }
}

// Usage
var invoice = new Invoice
{
    InvoiceId = "INV-001",
    InvoiceDate = new DateTime(2024, 3, 15),  // Date only
    DueDate = new DateTime(2024, 4, 15)       // Date only
};
```

## Migration from Existing Code

### Scenario: Adding DateTimeKind to Existing Properties

If you have existing DateTime properties without DateTimeKind specified:

**Before:**
```csharp
public class Order
{
    [DynamoDbAttribute("created_at")]
    public DateTime CreatedAt { get; set; }
}
```

**After:**
```csharp
public class Order
{
    [DynamoDbAttribute("created_at", DateTimeKind = DateTimeKind.Utc, Format = "o")]
    public DateTime CreatedAt { get; set; }
}
```

**Migration Steps:**

1. **Assess Current Data**: Determine what timezone your existing DateTime values represent
2. **Add DateTimeKind**: Add the appropriate DateTimeKind to your attribute
3. **Test Thoroughly**: Verify that existing data is read correctly
4. **Check the Stored Text Before You Rely on It**: The declared kind changes two things. It converts the values that you write from then on (a `Local` or `Unspecified` value is converted to UTC when the property declares `Utc`), and it decides how every stored text is read (see [What a stored text becomes](#what-a-stored-text-becomes)). Stored items are not rewritten, so a column can hold text with different zone designators (`Z`, `-06:00`, no zone) that DynamoDB does not sort by instant (see [Sort Order](../reference/StoredFormats.md#sort-order))

**Important**: If your existing data is already in UTC but stored without timezone information, adding `DateTimeKind = DateTimeKind.Utc` will correctly set the Kind property on deserialization, because a text without a zone is taken as a UTC clock. If the stored clocks are local times, they read as UTC clocks and are wrong by the offset of the zone, so rewrite them first. Text that was written with an offset (the text of a `Local` value) is converted to the UTC instant on read and needs no rewrite to read correctly.

### Handling Mixed Data

If you have mixed data (some UTC, some local, some unspecified):

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbAttribute("created_at", DateTimeKind = DateTimeKind.Utc)]
    public DateTime CreatedAt { get; set; }

    // Custom deserialization to handle legacy data
    public static Order FromDynamoDbWithMigration(Dictionary<string, AttributeValue> item)
    {
        var order = FromDynamoDb<Order>(item);

        // If CreatedAt doesn't have UTC kind, assume it's UTC and fix it
        if (order.CreatedAt.Kind != DateTimeKind.Utc)
        {
            order.CreatedAt = DateTime.SpecifyKind(order.CreatedAt, DateTimeKind.Utc);
        }

        return order;
    }
}
```

## Troubleshooting

### Issue: DateTime.Kind is Unspecified After Retrieval

**Cause**: DateTimeKind not specified in DynamoDbAttribute

**Solution**: Add DateTimeKind parameter
```csharp
[DynamoDbAttribute("timestamp", DateTimeKind = DateTimeKind.Utc)]
public DateTime Timestamp { get; set; }
```

### Issue: Times Are Off by Several Hours

**Cause**: Mixing UTC and local times without proper conversion

**Solution**: 
1. Store all timestamps in UTC
2. Convert to local only for display
3. Use DateTimeKind.Utc consistently

```csharp
public class Order
{
    // Store in UTC
    [DynamoDbAttribute("created_at", DateTimeKind = DateTimeKind.Utc)]
    public DateTime CreatedAt { get; set; }
}

var order = new Order();

// Always use UtcNow
order.CreatedAt = DateTime.UtcNow;

// Convert to local for display
var localTime = order.CreatedAt.ToLocalTime();
```

### Issue: Daylight Saving Time Issues

**Cause**: Using DateTimeKind.Local during DST transitions

**Solution**: Use DateTimeKind.Utc instead
```csharp
public class Reading
{
    // Don't use Local for timestamps
    [DynamoDbAttribute("timestamp", DateTimeKind = DateTimeKind.Local)]  // ❌ Avoid
    public DateTime Timestamp { get; set; }
}
```

```csharp
public class Reading
{
    // Use UTC instead
    [DynamoDbAttribute("timestamp", DateTimeKind = DateTimeKind.Utc)]    // ✅ Recommended
    public DateTime Timestamp { get; set; }
}
```

## Performance Considerations

DateTime Kind conversion has minimal performance impact:

- **ToUniversalTime()**: ~10-20 nanoseconds
- **ToLocalTime()**: ~10-20 nanoseconds
- **SpecifyKind()**: ~5 nanoseconds

The overhead is negligible compared to DynamoDB network latency (typically 1-10 milliseconds).

## See Also

- [Stored Formats](../reference/StoredFormats.md) - The text and the DynamoDB type that every date and time value is stored as, for clients that are not .NET
- [Format Strings Guide](format-strings-guide.md) - Control DateTime string representation
- [DynamoDbAttribute API Reference](../reference/AttributeReference.md#dynamodbattribute) - Complete attribute documentation
- [DateTimeEnforcement](../reference/AttributeReference.md#datetimeenforcement) - The enforcement setting, its values and where it is written
- [.NET DateTime Best Practices](https://learn.microsoft.com/en-us/dotnet/standard/datetime/choosing-between-datetime) - Official .NET guidance
