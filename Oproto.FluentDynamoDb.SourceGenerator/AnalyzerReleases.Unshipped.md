; Unshipped analyzer releases
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
FDDB006 | DynamoDb | Error | Conflicting table namespaces in multi-entity tables
FDDB007 | DynamoDb | Error | Unsupported accessor modifier
FDDB0020 | DynamoDb | Error | [EnableDynamicFields] requires partial class
FDDB0021 | DynamoDb | Warning | DynamicFields property already exists
FDDB050 | DynamoDb | Error | Conflicting index Name values across entities
FDDB051 | DynamoDb | Error | Non-partial table type in type-based table reference
FDDB052 | DynamoDb | Warning | Redundant index Name specification
FDDB053 | DynamoDb | Error | Conflicting index partition key across entities
FDDB054 | DynamoDb | Error | Conflicting index sort key across entities
FDDB055 | DynamoDb | Error | Conflicting index type (GSI vs LSI) across entities
FDDB060 | DynamoDb | Error | Projection source entity not found
FDDB061 | DynamoDb | Error | Projection metadata inheritance failure
FDDB070 | DynamoDb | Warning | Include projection without properties
FDDB072 | DynamoDb | Warning | KeysOnly with UseProjection
DYNDB113 | DynamoDb | Warning | Deprecated [Queryable] attribute usage
DYNDB115 | DynamoDb | Error | [BlobStorage] requires BlobData<T> property type
PROJ007 | DynamoDb | Error | Projection property cannot be mapped
PROJ008 | DynamoDb | Warning | Attribute on projection property is ignored
DYNDB128 | DynamoDb | Error | Format is not supported for char and TimeSpan
DYNDB129 | DynamoDb | Error | Prefix is only supported on a string key
DYNDB131 | DynamoDb | Warning | Property is not read by the generated stream mapper
DYNDB130 | DynamoDb | Error | Format specifier is not supported on a TimeSpan key component
DYNDB132 | DynamoDb | Error | A key part cannot be null
DYNDB133 | DynamoDb | Error | [Encrypted] is not supported on this property type
DYNDB134 | DynamoDb | Error | Map or list element type is not supported
DYNDB135 | DynamoDb | Error | Nested entity property requires [DynamoDbMap]
DYNDB136 | DynamoDb | Error | Property cannot be assigned by the generated mapper
DYNDB137 | DynamoDb | Error | Entity cannot be created by the generated mapper
DYNDB138 | DynamoDb | Error | Format is not supported on this enum
DYNDB139 | DynamoDb | Error | Entity uses an entity that has errors
DYNDB140 | DynamoDb | Error | [BlobStorage] cannot be combined with [Encrypted]
DYNDB141 | DynamoDb | Error | [RelatedEntity] type is not an entity
DYNDB142 | DynamoDb | Error | Unknown property in ProjectedProperties
DYNDB143 | DynamoDb | Warning | Conflicting ProjectedProperties on an index
DYNDB144 | DynamoDb | Warning | ProjectedProperties is ignored
DYNDB145 | DynamoDb | Error | Format is not supported on this type
DYNDB146 | DynamoDb | Error | Name collides with a member of the generated table class
DYNDB147 | DynamoDb | Warning | Entity with [Encrypted] or [BlobStorage] properties is read synchronously
DYNDB148 | DynamoDb | Warning | DateTime has no declared DateTimeKind
DYNDB149 | DynamoDb | Error | DateTime has no declared DateTimeKind
DYNDB150 | DynamoDb | Warning | Key component kind cannot be carried by the key text
DYNDB151 | DynamoDb | Error | Key component kind cannot be carried by the key text
DYNDB152 | DynamoDb | Warning | Format writes a zone that the value does not have
DYNDB153 | DynamoDb | Error | Format writes a zone that the value does not have
DYNDB154 | DynamoDb | Warning | Format drops the zone of a Local value
DYNDB155 | DynamoDb | Warning | DateTimeKind has no effect on this type
DYNDB156 | DynamoDb | Error | DateTimeEnforcement value is not a mode
DYNDB157 | DynamoDb | Error | DateTimeEnforcement has no effect on this property
DYNDB158 | DynamoDb | Warning | Nested type has a weaker DateTimeEnforcement than its parent
DYNDB159 | DynamoDb | Warning | Attribute argument cannot be read as a constant
DYNDB160 | DynamoDb | Error | Projection source entity has errors
DYNDB161 | DynamoDb | Error | Index projection has errors
BIDX001 | DynamoDb | Error | Blind index property must be a string with [DynamoDbAttribute]
BIDX002 | DynamoDb | Error | Blind index source is not a mapped string property
BIDX003 | DynamoDb | Error | Blind index source must be [Encrypted]
BIDX004 | DynamoDb | Error | [BlindIndex] cannot be combined with this attribute
BIDX005 | DynamoDb | Error | Blind index setting is not valid
BIDX006 | DynamoDb | Error | [BlindIndex] needs a Source
BIDX007 | DynamoDb | Error | Ambiguous blind indexes
BIDX008 | DynamoDb | Error | [BlindIndex] is supported on table entities only
BIDX009 | DynamoDb | Info | Blind index without a GSI
BIDX010 | DynamoDb | Error | Index does not project the blind index source
BIDX011 | DynamoDb | Error | A projection cannot contain a blind index property
BIDX012 | DynamoDb | Warning | Truncated blind index on a table that tenants share

### Removed Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
PROJ006 | DynamoDb | Error | Conflicting UseProjection attributes (never reported)
