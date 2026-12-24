# Oproto.FluentDynamoDb.BlobStorage.S3

S3 blob storage provider for [Oproto.FluentDynamoDb](https://www.nuget.org/packages/Oproto.FluentDynamoDb), enabling storage of large data externally in Amazon S3 with only a reference stored in DynamoDB.

## Installation

```bash
dotnet add package Oproto.FluentDynamoDb.BlobStorage.S3
```

The package targets .NET 8 and .NET 10. It depends on `Oproto.FluentDynamoDb` of the same version and on `AWSSDK.S3`.

## Overview

DynamoDB has a 400KB item size limit. This package allows you to transparently store large attributes (like documents, images, or JSON blobs) in S3 while keeping a reference in your DynamoDB item.

## Usage

Register `S3BlobProvider` on the options of the table, and mark each large property with `[BlobStorage]`. The property type is `BlobData<T>`.

```csharp
using Amazon.DynamoDBv2;
using Amazon.S3;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.BlobStorage.S3;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Configure S3 blob storage (the third argument is an optional key prefix)
var options = new FluentDynamoDbOptions()
    .WithBlobStorage(new S3BlobProvider(new AmazonS3Client(), "my-bucket", "documents/"));

var table = new DocumentsTable(new AmazonDynamoDBClient(), "documents", options);

// The content is stored in S3, a reference is stored in DynamoDB
var document = new Document
{
    Id = "doc-1",
    Content = BlobData<byte[]>.Create(new byte[] { 1, 2, 3 })
};
await table.Documents.PutAsync(document);

// Read: the content is fetched from S3 (use [BlobStorage(LazyLoad = true)] to defer it)
var loaded = await table.Documents.GetAsync("doc-1");

// Use [BlobStorage] on large properties
[DynamoDbTable("documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;

    [BlobStorage]
    [DynamoDbAttribute("content")]
    public BlobData<byte[]> Content { get; set; } = BlobData<byte[]>.Create(Array.Empty<byte>());
}
```

Register more providers by name with `WithBlobStorage("images", provider)` and select one per property with `[BlobStorage(Provider = "images")]`.

## Features

- **Transparent Storage**: Large attributes automatically stored in S3
- **Reference Tracking**: DynamoDB stores only the S3 reference
- **Automatic Retrieval**: Content fetched from S3 on read (or on demand with `LazyLoad`)
- **Configurable**: Custom bucket and key prefix, and named providers per property
- **Native AOT**: The helper in `Oproto.FluentDynamoDb` behind `[BlobStorage]` properties uses reflection and has the build warnings IL2075, IL2091 and IL3050. The Native AOT test application of the repository does not exercise this path with S3, so test a Native AOT application that uses blob storage before you rely on it

## Links

- 📚 **Documentation**: [fluentdynamodb.dev](https://fluentdynamodb.dev/)
- 🐙 **GitHub**: [github.com/oproto/fluent-dynamodb](https://github.com/oproto/fluent-dynamodb)
- 📦 **NuGet**: [Oproto.FluentDynamoDb.BlobStorage.S3](https://www.nuget.org/packages/Oproto.FluentDynamoDb.BlobStorage.S3)

## License

MIT License - see [LICENSE](https://github.com/oproto/fluent-dynamodb/blob/main/LICENSE) for details.
