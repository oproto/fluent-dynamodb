# Inventory: scalar conversion code in the source generator

Base: `9dede50` (develop, includes PR #312). Branch `refactor/shared-scalar-conversion-emitter`.
Directory `G` = `Oproto.FluentDynamoDb.SourceGenerator/Generators/`. Line numbers are from `9dede50`.
Tracking issue: #306. This refactor does not fix #277, #295, #304 or #305.

Direction **R** = text or attribute value to C#. **W** = C# to text or attribute value.
Golden rows are in `Oproto.FluentDynamoDb.SourceGenerator.UnitTests/Generators/ScalarConversionGoldenCases.cs`, named `Form/Type[/kind=..][/format=..]`.

How the list was made: grep of the generator project for every `Parse`, `ToString`, `CultureInfo`, `FromTicks`, `Ticks`, `ToUniversalTime`, `ToLocalTime`, `ChangeType`, `Enum.Parse`, `SpecifyKind`, `string.Format`, `Guid`, `Ulid`, `TimeSpan` and `new AttributeValue` string, then a read of each hit. Files with hits and where they are covered:
- `PropertyMappingEmitter`: sections 1, 2, 3 and 5 (A7-A12, K3, E2) and section 4b (TTL read, GeoLocation read, Dictionary read).
- `MapperGenerator`: sections 1, 2, 3 (A1-A6, E1) and sections 2b and 4b (computed-key `string.Format`, TTL write, GeoLocation write, Dictionary write).
- `KeysGenerator`: sections 2 and 2b (K1, K2, `string.Format` in the key builders).
- `StreamMapperGenerator`, `KeysOnlyProjectionGenerator`: section 4.
- `TableGenerator`: callers only (section 4).
- `Advanced/CustomTypeConverterSupport.cs`: no caller (section 5).
- `EntityAnalyzer`, `ComplexTypeAnalyzer` and `FormatPlaceholderMapper` only parse at generator run time; they emit no conversion.
The sites in sections 4b and 2b were added after a review sweep. The shared emitter of the later commits covers sections 1 to 4. Section 4b lists the sites that stay where they are.
## 1. Attribute-value form (S / N / BOOL / B / SS / NS / BS / L)

| # | Site (file, method, lines) | Dir | Callers | Handles | Culture and DateTimeKind | Golden rows | Status |
|---|---|---|---|---|---|---|---|
| A1 | `G/MapperGenerator.cs` `GetToAttributeValueExpression` 1604-1653 | W scalar | Mapper 701, 723, 826, 840; `TableGenerator` 4934, 4944, 4945 | string; int long double float decimal ulong uint ushort byte sbyte short (`N = v.ToString()`); bool (`BOOL`); DateTime; DateTimeOffset (`ToString("O")`); DateOnly, TimeOnly (`ToString("O", Invariant)`); TimeSpan (ticks, Invariant); char, Guid, Ulid, enum, default (`S = v.ToString()`); byte[] (`B = new MemoryStream`). Unwraps `.Value` when `PropertyType.Contains("?")` and the type is not string (type text, not `IsNullable`). | Numbers: current culture (#277). DateTime/DateTimeOffset `"O"` with no culture argument. DateOnly/TimeOnly/TimeSpan Invariant. | `AttributeValue/*`, `TableSetKey/*` | live |
| A2 | `G/MapperGenerator.cs` `GenerateDateTimeToAttributeValue` 1655-1674 | W | A1 | DateTime with Kind and/or Format. Utc: `.ToUniversalTime()`. Local: `.ToLocalTime()`. Unspecified: no conversion. Always `ToString(fmt ?? "O", Invariant)`. | Invariant. Kind decides the conversion. | `AttributeValue/DateTime*/kind=*`, `TableSetKey/DateTime/kind=*` | live |
| A3 | `G/MapperGenerator.cs` `GenerateFormattedToAttributeValue` 1676-1723 | W scalar | A1 only; reachable only from `TableGenerator` SetKey, because the mapper sends formatted non-DateTime types to A4 | numerics, DateTimeOffset, DateOnly, TimeOnly, enum: `S = v.ToString(fmt, Invariant)`. All other types (bool, Guid, char, string, TimeSpan, Ulid): `S = v.ToString()`, format ignored. | Invariant for formatted types. | `TableSetKey/*/format=*` | live (SetKey only) |
| A4 | `G/MapperGenerator.cs` `GenerateFormattedPropertySerialization` 1725-1803 | W block | Mapper 697, 719, 822, 836 | Numerics, DateTimeOffset, DateOnly, TimeOnly, else `((IFormattable)v).ToString(fmt, Invariant)` inside a try/catch that throws a `FormatException` with example formats from `GetExampleFormatsForType` (4737-4750). Has a DateTime arm. | Invariant. | `AttributeValue/*/format=*` | live; the DateTime arm is unreachable (callers guard with `!isDateTime`) |
| A5 | `G/MapperGenerator.cs` `GetToAttributeValueExpressionForCollectionElement(string)` 1572-1602 | W element | Mapper 1567 | Like A1 for List elements, but byte[] is `new MemoryStream(x)`, the default arm is `x != null ? x.ToString() : string.Empty`, and Kind and Format are ignored. | Same as A1. | `AttributeValue/List<*>` | live |
| A6 | `G/MapperGenerator.cs` `GenerateSetPropertyToAttributeValue` 1511-1545 (NS at 1528-1531) | W set | Mapper 1482 | SS: strings as is. NS: inline `Select(x => x.ToString())`. BS: byte[]. Others throw `NotSupportedException` ("HashSet<T> is not supported"). | NS: current culture (#277). | `AttributeValue/HashSet<*>` | live (**missed by the brief**) |
| A7 | `G/PropertyMappingEmitter.cs` `GetFromAttributeValueExpression` 1124-1189 | R scalar | PME 524, Mapper 3207 | string (only the spelling `string`); 11 numerics (`T.Parse(v.N)`); bool (`v.BOOL ?? false`, or `v.BOOL` when `IsNullable`); DateTime; DateTimeOffset (`Parse(v.S)`); DateOnly, TimeOnly (`ParseExact(v.S, "O", Invariant)`); TimeSpan (`FromTicks(long.Parse(v.N, Invariant))`); char; Guid; Ulid; byte[]; `Enum.Parse<T>(v.S)` for every other type, including unknown ones such as `Uri`. | Numbers and DateTimeOffset: current culture. DateOnly/TimeOnly/TimeSpan Invariant. | `AttributeValue/*` | live |
| A8 | `G/PropertyMappingEmitter.cs` `GenerateDateTimeFromAttributeValue` 1215-1243, `GetDateTimeParseStyles` 1191, `ApplyDeclaredDateTimeKind` 1206 | R | A7 | DateTime. Kind only: `SpecifyKind(Parse(s, Invariant, styles), kind)`; styles Utc and Unspecified `AdjustToUniversal`, Local `AssumeLocal`. No Kind: `SpecifyKind(Parse(s, Invariant, RoundtripKind), Unspecified)`. The two Format branches (`ParseExact`, `DateTimeStyles.None`) are unreachable. | Invariant. | `AttributeValue/DateTime*/kind=*` | live (kind-only and default paths); Format branches dead |
| A9 | `G/PropertyMappingEmitter.cs` `GenerateFormattedFromAttributeValue` 1245-1305 | R | A7 (Format guard at 1138) | Formatted read as an expression, all types. | Mixed | none (cannot be reached) | **dead**: PME 524 is in the `!hasFormatString` branch (498, 516), and Mapper 3207 builds a bare `PropertyModel` with no Format |
| A10 | `G/PropertyMappingEmitter.cs` `GenerateFormattedPropertyDeserializationShared` 550-738 | R block | PME 518 | With `Format`: DateTime (`TryParseExact`, styles from Kind, `SpecifyKind` for every Kind including Unspecified), DateTimeOffset, DateOnly, TimeOnly, int, long, double, float, decimal (`TryParse(.., NumberStyles.Any, Invariant)`), else `v.S`. Error text is part of the emitted code (`Failed to parse ...`, `Ensure the stored value ...`, `Common DateTime formats: ...`). | Invariant. | `AttributeValue/*/format=*` | live |
| A11 | `G/PropertyMappingEmitter.cs` `GetFromAttributeValueExpressionForCollectionElement` 1092-1122 | R element | PME 1086 | Like A7, but DateTime is `Parse(x.S, Invariant, RoundtripKind)` with no `SpecifyKind`, Kind ignored, the default arm is `x => x.S` (enum and unknown types stay strings). | Same as A7. | `AttributeValue/List<*>` | live |
| A12 | `G/PropertyMappingEmitter.cs` `GetNumericConversionExpression` 1725-1740 | R set | PME 1043 | NS: `x => int.Parse(x)` etc. No `sbyte` arm; fallback `x => x`. | Current culture (#277). | `AttributeValue/HashSet<*>` | live (**missed by the brief**) |

## 2. Key-text form (a component inside a `#`-joined string)

| # | Site | Dir | Callers | Handles | Culture and DateTimeKind | Golden rows | Status |
|---|---|---|---|---|---|---|---|
| K1 | `G/KeysGenerator.cs` `GetValueExpression` 856-908 | W | Keys 411, 429, 581, 599, 736, 752; Mapper 308, 4425 (TimeSpan only), 4451 | Test order: TimeSpan (`Ticks.ToString(Invariant)`, `?.` when nullable); `string` or any type ending in `?` (the bare parameter, not stringified); `Contains("Guid")`, `Contains("Ulid")`; `Contains("DateTime")` gives `ToString("yyyy-MM-ddTHH:mm:ss.fffZ")` (also catches DateTimeOffset, #304); numeric and default `ToString()`. | Current culture for numbers; the DateTime text has a literal `Z` and no UTC conversion. | `KeyTextPartitionPrefixed`, `KeyTextSortPrefixed`, `KeyTextPartitionSeparator`, `KeyTextSortSeparator`, `KeyTextPartitionFormat`, `KeyTextSortFormat`, `KeyTextSortSingle`, `KeyTextGsi` (lines `Entity.Pk`, `Entity.Sk`, `Entity.ToDynamoDb`) | live; the DateTimeOffset arm is shadowed by `Contains("DateTime")` |
| K2 | `G/KeysGenerator.cs` `GetExtractionExpression` 219-250 | R | Keys 188 (single value), 205 (tuple) | string (3 spellings), int, long, double, float, decimal, bool, DateTime (`Parse(s, CurrentCulture, RoundtripKind)`), DateTimeOffset (`Parse(s)`), TimeSpan (ticks), char, Guid, Ulid, else `Enum.Parse<T>`. **No DateOnly or TimeOnly arm**: they become `Enum.Parse<System.DateOnly>` (#295). The `isEnum` parameter is never read. | Current culture. | `KeyText*` lines `Entity.static`, `Entity.Extract*Components` | live |
| K3 | `G/PropertyMappingEmitter.cs` `GetExtractedPropertyConversionExpression` 1782-1818 | R | PME 1765 | Same as K2 plus DateOnly and TimeOnly `Parse`. Checks `IsEnum` first. | Current culture. | `KeyText*` lines `Entity.FromDynamoDb` (`skParts[..]`, `pkParts[..]`) | live |

## 3. Encrypted-text form

| # | Site | Dir | Callers | Handles | Culture and DateTimeKind | Golden rows | Status |
|---|---|---|---|---|---|---|---|
| E1 | `G/MapperGenerator.cs` `GetPropertyValueAsString` 4534 and `...WithNullForgiving` 4559 | W | Mapper 4480-4481 | string as is; TimeSpan `Ticks.ToString(Invariant)`; everything else `.ToString()`. | Current culture. DateTime without zone or fractional-second control (#305). | `EncryptedText/*` (`ToDynamoDbAsync`) | live |
| E2 | `G/PropertyMappingEmitter.cs` `ConvertStringToPropertyType` 1910-1981 and `GenerateEncryptedDateTimeParse` 1904 | R | PME 1875, Mapper 2504 (inside `GenerateEncryptedPropertyFromAttributeValueForItem` 2457) | string, int, long, double, decimal, bool, DateTime (`Parse(s, CurrentCulture, styles)` then `SpecifyKind`), Guid, TimeSpan (ticks), char. Default `{baseType}.Parse(s)`: for an enum that is `Gold.Color.Parse(..)`, which does not compile; short, byte, float and the other numerics get `short.Parse(s)` etc. | Current culture. | `EncryptedText/*` (`FromDynamoDbAsync`) | live |

## 4. Stream mapper and keys-only record

| # | Site | Dir | Handles | Culture | Golden rows | Status |
|---|---|---|---|---|---|---|
| S1 | `G/StreamMapperGenerator.cs` `GenerateStreamAttributeValueConversion` 217-274, `GetNumericConversion` 534-546, `GetTimeSpanConversion` 488, inline `char.Parse` 248 | R scalar | string; int, long, decimal, double, float, short, byte (fallback `Convert.ChangeType`); bool (`.BOOL.Value`); byte[]; char; TimeSpan; everything else (DateTime, Guid, DateOnly, enum, sbyte, unsigned) goes to `System.Text.Json.JsonSerializer.Deserialize<T>(v.S)`. | Current culture for numbers. | `Stream/*` | live |
| S2 | `G/StreamMapperGenerator.cs` `GenerateListConversion` 362-390, `GenerateSetConversion` 392-423 | R list, set | Lists: string, numeric, bool. Sets: SS, NS, BS. Unsupported element types emit an empty block. The generated list code shadows `item` and does not compile (#292). | Current culture. | `Stream/List<*>`, `Stream/HashSet<*>` | live (**missed by the brief**) |
| KO | `G/KeysOnlyProjectionGenerator.cs` `GetAttributeValueConversion` 435-452 | R | string, int, long, double, decimal, bool (`.BOOL`, a `bool?` assigned to `bool`), TimeSpan, char, else `.S ?? string.Empty` (assigned to the key's own type, so it does not compile for Guid, DateTime, DateOnly, TimeOnly, DateTimeOffset, enums, float, short, byte and the unsigned types; draft `issue-drafts/keysonly-record-default-arm.md`). | Current culture for numbers. | `KeysOnlyRecord/*` | live |
| T | `G/TableGenerator.cs` `GenerateSetKeySingle` 4932 and `GenerateSetKeyComposite` 4942 | W | No conversion code of its own; calls A1. | as A1 | `TableSetKey/*` | caller only |

## 2b. Computed-key `string.Format` emitters (key text, built from typed values)
These two emitters build the key text of a computed key that has a `Format` and call K1 for components without a format specifier. They are not scalar switches, so the shared emitter does not replace them, but they decide which culture and which value (typed or pre-stringified) K1 sees.
| # | Site | Dir | Handles | Culture | Golden rows | Status |
|---|---|---|---|---|---|---|
| K4 | `G/MapperGenerator.cs` `GenerateComputedKeyLogic` 4404-4442 (`string.Format` at 4434 and 4439). Callers: Mapper 244, 569 | W | Mapper side of a computed key. With `Format`: passes the typed value (`typedEntity.X`) to `string.Format`, except a TimeSpan component without a specifier, which goes through K1 (ticks). With `Separator`: every component goes through K1. | Invariant when any placeholder has a format specifier, otherwise the current culture. | `KeyTextPartitionFormat/*`, `KeyTextSortFormat/*` (line `Entity.ToDynamoDb`), `KeyText*Separator/*` | live |
| K5 | `G/KeysGenerator.cs` key builder: `string.Format` at 418, 422 and 588, 592; `GenerateKeyBuilderBody` 722-752 for the non-Format paths | W | Builder side (`Keys.Pk`, `Keys.Sk`). With `Format`: a component with a specifier is passed as `(object)param` (typed); a component without one goes through K1 (pre-stringified). With `Separator`: every component goes through K1. | Same rule as K4. | `KeyTextPartitionFormat/*`, `KeyTextSortFormat/*` (lines `Entity.Pk`, `Entity.Sk`) | live |
K4 and K5 disagree for a DateTime or DateTimeOffset component without a specifier (R15 below).
## 4b. Sites X1 to X6 (first excluded, moved into the shared emitter in iteration 2)
**Update (iteration 2, final review finding F1):** X1 to X6 and the binary-set element sites (the BS code of MapperGenerator, PropertyMappingEmitter and StreamMapperGenerator) now call `ScalarConversionEmitter` (`Ttl*`, `GeoCoordinate*`, `Dictionary*`, `BinarySet*`). Only the expression moved; the `try`/`catch`, range checks and null checks stay in the callers. The generated output is unchanged (944 files). The text below records why they were first excluded.
**Update (#446, current):** the X1 row below describes `9dede50` and is kept as history. Since fix #446 the `[TimeToLive]` `DateTime` writer has no 2038 upper bound (only the 1970 lower bound remains, for `DateTime`, `DateTime?`, `DateTimeOffset` and `DateTimeOffset?`), and the seconds are computed from integer ticks, `(utc - epoch).Ticks / TimeSpan.TicksPerSecond`, in `ScalarConversionEmitter.TtlDateTimeSeconds`, no longer `(long)(utc - epoch).TotalSeconds`. The golden rows `TimeToLive/*` pin the new text.

Each of these emits a conversion, was missing from the first version of this inventory, and is **out of scope for the shared emitter**: the later commits must not touch it. The golden table pins each of them (the rows are named below), so a change shows up as a failing row.
| # | Site | Dir | Handles | Culture and DateTimeKind | Golden rows |
|---|---|---|---|---|---|
| X1 | `G/MapperGenerator.cs` `GenerateTtlPropertyToAttributeValue` 1012-1145. Callers: Mapper 646, 773 | W | `[TimeToLive]` DateTime, DateTime?, DateTimeOffset, DateTimeOffset? to Unix epoch seconds. DateTime: `ToUniversalTime()` (an Unspecified value is treated as local), range checks against 1970 and 2038, `(long)(utc - epoch).TotalSeconds`. DateTimeOffset: `ToUnixTimeSeconds()`. Both write `N = seconds.ToString()`. The error context writes `ToString("O")`. | `seconds.ToString()` uses the **current culture**, the same class of defect as #277. The declared `DateTimeKind` is ignored. | `TimeToLive/DateTime`, `/DateTime?`, `/DateTime/kind=Local`, `/DateTimeOffset`, `/DateTimeOffset?` (line `Entity.ToDynamoDb`) |
| X2 | `G/PropertyMappingEmitter.cs` `GenerateTtlPropertyFromAttributeValue` 96-138. Callers: `GenerateTtlPropertyDeserializationShared` (wrapper at 265-274, called from PME 209) | R | N attribute to DateTime (`epoch.AddSeconds(seconds)`, epoch has Kind Utc) or DateTimeOffset (`FromUnixTimeSeconds(seconds)`). No Nullable-specific code (a missing attribute is skipped). | `long.Parse(v.N)` uses the **current culture**. DateTime result is always Kind Utc, whatever `DateTimeKind` is declared. | `TimeToLive/*` (line `Entity.FromDynamoDb`) |
| X3 | `G/MapperGenerator.cs` `GenerateGeoLocationPropertyToAttributeValue` 4649-4732. Callers: Mapper 639, 759 | W | `GeoLocation` as a GeoHash, S2 or H3 string in `S`; with `[StoreCoordinates]` also `Latitude` and `Longitude` as `N`. Needs the `Oproto.FluentDynamoDb.Geospatial` assembly (`HasGeospatialPackage`). | `ToString(InvariantCulture)`, **unlike every other double site**. | `GeoLocationCoordinates/GeoLocation`, `/GeoLocation?` (line `Entity.ToDynamoDb`) |
| X4 | `G/PropertyMappingEmitter.cs` `GenerateGeoLocationPropertyFromAttributeValue` 2102-2215. Caller: the wrapper at 254-259 | R | Reads the coordinates (`double.Parse(v.N, InvariantCulture)`) when both attributes exist, else decodes the spatial index string. | Invariant. | `GeoLocationCoordinates/*` (line `Entity.FromDynamoDb`) |
| X5 | `G/MapperGenerator.cs` `GenerateMapPropertyToAttributeValue` 1272-1421 (`Dictionary<string, object>` branch, line 1334) | W | `Dictionary<string, string>`: `S = kvp.Value`. `Dictionary<string, object>`: an `AttributeValue` value as is, else `S = kvp.Value?.ToString() ?? string.Empty`. Other dictionaries: no conversion line. | Current culture for a numeric or date object value. | `AttributeValue/Dictionary<string, string>`, `/Dictionary<string, object>`, `/Dictionary<string, int>` (no conversion line) |
| X6 | `G/PropertyMappingEmitter.cs` `GenerateMapPropertyDeserializationShared` 327-410 (line 356) and `G/MapperGenerator.cs` `GenerateMapPropertyFromAttributeValue` 2822 (line 2845) | R | `Dictionary<string, string>`: `kvp.Value.S`. `Dictionary<string, object>`: `(object)kvp.Value` (the `AttributeValue` itself). `Dictionary<string, AttributeValue>`: the map as is. | none | `AttributeValue/Dictionary<string, string>` (line `Entity.FromDynamoDb` has none: the read is a `ToDictionary` lambda without a conversion token; the generated-output diff covers it) |
Not scalar conversions and not listed: JSON blob (`System.Text.Json` / Newtonsoft calls), blob storage (S3 references), `[DynamoDbMap]` nested entities (`FromDynamoDb` / `ToDynamoDb` calls).
## 5. Dead code (proofs)

| What | Proof |
|---|---|
| `G/MapperGenerator.cs` `GenerateFormattedPropertyDeserialization` 1805-1984 (old `DateTimeStyles.None` code) | `grep -rn GenerateFormattedPropertyDeserialization` finds only its definition (`MapperGenerator.cs:1809`). The live one is `PropertyMappingEmitter.GenerateFormattedPropertyDeserializationShared`. |
| `G/MapperGenerator.cs` `GetToAttributeValueExpressionForCollectionElement(string, string)` 3978-4010 | The only call (1567) passes one argument, so it binds to the overload at 1572. |
| A9 `GenerateFormattedFromAttributeValue` and the `Format` branches of A8 | Their only entry is `GetFromAttributeValueExpression`, called from PME 524 (inside `else` of `if (hasFormatString)`, 498 and 516) and Mapper 3207 (`new PropertyModel { PropertyType, IsNullable }`, no Format). |
| DateTime arm of A4 | Callers at 697, 719, 822, 836 are guarded by `needsFormattedSerialization = hasFormatString && !isDateTime` (680-683, 807). |
| DateTimeOffset arm of K1 | Shadowed by `Contains("DateTime")` which matches `DateTimeOffset` first. |
| `Advanced/CustomTypeConverterSupport.cs` (301 lines, includes a third copy of the per-type switches with `TimeSpan` as `ToString()` and `Parse`) | `git grep CustomTypeConverterSupport` finds only the class declaration (`:10`); no other file or test project mentions it. Decision for commit 6: delete, and flag in the PR for the maintainer. |

## 6. Where two sites handle the same type and form differently

"Intentional" is a judgment from code comments, tests and git history; "accidental" means no reason is recorded and the difference looks like drift. None is changed by this PR.

| # | Type and form | Difference | Verdict |
|---|---|---|---|
| R1 | DateTime, AV read | Scalar with no Kind: `SpecifyKind(Parse(s, Invariant, RoundtripKind), Unspecified)` (A8). List element: `Parse(x.S, Invariant, RoundtripKind)`, no `SpecifyKind`, Kind ignored (A11). | Accidental |
| R2 | DateTime, AV write | No Kind, no Format: `ToString("O")` (no culture argument, A1). With Kind or Format: `ToString(fmt ?? "O", Invariant)` (A2). Element: `ToString("O")` (A5). `"O"` is culture-invariant, so the output is the same. | Accidental, cosmetic |
| R3 | DateTime, formatted read | Three versions: live A10 (styles from Kind, `SpecifyKind` for all Kinds); dead A8 Format branch (`DateTimeStyles.None`); dead `MapperGenerator` block (assigns `parsed` unchanged for Unspecified). | Accidental; only A10 is live |
| R4 | DateTime, key text | Write `ToString("yyyy-MM-ddTHH:mm:ss.fffZ")` with the current culture and no UTC conversion (K1). Read `Parse(s, CurrentCulture, RoundtripKind)` (K2, K3). The AV forms use Invariant. The comment in K2 says keeping the clock time is deliberate. | Mixed: no conversion is intentional (comment at `KeysGenerator.cs:232`), the current-culture text is accidental |
| R5 | DateOnly, TimeOnly, key text read | K2 has no arm, so Keys.Extract*Components emits `Enum.Parse<System.DateOnly>(parts[1])`. K3 has the arms (`DateOnly.Parse(skParts[1])`). Golden: `KeyTextSortSingle/DateOnly`. | Accidental (#295) |
| R6 | DateTimeOffset | AV read `Parse(v.S)` (current culture). Key-text write goes through the DateTime arm and loses the offset (K1). Key-text read `Parse(s)`. | Accidental (#304) |
| R7 | Encrypted DateTime | Write `ToString()` (current culture, no zone). Read `Parse(s, CurrentCulture, styles)` plus Kind. They agree with each other but not with the AV form (Invariant, `"O"`). The default read arm emits `Gold.Color.Parse(..)` for enums. | Accidental (#305) |
| R8 | TimeSpan | Ticks with Invariant in every live site. Only the dead `CustomTypeConverterSupport` differs. | Consistent |
| R9 | Numbers | Current culture in A1, A5, A6, A7, A11, A12, K1, K2, K3, E1, E2, S1, S2 and KO. Formatted numbers (A3, A4, A10) are Invariant. | Accidental (#277) |
| R10 | Supported number types | AV: 11 types. NS read: no `sbyte`, fallback `x => x`. Stream: int, long, decimal, double, float, short, byte only; others JSON. KeysOnly: int, long, double, decimal. K2/K3: int, long, double, float, decimal only (short, byte, unsigned fall to `Enum.Parse<T>`). | Accidental: each site was extended separately |
| R11 | bool | AV read `v.BOOL ?? false` unless the property is nullable. List element `x.BOOL ?? false`. Stream `.BOOL.Value`. KeysOnly `.BOOL`. | Accidental |
| R12 | string spellings | A7 accepts only `string`. K2, stream and KeysOnly accept `string`, `String`, `System.String`. E2 and the element forms accept `string` and `System.String`. The analyzer writes `PropertyType` with `ToDisplayString()`, so `string` is the only spelling that arrives; the others are unreachable from a real compilation. | Accidental, harmless |
| R13 | Formatted write of non-formattable types | A3 emits `S = v.ToString()` and ignores the format. A4 emits `((IFormattable)v).ToString(...)`, which does not compile for bool. The analyzer rejects a Format on char and TimeSpan (no entity is generated, no golden row). | Accidental |
| R14 | enum | Scalar read `Enum.Parse<T>(v.S)`. Element read `x => x.S` (a List of enums is assigned a `List<string>`). Element write `x != null ? x.ToString() : string.Empty`. Formatted write `ToString(fmt, Invariant)`. | Accidental |
| R15 | Key text, mapper vs key builder | For a computed key with a named-placeholder `Format` and a non-nullable DateTime or DateTimeOffset component, `Keys.Sk(...)` writes `ToString("yyyy-MM-ddTHH:mm:ss.fffZ")` but the mapper passes the typed value to `string.Format` (default `ToString()`, current culture). Verified at run time: builder `G#2024-12-25T14:30:00.000Z#M#x`, mapper `G#12/25/2024 2:30:00PM#M#x`. The `Separator` form is consistent. Golden: `KeyTextSortFormat/DateTime`, `KeyTextPartitionFormat/DateTime`. | **Accidental, a bug.** Filed as #326 (text in `issue-drafts/mapper-vs-builder-computed-key-datetime.md`) |
| R16 | `.Value` unwrap | A1 tests `PropertyType.Contains("?")` (type text), not `IsNullable`. | Keep as is |
| R17 | double and long, culture | TTL write/read (X1, X2) use the **current culture** (`seconds.ToString()`, `long.Parse(v.N)`). GeoLocation coordinates (X3, X4) use `InvariantCulture`. Number values in the AV form (A1, A7) use the current culture, formatted numbers (A3, A4, A10) use Invariant. A #277 fix that makes numbers invariant should decide whether TTL follows. | Accidental for X1/X2 (same class as #277); Geo is correct |
| R18 | DateTime, TTL read vs AV read | TTL read returns `epoch.AddSeconds(seconds)`, always Kind Utc, and ignores `DateTimeKind` of the attribute. AV read (A8) honours the declared Kind (`SpecifyKind`) and defaults to Unspecified. TTL write calls `ToUniversalTime()`, so an Unspecified value is treated as local time. | Mixed: Utc is intentional for epoch seconds, ignoring the declared Kind is accidental |
| R19 | Dictionary values | Write of `Dictionary<string, object>` uses `kvp.Value?.ToString()` (current culture, X5). Read of `Dictionary<string, object>` returns the `AttributeValue` itself (X6), so the round trip does not return the original object. `Dictionary<string, string>` is `S = kvp.Value` and `kvp.Value.S` (symmetric). | Accidental for `object` |
| R20 | Computed-key `string.Format` | Mapper (K4) and builder (K5) share the rule "Invariant when any placeholder has a specifier, otherwise the current culture" but differ in what they pass for a component without a specifier: the mapper the typed value, the builder the K1 text (R15). A TimeSpan is the only type the mapper pre-stringifies. | Accidental (R15) |

## 7. Golden rows that pin output that is wrong today

The table pins what the generator emits, not what it should emit. These rows are known to be wrong and are tracked elsewhere; the refactor must keep them as they are.

| Rows | Problem | Issue |
|---|---|---|
| `AttributeValue/byte[]`, `EncryptedText/byte[]` | byte[] is treated as a collection of `object` | #247, #279, #314 |
| `Stream/List<*>`, `Stream/HashSet<*>` | list code does not compile, most scalars read through JSON | #292 |
| `KeyTextPartitionPrefixed/*`, `KeyTextSortPrefixed/*` (non-string types) | prefix written, mapper reads the raw text | #291 |
| `KeysOnlyRecord/Guid`, `/DateTime`, `/Color` and the other types in the default arm | `.S ?? string.Empty` assigned to a non-string property | #319 (text in `issue-drafts/keysonly-record-default-arm.md`; related: #293) |
| number rows, `AttributeValue/DateTimeOffset` | current culture | #277 |
| `KeyTextSortSingle/DateOnly`, `KeyText*/DateOnly`, `KeyText*/TimeOnly` extraction | `Enum.Parse<System.DateOnly>` | #295 |
| `KeyText*/DateTimeOffset` | clock time labelled `Z` | #304 |
| `EncryptedText/DateTime*` | current culture, no zone | #305 |
| `KeyText*Format/DateTime`, `/DateTimeOffset` (mapper line) | mapper and builder disagree | #326 (R15) |

## 8. What the later fixes change in one place

| Issue | Emitter method that changes | Golden rows that change |
|---|---|---|
| #277 numbers use the current culture | `NumberToText` and `NumberFromText` | every number row in the AV, element, NS, key-text, encrypted, stream and keys-only forms |
| #295 DateOnly/TimeOnly extraction | `KeyTextReadCore` (drop the flag, add the arms) | `Entity.static` and `Entity.Extract*Components` lines of the DateOnly and TimeOnly key rows |
| #304 DateTimeOffset key | `KeyTextWrite` (the `Contains("DateTime")` arm) and the DateTimeOffset arm of `KeyTextRead` | DateTimeOffset key-text rows, plain and nullable |
| #305 encrypted DateTime | `EncryptedTextWrite` and `EncryptedTextRead` DateTime arms | `EncryptedText/DateTime*` rows, all Kinds |

## 8b. Sites that are not touched by this refactor
The shared emitter replaces sites A1-A12, K1-K3, E1, E2, S1, S2, KO and (follow-up commit) X1-X6 and the binary-set elements. It does not replace K4 and K5 (the `string.Format` scaffolds, which keep calling K1 through its new name) and does not touch the JSON-blob, blob-storage and nested-entity code. Also outside the emitter, on purpose: the ciphertext envelope of an `[Encrypted]` property (`new MemoryStream(ciphertext)` / `.B` / `ms.ToArray()` in `MapperGenerator` and `PropertyMappingEmitter`, the bytes the field encryptor returns, not a scalar value), `KeysOnlyProjectionGenerator` line `pkAttr.S ?? pkAttr.N ?? string.Empty` (reads the raw key attribute, picks no type), and the logging and metadata `ToString()` calls (`EntityId`, `IsCollection`, flags). A fix of #277 has to decide about the TTL sites X1 and X2 (R17) in the same place.
## 9. What the golden table cannot see

- The probe compiles entities through the real analyzer, so only the type spellings that `ToDisplayString()` produces reach the generator (`int`, `System.DateTime`, `Gold.Color`). Alias arms such as `Int32` or `System.Int32` are unreachable from a compilation and have no row. The 944-file `generated-output-diff` and the probe dump (`probe-dump-baseline`, 3305 files) cover everything the line filter skips.
- The TTL and GeoLocation rows run in their own forms (`TimeToLive`, `GeoLocationCoordinates`). The Geo rows are compiled with a stub assembly named `Oproto.FluentDynamoDb.Geospatial`, because the analyzer enables GeoLocation code only when that assembly is referenced. The non-nullable DateTime TTL row does not pin the line `var seconds = (long)(dateTimeUtc - epoch).TotalSeconds;` (it names a local, not the probe property); the nullable row does.
- The filter keeps a line when it names the probe property, its attribute or a key part and contains a conversion token. Error-message text of the formatted read and `NotSupportedException` lines for unsupported sets are included; log lines and comments are not.
- Combinations the analyzer rejects emit no entity and have no row: `Format` on `char` or `TimeSpan`, key `Prefix` on `char` or `TimeSpan`.
## 10. Migration status (one row per site; commit numbers are the commits of the branch)
The dispatch (which arm for which type) and every arm of each live site now live in `G/ScalarConversionEmitter.cs`. A site that appears below as "caller" only chooses the surrounding statement.
| # | Where the conversion is now | Migrated in |
|---|---|---|
| A1, A2, A3 | `AttributeValueWrite` (+ `FormattedAttributeValueWrite`) | 2, 3, 4 |
| A4 | `FormattedWriteExamples`, `*FormattedText`, `FormattableText` (the try/catch scaffold stays in `MapperGenerator`) | 2, 3, 4 |
| A5, A6 | `AttributeValueWriteElement`, `NumberSetWriteElement` | 3, 4 |
| A7, A8 | `AttributeValueRead` | 2, 3, 4 |
| A9 | dead, removed with its arms in commit 4; the function and guard go in commit 6 | 4 (6) |
| A10 | `*FormattedTryParse`, `DateTimeFormattedTryParse`, `DateTimeFormattedParsedValue`, `FormattedReadFallback` | 2, 3, 4 |
| A11, A12 | `AttributeValueReadElement`, `NumberSetReadElement` | 3, 4 |
| K1 | `KeyTextWrite` (callers: Keys x6, Mapper x3) | 5 |
| K2 | `KeyTextReadForKeysClass` (callers: Keys x2) | 5 |
| K3 | `KeyTextReadForMapper` (caller: PME `GenerateExtractedPropertyConversion`) | 5 |
| E1 | `EncryptedTextWrite` (caller: Mapper encrypted write) | 5 |
| E2 | `EncryptedTextRead` (callers: PME and Mapper encrypted read) | 5 |
| S1 | `StringAttributeValueRead`, `StreamNumberRead`, `StreamBoolRead`, `ByteArrayAttributeValueRead`, `StreamCharRead`, `StreamTimeSpanRead` (the classifiers `IsStringType` etc. and the `if (x.S != null)` scaffold stay in `StreamMapperGenerator`) | 3, 4 |
| S2 | the same leaf methods for the list and set elements. The `SS` copy (`new HashSet<T>(x.SS)`) converts no scalar and stays inline. The `BS` copies moved in the follow-up commit (see BS below) | 3, 4 |
| KO | `KeysOnlyAttributeValueRead` | 5 |
| T | caller of `AttributeValueWrite` | 4 |
| K4, K5 | scaffold stays; both call `KeyTextWrite` | 5 |
| X1, X2 | `TtlDateTimeToUtc`, `TtlDateTimeSeconds`, `TtlDateTimeOffsetSeconds`, `TtlAttributeValueWrite`, `TtlValueErrorText` (write); `TtlSecondsRead`, `TtlDateTimeRead`, `TtlDateTimeOffsetRead` (read). The range checks, `try`/`catch` and `throw` stay in the callers | follow-up |
| X3, X4 | `GeoCoordinateAttributeValueWrite`, `GeoCoordinateFromText`. The GeoHash, S2 and H3 encode and decode calls are not scalar conversions and stay in the callers | follow-up |
| X5, X6 | `DictionaryStringValueWrite`, `DictionaryObjectValueWrite`, `DictionaryStringValueRead`, `DictionaryObjectValueRead`. The dead copy `MapperGenerator.GenerateMapPropertyFromAttributeValue` (no caller) was deleted | follow-up |
| BS (binary set) | `BinarySetElementWrite`, `BinarySetWriteElement`, `BinarySetElementRead`, `BinarySetReadElement` (callers: Mapper, PME, StreamMapperGenerator) | follow-up |
Removed in commit 5: `KeysGenerator.GetValueExpression`, `KeysGenerator.GetExtractionExpression`, `PropertyMappingEmitter.GetExtractedPropertyConversionExpression`, `PropertyMappingEmitter.ConvertStringToPropertyType`, `MapperGenerator.GetPropertyValueAsString`, `MapperGenerator.GetPropertyValueAsStringWithNullForgiving`, and the type switch of `KeysOnlyProjectionGenerator.GetAttributeValueConversion` (the method stays as a one-line caller). The helpers `KeysGenerator.IsNumericType` (parameter validation) and the `GetBaseType` methods stay: they classify, they do not convert.
