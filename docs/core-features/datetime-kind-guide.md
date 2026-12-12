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

A value (a `DateTime` or a `DateTime?`) that a lambda expression compares with a `DateTime` property or assigns to it is written like a Put writes the property: the declared kind converts it first (`Utc` uses `ToUniversalTime()`, `Local` uses `ToLocalTime()`, a declared `Unspecified` converts nothing), then the `Format` is applied. This holds for `Where` and `WithFilter`, for key conditions on the table and on a GSI or LSI sort key, for `Set` and `IfNotExists` in an update, and for `Between`. A property without a declared kind is not converted.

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

The values of a format string (`WithFilter("occurred_at >= {0}", value)`), of PartiQL parameters and of `WithValue` have no property, so they are written as they are. Convert such a value yourself with `ToUniversalTime()`. A whole `List<DateTime>` or `Dictionary<string, DateTime>` is converted like a Put converts it, in a condition (`Where(x => x.Slots == slots)`) and in a whole-value `Set` (see [Lists and Dictionaries of `DateTime`](#lists-and-dictionaries-of-datetime)): each element or value takes the declared kind, then the `Format`. An empty collection is the attribute that a Put and a whole-value `Set` write for it (no attribute, or `NULL`): `x.Slots == empty` also matches an item without the attribute, and `x.Slots != empty` needs an attribute that holds elements. A `[JsonBlob]` list or dictionary is stored as one JSON string and is not converted in a condition, on a builder typed on the entity or on a projection of it. One element of a list in a condition or an update (`x.Slots[0] == value`, `Append`, `SetAt`) and one value of a dictionary are not converted: they are written as `ToString("o")` of the value as it is, so pass a value that has the declared kind.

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

An `[Encrypted]` `DateTime` property is read the same way, with one difference in the parse. A Put and an update expression both encrypt `ToString("O", CultureInfo.InvariantCulture)` of the value, which keeps the fractional seconds and, for a `Utc` value, the `Z`. The reader parses the plaintext with `DateTime.ParseExact(text, "O", CultureInfo.InvariantCulture, styles)` and labels the result with the declared kind, so text that has no zone (a value of kind `Unspecified`) and text that ends in `Z` or carries an offset (a `Utc` or `Local` value) both read back as the declared kind. With no declared kind the value is the date and time of the text with `Unspecified`, as for an unencrypted property. A `Format` is not used for an encrypted property, because the writer does not apply it.

The current culture plays no part in an encrypted `DateTime`. Versions before this change encrypted `DateTime.ToString()` of the current culture, for example `12/28/2024 2:30:45 PM` under en-US and `28.12.2024 14:30:45` under de-DE. That text has no fractional seconds and no kind, and it is not the `"O"` text. The reader does not accept it any more: it throws a `DynamoDbMappingException` whose inner exception is a `FormatException`, whatever the culture of the writer was. This also applies to an encrypted `DateTimeOffset` and `TimeOnly` that a Put wrote, and to an encrypted `DateOnly` except one written under a culture whose short date is `yyyy-MM-dd` (see [The Text of an Encrypted Value](encryption-guide.md#the-text-of-an-encrypted-value) for the list and the migration steps). An item that an update expression wrote already holds the `"O"` text and keeps reading.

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
> **Status in this version.** `Lenient` is today's behavior and reports nothing. `Declared` reports at build time and changes nothing else: the generated code, the stored text and the run-time behavior are the same in every mode. `Strict` is accepted, and in this version it reports only the two warnings that `Declared` also reports ([DYNDB154](../diagnostics/DYNDB/DYNDB154.md) and [DYNDB155](../diagnostics/DYNDB/DYNDB155.md)); it does not yet fail the build for the findings of `Declared` and does not yet check the `Kind` of a value when it is written. Later releases add that, and this guide is updated with them.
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
