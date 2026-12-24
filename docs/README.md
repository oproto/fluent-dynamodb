# Oproto.FluentDynamoDb Documentation

Welcome to the documentation hub for Oproto.FluentDynamoDb - a fluent-style API wrapper for Amazon DynamoDB with automatic code generation capabilities.

> **New**: The source generator now supports both single-entity and multi-entity table patterns, enabling true single-table design with entity-specific accessors. See [Single-Entity Tables](getting-started/SingleEntityTables.md) and [Multi-Entity Tables](advanced-topics/MultiEntityTables.md) for details.

## 📖 Documentation Structure

This documentation is organized into four main sections to help you find what you need quickly:

### 🚀 Getting Started
New to the library? Start here to get up and running quickly.

- **[Quick Start](getting-started/QuickStart.md)** - Get productive in 5 minutes
- **[Installation](getting-started/Installation.md)** - Detailed installation and setup
- **[First Entity](getting-started/FirstEntity.md)** - Deep dive into entity definition
- **[Single-Entity Tables](getting-started/SingleEntityTables.md)** - Simple one-entity-per-table pattern
- **[Getting Started index](getting-started/README.md)** - The contents of this section

### 🔧 Core Features
Learn the essential features you'll use every day.

- **[Configuration](core-features/Configuration.md)** - Configure logging, geospatial, blob storage, and encryption
- **[Entity Definition](core-features/EntityDefinition.md)** - Define entities with attributes and keys
- **[Basic Operations](core-features/BasicOperations.md)** - CRUD operations (Put, Get, Update, Delete)
- **[Querying Data](core-features/QueryingData.md)** - Query and scan operations
- **[Expression Formatting](core-features/ExpressionFormatting.md)** - String.Format-style expressions
- **[LINQ Expressions](core-features/LinqExpressions.md)** - Lambda expressions for key conditions, filters and conditions
- **[Expression-Based Updates](core-features/ExpressionBasedUpdates.md)** - Type-safe update operations with IntelliSense
- **[Key Input Mode](core-features/KeyInputMode.md)** - How `Get`, `Put`, `Update` and `Delete` treat key values that have a prefix
- **[Computed Key Overloads](core-features/ComputedKeyOverloads.md)** - Typed parameter overloads for computed keys
- **[DateTime Kind Guide](core-features/datetime-kind-guide.md)** - `DateTimeKind` and `DateTimeEnforcement` for `DateTime` values
- **[Batch Operations](core-features/BatchOperations.md)** - Batch get and write operations
- **[Transactions](core-features/Transactions.md)** - DynamoDB transactions
- **[Projection Models](core-features/ProjectionModels.md)** - Optimize queries with automatic projections
- **[Dynamic Fields](core-features/DynamicFields.md)** - Work with attributes that the entity does not declare
- **[Named Blob Providers](core-features/NamedBlobProviders.md)** - Several blob storage providers, chosen per property
- **[FluentResults Integration](core-features/FluentResults.md)** - `Result<T>` alternatives to exceptions
- **[Searchable Encryption](core-features/searchable-encryption.md)** - Search an encrypted property by equality with a blind index
- **[Logging Configuration](core-features/LoggingConfiguration.md)** - Configure logging and diagnostics
- **[Log Levels and Event IDs](core-features/LogLevelsAndEventIds.md)** - Understand and filter logs
- **[Structured Logging](core-features/StructuredLogging.md)** - Query and analyze structured logs
- **[Core Features index](core-features/README.md)** - The contents of this section

### 🎯 Advanced Topics
Explore advanced patterns and optimizations.

- **[Internal Architecture](advanced-topics/InternalArchitecture.md)** - How source generation, expression translation, and request builders work
- **[Multi-Entity Tables](advanced-topics/MultiEntityTables.md)** - Single-table design with multiple entity types
- **[Advanced Type System](advanced-topics/AdvancedTypes.md)** - Maps, Sets, Lists, TTL, JSON blobs, and blob storage
- **[Composite Entities](advanced-topics/CompositeEntities.md)** - Multi-item and related entities
- **[Discriminators](advanced-topics/Discriminators.md)** - Flexible entity type identification for single-table design
- **[Field-Level Security](advanced-topics/FieldLevelSecurity.md)** - Logging redaction and KMS-based encryption
- **[Geospatial Support](advanced-topics/Geospatial.md)** - Location-based queries with GeoHash, S2, and H3
- **[Global Secondary Indexes](advanced-topics/GlobalSecondaryIndexes.md)** - GSI configuration and querying
- **[Client Configuration](advanced-topics/ClientConfiguration.md)** - DynamoDB Local, timeouts, retries, multi-region and proxy setup
- **[Scoped Security](advanced-topics/ScopedSecurity.md)** - Per-request clients and STS-scoped credentials for multi-tenancy
- **[Performance Optimization](advanced-topics/PerformanceOptimization.md)** - Performance tuning guide
- **[Manual Patterns](advanced-topics/ManualPatterns.md)** - Lower-level manual approaches
- **[PartiQL](advanced-topics/PartiQL.md)** - PartiQL statements with entity hydration
- **[Stream Conversion](advanced-topics/StreamConversion.md)** - Map DynamoDB Streams records to entities in Lambda
- **[Schema Versioning](advanced-topics/SchemaVersioning.md)** - Declare the shape of the generated code
- **[Advanced Topics index](advanced-topics/README.md)** - The contents of this section

### 📚 Reference
Detailed reference documentation for attributes, format specifiers, and troubleshooting.

- **[API Reference](reference/ApiReference.md)** - Quick reference for all builder methods and generated code
- **[Attribute Reference](reference/AttributeReference.md)** - Complete attribute documentation
- **[Format Specifiers](reference/FormatSpecifiers.md)** - Format specifier reference
- **[Stored Formats](reference/StoredFormats.md)** - The text and type stored for date and time values, for clients that are not .NET
- **[Error Handling](reference/ErrorHandling.md)** - Exception handling patterns
- **[Troubleshooting](reference/Troubleshooting.md)** - Common issues and solutions
- **[Logging Troubleshooting](reference/LoggingTroubleshooting.md)** - Logging issues and debugging
- **[Advanced Types Migration](reference/AdvancedTypesMigration.md)** - Migrate to advanced types
- **[Blind Index Specification](reference/BlindIndexSpecification.md)** - Stored-format rules and test vectors of the blind index
- **[Data Migration](reference/DataMigration.md)** - One-time rewrites of stored data after upgrading from 1.1.1
- **[Changelog 1.2 Detail](reference/Changelog-1.2-Detail.md)** - The per-pull-request log of the 1.2 work
- **[Diagnostics](diagnostics/README.md)** - Every diagnostic code of the source generator and analyzer
- **[Reference index](reference/README.md)** - The contents of this section

### 💡 Examples
Practical code examples for common scenarios.

- **[Projection Models Examples](examples/ProjectionModelsExamples.md)** - Projection models, GSI enforcement, and type overrides
- **[Advanced Types Examples](examples/AdvancedTypesExamples.md)** - Maps, Sets, Lists, TTL, JSON, and blob storage examples

### 🏗️ Example Applications
Complete, runnable applications demonstrating real-world patterns.

- **[TodoList](../examples/TodoList/README.md)** - Basic CRUD operations with `[Scannable]` tables and lambda expression updates
- **[TransactionDemo](../examples/TransactionDemo/README.md)** - DynamoDB transactions with single-table design and SDK comparison
- **[InvoiceManager](../examples/InvoiceManager/README.md)** - Single-table design with hierarchical composite keys and `ToCompositeEntityAsync`
- **[StoreLocator](../examples/StoreLocator/README.md)** - Geospatial queries comparing GeoHash, S2, and H3 spatial indexing

### 📑 Additional Resources

- **[INDEX](INDEX.md)** - Alphabetical index of all topics
- **[Developer Guide](DeveloperGuide.md)** - Source generation and expression formatting in one guide
- **[Source Generator Guide](SourceGeneratorGuide.md)** - What the source generator creates and how to use it
- **[Code Examples](CodeExamples.md)** - Real-world code examples
- **[QUICK_REFERENCE](QUICK_REFERENCE.md)** - Quick lookup for common operations

## 🎯 Quick Navigation

### I want to...

**Get started quickly**
→ [Quick Start Guide](getting-started/QuickStart.md)

**Define my first entity**
→ [First Entity Guide](getting-started/FirstEntity.md)

**Perform CRUD operations**
→ [Basic Operations](core-features/BasicOperations.md)

**Query data efficiently**
→ [Querying Data](core-features/QueryingData.md)

**Use expression formatting**
→ [Expression Formatting](core-features/ExpressionFormatting.md)

**Write type-safe update operations**
→ [Expression-Based Updates](core-features/ExpressionBasedUpdates.md)

**Optimize queries with projections**
→ [Projection Models](core-features/ProjectionModels.md)

**Use single-table design**
→ [Multi-Entity Tables](advanced-topics/MultiEntityTables.md)

**Configure optional features (logging, geospatial, encryption)**
→ [Configuration Guide](core-features/Configuration.md)

**Configure logging and diagnostics**
→ [Logging Configuration](core-features/LoggingConfiguration.md)

**Use advanced types (Maps, Sets, Lists, TTL)**
→ [Advanced Type System](advanced-topics/AdvancedTypes.md)

**See practical examples**
→ [Advanced Types Examples](examples/AdvancedTypesExamples.md)

**See a complete CRUD application**
→ [TodoList Example](../examples/TodoList/README.md)

**Learn DynamoDB transactions**
→ [TransactionDemo Example](../examples/TransactionDemo/README.md)

**Implement single-table design**
→ [InvoiceManager Example](../examples/InvoiceManager/README.md)

**Build location-based queries**
→ [StoreLocator Example](../examples/StoreLocator/README.md)

**Migrate existing entities**
→ [Advanced Types Migration](reference/AdvancedTypesMigration.md)

**Work with complex entities**
→ [Composite Entities](advanced-topics/CompositeEntities.md)

**Configure discriminators for single-table design**
→ [Discriminators](advanced-topics/Discriminators.md)

**Protect sensitive data**
→ [Field-Level Security](advanced-topics/FieldLevelSecurity.md)

**Use location-based queries**
→ [Geospatial Support](advanced-topics/Geospatial.md)

**Implement multi-tenancy**
→ [Scoped Security](advanced-topics/ScopedSecurity.md)

**Optimize performance**
→ [Performance Optimization](advanced-topics/PerformanceOptimization.md)

**Troubleshoot an issue**
→ [Troubleshooting Guide](reference/Troubleshooting.md)

**Understand internal architecture**
→ [Internal Architecture](advanced-topics/InternalArchitecture.md)

**Find API methods quickly**
→ [API Reference](reference/ApiReference.md)

**Find a specific topic**
→ [Documentation Index](INDEX.md)

## 🚀 Key Features

### Automatic Code Generation
The source generator eliminates boilerplate by automatically creating:
- Entity mapping methods (C# ↔ DynamoDB)
- Field name constants for type safety
- Key builder methods for partition and sort keys
- Strongly-typed query results

### Expression Formatting
Write concise, readable expressions using string.Format-style syntax:
```csharp
var recentActive = await table.Users.Query(x => x.UserId == userId)
    .WithFilter($"{User.Fields.Status} = {{0}} AND {User.Fields.CreatedAt} > {{1:o}}", "active", DateTime.UtcNow.AddDays(-30))
    .ToListAsync();
```

### Advanced Entity Patterns
- **Single entities** - Traditional one-to-one mapping
- **Multi-item entities** - Entities spanning multiple DynamoDB items
- **Related entities** - Automatic population based on sort key patterns
- **Composite keys** - Computed and extracted key components

### Performance & Compatibility
- Generated mappers use no reflection - the code is generated at compile time
- Native AOT - the AOT test application of the repository publishes as Native AOT and passes. The known exceptions are listed in [Installation](getting-started/Installation.md#aot-compatibility-optional)
- Optimized for DynamoDB best practices

## 🔧 Installation

```bash
dotnet add package Oproto.FluentDynamoDb
```

The source generator is automatically included and runs during compilation.

## 📚 Learning Paths

### For New Users
1. **[Quick Start](getting-started/QuickStart.md)** - Get up and running in 5 minutes
2. **[Entity Definition](core-features/EntityDefinition.md)** - Learn how to define entities
3. **[Basic Operations](core-features/BasicOperations.md)** - Master CRUD operations
4. **[Querying Data](core-features/QueryingData.md)** - Learn to query efficiently

### For Experienced Users
1. **[Composite Entities](advanced-topics/CompositeEntities.md)** - Work with complex data patterns
2. **[Global Secondary Indexes](advanced-topics/GlobalSecondaryIndexes.md)** - Optimize access patterns
3. **[Performance Optimization](advanced-topics/PerformanceOptimization.md)** - Tune for production
4. **[Scoped Security](advanced-topics/ScopedSecurity.md)** - Implement secure multi-tenancy

### For Troubleshooting
1. **[Troubleshooting Guide](reference/Troubleshooting.md)** - Common issues and solutions
2. **[Error Handling](reference/ErrorHandling.md)** - Exception handling patterns
3. **[Attribute Reference](reference/AttributeReference.md)** - Verify attribute usage

## About

**Oproto.FluentDynamoDb** is developed and maintained by [Oproto Inc](https://oproto.com), 
a company building modern SaaS solutions for small business finance and accounting.

### Links
- 🏢 **Company**: [oproto.com](https://oproto.com)
- 👨‍💻 **Developer Portal**: [oproto.io](https://oproto.io)
- 📚 **Documentation**: [fluentdynamodb.dev](https://fluentdynamodb.dev)

### Maintainer
- **Dan Guisinger** - [danguisinger.com](https://danguisinger.com)

## 🤝 Contributing

We welcome contributions! Please:
- Report issues and bugs on GitHub
- Suggest new features
- Submit pull requests
- Improve documentation

## 📄 License

This project is licensed under the MIT License - see the LICENSE file for details.

## 🆘 Getting Help

- **Documentation Issues**: Check the [Troubleshooting Guide](reference/Troubleshooting.md)
- **Feature Requests**: Open an issue on GitHub
- **Bug Reports**: Include a minimal reproduction case
- **Questions**: Use GitHub Discussions for community support

---

*Documentation for Oproto.FluentDynamoDb v0.3.0 and later. The library uses source generation with expression formatting as the recommended approach.*