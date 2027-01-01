# Data Migration After Upgrading from 1.1.1

This page is for an application that stores data with version 1.1.1 and upgrades to this release. Most applications need nothing. Nine kinds of stored data can need a one-time rewrite, and group 10 lists changes that need another action:

1. Encrypted values that the generated mapper wrote as text under the old rules.
2. Computed key text that depended on the culture of the writing process.
3. Encrypted numbers and booleans that an `Update().Set()` wrote as plaintext.
4. A dictionary property that an `Update().Set()` assigned as a whole, which was stored as a list of strings.
5. A member of a nested map that has `[Encrypted]` and that an `Update().Set()` assigned, which was stored in clear text.
6. S3 objects of a `BlobData<T>` floating-point or decimal number, or a negative integer, that a process wrote without a JSON serializer. Positive and negative infinity are affected in nearly every culture, en-US and en-GB included.
7. A `[TimeToLive]` attribute that an `Update().Set()` or an `IfNotExists()` wrote as ISO text in an `S` attribute, where the mapper writes Unix seconds in an `N` attribute.
8. A `DateOnly` or `TimeOnly` that a format string or a PartiQL parameter wrote as the text of the current culture.
9. A `List<DateTime>` property that declares a `Format`, which 1.1.1 ignored.
10. Changes that need another action: constants in attribute arguments, stray attributes of nested-map updates, a `Format` with a backslash, tables with a changed key type, a `DateTime` with an explicit `Unspecified` kind, and an empty dictionary or list.

This release reads only the new text and has no fallback to the old culture text. An item that still holds old data fails with a mapping error, is not found, or reads as the default value of the property (group 3). There are two exceptions. A `DateTimeOffset` in a `Separator` or prefixed key at an offset other than 0 reads without an error as a different instant (group 2). An `[Encrypted]` property that declares a `Format` reads the text of its `Format` first and then the invariant text of earlier 1.2 builds, so an old text that matches the `Format` reads; an old culture text that matches neither still fails as described above ([Encrypted Values With a Format](#encrypted-values-with-a-format)).

Each group below says who is affected, how to detect it, and how to migrate it. The jobs read the raw items with the AWS SDK, so they never depend on the mapper reading the old data. They use your `IFieldEncryptor` and the generated `Keys` class, and you can run all of them from one console app. The jobs print the key of an item and the name of an attribute, never a value.

| Group | Stored data | Symptom after the upgrade |
|-------|-------------|---------------------------|
| [1](#1-encrypted-values-written-under-the-old-text-rules) | Encrypted `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`; encrypted `decimal`, `double`, `float` under a culture whose decimal separator is not the period; encrypted negative integers under a culture whose negative sign is not the hyphen-minus (the rule of [group 6](#6-blob-content-of-a-number-written-without-a-json-serializer)) | `DynamoDbMappingException` with a `FormatException` inside, when the item is read |
| [2](#2-computed-key-text-written-under-the-old-text-rules) | Key attributes built from a `DateTime` in a `Format`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `decimal`, `double`, `float`, or a negative integer, under some cultures | `Get` returns `null` and `Query` misses the item, or a read throws. A `DateTimeOffset` in a `Separator` key reads as another instant |
| [3](#3-encrypted-numbers-and-booleans-written-by-an-update) | `[Encrypted]` number or `bool` that `Update().Set()` changed | The stored attribute is `N` or `BOOL` where the reader expects the encrypted `B` |
| [4](#4-a-dictionary-property-that-an-update-assigned) | A `Dictionary<string, T>` property that `Update().Set()` assigned as a whole | The stored attribute is an `L` of strings where the reader expects an `M`; the dictionary reads back empty, with no error |
| [5](#5-an-encrypted-member-of-a-nested-map-that-an-update-assigned) | A member of a `[DynamoDbMap]` type that has `[Encrypted]`, assigned through a nested path of `Update().Set()` | The stored attribute is an `S` with the clear text where `[Encrypted]` implies ciphertext; the entity cannot read or write such a map, so a read of the item throws |
| [6](#6-blob-content-of-a-number-written-without-a-json-serializer) | The S3 object of a `BlobData<float>`, `BlobData<double>`, `BlobData<Half>`, `BlobData<decimal>`, `BlobData<Complex>` or signed integer property, written without a JSON serializer | The text is not the invariant form: a decimal comma or U+066B, a minus sign other than the hyphen-minus, `∞` or a localized NaN. A JSON serializer fails to read such an object |
| [7](#7-a-timetolive-attribute-that-an-update-wrote-as-text) | The `[TimeToLive]` attribute of an item that `Update().Set()` or `IfNotExists()` changed | The stored attribute is an `S` with ISO text where the mapper writes an `N`. DynamoDB does not expire the item, and a condition on the number does not match it |
| [8](#8-a-dateonly-or-timeonly-that-a-format-string-or-partiql-wrote) | A `DateOnly` or `TimeOnly` attribute that a format string or a PartiQL parameter wrote | The stored text is the culture text (`3/4/2025`, `2:30 PM`). A read of the item throws a `DynamoDbMappingException` with a `FormatException` inside, in 1.1.1 and in this release |
| [9](#9-a-list-of-datetime-that-declares-a-format) | A `List<DateTime>` property that declares a `Format` | The stored elements hold the full ISO text. A read of the item throws a `DynamoDbMappingException` |
| [10](#10-changes-that-need-another-action) | Constants in attribute arguments, stray attributes of nested-map updates, a `Format` with a backslash, tables with a changed key type, an explicit `DateTimeKind.Unspecified`, an empty dictionary or list | Described per change in the group |

Changelog entries: [#332](https://github.com/oproto/fluent-dynamodb/pull/332) (group 1), [#331](https://github.com/oproto/fluent-dynamodb/pull/331) and [#333](https://github.com/oproto/fluent-dynamodb/pull/333) (group 2), [#297](https://github.com/oproto/fluent-dynamodb/pull/297) (group 3), [#392](https://github.com/oproto/fluent-dynamodb/issues/392) (group 5), [#395](https://github.com/oproto/fluent-dynamodb/issues/395) (group 6), [#391](https://github.com/oproto/fluent-dynamodb/issues/391) (group 7), [#277](https://github.com/oproto/fluent-dynamodb/issues/277) and [#305](https://github.com/oproto/fluent-dynamodb/issues/305) (group 8), [#380](https://github.com/oproto/fluent-dynamodb/issues/380) (group 9), [#355](https://github.com/oproto/fluent-dynamodb/issues/355), [#354](https://github.com/oproto/fluent-dynamodb/issues/354), [#369](https://github.com/oproto/fluent-dynamodb/issues/369), [#382](https://github.com/oproto/fluent-dynamodb/issues/382), [#383](https://github.com/oproto/fluent-dynamodb/issues/383) and [#299](https://github.com/oproto/fluent-dynamodb/issues/299) (group 10).

## What Needs Nothing

- Plain attribute values: numbers in `N` attributes (DynamoDB only ever stored the invariant form there), and `DateTime`, `DateOnly`, `TimeOnly` and `DateTimeOffset` in `S` attributes that the mapper wrote. Their stored text did not change. A `DateOnly` or `TimeOnly` that a format string or a PartiQL parameter wrote is the exception (group 8).
- Encrypted `string`, `bool` and `Guid`, encrypted integers (except a negative one written under a culture whose negative sign is not the hyphen-minus, U+2212 in sv-SE and fi-FI, a direction mark in the Arabic cultures), and encrypted `decimal`, `double` and `float` written under en-US, en-GB or the invariant culture. The old text is the new text. An integer, `decimal`, `double` or `float` property that declares a `Format` is encrypted as the text of its `Format` from this release on, and it still reads the old invariant text through the fallback (`string`, `Guid`, `bool` and `byte[]` ignore a `Format`, and `char` and `TimeSpan` cannot declare one) ([Encrypted Values With a Format](#encrypted-values-with-a-format)).
- Encrypted `DateTime`, `DateTimeOffset`, `DateOnly` and `TimeOnly` that an update expression wrote. It already wrote the new text: the `"O"` text, or the text of the `Format` when the property declares one. A text of a `Format` that cannot be read back, such as hexadecimal with a letter, is the exception ([Encrypted Values With a Format](#encrypted-values-with-a-format)).
- Key text of `string`, `bool`, `Guid`, enums, `char`, `TimeSpan`, a non-negative integer, a `DateTime` in a `Separator` or prefixed key under en-US, de-DE, en-GB, fr-FR, sv-SE, ja-JP, tr-TR or he-IL, and every key component that has a format specifier (`{Day:yyyy-MM-dd}`).
- Projections. They read what the entity stores and write nothing.
- `decimal`, `double` and `float` list elements, and the latitude and longitude of a `GeoLocation` with `[StoreCoordinates]`, in `N` attributes, and the geohash, S2 token and H3 index text. Their stored text did not change. 1.1.1 wrote a `decimal` list element with the current culture, so a decimal-comma culture sent text such as `10,5`, which DynamoDB rejects, and nothing was stored. The coordinates and the geohash, S2 and H3 text were already invariant. The read side differed: 1.1.1 read a `decimal`, `double` or `float` with the current culture, so a decimal-comma culture read the stored `10.5` as `105`. Stored data is correct, and values that such a process wrote back after reading them are not. Compare those values with a source of truth: the stored text cannot show them.
- The removed `[BlobReference]` attribute. The generator never processed it, so its property was stored inline as a plain attribute and no reference to S3 exists. See Scenario 4 in [Advanced Types Migration](AdvancedTypesMigration.md) to move inline data into blob storage.
- `char` and `TimeSpan` properties. They are new in this release, so no older data exists.

## Before You Start

- Take an on-demand backup of each table, or check that point-in-time recovery is on.
- Run the jobs on a copy of a table first. Every job has a dry run that lists what it would change and writes nothing.
- Every attribute write is conditional on the old value, and a job skips an item that already holds the new text. A job that stops halfway can run again.
- Pause writes to a table while you move its table keys (group 2, first job). The move copies the item that the scan returned. The transaction checks that the new key is free and the old item still exists, but it does not check that the old item is unchanged, so an update that commits between the scan and the transaction is overwritten by the stale copy. If your items carry a version attribute, add it to the `ConditionExpression` of the `Delete` to make the move fail instead.
- The old text is read with the culture that wrote it. The one exception is the date and time text of a `Format` key that has a specifier on another placeholder: it was written with the invariant culture (group 2). The culture of a .NET process comes from the operating system locale, from `CultureInfo.DefaultThreadCurrentCulture`, or from request localization in a web app. A container or an AWS Lambda function usually runs with the invariant culture, and `CultureInfo.InvariantCulture` is then the culture to parse with.
- Never try several cultures on the same item. The text `01/02/2024` parses under en-US as 2 January and under en-GB as 1 February, and neither parse fails.

The examples use these entities. `Employee` has encrypted properties and a `locale` attribute that records the culture of the writing service. Your system may know the writing culture from a tenant setting, a region attribute or the date of a deployment instead. `Timesheet` has a sort key that holds the text of a `DateOnly`. `Shift` has a plain table key and a GSI partition key that holds the text of a `DateOnly`.

```csharp fixture=data-migration
[DynamoDbTable("employees")]
[Scannable]
public partial class Employee
{
    [PartitionKey(Prefix = "EMPLOYEE")]
    [DynamoDbAttribute("pk")]
    public string EmployeeId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("locale")]
    public string Locale { get; set; } = string.Empty;

    [DynamoDbAttribute("birth_date")]
    [Encrypted]
    public DateOnly BirthDate { get; set; }

    [DynamoDbAttribute("hired_at")]
    [Encrypted]
    public DateTime HiredAt { get; set; }

    [DynamoDbAttribute("salary")]
    [Encrypted]
    public decimal Salary { get; set; }

    [DynamoDbAttribute("bonus_points")]
    [Encrypted]
    public int BonusPoints { get; set; }

    [DynamoDbAttribute("is_manager")]
    [Encrypted]
    public bool IsManager { get; set; }
}

[DynamoDbTable("timesheets")]
[Scannable]
public partial class Timesheet
{
    [PartitionKey(Prefix = "EMPLOYEE")]
    [DynamoDbAttribute("pk")]
    public string EmployeeId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("WORKDAY#{WorkDate}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public DateOnly WorkDate { get; set; }

    [DynamoDbAttribute("hours")]
    public decimal Hours { get; set; }

    [DynamoDbAttribute("locale")]
    public string Locale { get; set; } = string.Empty;
}

[DynamoDbTable("shifts")]
[Scannable]
public partial class Shift
{
    [PartitionKey(Prefix = "EMPLOYEE")]
    [DynamoDbAttribute("pk")]
    public string EmployeeId { get; set; } = string.Empty;

    [SortKey(Prefix = "SHIFT")]
    [DynamoDbAttribute("sk")]
    public string ShiftId { get; set; } = string.Empty;

    // GSI partition key that holds the text of a DateOnly
    [GsiPartitionKey("day-index")]
    [DynamoDbAttribute("gsi1pk")]
    [Computed("DAY#{ShiftDay}")]
    public string DayKey { get; set; } = string.Empty;

    [Extracted("DayKey", 0)]
    public DateOnly ShiftDay { get; set; }

    [DynamoDbAttribute("locale")]
    public string Locale { get; set; } = string.Empty;
}
```

## The Console App

Put the setup and the jobs you need in one `Program.cs` of a console project. The project references the package of this release, the project that holds your entities (for the generated `Keys` classes) and the package of your encryptor. Run it once per environment. Change `dryRun` to `false` after you have read the dry-run output.

```csharp fixture=data-migration
using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Providers.Encryption;

var client = new AmazonDynamoDBClient();

// The IFieldEncryptor instance that the application passes to WithEncryption(...)
IFieldEncryptor encryptor = fieldEncryptor;

// The context id that the application sets before it reads and writes encrypted values, or null
DynamoDbOperationContext.EncryptionContextId = "tenant-1";
var context = new FieldEncryptionContext { ContextId = DynamoDbOperationContext.EncryptionContextId };
```

The snippets below continue from this setup: `client`, `encryptor` and `context`.

To see the symptoms before you migrate, read through the library. The scan throws on the first item that holds old encrypted text, and the lookup of the timesheet misses the old key. After the migration the same code reads every item.

```csharp fixture=data-migration
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Requests.Extensions;

var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
var employees = new EmployeesTable(client, "employees", options);
var timesheets = new TimesheetsTable(client, "timesheets");

try
{
    var all = await employees.Employees.Scan().ToListAsync();
    Console.WriteLine($"{all.Count} employees read");
}
catch (DynamoDbMappingException ex)
{
    // Names the property. The inner exception is a FormatException that names the property and the type, never the decrypted text.
    Console.WriteLine(ex.Message);
}

var day = await timesheets.Timesheets.GetAsync(Timesheet.Keys.Pk("E-US"), Timesheet.Keys.Sk(new DateOnly(2024, 12, 25)));
Console.WriteLine(day is null ? "timesheet not found" : $"{day.WorkDate}: {day.Hours} h");
```

## 1. Encrypted Values Written Under the Old Text Rules

Version 1.1.1 encrypted the text of a value in the current culture of the writing process. This release encrypts the invariant text, described in [The Text of an Encrypted Value](../core-features/encryption-guide.md#the-text-of-an-encrypted-value), or the text of the `Format` for a property that declares one ([Encrypted Values With a Format](#encrypted-values-with-a-format)).

**Who is affected.**

- Every encrypted `DateTime`, `DateTimeOffset` and `TimeOnly` that a `Put` wrote, under any culture, and every encrypted `DateOnly` except the one described below. The old text, such as `12/28/2024 2:30:45 PM`, is not the `"O"` text.
- Encrypted `decimal`, `double` and `float` written under a culture whose decimal separator is not the period: a comma (de-DE, fr-FR and others) or U+066B (the Arabic cultures). The old text is `65000,5`.
- Encrypted negative integers written under a culture with a non-ASCII minus sign (sv-SE writes U+2212).

A few old texts are the new text and read as before. A `DateOnly` written under a culture whose short date is `yyyy-MM-dd` (sv-SE, en-CA, lt-LT, fr-CA) is `1990-12-28`, which is the `"O"` form. The job skips such a value.

The list above is for a property without a `Format`. A property that declares a `Format` also reads an old text that matches its `Format`, for example a `DateOnly` with `Format = "dd.MM.yyyy"` that 1.1.1 wrote under de-DE as `04.03.2025`; [Encrypted Values With a Format](#encrypted-values-with-a-format) says what reads. The job below still works for such a property: the invariant text that it writes reads through the fallback.

Details of the old text:

- The old `DateTime` text has no fractional seconds and no kind. The migrated value is the clock time to the second, with kind `Unspecified`.
- The old `TimeOnly` text of a `Put` was `HH:mm` or `h:mm tt`, so its seconds were never stored. The migrated value ends in `:00` seconds.
- The time of day in an en-US text depends on the ICU data of the writing machine. Newer ICU versions put U+202F (a narrow no-break space) before `PM`, older ones put a plain space. The .NET parser accepts both.

**Detect.** Run the job below with `dryRun = true`. It lists the key and the attribute name of every encrypted attribute whose text is not the new text. It decrypts each value in memory to compare it and prints nothing of it. Keep it that way: the values are what the encryption protects, and the console output of a job often reaches a log service.

**Migrate.** For each attribute the job decrypts the `B` value, parses the old text with the culture that wrote it, encrypts the invariant text and writes it back with a condition on the old ciphertext. The `fieldName` is the C# property name, and `context` carries the same context id that the application used when it wrote the item.

| Property type | Parse the old text with | New text |
|---------------|-------------------------|----------|
| `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly` | `T.Parse(text, writer)` | `ToString("O", CultureInfo.InvariantCulture)` |
| `decimal`, `double`, `float` | `T.Parse(text, NumberStyles.Float, writer)` | `ToString(CultureInfo.InvariantCulture)` |
| `short`, `int`, `long` and the other integers | `T.Parse(text, NumberStyles.Integer, writer)` | `ToString(CultureInfo.InvariantCulture)` |

```csharp fixture=data-migration
using System.Globalization;
using System.Text;
using Amazon.DynamoDBv2.Model;

var dryRun = true;
var invariant = CultureInfo.InvariantCulture;

// attribute name -> (property name that the mapper passes to the encryptor,
//                    new text for an old text, or null when the stored text is already the new text)
var columns = new Dictionary<string, (string Property, Func<string, CultureInfo, string?> NewText)>
{
    ["birth_date"] = ("BirthDate", (text, writer) =>
        DateOnly.TryParseExact(text, "O", invariant, DateTimeStyles.None, out _)
            ? null : DateOnly.Parse(text, writer).ToString("O", invariant)),
    ["hired_at"] = ("HiredAt", (text, writer) =>
        DateTime.TryParseExact(text, "O", invariant, DateTimeStyles.RoundtripKind, out _)
            ? null : DateTime.Parse(text, writer).ToString("O", invariant)),
    ["salary"] = ("Salary", (text, writer) =>
        decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, invariant, out _)
            ? null : decimal.Parse(text, NumberStyles.Float, writer).ToString(invariant)),
    ["bonus_points"] = ("BonusPoints", (text, writer) =>
        int.TryParse(text, NumberStyles.Integer, invariant, out _)
            ? null : int.Parse(text, NumberStyles.Integer, writer).ToString(invariant)),
};

var request = new ScanRequest { TableName = "employees" };
ScanResponse page;
do
{
    page = await client.ScanAsync(request);
    foreach (var item in page.Items)
    {
        // The culture of the process that wrote the item
        var writer = CultureInfo.GetCultureInfo(item["locale"].S);

        foreach (var (attribute, (property, newText)) in columns)
        {
            if (!item.TryGetValue(attribute, out var stored) || stored.B is null)
                continue;

            var oldText = Encoding.UTF8.GetString(
                await encryptor.DecryptAsync(stored.B.ToArray(), property, context));
            var text = newText(oldText, writer);
            if (text is null)
                continue;

            Console.WriteLine($"{item["pk"].S} {attribute}: old text");
            if (dryRun)
                continue;

            var ciphertext = await encryptor.EncryptAsync(Encoding.UTF8.GetBytes(text), property, context);
            await client.UpdateItemAsync(new UpdateItemRequest
            {
                TableName = "employees",
                Key = new() { ["pk"] = item["pk"] },
                UpdateExpression = "SET #a = :new",
                ConditionExpression = "#a = :old",
                ExpressionAttributeNames = new() { ["#a"] = attribute },
                ExpressionAttributeValues = new()
                {
                    [":new"] = new AttributeValue { B = new MemoryStream(ciphertext) },
                    [":old"] = stored
                }
            });
        }
    }

    request.ExclusiveStartKey = page.LastEvaluatedKey;
} while (page.LastEvaluatedKey is { Count: > 0 });
```

A `ConditionalCheckFailedException` means the item changed since the scan. Run the job again.

## 2. Computed Key Text Written Under the Old Text Rules

The text of a component in a computed key (`Separator`, `Format` or a prefixed key) depended on the current culture, and for some types it lost data. This release writes one invariant text per type in `Put`, `Keys.Pk` and `Keys.Sk`, the typed `Get`, `Delete` and `Update` overloads, `Keys.Extract*Components` and the `[Extracted]` properties. The table in [Key Text of a Computed Key Component](../core-features/EntityDefinition.md#key-text-of-a-computed-key-component) lists the new text.

**Who is affected.** Only items whose key attribute (partition key, sort key, or a GSI key built from the computed text) holds an old text that differs from the new text.

| Component | Old key text | New key text |
|-----------|--------------|--------------|
| `DateTime` in a `Format` key without a specifier | The culture text, such as `12/25/2024 2:30:45 PM` (en-US) or `25.12.2024 14:30:45` (de-DE), and `12/25/2024 14:30:45` when another placeholder has a specifier. The item was never found by `Keys.*`. | `2024-12-25T14:30:45.123Z` |
| `DateTime` under th-TH, ar-SA, fa-IR or fi-FI | The calendar year of the culture (`2567`, `1446`, `1403`), or `.` as the time separator (fi-FI) | `2024-12-25T14:30:45.123Z` |
| `DateTimeOffset` | The clock time and a literal `Z`, with no offset, in a `Separator` or prefixed key (`2025-03-04T09:30:00.000Z`). The culture text with the offset and the whole seconds in a `Format` key. | The UTC instant, `2025-03-04T15:30:00.000Z` |
| `DateOnly` | `12/25/2024` (en-US), `25.12.2024` (de-DE), `25/12/2024` (en-GB) | `2024-12-25` |
| `TimeOnly` | `2:30 PM` (en-US), `14:30` (de-DE, en-GB) | `14:30:45.1234567` |
| `decimal`, `double`, `float` under a culture whose decimal separator is not the period | `1234,5` (comma) or `1234٫5` (U+066B, Arabic cultures) | `1234.5` |
| Negative `int` and `long` under a culture whose negative sign is not the hyphen-minus | `−12` with U+2212 (sv-SE, fi-FI, fa-IR and others) or a direction mark before the hyphen-minus (the Arabic cultures) | `-12` |

**Which culture wrote the text.** A `Separator` key, a prefixed key and a `Format` key with no specifier on any placeholder were written with the culture of the writing process. A `Format` key with a specifier on another placeholder (`D#{Day}#{Seq:D4}`) was written with the invariant culture, whatever the culture of the process: `MM/dd/yyyy` for a `DateOnly`, `HH:mm` for a `TimeOnly`, `MM/dd/yyyy HH:mm:ss` for a `DateTime` and `MM/dd/yyyy HH:mm:ss zzz` for a `DateTimeOffset`. Parse that text with `CultureInfo.InvariantCulture`. The text `03/04/2024` written by a de-DE process in such a key is 4 March, and `DateOnly.Parse("03/04/2024", de-DE)` reads 3 April without an error. A `decimal`, `double` and `float` in such a key were already invariant text and need nothing.

**Not recoverable exactly.**

- A `DateTimeOffset` key at an offset other than 0 in a `Separator` or prefixed key. The old text is the clock time with a literal `Z`, and the offset is not in it. This release reads that text without an error as the same clock time at offset 0, which is a different instant: `Keys.Extract*Components` and an `[Extracted]` property return it, and a `Get` with the original value misses the item. Nothing in the text tells an instant at offset 0 from a clock time at another offset. The instant can be rebuilt only if you know the offset that wrote the item, from another attribute or from how the application wrote it. A key written at offset 0 is the same text and needs nothing.
- A `DateTimeOffset` key in a `Format`. The old text kept the offset and the whole seconds, so the instant can be rebuilt, but a fraction of a second is lost and the rewritten key ends in `.000`.
- A `TimeOnly` key. The old text never held its seconds, so the rewritten key ends in `:00` seconds.
- A `DateTime` key. The old `Format` text has no milliseconds, so the rewritten key ends in `.000`.

A `DateTimeOffset` key now sorts by instant, where it sorted by clock text.

**Detect.** A lookup with `Keys.Sk(...)` returns `null` for an item that holds old key text, and `Keys.Extract*Components` throws a `FormatException` for old text, except for a `DateTimeOffset` in a `Separator` or prefixed key. Its old text looks like the new text of an instant at offset 0, so the check cannot find it. List those items from what you know about the offsets that wrote them: if the application always wrote UTC values, nothing is affected. Run the job below with `dryRun = true` to list every item whose sort key is not the new text.

**Migrate.** Two cases differ, because the identity of an item is its table key (`pk` and `sk`), and a GSI key is only an attribute.

- **The table key holds old text.** The job below builds the new key with the generated `Keys.Sk`, writes the item under it and deletes the old item, both in one transaction. Pause writes to the table first (see [Before You Start](#before-you-start)). The new item is a copy of the raw item, so no attribute is lost. If a GSI key attribute of the same item holds old text, set it in the copy as well, from `Keys.*` or from the same parsed value. A transaction takes up to 100 items, so one item per transaction is well within the limit.
- **Only a GSI key holds old text.** The table key stays, so there is nothing to move. Update the attribute in place, with a condition on its old value (the second job, below).

```csharp fixture=data-migration
using System.Globalization;
using Amazon.DynamoDBv2.Model;

var dryRun = true;
const string prefix = "WORKDAY#";

var request = new ScanRequest
{
    TableName = "timesheets",
    FilterExpression = "begins_with(sk, :prefix)",
    ExpressionAttributeValues = new() { [":prefix"] = new AttributeValue { S = prefix } }
};
ScanResponse page;
do
{
    page = await client.ScanAsync(request);
    foreach (var item in page.Items)
    {
        var oldText = item["sk"].S[prefix.Length..];
        if (DateOnly.TryParseExact(oldText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            continue;   // already the new text

        // The culture of the process that wrote the item. Use CultureInfo.InvariantCulture instead
        // for a Format key that has a specifier on another placeholder.
        var writer = CultureInfo.GetCultureInfo(item["locale"].S);
        var newSk = Timesheet.Keys.Sk(DateOnly.Parse(oldText, writer));

        Console.WriteLine($"{item["pk"].S} {item["sk"].S} -> {newSk}");
        if (dryRun)
            continue;

        // The copy is the item as the scan read it: no other writer may update the table during the move
        var moved = new Dictionary<string, AttributeValue>(item) { ["sk"] = new AttributeValue { S = newSk } };
        await client.TransactWriteItemsAsync(new TransactWriteItemsRequest
        {
            TransactItems = new List<TransactWriteItem>
            {
                new() { Put = new Put { TableName = "timesheets", Item = moved, ConditionExpression = "attribute_not_exists(pk)" } },
                new() { Delete = new Delete { TableName = "timesheets", Key = new() { ["pk"] = item["pk"], ["sk"] = item["sk"] }, ConditionExpression = "attribute_exists(pk)" } }
            }
        });
    }

    request.ExclusiveStartKey = page.LastEvaluatedKey;
} while (page.LastEvaluatedKey is { Count: > 0 });
```

Old text in a partition key is migrated the same way: build the new `pk` with `Keys.Pk(...)`.

A `DateTimeOffset` takes one more step. Parse the clock time of the old text, apply the offset that you know, and give the instant to `Keys.Sk(...)` or `Keys.Pk(...)`, which write it as UTC:

```csharp fixture=data-migration
using System.Globalization;

// The old text of a Separator or prefixed key, and the offset of the site that wrote it
var oldText = "2025-03-04T09:30:00.000Z";
var offset = TimeSpan.FromHours(-6);

var clock = DateTime.ParseExact(oldText, "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture, DateTimeStyles.None);
var instant = new DateTimeOffset(clock, offset);
Console.WriteLine(instant.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));   // 2025-03-04T15:30:00.000Z
```

The second job updates a GSI key in place. The scan finds the items whose `gsi1pk` holds old text, and the condition on the old value makes a write that lost a race fail instead of overwriting a newer value.

```csharp fixture=data-migration
using System.Globalization;
using Amazon.DynamoDBv2.Model;

var dryRun = true;
const string prefix = "DAY#";

var request = new ScanRequest
{
    TableName = "shifts",
    FilterExpression = "begins_with(gsi1pk, :prefix)",
    ExpressionAttributeValues = new() { [":prefix"] = new AttributeValue { S = prefix } }
};
ScanResponse page;
do
{
    page = await client.ScanAsync(request);
    foreach (var item in page.Items)
    {
        var oldText = item["gsi1pk"].S[prefix.Length..];
        if (DateOnly.TryParseExact(oldText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            continue;   // already the new text

        // The culture of the process that wrote the item
        var writer = CultureInfo.GetCultureInfo(item["locale"].S);
        var newKey = Shift.Keys.day_index.Pk(DateOnly.Parse(oldText, writer));

        Console.WriteLine($"{item["pk"].S} {item["sk"].S}: gsi1pk needs migration");
        if (dryRun)
            continue;

        await client.UpdateItemAsync(new UpdateItemRequest
        {
            TableName = "shifts",
            Key = new() { ["pk"] = item["pk"], ["sk"] = item["sk"] },
            UpdateExpression = "SET gsi1pk = :new",
            ConditionExpression = "gsi1pk = :old",
            ExpressionAttributeValues = new()
            {
                [":new"] = new AttributeValue { S = newKey },
                [":old"] = item["gsi1pk"]
            }
        });
    }

    request.ExclusiveStartKey = page.LastEvaluatedKey;
} while (page.LastEvaluatedKey is { Count: > 0 });
```

## 3. Encrypted Numbers and Booleans Written by an Update

In 1.1.1 a lambda `Update(...).Set(...)` that assigned an `int`, `long`, `decimal`, `double`, `bool` (or another numeric type) to an `[Encrypted]` property sent the value as plaintext `N` or `BOOL`. It replaced the ciphertext `B` that a `Put` writes, so the next read of the item returned the default value of the property (`0`, `false`, `null`) with no error. This release encrypts the value in the update. A `TimeSpan` property exists only from this release, so 1.1.1 data has none.

**Who is affected.** Items on which an update of an encrypted number or `bool` property ran under 1.1.1. A later `Put` of the whole item that carried the correct value wrote `B` again, and such an item is fine. A `Put` of an entity that was first read from the plaintext item is not: the read returns the default value of the property, and that `Put` encrypts the default, so the original value is lost and the item no longer shows up in the detection scan below. The plaintext was stored unencrypted in DynamoDB, so rewriting the attribute also removes it from the table, though not from backups or streams.

**Detect.** Scan with a filter for an encrypted attribute that exists and is not binary. The job below prints the key, the attribute name and the stored type of each match in the dry run, not the value.

**Migrate.** The new text of a number is its invariant text, and of a `bool` it is `True` or `False`. A `decimal` is formatted without an exponent, because DynamoDB can return a small number as `1E-7`. A number whose property declares a `Format` is written as the text of its `Format` from this release on; the invariant text that this job writes still reads through the fallback ([Encrypted Values With a Format](#encrypted-values-with-a-format)).

```csharp fixture=data-migration
using System.Globalization;
using System.Text;
using Amazon.DynamoDBv2.Model;

var dryRun = true;

// attribute name -> (property name that the mapper passes to the encryptor, text of the stored value)
var columns = new Dictionary<string, (string Property, Func<AttributeValue, string> Text)>
{
    ["salary"] = ("Salary", v => decimal.Parse(v.N, NumberStyles.Float, CultureInfo.InvariantCulture)
        .ToString(CultureInfo.InvariantCulture)),
    ["bonus_points"] = ("BonusPoints", v => v.N),
    ["is_manager"] = ("IsManager", v => v.BOOL!.Value.ToString()),
};

var request = new ScanRequest
{
    TableName = "employees",
    // An encrypted attribute that is present and not binary
    FilterExpression = string.Join(" OR ", columns.Keys.Select(a => $"(attribute_exists(#{a}) AND NOT attribute_type(#{a}, :binary))")),
    ExpressionAttributeNames = columns.Keys.ToDictionary(a => $"#{a}", a => a),
    ExpressionAttributeValues = new() { [":binary"] = new AttributeValue { S = "B" } }
};
ScanResponse page;
do
{
    page = await client.ScanAsync(request);
    foreach (var item in page.Items)
    {
        foreach (var (attribute, (property, textOf)) in columns)
        {
            if (!item.TryGetValue(attribute, out var stored) || stored.B is not null)
                continue;

            var text = textOf(stored);
            Console.WriteLine($"{item["pk"].S} {attribute}: stored as {(stored.IsBOOLSet ? "BOOL" : "N")}");
            if (dryRun)
                continue;

            var ciphertext = await encryptor.EncryptAsync(Encoding.UTF8.GetBytes(text), property, context);
            await client.UpdateItemAsync(new UpdateItemRequest
            {
                TableName = "employees",
                Key = new() { ["pk"] = item["pk"] },
                UpdateExpression = "SET #a = :new",
                ConditionExpression = "#a = :old",
                ExpressionAttributeNames = new() { ["#a"] = attribute },
                ExpressionAttributeValues = new()
                {
                    [":new"] = new AttributeValue { B = new MemoryStream(ciphertext) },
                    [":old"] = stored
                }
            });
        }
    }

    request.ExclusiveStartKey = page.LastEvaluatedKey;
} while (page.LastEvaluatedKey is { Count: > 0 });
```

## Encrypted Values With a Format
An `[Encrypted]` property that declares a `Format` is encrypted as the text of the `Format` on every path ([#425](https://github.com/oproto/fluent-dynamodb/issues/425)). In 1.1.1 and in earlier 1.2 builds a `Put` ignored the `Format` (earlier 1.2 builds encrypted the invariant text, 1.1.1 the text of the current culture for a date, a time and a number, [group 1](#1-encrypted-values-written-under-the-old-text-rules)), while `Update(...).Set(...)` applied it and encrypted the text of the `Format` (`20250304`, `1,234,567`, `14:30`). The two paths disagreed, and the reader, which parsed only the invariant text, could not read what an update wrote. This release applies the `Format` in both, as it does for a property that is not encrypted (one difference for a `DateTime` that declares a `DateTimeKind`: a `Put` converts the value to the declared kind first and an update applies the `Format` to the value as it is, so pass a value that has the declared kind), so anyone who holds the key sees the text you chose. The reader parses the text of the `Format` first and falls back to the invariant text of earlier 1.2 builds. The rule and the types are in [A `Format` on an Encrypted Property](../core-features/encryption-guide.md#a-format-on-an-encrypted-property). A property without a `Format`, and a `string`, `Guid`, `bool`, `byte[]` or an enum with a `Format` other than `D`, `G` or `F`, keep the text that they had.
**What reads after the upgrade.**
| Item written by | Reads in this release |
|-----------------|-----------------------|
| `Put` of an earlier 1.2 build (the invariant text) | Yes, through the fallback. One case reads another value: a `Format` with the field order of the ISO text (below). |
| `Put` of 1.1.1 (a text that does not depend on the culture: a `string`, `Guid`, `bool`, enum, `byte[]`, a non-negative integer) | Yes, as before. |
| `Put` of 1.1.1 (a text that depends on the culture of the writing process: the cases that group 1 lists) | Only when the text happens to match the declared `Format` or the invariant form. Otherwise it fails as before and needs [group 1](#1-encrypted-values-written-under-the-old-text-rules): the fallback does not guess a culture. The measured 1.1.1 `DateTime` sample fails 75 of 75 reads. |
| `Update(...).Set(...)` of 1.1.1 or 1.2 (the text of the `Format`) | Yes when the text matches the declared `Format`: 16 of the 17 formats that the tests cover. 13 read the value of the `Format`, and 3 read the rounded number that the update stored (`F2`, `E3`, `F1`). The 1.2 reader threw a `DynamoDbMappingException` for 11 of the 17 and read the other 6. |
| `Put` or update of this release | Yes. |
| Text of a `Format` that you changed later | Only when the text matches the new `Format` or the invariant form. |
**What still does not read, and what changes without an error.**
- **Hexadecimal.** `Format = "X"` cannot be read back, as on a property that is not encrypted: `FF` fails with the sanitized `FormatException`, and a text of digits only (`1000` for 4096) reads as the decimal number 1000. Take the `Format` off such a property, and rewrite the items that an older update wrote.
- **A `Format` with the field order of the ISO text** (`yyyy-dd-MM` for a `DateOnly`) reads an old text (`2025-03-04`) under the `Format`, as the 3rd of April. The two texts cannot be told apart. Rewrite the items before you deploy the `Format`, with the job below.
- **A text of group 1 that has exactly the declared `Format`.** A `DateOnly` with `Format = "dd.MM.yyyy"` that 1.1.1 wrote under de-DE (`04.03.2025`) now reads as the 4th of March. A text with another shape still throws. No culture is guessed.
- **A rounded number stays rounded.** `F2` stored `12345.68` for `12345.6789`, and no rewrite brings the digits back. They come only from your source of truth.
- A text that matches neither the `Format` nor the invariant form fails with a `DynamoDbMappingException` whose inner `FormatException` names the property and the type and holds neither text, as before.
**A node of 1.1.1 or 1.2 that reads an item of this release.** The readers of 1.1.1 and 1.2 parse only the invariant text of a property, so an item that a node of this release wrote for a property with a `Format` can fail on an older node. Measured with the audit harness: a node of 1.1.1 reads the items that a node of this release wrote with `Put`, in 5 reader cultures (en-US, de-DE, fr-FR, sv-SE, ar-SA), 3 time zones and 5 writer cultures, 75 reads per row. The 1.1.1 reader parses the stored text with the culture of the reading process.
| Property and `Format` | Text this release encrypts | A node of 1.1.1 reads |
|-----------------------|----------------------------|-----------------------|
| `DateTime` `yyyy-MM-dd`, with a declared `Utc` kind or without one | `2025-03-04` | The date as `2025-03-04 00:00` with kind `Unspecified` in en-US, de-DE, fr-FR and sv-SE (60 of 75), a `FormatException` in ar-SA (15 of 75). The kind is the one that 1.1.1 gives every encrypted `DateTime`. |
| `DateOnly` `dd.MM.yyyy` | `04.03.2025` | The right date in de-DE and fr-FR (30 of 75). **The 3rd of April, with no error,** in en-US and sv-SE (30 of 75). A `FormatException` in ar-SA (15 of 75). |
| `DateOnly` `yyyyMMdd` | `20250304` | A `FormatException` in every culture (75 of 75). |
| `int` `N0` | `1,234,567` | A `FormatException` (75 of 75). |
| `int` `D5` | `00042` | 42 (75 of 75). |
| `Guid` `N` | the hyphenated `Guid` (the `Format` is ignored) | The right `Guid` (75 of 75). |
A 1.2 build from before this release parses the invariant text only (group 1), so for the formats that the tests cover it reads 6 of the 17 texts of a `Format` and throws for 11. A custom `Format` on an encrypted date or time therefore needs every reader upgraded first: a 1.2 build from before this release throws, and 1.1.1 can read another date without an error (the `dd.MM.yyyy` row).
**Deploy order.** Upgrade every node that reads the table before a node that writes an encrypted property with a custom `Format` is in service, or leave the `Format` off the property in the first deploy and add it in a second one. The reader of this release reads both texts, so the second deploy needs no rewrite.
**Migrate.** Most applications need nothing. The job below is for the one case that cannot read an old text correctly: a `Format` with the field order of the ISO text, such as `Format = "yyyy-dd-MM"` on a `DateOnly`. It rewrites each item from the invariant text to the text of the `Format`, so run it once, before the `Format` is deployed, on a table where every item still holds the invariant text (the two texts of this `Format` cannot be told apart, so a second run would rewrite a text that is already new). It decrypts each value, parses the invariant text, encrypts the text of the `Format` and writes it back with a condition on the old ciphertext, like the job of group 1. Parse the invariant text of the type of the property, `DateOnly.ParseExact(text, "O", ...)`, `DateTime.ParseExact(text, "O", ..., RoundtripKind)`, `ToString("O")` for `DateTimeOffset` and `TimeOnly`, a number with `NumberStyles.Integer` or `NumberStyles.Float`, and write `ToString(format, invariant)`.
```csharp fixture=data-migration
using System.Globalization;
using System.Text;
using Amazon.DynamoDBv2.Model;
var dryRun = true;
var invariant = CultureInfo.InvariantCulture;
const string attribute = "start_date";   // [Encrypted] DateOnly StartDate with Format = "yyyy-dd-MM"
var request = new ScanRequest { TableName = "employees" };
ScanResponse page;
do
{
    page = await client.ScanAsync(request);
    foreach (var item in page.Items)
    {
        if (!item.TryGetValue(attribute, out var stored) || stored.B is null)
            continue;
        var oldText = Encoding.UTF8.GetString(
            await encryptor.DecryptAsync(stored.B.ToArray(), "StartDate", context));
        if (!DateOnly.TryParseExact(oldText, "O", invariant, DateTimeStyles.None, out var date))
            continue;   // not the invariant text
        Console.WriteLine($"{item["pk"].S} {attribute}: invariant text");
        if (dryRun)
            continue;
        var ciphertext = await encryptor.EncryptAsync(Encoding.UTF8.GetBytes(date.ToString("yyyy-dd-MM", invariant)), "StartDate", context);
        await client.UpdateItemAsync(new UpdateItemRequest
        {
            TableName = "employees",
            Key = new() { ["pk"] = item["pk"] },
            UpdateExpression = "SET #a = :new",
            ConditionExpression = "#a = :old",
            ExpressionAttributeNames = new() { ["#a"] = attribute },
            ExpressionAttributeValues = new()
            {
                [":new"] = new AttributeValue { B = new MemoryStream(ciphertext) },
                [":old"] = stored
            }
        });
    }
    request.ExclusiveStartKey = page.LastEvaluatedKey;
} while (page.LastEvaluatedKey is { Count: > 0 });
```
## 4. A Dictionary Property That an Update Assigned

In 1.1.1 an update that assigned a whole dictionary property (`Set(x => new OrderUpdateModel { Labels = labels })`, for a `Dictionary<string, string>` or a `Dictionary<string, object>`, the dictionary types that 1.1.1 supports) stored the attribute as an `L` with one string per entry, `[key, value]`, where the value text was `value.ToString()` in the culture of the writing process. A `Put` stores the same property as an `M`, and the mapper reads a dictionary property from an `M` only, so such an item reads back with an empty dictionary and no error. This release stores an `M` with the values converted as a `Put` converts them, and an update that assigns the dictionary again replaces the old `L`.

**Who is affected.** Items on which an update assigned a dictionary property under 1.1.1. An update of one entry through a nested map path and a `Put` of the whole item are not affected. Nothing was readable from these attributes, so no reader depended on them.

**Detect.** Scan with a filter for the dictionary attribute with the DynamoDB type `L`. The job below prints the key and the attribute name in the dry run.

**Migrate.** Rewrite the attribute from your source of truth when you have one: assign the dictionary again with an update, and this release writes the `M`. Without one, the job below rebuilds the map from the old strings of a `Dictionary<string, string>`, whose value text does not depend on the culture. A `Dictionary<string, object>` holds values of any type and its text depends on the culture, so rebuild it from your source of truth. It splits `[key, value]` at the one `", "` of the text, so an item whose key or value contains `", "` is listed and left for you. Never try several cultures on the same item (see [Before You Start](#before-you-start)).

```csharp fixture=data-migration
using Amazon.DynamoDBv2.Model;

var dryRun = true;

// attribute name -> the AttributeValue of one value of the new map, or null when the text cannot be converted without a guess
var maps = new Dictionary<string, Func<string, AttributeValue?>>
{
    ["labels"] = text => new AttributeValue { S = text },
};

var request = new ScanRequest
{
    TableName = "orders",
    // A dictionary attribute that is present and is a list
    FilterExpression = string.Join(" OR ", maps.Keys.Select(a => $"attribute_type(#{a}, :list)")),
    ExpressionAttributeNames = maps.Keys.ToDictionary(a => $"#{a}", a => a),
    ExpressionAttributeValues = new() { [":list"] = new AttributeValue { S = "L" } }
};
ScanResponse page;
do
{
    page = await client.ScanAsync(request);
    foreach (var item in page.Items)
    {
        foreach (var (attribute, convert) in maps)
        {
            if (!item.TryGetValue(attribute, out var stored) || !stored.IsLSet)
                continue;

            Dictionary<string, AttributeValue>? rebuilt = new();
            foreach (var entry in stored.L)
            {
                var text = entry.S ?? string.Empty;
                var inner = text.StartsWith('[') && text.EndsWith(']') ? text[1..^1] : string.Empty;
                var split = inner.IndexOf(", ", StringComparison.Ordinal);
                var converted = split > 0 && inner.IndexOf(", ", split + 1, StringComparison.Ordinal) < 0
                    ? convert(inner[(split + 2)..])
                    : null;
                if (converted is null || !rebuilt.TryAdd(inner[..split], converted))
                {
                    rebuilt = null;
                    break;
                }
            }

            Console.WriteLine($"{item["pk"].S} {attribute}: {(rebuilt is null ? "needs your source of truth" : "can be rebuilt")}");
            if (dryRun || rebuilt is null)
                continue;

            await client.UpdateItemAsync(new UpdateItemRequest
            {
                TableName = "orders",
                Key = new() { ["pk"] = item["pk"] },
                UpdateExpression = "SET #a = :new",
                ConditionExpression = "#a = :old",
                ExpressionAttributeNames = new() { ["#a"] = attribute },
                ExpressionAttributeValues = new()
                {
                    [":new"] = new AttributeValue { M = rebuilt },
                    [":old"] = stored
                }
            });
        }
    }

    request.ExclusiveStartKey = page.LastEvaluatedKey;
} while (page.LastEvaluatedKey is { Count: > 0 });
```

## 5. An Encrypted Member of a Nested Map That an Update Assigned

A `[DynamoDbMap]` type with an `[Encrypted]` member is not supported: the generated mapper of the nested type has only the async form, and the parent entity calls the sync form, so a `Put` and a read of the entity fail with a `DynamoDbMappingException`. In 1.1.1 an update that assigned such a member through a nested path (`Set(x => new CustomerUpdateModel { Profile = new ProfileUpdateModel { TaxId = taxId } })`) sent the value without encryption and stored it in clear text as an `S` attribute inside the map. This release throws `UnsupportedExpressionException` for that assignment and writes nothing.

**Who is affected.** Applications that ran such an update under 1.1.1. The clear text is stored in DynamoDB, in backups and in streams, and a read of the entity through the mapper throws, so the application may have noticed only through its update path. A `Put` of the whole entity was never able to write the member, and an update that assigned `null`, `Remove()` or `NoUpdate()` stored no value.

**Detect.** Scan with a filter for the nested path with the DynamoDB type `S`. The job below prints the key and the path in the dry run, not the value.

**Migrate.** Move the sensitive value to a top-level `[Encrypted]` property of the entity, read each affected item, set the property and write the entity with `Put`. The mapper of `Put` encrypts the value, with the field name, the context id, the text conversion and the failure handling that every other write of the entity uses, so the job never builds ciphertext itself. First change the entity shape: the nested type no longer declares the member, and the entity declares the same attribute name as a top-level `[Encrypted]` property.

```csharp fixture=data-migration
[DynamoDbEntity]
public partial class CustomerProfile
{
    [DynamoDbAttribute("display_name")]
    public string DisplayName { get; set; } = string.Empty;
    // The member "tax_id" that had [Encrypted] is no longer declared here. The Put below does not write it, so the clear text is gone from the item.
}
[DynamoDbTable("customers")]
[Scannable]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    [DynamoDbMap]
    [DynamoDbAttribute("profile")]
    public CustomerProfile Profile { get; set; } = new();
    // The sensitive value now lives here, stored as ciphertext
    [Encrypted]
    [DynamoDbAttribute("tax_id")]
    public string TaxId { get; set; } = string.Empty;
}
```

The job scans for the clear text with a raw request (the old shape cannot be read through the mapper), maps each raw item to the new entity (the unknown nested member is ignored), copies the clear text into `TaxId`, and writes the entity. The `Put` is conditional on the nested clear text being unchanged, so an item that another writer changed in the meantime is skipped and found again by the next run. The job prints the key and the path, never the value.

```csharp fixture=data-migration
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Requests.Extensions;
var dryRun = true;
var customers = new CustomersTable(client, "customers", new FluentDynamoDbOptions().WithEncryption(encryptor));
var request = new ScanRequest
{
    TableName = "customers",
    // The nested member that is present and is a string (a clear text value; ciphertext is binary)
    FilterExpression = "attribute_type(#map.#member, :string)",
    ExpressionAttributeNames = new() { ["#map"] = "profile", ["#member"] = "tax_id" },
    ExpressionAttributeValues = new() { [":string"] = new AttributeValue { S = "S" } }
};
ScanResponse page;
do
{
    page = await client.ScanAsync(request);
    foreach (var item in page.Items)
    {
        Console.WriteLine($"{item["pk"].S} profile.tax_id: stored as S");
        if (dryRun)
            continue;
        var clearText = item["profile"].M["tax_id"].S;
        var customer = await Customer.FromDynamoDbAsync<Customer>(item, null, encryptor, customers.GetOptions());
        customer.TaxId = clearText;
        await customers.Customers.Put(customer)
            .Where("#map.#member = :old")
            .WithAttribute("#map", "profile")
            .WithAttribute("#member", "tax_id")
            .WithValue(":old", clearText)
            .PutAsync();
    }
    request.ExclusiveStartKey = page.LastEvaluatedKey;
} while (page.LastEvaluatedKey is { Count: > 0 });
```

`Put` replaces the whole item. An attribute that the entity does not map is lost, so add every attribute that the item holds to the entity first, or copy it from the raw item before the `Put`. Rotate the secret if the clear text reached places that you cannot clean, such as old backups and stream consumers.
## 6. Blob Content of a Number Written Without a JSON Serializer
Without a JSON serializer in the options, the upload of a `BlobData<T>` value that is not `byte[]` or a `Stream` writes the text of the value as the content of the S3 object. For a number, 1.1.1 wrote that text with the current culture of the writing process. This release writes it with the invariant culture. DynamoDB itself holds only the reference key, so no item is affected.

The text that differs depends on the type of `T` and on the culture of the writing process (the counts are the specific cultures of .NET 8 with ICU, 719 in all):

| Type of `T` | The old text differs from the new text |
|-------------|----------------------------------------|
| `byte`, `ushort`, `uint`, `ulong`, `nuint`, `UInt128` | Never |
| `sbyte`, `short`, `int`, `long`, `nint`, `Int128`, `BigInteger` | For a negative number, in the 70 cultures whose negative sign is not the hyphen-minus: U+2212 in 22 (sv-SE, fi-FI, nb-NO, lt-LT, et-EE, hr-HR, sl-SI and others), a direction mark with the hyphen-minus in 46 (Arabic cultures, he-IL, ps-AF and others), a direction mark before U+2212 in fa-IR and fa-AF |
| `decimal` | The decimal separator is a comma in 303 cultures (de-DE, fr-FR, ru-RU, es-ES, pt-BR, tr-TR and others) and U+066B in 35 (Arabic cultures), and the negative sign as above |
| `float`, `double`, `Half` | The decimal separator and the negative sign as above, and the sign of a negative exponent (`1E−20` in sv-SE and fa-IR). **Special values:** positive infinity is `∞` and negative infinity is `-∞` (or `−∞`) in nearly every culture, **en-US and en-GB included** (a few cultures write `INF` or a word), where the new text is `Infinity` and `-Infinity`. NaN is `NaN` in most cultures and localized in 79 (ru-RU `не число`, fa-IR `ناعدد`, ar-SA `ليس رقمًا`, fi-FI `epäluku` and others), where the new text is `NaN` |
| `Complex` | Both parts as `double`. The text is `<real; imaginary>` (`<1,5; 2,25>` in de-DE, `<∞; NaN>` for an infinite real part in en-US and most other cultures) |

A finite number that a process in en-US, en-GB or the invariant culture wrote has the same text as before. A `BlobData<T>` of another type (a `DateTime`, an enum) is unchanged.

**Who is affected:** an application that stores one of those types, did not configure a JSON serializer, and either wrote positive or negative infinity of a `float`, `double`, `Half` or `Complex` in nearly any culture, or wrote any of the other differing values in one of those cultures.

**Detect:** read the object of each such property (its key is the reference key in the item) as UTF-8 text. The new text of a finite number is an optional hyphen-minus, ASCII digits, an optional `.` and fraction, and an optional exponent `E+20` or `E-20`; the special values are `Infinity`, `-Infinity` and `NaN`. An object whose text does not have that form was written under the old rules. Do not look for a comma or U+2212 only: U+066B, direction marks, `∞` and a localized NaN are old text too.

**Migrate:** parse the old text as the numeric type of the property with the culture of the writing process, then write the invariant text back to the same key with the same content type. The functions that follow take the type as `T`, so a `double.MaxValue`, a large `Int128` or a `BigInteger` is not forced through `decimal`, and infinity and NaN parse in the writing culture. Do not parse with several cultures: `1.234` is 1234 in de-DE and 1.234 in en-US, and a text that already has the new form is skipped by the first line, so a job that runs twice changes nothing.

```csharp
using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

// null: the text is already in the new form. Otherwise the text to write back.
// T is the type of the BlobData<T> property: double, float, Half, decimal, int, long, Int128, BigInteger, ...
static string? NewText<T>(string text, CultureInfo writingCulture) where T : IParsable<T>, IFormattable
{
    if (IsInvariantNumber(text)) return null;
    return T.Parse(text, writingCulture).ToString(null, CultureInfo.InvariantCulture);
}

// A Complex is the text <real; imaginary> with each part written as a double
static string? NewComplexText(string text, CultureInfo writingCulture)
{
    var parts = text.Trim('<', '>').Split("; ");
    if (parts.All(IsInvariantNumber)) return null;
    var value = new Complex(double.Parse(parts[0], writingCulture), double.Parse(parts[1], writingCulture));
    return value.ToString(null, CultureInfo.InvariantCulture);
}

static bool IsInvariantNumber(string text) =>
    Regex.IsMatch(text, @"^(-?[0-9]+(\.[0-9]+)?(E[+-][0-9]+)?|-?Infinity|NaN)$");

var fromGermany = NewText<double>("-1234,5", new CultureInfo("de-DE"));      // "-1234.5"
var fromSweden = NewText<int>("\u22125", new CultureInfo("sv-SE"));          // "-5"
var infinity = NewText<double>("\u221E", new CultureInfo("en-US"));          // "Infinity"
var alreadyNew = NewText<double>("-1234.5", new CultureInfo("de-DE"));       // null: skip the object
```

**What loads afterwards:** the generated reader of a `BlobData<T>` of a number reads the object as JSON and throws `InvalidOperationException` when the options have no JSON serializer, so an object that was written without one loads through the library only after you configure a serializer. The rewrite makes the text valid for it in these cases:
- A finite number is a valid JSON number after the rewrite and was not before (`1234,5`, a U+2212 minus). Whether the serializer reads the type (for example `BigInteger` with System.Text.Json) is a serializer property that the rewrite does not change.
- `Infinity`, `-Infinity` and `NaN` are not JSON. Newtonsoft.Json reads them as a `double`, System.Text.Json does not. The old text `∞` is read by neither. If you use System.Text.Json, write a different representation of a special value, because the invariant text is still not loadable.
- A `Complex` is not loadable in either form: neither the old nor the new `<real; imaginary>` is JSON. To load it through the generated reader, replace the content with the JSON that your configured serializer writes for the value and keep the content type `application/json`. Check the round trip first: Newtonsoft.Json reads back what it writes for a `Complex`, System.Text.Json writes `{"Real":1.5,"Imaginary":2.25,...}` and reads it back as `0 + 0i`.

A property with a JSON serializer is not affected, because the serializer writes JSON numbers in every culture.

## 7. A TimeToLive Attribute That an Update Wrote as Text

The generated mapper writes a `[TimeToLive]` property as the Unix seconds of the UTC instant in an `N` attribute, and DynamoDB expires an item only when that attribute is a number. In 1.1.1 a lambda update value of the property (`Update(...).Set(x => new SessionUpdateModel { ExpiresAt = value })`, and `x.ExpiresAt.IfNotExists(value)`) was written as ISO text in an `S` attribute, so the update replaced the number with text that the TTL sweeper ignores. A lambda condition or filter on the property sent text as well, and never matched the stored number. This release writes the number in all of these places.

**Who is affected.** An application that updated the `[TimeToLive]` property of an item through a lambda `Set` or `IfNotExists` under 1.1.1. A `Put` always wrote the number, so an item that only a `Put` wrote is correct. The item is not deleted when its time passes, because DynamoDB ignores the text, so the items stay and cost storage.

**Detect.** Scan with a filter for the TTL attribute with the DynamoDB type `S`. The dry run prints the key, never the value.

**Migrate.** Parse the text and write the Unix seconds back. The text is `value.ToString("o")` of the value that the update assigned, so it is `2025-03-04T09:30:00.1230000Z` for a UTC value, has an offset such as `-06:00` for a local value, and has no designator for a value of kind `Unspecified` (the clock of the writing machine, which the job cannot know: pass its offset instead of UTC). If the property also declared a `Format`, 1.1.1 applied it to the text, so parse with that format. The update is conditional on the old text, so an item that another writer changed meanwhile is skipped and found by the next run.

```csharp fixture=data-migration
using System.Globalization;
using Amazon.DynamoDBv2.Model;
var dryRun = true;
var scan = new ScanRequest
{
    TableName = "sessions",
    FilterExpression = "attribute_type(#ttl, :string)",
    ExpressionAttributeNames = new() { ["#ttl"] = "ttl" },
    ExpressionAttributeValues = new() { [":string"] = new AttributeValue { S = "S" } }
};
ScanResponse page;
do
{
    page = await client.ScanAsync(scan);
    foreach (var item in page.Items)
    {
        var text = item["ttl"].S;
        Console.WriteLine($"{item["pk"].S} ttl: stored as S");
        if (dryRun)
            continue;
        // A text without an offset is read as UTC; use ParseExact with the declared Format if the property had one
        var seconds = DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal).ToUnixTimeSeconds();
        await client.UpdateItemAsync(new UpdateItemRequest
        {
            TableName = "sessions",
            // The partition key of the table; add the sort key if it has one
            Key = new() { ["pk"] = item["pk"] },
            UpdateExpression = "SET #ttl = :seconds",
            ConditionExpression = "#ttl = :old",
            ExpressionAttributeNames = new() { ["#ttl"] = "ttl" },
            ExpressionAttributeValues = new()
            {
                [":seconds"] = new AttributeValue { N = seconds.ToString(CultureInfo.InvariantCulture) },
                [":old"] = new AttributeValue { S = text }
            }
        });
    }
    scan.ExclusiveStartKey = page.LastEvaluatedKey;
} while (page.LastEvaluatedKey is { Count: > 0 });
```

DynamoDB deletes an item whose number lies in the past, so repairing an item whose time has already passed lets the sweeper delete it within the usual 48 hours. Check the dry run output against what you want to keep before you run the job without it.

## 8. A DateOnly or TimeOnly That a Format String or PartiQL Wrote

A `DateOnly` or `TimeOnly` that a format string (`Set("SET approved_on = {0}", date)`, `Where`, `WithFilter`) or a PartiQL parameter (`ExecutePartiQL("UPDATE ... SET approved_on = {0}", date)`) wrote was stored as `ToString()` of the current culture of the writing process in 1.1.1: `3/4/2025` and `2:30 PM` in en-US, `04.03.2025` and `14:30` in de-DE, a Hijri date in ar-SA. A `TimeOnly` lost its seconds in every culture. This release stores `yyyy-MM-dd` and `HH:mm:ss.fffffff` (`ToString("O", CultureInfo.InvariantCulture)`), the text that the entity mapper writes, in every culture including en-US. The mapper never read the culture text. A `Put` and a lambda `Update(...).Set(...)` already wrote the ISO text.

**Who is affected.** Items on which a format-string or PartiQL write stored such an attribute under 1.1.1. A read of such an item throws a `DynamoDbMappingException` with a `FormatException` inside, in 1.1.1 and in this release, and a filter `approved_on = {0}` that matched the old text in the culture that wrote it does not match it now. While 1.1.1 and this release both write the table, one attribute holds both forms. A `DateOnly` written under a culture whose short date is `yyyy-MM-dd` (sv-SE, en-CA) is the ISO text already, and the job skips it.

**Another text.** A format specifier requests a different text: `{0:dd.MM.yyyy}` is applied with the invariant culture in a format string and in PartiQL. A string that was formatted before it is passed in is stored as it is, so format it with `CultureInfo.InvariantCulture`. An entity property that is read through the mapper needs the same text as its declared `Format` (`[DynamoDbAttribute("approved_on", Format = "dd.MM.yyyy")]`); without a `Format` the mapper reads the `"O"` text only.

**Detect.** Scan for the attribute with the DynamoDB type `S` and compare its text with the ISO form. The dry run prints the key and the attribute name, never the value.

**Migrate.** Parse the old text with the culture that wrote it and write the ISO text back, with a condition on the old text. The migrated `TimeOnly` ends in `:00` seconds, because the old text never held them. Never try several cultures on the same item (see [Before You Start](#before-you-start)).

```csharp fixture=data-migration
using System.Globalization;
using Amazon.DynamoDBv2.Model;

var dryRun = true;
var invariant = CultureInfo.InvariantCulture;

// attribute name -> new text for an old text, or null when the stored text is already the new text
var columns = new Dictionary<string, Func<string, CultureInfo, string?>>
{
    ["approved_on"] = (text, writer) =>
        DateOnly.TryParseExact(text, "O", invariant, DateTimeStyles.None, out _)
            ? null : DateOnly.Parse(text, writer).ToString("O", invariant),
    ["approved_at"] = (text, writer) =>
        TimeOnly.TryParseExact(text, "O", invariant, DateTimeStyles.None, out _)
            ? null : TimeOnly.Parse(text, writer).ToString("O", invariant),
};

var request = new ScanRequest
{
    TableName = "timesheets",
    // An attribute that is present and is a string
    FilterExpression = string.Join(" OR ", columns.Keys.Select(a => $"attribute_type(#{a}, :string)")),
    ExpressionAttributeNames = columns.Keys.ToDictionary(a => $"#{a}", a => a),
    ExpressionAttributeValues = new() { [":string"] = new AttributeValue { S = "S" } }
};
ScanResponse page;
do
{
    page = await client.ScanAsync(request);
    foreach (var item in page.Items)
    {
        // The culture of the process that wrote the item
        var writer = CultureInfo.GetCultureInfo(item["locale"].S);

        foreach (var (attribute, newText) in columns)
        {
            if (!item.TryGetValue(attribute, out var stored) || stored.S is null)
                continue;

            var text = newText(stored.S, writer);
            if (text is null)
                continue;

            Console.WriteLine($"{item["pk"].S} {item["sk"].S} {attribute}: old text");
            if (dryRun)
                continue;

            await client.UpdateItemAsync(new UpdateItemRequest
            {
                TableName = "timesheets",
                Key = new() { ["pk"] = item["pk"], ["sk"] = item["sk"] },
                UpdateExpression = "SET #a = :new",
                ConditionExpression = "#a = :old",
                ExpressionAttributeNames = new() { ["#a"] = attribute },
                ExpressionAttributeValues = new()
                {
                    [":new"] = new AttributeValue { S = text },
                    [":old"] = stored
                }
            });
        }
    }

    request.ExclusiveStartKey = page.LastEvaluatedKey;
} while (page.LastEvaluatedKey is { Count: > 0 });
```

## 9. A List of DateTime That Declares a Format

1.1.1 ignored the `Format` of a `List<DateTime>` property and stored every element as the full ISO text. This release applies the declared `DateTimeKind` and `Format` to each element, as for a `DateTime` property, and reads each one with that format. A list that declares only a kind and no `Format` reads the old text and needs nothing. A `Dictionary<string, DateTime>` property did not compile in 1.1.1, so no 1.1.1 item holds one and it needs no migration.

**Who is affected.** A property such as `[DynamoDbAttribute("slots", Format = "yyyy-MM-dd", DateTimeKind = DateTimeKind.Utc)] public List<DateTime> Slots` whose items were written under 1.1.1. A read of such an item throws a `DynamoDbMappingException` for the whole item. If the `Format` was never meant to apply, remove it from the property and nothing needs a rewrite.

**Detect.** Scan for the attribute with the DynamoDB type `L` and test each element against the format. The dry run prints the key and the attribute name.

**Migrate.** Parse each element as ISO text and write it back with the format. A format without a time part drops the time of day, so the rewritten value is the date only. The job reads the old text as UTC, the kind that this property declares (`DateTimeStyles.AdjustToUniversal`). For a property that declares `Local`, parse with `DateTimeStyles.AdjustToLocal`. For a property that declares no kind, the new text is the clock of the old text, so read the clock with `DateTimeOffset.Parse(element.S, invariant).DateTime` and do not convert it.

```csharp fixture=data-migration
using System.Globalization;
using Amazon.DynamoDBv2.Model;

var dryRun = true;
var invariant = CultureInfo.InvariantCulture;
const string format = "yyyy-MM-dd";   // The Format of the List<DateTime> property

var request = new ScanRequest
{
    TableName = "events",
    FilterExpression = "attribute_type(#slots, :list)",
    ExpressionAttributeNames = new() { ["#slots"] = "slots" },
    ExpressionAttributeValues = new() { [":list"] = new AttributeValue { S = "L" } }
};
ScanResponse page;
do
{
    page = await client.ScanAsync(request);
    foreach (var item in page.Items)
    {
        var stored = item["slots"];
        var rewritten = new List<AttributeValue>();
        var changed = false;
        foreach (var element in stored.L)
        {
            if (element.S is null || DateTime.TryParseExact(element.S, format, invariant, DateTimeStyles.None, out _))
            {
                rewritten.Add(element);   // already the new text
                continue;
            }

            changed = true;
            var value = DateTime.Parse(element.S, invariant, DateTimeStyles.AdjustToUniversal);
            rewritten.Add(new AttributeValue { S = value.ToString(format, invariant) });
        }

        if (!changed)
            continue;

        Console.WriteLine($"{item["pk"].S} slots: old text");
        if (dryRun)
            continue;

        await client.UpdateItemAsync(new UpdateItemRequest
        {
            TableName = "events",
            Key = new() { ["pk"] = item["pk"] },
            UpdateExpression = "SET #slots = :new",
            ConditionExpression = "#slots = :old",
            ExpressionAttributeNames = new() { ["#slots"] = "slots" },
            ExpressionAttributeValues = new()
            {
                [":new"] = new AttributeValue { L = rewritten },
                [":old"] = stored
            }
        });
    }

    request.ExclusiveStartKey = page.LastEvaluatedKey;
} while (page.LastEvaluatedKey is { Count: > 0 });
```


## 10. Changes That Need Another Action

These changes have no scan-and-rewrite job, because what to change depends on your code. Each says who is affected and what to do.

- **A constant or `nameof(...)` in an attribute argument.** 1.1.1 skipped such an argument and generated the entity as if it were not set; this release reads it. A property with `[DynamoDbAttribute(Names.Pk)]` or `[DynamoDbAttribute(nameof(Name))]` was not mapped at all, so it was neither written nor read, and it is now stored under that name: existing items have no such attribute until the next `Put`, and the property reads as its default value until then. A key with `[PartitionKey(Prefix = Names.Order)]` had no prefix and is now prefixed, so `Put` writes other key text and `Get` does not find the items that were written without the prefix. **What to do:** search your entities for attribute arguments that are not a literal. For a prefixed key, move the items to the new key as in [group 2](#2-computed-key-text-written-under-the-old-text-rules): build the new key with the generated `Keys` class, write the item under it and delete the old one. See the [DYNDB159](../diagnostics/DYNDB/DYNDB159.md) page for the arguments that are read.
- **An update through a nested `[DynamoDbMap]` path.** 1.1.1 wrote the attribute named like the member with a lower-case first letter (`atUtc`) and not the `[DynamoDbAttribute]` name of the nested property (`at_utc`), and it applied no `Format` and no `DateTimeKind`. This release writes the attribute name and the format of the mapper. **Who is affected:** an application that updated a nested member whose `[DynamoDbAttribute]` name is not its camel-case member name, or that declares a `Format` or a `DateTimeKind`. The stray attributes that earlier updates created (`inner.atUtc`) stay in the item, hold the newest value that the application wrote, and are not read by the mapper. **What to do:** read them as raw attributes, update the real attribute with the value if it is newer, and remove the stray attribute with `REMOVE #inner.#atUtc`. A value that an earlier update wrote into a member with a `Format` as another text cannot be read by the mapper: write the formatted text back.
- **A `Format` or key specifier with a backslash.** The generator wrote the text into the generated code without escaping it. A backslash before a character that C# has an escape for (`Format = "yyyy-MM-dd\\tHH"`, the format `yyyy-MM-dd\tHH`) was written as that escape, so the stored text differed from the format that you declared. This release uses the format as it is. **Who is affected:** an entity that has such a `Format` or `[Computed]` specifier and built on 1.1.1. **What to do:** search `Format = ` and `[Computed(` for a backslash, and rewrite the stored attribute values and the keys of the affected items with the new text (for keys, as in group 2).
- **A table that `CreateTableAsync` created for a number key with a `Format`, or for an `sbyte` key.** The key attribute type is `S` for a number key with a `Format` (it was `N`) and `N` for an `sbyte` key (it was `S`). A table or index that an older version created has the other type, never accepted an item (the mapper writes the other type), and `SchemaValidator` reports it as a mismatch. **What to do:** recreate the table or the index. A table that was created by hand with the right type validates now.
- **A `DateTime` property with an explicit `DateTimeKind.Unspecified`.** The stored text does not change, and no item needs a rewrite. The read does: a text with an offset or a `Z` is read as the UTC clock of the instant with kind `Unspecified`, where 1.1.1 returned the instant as a `Local` value. The stored `2025-07-04T15:45:30.5000000-04:00` reads as `15:45:30.5` in 1.1.1 and as `19:45:30.5` in this release on a machine in America/New_York. A `Local` value that this release writes with its offset therefore does not round trip through such a property. **What to do:** declare the kind that the property holds (`Utc` for an instant, `Local` for local time), or store the value without an offset.

- **An empty dictionary or list.** A `Put` and an update that assigns the whole value now store an empty (not null) `Dictionary<string, T>` or list as an empty map (`M: {}`) or an empty list (`L: []`). Earlier versions left the attribute out on a `Put` and stored `NULL` on an update. **Who is affected:** code that reads an item written by this version or later and treats an absent attribute as "empty": `attribute_not_exists(#attr)` in a condition or filter is false for such an item, and a reader of an older version still reads `M: {}` as an empty dictionary but `L: []` of a scalar list as `null`. Items that an earlier version wrote are unchanged, with no attribute, and no rewrite is needed. An empty set is still not written. **What to do:** write `attribute_not_exists(#attr) OR #attr = :empty` with an empty map or list as `:empty`, and update every writer of the table to this version before relying on `attribute_exists(#attr)`, because an older writer drops the attribute again when it writes the item. `null` still means "do not write the attribute".
## After the Migration

Run the read snippet from [The Console App](#the-console-app) again. The scan reads every employee and the timesheet lookup finds the item under the new key. Run every job once more with `dryRun = true`: it prints nothing when no old data is left. A `DateTimeOffset` key at an offset other than 0 is the one case the dry run cannot see, so check those items against what you know about the offsets.
