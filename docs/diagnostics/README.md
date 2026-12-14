# Diagnostics Reference

This reference documents all **175** diagnostic codes defined by the Oproto.FluentDynamoDb source generator and its analyzer. Each code links to a detailed page with the message format, description, triggering example, and fix.

## Numbering Conventions

| Prefix | Code Range | Domain |
|--------|-----------|--------|
| BIDX | 001–012 | Blind index declaration (`[BlindIndex]`) |
| DISC | 001–006 | Discriminator configuration and pattern matching |
| DYNDB | 001–036, 101–115, 120–148, 150, 152, 154–157, 159–161, 1001–1004 | Core DynamoDB entity validation and mapping |
| FDDB | 001–007, 0020–0021, 050–055, 060–061, 070–072, 080, 090–096, 100–104, 110–116, 120–126, 130–132 | Table/index generation and configuration |
| PROJ | 001–005, 007–008, 101–102 | Projection model validation |
| SEC | 001–002 | Security and package dependency checks |

### Prefix Distinction: DYNDB vs FDDB

Both `DYNDB` and `FDDB` prefixes relate to the FluentDynamoDb source generator:

- **DYNDB** covers **core entity validation** — constraints on individual entity properties, key formats, type compatibility, and attribute correctness.
- **FDDB** covers **table and index generation** — multi-entity table configuration, index consolidation, projection wiring, and computed key format validation.

### BIDX: Blind Index Declaration
`BIDX001` to `BIDX012` check the `[BlindIndex]` declaration. They are a separate family so that they cannot collide with the `DYNDB` ids that other features reserve. `BIDX008` is reported by an analyzer (like `DYNDB147`), because the generator only sees types that carry one of its attributes. `BIDX006` ("a `[BlindIndex]` needs a `Source` in this version") is reserved for the later form without a source: a later release removes it.
### DYNDB Range Bands

The `DYNDB` prefix uses range bands to group related diagnostics by functional area:

| Range | Area |
|-------|------|
| 001–036 | Core validation (keys, types, attributes, references) |
| 101–115 | Advanced type system (TTL, JSON, blobs, spatial, deprecation) |
| 120–127 | Index attribute validation (GSI/LSI configuration) |
| 128–129 | `char` and `TimeSpan` property configuration |
| 130–132 | Computed key parts, null key parts and the stream mapper |
| 133–141 | Property and entity shapes the mapper cannot read, write or create |
| 142–144 | `ProjectedProperties` of an `Include` index |
| 145 | `Format` on a type that has no format string |
| 146 | Accessor and index property names of the generated table class |
| 147 | Synchronous read of an entity that needs async hydration (analyzer) |
| 148–150, 152–155 | `DateTime` kind rules of the `Declared` and `Strict` modes: no declared kind (148 warning, 149 error), a key text that cannot carry the kind, a `Format` that writes a zone the value does not have (152 warning, 153 error) or drops it, a `DateTimeKind` with no effect on its type |
| 156–158 | `DateTimeEnforcement` argument that is not a mode or has no effect on its property, and a nested type with a weaker mode than its `Strict` parent |
| 159 | Attribute argument that the generator cannot read as a constant |
| 160–161 | Projection or index projection that is not generated because of an error of its source |
| 1001–1004 | Extension method wrapper generation |

The varying digit widths within DYNDB (3-digit, 4-digit) reflect these logical groupings rather than an inconsistency.

### FDDB Numbering Inconsistency

Codes `FDDB0020` and `FDDB0021` use four-digit numbering while other FDDB codes use three-digit numbering. This is a known inconsistency retained for backward compatibility — these codes were introduced before the current naming convention was established and cannot be renumbered without breaking existing suppressions.

## BIDX — Blind Index
| Code | Severity | Title |
|------|----------|-------|
| [BIDX001](BIDX/BIDX001.md) | Error | Blind index property must be a string with [DynamoDbAttribute] |
| [BIDX002](BIDX/BIDX002.md) | Error | Blind index source is not a mapped string property |
| [BIDX003](BIDX/BIDX003.md) | Error | Blind index source must be [Encrypted] |
| [BIDX004](BIDX/BIDX004.md) | Error | [BlindIndex] cannot be combined with this attribute |
| [BIDX005](BIDX/BIDX005.md) | Error | Blind index setting is not valid |
| [BIDX006](BIDX/BIDX006.md) | Error | [BlindIndex] needs a Source |
| [BIDX007](BIDX/BIDX007.md) | Error | Ambiguous blind indexes |
| [BIDX008](BIDX/BIDX008.md) | Error | [BlindIndex] is supported on table entities only |
| [BIDX009](BIDX/BIDX009.md) | Info | Blind index without a GSI |
| [BIDX010](BIDX/BIDX010.md) | Error | Index does not project the blind index source |
| [BIDX011](BIDX/BIDX011.md) | Error | A projection cannot contain a blind index property |
| [BIDX012](BIDX/BIDX012.md) | Warning | Truncated blind index on a table that tenants share |
## DISC — Discriminator Configuration

| Code | Severity | Title |
|------|----------|-------|
| [DISC001](DISC/DISC001.md) | Warning | Both DiscriminatorValue and DiscriminatorPattern specified |
| [DISC002](DISC/DISC002.md) | Error | DiscriminatorValue or DiscriminatorPattern without DiscriminatorProperty |
| [DISC003](DISC/DISC003.md) | Error | Invalid discriminator pattern syntax |
| [DISC004](DISC/DISC004.md) | Error | Ambiguous overlapping discriminator patterns |
| [DISC005](DISC/DISC005.md) | Info | Overlapping discriminator pattern resolved |
| [DISC006](DISC/DISC006.md) | Error | Tautological exclusion guard detected |

## DYNDB — Core Entity Validation

| Code | Severity | Title |
|------|----------|-------|
| [DYNDB001](DYNDB/DYNDB001.md) | Error | Missing partition key |
| [DYNDB002](DYNDB/DYNDB002.md) | Error | Multiple partition keys |
| [DYNDB003](DYNDB/DYNDB003.md) | Error | Multiple sort keys |
| [DYNDB004](DYNDB/DYNDB004.md) | Error | Invalid key format |
| [DYNDB005](DYNDB/DYNDB005.md) | Error | Conflicting entity types |
| [DYNDB006](DYNDB/DYNDB006.md) | Error | Invalid GSI configuration |
| [DYNDB007](DYNDB/DYNDB007.md) | Error | Missing DynamoDbAttribute |
| [DYNDB008](DYNDB/DYNDB008.md) | Warning | Ambiguous related entity pattern |
| [DYNDB009](DYNDB/DYNDB009.md) | Error | Unsupported property type |
| [DYNDB010](DYNDB/DYNDB010.md) | Error | Entity must be partial |
| [DYNDB011](DYNDB/DYNDB011.md) | Error | Multi-item entity missing partition key |
| [DYNDB012](DYNDB/DYNDB012.md) | Warning | Multi-item entity missing sort key |
| [DYNDB013](DYNDB/DYNDB013.md) | Error | Collection property cannot be key |
| [DYNDB014](DYNDB/DYNDB014.md) | Warning | Multi-item entity partition key format |
| [DYNDB015](DYNDB/DYNDB015.md) | Error | Invalid related entity type |
| [DYNDB016](DYNDB/DYNDB016.md) | Warning | Related entities require sort key |
| [DYNDB017](DYNDB/DYNDB017.md) | Warning | Conflicting related entity patterns |
| [DYNDB018](DYNDB/DYNDB018.md) | Error | Invalid key format syntax |
| [DYNDB019](DYNDB/DYNDB019.md) | Warning | Potential key collision |
| [DYNDB020](DYNDB/DYNDB020.md) | Error | Circular reference detected |
| [DYNDB021](DYNDB/DYNDB021.md) | Warning | Reserved word usage |
| [DYNDB022](DYNDB/DYNDB022.md) | Error | Invalid DynamoDB configuration |
| [DYNDB023](DYNDB/DYNDB023.md) | Warning | Performance warning |
| [DYNDB024](DYNDB/DYNDB024.md) | Error | Missing required attribute |
| [DYNDB025](DYNDB/DYNDB025.md) | Warning | Potential data loss |
| [DYNDB026](DYNDB/DYNDB026.md) | Error | Invalid GSI projection |
| [DYNDB027](DYNDB/DYNDB027.md) | Warning | Scalability warning |
| [DYNDB028](DYNDB/DYNDB028.md) | Error | Unsupported type conversion |
| [DYNDB029](DYNDB/DYNDB029.md) | Warning | Too many attributes |
| [DYNDB030](DYNDB/DYNDB030.md) | Error | Invalid attribute name |
| [DYNDB031](DYNDB/DYNDB031.md) | Error | Invalid computed key source |
| [DYNDB032](DYNDB/DYNDB032.md) | Error | Invalid extracted key source |
| [DYNDB033](DYNDB/DYNDB033.md) | Error | Circular key dependency |
| [DYNDB034](DYNDB/DYNDB034.md) | Error | Self-referencing computed key |
| [DYNDB035](DYNDB/DYNDB035.md) | Error | Invalid extracted key index |
| [DYNDB036](DYNDB/DYNDB036.md) | Warning | Invalid computed key format |
| [DYNDB101](DYNDB/DYNDB101.md) | Error | Invalid TTL property type |
| [DYNDB102](DYNDB/DYNDB102.md) | Error | Missing JSON serializer package |
| [DYNDB103](DYNDB/DYNDB103.md) | Error | Missing blob provider package |
| [DYNDB104](DYNDB/DYNDB104.md) | Error | Incompatible attribute combination |
| [DYNDB105](DYNDB/DYNDB105.md) | Error | Multiple TTL fields |
| [DYNDB106](DYNDB/DYNDB106.md) | Error | Unsupported collection type |
| [DYNDB107](DYNDB/DYNDB107.md) | Error | Nested map type missing [DynamoDbEntity] |
| [DYNDB108](DYNDB/DYNDB108.md) | Error | S2Level specified without S2 index type |
| [DYNDB109](DYNDB/DYNDB109.md) | Error | H3Resolution specified without H3 index type |
| [DYNDB110](DYNDB/DYNDB110.md) | Error | GeoHashPrecision specified without GeoHash index type |
| [DYNDB111](DYNDB/DYNDB111.md) | Error | Spatial index configuration on non-GeoLocation property |
| [DYNDB112](DYNDB/DYNDB112.md) | Warning | Missing Geospatial package |
| [DYNDB113](DYNDB/DYNDB113.md) | Warning | Deprecated [Queryable] attribute |
| [DYNDB115](DYNDB/DYNDB115.md) | Error | BlobStorage requires BlobData<T> type |
| [DYNDB120](DYNDB/DYNDB120.md) | Error | GSI sort key without partition key |
| [DYNDB121](DYNDB/DYNDB121.md) | Error | Duplicate GSI partition keys |
| [DYNDB122](DYNDB/DYNDB122.md) | Error | Duplicate GSI sort keys |
| [DYNDB123](DYNDB/DYNDB123.md) | Error | Duplicate LSI sort keys |
| [DYNDB124](DYNDB/DYNDB124.md) | Error | Empty GsiPartitionKey index name |
| [DYNDB125](DYNDB/DYNDB125.md) | Error | Empty GsiSortKey index name |
| [DYNDB126](DYNDB/DYNDB126.md) | Error | Empty LsiSortKey index name |
| [DYNDB127](DYNDB/DYNDB127.md) | Error | GSI/LSI index name conflict |
| [DYNDB128](DYNDB/DYNDB128.md) | Error | Format is not supported for char and TimeSpan |
| [DYNDB129](DYNDB/DYNDB129.md) | Error | Prefix is only supported on a string key |
| [DYNDB131](DYNDB/DYNDB131.md) | Warning | Property is not read by the generated stream mapper |
| [DYNDB130](DYNDB/DYNDB130.md) | Error | Format specifier is not supported on a TimeSpan key component |
| [DYNDB132](DYNDB/DYNDB132.md) | Error | A key part cannot be null |
| [DYNDB133](DYNDB/DYNDB133.md) | Error | [Encrypted] is not supported on this property type |
| [DYNDB134](DYNDB/DYNDB134.md) | Error | Map or list element type is not supported |
| [DYNDB135](DYNDB/DYNDB135.md) | Error | Nested entity property requires [DynamoDbMap] |
| [DYNDB136](DYNDB/DYNDB136.md) | Error | Property cannot be assigned by the generated mapper |
| [DYNDB137](DYNDB/DYNDB137.md) | Error | Entity cannot be created by the generated mapper |
| [DYNDB138](DYNDB/DYNDB138.md) | Error | Format is not supported on this enum |
| [DYNDB139](DYNDB/DYNDB139.md) | Error | Entity uses an entity that has errors |
| [DYNDB140](DYNDB/DYNDB140.md) | Error | [BlobStorage] cannot be combined with [Encrypted] |
| [DYNDB141](DYNDB/DYNDB141.md) | Error | [RelatedEntity] type is not an entity |
| [DYNDB142](DYNDB/DYNDB142.md) | Error | Unknown property in ProjectedProperties |
| [DYNDB143](DYNDB/DYNDB143.md) | Warning | Conflicting ProjectedProperties on an index |
| [DYNDB144](DYNDB/DYNDB144.md) | Warning | ProjectedProperties is ignored |
| [DYNDB145](DYNDB/DYNDB145.md) | Error | Format is not supported on this type |
| [DYNDB146](DYNDB/DYNDB146.md) | Error | Name collides with a member of the generated table class |
| [DYNDB147](DYNDB/DYNDB147.md) | Warning | Entity with [Encrypted] or [BlobStorage] properties is read synchronously |
| [DYNDB148](DYNDB/DYNDB148.md) | Warning | DateTime has no declared DateTimeKind |
| [DYNDB149](DYNDB/DYNDB149.md) | Error | DateTime has no declared DateTimeKind |
| [DYNDB150](DYNDB/DYNDB150.md) | Warning | Key component kind cannot be carried by the key text |
| [DYNDB151](DYNDB/DYNDB151.md) | Error | Key component kind cannot be carried by the key text |
| [DYNDB152](DYNDB/DYNDB152.md) | Warning | Format writes a zone that the value does not have |
| [DYNDB153](DYNDB/DYNDB153.md) | Error | Format writes a zone that the value does not have |
| [DYNDB154](DYNDB/DYNDB154.md) | Warning | Format drops the zone of a Local value |
| [DYNDB155](DYNDB/DYNDB155.md) | Warning | DateTimeKind has no effect on this type |
| [DYNDB156](DYNDB/DYNDB156.md) | Error | DateTimeEnforcement value is not a mode |
| [DYNDB157](DYNDB/DYNDB157.md) | Error | DateTimeEnforcement has no effect on this property |
| [DYNDB158](DYNDB/DYNDB158.md) | Warning | Nested type has a weaker DateTimeEnforcement than its parent |
| [DYNDB159](DYNDB/DYNDB159.md) | Warning | Attribute argument cannot be read as a constant |
| [DYNDB160](DYNDB/DYNDB160.md) | Error | Projection source entity has errors |
| [DYNDB161](DYNDB/DYNDB161.md) | Error | Index projection has errors |
| [DYNDB1001](DYNDB/DYNDB1001.md) | Error | Invalid GenerateWrapper usage |
| [DYNDB1002](DYNDB/DYNDB1002.md) | Error | Invalid extension method |
| [DYNDB1003](DYNDB/DYNDB1003.md) | Warning | Interface not found |
| [DYNDB1004](DYNDB/DYNDB1004.md) | Warning | Interface not implemented |

## FDDB — Table/Index Generation

| Code | Severity | Title |
|------|----------|-------|
| [FDDB001](FDDB/FDDB001.md) | Error | No default entity specified |
| [FDDB002](FDDB/FDDB002.md) | Error | Multiple default entities |
| [FDDB003](FDDB/FDDB003.md) | Error | Conflicting accessor configuration |
| [FDDB004](FDDB/FDDB004.md) | Error | Empty entity property name |
| [FDDB005](FDDB/FDDB005.md) | Warning | Inconsistent discriminator properties |
| [FDDB006](FDDB/FDDB006.md) | Error | Conflicting table namespaces |
| [FDDB007](FDDB/FDDB007.md) | Error | Unsupported accessor modifier |
| [FDDB0020](FDDB/FDDB0020.md) | Error | EnableDynamicFields requires partial class |
| [FDDB0021](FDDB/FDDB0021.md) | Warning | DynamicFields property already exists |
| [FDDB050](FDDB/FDDB050.md) | Error | Conflicting index Name values |
| [FDDB051](FDDB/FDDB051.md) | Error | Non-partial table type |
| [FDDB052](FDDB/FDDB052.md) | Warning | Redundant index Name specification |
| [FDDB053](FDDB/FDDB053.md) | Error | Conflicting index partition key attribute |
| [FDDB054](FDDB/FDDB054.md) | Error | Conflicting index sort key attribute |
| [FDDB055](FDDB/FDDB055.md) | Error | Conflicting index type |
| [FDDB060](FDDB/FDDB060.md) | Error | Projection source entity not found |
| [FDDB061](FDDB/FDDB061.md) | Error | Projection metadata inheritance failure |
| [FDDB070](FDDB/FDDB070.md) | Warning | Include projection without properties |
| [FDDB072](FDDB/FDDB072.md) | Warning | KeysOnly with UseProjection |
| [FDDB080](FDDB/FDDB080.md) | Error | Unresolvable source property in computed key |
| [FDDB090](FDDB/FDDB090.md) | Error | Format placeholder count mismatch |
| [FDDB091](FDDB/FDDB091.md) | Error | Ambiguous named placeholder usage |
| [FDDB092](FDDB/FDDB092.md) | Error | Unresolved named placeholder |
| [FDDB093](FDDB/FDDB093.md) | Error | Mixed named and positional placeholders |
| [FDDB094](FDDB/FDDB094.md) | Error | Malformed placeholder |
| [FDDB095](FDDB/FDDB095.md) | Error | Empty placeholder |
| [FDDB096](FDDB/FDDB096.md) | Warning | Ambiguous placeholder name/index |
| [FDDB100](FDDB/FDDB100.md) | Error | Key prefix conflicts with explicit computed format |
| [FDDB101](FDDB/FDDB101.md) | Error | Explicit discriminator pattern conflicts with key format |
| [FDDB102](FDDB/FDDB102.md) | Warning | Overlapping auto-derived discriminator patterns |
| [FDDB103](FDDB/FDDB103.md) | Info | Redundant explicit discriminator pattern |
| [FDDB104](FDDB/FDDB104.md) | Info | Compound discrimination resolved overlap |
| [FDDB110](FDDB/FDDB110.md) | Warning | Missing schema version attribute |
| [FDDB111](FDDB/FDDB111.md) | Error | Declared version below minimum supported |
| [FDDB112](FDDB/FDDB112.md) | Error | Declared version above current |
| [FDDB113](FDDB/FDDB113.md) | Info | Older-but-supported version, upgrade available |
| [FDDB114](FDDB/FDDB114.md) | Error | Major version less than 1 |
| [FDDB115](FDDB/FDDB115.md) | Error | Minor version less than 0 |
| [FDDB116](FDDB/FDDB116.md) | Error | Multiple schema version attributes detected |
| [FDDB120](FDDB/FDDB120.md) | Error | Constant key conflicts with computed attribute |
| [FDDB121](FDDB/FDDB121.md) | Error | Prefix not applicable to constant key |
| [FDDB122](FDDB/FDDB122.md) | Error | Cannot extract from constant key |
| [FDDB123](FDDB/FDDB123.md) | Error | Empty constant key value |
| [FDDB124](FDDB/FDDB124.md) | Error | Extracted property conflicts with DynamoDbAttribute |
| [FDDB125](FDDB/FDDB125.md) | Error | Computed key property has redundant Prefix |
| [FDDB126](FDDB/FDDB126.md) | Error | Key property references non-compile-time-constant value |
| [FDDB130](FDDB/FDDB130.md) | Error | Bare RelatedEntity unresolved entity type |
| [FDDB131](FDDB/FDDB131.md) | Error | Bare RelatedEntity trivial sort key pattern |
| [FDDB132](FDDB/FDDB132.md) | Error | Bare RelatedEntity table mismatch |
| [FDDB133](FDDB/FDDB133.md) | Error | Bare RelatedEntity non-generic collection type |

## PROJ — Projection Model Validation

| Code | Severity | Title |
|------|----------|-------|
| [PROJ001](PROJ/PROJ001.md) | Error | Projection property not found |
| [PROJ002](PROJ/PROJ002.md) | Error | Projection property type mismatch |
| [PROJ003](PROJ/PROJ003.md) | Error | Invalid projection source entity |
| [PROJ004](PROJ/PROJ004.md) | Error | Projection must be partial |
| [PROJ005](PROJ/PROJ005.md) | Error | UseProjection references invalid type |
| [PROJ007](PROJ/PROJ007.md) | Error | Projection property cannot be mapped |
| [PROJ008](PROJ/PROJ008.md) | Warning | Attribute on projection property is ignored |
| [PROJ101](PROJ/PROJ101.md) | Warning | Projection includes all properties |
| [PROJ102](PROJ/PROJ102.md) | Warning | Projection has many properties |

## SEC — Security and Package Dependencies

| Code | Severity | Title |
|------|----------|-------|
| [SEC001](SEC/SEC001.md) | Warning | Missing Encryption.Kms package |
| [SEC002](SEC/SEC002.md) | Error | Missing Amazon.Lambda.DynamoDBEvents package |
