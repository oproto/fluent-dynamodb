# FluentDynamoDb AOT Compatibility Tests

This project tests the AOT (Ahead-of-Time) compatibility of the FluentDynamoDb expression support feature.

## Purpose

The tests verify that:
1. Expression translation works correctly in Native AOT environments
2. Closure captures (local variables, fields, nested closures) function properly
3. All operators and DynamoDB functions translate correctly
4. Generic method expressions work with AOT compilation
5. The trimmed binary contains all necessary code and functions correctly

## Running the Tests

### Standard Build and Run
```bash
dotnet run --project Oproto.FluentDynamoDb.AotTests
```

### AOT Publish and Run
The project targets `net8.0`. It references the library projects, so building it needs the .NET 10 SDK.

```bash
# Publish as Native AOT
dotnet publish Oproto.FluentDynamoDb.AotTests -c Release

# Run the published binary (path varies by OS)
# On macOS/Linux:
./Oproto.FluentDynamoDb.AotTests/bin/Release/net8.0/osx-arm64/publish/Oproto.FluentDynamoDb.AotTests

# On Windows:
.\Oproto.FluentDynamoDb.AotTests\bin\Release\net8.0\win-x64\publish\Oproto.FluentDynamoDb.AotTests.exe
```

### Check for Trim Warnings
```bash
dotnet publish Oproto.FluentDynamoDb.AotTests -c Release /p:TreatWarningsAsErrors=true
```

### Projection async mapper

`AotProjectionTests` maps one item through `FromDynamoDbAsync` of a generated projection with an encrypted and a
blob storage property (`AotIoEntities.cs`), and through the interface default of a projection without them. The
project references the source generator and `Oproto.FluentDynamoDb.BlobStorage.S3`. There is no CI job: publish
and run the binary by hand before merging a change to the projection mapping path.

### char and TimeSpan
`AotCharTimeSpanTests` maps an entity with `char`, `char?`, `TimeSpan`, `TimeSpan?`, `List<char>` and `List<TimeSpan>`
properties (`AotCharTimeSpanEntities.cs`) through the generated mapper, and translates a `char` filter and a `TimeSpan`
comparison in the native binary. A `char` is stored as a one-character string, a `TimeSpan` as its tick count.
### Blind index
`AotBlindIndexTests` puts, updates (a value, then null) and searches an entity with an encrypted source and two bound blind
indexes (`AotBlindIndexEntities.cs`, key versions 1 and 2, the local hasher) in the native binary. Every stored index text
is compared with `SpecVector`, an independent recomputation of the specified algorithm that is linked from
`Oproto.FluentDynamoDb.IntegrationTests/BlindIndex/SpecVector.cs`. The scenario always runs against an in-memory client
(`AotFakeDynamoDb`, no network, no mocking library). When `DYNAMODB_LOCAL_PORT` is set, it runs a second time against
DynamoDB Local on that port with the real AWS SDK client. The update path of the blind index builds the update with
`Set(x => new ...UpdateModel { ... })`, so the publish shows the same `IL2026` (`Expression.Bind`) warning for the test
method as the other update tests of this project; no warning comes from the library.

## Test Suites

### 1. Closure Capture Tests
Tests that verify closure captures work correctly in AOT:
- Local variable capture
- Static field capture
- Nested closure captures
- Complex closure scenarios with multiple captures

### 2. Expression Translation Tests
Tests that verify expression translation works in AOT:
- All operator types (==, !=, <, >, <=, >=, &&, ||, !)
- DynamoDB functions (begins_with, contains, BETWEEN, attribute_exists, etc.)
- Value capture with various types (string, int, DateTime, enum)
- Validation and error handling

### 3. Generic Method Tests
Tests that verify generic types work in AOT:
- Generic entity types
- Generic property types
- Generic method calls in expressions

### 4. Trimming Compatibility Tests
Tests that verify the trimmed binary works correctly:
- Core types are present after trimming
- Expression translation functions correctly
- Extension methods are available and work

### 5. Update Expression AOT Tests
Tests that verify expression-based update operations work in AOT:
- UpdateExpressionProperty<T> instantiation
- Source-generated UpdateExpressions and UpdateModel classes
- Simple SET operations
- ADD operations (atomic increment/decrement, set union)
- REMOVE operations (attribute deletion)
- DELETE operations (set element removal)
- DynamoDB functions (if_not_exists, list_append, list_prepend)
- Combined operations (SET + ADD + REMOVE + DELETE)
- Generic type resolution at compile time
- No runtime code generation (Expression.Compile() not used)

## Expected Output

When all tests pass, you should see:
```
=== FluentDynamoDb AOT Compatibility Tests ===

Running Closure Capture Tests...
  ✓ Local variable capture
  ✓ Static field capture
  ✓ Nested closure capture
  ✓ Complex closure with multiple captures

Running Expression Translation Tests...
  ✓ All operator translations
  ✓ All DynamoDB function translations
  ✓ Value capture with various types
  ✓ Validation and error handling

Running Generic Method Tests...
  ✓ Generic entity types
  ✓ Generic property types
  ✓ Generic method calls in expressions

Running Trimming Compatibility Tests...
  ✓ Core types present after trimming
  ✓ Expression translation works in trimmed binary
  ✓ Extension methods work in trimmed binary

Running Update Expression AOT Tests...
  ✓ UpdateExpressionProperty instantiation
  ✓ Source-generated classes
  ✓ Simple SET operations
  ✓ ADD operations
  ✓ REMOVE operations
  ✓ DELETE operations
  ✓ DynamoDB functions
  ✓ Combined operations
  ✓ Generic type resolution
  ✓ No runtime code generation

✓ All AOT compatibility tests passed!
```

## AOT Configuration

The project is configured with:
- `PublishAot=true`: Enables Native AOT compilation
- `InvariantGlobalization=true`: Reduces binary size
- `IsAotCompatible=true`: Marks the project as AOT-compatible
- `EnableTrimAnalyzer=true`: Enables trim analysis
- `IsTrimmable=true`: Allows trimming

## Troubleshooting

### Trim Warnings
If you see trim warnings during publish, it means some code may not be AOT-compatible. Review the warnings and ensure:
- No dynamic code generation is used
- No reflection-emit is used
- All types are statically referenced

### Runtime Errors in AOT
If tests pass in JIT but fail in AOT, it may indicate:
- Use of Expression.Compile() (not allowed in AOT)
- Dynamic type resolution
- Missing type preservation attributes

### Performance
AOT binaries should have:
- Faster startup time
- Lower memory usage
- Slightly larger binary size
