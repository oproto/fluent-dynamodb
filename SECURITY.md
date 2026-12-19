# Security Policy

## Supported versions

Security fixes are made in the latest stable release and in the current pre-release line.

| Version | Supported |
|---------|-----------|
| 1.1.x (latest stable) | Yes |
| 1.2.0 pre-releases | Yes, until 1.2.0 is released |
| Older versions | No, please upgrade |

## Reporting a vulnerability

Please do not open a public issue for a security problem.

Report it privately through GitHub: open the **Security** tab of this repository and choose **Report a vulnerability**, or go directly to
[github.com/oproto/fluent-dynamodb/security/advisories/new](https://github.com/oproto/fluent-dynamodb/security/advisories/new).

Include, as far as you can:

- the package and version (for example `Oproto.FluentDynamoDb` 1.1.1),
- a description of the problem and its impact,
- a minimal entity definition and code that reproduces it.

Reports are handled by the maintainers at [Oproto Inc](https://oproto.com). When a fix is released, the advisory is published and credits the reporter unless the reporter asks otherwise.

## Scope

In scope: the packages published from this repository, including the source generator and its generated code, expression translation, the field-level encryption integration (`[Encrypted]`, `IFieldEncryptor`, the KMS package), blob storage, and the logging and context handling that can expose sensitive values.

Out of scope: vulnerabilities in the AWS SDK for .NET, the AWS Encryption SDK, AWS KMS or DynamoDB itself. Please report those to AWS. If this library uses one of them unsafely, that part is in scope.

## Related documentation

- [Field-level security](docs/advanced-topics/FieldLevelSecurity.md)
- [Scoped security and per-request credentials](docs/advanced-topics/ScopedSecurity.md)
