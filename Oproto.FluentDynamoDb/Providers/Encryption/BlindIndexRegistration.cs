namespace Oproto.FluentDynamoDb.Providers.Encryption;

/// <summary>
/// A registered blind index hasher with the key versions that <see cref="FluentDynamoDbOptions"/> read when it was registered.
/// The library uses the copy and never reads <see cref="IBlindIndexHasher.KeyVersions"/> again.
/// </summary>
internal sealed record BlindIndexRegistration(IBlindIndexHasher Hasher, IReadOnlyList<int> KeyVersions);
